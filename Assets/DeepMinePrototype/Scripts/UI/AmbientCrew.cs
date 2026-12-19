using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>Between shifts only the visual rigs run. They have no agent, motor, orders or mining job.</summary>
    internal sealed class AmbientCrew : MonoBehaviour
    {
        private sealed class Actor
        {
            public CharacterVisualRig Rig;
            public MenuMinerGraphic Graphic;
            public RectTransform[] Chips;
            public float Gait;
            public double LastX;
            public bool Placed;
            public Quaternion HeadPose;
        }

        // A lane runs from the centre outwards. The title uses the landscape's art pixels,
        // the hub uses metres on the floor near the player's actual resting place.
        private struct Lane
        {
            public double X, Y;
            public float Length;
            public int Direction;
            public bool Climbing;
        }

        private IGameUiHost host;
        private RectTransform layer;
        private bool title;
        private MinerPartAtlas atlas;
        private GameObject worldRigs;
        private readonly Actor[] actors = new Actor[4];
        private readonly Lane[] lanes = new Lane[2];
        private int count, hires = -1;
        private int width, height;
        private float clock;
        private RectTransform bubble, tail;
        private CanvasGroup opacity;
        private Text line;

        public static void Title(RectTransform scene, IGameUiHost host) => Create(scene, host, true);
        public static void Hub(RectTransform panel, IGameUiHost host) => Create(panel, host, false);

        private static void Create(RectTransform parent, IGameUiHost owner, bool title)
        {
            if (owner.Catalog == null || owner.Catalog.characterPrefabs == null) return;
            var rt = UiKit.Rect("Between shifts", parent);
            UiKit.Stretch(rt, 0, 0, 0, 0);
            UiKit.OwnCanvas(rt, false);
            var show = rt.gameObject.AddComponent<AmbientCrew>();
            show.layer = rt;
            show.host = owner;
            show.title = title;
            show.clock = title ? 14.4f : 5.1f;
            show.Cast();
            show.MakeBubble();
        }

        private void Cast()
        {
            if (!title)
            {
                var crew = host.World.Crew;
                hires = crew.Count;
                width = ViewSize.Width;
                height = ViewSize.Height;
                if (worldRigs != null)
                {
                    worldRigs.SetActive(false);
                    Destroy(worldRigs);
                }
                count = 0;
                if (crew.ActiveCount == 0) return;
                worldRigs = new GameObject("Off duty workers");
                lanes[0] = FindLane(-1);
                lanes[1] = FindLane(1);
                if (lanes[1].Length > lanes[0].Length) (lanes[0], lanes[1]) = (lanes[1], lanes[0]);
                int index = 0;
                for (int i = 0; i < lanes.Length; ++i)
                {
                    if (lanes[i].Length <= 0f) continue;
                    int places = lanes[i].Length >= 1.85f ? 2 : 1;
                    for (int j = 0; j < places; ++j)
                    {
                        while (index < hires && crew.Workers[index].Dismissing) index++;
                        if (index >= hires) return;
                        Add(i * 2 + j, crew.Workers[index++].Variant);
                    }
                }
                return;
            }
            Add(0, 2);
            Add(1, 5);
            Add(2, 3);
            Add(3, 6);
        }

        // Scan once when the shift ends. Prefer level, contiguous floors. Even in a
        // freshly opened shaft workers can travel on the same back wall as in play.
        private Lane FindLane(int side)
        {
            var nav = host.World.Nav;
            var player = host.World.Player.Motor;
            nav.NodeOfFoot(player.X, player.Y, out int x, out int y);
            float ppm = host.CameraCtl.PixelsPerCell * WorldConstants.CellsPerMeter;
            float half = width / (2f * ppm);
            // Keep boots above the controls. Stay a shoulder's width inside either edge.
            int end = Mathf.Clamp(Mathf.FloorToInt((half - .6f) * 10f), 15, 64);
            int bottom = Mathf.Clamp(Mathf.CeilToInt(((float)host.CameraCtl.HubRise - height * .29f / ppm) * 10f), -16, 0);
            var result = new Lane();
            float best = float.NegativeInfinity;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int dy = bottom; dy <= 6; dy++)
                {
                    int start = 0;
                    for (int d = 13; d <= end; ++d)
                    {
                        int nx = x + side * d;
                        bool fits = d < end && (pass == 0 ? nav.HasGround(nx, y + dy) : nav.IsValidNode(nx, y + dy));
                        if (fits)
                        {
                            if (start == 0) start = d;
                            continue;
                        }
                        if (start == 0) continue;
                        int width = d - start - 1;
                        float score = width - Mathf.Abs(dy) * .7f - start * .12f;
                        if (width > 3 && score > best)
                        {
                            best = score;
                            var foot = nav.FootOf(x + side * start, y + dy);
                            result = new Lane
                            {
                                X = foot.x, Y = foot.y, Direction = side,
                                Length = width * (float)WorldConstants.NavCellMeters, Climbing = pass != 0
                            };
                        }
                        start = 0;
                    }
                }
                if (result.Length > 0f) break;
            }
            return result;
        }

        private void Add(int slot, int variant)
        {
            var prefabs = host.Catalog.characterPrefabs;
            variant = Mathf.Clamp(variant, 1, 6);
            if (variant >= prefabs.Length || prefabs[variant] == null) return;
            if (atlas == null) atlas = new MinerPartAtlas(office: title);
            var a = new Actor();
            actors[slot] = a;
            count++;
            Transform parent = title ? layer : worldRigs.transform;
            a.Rig = Instantiate(prefabs[variant], parent).GetComponent<CharacterVisualRig>();
            a.Rig.UseDots(atlas, variant);
            a.Rig.ResetPose();
            a.Rig.SetTool(null, ToolStyle.Pickaxe);
            if (title)
            {
                var surface = UiKit.Rect("Miner in the yard", layer);
                UiKit.Stretch(surface, 0, 0, 0, 0);
                a.Graphic = surface.gameObject.AddComponent<MenuMinerGraphic>();
                a.Graphic.Bind(a.Rig);
                a.Chips = new RectTransform[4];
                for (int k = 0; k < a.Chips.Length; k++)
                {
                    var chip = UiKit.Icon(layer, null, 4f, k == 0 ? Theme.Bone : Theme.Amber);
                    a.Chips[k] = chip.rectTransform;
                }
            }
            else
            {
                RenderMaterials.ApplyLit(a.Rig);
                a.Rig.SetSortingOrder(200 + slot);
                a.Rig.transform.localScale = Vector3.one * (host.World.Defs.Balance.VisualScale * CharacterViewManager.WorkerScale);
            }
        }

        private void OnDisable()
        {
            if (worldRigs != null) worldRigs.SetActive(false);
        }

        private void OnEnable()
        {
            if (worldRigs != null) worldRigs.SetActive(true);
        }

        private void OnDestroy()
        {
            if (worldRigs != null) Destroy(worldRigs);
            atlas?.Dispose();
        }

        private void LateUpdate()
        {
            if (host == null) return;
            if (!title && (host.World.Crew.Count != hires || width != ViewSize.Width || height != ViewSize.Height))
            {
                System.Array.Clear(actors, 0, actors.Length);
                Cast();
            }
            if (count == 0)
            {
                opacity.alpha = 0f;
                return;
            }
            clock += UiTime.Delta;
            if (title)
            {
                atlas.RefreshEyes(Time.realtimeSinceStartupAsDouble);
                float pixel = layer.rect.height / 270f;
                // The native landscape spans 480x270. Keep the moving group on screen
                // when a narrower aspect ratio crops the edges of the landscape.
                float halfView = ((RectTransform)layer.parent.parent).rect.width / (2f * Mathf.Max(.01f, pixel));
                float reach = Mathf.Clamp(halfView - 120f, 42f, 96f);
                lanes[0] = new Lane { X = 145, Y = 58, Direction = -1, Length = reach };
                lanes[1] = new Lane { X = 335, Y = 58, Direction = 1, Length = reach };
            }
            bool speaking = false;
            for (int i = 0; i < 2; i++)
            {
                var lead = actors[i * 2];
                var other = actors[i * 2 + 1];
                if (lead == null) continue;
                float phase = clock + 9f * i;
                float t = phase % 18f;
                int round = Mathf.FloorToInt(phase / 18f) * 2 + i;
                bool exchange = t >= 4.55f && t < 9.4f;
                bool reply = t >= 7f;
                float beat = t - (reply ? 7f : 4.55f);
                bool talking = exchange && (!reply || other != null);
                bool still = DeviceSettings.ReduceMotion;
                float poseTime = still ? 6f : t;
                Pose(lead, lanes[i], poseTime, false, other == null, !still && talking && !reply ? beat : -1f, round);
                if (other != null) Pose(other, lanes[i], poseTime, true, false, !still && talking && reply ? beat : -1f, round);
                if (talking && host.BubblesEnabled &&
                    !(title && host is GameBootstrap game && game.Hud?.Front?.RelicRewardOpen == true))
                {
                    Say(reply ? other : lead, beat, round, reply, other == null);
                    speaking = true;
                }
            }
            if (!speaking) opacity.alpha = 0f;
        }

        // One miner works the near end while the other walks in. They trade a few
        // words, then switch jobs. A second group is half a cycle out of step.
        private void Pose(Actor a, Lane lane, float t, bool outer, bool solo, float beat, int round)
        {
            bool walking = false;
            float offset = 0f;
            float swing = 0f;
            int dir = lane.Direction;
            var state = AnimState.Idle;
            if (outer || solo)
            {
                float meet = solo ? 0f : Mathf.Min(lane.Length * .79f, title ? 32f : 1.65f);
                float walkTime = Mathf.Min(4.4f, (lane.Length - meet) / (title ? 16f : 1.05f));
                float away = t < 9.5f ? 1f - t / walkTime : (t - 9.5f) / walkTime;
                offset = Mathf.Lerp(meet, lane.Length, away);
                walking = away > 0f && away < 1f;
                if (t < 9.5f || t >= 14f) dir = -dir;
            }
            else if (t >= 9.5f)
            {
                float travel = Mathf.Min(lane.Length * .45f, title ? 24f : 1.6f);
                float duration = travel / (title ? 11f : .75f);
                float p = Mathf.Min(t - 9.5f, 18f - t) / duration;
                offset = travel * Mathf.Clamp01(p);
                walking = p < 1f;
                if (t >= 13.75f) dir = -dir;
            }
            if (walking) state = lane.Climbing ? AnimState.Climb : AnimState.Walk;
            float strikeTime = outer ? t - 14f : t;
            if (title && strikeTime >= 0f && strikeTime < 3.9f)
            {
                state = AnimState.Mine;
                swing = strikeTime / 1.3f % 1f;
            }
            double x = lane.X + lane.Direction * offset;
            float scale = host.World.Defs.Balance.VisualScale;
            var rig = a.Rig;
            var head = rig.Joint(RigJoint.Head);
            if (a.Placed)
            {
                float distance = (float)System.Math.Abs(x - a.LastX);
                // The title has only scenery actors, drawn on its own pixel grid.
                a.Gait = (a.Gait + distance / (title ? MinerPartAtlas.Ppu * .8f / scale : .8f * CharacterViewManager.WorkerScale)) % 1f;
                head.localRotation = a.HeadPose;
            }
            a.LastX = x;
            a.Placed = true;
            float pixel = layer.rect.height / 270f;
            if (title)
            {
                rig.transform.localPosition = new Vector3(((float)x - 240f) * pixel, ((float)lane.Y - 135f) * pixel, 0);
                rig.transform.localScale = Vector3.one * (pixel * MinerPartAtlas.Ppu);
            }
            else rig.transform.position = GameBootstrap.Origin.ToUnity(x, lane.Y, 0f);
            float impact = host.World.Defs.Balance.swingImpactFraction;
            if (title)
            {
                var mood = TitleMood(round, t, outer, strikeTime, impact, DeviceSettings.ReduceMotion);
                rig.SetOfficeExpression(mood, DeviceSettings.ReduceMotion);
            }
            rig.Pose(state, dir, a.Gait, (DeviceSettings.ReduceMotion ? 0f : clock) + (outer ? 1.36f : 0f), swing, impact, new Vector2(.89f, 0f));
            a.HeadPose = head.localRotation;
            if (beat >= 0f)
            {
                float nod = Mathf.Sin(beat * 12f) * Mathf.Exp(-beat * 2.2f) * 9f;
                head.localRotation = a.HeadPose * Quaternion.Euler(0, 0, -nod);
            }
            if (title)
            {
                a.Graphic.SetVerticesDirty();
                // A few chips bounce off the surface without changing a single terrain cell.
                float age = (swing - impact) * 1.3f;
                for (int k = 0; k < a.Chips.Length; k++)
                {
                    RectTransform chip = a.Chips[k];
                    float f = age / (.2f + .055f * k);
                    bool show = f >= 0f && f < 1f;
                    if (show != chip.gameObject.activeSelf) chip.gameObject.SetActive(show);
                    if (!show) continue;
                    float dx = (12f + (k - 1.5f) * f * 6f) * dir;
                    float dy = f * (1f - f) * (24f + 8f * k);
                    chip.anchoredPosition = (Vector2)rig.transform.localPosition + new Vector2(dx, dy) * pixel;
                    chip.sizeDelta = Vector2.one * pixel * (k == 0 ? 1.5f : 1f);
                }
            }
        }

        // The yard runs on the UI clock even while the mine is paused. Keep
        // the listener's response slightly behind each line, including when
        // captions are hidden. The six exchanges follow the order in Lines.
        private static MinerExpression TitleMood(int round, float t, bool outer, float strikeTime, float impact, bool still)
        {
            if (still) return outer ? MinerExpression.Normal : MinerExpression.Smile;
            if (t >= 4.55f && t < 9.4f)
            {
                if (outer && t < 4.95f) return MinerExpression.Normal;
                var (ask, listen, reply, reaction) = (round % (Lines.GetLength(0) / 2)) switch
                {
                    0 => (MinerExpression.Surprised, MinerExpression.Annoyed, MinerExpression.Smile, MinerExpression.Flustered),
                    1 => (MinerExpression.Tears, MinerExpression.Normal, MinerExpression.Proud, MinerExpression.Smile),
                    2 => (MinerExpression.Proud, MinerExpression.Surprised, MinerExpression.Smile, MinerExpression.Surprised),
                    3 => (MinerExpression.Smile, MinerExpression.Flustered, MinerExpression.Surprised, MinerExpression.Proud),
                    4 => (MinerExpression.Normal, MinerExpression.Sleepy, MinerExpression.Smile, MinerExpression.Smile),
                    _ => (MinerExpression.Smile, MinerExpression.Surprised, MinerExpression.Flustered, MinerExpression.Smile)
                };
                return outer ? (t < 7f ? listen : reply) : (t < 7.35f ? ask : reaction);
            }

            // One effort and release per three-swing work bout. The third
            // impact is the same instant the gold chips leave the ground.
            if (strikeTime >= 2.45f && strikeTime < 4.55f)
            {
                bool determined = ((round / 2 + (outer ? 1 : 0)) & 1) == 0;
                if (strikeTime < (2f + impact) * 1.3f)
                    return determined ? MinerExpression.Angry : MinerExpression.Annoyed;
                return determined ? MinerExpression.Proud : MinerExpression.Smile;
            }
            if (!outer && t >= 12.3f && t < 15.25f)
                return round % 3 == 0 ? MinerExpression.Proud : MinerExpression.Sleepy;
            return MinerExpression.Normal;
        }

        private void MakeBubble()
        {
            MineArt.SpeechSprites(out var paper, out var pointer);
            bubble = UiKit.Rect("Banter", layer);
            UiKit.Place(bubble, Vector2.zero, Vector2.zero, new Vector2(.5f, 0), Vector2.zero, Vector2.zero);
            opacity = bubble.gameObject.AddComponent<CanvasGroup>();
            opacity.blocksRaycasts = false;
            opacity.interactable = false;
            opacity.alpha = 0f;
            var body = bubble.gameObject.AddComponent<Image>();
            body.sprite = paper;
            body.type = Image.Type.Sliced;
            body.raycastTarget = false;
            tail = UiKit.Icon(bubble, pointer, 16f, Color.white).rectTransform;
            var middle = new Vector2(.5f, 0);
            UiKit.Place(tail, middle, middle, new Vector2(.5f, 1), new Vector2(0, 4), new Vector2(16, 14));
            line = UiKit.Line(bubble, "", Theme.F18, Theme.OnAmber, TextAnchor.MiddleCenter);
            line.raycastTarget = false;
            UiKit.Stretch(line.rectTransform, 12, 2, 12, 2);
        }

        private void Say(Actor speaker, float beat, int round, bool reply, bool alone)
        {
            int lang = (int)host.World.Defs.Loc.Current;
            string message = alone ? Solo[round % Solo.GetLength(0), lang]
                : Lines[round % (Lines.GetLength(0) / 2) * 2 + (reply ? 1 : 0), lang];
            if (line.text != message)
            {
                line.text = message;
                bubble.sizeDelta = new Vector2(Mathf.Ceil(line.preferredWidth) + 32f, 46f);
            }
            var head = speaker.Rig.transform.TransformPoint(0f, 2.12f, 0f);
            Vector2 size = layer.rect.size;
            Vector2 pos = title ? (Vector2)layer.InverseTransformPoint(head) + size * .5f
                : Vector2.Scale(host.CameraCtl.Cam.WorldToViewportPoint(head), size);
            float half = bubble.sizeDelta.x * .5f;
            float left = half + 14f, right = size.x - left;
            if (title)
            {
                // Speech never crosses the centre switchboard, even in English.
                if (pos.x > size.x * .5f) left = size.x * .5f + 232f + half;
                else right = size.x * .5f - 232f - half;
            }
            else if (pos.y > size.y - 265f || pos.y < 195f || pos.x < 0f || pos.x > size.x)
            {
                opacity.alpha = 0f;
                return;
            }
            float x = Mathf.Clamp(pos.x, left, right);
            bubble.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(pos.y) + 18f);
            tail.anchoredPosition = new Vector2(Mathf.Clamp(pos.x - x, 15f - half, half - 15f), 4f);
            opacity.alpha = Mathf.Clamp01(Mathf.Min(beat, 2.4f - beat) / .13f);
        }

        // Paired lines in Language order. These exchanges use no gameplay dialogue,
        // so an idle title cannot consume a conversation or reveal a later discovery.
        private static readonly string[,] Lines =
        {
            { "반짝이는 거 봤어?", "See that sparkle?", "今の光、見た？" },
            { "네 안전모잖아.", "That's your helmet.", "君のヘルメットだよ。" },
            { "간식 남았어?", "Any snacks left?", "おやつ、残ってる？" },
            { "반 나눠 먹자.", "Let's split mine.", "半分こしよう。" },
            { "여기 울려. 야호!", "Hear the echo? Hey!", "響くね。やっほー！" },
            { "야호오오!", "Heeey!", "やっほーー！" },
            { "더듬이에 흙 묻었어.", "Dirt on your feeler.", "触角に土がついてるよ。" },
            { "이제 어때?", "Gone now?", "もう取れた？" },
            { "퇴근하면 뭐 해?", "After work?", "仕事のあとは？" },
            { "달 보러 갈래.", "Moon watching.", "月を見に行くよ。" },
            { "아까 그 콧노래 뭐야?", "What were you humming?", "さっきの鼻歌、何？" },
            { "나도 몰라!", "No idea!", "僕も知らない！" }
        };

        private static readonly string[,] Solo =
        {
            { "잠깐 쉬어 갈까요?", "Quick break?", "ちょっと休みます？" },
            { "휴, 시원하다!", "Ah, nice and cool!", "ふう、涼しい！" },
            { "물 한 모금만요.", "Just a sip of water.", "お水をひと口だけ。" }
        };
    }
}
