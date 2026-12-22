using System;
using System.Globalization;
using System.Numerics;
using UnityEngine;
using UnityEngine.UI;
using Vector2 = UnityEngine.Vector2;
using Vector3 = UnityEngine.Vector3;

namespace DeepMine
{
    /// <summary>
    /// Top-left readouts for the wallet, depth, clock and weather.
    /// Sales appear at the point of sale and in the stage earnings total.
    /// </summary>
    public sealed partial class HudController
    {
        private const float ChipPad = 12f;
        private const float ChipGap = 8f;
        private const float MoneyCountSeconds = 0.25f;
        private const float MoneyTextEvery = 0.05f;
        private const float ChipSlide = 0.14f;
        /// <summary>The money chip changes its width in steps of this, so its neighbours move only for a real change (H13).</summary>
        private const float ChipWidthStep = 8f;
        // Same coin and amount anchors as the office header (screen x=40 and 82).
        private const float MoneyTextX = 58f;
        /// <summary>Depths under 1 km to the tenth of a metre, each written once and kept (P9).</summary>
        private const int DepthTextCount = 10000;

        private RectTransform chipRow;
        private RectTransform moneyChip;
        private RectTransform moneyFace;
        private Text moneyText;
        private UiTip moneyTip;
        private UiKit.UiButton depthChip;
        private Text depthText;
        private Image depthMore, depthSubject;
        private RectTransform depthTrack;
        private RectTransform depthFill;
        private UiTip depthTip;
        private RectTransform timeChip;
        private RectTransform shiftClockFill;
        private int lastShiftSecond = -1;
        private Image weatherIcon;
        private Text timeText;
        private UiTip timeTip;

        // The count runs in long cents (a balance past that is written directly, without a count).
        private long moneyTarget = -1;
        private long moneyFrom;
        private long moneyShown = -1;
        private long moneyKey = long.MinValue;
        private long moneyRoomKey = long.MinValue;
        private int moneyShape = int.MinValue;
        private BigInteger moneyHuge = -1;
        private float moneyProgress = 1f;
        private float moneyTextTimer;
        /// <summary>Width of the amount on the chip now, and the width the chip keeps room for (never less).</summary>
        private float moneyTextWidth;
        private float moneyRoom;
        private float moneyWidth;
        private float faceScaleShown = 1f;
        private readonly float[] moneyShapeWidths = new float[8];
        private float depthWidth;
        private float chipsWidth;
        private bool chipsPlaced;
        private long tipUpkeep = -1;
        private int tipMarket = -1;
        private BigInteger tipArrears = -1;
        private long lastDepthTenths = long.MinValue;
        private long depthLineCell = long.MinValue;
        private int tipOilStatus = -1;
        private int tipRoutes = -1, tipChains = -1, tipSamples = -1;
        private long tipDepthMined = long.MinValue;
        private int depthStage = -1;
        private int tipDepthStage = -2;
        private int depthLineShown = -1;
        private int lastMinute = -1;
        private int lastWeatherIcon = -1;
        private int tipDay = -1;
        private WeatherKind tipWeather;
        private readonly string[] clockTexts = new string[1440];
        private readonly string[] depthTexts = new string[DepthTextCount];
        private static readonly string[] weatherIcons = { "sun", "moon", "cloud", "rain", "snow", "fog" };
        /// <summary>Round depths on the way to the goal: the line on the depth chip always runs to the next one.</summary>
        private static readonly double[] depthStages = { 10.0, 100.0, 1000.0, 10000.0, 100000.0 };
        private RectTransform moneyTop;
        private GraphicRaycaster moneyRaycaster;
        private bool systemShown;

        /// <summary>For tests and capture runs: the HUD is in its "system panel open" state.</summary>
        public bool SystemPanelLook
        {
            get { return systemShown; }
        }

        /// <summary>Capture runs: how the money chip's canvas stands (it must sort above the HUD while the panel is open).</summary>
        public string ProbeMoneyCanvas
        {
            get { return "money chip under " + moneyChip.parent.name + ", capsule drawn " + capsuleCanvas.enabled; }
        }

