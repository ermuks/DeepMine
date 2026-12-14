using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>One sound stage for the lifetime of the bootstrap, including menu and save reloads.</summary>
    public sealed class MineAudio : MonoBehaviour
    {
        private sealed class Set
        {
            public readonly List<AudioClip> Clips = new List<AudioClip>();
            public int Last = -1;
            public float Next;
            private int remaining;

            // Draw material hits without replacement. Each draw moves to
            // the end of the available range, leaving the most recent clip
            // at index zero when a round ends. Skip it on the next draw.
            public AudioClip DrawImpact(System.Random rng)
            {
                int first = remaining == 0 && Last >= 0 && Clips.Count > 1 ? 1 : 0;
                if (remaining == 0) remaining = Clips.Count;
                int index = rng.Next(first, remaining);
                AudioClip hit = Clips[index];
                Last = --remaining;
                Clips[index] = Clips[Last];
                Clips[Last] = hit;
                return hit;
            }
        }

        private struct Voice
        {
            public AudioSource Source;
            public float Gain;
            public int Priority;
        }

        private static MineAudio current;
        private readonly Dictionary<string, Set> bank = new Dictionary<string, Set>();
        private readonly Voice[] voices = new Voice[16];
        private readonly System.Random random = new System.Random();
        private AudioSource wind, cave, rain, keys, mallet;
        private double musicEnd, nextMusic;
        private GameBootstrap host;
        private GameWorld world;
        private float surfaceLevel, caveLevel, rainLevel, keyLevel, malletLevel, duck;
        private float airTime, lastSwing, nextWorker, nextSale, nextImpact, nextRefusal, lastBlast = -10f;
        private double lastDistance, stride;
        private int throws, revision, specialFrame = -1;
        private bool swinging, full, depleted;
        private string workerHit;
        private float workerWeight, workerPan;
        internal event Action<string, string> Played;

        private float Effects => .0001f * DeviceSettings.MasterVolume * DeviceSettings.EffectsVolume;

        private AudioSource Source(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0;
            s.dopplerLevel = 0;
            s.volume = 0;
            return s;
        }

        private AudioSource Bed(string name, bool loop = true)
        {
            var s = Source(name);
            s.loop = loop;
            s.priority = 30;
            if (bank.TryGetValue(name, out Set set))
            {
                s.clip = set.Clips[0];
                if (loop) s.Play();
            }
            else Debug.LogError("[DeepMine] Missing audio bed " + name);
            return s;
        }

        // Schedule both streams on one audio clock. Give the ambience a turn
        // between performances, even when the player never leaves the mine.
        private void UpdateMusic(bool mining)
        {
            double now = AudioSettings.dspTime;
            if (now < musicEnd || keys.clip == null || mallet.clip == null) return;
            if (musicEnd > 0)
            {
                nextMusic = musicEnd + (mining ? random.Next(26, 51) : random.Next(8, 16));
                musicEnd = 0;
            }
            if (now < nextMusic) return;
            double start = now + .45;
            keys.PlayScheduled(start);
            mallet.PlayScheduled(start);
            musicEnd = start + keys.clip.length;
        }

        internal void Init(GameBootstrap owner, Camera camera)
        {
            current = this;
            host = owner;
            if (!camera.TryGetComponent<AudioListener>(out _))
                camera.gameObject.AddComponent<AudioListener>();
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>("MineSound"))
            {
                string id = clip.name;
                int suffix = id.LastIndexOf('_');
                if (suffix > 0) id = id.Substring(0, suffix);
                if (!bank.TryGetValue(id, out Set set)) bank.Add(id, set = new Set());
                set.Clips.Add(clip);
            }
            for (int i = 0; i < voices.Length; i++) voices[i].Source = Source("Effect " + i);
            wind = Bed("surface");
            cave = Bed("cave");
            rain = Bed("rain");
            keys = Bed("roseKeys", false);
            mallet = Bed("roseMallet", false);
        }

        internal void Bind(GameWorld w)
        {
            if (world != null)
            {
                world.Struck -= Strike;
                world.Sold -= Sale;
                world.StageStarted -= StartDig;
                world.StageEnded -= FinishDig;
                world.DynamiteBlast -= Blast;
                world.Toast -= Notice;
                world.GoalReachedEvent -= Clear;
                world.Player.CommandFailed -= Failed;
                foreach (Voice v in voices)
                    if (v.Source != null) v.Source.Stop();
            }
            world = w;
            if (w == null) return;
            w.Struck += Strike;
            w.Sold += Sale;
            w.StageStarted += StartDig;
            w.StageEnded += FinishDig;
            w.DynamiteBlast += Blast;
            w.Toast += Notice;
            w.GoalReachedEvent += Clear;
            w.Player.CommandFailed += Failed;
            ResetMotion();
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
            Bind(null);
        }

        private void ResetMotion()
        {
            lastDistance = world.Player.Motor.DistanceTravelled;
            throws = world.Player.Throws;
            stride = airTime = workerWeight = 0;
            swinging = false;
            full = BagLoaded(world.Player);
            nextImpact = nextWorker = nextRefusal = 0;
            depleted = world.Player.StaminaFraction <= .15f;
        }

        // The semantic action runs before the shared button listener. One click, one sound.
        public static void Cue(string id)
        {
            if (current == null) return;
            if (id == "click" && current.specialFrame == Time.frameCount) return;
            float gain = id switch
            {
                "click" => .25f,
                "toggle" => .27f,
                "paper" => .28f,
                "reject" => .29f,
                "open" or "back" => .33f,
                _ => .43f
            };
            current.Play(id, gain, id == "toggle" ? .14f : .065f, 3);
        }

        // Low priority sounds never steal a voice from the player or an interface action.
        private void Play(string id, float volume, float cooldown, int priority, float pan = 0)
        {
            if (priority >= 3) specialFrame = Time.frameCount;
            if (!bank.TryGetValue(id, out Set set) || Effects == 0) return;
            float now = Time.unscaledTime;
            if (now < set.Next) return;
            // A held dig can fail both at the cursor and on contact with the wall.
            if (id == "reject" || id == "blocked")
            {
                if (now < nextRefusal) return;
                nextRefusal = now + .45f;
            }
            int slot = -1, weakest = priority;
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].Source.isPlaying) { slot = i; break; }
                if (voices[i].Priority < weakest)
                {
                    slot = i;
                    weakest = voices[i].Priority;
                }
            }
            if (slot < 0) return;
            set.Next = now + cooldown;
            bool material = id is "earth" or "sand" or "softrock" or "stone" or "ore";
            AudioClip clip;
            if (material) clip = set.DrawImpact(random);
            else
            {
                int count = set.Clips.Count;
                set.Last = set.Last < 0 ? random.Next(count) :
                    (set.Last + 1 + random.Next(Math.Max(1, count - 1))) % count;
                clip = set.Clips[set.Last];
            }
            ref Voice v = ref voices[slot];
            v.Gain = volume;
            v.Priority = priority;
            AudioSource src = v.Source;
            src.Stop();
            src.clip = clip;
            src.panStereo = pan;
            float variation = priority >= 3 || material ? .012f : .042f;
            src.pitch = 1f + variation * (float)(2 * random.NextDouble() - 1);
            src.volume = Effects * volume;
            src.Play();
            Played?.Invoke(id, clip.name);
        }

        internal static string Impact(MaterialDef material)
        {
            // Use the material's texture, not its sale price or the tool's upgrade level.
            return material?.Key switch
            {
                null or "Soil" or "CrudeOil" => "earth",
                "Sand" or "Gravel" => "sand",
                "Sandstone" or "Limestone" or "Coal" or "OilShale" => "softrock",
                "Obsidian" or "Gneiss" or "Peridotite" => "ore",
                _ => material.IsRock ? "stone" : "ore"
            };
        }

        // BestMaterial tracks the most valuable cell. The impact follows the number
        // of cells in each family. On ties prefer the softer contact, consistently
        // for player and worker, regardless of the catalog order.
        public static string DominantImpact(StrikeResult result, MaterialDatabase materials)
        {
            if (result.Removed <= 0) return "blocked";
            long earth = 0, sand = 0, softrock = 0, stone = 0, ore = 0;
            for (int i = 1; i < result.ByMaterial.Length; i++)
            {
                long count = result.ByMaterial[i];
                if (count == 0) continue;
                switch (Impact(materials.Get((byte)i)))
                {
                    case "earth": earth += count; break;
                    case "sand": sand += count; break;
                    case "softrock": softrock += count; break;
                    case "stone": stone += count; break;
                    case "ore": ore += count; break;
                }
            }
            if (earth >= sand && earth >= softrock && earth >= stone && earth >= ore) return "earth";
            if (sand >= softrock && sand >= stone && sand >= ore) return "sand";
            if (softrock >= stone && softrock >= ore) return "softrock";
            return stone >= ore ? "stone" : "ore";
        }

        // Use the same viewport as character culling, with a short falloff just beyond it.
        private float Proximity(double x, double y, out float pan)
        {
            float h = Mathf.Max(1, host.CameraCtl.Cam.orthographicSize);
            float dx = (float)(x - RenderView.CullX) / (h * host.CameraCtl.Cam.aspect);
            float dy = (float)(y - RenderView.CullY) / h;
            pan = Mathf.Clamp(dx * .74f, -.82f, .82f);
            return Mathf.Clamp01(1.15f - .72f * (dx * dx + dy * dy));
        }

        private void Strike(Agent agent, MiningShape shape, StrikeResult result)
        {
            float now = Time.unscaledTime;
            if (agent.IsPlayer ? now < nextImpact : now < nextWorker) return;
            double x = (shape.CenterX + .5) * WorldConstants.CellSize;
            double y = (shape.CenterY + .5) * WorldConstants.CellSize;
            float weight = Proximity(x, y, out float pan);
            if (!agent.IsPlayer && (weight <= workerWeight || result.Removed <= 0)) return;
            string hit = DominantImpact(result, world.Defs.Materials);
            if (!agent.IsPlayer)
            {
                // Only the closest worker in this interval. StrikeResult itself is reused.
                workerWeight = weight;
                workerHit = hit;
                workerPan = pan;
                return;
            }
            nextImpact = now + .067f;
            nextWorker = Mathf.Max(nextWorker, now + .25f);
            bool capacity = result.CapacityBlocked > 0 || BagLoaded(agent);
            if (result.Removed > 0)
                PlayImpact(hit, pan);
            else if (!capacity)
                Play("blocked", .46f, 0, 2, pan * .45f);

            if (capacity) WarnFull();
            else if (result.MassAdded > 0 && world.Defs.Materials.Get(result.BestMaterial)?.IsRare == true)
                Play("collect", .26f, .85f, 2, pan * .3f);
        }

        internal void PlayImpact(string hit, float pan) =>
            Play(hit, hit is "earth" or "sand" ? .49f : .59f, 0, 2, pan * .45f);

        private bool BagLoaded(Agent agent) => agent.Backpack.FreeGrams < world.Defs.Materials.LightestMassGrams;

        private void WarnFull()
        {
            if (full) return;
            full = true;
            nextRefusal = Time.unscaledTime + .45f;
            Play("full", .53f, 1.3f, 2);
        }

        private void Sale(Agent agent, SaleReceipt receipt, Facility facility)
        {
            if (receipt.CellsSold <= 0) return;
            if (agent.IsPlayer)
            {
                Play("sale", .43f, .16f, 3);
                nextSale = Time.unscaledTime + .55f;
            }
            else if (Time.unscaledTime >= nextSale)
            {
                float gain = Proximity(agent.Motor.X, agent.Motor.Y, out float pan);
                if (gain < .14f) return;
                Play("sale", .24f * gain, 0, 0, pan);
                nextSale = Time.unscaledTime + 1.4f;
            }
        }

        private void Blast(double x, double y, float radius)
        {
            float gain = Proximity(x, y, out float pan);
            if (gain <= 0) return;
            // Several workers can set off a chain in the same shaft. Let the first
            // impact speak, then tuck the rest below the tail instead of stacking peaks.
            float elapsed = Time.unscaledTime - lastBlast;
            if (elapsed < .34f) return;
            lastBlast = Time.unscaledTime;
            duck = Mathf.Max(duck, gain);
            Play("blast", Mathf.Lerp(.105f, .25f, Mathf.InverseLerp(.4f, 1.2f, elapsed)) * gain, 0, 2, pan);
        }

        private void Failed(PlayerCommand command)
        {
            if (!command.Automatic) Cue("reject");
        }
        private void Clear() => Play("clear", .72f, 1.4f, 3);
        private void Notice(string key, string arg)
        {
            if (key == "toast.stage_clear") Clear();
            if (key == "toast.magma_player") Play("blast", .29f, .5f, 2);
        }
        private void StartDig()
        {
            ResetMotion();
            Play("depart", .41f, .3f, 3);
        }
        private void FinishDig(StageEnd why)
        {
            workerWeight = 0;
            Play(why == StageEnd.Returned ? "return" : "tired", .39f, .4f, 3);
        }

        private void Movement(PlayerAgent a, float dt)
        {
            AgentMotor m = a.Motor;
            double moved = m.DistanceTravelled - lastDistance;
            lastDistance = m.DistanceTravelled;
            if (m.Airborne) airTime += dt;
            else
            {
                if (airTime > .14f) Play("land", Mathf.Min(.52f, .25f + airTime * .38f), .16f, 1);
                airTime = 0;
            }
            bool ladder = a.Anim == AnimState.Ladder || a.Anim == AnimState.Climb;
            if (a.Anim == AnimState.Walk || ladder)
            {
                // One contact per complete climbing cycle, one per footstep on land.
                double pace = a.Anim == AnimState.Climb ? .5 : .4;
                stride += Math.Max(0, moved);
                if (stride >= pace)
                {
                    stride %= pace;
                    Play(ladder ? "rung" : "step", ladder ? .13f : .22f, ladder ? .22f : .12f, 1);
                }
            }
            else stride = 0;
            if (a.Throws != throws) Play("throw", .5f, .24f, 2);
            throws = a.Throws;
            if (a.IsSwinging && (!swinging || a.SwingTime < lastSwing))
                Play("swing", .23f, .115f, 1);
            swinging = a.IsSwinging;
            lastSwing = a.SwingTime;
            if (BagLoaded(a)) WarnFull();
            else if (a.Backpack.Fill01 < .94f) full = false;
            if (!depleted && a.StaminaFraction <= .15f) Play("tired", .38f, 4, 2);
            depleted = a.StaminaFraction <= .15f;
        }

        internal void Tick(float dt)
        {
            if (world == null) return;
            bool menu = host.MenuOpen;
            bool hub = world.StagePhase == StagePhase.Hub;
            bool panel = host.Hud.Front.SystemOpen;
            UpdateMusic(!menu && !hub);
            if (!menu && !host.IsPaused && !hub)
            {
                if (!world.Player.StageOut) Movement(world.Player, dt);
                if (workerWeight > 0 && Time.unscaledTime >= nextWorker)
                {
                    Play(workerHit, .17f * workerWeight, 0, 0, workerPan);
                    nextWorker = Time.unscaledTime + .3f;
                }
            }
            workerWeight = 0;
            if (revision != DeviceSettings.Revision)
            {
                revision = DeviceSettings.Revision;
                foreach (Voice v in voices) v.Source.volume = Effects * v.Gain;
            }
            float depth = Mathf.SmoothStep(0, 1, (float)(-world.Player.Motor.Y / 4.5));
            float wet = world.Environment.RainIntensity;
            float open = menu || hub ? 1 : 1 - depth;
            float lerp = 1 - Mathf.Exp(-Mathf.Min(dt,.1f) * 2.9f);
            duck = Mathf.MoveTowards(duck, 0, dt * 1.35f);
            float master = DeviceSettings.MasterVolume * .01f;
            float ambience = master * DeviceSettings.AmbienceVolume * .01f * (1 - .6f * duck);
            if (host.IsPaused || panel) ambience *= .58f;
            surfaceLevel = Mathf.Lerp(surfaceLevel, open * (menu ? .064f : .092f - .04f * wet), lerp);
            caveLevel = Mathf.Lerp(caveLevel, (1 - open) * .145f, lerp);
            rainLevel = Mathf.Lerp(rainLevel, menu ? 0 : open * wet * .125f, lerp);
            // Fade the brighter instrument with depth without restarting the phrase.
            float fade = 1 - Mathf.Exp(-Mathf.Min(dt, .1f) * 1.4f);
            keyLevel = Mathf.Lerp(keyLevel, menu ? .56f : hub ? .46f : .21f + open * .10f, fade);
            malletLevel = Mathf.Lerp(malletLevel, menu ? .38f : hub ? .31f : .042f + open * .16f, fade);
            wind.volume = surfaceLevel * ambience;
            cave.volume = caveLevel * ambience;
            rain.volume = rainLevel * ambience;
            float music = master * DeviceSettings.MusicVolume * .01f * (1 - duck * .21f);
            keys.volume = music * keyLevel;
            mallet.volume = music * malletLevel;
        }
    }
}
