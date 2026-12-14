using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Developer view of every UiKit piece in one screen (HudController.ToggleKitGallery, screenshot 40/41 of -dmUiShots):
    /// chips, dock with rail buttons, both segmented controls, every button kind and state, keycaps, bars, badges, the
    /// sheet frame, the edge frame and the cursors. It is the usage sample for the kit; nothing in the game depends on it.
    /// </summary>
    public static class UiKitGallery
    {
        private static RectTransform probeRow;
        private static RectTransform probeBuy0;
        private static RectTransform probeBuy1;

        /// <summary>Controls of the sample sheet for the recorder (HudController.ProbeRect: kit_row0, kit_buy0, kit_buy1).</summary>
        public static RectTransform Probe(string id)
        {
            switch (id)
            {
                case "kit_row0":
                    return probeRow;
                case "kit_buy0":
                    return probeBuy0;
                case "kit_buy1":
                    return probeBuy1;
                default:
                    return null;
            }
        }

        public static RectTransform Build(RectTransform parent)
        {
            RectTransform root = UiKit.Rect("KitGallery", parent);
            UiKit.Stretch(root, 0, 0, 0, 0);
            UiKit.OwnCanvas(root, true);

            // Screen-edge mode frame, here in the area tool's colour.
            Image frame = UiKit.EdgeFrame(root);
            frame.canvasRenderer.SetColor(Theme.Seen(Theme.ModeArea, 0.55f));

            // Readout chips: icon 20 + value, 40 high, 8 apart.
            float x = Theme.Edge;
            x += Chip(root, x, 24f, "coin", "$1,284", Theme.F18, Theme.Amber, true) + 8f;
            x += Chip(root, x, 24f, "depth", "30.2 m", Theme.F18, Theme.Bone, true) + 8f;
            Chip(root, x, 24f, "sun", "14:12", Theme.F15, Theme.Mid, false);

            // Rail: one dock, 48 px icon buttons, 4 apart; selected, badge and locked states.
            Image rail = UiKit.Dock("Rail", root);
            UiKit.TopLeft(rail.rectTransform, Theme.Edge, 88f, 56f, 4f + 6 * 52f);
            string[] icons = { "upgrade", "build", "recruit", "crew", "map", "menu" };
            string[] names = { "강화", "건설", "채용", "인부", "지도", "더보기" };
            string[] keys = { "U", "B", "R", "C", "Tab", null };
            UiKit.UiButton flashed = null;
            for (int i = 0; i < icons.Length; i++)
            {
                UiKit.UiButton b = UiKit.IconButton(rail.transform, icons[i], 48f, names[i], keys[i], null, null);
                UiKit.TopLeft(b.Rt, 4f, 4f + i * 52f, 48f, 48f);
                b.SetAccent(true, Theme.Bone);
                b.Rt.GetComponent<UiTip>().At(TipSide.Right);
                if (i == 0)
                {
                    b.SetSelected(true);
                }
                if (i == 2)
                {
                    UiKit.Badge badge = UiKit.MakeBadge(b.Rt, Theme.BadgeFill, Theme.BadgeInk);
                    badge.Set("3");
                }
                if (i == 3)
                {
                    b.SetLocked(true);
                    b.Rt.GetComponent<UiTip>().Desc = "고용한 인부를 관리합니다";
                    b.Rt.GetComponent<UiTip>().SetLockedPrice("$400", "강화에서 해금");
                    flashed = b;
                }
            }

            // Sheet tabs: the same control with labels and the neutral thumb.
            Image tabDock = UiKit.Dock("TabDock", root);
            UiKit.TopLeft(tabDock.rectTransform, 104f, 160f, 4 * 130f + 8f, 48f);
            UiKit.Segmented tabs = UiKit.MakeSegmented(tabDock.transform, 4, 130f, 40f, 0f, i => { });
            UiKit.TopLeft(tabs.Rt, 4f, 4f, tabs.Rt.sizeDelta.x, 40f);
            string[] tabNames = { "내 광부", "도구", "인부", "시설" };
            for (int i = 0; i < tabNames.Length; i++)
            {
                tabs.SetItem(i, null, tabNames[i]);
            }
            tabs.Select(1, true);

            // Button kinds and states on a dock (translucent) ...
            Image kinds = UiKit.Dock("Kinds", root);
            UiKit.TopLeft(kinds.rectTransform, 104f, 224f, 716f, 112f);
            Buttons(kinds.transform);

            // ... keycaps, bars and a badge dot.
            Image misc = UiKit.Dock("Misc", root);
            UiKit.TopLeft(misc.rectTransform, 104f, 352f, 716f, 56f);
            float kx = 16f;
            string[] caps = { "U", "Tab", "Space", "F10", "Esc" };
            for (int i = 0; i < caps.Length; i++)
            {
                Image cap = UiKit.Keycap(misc.transform, caps[i]);
                UiKit.TopLeft(cap.rectTransform, kx, 18f, cap.rectTransform.sizeDelta.x, 20f);
                kx += cap.rectTransform.sizeDelta.x + 8f;
            }
            Image heart = UiKit.Icon(misc.transform, UiKit.Ic("heart"), Theme.IconSmall, Theme.Positive);
            UiKit.TopLeft(heart.rectTransform, 260f, 13f, 14f, 14f);
            UiKit.Bar stamina = UiKit.MakeBar(misc.transform, Theme.Positive);
            UiKit.TopLeft(UiKit.BarRect(stamina), 282f, 17f, 150f, 6f);
            stamina.Set(0.86f);
            Image pack = UiKit.Icon(misc.transform, UiKit.Ic("backpack"), Theme.IconSmall, Theme.Mid);
            UiKit.TopLeft(pack.rectTransform, 260f, 29f, 14f, 14f);
            UiKit.Bar cargo = UiKit.MakeBar(misc.transform, Theme.Amber);
            UiKit.TopLeft(UiKit.BarRect(cargo), 282f, 33f, 150f, 6f);
            cargo.Set(0.64f);
            Text hint = UiKit.Line(misc.transform, "15 px 본문 · 13 px 123.4 kg", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(hint.rectTransform, 460f, 16f, 240f, 24f);

            // The four cursors at twice their size.
            Image cursors = UiKit.Dock("Cursors", root);
            UiKit.TopLeft(cursors.rectTransform, 104f, 424f, 4 * 80f + 16f, 88f);
            UiCursor.Shape[] shapes = { UiCursor.Arrow, UiCursor.Grab, UiCursor.Place, UiCursor.Demolish };
            for (int i = 0; i < shapes.Length; i++)
            {
                if (shapes[i] == null)
                { continue; }
                RectTransform rt = UiKit.Rect("Cursor", cursors.transform);
                RawImage img = rt.gameObject.AddComponent<RawImage>();
                img.texture = shapes[i].Texture;
                img.raycastTarget = false;
                UiKit.TopLeft(rt, 16f + i * 80f, 12f, 64f, 64f);
            }

            // The sheet frame with list rows: icon 28, title 18 bold, change line 15, action button 132x40. The row's
            // description is its tooltip and the button inside has a tooltip of its own (nested: the inner one shows).
            UiKit.Sheet sheet = UiKit.MakeSheet(root, false, "닫기", null);
            UiKit.Place(sheet.Root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-92f, 0f), Vector2.zero);
            sheet.SetSize(new Vector2(620f, root.rect.height - 48f), 0f);
            sheet.SetTitle(UiKit.Ic("upgrade"), "강화");
            sheet.Open(false);
            string[] rowIcons = { "dig_range", "backpack", "dig_power", "recall" };
            string[] rowNames = { "채굴 범위", "배낭 용량", "채굴 강도", "즉시 귀환" };
            string[] rowFrom = { "1×1 cm", "5 kg", "3", "잠김" };
            string[] rowTo = { "3×3 cm", "10 kg", "4", "해금" };
            string[] rowPrice = { "$10", "$30", "$150", "$1,200" };
            // What is missing for the two out of reach (null: affordable), as the Upgrades sheet says it.
            string[] rowShort = { null, null, "$130", "$1,180" };
            string[] rowDesc = { "한 번에 캐는 범위가 넓어집니다", "배낭에 더 많이 담습니다", "더 단단한 땅을 캘 수 있습니다", "배낭을 든 채 판매소로 바로 돌아옵니다" };
            for (int i = 0; i < rowNames.Length; i++)
            {
                Row(sheet.Root, sheet.Body, i, rowIcons[i], rowNames[i], rowDesc[i], rowFrom[i], rowTo[i], rowPrice[i], rowShort[i]);
            }

            // One tooltip, held up against its control so the screenshot shows the full layout.
            if (flashed != null)
            {
                UiTooltip.Flash(flashed.Rt.GetComponent<UiTip>(), 600f);
            }
            return root;
        }

        private static float Chip(RectTransform root, float x, float y, string icon, string value, int size, Color color, bool bold)
        {
            Image chip = UiKit.Chip("Chip", root);
            Image glyph = UiKit.Icon(chip.transform, UiKit.Ic(icon), Theme.IconInline, color);
            UiKit.TopLeft(glyph.rectTransform, 12f, 10f, Theme.IconInline, Theme.IconInline);
            Text t = bold ? UiKit.Bold(chip.transform, value, size, color, TextAnchor.MiddleLeft) : UiKit.Line(chip.transform, value, size, color, TextAnchor.MiddleLeft);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            float textWidth = Mathf.Ceil(t.preferredWidth);
            UiKit.TopLeft(t.rectTransform, 12f + Theme.IconInline + 8f, 0f, textWidth, 40f);
            float width = 12f + Theme.IconInline + 8f + textWidth + 12f;
            UiKit.TopLeft(chip.rectTransform, x, y, width, 40f);
            return width;
        }

        private static void Buttons(Transform dock)
        {
            ButtonKind[] kinds = { ButtonKind.Buy, ButtonKind.Secondary, ButtonKind.Ghost, ButtonKind.Danger, ButtonKind.DangerFill };
            string[] labels = { "강화 $10", "보류", "건너뛰기", "해고", "다시 시작" };
            float x = 16f;
            for (int i = 0; i < kinds.Length; i++)
            {
                UiKit.UiButton b = UiKit.Button(dock, null, labels[i], Theme.F15, kinds[i], null);
                UiKit.TopLeft(b.Rt, x, 12f, 132f, Theme.ControlH);
                UiKit.UiButton off = UiKit.Button(dock, null, labels[i], Theme.F15, kinds[i], null);
                UiKit.TopLeft(off.Rt, x, 60f, 132f, Theme.ControlH);
                off.SetInteractable(false);
                x += 140f;
            }
        }

        private static void Row(RectTransform sheet, RectTransform body, int index, string icon, string name, string desc, string from, string to, string price, string shortBy)
        {
            bool affordable = shortBy == null;
            RectTransform row = UiKit.Rect("Row", body);
            UiKit.TopStrip(row, 0, 0, index * 64f, 64f);
            // The row takes the pointer itself (an invisible surface), so its tooltip shows anywhere on it: beside the
            // sheet, level with the row, never over the prices being compared (as in the Upgrades sheet).
            Image hit = UiKit.Flat("Hit", row, Theme.Clear);
            UiKit.Stretch(hit.rectTransform, 0, 0, 0, 0);
            UiTip.Set(row.gameObject, name, null, desc).Outside(sheet);
            Image glyph = UiKit.Icon(row, UiKit.Ic(icon), Theme.IconRail, Theme.Bone);
            // On the sheet's content inset (S3): 24 px from the frame, like the Upgrades rows.
            UiKit.TopLeft(glyph.rectTransform, UiKit.Sheet.Bleed + 2f, 20f, Theme.IconRail, Theme.IconRail);
            Text title = UiKit.Bold(row, name + "  <size=13><color=" + Theme.MidHex + ">3/9</color></size>", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopLeft(title.rectTransform, 48f, 9f, 300f, 26f);
            Text change = UiKit.Line(row, from + "  →  <color=" + Theme.PositiveHex + ">" + to + "</color>", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(change.rectTransform, 48f, 35f, 300f, 20f);
            UiKit.UiButton buy = UiKit.Button(row, null, price, Theme.F15, ButtonKind.Buy, null);
            UiKit.Place(buy.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-UiKit.Sheet.Bleed, 0f), new Vector2(132f, Theme.ControlH));
            buy.SetInteractable(affordable);
            if (!affordable)
            {
                // An amber price needs no words; one out of reach says what is missing, beside the sheet like the row's.
                buy.Tip(name).SetStatus(UiKit.Ic("coin"), shortBy + " 더 필요", Theme.Amber).Outside(sheet).Against(row);
            }
            if (index == 0)
            {
                probeRow = row;
                probeBuy0 = buy.Rt;
            }
            else if (index == 2)
            {
                // The first price out of reach: the recorder jumps onto it from an affordable one.
                probeBuy1 = buy.Rt;
            }
            UiKit.DividerBottom(row, 0f);
        }
    }
}