        /// <summary>
        /// The left system panel covers the top-left chips and all but 18 px of the capsule (UX review: the money was
        /// hidden while settings are changed with the game running, and a sliver of the capsule stuck out). While it is
        /// open the money chip is drawn over the panel, seen but not clickable, and the capsule is not drawn at all.
        /// </summary>
        public void SystemPanelShown(bool open)
        {
            if (open == systemShown)
            { return; }
            systemShown = open;
            // Moved, not re-sorted: a sorting order of its own would be above the offscreen HUD's top order (ViewSize).
            bool lift = open && chromeVisible;
            if (lift && moneyTop == null)
            {
                moneyTop = UiKit.Rect("MoneyTop", root);
                UiKit.TopLeft(moneyTop, Theme.Edge, Theme.Edge, 0f, ChipHeight);
                Transform front = root.Find("Front");
                if (front != null)
                {
                    moneyTop.SetSiblingIndex(front.GetSiblingIndex() + 1);
                }
            }
            if (lift != (moneyChip.parent != chipRow))
            {
                moneyChip.SetParent(lift ? moneyTop : chipRow, false);
                if (!lift)
                {
                    moneyChip.SetAsFirstSibling();
                }
            }
            moneyRaycaster.enabled = !open;
            capsuleCanvas.enabled = !open;
            // Floating ore names and speech should not compete with the settings.
            // Let their timers run while the overlay is up so closing it cannot replay old text.
            worldLayer.GetComponent<Canvas>().enabled = !open;
        }

