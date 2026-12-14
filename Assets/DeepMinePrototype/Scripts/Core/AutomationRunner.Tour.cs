using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// -dmUiTour &lt;outDir&gt; [-dmTourFps 30]: the same pointer and key script played over the interface, every frame
    /// written as a JPG (half size) for a video, and the frames around each reaction (hover, press, window opening, tool
    /// change) also laid side by side at full size in strip_*.png so a still image shows the motion.
    /// The pointer and keys are device events on the injected mouse and keyboard (as in -dmInputRun). Game time moves a
    /// fixed 1/fps per frame (Time.captureFramerate), so the video plays at true speed however long a frame took to save.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private const int StripGap = 4;
        private int tourFps = 30;
        private string tourDir;
        private int tourFrame;
        private bool tourRecording;
        private RectTransform tourPointer;
        private RawImage tourPointerImage;
        private Texture2D tourArrow;
        private Texture2D tourSmall;
        private Color32[] tourSmallPixels;
        private readonly List<TourStrip> tourStrips = new List<TourStrip>();
        private StringBuilder tourLog;
        private double tourUnscaledSum;

        private sealed class TourStrip
        {
            public string Name;
            public RectInt Rect;
            public int Count;
            public int Step;
            public bool Half;
            public int Start;
            public int Taken;
            public int SlotW;
            public int SlotH;
            public int Cols;
            public int Rows;
            public Color32[] Pixels;
        }

        /// <summary>Where the old interface had its controls (1920x1080, from the top-left), for controls with no probe id.</summary>
        private static readonly Dictionary<string, Vector2> tourFallback = new Dictionary<string, Vector2>
        {
            { "panel_close", new Vector2(1475f, 210f) },
            { "up_buy0", new Vector2(1384f, 378f) },
            { "up_tab1", new Vector2(660f, 290f) },
            { "crew_row0_call", new Vector2(1364f, 436f) },
            { "crew_row0_more", new Vector2(1464f, 437f) },
            { "more_item0", new Vector2(1690f, 136f) },
            { "locate", new Vector2(1585f, 1028f) },
        };

        private Vector2 TourPt(string id)
        {
            RectTransform rt = host.Hud.ProbeRect(id);
            if (rt != null && rt.gameObject.activeInHierarchy)
            { return CenterOf(rt); }
            Vector2 f;
            if (tourFallback.TryGetValue(id, out f))
            { return new Vector2(f.x * ViewSize.Width / 1920f, (1080f - f.y) * ViewSize.Height / 1080f); }
            return new Vector2(-1f, -1f);
        }

        private void TourMark(string name)
        {
            tourLog.AppendLine(tourFrame.ToString("00000", CultureInfo.InvariantCulture) + "  " + (tourFrame / (float)tourFps).ToString("0.00", CultureInfo.InvariantCulture) + " s  " + name);
        }

        private static Texture2D MakePointerTexture()
        {
            string[] rows =
            {
                "X...........",
                "XX..........",
                "XoX.........",
                "XooX........",
                "XoooX.......",
                "XooooX......",
                "XoooooX.....",
                "XooooooX....",
                "XoooooooX...",
                "XooooooooX..",
                "XoooooXXXXX.",
                "XooXooX.....",
                "XoX.XooX....",
                "XX..XooX....",
                "X....XooX...",
                ".....XooX...",
                "......XX....",
            };
            int w = rows[0].Length;
            int h = rows.Length;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    char c = rows[y][x];
                    px[(h - 1 - y) * w + x] = c == 'X' ? new Color32(16, 18, 22, 255) : (c == 'o' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0));
                }
            }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        private void TourCreatePointer()
        {
            GameObject go = new GameObject("TourPointer", typeof(Canvas));
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            ViewSize.AdoptCanvas(c, Camera.main);
            c.sortingOrder = 32000;
            GameObject img = new GameObject("Arrow", typeof(RawImage));
            img.transform.SetParent(go.transform, false);
            tourPointerImage = img.GetComponent<RawImage>();
            tourPointerImage.raycastTarget = false;
            tourArrow = MakePointerTexture();
            tourPointer = (RectTransform)img.transform;
            tourPointer.anchorMin = Vector2.zero;
            tourPointer.anchorMax = Vector2.zero;
            tourPointer.pivot = new Vector2(0f, 1f);
            // The game picks its cursor late in the frame (HudController.Tick): follow it right before the canvases are drawn.
            Canvas.willRenderCanvases += TourSyncPointer;
        }

        private void TourSyncPointer()
        {
            if (tourPointer == null)
            { return; }
            // Hardware cursors are not in screenshots: the game's current one (UiCursor.Current) is drawn where the pointer
            // is, at its own size and hotspot. The built-in arrow is only for a build that sets no cursor.
            UiCursor.Shape shape = UiCursor.Current;
            Texture2D tex = shape != null ? shape.Texture : tourArrow;
            Vector2 hot = shape != null ? shape.Hotspot : Vector2.zero;
            if (tourPointerImage.texture != tex)
            {
                float k = shape != null ? 1f : 2f;
                tourPointerImage.texture = tex;
                tourPointer.sizeDelta = new Vector2(tex.width * k, tex.height * k);
            }
            tourPointer.anchoredPosition = new Vector2(Mathf.Round(injPos.x - hot.x), Mathf.Round(injPos.y + hot.y));
            tourPointerImage.color = (injLeft || injRight) ? new Color(1f, 0.82f, 0.35f, 1f) : Color.white;
        }

        private IEnumerator Glide(Vector2 to, int frames)
        {
            Vector2 from = injPos;
            for (int i = 1; i <= frames; i++)
            {
                float t = i / (float)frames;
                t = t * t * (3f - 2f * t);
                injPos = Vector2.Lerp(from, to, t);
                QueueMouse();
                yield return null;
            }
        }

        /// <summary>Moves onto a control and rests there. False (nothing done) when this interface has no such control.</summary>
        private IEnumerator HoverId(string id, int move, int hold)
        {
            Vector2 p = TourPt(id);
            if (p.x < 0f)
            {
                TourMark("  (no control '" + id + "' here)");
                yield break;
            }
            yield return Glide(p, move);
            yield return Frames(hold);
        }

        private IEnumerator PressHere(bool right, int held)
        {
            if (right)
            {
                injRight = true;
            }
            else
            {
                injLeft = true;
            }
            QueueMouse();
            yield return Frames(held);
            if (right)
            {
                injRight = false;
            }
            else
            {
                injLeft = false;
            }
            QueueMouse();
            yield return Frames(2);
        }

        private IEnumerator ClickId(string id, int move, int held)
        {
            Vector2 p = TourPt(id);
            if (p.x < 0f)
            {
                TourMark("  (no control '" + id + "' here)");
                yield break;
            }
            yield return Glide(p, move);
            yield return Frames(4);
            yield return PressHere(false, held);
        }

        private RectInt TourRectAround(Vector2 c, int w, int h)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(c.x - w * 0.5f), 0, Mathf.Max(0, ViewSize.Width - w));
            int y = Mathf.Clamp(Mathf.RoundToInt(c.y - h * 0.5f), 0, Mathf.Max(0, ViewSize.Height - h));
            return new RectInt(x, y, Mathf.Min(w, ViewSize.Width), Mathf.Min(h, ViewSize.Height));
        }

        private RectInt TourFullRect()
        {
            return new RectInt(0, 0, ViewSize.Width, ViewSize.Height);
        }

        /// <summary>From this frame on, every step-th frame of the given screen rectangle goes into strip_name.png.</summary>
        private void BeginStrip(string name, RectInt rect, int count, int step, bool half)
        {
            TourStrip s = new TourStrip();
            s.Name = name;
            s.Rect = rect;
            s.Count = count;
            s.Step = Mathf.Max(1, step);
            s.Half = half;
            s.Start = tourFrame;
            s.SlotW = half ? rect.width / 2 : rect.width;
            s.SlotH = half ? rect.height / 2 : rect.height;
            s.Cols = Mathf.Clamp(1920 / (s.SlotW + StripGap), 1, count);
            s.Rows = (count + s.Cols - 1) / s.Cols;
            s.Pixels = new Color32[s.Cols * (s.SlotW + StripGap) * s.Rows * (s.SlotH + StripGap)];
            Color32 gap = new Color32(200, 40, 120, 255);
            for (int i = 0; i < s.Pixels.Length; i++)
            {
                s.Pixels[i] = gap;
            }
            tourStrips.Add(s);
            TourMark("  strip " + name + " (" + count + " frames, every " + s.Step + ")");
        }

        private void TourFillStrip(TourStrip s, Color32[] src, int sw)
        {
            int slot = s.Taken;
            int col = slot % s.Cols;
            int row = slot / s.Cols;
            int stride = s.Cols * (s.SlotW + StripGap);
            int ox = col * (s.SlotW + StripGap);
            int oy = (s.Rows - 1 - row) * (s.SlotH + StripGap) + StripGap;
            for (int y = 0; y < s.SlotH; y++)
            {
                int o = (oy + y) * stride + ox;
                if (s.Half)
                {
                    int r0 = (s.Rect.y + y * 2) * sw + s.Rect.x;
                    int r1 = r0 + sw;
                    for (int x = 0; x < s.SlotW; x++)
                    {
                        Color32 a = src[r0 + x * 2];
                        Color32 b = src[r0 + x * 2 + 1];
                        Color32 c = src[r1 + x * 2];
                        Color32 d = src[r1 + x * 2 + 1];
                        s.Pixels[o + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2), (byte)((a.b + b.b + c.b + d.b + 2) >> 2), 255);
                    }
                }
                else
                {
                    Array.Copy(src, (s.Rect.y + y) * sw + s.Rect.x, s.Pixels, o, s.SlotW);
                }
            }
            s.Taken++;
        }

        private void TourWriteStrip(TourStrip s)
        {
            int w = s.Cols * (s.SlotW + StripGap);
            int h = s.Rows * (s.SlotH + StripGap);
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(s.Pixels);
            File.WriteAllBytes(Path.Combine(tourDir, "strip_" + s.Name + ".png"), t.EncodeToPNG());
            Destroy(t);
            s.Pixels = null;
        }

        private IEnumerator TourCaptureLoop()
        {
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            while (tourRecording)
            {
                yield return endOfFrame;
                tourUnscaledSum += Time.unscaledDeltaTime;
                Texture2D full = ViewSize.Grab();
                Color32[] src = full.GetPixels32();
                int sw = full.width;
                int sh = full.height;
                int dw = sw / 2;
                int dh = sh / 2;
                if (tourSmall == null)
                {
                    tourSmall = new Texture2D(dw, dh, TextureFormat.RGB24, false);
                    tourSmallPixels = new Color32[dw * dh];
                }
                for (int y = 0; y < dh; y++)
                {
                    int r0 = y * 2 * sw;
                    int r1 = r0 + sw;
                    int o = y * dw;
                    for (int x = 0; x < dw; x++)
                    {
                        Color32 a = src[r0 + x * 2];
                        Color32 b = src[r0 + x * 2 + 1];
                        Color32 c = src[r1 + x * 2];
                        Color32 d = src[r1 + x * 2 + 1];
                        tourSmallPixels[o + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2), (byte)((a.b + b.b + c.b + d.b + 2) >> 2), 255);
                    }
                }
                tourSmall.SetPixels32(tourSmallPixels);
                File.WriteAllBytes(Path.Combine(tourDir, "f" + tourFrame.ToString("00000", CultureInfo.InvariantCulture) + ".jpg"), tourSmall.EncodeToJPG(80));
                for (int i = 0; i < tourStrips.Count; i++)
                {
                    TourStrip s = tourStrips[i];
                    if (s.Pixels == null || s.Taken >= s.Count || (tourFrame - s.Start) % s.Step != 0)
                    { continue; }
                    TourFillStrip(s, src, sw);
                    if (s.Taken >= s.Count)
                    {
                        TourWriteStrip(s);
                    }
                }
                Destroy(full);
                tourFrame++;
            }
        }

        private IEnumerator UiTour(string outDir)
        {
            Directory.CreateDirectory(outDir);
            tourDir = outDir;
            tourLog = new StringBuilder();
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            tourFps = Mathf.Clamp(Mathf.RoundToInt(ArgFloat("-dmTourFps", 30f)), 10, 60);
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            HudController hud = host.Hud;
            CameraController cam = host.CameraCtl;
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            SetWeather(w, WeatherKind.Clear, 12);
            w.DevToolsUsed = true;
            yield return WaitReal(2.0f);
            TourCreatePointer();
            injPos = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.55f);
            QueueMouse();
            Time.captureFramerate = tourFps;
            // Interface motion runs on UiTime: one video frame per rendered frame, like the game clock.
            UiTime.FixedStep = 1f / tourFps;
            tourRecording = true;
            StartCoroutine(TourCaptureLoop());
            yield return Frames(20);

            // --- Q. The tutorial card, first, on the untouched mine (later every step would be done already and there
            // would be no card): it comes in, a step is ticked off and the next one takes its place, and it steps aside
            // for a sheet that would cover it.
            TourMark("Q tutorial card");
            RectInt cardRect = TourRectAround(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height - 70f), 620, 130);
            BeginStrip("q_tutorial_card", cardRect, 9, 1, false);
            host.TutorialStep = TutorialController.Dig;
            yield return Frames(24);
            // The first step, done by decree (no ore is dug here): green tick, then the second step fades in over it.
            long tourMined = p.LifetimeCellsMined;
            p.LifetimeCellsMined = Math.Max(1, tourMined);
            BeginStrip("q_step_done", cardRect, 9, 2, false);
            yield return Frames(32);
            BeginStrip("q_step_next", cardRect, 12, 1, false);
            yield return Frames(24);
            // The map (980 wide) would cover the card: it slides left with the sheet, in the same 160 ms.
            BeginStrip("q_card_moves", new RectInt(0, ViewSize.Height - 240, ViewSize.Width, 240), 8, 1, true);
            yield return TapKey(Key.Tab);
            yield return Frames(22);
            yield return TapKey(Key.Escape);
            yield return Frames(14);
            host.EndTutorial();
            p.LifetimeCellsMined = tourMined;
            yield return Frames(10);

            // --- 0. A new mine: hiring is still locked. Its tooltip, a click on it (shake, small panel), then the setup.
            TourMark("0 locked rail button, money count, unlock message");
            Vector2 lockedAt = TourPt("recruit");
            RectInt railRect = TourRectAround(lockedAt + new Vector2(-250f, -60f), 640, 320);
            BeginStrip("0_locked_tip", railRect, 6, 4, false);
            yield return HoverId("recruit", 12, 18);
            BeginStrip("0_locked_click", railRect, 12, 1, false);
            yield return PressHere(false, 2);
            yield return Frames(20);
            yield return TapKey(Key.Escape);
            yield return Frames(8);
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.55f), 10);
            // Setup by function call: money, hiring unlocked, three workers standing by the camp.
            BeginStrip("0_money_count", TourRectAround(TourPt("money") + new Vector2(160f, 0f), 520, 110), 12, 1, false);
            w.Wallet.Earn(500000);
            yield return Frames(16);
            BeginStrip("0_unlock_toast", TourRectAround(new Vector2(ViewSize.Width * 0.5f, 150f), 760, 220), 10, 1, false);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            w.ApplyAllStats();
            yield return Frames(14);
            DebugWorldTools.SpawnWorker(w, 6.4, 0.0);
            DebugWorldTools.SpawnWorker(w, 7.4, 0.0);
            DebugWorldTools.SpawnWorker(w, 8.3, 0.0);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                w.Crew.StopWork(w.Crew.Workers[i]);
            }
            yield return Frames(40);

            // --- A. Rest on each main button.
            TourMark("A hover the main buttons");
            Vector2 first = TourPt("upgrades");
            // The rail runs down the right edge; its tooltips open to its left.
            BeginStrip("a_hover_main", TourRectAround(first + new Vector2(-250f, -150f), 640, 400), 8, 3, false);
            string[] main = { "upgrades", "build", "recruit", "crew", "map", "more" };
            for (int i = 0; i < main.Length; i++)
            {
                if (i == 1)
                {
                    // Frame by frame from one button to the next: the tooltip stays while the pointer is on the first
                    // and reads the second button's own text from the first frame it is over it.
                    BeginStrip("a_hover_next", TourRectAround(first + new Vector2(-250f, -150f), 640, 400), 12, 1, false);
                }
                yield return HoverId(main[i], 9, 15);
            }

            // --- B. Upgrades window: open, rest on a buy button, buy, change tab, close.
            TourMark("B upgrades window");
            yield return HoverId("upgrades", 10, 6);
            BeginStrip("b_window_open", TourFullRect(), 8, 1, true);
            yield return PressHere(false, 3);
            yield return Frames(20);
            Vector2 buy = TourPt("up_buy0");
            // Resting on a row: what the upgrade does is its tooltip.
            yield return Glide(buy + new Vector2(-330f, 0f), 12);
            // Wide enough for the row's tooltip, which sits beside the sheet, left of it.
            BeginStrip("b_row_tip", TourRectAround(buy + new Vector2(-420f, -40f), 980, 180), 4, 5, false);
            yield return Frames(20);
            yield return Glide(buy, 8);
            // The whole row: its hover fill, the press, and the row answering the purchase (level, values, next price).
            BeginStrip("b_press_buy", TourRectAround(buy + new Vector2(-244f, 0f), 640, 100), 14, 2, false);
            yield return Frames(3);
            yield return PressHere(false, 4);
            yield return Frames(24);
            Vector2 tab = TourPt("up_tab1");
            yield return Glide(tab, 10);
            yield return Frames(4);
            // Another tab: the fill slides across and the two lists cross-fade.
            BeginStrip("b_tab_switch", TourRectAround(tab + new Vector2(190f, -130f), 640, 340), 8, 1, false);
            yield return PressHere(false, 3);
            yield return Frames(15);
            // Another sheet by key while this one is open: the frame takes its size at once, the bodies cross-fade.
            BeginStrip("b_sheet_switch", TourFullRect(), 8, 1, true);
            yield return TapKey(Key.B);
            yield return Frames(14);
            yield return TapKey(Key.U);
            yield return Frames(12);
            yield return HoverId("panel_close", 10, 6);
            BeginStrip("b_window_close", TourFullRect(), 8, 1, true);
            yield return PressHere(false, 3);
            yield return Frames(15);

            // --- C. Crew window by key, a row's buttons, a row menu.
            TourMark("C crew window (key C)");
            yield return TapKey(Key.E);
            yield return Frames(20);
            Vector2 rowCall = TourPt("crew_row0_call");
            if (rowCall.x >= 0f)
            {
                // From the column heads onto the first row: its fill and its three buttons fade in.
                yield return Glide(rowCall + new Vector2(-320f, 40f), 10);
                yield return Frames(4);
                BeginStrip("c_row_hover", TourRectAround(rowCall + new Vector2(-230f, 0f), 640, 110), 8, 1, false);
                yield return Glide(rowCall + new Vector2(-320f, 0f), 2);
                yield return Frames(8);
            }
            yield return HoverId("crew_row0_call", 12, 10);
            Vector2 rowMore = TourPt("crew_row0_more");
            yield return Glide(rowMore, 8);
            BeginStrip("c_row_menu", TourRectAround(rowMore + new Vector2(-120f, -150f), 560, 460), 6, 1, false);
            yield return PressHere(false, 3);
            yield return Frames(20);
            yield return TapKey(Key.Escape);
            yield return Frames(8);
            Vector2 rowCheck = TourPt("crew_row0_check");
            if (rowCheck.x >= 0f)
            {
                // A tick brings the bar of orders up from under the sheet's edge; no tick, and it goes back.
                yield return Glide(rowCheck, 10);
                yield return Frames(4);
                BeginStrip("c_bulk_bar", TourRectAround(new Vector2(ViewSize.Width - 92f * ViewSize.Width / 1920f - 490f * ViewSize.Width / 1920f, 210f * ViewSize.Height / 1080f), 1000, 260), 10, 1, false);
                yield return PressHere(false, 3);
                yield return Frames(16);
                yield return PressHere(false, 3);
                yield return Frames(10);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(12);

            // --- D. Hiring window.
            TourMark("D hiring window, build tiles");
            yield return ClickId("recruit", 12, 3);
            yield return Frames(20);
            Vector2 hire = TourPt("recruit_hire");
            if (hire.x >= 0f)
            {
                // The one buying button of a resume: the applicant is hired and the card leaves the list.
                yield return Glide(hire, 12);
                yield return Frames(4);
                BeginStrip("d_hire", TourFullRect(), 6, 2, true);
                yield return PressHere(false, 3);
                yield return Frames(18);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(12);
            // Build: a tile that is not unlocked yet says no and leads to the upgrade that opens it.
            yield return TapKey(Key.B);
            yield return Frames(14);
            Vector2 tile = TourPt("build_tile1");
            if (tile.x >= 0f)
            {
                yield return Glide(tile, 12);
                yield return Frames(4);
                BeginStrip("d_build_locked", TourFullRect(), 8, 2, true);
                yield return PressHere(false, 3);
                yield return Frames(24);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);

            // --- E. The "more" menu.
            TourMark("E more menu");
            Vector2 more = TourPt("more");
            yield return Glide(more, 10);
            BeginStrip("e_menu_open", TourRectAround(more + new Vector2(-120f, -180f), 520, 520), 6, 1, false);
            yield return PressHere(false, 3);
            yield return Frames(15);
            yield return HoverId("more_item0", 8, 12);
            yield return TapKey(Key.Escape);
            yield return Frames(6);
            yield return Glide(new Vector2(ViewSize.Width * 0.45f, ViewSize.Height * 0.62f), 10);
            if (hud.Menu != null && hud.Menu.IsOpen)
            {
                yield return PressHere(false, 2);
            }
            yield return Frames(10);

            // --- F. My miner's card.
            TourMark("F miner card");
            yield return HoverId("sell", 14, 12);
            Vector2 detail = TourPt("detail");
            yield return Glide(detail, 8);
            BeginStrip("f_card_detail", TourRectAround(TourPt("card") + new Vector2(20f, 60f), 440, 420), 6, 1, false);
            yield return PressHere(false, 3);
            yield return Frames(20);
            yield return ClickId("detail", 4, 3);
            yield return Frames(12);

            // --- H. World: right click digs, drag moves the view.
            TourMark("H world orders");
            Vector2 ground = ScreenOf(p.Motor.X + 1.3, -0.2);
            yield return Glide(ground, 12);
            // The pointer rests on the ground: the world tooltip comes up after its delay, and the press hides it.
            BeginStrip("h_world_tip", TourRectAround(ground + new Vector2(0f, -40f), 760, 240), 6, 3, false);
            yield return Frames(20);
            // My miner walks up and strikes: the state line under the bars says so while it lasts.
            BeginStrip("h_capsule_state", TourRectAround(TourPt("card") + new Vector2(10f, 10f), 460, 130), 6, 10, false);
            yield return PressHere(true, 3);
            yield return Frames(70);
            Vector2 sky = ScreenOf(cam.FocusX + 1.0, 2.4);
            yield return Glide(sky, 10);
            injLeft = true;
            QueueMouse();
            yield return Frames(2);
            yield return Glide(sky + new Vector2(-260f, 80f), 14);
            injLeft = false;
            QueueMouse();
            yield return Frames(12);
            yield return TapKey(Key.F);
            yield return Frames(36);

            // --- I. Instant return: before it is bought, and after.
            TourMark("I instant return");
            BeginStrip("i_recall_locked", TourRectAround(TourPt("card") + new Vector2(60f, 0f), 520, 300), 6, 6, false);
            yield return HoverId("recall", 12, 16);
            yield return Frames(8);
            // A click on the locked button: it shakes and leads to the upgrade that unlocks it.
            BeginStrip("i_recall_shake", TourRectAround(TourPt("card") + new Vector2(60f, 0f), 520, 300), 8, 1, false);
            // ... and the whole screen: the upgrade row it leads to is scrolled into view and lit for a moment.
            BeginStrip("i_recall_row", TourFullRect(), 6, 8, true);
            yield return PressHere(false, 2);
            yield return Frames(46);
            yield return TapKey(Key.Escape);
            yield return Frames(8);
            // G while it is still locked, the pointer elsewhere: the button shakes and its tooltip is held up for 2 s.
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.55f), 10);
            yield return Frames(12);
            BeginStrip("i_recall_key", TourRectAround(TourPt("card") + new Vector2(60f, 30f), 520, 240), 12, 1, false);
            yield return TapKey(Key.G);
            yield return Frames(70);
            long price = w.Upgrades.NextCost(w.Defs.GetUpgrade("player.recall"));
            // The purchase, seen on the capsule: the price chip becomes the button, which swells once with a green ring (M15).
            BeginStrip("i_recall_bought", TourRectAround(TourPt("card") + new Vector2(60f, 0f), 520, 300), 18, 1, false);
            w.Wallet.Earn(price);
            DebugWorldTools.BuyWithChain(w, "player.recall");
            w.ApplyAllStats();
            yield return Frames(15);
            yield return Glide(ScreenOf(p.Motor.X + 5.0, 0.9), 12);
            yield return PressHere(true, 3);
            yield return Frames(60);
            BeginStrip("i_recall_use", TourRectAround(TourPt("card") + new Vector2(60f, 0f), 520, 300), 6, 3, false);
            yield return ClickId("recall", 14, 3);
            yield return Frames(35);

            // --- J. Pause and speed.
            TourMark("J pause and speed");
            Vector2 pause = TourPt("pause");
            yield return Glide(pause, 14);
            BeginStrip("j_pause", TourRectAround(pause + new Vector2(0f, 60f), 520, 240), 8, 2, false);
            yield return Frames(6);
            yield return PressHere(false, 3);
            yield return Frames(22);
            yield return PressHere(false, 3);
            yield return Frames(10);
            yield return ClickId("speed", 8, 3);
            yield return Frames(22);
            yield return TapKey(Key.Escape);
            yield return Frames(6);
            if (hud.Menu != null && hud.Menu.IsOpen)
            {
                yield return Glide(new Vector2(ViewSize.Width * 0.45f, ViewSize.Height * 0.62f), 8);
                yield return PressHere(false, 2);
            }
            yield return Frames(15);

            // --- K. Kit sample: a row with a tooltip and a button inside it with its own.
            TourMark("K nested tooltips (kit sample)");
            hud.ToggleKitGallery();
            // The sample holds one tooltip up for its screenshot; while that shows, every other tooltip would come at once.
            UiTooltip.Flash(null, 0f);
            yield return Frames(6);
            Vector2 kitRow = TourPt("kit_row0");
            Vector2 kitBuy0 = TourPt("kit_buy0");
            Vector2 kitBuy1 = TourPt("kit_buy1");
            if (kitRow.x >= 0f && kitBuy0.x >= 0f && kitBuy1.x >= 0f)
            {
                // Wide enough for the tooltips, which sit beside the sheet (left of it), level with their row.
                RectInt kitRect = TourRectAround(kitBuy0 + new Vector2(-400f, -80f), 980, 300);
                // From the sheet's header: no tooltip there, and long enough there for the last one to be forgotten.
                yield return Glide(kitRow + new Vector2(0f, 70f), 10);
                yield return Frames(12);
                BeginStrip("k_nested_tips", kitRect, 12, 6, false);
                // Rest on the row: its tooltip. Onto the button: the button's. Back onto the row: the row's again.
                yield return Glide(kitRow, 6);
                yield return Frames(16);
                yield return Glide(kitBuy0, 6);
                yield return Frames(8);
                yield return Glide(kitRow, 6);
                yield return Frames(8);
                yield return Glide(kitBuy0, 5);
                yield return Frames(4);
                // Straight to a price out of reach two rows down, in one frame: its tooltip, with its own text, at once.
                BeginStrip("k_tip_jump", kitRect, 6, 1, false);
                yield return Frames(2);
                yield return Glide(kitBuy1, 1);
                yield return Frames(8);
            }
            hud.ToggleKitGallery();
            yield return Frames(4);

            // --- L. A tooltip with live values (the depth block): its text is put together when it shows.
            TourMark("L live tooltip (depth)");
            Vector2 depth = TourPt("depth");
            if (depth.x >= 0f)
            {
                BeginStrip("l_depth_tip", TourRectAround(depth + new Vector2(140f, -70f), 640, 260), 4, 8, false);
                yield return Glide(depth, 12);
                yield return Frames(18);
            }
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f), 10);
            yield return Frames(6);

            // --- N. Messages: one comes in, the same again counts in place, another one stacks, both leave.
            TourMark("N messages");
            Vector2 toastAt = new Vector2(ViewSize.Width * 0.5f, 190f);
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f), 8);
            BeginStrip("n_toast_in", TourRectAround(toastAt, 760, 240), 8, 1, false);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Positive);
            yield return Frames(14);
            BeginStrip("n_toast_stack", TourRectAround(toastAt, 760, 240), 8, 2, false);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Positive);
            yield return Frames(8);
            hud.ShowToast(w.Defs.Loc.T("fail.unreachable"), Theme.Danger);
            yield return Frames(76);
            // Every frame from just before the first of the two leaves until both are gone.
            BeginStrip("n_toast_out", TourRectAround(toastAt + new Vector2(0f, -20f), 620, 150), 21, 1, false);
            yield return Frames(40);

            // --- O. Build tool: its chip in the dock at the bottom centre, the frame in the build colour.
            TourMark("O build tool");
            // The sale point has to be bought first: the HUD refuses a build tool that is still locked (setup by function call).
            if (w.Upgrades.Level("build.outpost") <= 0)
            {
                w.Wallet.Earn(w.Upgrades.NextCost(w.Defs.GetUpgrade("build.outpost")));
                DebugWorldTools.BuyWithChain(w, "build.outpost");
                w.ApplyAllStats();
                yield return Frames(4);
            }
            BeginStrip("o_build_mode", TourFullRect(), 6, 2, true);
            BeginStrip("o_build_chip", TourRectAround(new Vector2(ViewSize.Width * 0.5f, 80f), 700, 200), 10, 1, false);
            host.SetMode(InteractionMode.BuildOutpost);
            yield return Frames(20);
            yield return HoverId("mode_cancel", 10, 14);
            yield return PressHere(false, 3);
            yield return Frames(14);
            // --- P. The question before a restart: scrim and box come in, Esc takes them away.
            TourMark("P restart question");
            RectInt askRect = TourRectAround(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.5f), 640, 320);
            BeginStrip("p_dialog_open", askRect, 8, 1, false);
            hud.Front.AskRestart();
            yield return Frames(18);
            BeginStrip("p_dialog_close", askRect, 6, 1, false);
            yield return TapKey(Key.Escape);
            yield return Frames(10);

            // --- R. Clicks inside the other sheets: a fold of the settings, a crew filter, a spot on the map.
            TourMark("R settings fold, crew filter, map click");
            hud.Panels.Show(PanelId.Settings);
            yield return Frames(14);
            Vector2 fold = TourPt("settings_fold0");
            if (fold.x >= 0f)
            {
                yield return Glide(fold, 12);
                yield return Frames(4);
                BeginStrip("r_settings_fold", TourFullRect(), 4, 2, true);
                yield return PressHere(false, 3);
                yield return Frames(14);
            }
            yield return TapKey(Key.E);
            yield return Frames(14);
            Vector2 filter = TourPt("crew_filter1");
            if (filter.x >= 0f)
            {
                yield return Glide(filter, 12);
                yield return Frames(4);
                BeginStrip("r_crew_filter", TourRectAround(filter + new Vector2(380f, -110f), 1000, 300), 6, 1, false);
                yield return PressHere(false, 3);
                yield return Frames(14);
            }
            yield return TapKey(Key.Tab);
            yield return Frames(16);
            Vector2 mapAt = TourPt("map_image");
            if (mapAt.x >= 0f)
            {
                // A click on the map: the game view goes there (to the free part of the screen) and the sheet stays.
                yield return Glide(mapAt + new Vector2(-120f, 60f), 12);
                yield return Frames(4);
                BeginStrip("r_map_click", TourFullRect(), 6, 2, true);
                yield return PressHere(false, 3);
                yield return Frames(16);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            yield return TapKey(Key.F);
            yield return Frames(20);

            // --- S. The pack fills: with ore in it the sell button names its worth; past 90 % the bar flashes and the button turns amber.
            TourMark("S pack fills past 90 %");
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f), 8);
            RectInt capsuleRect = TourRectAround(TourPt("card") + new Vector2(30f, 20f), 480, 150);
            MaterialDef tourOre = w.Defs.Materials.Get(1);
            if (tourOre != null && tourOre.MassGrams > 0)
            {
                p.Backpack.Clear();
                yield return Frames(6);
                BeginStrip("s_pack_some", capsuleRect, 8, 1, false);
                p.Backpack.Add(1, (long)(p.Backpack.CapacityGrams * 0.5) / tourOre.MassGrams, tourOre.MassGrams);
                yield return Frames(16);
                BeginStrip("s_pack_full", capsuleRect, 14, 1, false);
                p.Backpack.Add(1, (long)(p.Backpack.CapacityGrams * 0.43) / tourOre.MassGrams, tourOre.MassGrams);
                yield return Frames(26);
            }

            // --- T. One more applicant arrives: no message, the badge on the rail counts on and swells for a moment.
            TourMark("T another applicant");
            Vector2 recruitAt = TourPt("recruit");
            BeginStrip("t_badge_pulse", TourRectAround(recruitAt + new Vector2(-40f, 0f), 240, 200), 12, 1, false);
            w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            yield return Frames(20);

            // --- U. No way out: the rescue button comes in above the capsule, and goes when there is a way again.
            TourMark("U rescue button");
            BeginStrip("u_rescue_in", TourRectAround(TourPt("card") + new Vector2(30f, 50f), 480, 200), 10, 1, false);
            p.Motor.Isolated = true;
            yield return Frames(20);
            BeginStrip("u_rescue_out", TourRectAround(TourPt("card") + new Vector2(30f, 50f), 480, 200), 10, 1, false);
            p.Motor.Isolated = false;
            yield return Frames(18);

            // --- V. Critique round 2 (f1): a tutorial step points at its target once (the sale point's marker, then a
            // rail button: a ring that swells twice).
            TourMark("V tutorial pulse");
            Facility tourCamp = w.Facilities.HQ;
            if (tourCamp != null)
            {
                cam.ZoomIndex = 4;
                cam.LookAt(tourCamp.x + 2.0, 1.6);
                yield return Frames(10);
                long tourSales = w.Sales.SalesCount;
                long minedNow = p.LifetimeCellsMined;
                w.Sales.SalesCount = 0;
                p.LifetimeCellsMined = Math.Max(1, minedNow);
                BeginStrip("v_pulse_sale", TourFullRect(), 8, 2, true);
                host.TutorialStep = TutorialController.Sell;
                yield return Frames(30);
                host.EndTutorial();
                w.Sales.SalesCount = tourSales;
                p.LifetimeCellsMined = minedNow;
                yield return Frames(10);
            }
            Vector2 upgradesAt = TourPt("upgrades");
            if (upgradesAt.x >= 0f)
            {
                BeginStrip("v_pulse_rail", TourRectAround(upgradesAt + new Vector2(-40f, 0f), 240, 200), 10, 2, false);
                hud.PulseTutorialTarget(2);
                yield return Frames(24);
            }

            // --- W. Critique round 2 (f2): what the motion critic could not see: G on the bought return (the view jumps to
            // the camp).
            TourMark("W G on the bought return");
            cam.ZoomIndex = 4;
            yield return TapKey(Key.F);
            yield return Frames(20);
            // My miner walks off first, so the return has somewhere to come back from.
            yield return Glide(ScreenOf(p.Motor.X + 4.0, 0.9), 10);
            yield return PressHere(true, 3);
            yield return Frames(45);
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f), 8);
            BeginStrip("w_recall_g", TourFullRect(), 8, 2, true);
            yield return TapKey(Key.G);
            yield return Frames(20);

            // --- X. Critique round 2 (f3): a quick double click on a price (the second click lands on the tick and buys
            // nothing, M12), and the crew sheet with 500 workers sorted by state: the rows keep their order between the
            // refreshes (P1). Setup by function call: developer money, 500 workers placed at the camp.
            TourMark("X double click on a price, 500 workers sorted by state");
            w.Wallet.Earn(100000000);
            // Part W's walk can end at the station, which opens 강화 by itself: then the key would close it again.
            if (hud.Panels.Open != PanelId.Upgrades)
            {
                yield return TapKey(Key.U);
            }
            else
            {
                yield return Frames(4);
            }
            yield return Frames(14);
            Vector2 firstPrice = TourPt("up_buy0");
            if (firstPrice.x >= 0f)
            {
                yield return Glide(firstPrice, 10);
                yield return Frames(6);
                int before = w.Upgrades.Level("economy.sell");
                BeginStrip("x_buy_double", TourRectAround(firstPrice + new Vector2(-244f, 0f), 640, 100), 14, 1, false);
                yield return PressHere(false, 2);
                yield return PressHere(false, 2);
                yield return Frames(14);
                TourMark("  levels bought by the double click: " + (w.Upgrades.Level("economy.sell") - before));
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            for (int i = 0; i < 500; i++)
            {
                DebugWorldTools.SpawnWorker(w, 4.0 + (i * 0.731) % 14.0, 0.0);
            }
            yield return Frames(20);
            yield return TapKey(Key.E);
            yield return Frames(16);
            if (hud.Panels.Crew != null)
            {
                // Everyone (part R left the list on "mining", whose members change with every state), sorted by state.
                hud.Panels.Crew.SetStateFilter(0);
                hud.Panels.Crew.SetSort(3);
            }
            yield return Glide(new Vector2(ViewSize.Width * 0.2f, ViewSize.Height * 0.5f), 8);
            BeginStrip("x_crew_by_state", TourFullRect(), 8, 10, true);
            yield return Frames(84);
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            yield return TourWorldRound3(w, p, hud, cam);
            yield return TourHudRound3(w, p, hud, cam);
            yield return TourSheetsRound3(w, hud);
            yield return TourRound4(w, p, hud, cam);
            yield return TourRound4Sheets(w, p, hud, cam);
            yield return TourBridge(w, p, hud, cam);
            TourMark("end");

            tourRecording = false;
            yield return null;
            yield return null;
            Time.captureFramerate = 0;
            UiTime.FixedStep = 0f;
            Canvas.willRenderCanvases -= TourSyncPointer;
            for (int i = 0; i < tourStrips.Count; i++)
            {
                if (tourStrips[i].Pixels != null && tourStrips[i].Taken > 0)
                {
                    TourWriteStrip(tourStrips[i]);
                }
            }
            File.WriteAllText(Path.Combine(outDir, "record.txt"), "frames " + tourFrame + " fps " + tourFps + " size " + (tourSmall != null ? tourSmall.width + "x" + tourSmall.height : "?") + "\n");
            tourLog.AppendLine();
            tourLog.AppendLine("frames " + tourFrame + " at " + tourFps + " fps = " + (tourFrame / (float)tourFps).ToString("0.0", CultureInfo.InvariantCulture) + " s of video. Mean real time per frame while recording: " + (tourUnscaledSum / Math.Max(1, tourFrame) * 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " ms (Time.unscaledDeltaTime).");
            tourLog.AppendLine("Setup by function call (part 0, while recording): $5,000 of developer money, hiring unlocked, three workers placed and stopped; the instant return was bought with developer money in part I; the messages of part N and the build tool of part O were started by function call (the lift bought with developer money first).");
            File.WriteAllText(Path.Combine(outDir, "tour.txt"), tourLog.ToString());
            yield return null;
            Application.Quit();
        }

        /// <summary>
        /// Part Y, critique round 3 (g1): the world layer. A right click on the ground (the outline and the ring that
        /// answers the click) and a pointer deeper in (the dashed line to the face that would be struck), G after a walk (my
        /// miner fades where he was and flashes where he lands), a map click (one glide), my miner's diamond and plate in a
        /// crowd, and the sky at 18:00 with the pause pressed right after it.
        /// </summary>
        private IEnumerator TourWorldRound3(GameWorld w, PlayerAgent p, HudController hud, CameraController cam)
        {
            TourMark("Y world layer: dig outline and echo, return, map glide, me, sunset");
            Vector2 middle = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f);
            Facility hq = w.Facilities.HQ;
            double groundX = (hq != null ? hq.x : 0.0) + 6.5;
            cam.ZoomIndex = 3;
            cam.LookAt(groundX, -0.4);
            yield return Frames(10);
            // A right click on the ground right of the camp: one strike, one ring where it strikes.
            Vector2 ground = ScreenOf(groundX, -0.25);
            yield return Glide(ground, 10);
            yield return Frames(6);
            BeginStrip("y_dig_echo", TourRectAround(ground, 360, 220), 8, 1, false);
            yield return PressHere(true, 2);
            yield return Frames(12);
            // Deeper in, where no face is open: the outline sits on the face that would be struck, a dashed line leads there.
            Vector2 deep = ScreenOf(groundX + 0.3, -1.3);
            BeginStrip("y_dig_leash", TourRectAround((ground + deep) * 0.5f, 480, 360), 4, 4, false);
            yield return Glide(deep, 10);
            yield return Frames(10);

            // G after a walk: the miner fades where he was (80 ms), flashes white for two frames where he lands, a ring
            // grows at his feet; the return button answers the key as if pressed.
            yield return TapKey(Key.F);
            yield return Frames(20);
            yield return Glide(ScreenOf(p.Motor.X + 4.5, 0.9), 10);
            yield return PressHere(true, 3);
            yield return Frames(50);
            yield return Glide(middle, 8);
            BeginStrip("y_recall_fx", TourFullRect(), 10, 1, true);
            Vector2 recallAt = TourPt("recall");
            if (recallAt.x >= 0f)
            {
                BeginStrip("y_recall_key", TourRectAround(recallAt, 200, 120), 8, 1, false);
            }
            yield return TapKey(Key.G);
            yield return Frames(24);

            // A map click: one camera glide, its time from the way on screen (C9).
            yield return TapKey(Key.Tab);
            yield return Frames(16);
            Vector2 mapAt = TourPt("map_image");
            if (mapAt.x >= 0f)
            {
                yield return Glide(mapAt + new Vector2(-160f, -40f), 10);
                yield return Frames(4);
                BeginStrip("y_map_glide", TourFullRect(), 14, 1, true);
                yield return PressHere(false, 3);
                yield return Frames(16);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);

            // My miner in the crowd at the camp: the diamond over his helmet and, early in a game, the "나" plate.
            cam.ZoomIndex = 4;
            yield return TapKey(Key.F);
            yield return Frames(40);
            BeginStrip("y_me_marker", TourRectAround(ScreenOf(p.Motor.X, p.Motor.Y + 1.0), 420, 300), 2, 10, false);
            yield return Frames(24);

            // The sky at 18:00: dusk to night eases over 2.5 s, and pausing right after it changes nothing (C11).
            SetWeather(w, WeatherKind.Clear, 17);
            w.Clock.GameMinutes = Math.Floor(w.Clock.GameMinutes / 1440.0) * 1440.0 + 17.0 * 60.0 + 58.5;
            if (hq != null)
            {
                cam.LookAt(hq.x + 2.0, 3.0);
            }
            yield return Frames(4);
            BeginStrip("y_sunset", TourRectAround(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.75f), 960, 240), 12, 8, true);
            yield return Frames(10);
            host.TogglePause();
            TourMark("  paused at " + w.Clock.FormatGameTime());
            yield return Frames(90);
            host.TogglePause();
            yield return Frames(6);
        }

        /// <summary>
        /// Part Z, critique round 3 (g2): the HUD. After a click on the interface the world's tooltip waits for the pointer to move and then for its whole delay
        /// (E11); the hiring step of the tutorial while the money is short, as it comes in, and when the price is reached
        /// (A3, E8; setup by function call: the unlock taken back and the money set, both restored after).
        /// </summary>
        private IEnumerator TourHudRound3(GameWorld w, PlayerAgent p, HudController hud, CameraController cam)
        {
            TourMark("Z HUD: world tooltip after a click, the hiring step of the tutorial");
            Vector2 middle = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f);
            SetWeather(w, WeatherKind.Clear, 12);
            cam.ZoomIndex = 4;
            yield return TapKey(Key.F);
            yield return Glide(middle, 8);
            yield return Frames(20);
            // A click that takes its control away (the build tool's close): the pointer is over the ground after it, and
            // the ground's tooltip waits until the pointer moves, then its 320 ms.
            if (w.Upgrades.Level("build.outpost") > 0)
            {
                host.SetMode(InteractionMode.BuildOutpost);
                yield return Frames(12);
                Vector2 close = TourPt("mode_cancel");
                if (close.x >= 0f)
                {
                    yield return Glide(close, 10);
                    yield return Frames(6);
                    BeginStrip("z_world_tip_press", TourRectAround(close + new Vector2(0f, 120f), 760, 320), 26, 2, false);
                    yield return PressHere(false, 3);
                    yield return Frames(24);
                    yield return Glide(close + new Vector2(0f, 6f), 2);
                    yield return Frames(20);
                }
                host.SetMode(InteractionMode.Normal);
                yield return Frames(6);
            }
            yield return Glide(middle, 8);
            // The hiring step with $20: what to save, how far, how; the money comes in; at the price the card turns to
            // the step's own line (one face out, the other in, the card 100 -> 76 high) and 채용 pulses. Paused, so the
            // crew's own sales do not reach the price first (the card runs on interface time).
            host.TogglePause();
            int hireLevel = w.Upgrades.Level("crew.recruit");
            System.Numerics.BigInteger cash = w.Wallet.BalanceCents;
            w.Upgrades.SetLevel("crew.recruit", 0);
            w.Wallet.BalanceCents = 2000;
            RectInt cardRect = TourRectAround(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height - 80f), 720, 160);
            BeginStrip("z_card_hire", cardRect, 6, 4, false);
            host.TutorialStep = TutorialController.Unlock;
            yield return Frames(16);
            w.Wallet.Earn(12000);
            yield return Frames(10);
            w.Wallet.Earn(15000);
            yield return Frames(10);
            BeginStrip("z_card_reached", cardRect, 12, 1, false);
            Vector2 recruitAt = TourPt("recruit");
            if (recruitAt.x >= 0f)
            {
                BeginStrip("z_hire_pulse", TourRectAround(recruitAt + new Vector2(-40f, 0f), 240, 200), 10, 2, false);
            }
            w.Wallet.Earn(20000);
            yield return Frames(30);
            host.EndTutorial();
            w.Upgrades.SetLevel("crew.recruit", hireLevel);
            w.Wallet.BalanceCents = cash;
            host.TogglePause();
            yield return Frames(12);
        }

        /// <summary>
        /// Part AB, critique round 4 (h1): a toast coming in under the one it pushes up (H5) and a host sentence in two lines
        /// (T1); the tool dock's controls coming, swapping and going with the hint line cross-fading (H6); the sell button
        /// turning amber (H7); three workers talking beside my miner (W5); right clicks into the ground with the debris
        /// flying (W6). Setup by function call: the messages, the build tool, the pack's contents, the conversation.
        /// </summary>
        private IEnumerator TourRound4(GameWorld w, PlayerAgent p, HudController hud, CameraController cam)
        {
            TourMark("AB round 4: toast newcomer and two lines, tool dock in / swap / out, sell turns amber, bubbles, outline over debris");
            Vector2 middle = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.6f);
            SetWeather(w, WeatherKind.Clear, 12);
            cam.ZoomIndex = 3;
            yield return TapKey(Key.F);
            yield return Glide(middle, 8);
            yield return Frames(20);
            Vector2 toastAt = new Vector2(ViewSize.Width * 0.5f, 220f);
            BeginStrip("ab_toast_newcomer", TourRectAround(toastAt, 760, 300), 10, 1, false);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Positive);
            yield return Frames(20);
            BeginStrip("ab_toast_two_lines", TourRectAround(toastAt, 760, 300), 10, 1, false);
            hud.ShowToast(w.Defs.Loc.T("toast.crew_too_hard"), Theme.Info);
            yield return Frames(20);
            BeginStrip("ab_toast_third", TourRectAround(toastAt, 760, 300), 10, 1, false);
            hud.ShowToast(w.Defs.Loc.T("fail.unreachable"), Theme.Danger);
            yield return Frames(130);

            // The tool dock at the bottom centre: the demolish tool's controls fade in, the sale point tool's take their place (the
            // hint line cross-fading), and the dock fades out with the normal view.
            RectInt dockRect = TourRectAround(new Vector2(ViewSize.Width * 0.5f, 80f), 1200, 200);
            BeginStrip("ab_dock_in", dockRect, 10, 1, false);
            host.SetMode(InteractionMode.Demolish);
            yield return Frames(16);
            if (w.Upgrades.Level("build.outpost") > 0)
            {
                BeginStrip("ab_dock_swap", dockRect, 10, 1, false);
                host.SetMode(InteractionMode.BuildOutpost);
                yield return Frames(16);
            }
            BeginStrip("ab_dock_out", dockRect, 10, 1, false);
            host.SetMode(InteractionMode.Normal);
            yield return Frames(16);

            // The pack passes 90 %: the sell button's fill comes up and it swells into the amber main action (paused, so my
            // miner does not walk off to sell).
            host.TogglePause();
            RectInt capsuleRect = TourRectAround(TourPt("card") + new Vector2(30f, 20f), 480, 150);
            MaterialDef ore = w.Defs.Materials.Get(1);
            if (ore != null && ore.MassGrams > 0)
            {
                p.Backpack.Clear();
                p.Backpack.Add(1, (long)(p.Backpack.CapacityGrams * 0.8) / ore.MassGrams, ore.MassGrams);
                yield return Frames(10);
                BeginStrip("ab_sell_amber", capsuleRect, 12, 1, false);
                p.Backpack.Add(1, (long)(p.Backpack.CapacityGrams * 0.15) / ore.MassGrams, ore.MassGrams);
                yield return Frames(20);
                p.Backpack.Clear();
            }
            host.TogglePause();
            yield return Frames(6);

            // Three workers talking beside my miner: a shown bubble keeps its place until its line ends.
            List<WorkerAgent> talkers = new List<WorkerAgent>();
            for (int i = 0; i < 3; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, p.Motor.X + 0.8 + i * 0.9, p.Motor.Y);
                w.Crew.StopWork(a);
                a.Mood.hunger = 95f;
                talkers.Add(a);
            }
            yield return Frames(4);
            BeginStrip("ab_bubbles", TourFullRect(), 12, 10, true);
            w.Dialogue.ForceSession(talkers, "food");
            yield return Frames(124);

            // Right clicks into the ground right of the camp, the debris flying over the outline.
            Facility hq = w.Facilities.HQ;
            double groundX = (hq != null ? hq.x : 0.0) + 7.5;
            cam.LookAt(groundX, -0.4);
            yield return Frames(8);
            Vector2 ground = ScreenOf(groundX, -0.3);
            yield return Glide(ground, 8);
            BeginStrip("ab_outline_debris", TourRectAround(ground, 360, 260), 12, 2, false);
            for (int i = 0; i < 4; i++)
            {
                yield return PressHere(true, 2);
                yield return Frames(4);
            }
            yield return Frames(12);
        }

        /// <summary>
        /// Part AC, critique round 4 (h2): full-size crops of the sheet's top while it fades in, changes view and fades out
        /// (F1: corner and edge pixels alike; S1: one sheet, one close button, the titles cross-fading), the Recruit sheet
        /// with its life story open and three applicants turned away one by one (S5: the list's well as tall as its cards,
        /// the old content out and the new in, 3 -> 2 -> 1 -> 0), a press held on a purchase's tick (S7) and two workers
        /// talking side by side (W7). Setup by function call: developer money, three applicants, two workers placed.
        /// </summary>
        private IEnumerator TourRound4Sheets(GameWorld w, PlayerAgent p, HudController hud, CameraController cam)
        {
            TourMark("AC round 4 sheets: corners while fading, one sheet for another view, three refusals, a press on the tick, two bubbles side by side");
            w.Wallet.Earn(100000000);
            RectInt top = new RectInt(Mathf.Max(0, ViewSize.Width - 1120), Mathf.Max(0, ViewSize.Height - 140), Mathf.Min(1120, ViewSize.Width), Mathf.Min(140, ViewSize.Height));
            hud.Panels.UpgradeTab = "Player";
            yield return Glide(new Vector2(ViewSize.Width * 0.3f, ViewSize.Height * 0.5f), 6);
            BeginStrip("ac_open_corners", top, 8, 1, false);
            yield return TapKey(Key.U);
            yield return Frames(14);
            // Another view, narrower: one sheet eases in place, the titles and bodies cross-fade.
            BeginStrip("ac_swap_header", top, 10, 1, false);
            BeginStrip("ac_swap_sheet", TourFullRect(), 10, 1, true);
            yield return TapKey(Key.B);
            yield return Frames(16);
            // ... and wider (the map).
            BeginStrip("ac_swap_wider", TourFullRect(), 10, 1, true);
            yield return TapKey(Key.Tab);
            yield return Frames(16);
            BeginStrip("ac_close_corners", top, 8, 1, false);
            yield return TapKey(Key.Escape);
            yield return Frames(12);
            // A press held on a purchase's tick: the tick pulses, the button keeps its size.
            yield return TapKey(Key.U);
            yield return Frames(14);
            Vector2 price = TourPt("up_buy0");
            if (price.x >= 0f)
            {
                yield return Glide(price, 10);
                yield return Frames(4);
                BeginStrip("ac_tick_press", TourRectAround(price + new Vector2(-244f, 0f), 640, 100), 16, 1, false);
                yield return PressHere(false, 2);
                yield return Frames(3);
                yield return PressHere(false, 6);
                yield return Frames(10);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            // Three applicants, the life story open: the list's well ends under the third card; then each is turned away.
            while (w.Recruitment.Pending.Count < 3)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            }
            while (w.Recruitment.Pending.Count > 3)
            {
                w.Recruitment.Pending.RemoveAt(w.Recruitment.Pending.Count - 1);
            }
            yield return TapKey(Key.R);
            yield return Frames(14);
            hud.Panels.SetHistoryOpen(true);
            yield return Frames(14);
            for (int i = 0; i < 3; i++)
            {
                Vector2 reject = TourPt("recruit_reject");
                if (reject.x < 0f)
                { break; }
                yield return Glide(reject, 8);
                yield return Frames(4);
                BeginStrip("ac_recruit_refuse" + (3 - i), TourFullRect(), 10, 1, true);
                yield return PressHere(false, 2);
                yield return Frames(16);
            }
            hud.Panels.SetHistoryOpen(false);
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            // Two conversations started together by four workers 0.6 m apart: two bubbles of neighbours at once, where
            // they would touch; the later one goes up over the other.
            cam.ZoomIndex = 3;
            yield return TapKey(Key.F);
            yield return Frames(20);
            List<WorkerAgent> pairA = new List<WorkerAgent>();
            List<WorkerAgent> pairB = new List<WorkerAgent>();
            for (int i = 0; i < 4; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, p.Motor.X - 2.6 + i * 0.6, p.Motor.Y);
                w.Crew.StopWork(a);
                a.Mood.hunger = 95f;
                (i % 2 == 0 ? pairA : pairB).Add(a);
            }
            yield return Frames(4);
            BeginStrip("ac_bubbles_pair", TourRectAround(ScreenOf(p.Motor.X - 1.7, p.Motor.Y + 1.4), 1100, 420), 12, 3, false);
            w.Dialogue.ForceSession(pairA, "food");
            w.Dialogue.ForceSession(pairB, "depth");
            yield return Frames(80);
        }

        /// <summary>
        /// Part AA, critique round 3 (g3): the sheets. A double click on a price with 300 ms between the clicks (one level,
        /// A4), the Upgrades sheet taking a short and a tall tab's height in place (D1), a swap to the Build sheet (the old
        /// frame whole under the new one, D12), the Recruit sheet narrowing when one of two applicants is turned away (D12, D5), a
        /// crew filter and a search cross-fading (D13), the bar of orders growing a short list (D4) and a search that finds
        /// nobody (D1). Setup by function call: developer money, two applicants.
        /// </summary>
        private IEnumerator TourSheetsRound3(GameWorld w, HudController hud)
        {
            TourMark("AA sheets: slow double click, tab heights, sheet swap, recruit width, crew filter / search / bar, no match");
            w.Wallet.Earn(100000000);
            hud.Panels.UpgradeTab = "Player";
            yield return TapKey(Key.U);
            yield return Frames(14);
            Vector2 price = TourPt("up_buy0");
            if (price.x >= 0f)
            {
                yield return Glide(price, 10);
                yield return Frames(6);
                int before = w.Upgrades.Level("economy.sell");
                BeginStrip("aa_buy_double_slow", TourRectAround(price + new Vector2(-244f, 0f), 640, 100), 24, 1, false);
                // Press, 2 frames, release, 2 frames, then 5 more: the second press comes 9 frames (300 ms) after the first.
                yield return PressHere(false, 2);
                yield return Frames(5);
                yield return PressHere(false, 2);
                yield return Frames(24);
                TourMark("  levels bought by a double click 300 ms apart: " + (w.Upgrades.Level("economy.sell") - before));
            }
            // A short tab, then the tall one again: the sheet takes each one's height in place (160 ms).
            Vector2 shortTab = TourPt("up_tab3");
            if (shortTab.x >= 0f)
            {
                yield return Glide(shortTab, 10);
                yield return Frames(4);
                BeginStrip("aa_tab_shrink", TourFullRect(), 10, 1, true);
                yield return PressHere(false, 2);
                yield return Frames(14);
                yield return Glide(TourPt("up_tab0"), 10);
                yield return Frames(4);
                BeginStrip("aa_tab_grow", TourFullRect(), 10, 1, true);
                yield return PressHere(false, 2);
                yield return Frames(14);
            }
            // Another sheet of another size: the new frame comes over the old one, which stays whole until it is covered.
            BeginStrip("aa_sheet_swap", TourFullRect(), 10, 1, true);
            yield return TapKey(Key.B);
            yield return Frames(16);
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            // Two applicants; turning one away leaves the resume alone: the same frame narrows (820 -> 520) in place (hiring
            // is out of reach with 500 workers: its price has grown past the developer money).
            while (w.Recruitment.Pending.Count < 2)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            }
            while (w.Recruitment.Pending.Count > 2)
            {
                w.Recruitment.Pending.RemoveAt(w.Recruitment.Pending.Count - 1);
            }
            yield return TapKey(Key.R);
            yield return Frames(16);
            Vector2 reject = TourPt("recruit_reject");
            if (reject.x >= 0f)
            {
                yield return Glide(reject, 10);
                yield return Frames(4);
                BeginStrip("aa_recruit_narrow", TourFullRect(), 10, 1, true);
                yield return PressHere(false, 2);
                yield return Frames(16);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);
            // The crew (500 and more since part X): a filter, then a search for one name, cross-fade; the bar of orders
            // grows the short list; a search that finds nobody shrinks the sheet to its small block.
            yield return TapKey(Key.E);
            yield return Frames(16);
            if (hud.Panels.Crew != null)
            {
                hud.Panels.Crew.SetStateFilter(0);
                yield return Frames(6);
                Vector2 filter = TourPt("crew_filter1");
                if (filter.x >= 0f)
                {
                    yield return Glide(filter, 10);
                    yield return Frames(4);
                    BeginStrip("aa_crew_filter", TourFullRect(), 8, 1, true);
                    yield return PressHere(false, 2);
                    yield return Frames(12);
                }
                hud.Panels.Crew.SetStateFilter(0);
                yield return Frames(8);
                string name = w.Crew.Workers.Count > 0 ? w.Crew.Workers[0].Name(w.Defs.Loc.IsKorean) : "";
                BeginStrip("aa_crew_search", TourFullRect(), 10, 1, true);
                hud.Panels.Crew.SetSearch(name);
                yield return Frames(16);
                Vector2 check = TourPt("crew_row0_check");
                if (check.x >= 0f)
                {
                    yield return Glide(check, 10);
                    yield return Frames(4);
                    BeginStrip("aa_bulk_grow", TourFullRect(), 10, 1, true);
                    yield return PressHere(false, 2);
                    yield return Frames(14);
                    yield return PressHere(false, 2);
                    yield return Frames(12);
                }
                BeginStrip("aa_no_match", TourFullRect(), 10, 1, true);
                hud.Panels.Crew.SetSearch("zz");
                yield return Frames(16);
                hud.Panels.Crew.SetSearch("");
                yield return Frames(10);
            }
            yield return TapKey(Key.Escape);
            yield return Frames(10);
        }

        /// <summary>Where the bridge scene of the shots and the tour is cut: left of the camp, away from the crew's mine.</summary>
        private const double BridgeSceneX = -70.0;

        /// <summary>
        /// Shots and tour: a pit open to the sky (12 m wide, 6 m deep) from bx with a 20 m deep chasm in its floor (bx + 3 ..
        /// bx + 9), my miner on the left ledge with an empty pack; with build, a bridge over the chasm at the ledges' height.
        /// </summary>
        private Bridge BridgeScene(GameWorld w, double bx, bool build)
        {
            DebugWorldTools.Carve(w, bx, -6.0, bx + 12.0, 0.0);
            DebugWorldTools.Carve(w, bx + 3.0, -26.0, bx + 9.0, -6.0);
            w.Wallet.Earn(1000000);
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            p.Backpack.Clear();
            // Workers who wandered into the new pit are sent back to the camp: a body where the deck goes refuses it.
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                if (a.Motor.X > bx - 2.0 && a.Motor.X < bx + 14.0 && a.Motor.Y < 1.0)
                {
                    w.PlaceAtHQ(a);
                    w.Crew.ResetAfterRelocation(a);
                }
            }
            int nx;
            int ny;
            w.Nav.NodeOfFoot(bx + 1.5, -6.0, out nx, out ny);
            int rx;
            int ry;
            if (w.Nav.FindNearestValid(nx, ny, 20, out rx, out ry))
            {
                p.Motor.PlaceAt(w.Nav, rx, ry);
            }
            if (!build)
            { return null; }
            BridgePlan plan = w.PlanBridge(new WorldPoint(bx + 2.9, -6.0), new WorldPoint(bx + 9.1, -6.0), true);
            return plan.Valid ? w.BuildBridge(plan) : null;
        }

        /// <summary>
        /// Part AD (owner request: bridges): the bridge tile of the Build sheet is clicked, the start is clicked on one ledge
        /// of a chasm, the preview follows the pointer (red over the middle of the chasm, where its end would touch nothing;
        /// green on the far ledge), a click builds it, my miner walks across, and the sheet lists it.
        /// </summary>
        private IEnumerator TourBridge(GameWorld w, PlayerAgent p, HudController hud, CameraController cam)
        {
            TourMark("AD bridge: Build sheet tile, start click, preview red then green, built, my miner walks across, its row");
            double bx = BridgeSceneX;
            BridgeScene(w, bx, false);
            SetWeather(w, WeatherKind.Clear, 12);
            cam.ZoomIndex = 4;
            cam.LookAt(bx + 6.0, -4.0);
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.85f), 8);
            yield return Frames(16);
            yield return TapKey(Key.B);
            yield return Frames(16);
            Vector2 tile = TourPt("build_bridge");
            if (tile.x >= 0f)
            {
                yield return Glide(tile, 12);
                BeginStrip("ad_bridge_tile", TourFullRect(), 8, 1, true);
                yield return Frames(6);
                yield return PressHere(false, 2);
                yield return Frames(14);
            }
            else
            {
                TourMark("  (no bridge tile: tool taken by function call)");
                // The bridge tool was taken out of the game.
                host.SetMode(InteractionMode.Normal);
            }
            Vector2 start = ScreenOf(bx + 2.9, -5.98);
            Vector2 middle = ScreenOf(bx + 6.0, -5.98);
            Vector2 end = ScreenOf(bx + 9.1, -5.98);
            yield return Glide(start, 14);
            yield return Frames(8);
            BeginStrip("ad_bridge_place", TourFullRect(), 10, 6, true);
            yield return PressHere(false, 2);
            yield return Glide(middle, 20);
            yield return Frames(10);
            yield return Glide(end, 20);
            yield return Frames(10);
            yield return PressHere(false, 2);
            yield return Frames(20);
            TourMark("  bridges standing: " + w.Bridges.Count);
            p.IssueMove(w, bx + 10.5, -6.0);
            yield return Glide(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.85f), 8);
            BeginStrip("ad_bridge_walk", TourFullRect(), 10, 15, true);
            yield return Frames(170);
            yield return TapKey(Key.B);
            yield return Frames(16);
            BeginStrip("ad_bridge_row", TourFullRect(), 4, 2, true);
            yield return Frames(10);
            yield return TapKey(Key.Escape);
            yield return Frames(10);
        }
    }
}
