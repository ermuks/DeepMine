using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private sealed class RelicSlot
        {
            internal UiKit.UiButton Button;
            internal Image State;
        }

        private static readonly Color[] RelicColors =
            { Theme.Mid, Theme.Positive, Theme.Info, Theme.ModeArea, Theme.Amber };

        private readonly RelicSlot[] relicSlots = new RelicSlot[RelicCatalog.Count];
        private RectTransform relicHud, relicNotice, relicBook;
        private UiKit.UiButton relicClose;
        private Text relicHudCount, hubRelicCount, relicBookCount, relicBookHint;
        private UiKit.Bar relicProgress;
        private Text relicName, relicGrade, relicDepth, relicEffect, relicStatus, relicNote;
        private Text relicNoticeTitle, relicNoticeName, relicNoticeEffect, relicNoticeChange;
        private RectTransform relicApplied;
        private Text relicActive, relicChange;
        private Image relicPortrait, relicNoticeIcon;
        private bool pausedForBook;
        private int selectedRelic = -1;
        private int ownedMask, queuedFinds;
        private float noticeTime;

        public bool RelicBookOpen => relicBook != null && relicBook.gameObject.activeSelf;
        public RectTransform RelicBookButtonRect => StageHubOpen ? StageHubRect(4) : VisibleRelicRect(relicHud);
        public RectTransform RelicCloseRect => VisibleRelicRect(relicClose?.Rt);
        public RectTransform RelicSlotRect(int id) => VisibleRelicRect(relicSlots[id]?.Button.Rt);
        private static RectTransform VisibleRelicRect(RectTransform rt) => rt != null && rt.gameObject.activeInHierarchy ? rt : null;

        private string RelicTotal => w.RelicCount + " / " + RelicCatalog.Count;
        private static Sprite RelicSprite(int id) => UiKit.Ic("relic_" + id);

        // Both field references share one right edge and a single icon column.
        private const float QuickWidth = 196;
        private const float BookHeight = 60, MapHeight = 48, QuickGap = 8;
        private static void ReferenceButton(UiKit.UiButton key, Sprite icon, float top, float height)
        {
            MineArt.ShiftButton(key);
            UiKit.Place(key.Rt, Vector2.one, Vector2.one, Vector2.one,
                new Vector2(-Theme.Edge, -Theme.Edge-top), new Vector2(QuickWidth, height));
            UiKit.TopLeft(UiKit.Icon(key.Rt, icon, 32, Color.white).rectTransform, 12, (height-32)*.5f, 32, 32);
        }

        private void BuildRelicHud()
        {
            var book = UiKit.Blank(layer, ButtonKind.Secondary, OpenRelicBook);
            relicHud = book.Rt;
            relicHud.name = "RelicBookButton";
            ReferenceButton(book,UiKit.Ic("relic_book"),0,BookHeight);
            FieldText(relicHud, ColonyText("유물", "Relics", "遺物"), 52, 5, 58, 28,
                Theme.F18, UiKit.ActionInk).name = "Relic title";
            relicHudCount = FieldText(relicHud, "", 112, 5, 70, 28, Theme.F18, UiKit.ActionInk, TextAnchor.MiddleRight);
            relicHudCount.name = "Relic count";
            relicProgress = UiKit.MakeBar(relicHud, Theme.Amber);
            MineArt.ShiftGauge(relicProgress);
            UiKit.BarRect(relicProgress).name = "Relic progress";
            UiKit.TopLeft(UiKit.BarRect(relicProgress), 52, 37, 130, 10);
            book.Tip(loc.T("relic.title"), null, loc.T("relic.hint"));
            RefreshRelicCounts();

            relicNotice = UiKit.Rect("Relic discovery", layer);
            UiKit.Place(relicNotice, Vector2.one, Vector2.one, Vector2.one,
                new Vector2(-Theme.Edge, -Theme.Edge - BookHeight - MapHeight - 2*QuickGap), new Vector2(322, 82));
            MineArt.ShiftPlate(relicNotice);
            BuildPickupLight();
            relicNoticeIcon = UiKit.Icon(relicNotice, null, 48, Color.white);
            UiKit.Place(relicNoticeIcon.rectTransform, Vector2.up, Vector2.up, new Vector2(.5f,.5f),
                new Vector2(41,-41),new Vector2(48,48));
            pickupGlint = UiKit.Icon(relicNotice,UiKit.Ic("relic_glint"),32,Color.white);
            UiKit.TopLeft(pickupGlint.rectTransform,46,4,32,32);
            relicNoticeTitle = UiKit.Line(relicNotice, "", Theme.F15, Theme.Amber, TextAnchor.MiddleLeft);
            relicNoticeTitle.name = "RelicNoticeTitle";
            UiKit.TopLeft(relicNoticeTitle.rectTransform, 78, 9, 230, 26);
            relicNoticeName = UiKit.Line(relicNotice, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopStrip(relicNoticeName.rectTransform, 78, 14, 34, 34);
            relicNoticeEffect = UiKit.Label(relicNotice, "", Theme.F18, Theme.Positive, TextAnchor.MiddleLeft);
            relicNoticeEffect.name = "RelicNoticeEffect";
            relicNoticeChange = UiKit.Line(relicNotice, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            relicNoticeChange.name = "RelicNoticeChange";
            relicNotice.gameObject.SetActive(false);
        }

        private void RefreshRelicCounts()
        {
            string total = RelicTotal;
            if (relicHudCount != null) relicHudCount.text = total;
            relicProgress?.Set((float)w.RelicCount / RelicCatalog.Count);
            if (hubRelicCount != null) hubRelicCount.text = total;
            if (relicBookCount != null)
            {
                relicBookCount.text = total;
                relicBookHint.gameObject.SetActive(w.RelicCount == 0 || w.RelicCount == RelicCatalog.Count);
                relicBookHint.text = loc.T(w.RelicCount == RelicCatalog.Count ? "relic.complete" : "relic.hint");
            }
        }

        private void TickRelics(float dt)
        {
            if (relicHud == null) BuildRelicHud();
            bool visible = stripOn && !stageBusy && !RelicBookOpen;
            if (relicHud.gameObject.activeSelf != visible) relicHud.gameObject.SetActive(visible);

            int owned = 0;
            for (int i = 0; i < w.Relics.Length; i++)
                if (w.HasRelic(i)) owned |= 1 << i;
            int finds = w.TakeRelicNotices();
            if (finds != 0)
            {
                // All pickups in one frame share one save, even at 10x speed.
                queuedFinds |= finds;
                if (host is GameBootstrap boot) boot.SaveGame(true);
                else host.SaveGame();
            }
            if (owned != ownedMask)
            {
                ownedMask = owned;
                RefreshRelicCounts();
                if (RelicBookOpen) RefreshRelicBook();
            }

            if (host.MenuOpen)
            {
                queuedFinds = 0;
                noticeTime = 0;
            }
            else
            {
                noticeTime -= UiTime.Delta;
                if (queuedFinds != 0)
                {
                    int last = -1, count = 0;
                    for (int i = 0; i < w.Relics.Length; ++i)
                    {
                        if ((queuedFinds & owned & (1 << i)) == 0) continue;
                        if (last < 0 || w.Relics[i].PendingOrder > w.Relics[last].PendingOrder) last = i;
                        count++;
                    }
                    queuedFinds = 0;
                    if (last >= 0) ShowRelicNotice(last, count);
                }
            }
            bool notice = noticeTime > 0f;
            if (notice != relicNotice.gameObject.activeSelf) relicNotice.gameObject.SetActive(notice);
            if (notice)
            {
                PlaceRelicNotice(SignFieldReady,PlacingCrewSign);
                AnimatePickup();
            }
        }

        private void ShowRelicNotice(int id, int count)
        {
            if (!RelicBookOpen) selectedRelic = id;
            noticeTime = PickupDuration;
            pickupLight.Tint = RelicColors[RelicCatalog.Grade(id)];
            MineAudio.Cue("relic");
            relicNoticeIcon.sprite = RelicSprite(id);
            relicNoticeTitle.text = loc.T("relic.got") + (count > 1 ? "  ×" + count : "");
            relicNoticeTitle.color = Theme.Positive;
            relicNoticeName.text = RelicCatalog.Name(id, CatalogLanguage);
            string pending = PendingRelicBonus(id);
            string detail = pending ?? RelicDelta(w.Relics[id]);
            relicNoticeChange.text = detail ?? "";
            float width = Mathf.Max(322, 98 + Mathf.Ceil(relicNoticeName.preferredWidth));
            relicNoticeEffect.text = RelicCatalog.Effect(id, CatalogLanguage);
            relicNoticeEffect.color = pending == null ? Theme.Positive : Theme.Bone;
            width = Mathf.Max(width, Mathf.Min(444, 40 + Mathf.Ceil(relicNoticeEffect.preferredWidth)));
            if (detail != null)
            {
                relicNoticeChange.color = pending == null ? Theme.Bone : Theme.Amber;
                width = Mathf.Max(width, 40 + Mathf.Ceil(relicNoticeChange.preferredWidth));
            }
            UiKit.TopLeft(relicNoticeEffect.rectTransform, 20, 73, width - 40, 28);
            float effectHeight = Mathf.Max(28, Mathf.Ceil(relicNoticeEffect.preferredHeight));
            relicNoticeEffect.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, effectHeight);
            float height = 73 + effectHeight + 16;
            if (detail != null)
            {
                UiKit.TopLeft(relicNoticeChange.rectTransform, 20, height - 12, width - 40, 28);
                height += 32;
            }
            fullNoticeWidth = width;
            fullNoticeHeight = height;
            relicNotice.sizeDelta = new Vector2(width, height);
        }

        private string PendingRelicBonus(int id)
        {
            if (w.Crew.Count == 0 && id is RelicCatalog.Pinwheel or RelicCatalog.Satchel or
                    RelicCatalog.Star or RelicCatalog.Lunch or RelicCatalog.Boots)
                return ColonyText("인부가 합류하면 적용", "Applies when a worker joins", "作業員の加入後に発動");
            if (id == RelicCatalog.Glass && !w.AutoDynamiteUnlocked)
                return ColonyText("투척 대기 감소는 해금 후 적용", "Cooldown bonus requires auto throw", "投下短縮は自動投下の解放後");
            if (id == RelicCatalog.Ember && !w.AutoDynamiteUnlocked)
                return ColonyText("자동 투척 해금 시 적용", "Unlock auto throw to activate", "自動投下の解放後に発動");
            return null;
        }

        private void OpenRelicBook()
        {
            if (stageBusy || host.MenuOpen || ConfirmOpen || SystemOpen || StagePageOpen || hud.Panels.Open != PanelId.None) return;
            pausedForBook = w.StagePhase == StagePhase.Running && !host.IsPaused;
            if (pausedForBook) host.TogglePause();
            if (relicBook == null) BuildRelicBook();
            relicBook.SetAsLastSibling();
            relicBook.gameObject.SetActive(true);
            MineAudio.Cue("journal");
            if (selectedRelic < 0)
            {
                selectedRelic = 0;
                for (int i = 1; i < w.Relics.Length; i++)
                    if (w.Relics[i].PendingOrder > w.Relics[selectedRelic].PendingOrder) selectedRelic = i;
            }
            noticeTime = 0;
            queuedFinds = 0;
            RefreshRelicCounts();
            RefreshRelicBook();
        }

        private void CloseRelicBook()
        {
            if (!RelicBookOpen) return;
            relicBook.gameObject.SetActive(false);
            if (pausedForBook && host.IsPaused) host.TogglePause();
            pausedForBook = false;
        }

        private void BuildRelicBook()
        {
            relicBook = UiKit.Rect("RelicBook", layer);
            UiKit.Stretch(relicBook, 0, 0, 0, 0);
            UiKit.OwnCanvas(relicBook, true);
            var shade = UiKit.WindowShade("Shade", relicBook);
            var board = UiKit.Rect("Display case", relicBook);
            UiKit.Center(board, 0, 0, 1160, 710);
            MineArt.WindowPlate(board, 95).raycastTarget = true;
            for (int i = 0; i < 4; i++) MineArt.Rivet(board, 12 + i % 2 * 1130, 12 + i / 2 * 680);

            UiKit.TopLeft(UiKit.Icon(board, UiKit.Ic("relic_book"), 48, Color.white).rectTransform, 34, 26, 48, 48);
            var title = UiKit.Line(board, loc.T("relic.title"), Theme.F32, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopLeft(title.rectTransform, 98, 22, 400, 56);
            relicBookCount = UiKit.Line(board, "", Theme.F24, Theme.Amber, TextAnchor.MiddleRight);
            UiKit.TopLeft(relicBookCount.rectTransform, 886, 22, 162, 56);
            relicClose = WindowClose(board, shade, 48, () => StageBack(), "Esc");
            MineArt.ShiftButton(relicClose);
            UiKit.TopLeft(relicClose.Rt, 1080, 26, 48, 48);

            for (int grade = 0; grade < RelicColors.Length; grade++)
            {
                float x = 34 + grade * 136;
                var caption = UiKit.Line(board, loc.T("relic.grade" + grade), Theme.F18, RelicColors[grade], TextAnchor.MiddleCenter);
                UiKit.TopLeft(caption.rectTransform, x, 107, 124, 34);
                var line = UiKit.Flat("Grade", board, RelicColors[grade]);
                line.raycastTarget = false;
                UiKit.TopLeft(line.rectTransform, x + 6, 145, 112, 3);
            }
            for (int i = 0; i < RelicCatalog.Count; i++)
            {
                int id = i;
                var button = UiKit.Blank(board, ButtonKind.Secondary, () => SelectRelic(id));
                button.Rt.name = "RelicSlot " + id;
                MineArt.ShiftButton(button);
                UiKit.TopLeft(button.Rt, 34 + RelicCatalog.Grade(id) * 136, 160 + id % 4 * 122, 124, 110);
                var icon = UiKit.Icon(button.Rt, RelicSprite(id), 64, Color.white);
                UiKit.Center(icon.rectTransform, 0, 0, 64, 64);
                var state = UiKit.Icon(button.Rt, null, 24, Color.white);
                state.canvasRenderer.SetColor(UiKit.ActionInk);
                UiKit.TopLeft(state.rectTransform, 94, 6, 24, 24);
                relicSlots[id] = new RelicSlot { Button = button, State = state };
            }
            var detail = UiKit.Rect("Relic details", board);
            UiKit.TopLeft(detail, 730, 118, 396, 518);
            MineArt.ShiftInset(detail);
            var display = UiKit.Rect("Niche", detail);
            UiKit.TopLeft(display, 18, 18, 360, 164);
            MineArt.Wall(display);
            MineArt.Trim(display);
            relicPortrait = UiKit.Icon(display, null, 128, Color.white);
            UiKit.Center(relicPortrait.rectTransform, 0, 0, 128, 128);
            relicGrade = UiKit.Line(detail, "", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft);
            relicGrade.name = "RelicGrade";
            UiKit.TopLeft(relicGrade.rectTransform, 24, 194, 152, 28);
            relicStatus = UiKit.Line(detail, "", Theme.F15, Theme.Amber, TextAnchor.MiddleRight);
            relicStatus.name = "RelicStatus";
            UiKit.TopLeft(relicStatus.rectTransform, 186, 194, 186, 28);
            relicName = UiKit.Line(detail, "", Theme.F24, Theme.Bone, TextAnchor.MiddleCenter);
            relicName.name = "RelicName";
            relicDepth = UiKit.Line(detail, "", Theme.F18, Theme.Mid, TextAnchor.MiddleCenter);
            relicDepth.name = "RelicDepth";
            UiKit.TopStrip(relicDepth.rectTransform, 14, 14, 265, 32);
            UiKit.TopStrip(UiKit.Divider(detail).rectTransform, 24, 24, 308, 2);
            relicEffect = UiKit.Label(detail, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            relicEffect.name = "RelicEffect";
            UiKit.TopStrip(relicEffect.rectTransform, 26, 26, 319, 104);
            relicNote = UiKit.Label(detail, "", Theme.F15, Theme.Low, TextAnchor.MiddleCenter);
            UiKit.TopStrip(relicNote.rectTransform, 20, 20, 440, 54);
            var applied = UiKit.Flat("Applied bonus", detail, MineArt.Paint(0x382439));
            applied.raycastTarget = false;
            relicApplied = applied.rectTransform;
            UiKit.TopStrip(relicApplied, 24, 24, 432, 64);
            relicActive = UiKit.Line(relicApplied, loc.T("relic.active"), Theme.F15, Theme.Positive, TextAnchor.MiddleCenter);
            relicActive.name = "RelicActive";
            relicChange = UiKit.Line(relicApplied, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            relicChange.name = "RelicChange";
            UiKit.TopStrip(relicChange.rectTransform, 6, 6, 27, 32);
            relicBookHint = UiKit.Line(board, "", Theme.F18, Theme.Mid, TextAnchor.MiddleCenter);
            UiKit.TopStrip(relicBookHint.rectTransform, 32, 32, 650, 36);
        }

        private void RefreshRelicBook()
        {
            for (int i = 0; i < relicSlots.Length; i++)
            {
                var slot = relicSlots[i];
                RelicState r = w.Relics[i];
                slot.State.enabled = r.Owned;
                slot.State.sprite = UiKit.Ic("check");
            }
            SelectRelic(selectedRelic);
        }

        private void SelectRelic(int id)
        {
            selectedRelic = id;
            for (int i = 0; i < relicSlots.Length; i++) relicSlots[i].Button.SetSelected(i == id, true);
            RelicState r = w.Relics[id];
            relicPortrait.sprite = RelicSprite(id);
            relicGrade.text = loc.T("relic.grade" + RelicCatalog.Grade(id));
            relicGrade.color = RelicColors[RelicCatalog.Grade(id)];
            relicStatus.text = loc.T(r.Owned ? "relic.owned" : "relic.hidden");
            relicStatus.color = r.Owned ? Theme.Positive : Theme.Mid;
            relicName.text = RelicCatalog.Name(id, CatalogLanguage);
            UiKit.TopStrip(relicName.rectTransform, 14, 14, r.Owned ? 222 : 243, 44);
            relicDepth.gameObject.SetActive(r.Owned);
            // Only an acquired relic shows its actual discovery depth.
            relicDepth.text = r.Owned ? loc.F("relic.depth",
                (-r.Y * WorldConstants.CellSize).ToString("0.##", CultureInfo.InvariantCulture) + UiFmt.Nb + "m") : "";
            relicEffect.text = RelicCatalog.Effect(id, CatalogLanguage);
            string pending = r.Owned ? PendingRelicBonus(id) : null;
            relicEffect.color = r.Owned && pending == null ? Theme.Positive : Theme.Bone;
            relicNote.text = w.NextRelicSignal(out int metres)
                ? ColonyText($"다음 유물까지 {metres} m 이내", $"Next relic within {metres} m", $"次の遺物まで{metres} m以内")
                : loc.T("relic.find");
            relicNote.color = Theme.Mid;
            relicNote.gameObject.SetActive(!r.Owned);
            relicApplied.gameObject.SetActive(r.Owned);
            relicActive.text = pending ?? loc.T("relic.active");
            relicActive.color = pending == null ? Theme.Positive : Theme.Amber;
            string relicGain = r.Owned && pending == null ? RelicDelta(r) : null;
            bool showGain = relicGain != null;
            UiKit.TopStrip(relicActive.rectTransform, 6, 6, showGain ? 3 : 19, 26);
            relicChange.gameObject.SetActive(showGain);
            if (showGain) relicChange.text = relicGain;
        }
    }
}
