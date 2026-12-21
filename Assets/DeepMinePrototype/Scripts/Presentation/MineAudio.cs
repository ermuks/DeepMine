using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>One sound stage for the lifetime of the bootstrap, including menu and save reloads.</summary>
    public sealed partial class MineAudio : MonoBehaviour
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

        // The effects are level matched before import. Give the player's pick,
        // discoveries and deliberate button presses a common reference level.
        // With -4 dBFS asset peaks, .96 effects + .35 music + .14 atmosphere
        // leave headroom even if all three user faders are set to 100%.
        private const float Foreground = .56f;
        private const float EffectsBudget = .96f;
        private const int InterfacePriority = 4;
        private static MineAudio current;
        private readonly Dictionary<string, Set> bank = new Dictionary<string, Set>();
        private readonly Voice[] voices = new Voice[16];
        private readonly System.Random random = new System.Random();
        private AudioSource wind, cave, rain, music;
        private GameBootstrap host;
        private GameWorld world;
        private float surfaceLevel, caveLevel, rainLevel, musicLevel, duck;
        private float airTime, lastSwing, nextWorker, nextSale, nextImpact, nextRefusal, lastBlast = -10f;
        private double lastDistance, stride;
        private int throws, revision, lastFind, specialFrame = -1;
        private MonoBehaviour hoverTarget;
        private float hoverDue, hoverAllowed;
        private bool swinging, full, depleted;
        private string workerHit;
        private float workerWeight, workerPan, caveWeight, cavePan;
        internal event Action<string, string> Played;

        private float Effects => .0001f * DeviceSettings.MasterVolume * DeviceSettings.EffectsVolume;

        // A short card settling on a wooden tray. Reuse only the attack of
        // our UI and wooden rung foley, without adding tones or a hard tail.
        internal static AudioClip DrawContact(int take)
        {
            var (contact,start,rung,woodStart)=take switch
            {
                0 => ("click_1",14,"rung_1",8),
                1 => ("click_2",13,"rung_2",7),
                2 => ("click_3",9,"rung_3",12),
                _ => ("toggle_1",11,"rung_2",8)
            };
            AudioClip top=Resources.Load<AudioClip>("MineSound/"+contact);
            AudioClip baseClip=Resources.Load<AudioClip>("MineSound/"+rung);
            if(top==null || baseClip==null || top.channels!=1 || baseClip.channels!=1 ||
                top.frequency!=baseClip.frequency) return null;
            float perMs=top.frequency*.001f;
            int length=Mathf.RoundToInt(56*perMs);
            float[] mix=new float[length], wood=new float[length];
            if(!top.GetData(mix,Mathf.RoundToInt(start*perMs)) ||
                !baseClip.GetData(wood,Mathf.RoundToInt(woodStart*perMs))) return null;
            float peak=0, power=0;
            for(int i=0;i<length;i++)
            {
                float fade=Mathf.Min(1f,Mathf.Min(i/(3.75f*perMs),(length-1-i)/(41*perMs)));
                float v=mix[i]=(mix[i]+.6f*wood[i])*fade*fade*(3-2*fade);
                power+=v*v;
                peak=Mathf.Max(peak,Mathf.Abs(v));
            }
            if(peak<=0) return null;
            float gain=Mathf.Min(.6f/peak,.09f/Mathf.Sqrt(power/(75*perMs)));
            for(int i=0;i<length;i++) mix[i]*=gain;
            var clip=AudioClip.Create("draw_"+(take+1),length,1,top.frequency,false);
            clip.SetData(mix,0);
            return clip;
        }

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

        private AudioSource Bed(string name)
        {
            var s = Source(name);
            if (GameBootstrap.HasArg("-dmEffectsOnly")) return s;
            s.loop = true;
            s.priority = 30;
            if (bank.TryGetValue(name, out Set set))
            {
                s.clip = set.Clips[0];
                s.Play();
            }
            else Debug.LogError("[DeepMine] Missing audio bed " + name);
            return s;
        }

        internal void Init(GameBootstrap owner, Camera camera)
        {
            current = this;
            host = owner;
            if (!camera.TryGetComponent<AudioListener>(out _))
                camera.gameObject.AddComponent<AudioListener>();
            LoadBank("MineSound");
            LoadBank("ShiftSound");
            var contacts=new Set();
            for(int i=0;i<4;i++)
            {
                var contact=DrawContact(i);
                if(contact!=null) contacts.Clips.Add(contact);
            }
            if(contacts.Clips.Count!=0) bank.Add("draw",contacts);
            for (int i = 0; i < voices.Length; i++) voices[i].Source = Source("Effect " + i);
            wind = Bed("surface");
            cave = Bed("cave");
            rain = Bed("rain");
            music = Bed("music");
        }

        private void LoadBank(string folder)
        {
            foreach (AudioClip clip in Resources.LoadAll<AudioClip>(folder))
            {
                string id = clip.name;
                int suffix = id.LastIndexOf('_');
                if (suffix > 0) id = id.Substring(0, suffix);
                if (!bank.TryGetValue(id, out Set set)) bank.Add(id, set = new Set());
                set.Clips.Add(clip);
            }
        }

        internal void Bind(GameWorld w)
        {
            StopOil();
            if (world != null)
            {
                world.Struck -= Strike;
                world.Terrain.CaveOpened -= OpenCave;
                world.Sold -= Sale;
                world.StageStarted -= StartDig;
                world.StageEnded -= FinishDig;
                world.DynamiteBlast -= Blast;
                world.Toast -= Notice;
                world.GoalReachedEvent -= Clear;
                world.Player.CommandFailed -= Failed;
                foreach (Voice v in voices)
                    if (v.Source != null && (w == null || v.Priority != InterfacePriority)) v.Source.Stop();
            }
            world = w;
            if (w == null) return;
            w.Struck += Strike;
            w.Terrain.CaveOpened += OpenCave;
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
            if(bank.TryGetValue("draw",out var contacts))
                foreach(var clip in contacts.Clips) Destroy(clip);
        }

        private void ResetMotion()
        {
            lastDistance = world.Player.Motor.DistanceTravelled;
            throws = world.Player.Throws;
            stride = airTime = workerWeight = caveWeight = 0;
            swinging = false;
            full = BagLoaded(world.Player);
            nextImpact = nextWorker = nextRefusal = nextSale = 0;
            lastFind = world.FindSerial;
            lastBlast = -10f;
            ResetShiftSounds();
            depleted = world.Player.StaminaFraction <= .15f;
        }

        // Only a real pointer crossing can schedule a brush. Brief passes across
        // a list, UI rebuilds under a stationary mouse and clicks stay quiet.
        internal static void EnterHover(MonoBehaviour target, UnityEngine.EventSystems.PointerEventData pointer)
        {
            if (current == null || pointer == null || pointer.dragging || pointer.delta.sqrMagnitude < .01f ||
                pointer.eligibleForClick || Time.unscaledTime < current.hoverAllowed || current.Effects <= 0) return;
            if (target is UiHoverTint && pointer.pointerEnter != null &&
                pointer.pointerEnter.GetComponentInParent<UiButtonFx>() != null) return;
            current.hoverTarget = target;
            current.hoverDue = Time.unscaledTime + .042f;
        }

        internal static void ExitHover(MonoBehaviour target)
        {
            if (current != null && current.hoverTarget == target) current.hoverTarget = null;
        }

        private void TickHover()
        {
            if (hoverTarget == null || Time.unscaledTime < hoverDue) return;
            var target = hoverTarget;
            hoverTarget = null;
            if (!target.isActiveAndEnabled) return;
            if (target is UiButtonFx button && (!button.Hover || button.Down ||
                !button.Owner.Interactable || !button.Owner.Button.IsInteractable())) return;
            if (target is UiHoverTint row && !row.Hover) return;
            if (Play("hover", .165f, .105f, 1)) hoverAllowed = Time.unscaledTime + .105f;
        }

        // The semantic action runs before the shared button listener. One click, one sound.
        public static void Cue(string id) => Cue(id,1f);

        internal static void Cue(string id,float strength)
        {
            if (current == null) return;
            current.hoverTarget = null;
            current.hoverAllowed = Time.unscaledTime + .11f;
            if (id == "click" && current.specialFrame == Time.frameCount) return;
            float gain = id switch
            {
                "click" or "toggle" or "paper" => .48f,
                "draw" => .27f,
                "train" or "meal" => .43f,
                "join" or "forge" or "bathe" => .49f,
                "reject" => .46f,
                "skills" or "resumes" or "crew" or "atlas" or "journal" or "open" or "back" => .53f,
                _ => Foreground
            };
            float gap=id=="draw" ? .05f : id=="toggle" ? .14f : .065f;
            current.Play(id,gain*Mathf.Clamp01(strength),gap,InterfacePriority);
        }

        private bool Play(string id, float volume, float cooldown, int priority, float pan = 0)
        {
            if (priority >= 3) specialFrame = Time.frameCount;
            float effects = VoiceLevel;
            if (effects <= 0 || !bank.TryGetValue(id, out Set set)) return false;
            float now = Time.unscaledTime;
            if (now < set.Next) return false;
            // A held dig can fail both at the cursor and on contact with the wall.
            if (id == "reject" || id == "blocked")
            {
                if (now < nextRefusal) return false;
                nextRefusal = now + .45f;
            }
            int slot = ReserveVoice(priority, volume, effects);
            if (slot < 0) return false;
            set.Next = now + cooldown;
            bool material = id is "earth" or "sand" or "softrock" or "stone" or "ore" or "chip";
            AudioClip clip;
            if (material || id is "draw" or "cart" or "train") clip = set.DrawImpact(random);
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
            src.pitch = id is "draw" or "promote" or "reservoir" ? 1f : 1f + variation * (float)(2 * random.NextDouble() - 1);
            src.volume = effects * volume;
            src.Play();
            Played?.Invoke(id, clip.name);
            return true;
        }

        // Limit the sum of active gains, including simultaneous callbacks in one
        // simulation burst. Workers and movement yield first. Older tails only
        // get quieter, so they cannot surge back when the newest voice ends.
        private int ReserveVoice(int priority, float gain, float effects)
        {
            int free = -1, replace = -1;
            float active = 0;
            for (int i = 0; i < voices.Length; ++i)
            {
                ref Voice voice = ref voices[i];
                if (!voice.Source.isPlaying)
                {
                    voice.Gain = 0;
                    if (free < 0) free = i;
                    continue;
                }
                active += voice.Gain;
                if (voice.Priority < priority && (replace < 0 || voice.Gain < voices[replace].Gain))
                    replace = i;
            }
            if (free < 0)
            {
                if (replace < 0 || priority < 2) return -1;
                free = replace;
                active -= voices[free].Gain;
            }
            if (active + gain <= EffectsBudget) return free;
            if (priority < 2) return -1;
            float trim = (EffectsBudget - gain) / active;
            for (int i = 0; i < voices.Length; ++i)
            {
                if (i == free || voices[i].Gain == 0) continue;
                voices[i].Gain *= trim;
                voices[i].Source.volume = effects * voices[i].Gain;
            }
            return free;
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

        // Prefer the exact point that broke, even at the edge of a thin ore vein.
        // Fall back to family totals when the centre was empty or protected.
        public static string DominantImpact(StrikeResult result, MaterialDatabase materials)
        {
            if (result.Removed <= 0) return "blocked";
            if (result.ImpactMaterial != WorldConstants.Air)
                return Impact(materials.Get(result.ImpactMaterial));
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

        // A worker or a blast can breach a cave without a targeted find.
        // Keep only the nearest opening until the triggering strike has had a
        // chance to identify a geode or announce the same cavern directly.
        private void OpenCave(long minX, long minY, long maxX, long maxY)
        {
            if (host.MenuOpen || world.StagePhase == StagePhase.Hub) return;
            double x = Math.Max(minX * WorldConstants.CellSize, Math.Min(maxX * WorldConstants.CellSize, RenderView.CullX));
            double y = Math.Max(minY * WorldConstants.CellSize, Math.Min(maxY * WorldConstants.CellSize, RenderView.CullY));
            float weight = Proximity(x, y, out float pan);
            if (weight <= caveWeight) return;
            caveWeight = weight;
            cavePan = pan;
        }

        // A scan, a hover or a missed swing never announces a discovery.
        // The simulation advances FindSerial once per successful player find,
        // including a spring at the end of a wet fracture.
        public static string Discovery(DigFind find) => find.Kind switch
        {
            FindKind.Vein => "vein",
            FindKind.Seam => find.Side.Wet ? "wet" : "seam",
            FindKind.Spring => "spring",
            FindKind.Cavern => "cavern",
            FindKind.Fossil => "fossil",
            FindKind.Crystal => "crystal",
            FindKind.Oil => "oil",
            FindKind.Partition => "partition",
            _ => null
        };

        private void Strike(Agent agent, MiningShape shape, StrikeResult result)
        {
            float now = Time.unscaledTime;
            bool discovery = agent.IsPlayer && lastFind != world.FindSerial;
            if (discovery) lastFind = world.FindSerial;
            if (!FieldAudible) return;
            if (!discovery && (agent.IsPlayer ? now < nextImpact : now < nextWorker)) return;
            double x = (shape.CenterX + .5) * WorldConstants.CellSize;
            double y = (shape.CenterY + .5) * WorldConstants.CellSize;
            float weight = Proximity(x, y, out float pan);
            if (!agent.IsPlayer)
            {
                if (weight <= workerWeight || result.Removed <= 0) return;
                // Only the closest worker in this interval. StrikeResult itself is reused.
                workerWeight = weight;
                workerHit = DominantImpact(result, world.Defs.Materials);
                workerPan = pan;
                return;
            }

            // One discovery sound takes the place of the usual layered impact
            // and rare-material pickup. Never let rapid ordinary hits hide it.
            string find = discovery && result.Removed > 0 ? Discovery(world.LastFind) : null;
            if (find is "cavern" or "crystal") caveWeight = 0;
            bool announced = find != null && Play(find, Foreground, find == "cavern" ? 1.2f : .28f, 2, pan * .45f);
            if (!announced && now < nextImpact) return;
            nextImpact = now + (announced ? .20f : .12f);
            nextWorker = Mathf.Max(nextWorker, now + .25f);
            workerWeight = 0;
            bool capacity = result.CapacityBlocked > 0 || BagLoaded(agent);
            if (result.Removed > 0)
            {
                if (!announced) PlayerImpact(DominantImpact(result, world.Defs.Materials), pan, now);
            }
            else if (!capacity) Play("blocked", .46f, 0, 2, pan * .45f);

            if (capacity) pendingFull = true;
            else if (!announced && result.MassAdded > 0 && world.Defs.Materials.Get(result.BestMaterial)?.IsRare == true)
                Play("collect", .35f, .85f, 1, pan * .3f);
        }

        internal void PlayImpact(string hit, float pan) =>
            Play(hit, Foreground, 0, 2, pan * .45f);

        private bool BagLoaded(Agent agent) => world.StageRules ? agent.Backpack.IsFull :
            agent.Backpack.FreeGrams < world.Defs.Materials.LightestMassGrams;

        private void WarnFull()
        {
            // A return already settles the remaining load at the office.
            if (full || world.ReturningToPost) return;
            full = true;
            nextRefusal = Time.unscaledTime + .45f;
            Play("full", .43f, 1.3f, 2);
        }

        private void Sale(Agent agent, SaleReceipt receipt, Facility facility)
        {
            if (receipt.CellsSold <= 0) return;
            if (agent.IsPlayer)
            {
                pendingFull = false;
                full = false;
                playerSale = true;
                nextSale = Mathf.Max(nextSale, Time.unscaledTime + .55f);
            }
            else WorkerSale(agent);
        }

        private void Blast(double x, double y, float radius)
        {
            if (!FieldAudible) return;
            float gain = Proximity(x, y, out float pan);
            if (gain <= 0) return;
            // On accelerated shifts, keep closely spaced blasts below the first one.
            float elapsed = Time.unscaledTime - lastBlast;
            if (elapsed < .34f) return;
            lastBlast = Time.unscaledTime;
            duck = Mathf.Max(duck, gain);
            Play("blast", Mathf.Lerp(.30f, .52f, Mathf.InverseLerp(.4f, 1.2f, elapsed)) * gain, 0, 2, pan);
        }

        private void Failed(PlayerCommand command)
        {
            if (!command.Automatic) Cue("reject");
        }
        private void Clear() => Play("clear", Foreground, 1.4f, 3);
        private void Notice(string key, string arg)
        {
            switch (key)
            {
                case "toast.stage_clear": Clear(); break;
                case "toast.stage_down":
                case "toast.magma_player":
                    if (!host.MenuOpen && !oilPlaying) Play("magma", .47f, 1.25f, 2);
                    break;
                case "toast.oil_field": Play("reservoir", Foreground, 1.4f, 3); break;
            }
        }
        private void StartDig()
        {
            ResetMotion();
            Play("depart", .53f, .3f, 3);
        }
        private void FinishDig(StageEnd why)
        {
            workerWeight = 0;
            string id = why == StageEnd.Returned ? "return" : why == StageEnd.Collapsed ? "magma" : "tired";
            Play(id, .53f, .4f, 3);
        }

        private void Movement(PlayerAgent a, float dt)
        {
            AgentMotor m = a.Motor;
            double moved = m.DistanceTravelled - lastDistance;
            lastDistance = m.DistanceTravelled;
            if (m.Airborne) airTime += dt;
            else
            {
                if (airTime > .14f) Play("land", Mathf.Min(.42f, .25f + airTime * .30f), .16f, 1);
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
                    Play(ladder ? "rung" : "step", .24f, ladder ? .22f : .16f, 1);
                }
            }
            else stride = 0;
            if (a.Throws != throws) Play("throw", .38f, .24f, 2);
            throws = a.Throws;
            if (a.IsSwinging && (!swinging || a.SwingTime < lastSwing) && Time.unscaledTime >= nextImpact)
            {
                // At high speeds the next wind-up can overlap the last impact.
                bool rapid = Time.unscaledTime - lastPlayerBeat < .30f;
                Play("swing", rapid ? .13f : .19f, rapid ? .38f : .145f, 1);
            }
            swinging = a.IsSwinging;
            lastSwing = a.SwingTime;
            if (pendingFull || BagLoaded(a)) WarnFull();
            else if (a.Backpack.Fill01 < .94f) full = false;
            if (!depleted && a.StaminaFraction <= .15f) Play("tired", .43f, 4, 2);
            depleted = a.StaminaFraction <= .15f;
        }

        internal void Tick(float dt)
        {
            if (world == null) return;
            TickHover();
            bool menu = host.MenuOpen;
            bool hub = world.StagePhase == StagePhase.Hub;
            bool panel = host.Hud.Front.SystemOpen;
            TickDeliveries();
            if (FieldAudible && !host.IsPaused)
            {
                if (!world.Player.StageOut && !world.Player.StageHidden) Movement(world.Player, dt);
                if (caveWeight > 0 && Play("cavern", Foreground * caveWeight, 1.2f, 2, cavePan))
                    nextWorker = Time.unscaledTime + .35f;
                if (workerWeight > 0 && Time.unscaledTime >= nextWorker) WorkerImpact();
            }
            pendingFull = false;
            workerWeight = caveWeight = 0;
            TickOilMix(dt, menu || panel);
            if (revision != DeviceSettings.Revision)
            {
                revision = DeviceSettings.Revision;
                foreach (Voice v in voices) v.Source.volume = VoiceLevel * v.Gain;
            }
            double listenerY = world.DispatchOnly ? RenderView.CullY : world.Player.Motor.Y;
            float depth = Mathf.SmoothStep(0, 1, (float)(-listenerY / 4.5));
            float wet = menu ? 0 : Mathf.Clamp01(world.Environment.RainIntensity);
            float open = menu || hub ? 1 : 1 - depth;
            float lerp = 1 - Mathf.Exp(-Mathf.Min(dt,.1f) * 2.9f);
            duck = Mathf.MoveTowards(duck, 0, dt * 1.35f);
            float master = DeviceSettings.MasterVolume * .01f;
            float ambience = master * DeviceSettings.AmbienceVolume * .01f * (1 - .6f * duck) * (1 - .8f * oilBlend);
            if (host.IsPaused || panel) ambience *= .58f;
            surfaceLevel = Mathf.Lerp(surfaceLevel, open * (menu ? .105f : .125f - .105f * wet), lerp);
            caveLevel = Mathf.Lerp(caveLevel, (1 - open) * .09f, lerp);
            rainLevel = Mathf.Lerp(rainLevel, open * wet * .115f, lerp);
            // One continuous streaming timeline survives UI changes, rebinding
            // and speed changes. Only its level moves between mine and surface.
            float fade = 1 - Mathf.Exp(-Mathf.Min(dt, .1f) * 1.4f);
            musicLevel = Mathf.Lerp(musicLevel, menu ? .35f : hub ? .33f : .29f + open * .025f, fade);
            wind.volume = surfaceLevel * ambience;
            cave.volume = caveLevel * ambience;
            rain.volume = rainLevel * ambience;
            music.volume = musicLevel * master * DeviceSettings.MusicVolume * .01f * (1 - duck * .15f) * (1 - oilBlend);
        }
    }
}
