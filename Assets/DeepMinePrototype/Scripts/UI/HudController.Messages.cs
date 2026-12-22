using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static Sprite speechPaper, speechPointer;

        internal static void SpeechSprites(out Sprite body, out Sprite tail)
        {
            if (speechPaper == null || speechPointer == null)
            {
                const int ink = 0x181724, paper = 0xfff3d7, shadow = 0xe4bc88;
                Grid panel = new Grid(24, 24);
                for (int y = 0; y < 24; y++)
                for (int x = 0; x < 24; x++)
                {
                    int u = Mathf.Min(x, 23 - x);
                    int v = Mathf.Min(y, 23 - y);
                    if (!Inside(u, v, 0, 3)) continue;
                    int c = !Inside(u, v, 2, 2) ? ink : y >= 20 ? shadow : y < 4 ? 0xfffcf0 : paper;
                    panel.Dot(x, y, c);
                }
                speechPaper = panel.Sprite("SpeechPaper", 8);
                Grid pointer = new Grid(16, 14);
                for (int i = 0; i < 7; i++)
                {
                    int inset = 2 * (i / 2);
                    pointer.Box(inset, i * 2, 16 - 2 * inset, 2, ink);
                    pointer.Box(inset + 2, i * 2, 12 - 2 * inset, 2, i >= 4 ? shadow : paper);
                }
                speechPointer = pointer.Sprite("SpeechPointer", 0);
            }
            body = speechPaper;
            tail = speechPointer;
        }
    }

    /// <summary>
    /// What the game says in passing. One event, one channel: a number that floats up where it happened, a badge on
    /// the rail, or a toast above the tool switch (at most three, the same subject updated in place instead of
    /// stacked). Also handles speech bubbles in the world.
    /// </summary>
    public sealed partial class HudController
    {
        private const int MaxToasts = 3;
        private const int MaxBubbles = 8;
        // Speech bubbles (critique round 3, C1): at most two on screen (a shown one keeps its slot until its line ends,
        // free slots go to the speakers nearest the middle of the screen; round 4, W5), kept between the chip row and the
        // bottom row and left of the rail, at most 360 wide and two lines, faded out where they would touch an open
        // sheet, popover, menu or question; the same line of the same worker is not shown again for ten minutes of game
        // time, nor the same words of another worker within ten seconds. All of it on the display side: the dialogue
        // itself is unchanged.
        private const int BubblesShown = 2;
        private const float BubbleMaxWidth = 360f;
        private const float BubblePadX = 14f;
        private const float BubblePadTop = 10f;
        private const float BubblePadBottom = 12f;
        private const float BubbleTail = 10f;
        private const float BubbleFade = 0.08f;
        private const float BubbleTop = Theme.Edge + 64f + Theme.S8;
        /// <summary>Space around speech and the speed it settles back to the speaker once clear.</summary>
        private const float BubbleGap = 6f;
        private const float BubbleLiftSpeed = 1500f;
        private const double BubbleRepeatSeconds = 600.0;
        /// <summary>The top of the figure as drawn (feelers included), as a share of the body's height.</summary>
        private const float HelmetTop = CharacterViewManager.HelmetTop;
        /// <summary>A worker's number starts this far above the helmet (C2: it was drawn over the body).</summary>
        private const float WorkerFloatRaise = 8f + 8f;
        private const int MaxFloats = 28;
        /// <summary>Float slots only my miner's numbers may take: a busy crew never fills the list up for them (P3).</summary>
        private const int FloatsForMe = 6;
        /// <summary>Quiet "+31 돌" numbers of workers on screen at once, and how far apart they keep (canvas units).</summary>
        private const int MaxWorkerFloats = 6;
        private const float WorkerFloatApart = 160f;
        /// <summary>One number per worker at most this often (S11).</summary>
        private const float WorkerFloatEvery = 2f;
        /// <summary>Workers' sales at one sale point are summed and said once per this long (P3).</summary>
        private const float SaleGather = 0.75f;
        /// <summary>A sale point's money: seconds on screen, its sway (px either way, swings per second), and the share of its life before it starts to fade.</summary>
        private const float SaleFloatLife = 2.6f;
        private const float SaleSwayPixels = 5f;
        private const float SaleSwayPerSecond = 0.8f;
        private const float SaleFadeFrom = 0.35f;
        private const int MaxSalePoints = 8;
        private const float WorkerFloatMinPixelsPerCell = 1f;
        private const float ToastHeight = 42f;
        /// <summary>Two lines (a host sentence split at " · ", or a long one wrapped): critique round 4, T1.</summary>
        private const float ToastTallHeight = 66f;
        private const float ToastGap = 8f;
        private const float ToastBase = Theme.Edge + ToolDockHeight + Theme.S8 + HintHeight + Theme.S8;
        private const float ToastLife = 3f;
        /// <summary>
        /// A newcomer and the stack's answer start on one frame (critique round 3, E9): it fades in rising 8 px while the
        /// others move up and every toast takes the new width, all in 140 ms, fast at first.
        /// </summary>
        private const float ToastIn = 0.14f;
        private const float ToastOut = 0.18f;
        private const float ToastRise = 8f;
        private const float ToastDrop = 6f;
        private const float ToastTextX = Theme.S12 + Theme.IconInline + Theme.S8;
        /// <summary>Every toast up takes the widest one's width, up to this (H14; 560 since round 4, T1).</summary>
        private const float ToastMaxWidth = 560f;
        /// <summary>The sentence's column at most: a longer sentence wraps to a second line (T1: it ran past the surface).</summary>
        private const float ToastTextMax = ToastMaxWidth - ToastTextX - Theme.S16;
        /// <summary>A newcomer stays this far under the toast it pushes up while both move (critique round 4, H5).</summary>
        private const float ToastNewcomerGap = 6f;
        // Speech bubbles: the same words from another speaker within ten seconds are left unsaid (W5).
        private const int RecentLines = 8;
        private const float RecentLineSeconds = 10f;
        // Floats stay inside this box (critique round 4, W4): from the chip row's band to the bottom row, left of the rail.
        private const float FloatTop = 102f;
        private const float FloatHalfHeight = 10f;
        /// <summary>From this zoom on (screen pixels per 1 cm cell) the floats are 15 px, below it 13 px (W4).</summary>
        private const float FloatLargeFromPixelsPerCell = 3f;
        private const float FloatThrottle = 1.5f;
        private const int FloatSize = Theme.F18;
        // What ShowToast(text, colour) does with a text it recognises (the host only hands over finished sentences).
        private const int PolicySilent = 1;
        private const int PolicyRecallLocked = 2;
        private const int PolicyFloat = 3;
        private const int PolicyRecalled = 5;

        private sealed class Toast
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            /// <summary>The surface, which takes a new width with moves and scales only (UiKit.Frame).</summary>
            public UiKit.Frame Face;
            /// <summary>Icon, sentence and count: they ride the left edge while the width changes.</summary>
            public RectTransform Content;
            /// <summary>Just taken: its first width is set at once (it is still invisible).</summary>
            public bool Fresh;
            /// <summary>Coming in at the bottom of the stack: it keeps under the toast it pushes up (H5).</summary>
            public bool Entering;
            public Image Icon;
            /// <summary>A second picture between the glyph and the words (a recruit stage's ore); made when first needed.</summary>
            public Image Icon2;
            public Text Text;
            /// <summary>The second line of a host sentence split at " · ": 13 px Mid (T1).</summary>
            public Text Sub;
            public Text Times;
            /// <summary>36, or 52 with two lines.</summary>
            public float Height = ToastHeight;
            /// <summary>Where it was last sent in the stack (its bottom, from the stack's base).</summary>
            public float TargetY;
            public string Key;
            public string Shown;
            public int Count;
            public int Slot;
            public float Age;
            /// <summary>How far right of the stack's middle it sits (0 since all toasts share one width; kept for the moves).</summary>
            public float Shift;
            /// <summary>The width its sentence (and "×2") needs; the stack takes the widest of these.</summary>
            public float Natural;
            public bool Active;
            public bool Leaving;
        }

        /// <summary>What workers sold at one sale point since its last number.</summary>
        private sealed class SaleSum
        {
            public Facility F;
            public double X;
            public double Y;
            public long Amount;
            public float Since;
        }

        private sealed class Bubble
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public Image Body;
            public Image Tail;
            public Text Text;
            public int SpeakerId;
            public int Conversation;
            public float Remaining;
            public float Width;
            public float Height;
            /// <summary>Wanted on screen this frame (kept, or admitted as one of the two nearest the middle; touching nothing).</summary>
            public bool Shown;
            /// <summary>Shown and still speaking where it may be seen: it keeps its slot until its line ends (W5).</summary>
            public bool Keep;
            /// <summary>Not shown, speaking, over the screen and touching nothing: it may take a free slot.</summary>
            public bool Candidate;
            public float Distance;
            public Vector2 At;
            public float HeadX;
            /// <summary>When it came on screen: of two that touch, the later one goes up (W7).</summary>
            public float Since;
            /// <summary>How far it is up over the one before it now, and whether it was placed in this frame's pass.</summary>
            public float Lift;
            public bool Placed;
        }

        private sealed class FloatText
        {
            public Text Text;
            public double X;
            public double Y;
            public float Age;
            public float Life;
            /// <summary>A worker's quiet number (13 px): counted, kept apart from the others, one per worker.</summary>
            public bool Small;
            /// <summary>A sale point's money: green, swaying gently as it rises, fading out over most of its life.</summary>
            public bool Sway;
            public int Owner;
            public long TransferredGrams;
            public MaterialDef NamedMaterial;
            public Vector2 At;
            /// <summary>Half its width: it is kept that far inside the 24 px safe margin (M2).</summary>
            public float Half;
            /// <summary>Canvas units above its spot (a worker's number starts above the helmet, C2).</summary>
            public float Raise;
            /// <summary>Pictures before the word (a block's cause: tool, or lock and ore); made when first needed.</summary>
            public Image IconA;
            public Image IconB;
            /// <summary>A dark plate behind a block's word (it stands over buildings and faces); a sibling drawn before the text.</summary>
            public Image Plate;
            public Image PlateEdge;
            public float PlateX;
        }

        private readonly Toast[] toasts = new Toast[MaxToasts];
        private RectTransform toastRoot;
        private readonly Dictionary<string, int> toastPolicy = new Dictionary<string, int>();
        private readonly Dictionary<string, string> toastFloatKey = new Dictionary<string, string>();
        private readonly Dictionary<string, float> floatShownAt = new Dictionary<string, float>();
        private bool packFullFloatShown;

        private readonly List<Bubble> bubbles = new List<Bubble>();
        private readonly Dictionary<long, double> bubbleSaid = new Dictionary<long, double>();
        private readonly List<long> bubbleSaidOld = new List<long>();
        // The words of the last bubbles that came on screen, who said them and when (interface time): W5.
        private readonly string[] recentLines = new string[RecentLines];
        private readonly int[] recentSpeakers = new int[RecentLines];
        private readonly float[] recentAt = new float[RecentLines];
        private int recentNext;
        // Where the open sheet, popovers and menu are this frame (canvas units from the bottom left), for the bubbles.
        private readonly Rect[] blockers = new Rect[8 + MaxToasts + 1 + MaxFloats + MaxBubbles];
        private int blockersUsed;
        private readonly List<FloatText> floats = new List<FloatText>();
        private readonly Stack<FloatText> floatPool = new Stack<FloatText>();
        private readonly Dictionary<int, float> workerFloatAt = new Dictionary<int, float>();
        private readonly SaleSum[] saleSums = new SaleSum[MaxSalePoints];
        private int saleSumsUsed;
        private Sprite bubbleBody;
        private Sprite bubbleTail;

        // ------------------------------------------------------------------ build

        private void BuildToasts()
        {
            toastRoot = UiKit.Rect("Toasts", root);
            Vector2 anchor = w.StageRules ? Vector2.zero : new Vector2(.5f,0f);
            UiKit.Place(toastRoot, anchor, anchor, anchor,
                new Vector2(w.StageRules ? Theme.Edge + ToastMaxWidth * .5f : 0, ToastBase), Vector2.zero);
            // Own canvas: a message that comes, goes or fades re-batches the messages, not the HUD blocks.
            UiKit.OwnCanvas(toastRoot, false);
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast t = new Toast();
                t.Rt = UiKit.Rect("Toast", toastRoot);
                UiKit.Place(t.Rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(200f, ToastHeight));
                t.Group = t.Rt.gameObject.AddComponent<CanvasGroup>();
                // A message never takes a click or a drag meant for the mine.
                t.Group.blocksRaycasts = false;
                t.Group.interactable = false;
                t.Face = w.StageRules
                    ? UiKit.MakeFrame(t.Rt, 6, MineArt.Paint(0x2b1d30), MineArt.Paint(0x150f20), false, MineArt.Paint(0x91513e))
                    : UiKit.MakeFrame(t.Rt, 8, Theme.Ink900, true, false);
                t.Face.SetSize(new Vector2(200f, ToastHeight), 0f);
                t.Content = UiKit.Rect("Content", t.Rt);
                UiKit.Place(t.Content, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(-100f, 0f), new Vector2(0f, ToastHeight));
                t.Icon = UiKit.Icon(t.Content, null, Theme.IconInline, Color.white);
                UiKit.TopLeft(t.Icon.rectTransform, Theme.S12, (ToastHeight - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
                t.Text = UiKit.Lift(UiKit.Line(t.Content, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
                // A sentence longer than the column wraps to a second line (T1), never past the surface.
                t.Text.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.Text.verticalOverflow = VerticalWrapMode.Truncate;
                UiKit.TopLeft(t.Text.rectTransform, ToastTextX, 0f, 100f, ToastHeight);
                t.Sub = UiKit.Lift(UiKit.Line(t.Content, "", Theme.F18, Theme.Mid, TextAnchor.MiddleLeft));
                t.Sub.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.Sub.verticalOverflow = VerticalWrapMode.Truncate;
                t.Sub.gameObject.SetActive(false);
                // "×2": its own label right of the sentence, white underneath so it can pop in Bone and settle in Mid.
                t.Times = UiKit.Lift(UiKit.Bold(t.Content, "", Theme.F13, Color.white, TextAnchor.MiddleCenter));
                t.Times.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.Times.canvasRenderer.SetColor(Theme.Mid);
                t.Times.gameObject.SetActive(false);
                t.Rt.gameObject.SetActive(false);
                toasts[i] = t;
            }
            // The rail's "new applicant" signal lives with the messages: it is one (HudController.RecruitSignal).
            BuildRecruitSignal();
        }

        /// <summary>
        /// The sentences the host sends through ShowToast that are no longer toasts: the return (the view jumps there),
        /// the locked return (its button answers) and ground that cannot be dug (a word at the spot).
        /// </summary>
        private void BuildToastPolicy()
        {
            toastPolicy[loc.T("toast.recalled")] = PolicyRecalled;
            toastPolicy[loc.T("toast.recall_locked")] = PolicyRecallLocked;
            string[] spot = { "fail.too_hard", "fail.foundation", "fail.not_exposed" };
            for (int i = 0; i < spot.Length; i++)
            {
                string text = loc.T(spot[i]);
                toastPolicy[text] = PolicyFloat;
                toastFloatKey[text] = spot[i];
            }
        }

        // ------------------------------------------------------------------ events

        /// <summary>Height above the feet where speech bubbles and floating texts sit: just over the helmet.</summary>
        private double AboveHead
        {
            get { return host.World.Defs.Balance.agentHeightMeters + 0.2; }
        }

        private void OnWorldToast(string key, string arg)
        {
            switch (key)
            {
                case "toast.resume":
                    // An applicant: the badge on the rail counts them (and swells when one arrives).
                    return;
                case "toast.rescued":
                    ShowCounted("rescued", "toast.rescued_n", Theme.Info);
                    return;
                default:
                    // Milestones (hiring opened, the crew's first lift / sale point / bridge, the oil field) are good news.
                    bool milestone = key == "toast.recruit_unlocked" || key == "toast.oil_field" || key == "toast.oil_sold" || key.StartsWith("toast.auto_first", StringComparison.Ordinal);
                    ShowToast(key, arg != null ? loc.F(key, arg) : loc.T(key), milestone ? Theme.Positive : Theme.Info);
                    return;
            }
        }

        private void OnCommandFailed(PlayerCommand c)
        {
            string key = c.FailKey;
            if (key == "fail.too_hard" || key == "fail.foundation" || key == "fail.not_exposed" || key == "fail.bridge" || key == "fail.no_ground" || (c.Aimed && key == "fail.unreachable"))
            {
                RefuseDig(key, c.CellX, c.CellY);
                return;
            }
            ShowToast(key, loc.T(key), key == "fail.target_gone" || key == "fail.backpack_empty" ? Theme.Info : Theme.Danger);
        }

        /// <summary>
        /// A dig refused: a short word at the cell that refused it (the stage's lock with its pickaxe for ground under the
        /// floor), at most once per FloatThrottle per reason, never a toast: clicking again and again adds nothing.
        /// </summary>
        public void RefuseDig(string key, long cellX, long cellY)
        {
            if (key == "fail.too_hard" && BlockFloat(true, 1, 0, cellX, cellY))
            { return; }
            FailFloat(key, (cellX + 0.5) * WorldConstants.CellSize, (cellY + 0.5) * WorldConstants.CellSize + 0.1);
        }

        // Group consecutive vein strikes independently of mining speed.
        private const float VeinLife = 1.15f;
        private Text veinIncome;
        private System.Numerics.BigInteger veinTotal;
        private double veinX, veinY;
        private float veinStart, veinHalf, veinSide;

        private void OnVeinPaid(double x, double y, SaleReceipt receipt)
        {
            if (receipt.CellsSold <= 0) return;
            if (!chromeVisible || host.MenuOpen || stageHub) return;
            if (veinIncome == null)
            {
                veinIncome = UiKit.Bold(worldLayer, "", Theme.F18, Theme.Amber, TextAnchor.MiddleCenter);
                veinIncome.name = "Vein income";
                veinIncome.horizontalOverflow = HorizontalWrapMode.Overflow;
                veinIncome.gameObject.AddComponent<UiOutline8>();
                UiKit.Place(veinIncome.rectTransform, Vector2.zero, Vector2.zero, new Vector2(.5f, .5f),
                            Vector2.zero, new Vector2(176f, 28f));
            }
            if (!veinIncome.gameObject.activeSelf || UiTime.Now - veinStart > .45f)
                veinTotal = 0;
            veinTotal += w.ContinuousMining ? receipt.GramsSold : receipt.TotalCents;
            veinIncome.gameObject.SetActive(true);
            veinIncome.text = "+" + (w.ContinuousMining ? UiFmt.Mass((long)veinTotal) : UiFmt.Money(veinTotal));
            veinHalf = Mathf.Ceil(veinIncome.preferredWidth * .5f);
            veinStart = UiTime.Now;
            veinX = x;
            veinY = y;
            veinSide = x < w.Player.Motor.X ? -1f : 1f;
            UpdateVeinIncome();
        }

        private void UpdateVeinIncome()
        {
            if (veinIncome == null || !veinIncome.gameObject.activeSelf) return;
            float age = UiTime.Now - veinStart;
            Vector2 area = root.rect.size;
            Vector2 at = WorldToCanvas(veinX, veinY);
            if (age >= VeinLife || !chromeVisible || host.MenuOpen || stageHub ||
                at.x < 0f || at.x > area.x || at.y < 0f || at.y > area.y)
            {
                veinIncome.gameObject.SetActive(false);
                return;
            }
            // Measure the helmet in canvas units at this zoom. Keep the receipt clear of the
            // player's silhouette and the point of impact, even during a vertical swing.
            var player = w.Player;
            Vector2 foot = WorldToCanvas(player.Motor.X, player.Motor.Y);
            Vector2 head = WorldToCanvas(player.Motor.X, player.Motor.Y + w.Defs.Balance.agentHeightMeters * HelmetTop);
            float clearance = Mathf.Max(26f, (head.y - foot.y) * .68f) + veinHalf + 6f;
            float min = Theme.Edge + veinHalf;
            float max = Mathf.Max(min, area.x - min);
            float side = veinSide;
            if (foot.x + side * clearance < min || foot.x + side * clearance > max) side = -side;
            float x = foot.x + side * Mathf.Max(clearance, (at.x - foot.x) * side + veinHalf + 12f);
            float rise = DeviceSettings.ReduceMotion ? 0f : 22f * Mathf.SmoothStep(0f, 1f, age / .75f);
            float y = Mathf.Clamp(at.y + 40f + rise, Theme.Edge + CapsuleHeight + 35f, area.y - 166f);
            veinIncome.rectTransform.anchoredPosition = new Vector2(Mathf.Round(Mathf.Clamp(x, min, max)), Mathf.Round(y));
            veinIncome.canvasRenderer.SetAlpha(Mathf.Clamp01((VeinLife - age) / .32f));
        }

        /// <summary>
        /// Direct deposits appear at the excavation without a physical trip.
        /// </summary>
        private void OnAutoMiningPaid(double x, double y, SaleReceipt receipt)
        {
            if (receipt.CellsSold <= 0) return;
            if (!chromeVisible || !FloatRoom(true)) return;
            double top = y + .22;
            Vector2 at = WorldToCanvas(x, top);
            if (InFloatBox(at) && !UnderHud(at))
                SpawnFloat(x, top, "+" + (w.ContinuousMining ? UiFmt.Mass(receipt.GramsSold) :
                    UiFmt.Money(receipt.TotalCents)), Theme.Positive, SaleFloatLife, false, -1);
        }

        /// <summary>
        /// My miner's sale floats at once over its head. A worker's sales at one sale point are summed and said once per
        /// 0.75 s there (P3: one float per sale with 500 workers filled every slot, my miner's included). Nothing is
        /// formatted before it is known there is a place for it.
        /// </summary>
        private void OnSold(Agent a, SaleReceipt r, Facility f)
        {
            if (r.CellsSold <= 0)
            { return; }
            if (a.IsPlayer)
            {
                NoteSaleVisit();
            }
            if (!chromeVisible)
            { return; }
            GatherSale(a, w.ContinuousMining ? r.GramsSold :
                r.TotalCents > long.MaxValue ? long.MaxValue : (long)r.TotalCents, f);
        }

        private void GatherSale(Agent a, long amount, Facility f)
        {
            for (int i = 0; i < saleSumsUsed; i++)
            {
                SaleSum s = saleSums[i];
                if (ReferenceEquals(s.F, f))
                {
                    s.Amount += amount;
                    return;
                }
            }
            if (saleSumsUsed >= MaxSalePoints)
            { return; }
            SaleSum n = saleSums[saleSumsUsed];
            if (n == null)
            {
                n = new SaleSum();
                saleSums[saleSumsUsed] = n;
            }
            saleSumsUsed++;
            n.F = f;
            n.Amount = amount;
            n.Since = UiTime.Now;
            n.X = f != null ? f.x : a.Motor.X;
            n.Y = (f != null ? f.y : a.Motor.Y) + AboveHead;
        }

        /// <summary>Every frame: a sale point whose sum has gathered for 0.75 s says it once, if there is room for it.</summary>
        private void FlushSales()
        {
            float now = UiTime.Now;
            for (int i = saleSumsUsed - 1; i >= 0; i--)
            {
                SaleSum s = saleSums[i];
                if (now - s.Since < SaleGather)
                { continue; }
                Vector2 at = WorldToCanvas(s.X, s.Y);
                if (FloatRoom(true) && InFloatBox(at) && !UnderHud(at))
                {
                    string value = w.ContinuousMining ? UiFmt.Mass(s.Amount) : UiFmt.Money(s.Amount);
                    FloatText money = SpawnFloat(s.X, s.Y, "+" + value, Theme.Positive, SaleFloatLife, false, -1);
                    if (money != null)
                    {
                        money.Sway = true;
                    }
                }
                s.F = null;
                saleSumsUsed--;
                saleSums[i] = saleSums[saleSumsUsed];
                saleSums[saleSumsUsed] = s;
            }
        }

        /// <summary>A float may be spawned: workers leave the last six places to my miner.</summary>
        private bool FloatRoom(bool mine)
        {
            return chromeVisible && floats.Count < (mine ? MaxFloats : MaxFloats - FloatsForMe);
        }

        private void OnStruck(Agent a, MiningShape shape, StrikeResult r)
        {
            if (a.IsPlayer && r.DirectFindResolved) return;
            // At wide zoom, keep the player's feedback without crowding the mine with crew numbers.
            if (!a.Visible || (!a.IsPlayer && host.CameraCtl.PixelsPerCell < WorkerFloatMinPixelsPerCell))
            { return; }
            double x = (shape.CenterX + 0.5) * WorldConstants.CellSize;
            double y = (shape.CenterY + 0.5) * WorldConstants.CellSize;
            if (r.Removed > 0)
            {
                // Keep the player's full haul. Nearby crew can share a visible material name.
                bool mine = a.IsPlayer;
                // A worker's number rises from 8 px above the helmet, not from the struck cell beside the body (C2).
                double hx = a.Motor.X;
                double hy = a.Motor.Y + w.Defs.Balance.agentHeightMeters * HelmetTop * (mine ? 1f : CharacterViewManager.WorkerScale);
                if (mine ? !FloatRoom(true) : !WorkerFloatFits(a.Id, hx, hy))
                { return; }
                MaterialDef d = w.Defs.Materials.Get(r.BestMaterial);
                string name = d != null ? d.Name(loc.IsKorean) : "";
                if (!mine)
                {
                    workerFloatAt[a.Id] = UiTime.Now;
                    WorkerHaul(hx, hy, a.Id, r.Removed, d, name);
                    return;
                }
                bool rare = d != null && d.IsRare;
                SpawnFloat(x, y + 0.1, "+" + Fmt.Count(r.Removed) + " " + name + " (" + UiFmt.Mass(r.MassAdded) + ")", rare ? Theme.Positive : Theme.Bone, 1.3f, false, a.Id);
                return;
            }
            if (!a.IsPlayer)
            {
                if (r.LevelBlocked > 0)
                {
                    // A worker whose level does not reach this ground: lock, the ore and the level, beside the tile.
                    BlockFloat(false, 0, r.LevelBlocked, shape.CenterX, shape.CenterY);
                }
                return;
            }
            if (r.CapacityBlocked > 0)
            {
                // Once per fill, not once per swing: the amber sell button says the rest.
                if (!packFullFloatShown)
                {
                    packFullFloatShown = true;
                    SpawnFloat(x, y + 0.1, loc.T("fail.backpack_full"), Theme.Bone, 1.6f);
                }
                return;
            }
            if (r.HardBlocked > 0 && BlockFloat(true, r.HardBlocked, 0, shape.CenterX, shape.CenterY))
            { return; }
            FailFloat(r.HardBlocked > 0 ? "fail.too_hard" : "fail.nothing_removed", x, y + 0.1);
        }

        private void WorkerHaul(double x, double y, int worker, int amount, MaterialDef material, string name)
        {
            Sprite icon = material == null ? null : cat.Sprite(material.IconPath) ?? MineArt.HaulChip(material);
            bool named = false;
            if (icon != null)
            {
                var here = WorldToCanvas(x, y);
                foreach (var other in floats)
                {
                    if (other.NamedMaterial != material || other.Age >= other.Life - .4f) continue;
                    if ((other.At - here).sqrMagnitude > 4f * WorkerFloatApart * WorkerFloatApart) continue;
                    named = true;
                    break;
                }
            }
            string value = "+" + Fmt.Count(amount);
            var entry = SpawnFloat(x, y, named ? value : value + " " + name, Theme.Bone, 1.3f, true, worker);
            if (entry == null || icon == null) return;
            if (!named) entry.NamedMaterial = material;
            entry.IconA = FloatIcon(entry, entry.IconA, icon, Color.white, -entry.Half - Theme.IconSmall * .5f - 3f);
            entry.Half += Theme.IconSmall + 3f;
            PlaceFloat(entry, root.rect.size);
        }

        /// <summary>
        /// Room for one more quiet number of a worker at this spot: fewer than six up, none of this worker's still
        /// rising, none within 160 px, and the spot inside the safe box, not under a HUD block or the open sheet.
        /// </summary>
        private bool WorkerFloatFits(int workerId, double x, double y)
        {
            if (!FloatRoom(false))
            { return false; }
            float last;
            if (workerFloatAt.TryGetValue(workerId, out last) && UiTime.Now - last < WorkerFloatEvery)
            { return false; }
            Vector2 p = WorldToCanvas(x, y) + new Vector2(0f, WorkerFloatRaise);
            if (!InFloatBox(p) || UnderHud(p) || WorkerNumberBlocked(p, 64f))
            { return false; }
            int up = 0;
            for (int i = 0; i < floats.Count; i++)
            {
                FloatText f = floats[i];
                if (!f.Small)
                { continue; }
                up++;
                if (f.Owner == workerId || (f.At - p).sqrMagnitude < WorkerFloatApart * WorkerFloatApart)
                { return false; }
            }
            return up < MaxWorkerFloats;
        }

        // Worker numbers are optional in a crowd. Reserve the local player's
        // marker (including its diamond) and the actual visible party page.
        private bool WorkerNumberBlocked(Vector2 p, float half)
        {
            if (!w.StageRules) return false;
            const float gap = FloatHalfHeight + 4f;
            if (mePlateShown)
            {
                Vector2 d = p - mePlate.anchoredPosition;
                if (Mathf.Abs(d.x) < half + mePlate.sizeDelta.x * .5f &&
                    d.y < MarkerPlateHeight + gap && d.y > -gap - MePlateLift / Mathf.Max(.01f, canvas.scaleFactor))
                    return true;
            }
            var party = Front.VisibleParty;
            if (party == null) return false;
            Vector2 corner = party.anchoredPosition;
            float down = root.rect.height - p.y + corner.y;
            return down > -gap && down < party.sizeDelta.y + gap &&
                   p.x - half < corner.x + party.sizeDelta.x && p.x + half > corner.x;
        }

        /// <summary>
        /// True for a canvas point whose text (about 90 px to either side of it) would run into a HUD block: the chips,
        /// the rail, the capsule, the tool row with its hint line, the time dock, or the open sheet. 8 px of margin.
        /// </summary>
        private bool UnderHud(Vector2 p)
        {
            const float half = 90f;
            const float margin = 8f;
            Vector2 area = root.rect.size;
            float fromTop = area.y - p.y;
            float fromRight = area.x - p.x;
            if (fromTop < Theme.Edge + ChipHeight + margin + 24f && p.x - half < Theme.Edge + chipsWidth + margin)
            { return true; }
            if (fromRight - half < Theme.Edge + RailButton + 2f * RailPad + margin && fromTop < Theme.Edge + railDock.sizeDelta.y + margin + 24f)
            { return true; }
            if (p.y < Theme.Edge + CapsuleHeight + margin && p.x - half < Theme.Edge + capsuleWidth + margin)
            { return true; }
            if (p.y < ToastBase + margin && Mathf.Abs(p.x - area.x * 0.5f) - half < toolDockWidth * 0.5f + 280f)
            { return true; }
            if (p.y < Theme.Edge + TimeDockHeight + margin && fromRight - half < Theme.Edge + timeDock.sizeDelta.x + margin)
            { return true; }
            float cover = Panels.CoveredFromRight;
            return cover > 0f && fromRight - half < cover + margin;
        }

        /// <summary>One word at the spot for ground that did not give, at most once every 1.5 s per reason.</summary>
        private void FailFloat(string key, double x, double y)
        {
            float last;
            if (floatShownAt.TryGetValue(key, out last) && UiTime.Now - last < FloatThrottle)
            { return; }
            floatShownAt[key] = UiTime.Now;
            SpawnFloat(x, y, loc.T(key), Theme.Danger, 1.6f);
        }

        private void OnLine(DialogueLine line)
        {
            if (!host.BubblesEnabled || !chromeVisible || systemShown || host.CameraCtl.PixelsPerCell < BubblesBelowPixelsPerCell)
            { return; }
            WorkerAgent a = w.Crew.Get(line.SpeakerId);
            if (a == null || !a.Visible || string.IsNullOrEmpty(line.Text))
            { return; }
            // The same line of the same worker again within ten minutes is left unsaid on screen (C1).
            long key = ((long)line.SpeakerId << 32) ^ (uint)line.Text.GetHashCode();
            double now = w.Clock.SimTime;
            double said;
            if (bubbleSaid.TryGetValue(key, out said) && now - said < BubbleRepeatSeconds)
            { return; }
            bubbleSaid[key] = now;
            if (bubbleSaid.Count > 1024)
            {
                ForgetOldLines(now);
            }
            // The same words from someone else a moment ago read as one bubble jumping across the screen (W5).
            if (SaidRecently(line.Text, line.SpeakerId))
            { return; }
            Bubble b = null;
            for (int i = 0; i < bubbles.Count; i++)
            {
                if (bubbles[i].SpeakerId == line.SpeakerId || bubbles[i].Remaining <= 0f)
                {
                    b = bubbles[i];
                    break;
                }
            }
            if (b == null)
            {
                if (bubbles.Count >= MaxBubbles)
                { return; }
                b = MakeBubble();
                bubbles.Add(b);
            }
            int conversation = line.Monologue ? 0 : line.SessionId;
            if (b.Shown && (b.SpeakerId != line.SpeakerId || b.Conversation != conversation))
            {
                b.Shown = false;
                UiMotion.Stop(b.Group);
                b.Group.alpha = 0f;
            }
            b.SpeakerId = line.SpeakerId;
            b.Conversation = conversation;
            b.Remaining = line.Duration;
            if (b.Text.text != line.Text)
            {
                b.Text.text = line.Text;
                MeasureBubble(b);
            }
            if (!b.Rt.gameObject.activeSelf)
            {
                b.Shown = false;
                b.Group.alpha = 0f;
                b.Rt.gameObject.SetActive(true);
            }
        }

        private void ForgetOldLines(double now)
        {
            bubbleSaidOld.Clear();
            foreach (KeyValuePair<long, double> kv in bubbleSaid)
            {
                if (now - kv.Value >= BubbleRepeatSeconds)
                {
                    bubbleSaidOld.Add(kv.Key);
                }
            }
            for (int i = 0; i < bubbleSaidOld.Count; i++)
            {
                bubbleSaid.Remove(bubbleSaidOld[i]);
            }
            bubbleSaidOld.Clear();
        }

        /// <summary>Its size for the line it holds: at most 360 wide, at most two lines (a third is cut). When the line changes only.</summary>
        private void MeasureBubble(Bubble b)
        {
            Text t = b.Text;
            TextGenerator gen = t.cachedTextGeneratorForLayout;
            float ppu = t.pixelsPerUnit;
            float inner = Mathf.Min(Mathf.Ceil(gen.GetPreferredWidth(t.text, t.GetGenerationSettings(Vector2.zero)) / ppu), BubbleMaxWidth - 2f * BubblePadX);
            // Two lines include a baseline gap that two single-line measurements omit.
            var settings = t.GetGenerationSettings(new Vector2(inner, 0f));
            float twoLines = gen.GetPreferredHeight("가\n가", settings);
            float height = Mathf.Ceil(Mathf.Min(twoLines, gen.GetPreferredHeight(t.text, settings)) / ppu);
            UiKit.Place(t.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(BubblePadX, BubblePadBottom), new Vector2(inner, height));
            b.Width = inner + 2f * BubblePadX;
            b.Height = height + BubblePadTop + BubblePadBottom;
            b.Rt.sizeDelta = new Vector2(b.Width, b.Height);
        }

        /// <summary>A bubble laid out by hand (no layout group): the body from its bottom left, the tail under it pointing at the speaker.</summary>
        private Bubble MakeBubble()
        {
            Bubble b = new Bubble();
            b.Rt = UiKit.Rect("Bubble", worldLayer);
            b.Rt.anchorMin = Vector2.zero;
            b.Rt.anchorMax = Vector2.zero;
            b.Rt.pivot = Vector2.zero;
            b.Group = b.Rt.gameObject.AddComponent<CanvasGroup>();
            b.Group.blocksRaycasts = false;
            b.Group.interactable = false;
            b.Group.alpha = 0f;
            b.Body = b.Rt.gameObject.AddComponent<Image>();
            b.Body.sprite = bubbleBody;
            b.Body.type = Image.Type.Sliced;
            b.Body.raycastTarget = false;
            // Dark text on a light bubble thins out when blended, so it is set bold.
            b.Text = UiKit.Line(b.Rt, "", Theme.F18, Theme.OnAmber, TextAnchor.MiddleLeft);
            b.Text.horizontalOverflow = HorizontalWrapMode.Wrap;
            b.Text.verticalOverflow = VerticalWrapMode.Truncate;
            b.Tail = UiKit.Icon(b.Rt, bubbleTail, 16, Color.white);
            RectTransform trt = b.Tail.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.zero;
            trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(24f, 4f);
            trt.sizeDelta = new Vector2(16f, 14f);
            b.Rt.gameObject.SetActive(false);
            return b;
        }

        // ------------------------------------------------------------------ toasts

        /// <summary>
        /// A message from the game. The same sentence while it is still up refreshes it in place ("×2") instead of
        /// stacking; sentences that have a better place than a toast (see BuildToastPolicy) go there.
        /// </summary>
        public void ShowToast(string text, Color color)
        {
            if (string.IsNullOrEmpty(text))
            { return; }
            int policy;
            if (toastPolicy.TryGetValue(text, out policy))
            {
                switch (policy)
                {
                    case PolicySilent:
                        return;
                    case PolicyRecallLocked:
                        FlashRecallLocked();
                        return;
                    case PolicyRecalled:
                        // No toast: the view jumps there; the button answers the key (C8).
                        EchoRecall();
                        return;
                    case PolicyFloat:
                    {
                        // The clicked spot: the host refused the order before my miner took a step.
                        WorldPoint p = host.CameraCtl.ScreenToWorld(host.PointerScreen);
                        if (toastFloatKey[text] == "fail.too_hard" && BlockFloat(true, 1, 0, (long)System.Math.Floor(p.x / WorldConstants.CellSize), (long)System.Math.Floor(p.y / WorldConstants.CellSize)))
                        { return; }
                        FailFloat(toastFloatKey[text], p.x, p.y + 0.15);
                        return;
                    }
                }
            }
            ShowToast(text, text, color);
        }

        /// <summary>A toast with a subject: while one with the same key is up, it takes the new text and its time starts again.</summary>
        public void ShowToast(string key, string text, Color color)
        {
            if (string.IsNullOrEmpty(text))
            { return; }
            if (HoldToast(key, text, color))
            { return; }
            Toast t = FindToast(key);
            if (t != null)
            {
                t.Count = text == t.Shown ? t.Count + 1 : 1;
                Restart(t);
            }
            else
            {
                t = TakeToast();
                t.Key = key;
                t.Count = 1;
            }
            t.Shown = text;
            WriteToast(t, text, color, t.Count);
        }

        /// <summary>A toast that counts its own events while it is up ("3 workers brought back").</summary>
        private void ShowCounted(string key, string textKey, Color color)
        {
            Toast t = FindToast(key);
            if (t != null)
            {
                t.Count++;
                Restart(t);
            }
            else
            {
                t = TakeToast();
                t.Key = key;
                t.Count = 1;
            }
            t.Shown = null;
            // The sentence itself carries the count: no "×n" beside it.
            WriteToast(t, loc.F(textKey, t.Count), color, 1);
        }

        private Toast FindToast(string key)
        {
            for (int i = 0; i < MaxToasts; i++)
            {
                if (toasts[i].Active && toasts[i].Key == key)
                { return toasts[i]; }
            }
            return null;
        }

        /// <summary>
        /// A free toast, or the oldest one when all three are up, entered at the bottom of the stack: fade and an 8 px
        /// rise in 140 ms, on the same frame as the others start moving one place up (E9; they are sent once its height
        /// is known, in WriteToast). While they move it keeps under the one it pushes up (H5).
        /// </summary>
        private Toast TakeToast()
        {
            Toast t = null;
            for (int i = 0; i < MaxToasts; i++)
            {
                if (!toasts[i].Active)
                {
                    t = toasts[i];
                    break;
                }
            }
            if (t == null)
            {
                t = toasts[0];
                for (int i = 1; i < MaxToasts; i++)
                {
                    if (toasts[i].Slot > t.Slot)
                    {
                        t = toasts[i];
                    }
                }
                t.Active = false;
            }
            for (int i = 0; i < MaxToasts; i++)
            {
                if (toasts[i].Active)
                {
                    toasts[i].Slot++;
                }
            }
            t.Active = true;
            t.Fresh = true;
            t.Entering = true;
            t.Leaving = false;
            t.Age = 0f;
            t.Slot = 0;
            t.Shift = 0f;
            t.TargetY = 0f;
            t.Shown = null;
            t.Rt.gameObject.SetActive(true);
            t.Group.alpha = 0f;
            t.Rt.anchoredPosition = new Vector2(0f, -ToastRise);
            UiMotion.Alpha(t.Group, 1f, ToastIn, Ease.OutCubic);
            UiMotion.Pos(t.Rt, Vector2.zero, ToastIn, Ease.OutCubic);
            return t;
        }

        /// <summary>The same subject again: its time starts over, and a fading one comes back (its place is sent in WriteToast).</summary>
        private static void Restart(Toast t)
        {
            t.Age = 0f;
            if (!t.Leaving && t.Group.alpha >= 1f)
            { return; }
            t.Leaving = false;
            UiMotion.Alpha(t.Group, 1f, ToastIn, Ease.OutCubic);
        }

        /// <summary>
        /// The sentence in one line (36 high), or in two (52 high, T1): a host sentence with " · " is split there, its
        /// first part in Bone, the rest 13 px Mid under it; any other sentence wider than the column wraps. times above 1:
        /// the same sentence came again while it was up, counted in a label of its own ("×2") that pops after the first
        /// line; the toast grows to the right only, so the sentence does not move.
        /// </summary>
        private void WriteToast(Toast t, string text, Color role, int times)
        {
            // Three roles: something is in the way, something went well, or simply news. (Money has no toast: it floats.)
            string icon = role == Theme.Danger ? "warning" : (role == Theme.Positive ? "check" : "info");
            Color tint = role == Theme.Danger || role == Theme.Positive ? role : Theme.Info;
            t.Icon.sprite = UiKit.Ic(icon, Theme.IconInline);
            t.Icon.color = tint;
            if (t.Icon2 != null && t.Icon2.gameObject.activeSelf)
            {
                t.Icon2.gameObject.SetActive(false);
            }
            bool counted = times > 1;
            if (t.Times.gameObject.activeSelf != counted)
            {
                t.Times.gameObject.SetActive(counted);
            }
            float timesWidth = 0f;
            if (counted)
            {
                t.Times.text = "×" + times;
                timesWidth = TextWidth(t.Times);
            }
            float column = ToastTextMax - (counted ? Theme.S8 + timesWidth : 0f);
            int split = SplitAt(text);
            bool two = split > 0;
            float height;
            float textWidth;
            float firstWidth;
            float firstMiddle;
            if (two)
            {
                t.Text.text = text.Substring(0, split);
                t.Sub.text = text.Substring(split + 3);
                firstWidth = Mathf.Min(column, TextWidth(t.Text));
                textWidth = Mathf.Max(firstWidth, Mathf.Min(column, TextWidth(t.Sub)));
                height = ToastTallHeight;
                UiKit.TopLeft(t.Text.rectTransform, ToastTextX, 5f, textWidth, 28f);
                UiKit.TopLeft(t.Sub.rectTransform, ToastTextX, 33f, textWidth, 28f);
                firstMiddle = 17f;
            }
            else
            {
                t.Text.text = text;
                float natural = TextWidth(t.Text);
                bool wrap = natural > column;
                textWidth = Mathf.Min(column, natural);
                firstWidth = textWidth;
                height = wrap ? ToastTallHeight : ToastHeight;
                UiKit.TopLeft(t.Text.rectTransform, ToastTextX, wrap ? 6f : 0f, textWidth, wrap ? 54f : ToastHeight);
                firstMiddle = wrap ? 16f : ToastHeight * 0.5f;
            }
            if (t.Sub.gameObject.activeSelf != two)
            {
                t.Sub.gameObject.SetActive(two);
            }
            t.Content.sizeDelta = new Vector2(0f, height);
            UiKit.TopLeft(t.Icon.rectTransform, Theme.S12, (height - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            float width = ToastTextX + textWidth + Theme.S16;
            if (counted)
            {
                RectTransform rt = t.Times.rectTransform;
                UiKit.Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(ToastTextX + firstWidth + Theme.S8 + timesWidth * 0.5f, -firstMiddle), new Vector2(timesWidth, ToastHeight));
                width = Mathf.Max(width, ToastTextX + firstWidth + Theme.S8 + timesWidth + Theme.S16);
                rt.localScale = new Vector3(1.25f, 1.25f, 1f);
                UiMotion.Scale(rt, 1f, 0.14f, Ease.OutBack);
                t.Times.canvasRenderer.SetColor(Theme.Bone);
                UiMotion.Tint(t.Times.canvasRenderer, Theme.Mid, 0.2f, Ease.Linear, 0.2f);
            }
            t.Natural = width;
            t.Height = height;
            LayoutToastWidths();
            RestackToasts();
        }

        /// <summary>Where a host sentence splits into its two lines: the first " · " outside brackets, or -1.</summary>
        private static int SplitAt(string text)
        {
            int depth = 0;
            for (int i = 0; i + 2 < text.Length; i++)
            {
                char c = text[i];
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                }
                else if (depth == 0 && c == ' ' && text[i + 1] == '·' && text[i + 2] == ' ')
                {
                    return i > 0 && i + 3 < text.Length ? i : -1;
                }
            }
            return -1;
        }

        /// <summary>
        /// Every toast up takes the widest one's width (at most 560), so the stack is one column with its icons on one
        /// line 12 px in, not a ragged pyramid (H14). Called when a toast is written or put away. The toasts already up
        /// take the new width over 140 ms from both sides, their content riding the left edge (E9); a new one starts at
        /// it. Even widths: the edges of a centred toast stay on whole pixels.
        /// </summary>
        private void LayoutToastWidths()
        {
            float width = 0f;
            for (int i = 0; i < MaxToasts; i++)
            {
                if (toasts[i].Active)
                {
                    width = Mathf.Max(width, toasts[i].Natural);
                }
            }
            width = Mathf.Ceil(Mathf.Min(ToastMaxWidth, width) * 0.5f) * 2f;
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast t = toasts[i];
                if (!t.Active)
                { continue; }
                float time = t.Fresh ? 0f : ToastIn;
                t.Fresh = false;
                t.Face.SetSize(new Vector2(width, t.Height), time);
                UiMotion.Pos(t.Content, new Vector2(-width * 0.5f, 0f), time, Ease.OutCubic);
            }
        }

        /// <summary>A toast's place in the stack: the heights of those under it and 8 px between them.</summary>
        private float StackY(int slot)
        {
            float y = 0f;
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast t = toasts[i];
                if (t.Active && t.Slot < slot)
                {
                    y += t.Height + ToastGap;
                }
            }
            return y;
        }

        /// <summary>Sends every toast whose place changed (a toast came, went or changed its height) there in 140 ms.</summary>
        private void RestackToasts()
        {
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast t = toasts[i];
                if (!t.Active)
                { continue; }
                float y = StackY(t.Slot) - (t.Leaving ? ToastDrop : 0f);
                if (y == t.TargetY)
                { continue; }
                t.TargetY = y;
                UiMotion.Pos(t.Rt, new Vector2(t.Shift, y), t.Leaving ? ToastOut : ToastIn, Ease.OutCubic);
            }
        }

        /// <summary>
        /// H5: the newcomer rises at the bottom while the toast above it moves up by its height; on its own curve its top
        /// would cover half of that one in the first frames, so it keeps 6 px under that one's current bottom.
        /// </summary>
        private void KeepUnder(Toast t)
        {
            if (t.Age >= ToastIn)
            {
                t.Entering = false;
                if (t.Rt.anchoredPosition.y != t.TargetY && !UiMotion.Running(t.Rt))
                {
                    UiMotion.Pos(t.Rt, new Vector2(t.Shift, t.TargetY), 0.06f, Ease.OutCubic);
                }
                return;
            }
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast above = toasts[i];
                if (!above.Active || above.Leaving || above.Slot != t.Slot + 1)
                { continue; }
                float limit = above.Rt.anchoredPosition.y - ToastNewcomerGap - t.Height;
                Vector2 p = t.Rt.anchoredPosition;
                if (p.y > limit)
                {
                    t.Rt.anchoredPosition = new Vector2(p.x, Mathf.Round(limit));
                }
                return;
            }
        }

        private struct HeldToast
        {
            public string Key;
            public string Text;
            public Color Color;
        }

        /// <summary>Messages that came while the system panel covered them: shown when it closes, 0.3 s apart.</summary>
        private readonly HeldToast[] heldToasts = new HeldToast[MaxToasts];
        private int heldToastCount;
        private float heldToastNextAt;
        private bool releasingToast;
        private string savedText;
        private string saveLockedText;

        /// <summary>True when the message waits for the system panel to close. A save's own answer is never held.</summary>
        private bool HoldToast(string key, string text, Color color)
        {
            if (releasingToast || Front == null || !Front.SystemOpen)
            { return false; }
            if (savedText == null)
            {
                savedText = loc.T("toast.saved");
                saveLockedText = loc.T("toast.save_locked");
            }
            if (text == savedText || text == saveLockedText)
            { return false; }
            for (int i = 0; i < heldToastCount; i++)
            {
                if (heldToasts[i].Key == key)
                {
                    heldToasts[i].Text = text;
                    heldToasts[i].Color = color;
                    return true;
                }
            }
            if (heldToastCount == heldToasts.Length)
            {
                // Only as many as there are places: the oldest gives way.
                for (int i = 1; i < heldToastCount; i++)
                {
                    heldToasts[i - 1] = heldToasts[i];
                }
                heldToastCount--;
            }
            HeldToast h = new HeldToast();
            h.Key = key;
            h.Text = text;
            h.Color = color;
            heldToasts[heldToastCount++] = h;
            return true;
        }

        private void ReleaseHeldToasts()
        {
            if (heldToastCount == 0 || Front.SystemOpen || UiTime.Now < heldToastNextAt)
            { return; }
            HeldToast h = heldToasts[0];
            for (int i = 1; i < heldToastCount; i++)
            {
                heldToasts[i - 1] = heldToasts[i];
            }
            heldToasts[--heldToastCount] = new HeldToast();
            heldToastNextAt = UiTime.Now + 0.3f;
            releasingToast = true;
            ShowToast(h.Key, h.Text, h.Color);
            releasingToast = false;
            if (h.Key == RecruitStageKey || h.Key == CrewTierKey)
            {
                DressToast(h.Key);
            }
        }

        private void UpdateToasts(float dt)
        {
            TickRecruitSignal(dt);
            ReleaseHeldToasts();
            for (int i = 0; i < MaxToasts; i++)
            {
                Toast t = toasts[i];
                if (!t.Active)
                { continue; }
                t.Age += dt;
                if (t.Entering)
                {
                    KeepUnder(t);
                }
                if (!t.Leaving && t.Age >= ToastLife)
                {
                    // Fast at first: under linear blending a slow start stood at 80 % for four frames and then popped.
                    t.Leaving = true;
                    UiMotion.Alpha(t.Group, 0f, ToastOut, Ease.OutCubic);
                    RestackToasts();
                }
                // Put away only when nothing of it is left to see (not when a clock says the fade should be over).
                if (!t.Leaving || (t.Group.alpha > 0.002f && t.Age < ToastLife + ToastOut + 0.25f))
                { continue; }
                t.Active = false;
                t.Entering = false;
                t.Rt.gameObject.SetActive(false);
                LayoutToastWidths();
                // Those above it come down by its height.
                for (int k = 0; k < MaxToasts; k++)
                {
                    Toast other = toasts[k];
                    if (other.Active && other.Slot >= t.Slot)
                    {
                        other.Slot--;
                    }
                }
                RestackToasts();
            }
        }

        // ------------------------------------------------------------------ world labels

        /// <summary>A short text that rises from a place in the mine and fades: bold (13 px, 15 zoomed in) with a 1 px dark outline.</summary>
        public void SpawnFloat(double x, double y, string text, Color color, float life)
        {
            SpawnFloat(x, y, text, color, life, false, -1);
        }

        /// <summary>small: a worker's quiet number, owner its worker id; see WorkerFloatFits for when one may be spawned.</summary>
        private FloatText SpawnFloat(double x, double y, string text, Color color, float life, bool small, int owner)
        {
            if (floats.Count >= MaxFloats || !chromeVisible)
            { return null; }
            FloatText f;
            if (floatPool.Count > 0)
            {
                f = floatPool.Pop();
                f.Text.gameObject.SetActive(true);
                if (f.IconA != null)
                {
                    f.IconA.gameObject.SetActive(false);
                }
                if (f.IconB != null)
                {
                    f.IconB.gameObject.SetActive(false);
                }
                if (f.Plate != null)
                {
                    f.Plate.gameObject.SetActive(false);
                }
            }
            else
            {
                f = new FloatText();
                f.Text = UiKit.Bold(worldLayer, "", FloatSize, color, TextAnchor.MiddleCenter);
                f.Text.horizontalOverflow = HorizontalWrapMode.Overflow;
                f.Text.rectTransform.anchorMin = Vector2.zero;
                f.Text.rectTransform.anchorMax = Vector2.zero;
                f.Text.rectTransform.sizeDelta = new Vector2(400f, 24f);
                // A 1 px Ink900 outline on all eight neighbours: the one shadow pixel was lost over light rock (C2).
                f.Text.gameObject.AddComponent<UiOutline8>();
            }
            int size = host.CameraCtl.PixelsPerCell >= FloatLargeFromPixelsPerCell ? FloatSize : Theme.F13;
            if (f.Text.fontSize != size)
            {
                f.Text.fontSize = size;
                f.Text.font = MineArt.Typeface(size);
            }
            f.Text.text = text;
            f.Text.color = color;
            f.Text.canvasRenderer.SetAlpha(1f);
            f.X = x;
            f.Y = y;
            f.Age = 0f;
            f.Life = life;
            f.Small = small;
            f.Sway = false;
            f.Owner = owner;
            f.TransferredGrams = 0;
            f.NamedMaterial = null;
            f.Raise = small ? WorkerFloatRaise : 0f;
            // Measured once and kept inside the safe box, flipping in from an edge (M2, W4).
            f.Half = Mathf.Ceil(f.Text.preferredWidth) * 0.5f;
            f.At = WorldToCanvas(x, y);
            PlaceFloat(f, root.rect.size);
            floats.Add(f);
            return f;
        }

        /// <summary>
        /// Over its spot, risen by its age, on whole pixels, inside the safe box (W4): x from 24 to 8 px left of the rail,
        /// y from 72 under the top to 8 over the bottom row. A spot past an edge flips it in (M2: a refusal at the
        /// screen's corner was cut by the edge; W4: a worker's number rose under the rail).
        /// </summary>
        private static void PlaceFloat(FloatText f, Vector2 area)
        {
            float left = Theme.Edge + f.Half;
            float right = Mathf.Max(left, area.x - (Theme.Edge + RailButton + 2f * RailPad + Theme.S8) - f.Half);
            float bottom = Theme.Edge + CapsuleHeight + Theme.S8 + FloatHalfHeight;
            float top = Mathf.Max(bottom, area.y - FloatTop - FloatHalfHeight);
            float x = Mathf.Clamp(f.At.x, left, right);
            // The spot is kept inside first, so a float flipped in from an edge still rises.
            float y = Mathf.Min(Mathf.Clamp(f.At.y + f.Raise, bottom, top) + f.Age * 36f, top);
            if (f.Sway)
            {
                x += Mathf.Sin(f.Age * SaleSwayPerSecond * 2f * Mathf.PI) * SaleSwayPixels;
            }
            f.Text.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(y));
            if (f.Plate != null && f.Plate.gameObject.activeSelf)
            {
                f.Plate.rectTransform.anchoredPosition = new Vector2(Mathf.Round(x) + f.PlateX, Mathf.Round(y));
            }
        }

        private static Rect FloatBounds(FloatText f)
        {
            Vector2 p = f.Text.rectTransform.anchoredPosition;
            float halfHeight = f.Plate != null && f.Plate.gameObject.activeSelf ? 20f : FloatHalfHeight + 2f;
            return Rect.MinMaxRect(p.x - f.Half, p.y - halfHeight, p.x + f.Half, p.y + halfHeight + 4f);
        }

        // Leave room for the rest of the number's rise so that the rock
        // description doesn't have to dodge it again a few frames later.
        internal bool OverlapsMineFeedback(Rect label)
        {
            // The marker root is narrower than a translated station name.
            // Its origin is the bottom of the plate, in world-layer canvas units.
            foreach (var marker in markers)
            {
                if (!marker.Shown) continue;
                Vector2 at = marker.Rt.anchoredPosition;
                float width = marker.PlateWidth;
                float height = MarkerPlateHeight;
                if (marker.Look == MarkFull)
                {
                    width = Mathf.Max(width, MarkerBubble);
                    height += MarkerGap + MarkerBubble;
                }
                if (label.Overlaps(new Rect(at.x - width * .5f, at.y, width, height))) return true;
            }
            foreach (var f in floats)
            {
                Rect bounds = FloatBounds(f);
                bounds.yMax += Mathf.Max(0f, f.Life - f.Age) * 36f;
                if (label.Overlaps(bounds)) return true;
            }
            if (veinIncome == null || !veinIncome.gameObject.activeSelf) return false;
            Vector2 p = veinIncome.rectTransform.anchoredPosition;
            return label.Overlaps(Rect.MinMaxRect(p.x - veinHalf, p.y - 14f, p.x + veinHalf, p.y + 36f));
        }

        /// <summary>A canvas point inside the floats' safe box with 90 px of text to either side: a worker's number or a sale point's sum is spawned only there (W4).</summary>
        private bool InFloatBox(Vector2 p)
        {
            return InFloatBox(p, 90f);
        }

        /// <summary>half: room the text needs to either side of the point.</summary>
        private bool InFloatBox(Vector2 p, float half)
        {
            Vector2 area = root.rect.size;
            return p.x - half >= Theme.Edge && p.x + half <= area.x - (Theme.Edge + RailButton + 2f * RailPad + Theme.S8) && p.y - FloatHalfHeight >= Theme.Edge + CapsuleHeight + Theme.S8 && p.y + FloatHalfHeight <= area.y - FloatTop;
        }

        /// <summary>
        /// Every frame: each bubble over its speaker, kept inside the area between the chip row and the bottom row and
        /// left of the rail, wherever it is and whether it is shown or not (T2: a bubble not shown yet kept a stale place).
        /// A shown bubble keeps its slot until its line ends, its speaker leaves the view or it would touch an open
        /// sheet, popover, menu or the question (W5: re-ranking swapped bubbles about); the free slots of the two go to
        /// the speakers nearest the middle of the screen. The others fade out in 80 ms.
        /// </summary>
        private void UpdateBubbles(float dt)
        {
            bool allowed = !systemShown && host.BubblesEnabled && host.CameraCtl.PixelsPerCell >= BubblesBelowPixelsPerCell;
            Vector2 area = root.rect.size;
            Vector2 middle = area * 0.5f;
            float left = Theme.Edge;
            float right = area.x - (Theme.Edge + RailButton + 2f * RailPad) - Theme.S8;
            float bottom = Theme.Edge + CapsuleHeight + Theme.S8;
            float top = area.y - BubbleTop;
            int live = 0;
            for (int i = 0; i < bubbles.Count; i++)
            {
                Bubble b = bubbles[i];
                if (!b.Rt.gameObject.activeSelf)
                { continue; }
                b.Remaining -= dt;
                WorkerAgent a = b.Remaining > 0f ? w.Crew.Get(b.SpeakerId) : null;
                if (a == null || !a.Visible || !allowed)
                {
                    b.Remaining = 0f;
                    b.Distance = float.MaxValue;
                    if (!b.Shown || !allowed)
                    {
                        // Gone (or never shown, or zoomed out): put away now.
                        b.Shown = false;
                        UiMotion.Stop(b.Group);
                        b.Group.alpha = 0f;
                        b.Rt.gameObject.SetActive(false);
                        continue;
                    }
                    // Still up: it fades out where it is (below).
                    live++;
                    continue;
                }
                Vector2 head = WorldToCanvas(a.Motor.X, a.Motor.Y + w.Defs.Balance.agentHeightMeters * HelmetTop * CharacterViewManager.WorkerScale);
                float x = Mathf.Clamp(head.x - 24f, left, Mathf.Max(left, right - b.Width));
                float y = Mathf.Clamp(head.y + BubbleTail + BubbleGap, bottom, Mathf.Max(bottom, top - b.Height));
                b.At = new Vector2(Mathf.Round(x), Mathf.Round(y));
                b.HeadX = head.x;
                // The speaker in the margin just outside the view: no bubble pinned to the edge for him.
                bool seen = head.x >= 0f && head.x <= area.x && head.y >= 0f && head.y <= area.y;
                b.Distance = seen ? (head - middle).sqrMagnitude : float.MaxValue;
                live++;
            }
            if (live == 0)
            { return; }
            FindBubbleBlockers();
            // A worker can speak right behind the favorite list. Slide the
            // bubble clear before testing it, and reserve the same rectangle
            // when separating later lines or flipping the tail.
            Rect party = default;
            if (Front.VisibleParty != null)
            {
                AddBlocker(Front.VisibleParty);
                party = blockers[blockersUsed - 1];
            }
            int kept = 0, conversation = 0;
            Bubble nearest = null;
            for (int i = 0; i < bubbles.Count; i++)
            {
                Bubble b = bubbles[i];
                if (party.width > 0 && b.At.x < party.xMax + Theme.S8 &&
                    b.At.y + b.Height + Theme.S8 > party.yMin && b.At.y - BubbleTail < party.yMax)
                    b.At.x = Mathf.Ceil(party.xMax + Theme.S8);
                bool speaking = b.Rt.gameObject.activeSelf && b.Remaining > 0f && b.Distance < float.MaxValue && !BubbleBlocked(b);
                b.Keep = speaking && b.Shown;
                b.Candidate = speaking && !b.Shown;
                if (b.Keep)
                {
                    kept++;
                    conversation = b.Conversation;
                }
                else if (b.Candidate && Nearer(b, nearest)) nearest = b;
            }
            // One conversation in view. Keep a reply beside its speaker, but never
            // give the second slot to an unrelated exchange or a passing monologue.
            if (kept == 0 && nearest != null) conversation = nearest.Conversation;
            for (int i = 0; i < bubbles.Count; i++)
            {
                Bubble b = bubbles[i];
                if (!b.Rt.gameObject.activeSelf)
                { continue; }
                bool want = b.Keep;
                if (b.Candidate && (conversation == 0 ? kept == 0 && b == nearest :
                    b.Conversation == conversation && BubbleRank(b) < BubblesShown - kept))
                {
                    if (SaidRecently(b.Text.text, b.SpeakerId))
                    {
                        // Somebody else's bubble said the same a moment ago: this one is left unsaid (W5).
                        b.Remaining = 0f;
                    }
                    else
                    {
                        want = true;
                        NoteShown(b);
                    }
                }
                if (want != b.Shown)
                {
                    b.Shown = want;
                    UiMotion.Alpha(b.Group, want ? 1f : 0f, BubbleFade, want ? Ease.OutCubic : Ease.InCubic);
                    if (want)
                    {
                        b.Since = UiTime.Now;
                    }
                }
                if (!want && b.Remaining <= 0f && b.Group.alpha <= 0.002f && !UiMotion.Running(b.Group))
                {
                    b.Rt.gameObject.SetActive(false);
                }
            }
            SeparateBubbles(left, right, top, dt);
            for (int i = 0; i < bubbles.Count; i++)
            {
                Bubble b = bubbles[i];
                if (!b.Rt.gameObject.activeSelf)
                { continue; }
                Vector2 at = new Vector2(b.At.x, b.At.y + Mathf.Round(b.Lift));
                if (b.Rt.anchoredPosition != at)
                {
                    b.Rt.anchoredPosition = at;
                }
                // The tail stays under the speaker as far as the body reaches.
                Vector2 tail = new Vector2(Mathf.Round(Mathf.Clamp(b.HeadX - b.At.x, 14f, b.Width - 14f)), 4f);
                RectTransform trt = b.Tail.rectTransform;
                if (trt.anchoredPosition != tail)
                {
                    trt.anchoredPosition = tail;
                }
            }
        }

        /// <summary>
        /// Reserve the player's silhouette, the "me" plate and the numbers rising out of the mine. Give the oldest
        /// visible line first choice. A second line can face the other way or stack above it, with both tails clear.
        /// </summary>
        private void SeparateBubbles(float left, float right, float top, float dt)
        {
            PlayerAgent player = w.Player;
            if (player.Visible)
            {
                Vector2 foot = WorldToCanvas(player.Motor.X, player.Motor.Y);
                Vector2 head = WorldToCanvas(player.Motor.X, player.Motor.Y + w.Defs.Balance.agentHeightMeters * HelmetTop);
                float radius = Mathf.Max(28f, (head.y - foot.y) * 0.5f);
                float above = MePlateLift / Mathf.Max(0.01f, canvas.scaleFactor) + MarkerPlateHeight;
                blockers[blockersUsed++] = Rect.MinMaxRect(foot.x - radius, foot.y - 6f, foot.x + radius, head.y + above);
            }
            for (int i = 0; i < floats.Count && i < MaxFloats; i++)
            {
                blockers[blockersUsed++] = FloatBounds(floats[i]);
            }
            for (int i = 0; i < bubbles.Count; i++)
            {
                bubbles[i].Placed = false;
            }
            for (int step = 0; step < bubbles.Count; step++)
            {
                // The next shown one in the order they came on screen: each clears those placed before it.
                Bubble b = null;
                for (int i = 0; i < bubbles.Count; i++)
                {
                    Bubble c = bubbles[i];
                    if (c.Placed || !c.Rt.gameObject.activeSelf || (!c.Shown && c.Group.alpha <= 0.002f) || (b != null && c.Since >= b.Since))
                    { continue; }
                    b = c;
                }
                if (b == null)
                { break; }
                b.Placed = true;
                float x = b.At.x;
                float y = ClearSpeechHeight(b, x, b.At.y, top);
                // Switch the tail to the right if that frees a full line of vertical space.
                if (y - b.At.y >= b.Height || float.IsInfinity(y))
                {
                    float altX = Mathf.Round(Mathf.Clamp(b.HeadX + 24f - b.Width, left, Mathf.Max(left, right - b.Width)));
                    float altY = ClearSpeechHeight(b, altX, b.At.y, top);
                    if (altY + b.Height <= y && !float.IsInfinity(altY))
                    {
                        x = altX;
                        y = altY;
                    }
                }
                bool fits = !float.IsInfinity(y) && x + b.Width <= right;
                if (b.Body.enabled != fits)
                {
                    b.Body.enabled = fits;
                    b.Text.enabled = fits;
                    b.Tail.enabled = fits;
                }
                if (!fits)
                { continue; }
                // Move out of danger immediately. Ease only the descent, and only through free space.
                if (UiTime.Now - b.Since >= BubbleFade && y < b.At.y + b.Lift)
                {
                    float easedY = Mathf.Round(Mathf.Max(y, b.At.y + b.Lift - BubbleLiftSpeed * dt));
                    if (ClearSpeechHeight(b, x, easedY, top) == easedY) y = easedY;
                }
                b.At.x = x;
                b.Lift = y - b.At.y;
                blockers[blockersUsed++] = new Rect(x, y - BubbleTail, b.Width, b.Height + BubbleTail);
            }
        }

        private float ClearSpeechHeight(Bubble b, float x, float y, float top)
        {
            // Each jump clears at least one rectangle for good. Restart because the next row can be occupied too.
            for (int i = 0; i < blockersUsed; i++)
            {
                Rect r = blockers[i];
                float clearY = r.yMax + BubbleGap + BubbleTail;
                if (x + b.Width + BubbleGap <= r.xMin || x >= r.xMax + BubbleGap ||
                    y + b.Height + BubbleGap <= r.yMin || y >= clearY)
                { continue; }
                y = Mathf.Ceil(clearY);
                i = -1;
            }
            return y + b.Height <= top ? y : float.PositiveInfinity;
        }

        private static bool Nearer(Bubble a, Bubble b) => b == null || a.Distance < b.Distance ||
            (a.Distance == b.Distance && a.SpeakerId < b.SpeakerId);

        /// <summary>Number of nearer speakers in this conversation waiting for a slot.</summary>
        private int BubbleRank(Bubble b)
        {
            int rank = 0;
            for (int i = 0; i < bubbles.Count; i++)
            {
                Bubble o = bubbles[i];
                if (ReferenceEquals(o, b) || !o.Candidate || o.Conversation != b.Conversation)
                { continue; }
                if (Nearer(o, b))
                {
                    rank++;
                }
            }
            return rank;
        }

        /// <summary>The words of a bubble that came on screen, for SaidRecently (a ring of the last eight).</summary>
        private void NoteShown(Bubble b)
        {
            recentLines[recentNext] = b.Text.text;
            recentSpeakers[recentNext] = b.SpeakerId;
            recentAt[recentNext] = UiTime.Now;
            recentNext = (recentNext + 1) % RecentLines;
        }

        /// <summary>Someone other than this speaker had these words on screen within the last ten seconds (W5).</summary>
        private bool SaidRecently(string text, int speaker)
        {
            float now = UiTime.Now;
            for (int i = 0; i < RecentLines; i++)
            {
                if (recentLines[i] != null && recentSpeakers[i] != speaker && now - recentAt[i] < RecentLineSeconds && string.Equals(recentLines[i], text))
                { return true; }
            }
            return false;
        }

        /// <summary>The open sheet, popovers and menu this frame, in the world layer's units; with the question up everything blocks.</summary>
        private void FindBubbleBlockers()
        {
            blockersUsed = 0;
            AddBlocker(Panels.OpenArea);
            AddBlocker(recruitPop.IsOpen ? recruitPop.Panel : null);
            AddBlocker(crewPop.IsOpen ? crewPop.Panel : null);
            AddBlocker(detailPop.IsOpen ? detailPop.Panel : null);
            AddBlocker(Menu.PanelRect);
            AddBlocker(Front.VisibleRockHint);
            if (veinIncome != null && veinIncome.gameObject.activeSelf)
                AddBlocker(veinIncome.rectTransform);
            for (int i = 0; i < toasts.Length; i++)
            {
                Toast t = toasts[i];
                if (t != null && t.Rt.gameObject.activeSelf)
                { AddBlocker(t.Rt); }
            }
        }

        private void AddBlocker(RectTransform rt)
        {
            if (rt == null || blockersUsed >= blockers.Length)
            { return; }
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(rt, root, out min, out max);
            Vector2 origin = root.rect.min;
            blockers[blockersUsed++] = Rect.MinMaxRect(min.x - origin.x, min.y - origin.y, max.x - origin.x, max.y - origin.y);
        }

        /// <summary>The bubble (tail included, 8 px of margin) would touch something that is open over the mine.</summary>
        private bool BubbleBlocked(Bubble b)
        {
            if (Front.ConfirmOpen)
            { return true; }
            Rect r = Rect.MinMaxRect(b.At.x - Theme.S8, b.At.y - BubbleTail - Theme.S8, b.At.x + b.Width + Theme.S8, b.At.y + b.Height + Theme.S8);
            for (int i = 0; i < blockersUsed; i++)
            {
                if (r.Overlaps(blockers[i]))
                { return true; }
            }
            return false;
        }

        private void UpdateFloats(float dt)
        {
            UpdateVeinIncome();
            if (saleSumsUsed > 0)
            {
                FlushSales();
            }
            if (floats.Count == 0)
            { return; }
            Vector2 area = root.rect.size;
            for (int i = floats.Count - 1; i >= 0; i--)
            {
                FloatText f = floats[i];
                f.Age += dt;
                f.At = WorldToCanvas(f.X, f.Y);
                // A worker's number whose spot the view left is put away, not pinned to the edge of the safe box (W4).
                bool retire = f.Age >= f.Life || (f.Small && !InFloatBox(f.At + new Vector2(0f, f.Raise), 0f));
                if (!retire)
                {
                    PlaceFloat(f, area);
                    retire = f.Small && WorkerNumberBlocked(f.Text.rectTransform.anchoredPosition, f.Half);
                }
                if (retire)
                {
                    f.Text.gameObject.SetActive(false);
                    if (f.Plate != null)
                    {
                        f.Plate.gameObject.SetActive(false);
                    }
                    floatPool.Push(f);
                    floats.RemoveAt(i);
                    continue;
                }
                float left = f.Life - f.Age;
                float fadeFor = f.Sway ? f.Life * (1f - SaleFadeFrom) : 0.4f;
                if (left < fadeFor)
                {
                    // Through the renderer: a fade must not rebuild the text mesh every frame.
                    float alpha = f.Sway ? Mathf.SmoothStep(0f, 1f, left / fadeFor) : Mathf.Clamp01(left / 0.4f);
                    f.Text.canvasRenderer.SetAlpha(alpha);
                    if (f.IconA != null && f.IconA.gameObject.activeSelf)
                    {
                        f.IconA.canvasRenderer.SetAlpha(alpha);
                    }
                    if (f.IconB != null && f.IconB.gameObject.activeSelf)
                    {
                        f.IconB.canvasRenderer.SetAlpha(alpha);
                    }
                    if (f.Plate != null && f.Plate.gameObject.activeSelf)
                    {
                        f.Plate.canvasRenderer.SetAlpha(alpha);
                        f.PlateEdge.canvasRenderer.SetAlpha(alpha);
                    }
                }
            }
        }
    }
}
