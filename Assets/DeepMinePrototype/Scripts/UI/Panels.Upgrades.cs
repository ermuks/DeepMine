using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Upgrades: four tabs (a segmented control with a sliding fill), each a list of 64 px rows. A row says what the
    /// upgrade is, where it stands and what the next step changes; its one button is the price. Affordable: Amber.
    /// Not yet: a quiet button with a line showing how far the money has come. Bought out: a tick. The long
    /// description is the row's tooltip, shown beside the sheet. Buying changes that row only; nothing is rebuilt.
    /// The data's fifth category, "Economy", holds one upgrade: it is the first row of "My miner" until there are
    /// enough of them to deserve a tab. The lists lie in one well under the tabs; the sheet is as tall as the tab shown
    /// (critique round 3, D1: no empty well under a short tab) and eases to the next tab's height in place. A purchase
    /// holds a tick at the button's left end for 450 ms from the click, during which a second click on it does nothing
    /// (A4: a normal double click bought two levels); then the next price rises in. The level pops 1 -> 1.2 -> 1 in
    /// Positive and the row is tinted green, held 100 ms and fading over 400 ms.
    /// What a row is allowed to look like comes from UpgradeRowLogic.Read, which asks UpgradeService.CanBuy: an Amber
    /// price is always one a click buys (RV-1). Rows of one group stand together, 12 px from the next group (WP6u
    /// variant B: room, no headings). The crew tab opens with the crew ladder once hiring is bought (Panels.Ladder).
    /// </summary>
    public sealed partial class PanelManager
    {
        private static readonly string[] UpgradeCats = { "Player", "Tools", "Crew", "Facilities" };
        private static readonly string[] UpgradeCatIcons = { "miner", "pickaxe", "crew", "facility" };
        private const string FoldedCategory = "Economy";
        private static readonly Color FocusFill = new Color(168f / 255f, 204f / 255f, 1f, 40f / 255f);
        private const float EquipBlockHeight = 100f;
        private const float TabsHeight = 48f;
        private const float ListTop = TabsHeight + Theme.S12;
        /// <summary>The row of a purchase, tinted (A4): held 100 ms, then fading over 400 ms.</summary>
        private static readonly Color BoughtFill = new Color(0x34 / 255f, 0x57 / 255f, 0x4F / 255f, 1f);
        private const float BoughtHold = 0.1f;
        private const float BoughtFade = 0.4f;
        /// <summary>The level of a purchase pops 1 -> 1.2 -> 1 in Positive over 200 ms (A4).</summary>
        private const float LevelPop = 1.2f;
        private const float LevelPopHalf = 0.1f;

        private sealed class UpgradeRow
        {
            public UpgradeDef Def;
            public bool Unlock;
            /// <summary>Place in its list without the tool switch above it (the rows move down by its height when it shows).</summary>
            public float BaseY;
            public float Y;
            public RectTransform Rt;
            public RectTransform IconRt;
            public Text Title;
            /// <summary>"3/9" after the name: its own text, so a purchase can pop it.</summary>
            public Text LevelText;
            /// <summary>Where the level starts: 8 px after the name.</summary>
            public float LevelX;
            public Action PopBack;
            public Action PopDone;
            public Text Change;
            public UiKit.BuyButton Buy;
            public int Level = -1;
            public int State = -1;
            public long Cost = -1;
            /// <summary>What the row last showed: texts are written only when a new reading differs from it.</summary>
            public UpgradeRowView View;
            public bool Shown;
            /// <summary>crew.power only: the ore its numbers are about, 20 px before them.</summary>
            public Image Ore;
            public byte OreShown;
            public float TextX;
            public float TextRight;
            public string PriceText;
            public System.Numerics.BigInteger ShortShown = -1;
        }

        private sealed class UpgradeList
        {
            public UiKit.Scroller Scroller;
            public CanvasGroup Group;
            public Action Hide;
            public readonly List<UpgradeRow> Rows = new List<UpgradeRow>();
            public RectTransform Equip;
            /// <summary>Crew tab: the ladder above the rows (shown once hiring is unlocked).</summary>
            public RectTransform Ladder;
            /// <summary>Bottom of the last row from the first row's top: rows and the gaps between groups.</summary>
            public float RowsHeight;
        }

        private string upgradeTab = "Player";
        private UiKit.Segmented upgradeTabs;
        private RectTransform upgradeArea;
        private UiKit.BodyWell upgradeWell;
        private readonly UpgradeList[] upgradeLists = new UpgradeList[UpgradeCats.Length];
        private int shownUpgradeTab = -1;
        private Image focusLit;
        private Image boughtLit;
        private UpgradeRow boughtRow;
        private UpgradeRow confirmRow;
        private bool equipVisible;
        private UiKit.Segmented equipSwitch;
        private ToolDef[] equipTools;
        private string equipShown;
        private int equipOwnedShown = -1;

        /// <summary>The category the upgrade sheet shows when it is opened next (or now, if it is open).</summary>
        public string UpgradeTab
        {
            get { return upgradeTab; }
            set
            {
                upgradeTab = TabOf(value);
                if (open == PanelId.Upgrades)
                {
                    ShowUpgradeTab(false);
                    UpgradeTabResized();
                }
            }
        }

        /// <summary>Another tab is up: the sheet takes its height in place (D1), growing from when the new list comes in.</summary>
        private void UpgradeTabResized()
        {
            views[(int)PanelId.Upgrades].Height = UpgradesHeight();
            ContentResized(PanelId.Upgrades, UiKit.Sheet.ResizeTime, BodyInDelay);
        }

        /// <summary>The tab a category of the data is shown under.</summary>
        private static string TabOf(string category)
        {
            return category == FoldedCategory ? UpgradeCats[0] : category;
        }

        /// <summary>
        /// Opens Upgrades on a category with one row scrolled into view and lit for 1.2 s: where a locked button of the
        /// HUD (instant return, auto sell) or of a sheet (a tool not owned, a build tile) leads.
        /// </summary>
        public void FocusUpgrade(string category, string id)
        {
            // The player's way to an upgrade is the web; the list stays for the probes that ask for it by name.
            if (open != PanelId.Upgrades)
            {
                FocusWebNode(id);
                return;
            }
            upgradeTab = TabOf(category);
            if (open == PanelId.Upgrades)
            {
                ShowUpgradeTab(true);
                UpgradeTabResized();
            }
            else
            {
                Show(PanelId.Upgrades);
            }
            if (open != PanelId.Upgrades)
            { return; }
            UpgradeList list = upgradeLists[shownUpgradeTab];
            for (int i = 0; i < list.Rows.Count; i++)
            {
                UpgradeRow r = list.Rows[i];
                if (r.Def.id != id)
                { continue; }
                list.Scroller.Centre(r.Y, RowHeight);
                // Lit under its content, fading after a moment.
                focusLit.gameObject.SetActive(true);
                focusLit.transform.SetParent(r.Rt, false);
                focusLit.transform.SetSiblingIndex(1);
                UiKit.Stretch(focusLit.rectTransform, 0, 1, 0, 0);
                focusLit.canvasRenderer.SetColor(FocusFill);
                UiMotion.Tint(focusLit.canvasRenderer, Theme.Alpha(FocusFill, 0f), 0.4f, Ease.InCubic, 0.8f);
                return;
            }
        }

        /// <summary>For screenshots: holds up the tooltip of a row's price button (what a price that cannot be paid yet says).</summary>
        public void FlashBuyTip(int row, float seconds)
        {
            UpgradeList list = shownUpgradeTab >= 0 ? upgradeLists[shownUpgradeTab] : null;
            UiTooltip.Flash(list != null && row >= 0 && row < list.Rows.Count ? list.Rows[row].Buy.Tip : null, seconds);
        }

        /// <summary>For screenshots: holds up a row's own tooltip (what the upgrade does), which sits beside the sheet.</summary>
        public void FlashRowTip(int row, float seconds)
        {
            UpgradeList list = shownUpgradeTab >= 0 ? upgradeLists[shownUpgradeTab] : null;
            UiTooltip.Flash(list != null && row >= 0 && row < list.Rows.Count ? list.Rows[row].Rt.GetComponent<UiTip>() : null, seconds);
        }

        private RectTransform FirstBuyButton()
        {
            UpgradeList list = shownUpgradeTab >= 0 ? upgradeLists[shownUpgradeTab] : null;
            return list != null && list.Rows.Count > 0 ? list.Rows[0].Buy.Button.Rt : null;
        }

        private static string UpgradeIcon(string id)
        {
            switch (id)
            {
                case "player.range":
                case "crew.range":
                    return "dig_range";
                case "player.backpack":
                case "crew.backpack":
                    return "backpack";
                case "player.power":
                case "crew.power":
                    return "dig_power";
                case "player.mineRate":
                case "crew.mineRate":
                    return "dig_speed";
                case "player.moveSpeed":
                case "crew.moveSpeed":
                    return "boot";
                case "player.maxStamina":
                    return "dig_power";
                case "player.staminaRegen":
                case "crew.staminaRegen":
                    return "stamina_regen";
                case "player.autoReturn":
                    return "auto_sell";
                case "player.recall":
                    return "recall";
                case "economy.sell":
                    return "sell";
                case "crew.recruit":
                    return "recruit";
                case "crew.resumeRate":
                    return "clock";
                case "crew.talent":
                    return "talent";
                case "lift.unlock":
                    return "lift";
                case "lift.speed":
                    return "lift_speed";
                case "lift.length":
                    return "length";
                case "lift.capacity":
                    return "capacity";
                case "build.outpost":
                    return "outpost";
                default:
                    return "upgrade";
            }
        }

        private static string ToolIcon(string id)
        {
            switch (id)
            {
                default:
                    return "pickaxe";
            }
        }

        private string FormatValue(UpgradeDef d, float v)
        {
            switch (d.unit)
            {
                case "range":
                {
                    ToolDef tool = w.Defs.GetTool(d.id.StartsWith("crew", StringComparison.Ordinal) ? w.CrewToolId : w.PlayerToolId);
                    int s = MiningTargeting.ToolSize(tool, (int)v);
                    MiningShapeType shape = MiningTargeting.ShapeOf(tool);
                    return shape == MiningShapeType.Square ? s + "×" + s + " cm" : (shape == MiningShapeType.Circle ? "r " + s + " cm" : s + " cm");
                }
                case "grams":
                    return UiFmt.Mass((long)v);
                case "tier":
                    // A plain number: the same scale as the ground's hardness ("경도 3"), and no "T" (that is a team).
                    return ((int)v).ToString(CultureInfo.InvariantCulture);
                case "rate":
                    return Num(v, "0.##") + loc.T("unit.per_sec");
                case "speed":
                    if (d.id == "player.moveSpeed") v *= w.MovementSpeedFactor;
                    return Num(v * 3.6f, "0.0") + " km/h";
                case "persec":
                    return Num(v, "0.#") + loc.T("unit.per_sec");
                case "permille":
                    // "×1 → ×1.1", not "×1.00 → ×1.10" (S10).
                    return "×" + Num(v / 1000f, "0.##");
                case "hard":
                    // An efficiency on what the crew mines now (permille), never the power number itself (WP6u 11.2).
                    return UpgradeRowLogic.Speed((int)v);
                case "unlock":
                    return loc.T(v > 0 ? "up.unlocked" : "up.locked");
                case "interval":
                    return Num(w.Defs.Recruitment.baseIntervalSeconds * v, "0") + loc.T("unit.sec");
                case "meters":
                    return UiFmt.Length(v);
                default:
                    return Num(v, "0.##");
            }
        }

        private void BuildUpgrades(View v)
        {
            float inner = v.Width - 2f * UiKit.Sheet.Pad;
            // The tab track shares the well's edges, 16 px from the frame (D3); the labels are centred in their tabs.
            float tabWidth = Mathf.Floor((inner - 8f) / UpgradeCats.Length);
            upgradeTabs = UiKit.MakeTrackSegmented(v.Root, UpgradeCats.Length, tabWidth, 40f, PickUpgradeTab);
            UiKit.TopLeft((RectTransform)upgradeTabs.Rt.parent, 0f, 0f, UpgradeCats.Length * tabWidth + 8f, TabsHeight);
            for (int i = 0; i < UpgradeCats.Length; i++)
            {
                upgradeTabs.SetItem(i, UiKit.Ic(UpgradeCatIcons[i]), loc.T("cat." + UpgradeCats[i]), Theme.IconSmall);
                UiKit.Lift(upgradeTabs.Items[i].Label);
            }
            upgradeWell = UiKit.MakeBodyWell(v.Root, 0f, ListTop, 0f, 0f);
            v.Wells.Add(upgradeWell);
            upgradeArea = UiKit.Rect("Lists", v.Root);
            UiKit.Stretch(upgradeArea, 0, 0, 0, ListTop);
            focusLit = UiKit.Control("Focus", v.Root, Color.white);
            focusLit.raycastTarget = false;
            focusLit.gameObject.SetActive(false);
            boughtLit = UiKit.Control("Bought", v.Root, Color.white);
            boughtLit.raycastTarget = false;
            boughtLit.gameObject.SetActive(false);
        }

        /// <summary>Rows of a tab: the upgrades of its category ("My miner" also holds the folded one).</summary>
        private int RowsIn(int index)
        {
            UpgradeDef[] defs = w.Defs.Upgrades;
            int n = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                string c = defs[i].category;
                if (c == UpgradeCats[index] || (index == 0 && c == FoldedCategory))
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>The tool switch is a choice between owned tools: shown only once there are two to choose from (S5).</summary>
        private bool EquipWanted()
        {
            ToolDef[] tools = w.Defs.Tools;
            int owned = 0;
            for (int i = 0; i < tools.Length; i++)
            {
                if (w.IsToolOwned(tools[i].id))
                {
                    owned++;
                }
            }
            return owned >= 2;
        }

        /// <summary>The body of the Upgrades sheet: tabs and the list of the tab that is up (D1: each tab its own height).</summary>
        private float UpgradesHeight()
        {
            int index = Mathf.Max(0, Array.IndexOf(UpgradeCats, upgradeTab));
            float gaps = UpgradeRowLogic.GapsIn(w.Defs.Upgrades, UpgradeCats[index], index == 0 ? FoldedCategory : null) * UpgradeRowLogic.GroupGap;
            float block = UpgradeCats[index] == "Tools" && EquipWanted() ? EquipBlockHeight : (UpgradeCats[index] == LadderCategory && LadderWanted() ? LadderHeight : 0f);
            return ListTop + RowsIn(index) * RowHeight + gaps + block;
        }

        private void PickUpgradeTab(int index)
        {
            if (index == shownUpgradeTab)
            { return; }
            upgradeTab = UpgradeCats[index];
            ShowUpgradeTab(true);
            UpgradeTabResized();
        }

        /// <summary>
        /// Shows the list of the current category while the fill slides across. The one that was up fades out over 90 ms,
        /// fast at first, and the new one comes from 35 ms (when the old is at 30 %), in over 90 ms: never an empty well (M7).
        /// </summary>
        private void ShowUpgradeTab(bool animate)
        {
            int index = Array.IndexOf(UpgradeCats, upgradeTab);
            if (index < 0)
            {
                index = 0;
                upgradeTab = UpgradeCats[0];
            }
            upgradeTabs.Select(index, !animate);
            if (index != shownUpgradeTab)
            {
                int previous = shownUpgradeTab;
                shownUpgradeTab = index;
                if (upgradeLists[index] == null)
                {
                    upgradeLists[index] = BuildUpgradeList(index);
                }
                for (int i = 0; i < upgradeLists.Length; i++)
                {
                    UpgradeList o = upgradeLists[i];
                    if (o == null || i == index || !o.Scroller.Root.gameObject.activeSelf)
                    { continue; }
                    o.Group.blocksRaycasts = false;
                    if (animate && i == previous)
                    {
                        // Pinned at the size it had: the sheet eases to the next tab's height under it, and its rows are
                        // cut by the sheet's edge, not by its own list shrinking at once.
                        RectTransform old = o.Scroller.Root;
                        UiKit.Place(old, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, old.rect.size);
                        UiMotion.Alpha(o.Group, 0f, BodyOut, Ease.OutCubic, 0f, o.Hide);
                    }
                    else
                    {
                        UiMotion.Alpha(o.Group, 0f, 0f);
                        o.Scroller.Root.gameObject.SetActive(false);
                    }
                }
                UpgradeList list = upgradeLists[index];
                bool wasActive = list.Scroller.Root.gameObject.activeSelf;
                UiKit.Stretch(list.Scroller.Root, 0, 0, 0, 0);
                list.Scroller.Root.gameObject.SetActive(true);
                list.Scroller.Root.SetAsLastSibling();
                list.Group.blocksRaycasts = true;
                if (!animate)
                {
                    UiMotion.Alpha(list.Group, 1f, 0f);
                }
                else
                {
                    if (!wasActive)
                    {
                        list.Group.alpha = 0f;
                    }
                    UiMotion.Alpha(list.Group, 1f, Theme.BodyFade, Ease.OutCubic, previous >= 0 ? BodyInDelay : 0f);
                }
            }
            RefreshUpgrades();
        }

        private UpgradeList BuildUpgradeList(int index)
        {
            UpgradeList list = new UpgradeList();
            list.Scroller = UiKit.MakeScroller(upgradeArea, RowHeight);
            UiKit.Stretch(list.Scroller.Root, 0, 0, 0, 0);
            list.Group = list.Scroller.Root.gameObject.AddComponent<CanvasGroup>();
            list.Group.alpha = 0f;
            list.Hide = () =>
            {
                if (upgradeLists[shownUpgradeTab] != list)
                {
                    list.Scroller.Root.gameObject.SetActive(false);
                }
            };
            string category = UpgradeCats[index];
            if (category == "Tools")
            {
                list.Equip = BuildEquipBlock(list.Scroller.Content);
            }
            else if (category == LadderCategory)
            {
                list.Ladder = BuildLadder(list.Scroller.Content);
            }
            UpgradeDef[] defs = w.Defs.Upgrades;
            int total = RowsIn(index);
            float y = 0f;
            UpgradeDef previous = null;
            // "My miner" opens with what the folded category holds (what a sale pays), then its own rows.
            for (int pass = index == 0 ? 0 : 1; pass < 2; pass++)
            {
                string wanted = pass == 0 ? FoldedCategory : category;
                for (int i = 0; i < defs.Length; i++)
                {
                    if (defs[i].category != wanted)
                    { continue; }
                    if (UpgradeRowLogic.GapBefore(previous, defs[i]))
                    {
                        // Another group of the data: room, no heading (every row has its glyph and its name already).
                        y += UpgradeRowLogic.GroupGap;
                    }
                    previous = defs[i];
                    // The last row has no rule under it: the well's edge ends the list.
                    list.Rows.Add(BuildUpgradeRow(list.Scroller.Content, defs[i], y, list.Rows.Count < total - 1));
                    y += RowHeight;
                }
            }
            list.RowsHeight = y;
            PlaceUpgradeRows(list);
            return list;
        }

        /// <summary>Rows at their places under the tool switch when it shows, at the top of the well when it does not.</summary>
        private void PlaceUpgradeRows(UpgradeList list)
        {
            bool equip = list.Equip != null && equipVisible;
            if (list.Equip != null && list.Equip.gameObject.activeSelf != equip)
            {
                list.Equip.gameObject.SetActive(equip);
            }
            bool ladder = list.Ladder != null && ladderVisible;
            if (list.Ladder != null && list.Ladder.gameObject.activeSelf != ladder)
            {
                list.Ladder.gameObject.SetActive(ladder);
            }
            float top = equip ? EquipBlockHeight : (ladder ? LadderHeight : 0f);
            for (int i = 0; i < list.Rows.Count; i++)
            {
                UpgradeRow r = list.Rows[i];
                r.Y = r.BaseY + top;
                UiKit.TopStrip(r.Rt, 0, 0, r.Y, RowHeight);
            }
            list.Scroller.SetContentHeight(top + list.RowsHeight);
        }

        /// <summary>Which owned tool my miner holds: a choice, not a purchase. A tool not owned yet is locked and points at its row.</summary>
        private RectTransform BuildEquipBlock(RectTransform content)
        {
            equipTools = w.Defs.Tools;
            RectTransform block = UiKit.Rect("Equip", content);
            UiKit.TopStrip(block, 0, 0, 0, EquipBlockHeight);
            Text caption = UiKit.Caption(block, loc.T("tool.equip"), TextAnchor.MiddleLeft);
            UiKit.TopLeft(caption.rectTransform, In, Theme.S8, 300f, 20f);
            // Inside the well, so its track keeps 8 px from the well's edges (rows bleed that far).
            float inner = views[(int)PanelId.Upgrades].Width - 2f * UiKit.Sheet.Pad;
            float itemWidth = Mathf.Floor((inner - 2f * In - 8f) / equipTools.Length);
            equipSwitch = UiKit.MakeTrackSegmented(block, equipTools.Length, itemWidth, 40f, PickEquip);
            UiKit.TopLeft((RectTransform)equipSwitch.Rt.parent, In, 32f, equipTools.Length * itemWidth + 8f, 48f);
            for (int i = 0; i < equipTools.Length; i++)
            {
                string id = equipTools[i].id;
                UiKit.UiButton item = equipSwitch.Items[i];
                equipSwitch.SetItem(i, UiKit.Ic(ToolIcon(id)), loc.T("tool.short." + id), Theme.IconSmall);
                UiKit.Lift(item.Label);
                Outside(item.Tip(loc.T(equipTools[i].nameKey), null, loc.T("tool.equip_tip")));
                item.LockedClick = () => FocusUpgrade("Tools", "tool." + id);
            }
            Image line = UiKit.Flat("Divider", block, Theme.Hairline);
            line.raycastTarget = false;
            UiKit.TopStrip(line.rectTransform, In, In, EquipBlockHeight - 5f, 1f);
            equipVisible = EquipWanted();
            return block;
        }

        private void PickEquip(int index)
        {
            if (w.EquipPlayerTool(equipTools[index].id))
            {
                RefreshEquip();
            }
        }

        private void RefreshEquip()
        {
            if (equipSwitch == null)
            { return; }
            int owned = 0;
            int count = 0;
            int equipped = -1;
            for (int i = 0; i < equipTools.Length; i++)
            {
                if (w.IsToolOwned(equipTools[i].id))
                {
                    owned |= 1 << i;
                    count++;
                }
                if (equipTools[i].id == w.PlayerToolId)
                {
                    equipped = i;
                }
            }
            if (owned != equipOwnedShown)
            {
                equipOwnedShown = owned;
                for (int i = 0; i < equipTools.Length; i++)
                {
                    bool has = (owned & (1 << i)) != 0;
                    UiKit.UiButton item = equipSwitch.Items[i];
                    // A tool not owned shows a lock where its glyph would be (a badge on the glyph ran into the name).
                    item.SetIcon(UiKit.Ic(has ? ToolIcon(equipTools[i].id) : "lock"));
                    item.SetInteractable(has);
                    item.Rt.GetComponent<UiTip>().SetLocked(has ? null : loc.T("tool.equip_locked"));
                }
                if ((count >= 2) != equipVisible)
                {
                    // The second tool was bought: the switch comes in above the rows, and the sheet grows if this tab is now the tallest.
                    equipVisible = count >= 2;
                    PlaceUpgradeRows(upgradeLists[Array.IndexOf(UpgradeCats, "Tools")]);
                    UpgradeTabResized();
                }
            }
            if (w.PlayerToolId != equipShown)
            {
                equipShown = w.PlayerToolId;
                equipSwitch.Select(equipped);
            }
        }

        private UpgradeRow BuildUpgradeRow(RectTransform content, UpgradeDef d, float y, bool divider)
        {
            UpgradeRow r = new UpgradeRow();
            r.Def = d;
            r.Unlock = d.unit == "unlock";
            r.BaseY = y;
            r.Y = y;
            r.Rt = UiKit.ListRow(content, y, RowHeight, divider);
            Outside(UiTip.Set(r.Rt.gameObject, loc.T(d.nameKey), null, loc.T(d.descKey)));
            // The 24 px tier in the row's 28 px icon column, which starts on the content inset (S3).
            Image icon = UiKit.Icon(r.Rt, UiKit.Ic(UpgradeIcon(d.id)), Theme.IconRail, Theme.Bone);
            r.IconRt = icon.rectTransform;
            // Pivot in the middle: the glyph swells about its centre when the upgrade is bought.
            UiKit.Place(r.IconRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(In + Theme.IconRow * 0.5f, -RowHeight * 0.5f), new Vector2(Theme.IconRail, Theme.IconRail));
            float textX = In + Theme.IconRow + Theme.S12;
            float textRight = In + UiKit.BuyButton.Width + Theme.S12;
            r.TextX = textX;
            r.TextRight = textRight;
            r.Title = UiKit.Bold(r.Rt, loc.T(d.nameKey), Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            r.Title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(r.Title.rectTransform, textX, textRight, 8f, 26f);
            if (!r.Unlock)
            {
                // The level beside the name, in a rect of its own centred on its digits: a purchase pops it about its middle.
                r.LevelText = UiKit.Bold(r.Rt, "", Theme.F13, Theme.Mid, TextAnchor.MiddleCenter);
                r.LevelText.horizontalOverflow = HorizontalWrapMode.Overflow;
                r.LevelX = textX + Mathf.Ceil(r.Title.preferredWidth) + Theme.S8;
                // 2 px under the name's middle: the 13 px digits then stand on the name's baseline.
                UiKit.Place(r.LevelText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(r.LevelX, -(8f + 13f + 2f)), new Vector2(40f, 20f));
                RectTransform levelRt = r.LevelText.rectTransform;
                Text level = r.LevelText;
                r.PopDone = () => level.color = Theme.Mid;
                r.PopBack = () => UiMotion.Scale(levelRt, 1f, LevelPopHalf, Ease.InOutCubic, 0f, r.PopDone);
            }
            r.Change = UiKit.Line(r.Rt, "", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopStrip(r.Change.rectTransform, textX, textRight, 34f, 22f);
            r.Buy = UiKit.MakeBuyButton(r.Rt, In, UiKit.BuyButton.Width, () => BuyUpgrade(r));
            r.Buy.Tip.Provider = this;
            // Level with the row, like the row's own: a price that cannot be paid is explained beside the sheet.
            Outside(r.Buy.Tip).Against(r.Rt);
            return r;
        }

        /// <summary>
        /// No message on a purchase: the row itself changes (level, values) in this same frame, its button shows a tick
        /// for 180 ms and the next price rises in after it (M12). A click during the tick does nothing: a double click
        /// never buys the next level at nine times the price.
        /// </summary>
        private void BuyUpgrade(UpgradeRow r)
        {
            if (r.Buy.Confirming)
            { return; }
            if (!w.Upgrades.TryBuy(r.Def.id))
            {
                MineAudio.Cue("reject");
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            if (confirmRow != null && confirmRow != r)
            {
                EndPurchase();
            }
            confirmRow = r;
            r.Buy.Confirm();
            boughtRow = r;
            RefreshUpgrades();
            boughtRow = null;
            // The row is tinted green under its content: held 100 ms, then fading over 400 ms.
            boughtLit.gameObject.SetActive(true);
            boughtLit.transform.SetParent(r.Rt, false);
            boughtLit.transform.SetSiblingIndex(1);
            UiKit.Stretch(boughtLit.rectTransform, 0, 1, 0, 0);
            boughtLit.canvasRenderer.SetColor(BoughtFill);
            UiMotion.Tint(boughtLit.canvasRenderer, Theme.Alpha(BoughtFill, 0f), BoughtFade, Ease.OutCubic, BoughtHold);
            if (r.LevelText != null)
            {
                // The new level pops in Positive (its colour goes back to Mid when the pop is over).
                r.LevelText.color = Theme.Positive;
                UiMotion.Scale(r.LevelText.rectTransform, LevelPop, LevelPopHalf, Ease.OutCubic, 0f, r.PopBack);
            }
        }

        /// <summary>The tick of a purchase has stood its 450 ms: the button takes the row's state now, its price rising in.</summary>
        private void EndPurchase()
        {
            UpgradeRow r = confirmRow;
            confirmRow = null;
            r.Buy.EndConfirm();
            ApplyRowButton(r);
            r.Buy.RiseIn();
        }

        /// <summary>Ten times a second while the sheet is open: numbers are compared, a text is written only for a row that changed.</summary>
        private void RefreshUpgrades()
        {
            if (shownUpgradeTab < 0)
            { return; }
            UpgradeList list = upgradeLists[shownUpgradeTab];
            for (int i = 0; i < list.Rows.Count; i++)
            {
                RefreshUpgradeRow(list.Rows[i]);
            }
            if (UpgradeCats[shownUpgradeTab] == "Tools")
            {
                RefreshEquip();
            }
            else if (list.Ladder != null)
            {
                RefreshLadder(list);
            }
        }

        private void RefreshUpgradeRow(UpgradeRow r)
        {
            UpgradeDef d = r.Def;
            UpgradeRowView v = UpgradeRowLogic.Read(w, d);
            if (!r.Shown || !v.Same(r.View))
            {
                bool bought = ReferenceEquals(r, boughtRow) && v.Level > r.Level;
                r.Shown = true;
                r.View = v;
                r.Level = v.Level;
                r.State = v.State;
                r.Cost = v.Cost;
                upgradeRowWrites++;
                bool maxed = v.State == UpgradeRowView.Done;
                if (r.LevelText != null)
                {
                    // Over the last level sold, never under the level owned ("9/9" for a save above a sale cap).
                    r.LevelText.text = UpgradeRowLogic.LevelChip(w.Upgrades, d);
                    float levelWidth = Mathf.Ceil(r.LevelText.preferredWidth);
                    RectTransform levelRt = r.LevelText.rectTransform;
                    levelRt.sizeDelta = new Vector2(levelWidth, 20f);
                    levelRt.anchoredPosition = new Vector2(r.LevelX + levelWidth * 0.5f, levelRt.anchoredPosition.y);
                }
                // Locked rows, one rule (H15): a 16 px Low lock in place of the glyph, the title in Low, and the
                // condition in Mid (Amber is for prices only, I4).
                r.Title.color = v.Locked ? Theme.Low : Theme.Bone;
                ShowRowLock(r, v.Locked);
                byte ore = 0;
                if (v.State == UpgradeRowView.Requires)
                {
                    // Locked behind another purchase: the row says which, in place of what it would change.
                    string needId;
                    int needLevel;
                    w.Upgrades.FirstUnmet(d, out needId, out needLevel);
                    UpgradeDef req = string.IsNullOrEmpty(needId) ? null : w.Defs.GetUpgrade(needId);
                    // The level matters as much as the skill: "after Backpack capacity Lv 13", the same words as the web's card.
                    string reqName = req != null ? loc.F("skill.need", loc.T(req.nameKey), needLevel.ToString(CultureInfo.InvariantCulture)) : needId;
                    r.Change.text = "<size=13>" + loc.F("up.after", reqName) + "</size>";
                }
                else if (v.State == UpgradeRowView.DepthLocked)
                {
                    // Locked behind depth: the row says how deep the mine must be. No ore: one not met yet is not shown.
                    r.Change.text = "<size=13>" + loc.F("up.tier_lock", UiFmt.Length(v.NeedDepthMeters)) + "</size>";
                }
                else if (UpgradeRowLogic.IsPowerRow(d) && w.HardRock != null)
                {
                    ore = v.Power.Material;
                    r.Change.text = PowerLine(v);
                }
                else if (r.Unlock)
                {
                    r.Change.text = UnlockLine(d);
                }
                else
                {
                    string now = FormatValue(d, w.Upgrades.Value(d.id));
                    r.Change.text = maxed ? now : now + "  <color=" + Theme.LowHex + ">→</color>  <color=" + (v.Locked ? Theme.MidHex : Theme.PositiveHex) + ">" + FormatValue(d, w.Upgrades.NextValue(d)) + "</color>";
                }
                ShowRowOre(r, ore);
                r.PriceText = maxed ? null : Price(v.Cost);
                // The button keeps its tick while a purchase is confirmed; it takes the new state when the tick goes.
                if (!r.Buy.Confirming)
                {
                    ApplyRowButton(r);
                }
                if (bought)
                {
                    // The purchase is seen where it was made: the glyph swells and settles.
                    r.IconRt.localScale = new Vector3(1.3f, 1.3f, 1f);
                    UiMotion.Scale(r.IconRt, 1f, 0.3f, Ease.OutBack);
                }
            }
            if (r.State == UpgradeRowView.Short && !r.Buy.Confirming)
            {
                // The line under the price follows the money; SetShort moves it only when it is a whole percent further.
                r.Buy.SetShort(r.PriceText, (float)((double)w.Wallet.BalanceCents / Math.Max(1L, r.Cost)));
            }
        }

        /// <summary>Rows written since the sheet was made (texts set, button state applied): 0 more while nothing changes.</summary>
        private int upgradeRowWrites;

        public int UpgradeRowWrites
        {
            get { return upgradeRowWrites; }
        }

        /// <summary>
        /// crew.power under its name: the crew's speed on what it mines now, and with the next level ("×0.5 → ×0.67").
        /// Level-locked: the level the ore beside it needs. Next to no gain: the same two numbers, both quiet.
        /// </summary>
        private string PowerLine(UpgradeRowView v)
        {
            if (v.State == UpgradeRowView.LevelLocked)
            { return "<size=13>" + loc.F("deploy.reason_lv", v.Power.NeedLevel) + "</size>"; }
            string now = UpgradeRowLogic.Speed(v.Power.SpeedNowPermille);
            if (v.State == UpgradeRowView.Done)
            { return now; }
            string next = UpgradeRowLogic.Speed(v.Power.SpeedNextPermille);
            return now + "  <color=" + Theme.LowHex + ">→</color>  <color=" + (v.Locked ? Theme.MidHex : Theme.PositiveHex) + ">" + next + "</color>";
        }

        /// <summary>The ore crew.power's numbers are about, 20 px before them (0: none, the text starts at the name's edge).</summary>
        private void ShowRowOre(UpgradeRow r, byte material)
        {
            if (material == r.OreShown)
            { return; }
            r.OreShown = material;
            Sprite sprite = material != 0 ? OreSprite(material) : null;
            if (sprite == null)
            {
                if (r.Ore != null)
                {
                    r.Ore.gameObject.SetActive(false);
                }
                UiKit.TopStrip(r.Change.rectTransform, r.TextX, r.TextRight, 34f, 22f);
                return;
            }
            if (r.Ore == null)
            {
                r.Ore = UiKit.Icon(r.Rt, sprite, Theme.IconInline, Color.white);
                UiKit.TopLeft(r.Ore.rectTransform, r.TextX, 35f, Theme.IconInline, Theme.IconInline);
            }
            r.Ore.sprite = sprite;
            r.Ore.gameObject.SetActive(true);
            UiKit.TopStrip(r.Change.rectTransform, r.TextX + Theme.IconInline + Theme.S4, r.TextRight, 34f, 22f);
        }

        /// <summary>
        /// What an unlock row says under its name. The facilities say where they are built and what that costs, which is
        /// not this price (A1: "승강기 건설 · 설치합니다" read as if the purchase built one).
        /// </summary>
        private string UnlockLine(UpgradeDef d)
        {
            BalanceData b = w.Defs.Balance;
            switch (d.id)
            {
                case "lift.unlock":
                    return loc.F("up.short.lift.unlock", Price(b.liftBaseCostCents), Price(b.liftCostPerMeterCents));
                case "build.outpost":
                    return loc.F("up.short.build.outpost", Price(b.outpostCostCents));
                default:
                    return loc.T("up.short." + d.id);
            }
        }

        /// <summary>The row's one button for its state: the price, the price out of reach, locked, or bought out.</summary>
        private void ApplyRowButton(UpgradeRow r)
        {
            string price = r.PriceText;
            switch (r.State)
            {
                case 0:
                    // The Amber price says everything: no tooltip of its own (the row's shows through).
                    r.Buy.SetBuy(price);
                    r.Buy.SetTip(null, null, null);
                    break;
                case 1:
                    r.ShortShown = -1;
                    r.Buy.SetShort(price, (float)((double)w.Wallet.BalanceCents / Math.Max(1L, r.Cost)));
                    r.Buy.SetTip(loc.T(r.Def.nameKey), UiKit.Ic("coin"), null);
                    break;
                case 2:
                    // The price in Low and no lock beside it: a lock next to a price reads "cannot afford".
                    r.Buy.SetLocked(price, false);
                    r.Buy.SetTip(null, null, null);
                    break;
                case UpgradeRowView.DepthLocked:
                    // A deeper tier: the price stays readable, the tooltip says the depth needed and how deep the mine is now.
                    r.Buy.SetLocked(price, false);
                    r.Buy.SetTip(loc.F("up.tier_lock_title", UiFmt.Length(r.View.NeedDepthMeters)), UiKit.Ic("lock"), loc.F("up.tier_lock_now", UiFmt.Length(w.Upgrades.DepthMeters)));
                    break;
                case UpgradeRowView.LevelLocked:
                case UpgradeRowView.Marginal:
                    // Not sold now (the row says why: a level, or two numbers that hardly differ): the price in Low,
                    // never Amber, and a click does nothing because there is nothing to buy (RV-1).
                    r.Buy.SetLocked(price, false);
                    r.Buy.SetTip(null, null, null);
                    break;
                default:
                    r.Buy.SetDone();
                    r.Buy.SetTip(null, null, null);
                    break;
            }
        }

        /// <summary>The row's glyph, or (locked) a 16 px Low lock drawn 1:1 in the middle of the glyph's column.</summary>
        private void ShowRowLock(UpgradeRow r, bool locked)
        {
            Image icon = r.IconRt.GetComponent<Image>();
            if (locked)
            {
                icon.sprite = UiKit.Ic("lock", Theme.IconSmall);
                icon.color = Theme.Low;
                r.IconRt.sizeDelta = new Vector2(Theme.IconSmall, Theme.IconSmall);
                return;
            }
            icon.sprite = UiKit.Ic(UpgradeIcon(r.Def.id), Theme.IconRail);
            icon.color = Theme.Bone;
            r.IconRt.sizeDelta = new Vector2(Theme.IconRail, Theme.IconRail);
        }

        /// <summary>Tooltip of a price that cannot be paid yet: how much is missing, written again only when that amount changed.</summary>
        private void FillUpgradeTip(UiTip tip)
        {
            if (shownUpgradeTab < 0)
            { return; }
            UpgradeList list = upgradeLists[shownUpgradeTab];
            for (int i = 0; i < list.Rows.Count; i++)
            {
                UpgradeRow r = list.Rows[i];
                if (!ReferenceEquals(r.Buy.Tip, tip) || r.State != 1)
                { continue; }
                System.Numerics.BigInteger missing = r.Cost - w.Wallet.BalanceCents;
                if (missing == r.ShortShown)
                { return; }
                r.ShortShown = missing;
                tip.Status = loc.F("up.need", UiFmt.Money(missing));
                return;
            }
        }
    }
}
