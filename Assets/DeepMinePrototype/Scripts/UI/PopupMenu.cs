using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The one drop-down of the game (more menu, speed, sort, team, row actions). Its rows are pooled; a full-screen
    /// blocker closes it on an outside click and keeps that click from reaching the world. It grows out of the corner
    /// nearest to its anchor (fade + scale 0.96 to 1, 110 ms) and fades away in 80 ms; IsOpen and the blocker follow
    /// the logical state at once, so input never waits for the animation.
    /// </summary>
    public sealed class PopupMenu
    {
        private const float RowHeight = 40f;
        private const float Inset = 8f;
        private RectTransform layer;
        private Image blocker;
        private RectTransform panel;
        private CanvasGroup group;
        private RectTransform list;
        private readonly List<UiKit.UiButton> rows = new List<UiKit.UiButton>();
        private readonly List<Image> ticks = new List<Image>();
        private readonly List<Image> keycaps = new List<Image>();
        private readonly List<Text> keycapTexts = new List<Text>();
        private readonly List<Action> actions = new List<Action>();
        private readonly List<Text> notes = new List<Text>();
        private readonly List<Image> rules = new List<Image>();
        private int used;
        private int notesUsed;
        private int rulesUsed;
        private float height;
        private bool iconColumn;
        private bool open;
        private Action hide;

        public bool IsOpen
        {
            get { return open; }
        }

        /// <summary>The open menu's panel (null while closed): what the speech bubbles keep clear of.</summary>
        public RectTransform PanelRect
        {
            get { return open ? panel : null; }
        }

        /// <summary>The button the open menu hangs on (its owner keeps it lit while the menu is up); null for none.</summary>
        public UiKit.UiButton Owner;
        /// <summary>Called when the menu opens or closes (assigned once by the HUD: it lights and unlights the owner).</summary>
        public Action Changed;

        public void Init(RectTransform menuLayer)
        {
            layer = menuLayer;
            hide = Hide;
            // Own canvas: opening and closing re-batch the menu, not the HUD under it.
            if (layer.GetComponent<Canvas>() == null)
            {
                UiKit.OwnCanvas(layer, true);
            }
            blocker = UiKit.Flat("MenuBlocker", layer, Theme.Clear);
            UiKit.Stretch(blocker.rectTransform, 0, 0, 0, 0);
            Button b = blocker.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            Navigation nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            b.onClick.AddListener(Close);
            panel = UiKit.Rect("Menu", blocker.transform);
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.zero;
            group = panel.gameObject.AddComponent<CanvasGroup>();
            UiKit.Shadow(panel);
            // The raised layer of tooltips (S1): a menu opened over a sheet reads as lying on it, not cut out of it.
            Image bg = UiKit.Panel("Bg", panel, Theme.Elevated);
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(panel, 12);
            list = UiKit.Rect("List", panel);
            UiKit.Stretch(list, Inset, Inset, Inset, Inset);
            blocker.gameObject.SetActive(false);
        }

        /// <summary>Starts a menu whose rows all leave room for an icon, so rows without one still line up.</summary>
        public void BeginWithIcons()
        {
            Begin();
            iconColumn = true;
        }

        public void Begin()
        {
            iconColumn = false;
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Rt.gameObject.SetActive(false);
            }
            for (int i = 0; i < notes.Count; i++)
            {
                notes[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < rules.Count; i++)
            {
                rules[i].gameObject.SetActive(false);
            }
            used = 0;
            notesUsed = 0;
            rulesUsed = 0;
            height = 0f;
            actions.Clear();
        }

        public void Add(Sprite icon, string label, Action action, bool enabled, bool? selected, bool danger)
        {
            Add(icon, label, action, enabled, selected, danger, null);
        }

        /// <summary>
        /// One row: an optional glyph on the left (every row of a menu started with BeginWithIcons keeps that column),
        /// the words, and at the right end a tick when it is the current choice or the keycap of its shortcut.
        /// </summary>
        public void Add(Sprite icon, string label, Action action, bool enabled, bool? selected, bool danger, string key)
        {
            UiKit.UiButton row;
            if (used < rows.Count)
            {
                row = rows[used];
            }
            else
            {
                int index = rows.Count;
                row = UiKit.Button(list, null, "", Theme.F15, ButtonKind.Ghost, () => Invoke(index));
                row.Rt.gameObject.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                // Menu rows carry the 16 px tier (critique round 2, I1), drawn 1:1 in the middle of the 20 px column the
                // words are laid out after.
                row.Icon = UiKit.Icon(row.Rt, null, Theme.IconSmall, Color.white);
                row.Icon.transform.SetAsFirstSibling();
                UiKit.Size(row.Icon, Theme.IconInline, Theme.IconSmall);
                // The words take what is left, so whatever follows them stands at the row's right edge.
                UiKit.Flexible(row.Label);
                row.Label.alignment = TextAnchor.MiddleLeft;
                Image tick = UiKit.Icon(row.Rt, UiKit.Ic("check"), 16f, UiKit.ActionInk);
                UiKit.Size(tick, 16f, 16f);
                Image cap = UiKit.Keycap(row.Rt, "");
                UiKit.Size(cap, 20f, 20f);
                rows.Add(row);
                ticks.Add(tick);
                keycaps.Add(cap);
                keycapTexts.Add(cap.GetComponentInChildren<Text>());
            }
            actions.Add(action);
            row.Icon.sprite = UiKit.Tier(icon, Theme.IconSmall);
            row.Icon.gameObject.SetActive(icon != null || iconColumn);
            row.Icon.enabled = icon != null;
            row.Label.text = label;
            // A destructive entry is a menu row like the others until read: same shape, warning-coloured words.
            if (danger)
            {
                row.SetFg(Theme.Danger, Theme.Danger);
            }
            else
            {
                row.ClearFg();
            }
            // Null clears any selection role left by a previous use of the row.
            row.SetSelection(selected,true);
            ticks[used].gameObject.SetActive(selected == true);
            ticks[used].canvasRenderer.SetColor(enabled && action != null ? UiKit.ActionInk : UiKit.MutedInk);
            bool hasKey = !string.IsNullOrEmpty(key) && selected != true;
            keycaps[used].gameObject.SetActive(hasKey);
            if (hasKey)
            {
                keycapTexts[used].text = key;
                UiKit.Size(keycaps[used], UiKit.KeycapWidth(keycapTexts[used]), 20f);
            }
            row.SetInteractable(enabled && action != null);
            UiKit.TopStrip(row.Rt, 0, 0, height, RowHeight);
            row.Rt.gameObject.SetActive(true);
            row.Apply();
            height += RowHeight;
            used++;
        }

        public void Add(string label, Action action)
        {
            Add(null, label, action, true, null, false);
        }

        /// <summary>Non-interactive line: a group title or a short explanation.</summary>
        public void AddNote(string text)
        {
            Text t;
            if (notesUsed < notes.Count)
            {
                t = notes[notesUsed];
            }
            else
            {
                t = UiKit.Label(list, "", Theme.F13, Theme.Mid, TextAnchor.MiddleLeft);
                notes.Add(t);
            }
            notesUsed++;
            t.text = text;
            float h = text.Length > 30 ? 44f : 28f;
            UiKit.TopStrip(t.rectTransform, 12, 12, height, h);
            t.gameObject.SetActive(true);
            height += h;
        }

        /// <summary>A hairline with 4 px of air on both sides: what follows is of another kind (the one destructive row).</summary>
        public void AddRule()
        {
            Image line;
            if (rulesUsed < rules.Count)
            {
                line = rules[rulesUsed];
            }
            else
            {
                line = UiKit.Flat("Rule", list, Theme.Hairline);
                line.raycastTarget = false;
                rules.Add(line);
            }
            rulesUsed++;
            UiKit.TopStrip(line.rectTransform, 12, 12, height + 4f, 1f);
            line.gameObject.SetActive(true);
            height += 9f;
        }

        /// <summary>Row i of the menu shown now, for input checks; null when there is none.</summary>
        public RectTransform RowRect(int i)
        {
            return open && i >= 0 && i < used ? rows[i].Rt : null;
        }

        private void Invoke(int index)
        {
            Action a = index < actions.Count ? actions[index] : null;
            Close();
            if (a != null)
            {
                a();
            }
        }

        /// <summary>Opens the menu against an anchor: below it (or above), right edges aligned, kept inside the screen.</summary>
        public void Show(RectTransform anchor, float width, bool above)
        {
            Show(anchor, width, above, null);
        }

        public void Show(RectTransform anchor, float width, bool above, UiKit.UiButton owner)
        {
            Owner = owner;
            if (Changed != null)
            {
                Changed();
            }
            Vector2 min;
            Vector2 max;
            UiKit.CornersIn(anchor, layer, out min, out max);
            Rect area = layer.rect;
            float h = height + 2f * Inset;
            float x = max.x - area.xMin - width;
            float y = above ? max.y - area.yMin + Theme.Gap : min.y - area.yMin - Theme.Gap - h;
            x = Mathf.Clamp(x, Theme.Gap, Mathf.Max(Theme.Gap, area.width - width - Theme.Gap));
            y = Mathf.Clamp(y, Theme.Gap, Mathf.Max(Theme.Gap, area.height - h - Theme.Gap));
            // The pivot is the corner next to the anchor: the menu grows out of the button that opened it.
            panel.pivot = new Vector2(1f, above ? 0f : 1f);
            panel.sizeDelta = new Vector2(width, h);
            panel.anchoredPosition = new Vector2(x + width, above ? y : y + h);
            bool wasHidden = !blocker.gameObject.activeSelf;
            blocker.gameObject.SetActive(true);
            blocker.raycastTarget = true;
            group.blocksRaycasts = true;
            open = true;
            if (wasHidden)
            {
                group.alpha = 0f;
                panel.localScale = new Vector3(0.96f, 0.96f, 1f);
            }
            UiMotion.Alpha(group, 1f, Theme.MenuIn, Ease.OutCubic);
            UiMotion.Scale(panel, 1f, Theme.MenuIn, Ease.OutCubic);
        }

        public void Close()
        {
            if (!open)
            { return; }
            open = false;
            Owner = null;
            if (Changed != null)
            {
                Changed();
            }
            // The next click already belongs to whatever is under the menu.
            blocker.raycastTarget = false;
            group.blocksRaycasts = false;
            // The control under the pointer waits its full delay before its tooltip (critique round 2, M9).
            UiTooltip.Cool();
            if (!blocker.gameObject.activeInHierarchy)
            {
                UiMotion.Alpha(group, 0f, 0f);
                Hide();
                return;
            }
            // Fast at first: with a slow start the menu stood at 75 % and 60 % and then popped (critique round 2, M6).
            UiMotion.Alpha(group, 0f, Theme.MenuOut, Ease.OutCubic, 0f, hide);
            UiMotion.Scale(panel, 0.97f, Theme.MenuOut, Ease.OutCubic);
        }

        private void Hide()
        {
            if (open || blocker == null)
            { return; }
            blocker.gameObject.SetActive(false);
        }
    }
}