        private void BuildChips()
        {
            chipRow = UiKit.Rect("Chips", chrome);
            UiKit.TopLeft(chipRow, Theme.Edge, Theme.Edge, 0f, ChipHeight);
            // Own canvas: the money count and the clock change their text several times a second.
            UiKit.OwnCanvas(chipRow, true);
            // The money chip is a box that is laid out (moneyChip: the probe, the tooltip) and a face that is seen: the
            // face grows and shrinks to a new width by its scale about its left edge, in step with the chips beside it
            // sliding away (M5), and the digits are clipped at its edge while it does.
            moneyChip = UiKit.Rect("Money", chipRow);
            UiKit.TopLeft(moneyChip, 0f, 0f, 100f, ChipHeight);
            // Its own canvas: it is the one HUD piece shown over the system panel (SystemPanelShown).
            UiKit.OwnCanvas(moneyChip, true);
            moneyRaycaster = moneyChip.GetComponent<GraphicRaycaster>();
            Image face = MineArt.ShiftPlate(moneyChip);
            face.name = "Face";
            face.raycastTarget = true;
            moneyFace = face.rectTransform;
            moneyFace.anchorMin = Vector2.zero;
            moneyFace.anchorMax = Vector2.one;
            moneyFace.pivot = new Vector2(0f, 0.5f);
            moneyFace.offsetMin = Vector2.zero;
            moneyFace.offsetMax = Vector2.zero;
            face.gameObject.AddComponent<RectMask2D>();
            Image coin = UiKit.Icon(moneyChip, UiKit.Ic("coin"), 32, Color.white);
            UiKit.TopLeft(coin.rectTransform, 16, (ChipHeight - 32) * .5f, 32, 32);
            moneyText = UiKit.Lift(UiKit.Line(face.transform, "", Theme.F24, Theme.Amber, TextAnchor.MiddleLeft));
            moneyText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(moneyText.rectTransform, MoneyTextX, 0f, 200f, ChipHeight);
            moneyTip = UiTip.Set(moneyChip.gameObject, loc.T("hud.money"));
            moneyTip.Provider = this;
            // The number always follows my miner. The goal sheet explains the shared dig in stage mode.
            depthChip = UiKit.Blank(chipRow, ButtonKind.Chip, () => Panels.Toggle(PanelId.Goal));
            MineArt.ShiftButton(depthChip);
            UiKit.TopLeft(depthChip.Rt, 0f, 0f, 100f, ChipHeight);
            depthSubject = UiKit.Icon(depthChip.Rt, MeMark.Ui, MeMark.Size, Color.white);
            UiKit.TopLeft(depthSubject.rectTransform, ChipPad + (Theme.IconInline - MeMark.Size) * 0.5f,
                (ChipHeight - MeMark.Size) * 0.5f, MeMark.Size, MeMark.Size);
            depthText = UiKit.Lift(UiKit.Bold(depthChip.Rt, "", Theme.F18, UiKit.ActionInk, TextAnchor.MiddleLeft));
            depthText.name = "Observed depth";
            depthText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(depthText.rectTransform, ChipPad + Theme.IconInline + ChipGap, 0f, 160f, ChipHeight);
            depthMore = UiKit.Icon(depthChip.Rt, UiKit.Ic("chevron_right"), Theme.IconSmall, UiKit.ActionInk);
            // The current stage's progress, or distance to the next classic depth milestone.
            Image track = UiKit.Flat("Stage", depthChip.Rt, MineArt.Paint(0x633c3b));
            track.raycastTarget = false;
            depthTrack = track.rectTransform;
            UiKit.BottomStrip(depthTrack, ChipPad, ChipPad, 7f, 2f);
            Image fill = UiKit.Flat("Fill", track.transform, Theme.Amber);
            fill.raycastTarget = false;
            depthFill = fill.rectTransform;
            depthFill.anchorMin = Vector2.zero;
            depthFill.anchorMax = new Vector2(0f, 1f);
            depthFill.offsetMin = Vector2.zero;
            depthFill.offsetMax = Vector2.zero;
            track.gameObject.SetActive(false);
            depthTip = UiTip.Set(depthChip.Rt.gameObject, loc.T("tip.depth"));
            depthTip.Provider = this;
            // The clock: icon and time only, 13 px (H9). It drives the light the player sees but asks for nothing;
            // the day and the weather are in its tooltip.
            Image time = UiKit.Flat("Time", chipRow, Theme.Clear);
            MineArt.ShiftPlate(time.transform);
            timeChip = time.rectTransform;
            weatherIcon = UiKit.Icon(time.transform, UiKit.Ic("sun"), Theme.IconInline, Theme.Mid);
            UiKit.TopLeft(weatherIcon.rectTransform, ChipPad, (ChipHeight - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            timeText = UiKit.Lift(UiKit.Line(time.transform, "00:00", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            // Digits share one width in the interface font: the chip is sized once and never twitches with the clock.
            float timeWidth = Mathf.Max(56, TextWidth(timeText));
            UiKit.TopLeft(timeText.rectTransform, ChipPad + Theme.IconInline + ChipGap, 0f, timeWidth, ChipHeight);
            UiKit.TopLeft(timeChip, 0f, 0f, ChipPad + Theme.IconInline + ChipGap + timeWidth + ChipPad, ChipHeight);
            timeTip = UiTip.Set(time.gameObject, null);
            timeTip.Provider = this;
            if (w.TimedShifts)
            {
                // One clock only. Keep the chip's width and the rest of the HUD fixed.
                weatherIcon.sprite = UiKit.Ic("clock", Theme.IconInline);
                var remaining = UiKit.Flat("Time remaining", timeChip, Theme.Info);
                remaining.raycastTarget = false;
                shiftClockFill = remaining.rectTransform;
                UiKit.TopLeft(shiftClockFill, ChipPad, ChipHeight - 7, 0, 3);
            }
        }

        /// <summary>
        /// The three chips side by side, 8 apart. Called when the money chip's room or the depth changed, never per
        /// frame. The money chip's width moves in steps of 8 (and shrinks only by 8 or more), so its neighbours move only
        /// for a real change (H13); when it does, its face grows or shrinks by scale while the chips to its right slide
        /// to their new place in the same 140 ms, and the depth chip, a button, never jumps from under the pointer.
        /// </summary>
        private void LayoutChips()
        {
            float need = MoneyTextX + moneyRoom + ChipPad;
            float width = moneyWidth;
            if (need > width || need < width - ChipWidthStep)
            {
                width = Mathf.Ceil(need / ChipWidthStep) * ChipWidthStep;
            }
            float slide = chipsPlaced ? ChipSlide : 0f;
            if (width != moneyWidth)
            {
                float old = moneyWidth;
                moneyWidth = width;
                moneyChip.sizeDelta = new Vector2(width, ChipHeight);
                if (chipsPlaced && old > 0f)
                {
                    // The face keeps its old width on screen this frame and reaches the new one with its neighbours.
                    moneyFace.localScale = new Vector3(old / width, 1f, 1f);
                    UiMotion.ScaleX(moneyFace, 1f, ChipSlide, Ease.OutCubic);
                }
            }
            // Placed at once until the first amount is on the chip; from then on every change slides.
            chipsPlaced = chipsPlaced || moneyRoom > 0f;
            float textEnd = ChipPad + Theme.IconInline + ChipGap + depthWidth;
            UiKit.TopLeft(depthMore.rectTransform, textEnd + 2f, (ChipHeight - Theme.IconSmall) * 0.5f, Theme.IconSmall, Theme.IconSmall);
            float depthChipWidth = textEnd + 2f + Theme.IconSmall + 8f;
            UiMotion.Pos(depthChip.Rt, new Vector2(moneyWidth + ChipGap, 0f), slide, Ease.OutCubic);
            // The time chip is no button: when the depth chip grows it steps aside at once rather than slide under it.
            Vector2 timeAt = new Vector2(moneyWidth + ChipGap + depthChipWidth + ChipGap, 0f);
            bool depthGrows = depthChipWidth > depthChip.Rt.sizeDelta.x + 0.5f;
            depthChip.Rt.sizeDelta = new Vector2(depthChipWidth, ChipHeight);
            UiMotion.Pos(timeChip, timeAt, depthGrows ? 0f : slide, Ease.OutCubic);
            chipsWidth = moneyWidth + ChipGap + depthChipWidth + ChipGap + timeChip.sizeDelta.x;
        }

        /// <summary>
        /// Every frame: the balance is compared (no string, no allocation while it holds still). A change starts the count
        /// on this very frame (M5), or, while one runs, bends it towards the new amount (P6: it used to start again ten
        /// times a second at a high income); the chip makes room for the new amount at once. Digits are written at most
        /// every 50 ms for 250 ms, and only when they read differently.
        /// </summary>
        private void UpdateMoneyCount(float dt)
        {
            BigInteger balance = w.Wallet.BalanceCents;
            if (balance > long.MaxValue)
            {
                ShowHugeMoney(balance);
            }
            else
            {
                long cents = (long)balance;
                if (moneyHuge >= 0)
                {
                    moneyHuge = -1;
                    moneyKey = long.MinValue;
                    moneyTarget = -1;
                }
                if (cents != moneyTarget)
                {
                    if (moneyTarget < 0)
                    {
                        moneyTarget = cents;
                        moneyProgress = 1f;
                        ShowMoney(cents, true);
                    }
                    else
                    {
                        if (moneyProgress >= 1f)
                        {
                            moneyFrom = moneyShown;
                            moneyProgress = 0f;
                            moneyTextTimer = MoneyTextEvery;
                        }
                        moneyTarget = cents;
                        MakeMoneyRoom(cents);
                    }
                }
                if (moneyProgress < 1f)
                {
                    moneyProgress = Mathf.Min(1f, moneyProgress + dt / MoneyCountSeconds);
                    moneyTextTimer -= dt;
                    if (moneyProgress >= 1f)
                    {
                        ShowMoney(moneyTarget, true);
                    }
                    else if (moneyTextTimer <= 0f)
                    {
                        moneyTextTimer = MoneyTextEvery;
                        double e = UiMotion.Evaluate(Ease.OutCubic, moneyProgress);
                        ShowMoney(moneyFrom + (long)Math.Round((moneyTarget - moneyFrom) * e), false);
                    }
                }
            }
            UpdateMoneyFace();
        }

        /// <summary>Room on the chip for the amount the count runs to, made before the count shows it (measured only for a new shape).</summary>
        private void MakeMoneyRoom(long cents)
        {
            int shape = UiFmt.MoneyShape(cents);
            float need;
            if (shape >= 0)
            {
                need = ShapeWidth(shape, cents);
            }
            else
            {
                // Measure variable-width formats only when their display key changes.
                long key = UiFmt.MoneyKey(cents);
                if (key == moneyRoomKey)
                { return; }
                moneyRoomKey = key;
                need = MeasureText(moneyText, UiFmt.Money(cents));
            }
            if (need <= moneyRoom)
            { return; }
            moneyRoom = need;
            LayoutChips();
        }

        /// <summary>Cache the width of amounts with a fixed digit layout.</summary>
        private float ShapeWidth(int shape, long cents)
        {
            if (moneyShapeWidths[shape] <= 0f)
            {
                moneyShapeWidths[shape] = MeasureText(moneyText, UiFmt.Money(cents));
            }
            return moneyShapeWidths[shape];
        }

        /// <summary>
        /// Writes an amount when it reads differently (its key changed). settled: the count is over, so the chip takes
        /// the width of what it shows (it shrinks only then, and only by a step).
        /// </summary>
        private void ShowMoney(long cents, bool settled)
        {
            moneyShown = cents;
            long key = UiFmt.MoneyKey(cents);
            if (key != moneyKey)
            {
                moneyKey = key;
                moneyText.text = UiFmt.Money(cents);
                int shape = UiFmt.MoneyShape(cents);
                if (shape < 0 || shape != moneyShape)
                {
                    // Measure once for each digit count or unit.
                    moneyShape = shape;
                    moneyTextWidth = shape >= 0 ? ShapeWidth(shape, cents) : TextWidth(moneyText);
                    PlaceMoneyText();
                    if (moneyTextWidth > moneyRoom)
                    {
                        moneyRoom = moneyTextWidth;
                        LayoutChips();
                        return;
                    }
                }
            }
            if (!settled || moneyRoom == moneyTextWidth)
            { return; }
            moneyRoom = moneyTextWidth;
            LayoutChips();
        }

        /// <summary>A balance past what a long holds (late game only): written as it changes, with no count.</summary>
        private void ShowHugeMoney(BigInteger cents)
        {
            if (cents == moneyHuge)
            { return; }
            moneyHuge = cents;
            moneyProgress = 1f;
            moneyText.text = UiFmt.Money(cents);
            moneyShape = -1;
            moneyKey = long.MinValue;
            moneyTextWidth = TextWidth(moneyText);
            moneyRoom = moneyTextWidth;
            PlaceMoneyText();
            LayoutChips();
        }

        /// <summary>
        /// While the face is scaled, its digits are scaled back (they keep their shape and place; only the edge that
        /// clips them moves). Looked at every frame; works only while the scale changes.
        /// </summary>
        private void UpdateMoneyFace()
        {
            float sx = moneyFace.localScale.x;
            if (sx == faceScaleShown)
            { return; }
            faceScaleShown = sx;
            PlaceMoneyText();
        }

        private void PlaceMoneyText()
        {
            float inv = 1f / Mathf.Max(0.05f, moneyFace.localScale.x);
            moneyText.rectTransform.localScale = new Vector3(inv, 1f, 1f);
            moneyText.rectTransform.anchoredPosition = new Vector2(MoneyTextX * inv, 0f);
        }

        /// <summary>Ten times a second: compares numbers, and writes a text only for one that changed.</summary>
        private void UpdateChips()
        {
            // The owner is parked during observation. In free view report
            // the camera depth, and on follow report the worker's feet.
            var camera = w.DispatchOnly ? host.CameraCtl : null;
            var worker = camera?.ObservedWorker;
            double depth = camera == null ? w.Player.DepthMeters :
                worker != null ? worker.DepthMeters : Math.Max(0, -camera.FocusY);
            depthSubject.sprite = camera == null ? MeMark.Ui : UiKit.Ic(worker != null ? "helmet" : "map");
            depthTip.Title = camera == null ? loc.T("tip.depth") : worker != null
                ? (loc.IsKorean ? "인부 깊이 · 목표 보기" : loc.Current == Language.Japanese ? "作業員の深さ · 目標" : "Worker depth · Goal")
                : (loc.IsKorean ? "관전 깊이 · 목표 보기" : loc.Current == Language.Japanese ? "画面の深さ · 目標" : "View depth · Goal");
            long tenths = (long)Math.Round(depth * 10.0);
            if (tenths != lastDepthTenths)
            {
                lastDepthTenths = tenths;
                depthText.text = DepthText(tenths);
                if (!w.StageRules) ShowDepthLine(depth);
                float width = TextWidth(depthText);
                if (width != depthWidth)
                {
                    depthWidth = width;
                    LayoutChips();
                }
            }
            // Crew and automatic mining advance the stage even while the player stands still.
            if (w.StageRules && (depthLineCell != w.StageDeepCellY || depthStage != w.StageNumber))
            {
                depthLineCell = w.StageDeepCellY;
                depthStage = w.StageNumber;
                SetDepthFill(w.StageProgress);
            }
            if (shiftClockFill != null)
            {
                int seconds = (int)Math.Ceiling(w.ShiftRemaining);
                if (seconds != lastShiftSecond)
                {
                    lastShiftSecond = seconds;
                    timeText.text = UiFmt.Clock(seconds);
                    timeText.color = weatherIcon.color = seconds <= 10 ? Theme.Amber : Theme.Bone;
                    shiftClockFill.sizeDelta = new Vector2(Mathf.Round((timeChip.sizeDelta.x - 2 * ChipPad) *
                        Mathf.Clamp01((float)seconds / Math.Max(1, w.ShiftLength))), 3);
                }
                return;
            }
            int minute = Mathf.Clamp((int)w.Clock.MinuteOfDay, 0, 1439);
            if (minute != lastMinute)
            {
                lastMinute = minute;
                if (clockTexts[minute] == null)
                {
                    // Each minute of the day is written once and kept: a running clock allocates nothing after its first day.
                    clockTexts[minute] = UiFmt.Clock(minute);
                }
                timeText.text = clockTexts[minute];
            }
            WeatherKind weather = w.Environment.Current;
            int icon = weather == WeatherKind.Clear ? (w.Environment.IsDay ? 0 : 1) : (int)weather + 1;
            if (icon != lastWeatherIcon)
            {
                lastWeatherIcon = icon;
                weatherIcon.sprite = UiKit.Ic(weatherIcons[Mathf.Clamp(icon, 0, weatherIcons.Length - 1)], Theme.IconInline);
            }
        }

        /// <summary>The depth to the tenth of a metre; under 1 km each value is written once and kept (walking up and down reuses them).</summary>
        private string DepthText(long tenths)
        {
            if (tenths < 0 || tenths >= DepthTextCount)
            { return UiFmt.Length(tenths / 10.0); }
            string s = depthTexts[tenths];
            if (s == null)
            {
                s = UiFmt.Length(tenths / 10.0);
                depthTexts[tenths] = s;
            }
            return s;
        }

        /// <summary>
        /// The line under the depth: the share of the way to the next round depth (10 m, 100 m, 1 km, 10 km, 100 km).
        /// Measured against the 100 km goal it stayed empty for hours and read as an underline; under half a percent
        /// it is not drawn at all.
        /// </summary>
        private void ShowDepthLine(double depth)
        {
            int stage = 0;
            while (stage < depthStages.Length - 1 && depth >= depthStages[stage])
            {
                stage++;
            }
            depthStage = stage;
            SetDepthFill(Mathf.Clamp01((float)(depth / depthStages[stage])));
        }

        private void SetDepthFill(float t)
        {
            int shown = t >= 0.005f ? 1 : 0;
            if (shown != depthLineShown)
            {
                depthLineShown = shown;
                depthTrack.gameObject.SetActive(shown == 1);
            }
            depthFill.anchorMax = new Vector2(t, 1f);
        }

        private void FillMoneyTip()
        {
            long upkeep = w.Upkeep.TotalPerMin;
            int market = w.Upgrades.MarketPermille;
            BigInteger arrears = w.Wallet.ArrearsCents;
            if (upkeep == tipUpkeep && market == tipMarket && arrears == tipArrears)
            { return; }
            tipUpkeep = upkeep;
            tipMarket = market;
            tipArrears = arrears;
            string desc = null;
            if (upkeep > 0)
            {
                desc = loc.F("tip.money_upkeep", UiFmt.Money(upkeep), w.Upkeep.Workers,
                    UiFmt.Money(w.Upkeep.WagesPerMin), UiFmt.Money(w.Upkeep.LiftsPerMin + w.Upkeep.OutpostsPerMin));
            }
            if (market > 1000)
            {
                string line = loc.F("tip.money_market", (market / 1000f).ToString("0.00", CultureInfo.InvariantCulture));
                desc = desc != null ? desc + "\n" + line : line;
            }
            moneyTip.Desc = desc;
            if (arrears > 0)
            {
                moneyTip.SetStatus(UiKit.Ic("coin"), loc.F("tip.money_arrears", UiFmt.Money(arrears)), Theme.Danger);
            }
            else
            {
                moneyTip.SetStatus(null, null, Theme.Amber);
            }
        }

        /// <summary>The tooltip tracks the objective even when only the crew or the oil pipe changed.</summary>
        private void FillDepthTip()
        {
            if (w.StageRules)
            {
                int status = w.OilPipeInstalled ? 2 : w.OilFieldReached ? 1 : 0;
                if (tipDepthStage == w.StageNumber && tipOilStatus == status &&
                    tipRoutes == w.OilRoutes && tipChains == w.OilChains && tipSamples == w.OilSamplesUsed) return;
                tipDepthStage = w.StageNumber;
                tipOilStatus = status;
                tipRoutes = w.OilRoutes;
                tipChains = w.OilChains;
                tipSamples = w.OilSamplesUsed;
                string heading = status == 0 ? loc.F("goal.oil_title", GoalText(w)) : loc.T(status == 1 ? "stage.oil_found" : "goal.pipe_done");
                string detail = status == 0 ? loc.F("stage.title", w.StageNumber) + " · " + loc.F("goal.of", UiFmt.Length(w.StageGoalDepth))
                    : loc.T(status == 1 ? "goal.pipe_install" : "stage.oil_thanks");
                depthTip.Desc = heading + "\n" + detail;
                if (status != 2)
                {
                    string paths = loc.IsKorean ? "점등 · 인부가 쓴 길" : loc.Current == Language.Japanese
                        ? "点灯 · 運搬に使った道" : "Lights · Haul routes";
                    string chains = loc.IsKorean ? "분출 · 직접 연쇄" : loc.Current == Language.Japanese
                        ? "噴出 · 手掘りの連鎖" : "Geyser · Pick chains";
                    if (tipSamples > 0)
                        depthTip.Desc += (loc.IsKorean ? " · 시료 " : loc.Current == Language.Japanese
                            ? " · 試料 " : " · Samples ") + tipSamples + "/" + GameWorld.SurveyLimit;
                    depthTip.Desc += "\n" + paths + " " + tipRoutes + "/" + GameWorld.OilRouteLimit +
                        "  +" + tipRoutes * GameWorld.LitresPerRoute + " L\n" + chains + " " + tipChains +
                        "/" + GameWorld.OilChainLimit + "  +" + tipChains + " L";
                }
                return;
            }
            long mined = w.MaxMinedDepthCells;
            if (mined == tipDepthMined && depthStage == tipDepthStage)
            { return; }
            tipDepthMined = mined;
            tipDepthStage = depthStage;
            depthTip.Desc = loc.F("tip.depth_desc", GoalText(), UiFmt.Length(mined * WorldConstants.CellSize), UiFmt.Length(depthStages[Mathf.Max(0, depthStage)]));
        }

        private void FillTimeTip()
        {
            if (w.TimedShifts)
            {
                if (tipDay == w.ShiftDay) return;
                tipDay = w.ShiftDay;
                bool ja = loc.Current == Language.Japanese;
                timeTip.Title = loc.IsKorean ? $"{tipDay}일 차 · 퇴근까지" :
                    ja ? $"{tipDay}日目 · 退勤まで" : $"Day {tipDay} · Time left";
                timeTip.Desc = (loc.IsKorean ? "근무 시간  " : ja ? "勤務時間  " : "Shift length  ") +
                    UiFmt.Clock(w.ShiftLength) + (loc.IsKorean ? "  ·  배속 무관" : ja ? "  ·  倍速の影響なし" : "  ·  Real time");
                return;
            }
            int day = w.Clock.Day;
            WeatherKind weather = w.Environment.Current;
            if (day == tipDay && weather == tipWeather)
            { return; }
            tipDay = day;
            tipWeather = weather;
            timeTip.Title = loc.F("tip.day", day, loc.T("weather." + weather.ToString().ToLowerInvariant()));
        }
    }
}
