using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // A shift closes in the world. UI can be rebuilt, skipped or paged without
    // paying out a second time or changing the frozen closing quote.
    public sealed partial class FrontEnd
    {
        private const int ShiftPageRows = 5;
        private const int ShiftRowHeight = 72;
        private RectTransform shiftReport, shiftRows;
        private UiKit.UiButton shiftPrevious, shiftNext;
        private Text shiftPage;
        public bool ShiftReportOpen => shiftReport != null;

        private string ShiftDayLabel() => ColonyText($"{w.ShiftDay}일 차", $"Day {w.ShiftDay}", $"{w.ShiftDay}日目");

        private void TryOpenShiftReport()
        {
            // Let a player finish the current transaction and preserve the back stack.
            if (!w.ShiftPending || !StageHubOpen || StagePageOpen || w.StagePhase != StagePhase.Hub ||
                stageBusy || Commuting || SystemOpen || host.MenuOpen || ConfirmOpen || ColonyMapOpen ||
                hud.Panels.Open != PanelId.None || pendingPromotionReview != null) return;

            UiTooltip.Press();
            var ledger = w.ShiftLedger;
            int count = ledger.workers.Length;
            int listHeight = count > 0 ? 56 + Math.Min(count, ShiftPageRows) * ShiftRowHeight + 8 : 0;
            int footer = listHeight + 246;
            shiftReport = OfficeLayer("Shift settlement", layer);
            UiKit.OwnCanvas(shiftReport, true);
            var shade = UiKit.WindowShade("Shift shade", shiftReport);
            var panel = UiKit.Rect("Shift results", shiftReport);
            UiKit.Center(panel, 0, 0, 1144, footer + 92);
            MineArt.WindowPlate(panel, 80).raycastTarget = true;

            UiKit.TopLeft(UiKit.Icon(panel, UiKit.Ic("sun"), 44, Color.white).rectTransform, 28, 18, 44, 44);
            string title = ShiftDayLabel() + ColonyText("   근무 종료", "   Shift complete", "   勤務終了");
            FieldText(panel, title, 90, 10, 462, 60, Theme.F32, Theme.Bone);
            // Growth is sorted first. Indicate when another page also contains gains.
            int improved = Array.FindAll(ledger.workers, row => row.masteryAfter > row.masteryBefore).Length;
            if (improved > ShiftPageRows)
            {
                var countLabel = FieldText(panel,
                    ColonyText($"숙련 상승 {improved}명", $"{improved} improved", $"熟練アップ {improved}人"),
                    558, 15, 228, 50, Theme.F18, Theme.Positive, TextAnchor.MiddleRight);
                countLabel.name = "Shift growth count";
            }
            if (ledger.newRelics > 0)
            {
                UiKit.TopLeft(UiKit.Icon(panel, UiKit.Ic("relic_book"), 34, Color.white).rectTransform, 808, 23, 34, 34);
                FieldText(panel, ColonyText("발견한 유물", "Relics found", "発見した遺物") + "   " + ledger.newRelics,
                    855, 15, 176, 50, Theme.F18, Theme.Amber);
            }
            var close = WindowClose(panel, shade, 50, CloseShiftReport, "Esc");
            MineArt.ShiftButton(close);
            close.Rt.name = "Shift close";
            UiKit.TopLeft(close.Rt, 1070, 15, 50, 50);

            // Match the office depth display, which truncates to tenths of a metre.
            string DisplayDepth(double metres) => UiFmt.Length(Math.Floor(metres * 10) / 10);
            string from = DisplayDepth(ledger.startMeters), depth = DisplayDepth(ledger.endMeters);
            if (from != depth) depth = from + "  →  " + depth;
            ShiftMetric(panel, 24, "depth", ColonyText("최고 심도", "Deepest point", "最深部"), depth, Theme.Bone);
            ShiftMetric(panel, 394, "backpack", ColonyText("오늘 입고", "Delivered today", "本日の入庫"),
                MarketKg(ledger.depositedGrams) + UiFmt.Nb + "kg", Theme.Bone);
            ShiftMetric(panel, 764, "coin", ColonyText("입고분 종가 평가액", "Deliveries at closing prices", "本日の入庫分の終値評価額"),
                UiFmt.Money(ledger.ClosingCents), Theme.Amber);

            if (count > 0)
            {
                var table = FieldFrame(panel, "Crew contributions", 24, 230, 1096, listHeight);
                void Header(string text, int x, int width, TextAnchor align = TextAnchor.MiddleRight) =>
                    FieldText(table, text, x, 6, width, 44, Theme.F18, Theme.Info, align);
                Header(ColonyText("인부", "Crew", "作業員"), 24, 190, TextAnchor.MiddleLeft);
                Header(ColonyText("채굴 (kg)", "Mined (kg)", "採掘 (kg)"), 221, 135);
                Header(ColonyText("인계 (회)", "Handoffs", "引渡し (回)"), 370, 104);
                Header(ColonyText("입고 (kg)", "Delivered (kg)", "入庫 (kg)"), 490, 146);
                Header(ColonyText("그중 수레 (kg)", "By cart (kg)", "うち台車 (kg)"), 654, 155);
                Header(ColonyText("숙련 · 채굴 속도", "Mastery · Mining speed", "熟練 · 採掘速度"),
                    829, 248, TextAnchor.MiddleCenter);
                shiftRows = UiKit.Rect("Shift workers", table);
                UiKit.TopLeft(shiftRows, 0, 54, 1096, listHeight - 54);
                if (count > ShiftPageRows)
                {
                    shiftPrevious = StaffArrow(panel, "Previous miners", true, 24, footer + 9, () => ShowShiftRows(shiftIndex - 1));
                    shiftNext = StaffArrow(panel, "Next miners", false, 212, footer + 9, () => ShowShiftRows(shiftIndex + 1));
                    shiftPage = FieldText(panel, "", 76, footer + 9, 134, 50, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
                }
                ShowShiftRows(0);
            }
            var done = UiKit.Button(panel, UiKit.Ic("exit"), loc.T("stage.oil_back"), Theme.F24, ButtonKind.Primary, CloseShiftReport);
            done.Rt.name = "Shift to office";
            MineArt.ShiftButton(done);
            UiKit.TopLeft(done.Rt, 382, footer, 380, 68);
            if (!w.Player.Backpack.IsEmpty)
            {
                // An office visit and the bell both preserve undelivered ore.
                UiKit.TopLeft(UiKit.Icon(panel, UiKit.Ic("backpack"), 28, Color.white).rectTransform, 794, footer + 20, 28, 28);
                string carried = UiFmt.Mass(w.Player.Backpack.MassGrams);
                FieldText(panel, ColonyText("배낭 이월  " + carried, "Carry over  " + carried, "持ち越し  " + carried),
                    832, footer, 284, 68, Theme.F18, Theme.Mid);
            }
            MineAudio.Cue("open");
        }

        private static void ShiftMetric(RectTransform parent, int x, string icon, string title, string value, Color colour)
        {
            var tile = FieldFrame(parent, "Shift " + icon, x, 96, 356, 118, true);
            UiKit.TopLeft(UiKit.Icon(tile, UiKit.Ic(icon), 28, Color.white).rectTransform, 20, 15, 28, 28);
            FieldText(tile, title, 58, 10, 276, 38, Theme.F18, Theme.Mid);
            FieldText(tile, value, 15, 49, 326, 55, Theme.F32, colour, TextAnchor.MiddleCenter);
        }

        private int shiftIndex;
        private void ShowShiftRows(int page)
        {
            if (!ShiftReportOpen || shiftRows == null) return;
            var workers = w.ShiftLedger.workers;
            int pages = (workers.Length + ShiftPageRows - 1) / ShiftPageRows;
            shiftIndex = Mathf.Clamp(page, 0, pages - 1);
            if (shiftPage != null)
            {
                shiftPrevious.SetInteractable(shiftIndex > 0);
                shiftNext.SetInteractable(shiftIndex + 1 < pages);
                shiftPage.text = (shiftIndex + 1) + " / " + pages;
            }
            foreach (Transform row in shiftRows)
            {
                row.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(row.gameObject);
            }
            int start = shiftIndex * ShiftPageRows;
            for (int i = start; i < Math.Min(workers.Length, start + ShiftPageRows); ++i)
                BuildShiftWorker(workers[i], (i - start) * ShiftRowHeight);
        }

        private void BuildShiftWorker(ShiftWorkerData worker, int y)
        {
            var row = UiKit.Rect("Shift worker " + worker.serial, shiftRows);
            UiKit.TopLeft(row, 0, y, 1096, ShiftRowHeight);
            UiKit.TopStrip(UiKit.Divider(row).rectTransform, 16, 16, 0, 2);
            foreach (var miner in w.Crew.Workers)
            {
                if (miner.Resume?.serial != worker.serial) continue;
                MinerPortrait.Place(row, miner.Variant, Vector2.zero, new Vector2(44, 7), 1, 56, miner.Stars);
                break;
            }
            FieldText(row, loc.IsKorean ? worker.nameKo : worker.nameEn, 82, 0, 134, ShiftRowHeight,
                Theme.F18, Theme.Bone).supportRichText = false;
            void Metric(long value, int x, int width, bool mass = true) =>
                FieldText(row, value <= 0 ? "-" : mass ? MarketKg(value) : UiFmt.Count((int)value),
                    x, 0, width, ShiftRowHeight, Theme.F18, value > 0 ? Theme.Bone : Theme.Mid, TextAnchor.MiddleRight);
            Metric(worker.minedGrams, 221, 135);
            Metric(worker.handoffs, 370, 104, false);
            Metric(worker.depositedGrams, 490, 146);
            Metric(worker.cartGrams, 654, 155);

            bool grew = worker.masteryAfter > worker.masteryBefore;
            string gain = "+" + worker.masteryAfter * 8 + "%";
            if (grew) gain = "+" + worker.masteryBefore * 8 + "%  →  " + gain;
            FieldText(row, gain, 829, 6, 248, 36, Theme.F18,
                grew ? Theme.Positive : Theme.Mid, TextAnchor.MiddleCenter);
            for (int i = 0; i < 3; i++)
            {
                Color ink = i < worker.masteryBefore ? Theme.Amber :
                    i < worker.masteryAfter ? Theme.Positive : MineArt.Paint(0x51566a);
                var pip = UiKit.Flat("Mastery", row, ink);
                pip.raycastTarget = false;
                UiKit.TopLeft(pip.rectTransform, 879 + i * 51, 48, 46, 8);
            }
        }

        private void HideShiftReport()
        {
            if (!ShiftReportOpen) return;
            shiftReport.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(shiftReport.gameObject);
            shiftReport = shiftRows = null;
            shiftPrevious = shiftNext = null;
            shiftPage = null;
        }

        private void CloseShiftReport()
        {
            if (!ShiftReportOpen) return;
            HideShiftReport();
            w.DismissShiftReport();
            // A shift can end in the office. Rebuild the door and dispatch
            // captions if the owner never left the previous office screen.
            if (officeWasOnShift) ShowHub();
            else PaintCrewReport();
            officeClockSeconds = -1;
            reportDelay = 0;
            SaveStaff();
            MineAudio.Cue("back");
        }
    }
}
