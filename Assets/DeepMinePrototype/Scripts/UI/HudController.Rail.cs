using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The rail: one vertical dock of icon buttons at the top right. Names and shortcuts are in the tooltips (to the
    /// left of the rail); badges carry the counts the old crew card showed; a feature that is not open yet is shown
    /// locked, and a click on it opens a small panel that says what unlocks it instead of an empty window.
    /// </summary>
    public sealed partial class HudController
    {
        private const int RailUpgrades = 0;
        private const int RailBuild = 1;
        private const int RailRecruit = 2;
        private const int RailCrew = 3;
        private const int RailMap = 4;
        private const int RailMore = 5;
        private const float RailButton = 48f;
        private const float RailPad = 4f;
        private const float RailGap = 4f;
        private const float RailMenuGap = 12f;
        private const float PopoverWidth = 300f;
        private const float PopoverPad = 16f;

        /// <summary>A new applicant: the badge pops (0 or 1 to 1.25 to 1, 240 ms), then pulses twice (280 ms each, 400 ms apart).</summary>

        private RectTransform railDock;
        private readonly UiKit.UiButton[] railButtons = new UiKit.UiButton[6];
        private readonly PanelId[] railPanels = { PanelId.Skills, PanelId.Build, PanelId.Recruit, PanelId.Crew, PanelId.Map, PanelId.None };
        private UiKit.Badge upgradeDot;
        private UiKit.Badge recruitBadge;
        private UiKit.Badge crewAlert;
        private UiTip recruitTip;
        private UiTip crewTip;
        private Action openRecruitPopover;
        private Action openCrewPopover;
        private UiPopover recruitPop;
        private UiPopover crewPop;
        private Text recruitPopPrice;
        private UiKit.UiButton recruitPopBuy;
        private RectTransform recruitPopProgress;
        private Text crewPopPrice;
        private Text crewPopLine;
        private UiKit.UiButton crewPopGo;
        private RectTransform crewPopProgress;
        private int crewPopState = -1;
        private long crewPopShort = long.MinValue;
        private UpgradeDef recruitDef;

        private bool upgradeEverBought;
        private int lastResumes = -1;
        private int railRecruitLocked = -1;
        private int railCrewLocked = -1;
        private int crewCount = -1;
        private int crewMining;
        private int crewMoving;
        private int crewIdle;
        private int crewStuck;
        private bool crewTrouble;
        private long crewTipKey = -1;
        private long recruitTipKey = long.MinValue;
        private long popPriceShown = -1;
        private int popStateShown = -1;
        private long popShortShown = long.MinValue;
        private int railPopState;

        private void BuildRail()
        {
            Image dock = UiKit.Dock("RailDock", railLayer);
            railDock = dock.rectTransform;
            float height = RailPad + 5f * RailButton + 4f * RailGap + RailMenuGap + RailButton + RailPad;
            UiKit.Place(railDock, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-Theme.Edge, -Theme.Edge), new Vector2(RailButton + 2f * RailPad, height));
            // Own canvas: a badge that changes or pulses re-batches the rail only.
            UiKit.OwnCanvas(railDock, true);
            railButtons[RailUpgrades] = AddRail(dock.transform, RailUpgrades, "upgrade", "menu.upgrades", "U", loc.T("tip.upgrades_desc"), () => Panels.Toggle(PanelId.Skills));
            railButtons[RailBuild] = AddRail(dock.transform, RailBuild, "build", "menu.build", "B", loc.T("tip.build_desc"), () => Panels.Toggle(PanelId.Build));
            railButtons[RailRecruit] = AddRail(dock.transform, RailRecruit, "recruit", "menu.recruit", "R", null, () => Panels.Toggle(PanelId.Recruit));
            railButtons[RailCrew] = AddRail(dock.transform, RailCrew, "crew", "menu.crew", "E", null, () => Panels.Toggle(PanelId.Crew));
            railButtons[RailMap] = AddRail(dock.transform, RailMap, "map", "menu.map", "Tab", loc.T("tip.map_desc"), () => Panels.Toggle(PanelId.Map));
            railButtons[RailMore] = AddRail(dock.transform, RailMore, "menu", "menu.more", null, loc.T("tip.more_desc"), OpenMoreMenu);
            recruitTip = railButtons[RailRecruit].Rt.GetComponent<UiTip>();
            recruitTip.Provider = this;
            crewTip = railButtons[RailCrew].Rt.GetComponent<UiTip>();
            crewTip.Provider = this;
            openRecruitPopover = OpenRecruitPopover;
            openCrewPopover = OpenCrewPopover;
            railButtons[RailRecruit].LockedClick = openRecruitPopover;
            railButtons[RailCrew].LockedClick = openCrewPopover;
            // Badges only for what needs attention, all in the badge slot above the glyph's corner (H11): applicants
            // waiting (Bone count), the first affordable upgrade (Amber dot: money), a worker in trouble (Danger dot).
            // The head count is not a badge: it is in the crew tooltip and the crew sheet.
            upgradeDot = UiKit.MakeBadge(railButtons[RailUpgrades].Rt, Theme.Amber, Theme.OnAmber);
            recruitBadge = UiKit.MakeBadge(railButtons[RailRecruit].Rt, Theme.BadgeFill, Theme.BadgeInk);
            crewAlert = UiKit.MakeBadge(railButtons[RailCrew].Rt, Theme.Danger, Theme.OnDanger);
            recruitDef = w.Defs.GetUpgrade("crew.recruit");
        }

        private UiKit.UiButton AddRail(Transform dock, int index, string icon, string nameKey, string key, string desc, UnityEngine.Events.UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.IconButton(dock, icon, RailButton, loc.T(nameKey), key, desc, onClick);
            float y = RailPad + index * (RailButton + RailGap) + (index == RailMore ? RailMenuGap - RailGap : 0f);
            UiKit.TopLeft(b.Rt, RailPad, y, RailButton, RailButton);
            b.SetAccent(true, Theme.Bone);
            b.Rt.GetComponent<UiTip>().At(TipSide.Left);
            return b;
        }

        /// <summary>
        /// What is opened in the middle of play but not every minute: log, goal, hiding the HUD, and the way into
        /// settings. Shortcuts are keycaps at the right end of their rows. Saving, leaving and starting over are in the
        /// system panel (Esc).
        /// </summary>
        public void OpenMoreMenu()
        {
            ClosePopovers();
            Menu.BeginWithIcons();
            Menu.Add(UiKit.Ic("log"), loc.T("hud.log"), () => Panels.Show(PanelId.Log), true, Panels.Open == PanelId.Log, false, "L");
            Menu.Add(UiKit.Ic("goal"), loc.T("menu.goal"), () => Panels.Show(PanelId.Goal), true, Panels.Open == PanelId.Goal, false, null);
            // Settings, saving and leaving are the system panel's (Esc, storyboard S7; critique L6): what stays here is
            // what is opened in the middle of play. "Settings" remains as the way in for the mouse.
            Menu.Add(UiKit.Ic("eye_off"), loc.T("menu.hide_hud"), () => SetChromeVisible(false), true, false, false, GameKeys.LabelOf(GameAction.HideHud));
            Menu.Add(UiKit.Ic("settings"), loc.T("hud.settings"), () => Front.OpenSystem(SystemPage.Settings), true, false, false, GameKeys.LabelOf(GameAction.Settings));
            // Under the dock, not under the button: the menu keeps the same 8 px from the rail as from everything else.
            Menu.Show(railDock, 280f, false, railButtons[RailMore]);
        }

        /// <summary>
        /// Every frame, two comparisons: a rail panel opened or closed (by its button, a key, Esc or an outside click),
        /// and the rail shows it in the next frame instead of at the next slow tick (E7).
        /// </summary>
        private void WatchRailPopovers()
        {
            int state = (recruitPop.IsOpen ? 1 : 0) + (crewPop.IsOpen ? 2 : 0);
            if (state == railPopState)
            { return; }
            railPopState = state;
            slowTimer = 0f;
        }

        /// <summary>Someone cannot get through (the red dot on the crew button, D11): the crew sheet opens on the waiting ones.</summary>
        public bool CrewTrouble
        {
            get { return crewTrouble; }
        }

        // ------------------------------------------------------------------ locked states

        private void BuildRailPopovers()
        {
            recruitPop = new UiPopover(popLayer, true);
            RectTransform p = recruitPop.Panel;
            // One name for the purchase everywhere (H3): "채용 해금", the price beside it, the button says it again.
            float y = PopoverHeader(p, "recruit", loc.T("pop.recruit_unlock_title"), out recruitPopPrice);
            Text line = UiKit.Label(p, loc.T("pop.recruit_line"), Theme.F15, Theme.Mid, TextAnchor.UpperLeft);
            line.lineSpacing = 1.1f;
            UiKit.TopLeft(line.rectTransform, PopoverPad, y, PopoverWidth - 2f * PopoverPad, 0f);
            float lineHeight = Mathf.Ceil(line.preferredHeight);
            line.rectTransform.sizeDelta = new Vector2(PopoverWidth - 2f * PopoverPad, lineHeight);
            y += lineHeight + Theme.S16;
            recruitPopBuy = UiKit.Button(p, null, "", Theme.F15, ButtonKind.Buy, BuyRecruitUnlock);
            UiKit.TopLeft(recruitPopBuy.Rt, PopoverPad, y, PopoverWidth - 2f * PopoverPad, Theme.ControlH);
            recruitPopBuy.SetOffFg(Theme.Mid);
            recruitPopProgress = ProgressLine(recruitPopBuy.Rt);
            p.sizeDelta = new Vector2(PopoverWidth, y + Theme.ControlH + PopoverPad);
            crewPop = new UiPopover(popLayer, true);
            p = crewPop.Panel;
            // "인부" with no price: a price beside it read as the price of one worker (H3); the button is the unlock.
            y = PopoverHeader(p, "crew", loc.T("menu.crew"), out crewPopPrice);
            crewPopPrice.gameObject.SetActive(false);
            crewPopLine = UiKit.Label(p, loc.T("tip.crew_none"), Theme.F15, Theme.Mid, TextAnchor.UpperLeft);
            UiKit.TopLeft(crewPopLine.rectTransform, PopoverPad, y, PopoverWidth - 2f * PopoverPad, 20f);
            y += 20f + Theme.S16;
            // While hiring itself is still locked this button is the unlock (as on the recruit button's panel): it
            // must not lead to a second panel that only says "not yet".
            crewPopGo = UiKit.Button(p, UiKit.Ic("recruit"), "", Theme.F15, ButtonKind.Secondary, CrewPopoverAction);
            UiKit.TopLeft(crewPopGo.Rt, PopoverPad, y, PopoverWidth - 2f * PopoverPad, Theme.ControlH);
            crewPopGo.SetOffFg(Theme.Mid);
            crewPopProgress = ProgressLine(crewPopGo.Rt);
            p.sizeDelta = new Vector2(PopoverWidth, y + Theme.ControlH + PopoverPad);
        }

        /// <summary>
        /// How far the money has come towards a price, as a 2 px groove along the whole width of a button that cannot be
        /// pressed yet (inside its rounded corners), darker than the button so it reads as a track: alone, a 10 px amber
        /// sliver read as an underscore (critique round 3, A3). Returns the fill.
        /// </summary>
        private static RectTransform ProgressLine(RectTransform button)
        {
            Image track = UiKit.Flat("Progress", button, Theme.Well);
            track.raycastTarget = false;
            track.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.BottomStrip(track.rectTransform, 8f, 8f, 3f, 2f);
            Image fill = UiKit.Flat("Fill", track.transform, Theme.Amber);
            fill.raycastTarget = false;
            RectTransform rt = fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private void CrewPopoverAction()
        {
            if (w.Recruitment.Unlocked)
            {
                crewPop.Close();
                Panels.Show(PanelId.Recruit);
                return;
            }
            if (recruitDef != null && !w.Upgrades.RequirementMet(recruitDef))
            {
                // Hiring hangs from other nodes of the web: the web shows which.
                crewPop.Close();
                Panels.FocusWebNode("crew.recruit");
                return;
            }
            if (!w.Upgrades.TryBuy("crew.recruit"))
            {
                MineAudio.Cue("reject");
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            crewPop.Close();
            slowTimer = 0f;
        }

        /// <summary>The crew panel's one button: the hiring unlock (price, or what is missing with the line) until that is bought, then the way to the applicants.</summary>
        private void RefreshCrewPopover()
        {
            bool locked = !w.Recruitment.Unlocked;
            long price = locked && recruitDef != null ? w.Upgrades.NextCost(recruitDef) : 0;
            bool afford = locked && w.Wallet.CanAfford(price);
            int state = !locked ? 2 : (afford ? 1 : 0);
            System.Numerics.BigInteger money = w.Wallet.BalanceCents;
            long missing = state == 0 ? (long)(price - money) : 0;
            if (state == 0)
            {
                // The line under the button follows the money; the words only when the shortfall reads differently (P9).
                crewPopProgress.anchorMax = new Vector2(price <= 0 ? 1f : Mathf.Clamp01((float)((double)money / price)), 1f);
            }
            long shortKey = state == 0 ? UiFmt.MoneyKey(missing) : -1;
            if (state == crewPopState && shortKey == crewPopShort)
            { return; }
            crewPopState = state;
            crewPopShort = shortKey;
            crewPopProgress.parent.gameObject.SetActive(state == 0);
            crewPopLine.text = loc.T(locked ? "pop.crew_locked" : "tip.crew_none");
            if (!locked)
            {
                crewPopGo.SetKind(ButtonKind.Secondary);
                crewPopGo.SetInteractable(true);
                crewPopGo.SetText(loc.T("pop.open_recruit"));
                return;
            }
            crewPopGo.SetKind(ButtonKind.Buy);
            crewPopGo.SetInteractable(afford);
            crewPopGo.SetText(afford ? loc.F("pop.unlock_hiring", UiFmt.Money(price)) : loc.F("pop.short", UiFmt.Money(missing)));
        }

        /// <summary>Icon 24, name 18 bold, and a price on the right (coin 16 + amount). Returns the y under the header.</summary>
        private float PopoverHeader(RectTransform p, string icon, string name, out Text price)
        {
            Image glyph = UiKit.Icon(p, UiKit.Ic(icon), Theme.IconRail, Theme.Bone);
            UiKit.TopLeft(glyph.rectTransform, PopoverPad, PopoverPad, Theme.IconRail, Theme.IconRail);
            Text title = UiKit.Lift(UiKit.Bold(p, name, Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(title.rectTransform, PopoverPad + Theme.IconRail + Theme.S8, PopoverPad, 150f, Theme.IconRail);
            price = UiKit.Lift(UiKit.Bold(p, "", Theme.F18, Theme.Amber, TextAnchor.MiddleRight));
            price.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(price.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-PopoverPad, -PopoverPad), new Vector2(110f, Theme.IconRail));
            return PopoverPad + Theme.IconRail + Theme.S8;
        }

        private void OpenRecruitPopover()
        {
            Menu.Close();
            crewPop.Close();
            popStateShown = -1;
            RefreshRecruitPopover();
            recruitPop.Show(railButtons[RailRecruit].Rt, TipSide.Left, Theme.S12);
        }

        private void OpenCrewPopover()
        {
            Menu.Close();
            recruitPop.Close();
            crewPopState = -1;
            RefreshCrewPopover();
            crewPop.Show(railButtons[RailCrew].Rt, TipSide.Left, Theme.S12);
        }

        private void ClosePopovers()
        {
            recruitPop.Close();
            crewPop.Close();
        }

        /// <summary>
        /// A window asked for by key or by code while its feature is still locked or empty: the small panel on the rail
        /// answers instead (asked again, it closes). False for every window that may open.
        /// </summary>
        public bool LockedInstead(PanelId id)
        {
            if (id == PanelId.Recruit && !w.Recruitment.Unlocked)
            {
                if (recruitPop.IsOpen)
                {
                    recruitPop.Close();
                }
                else
                {
                    OpenRecruitPopover();
                }
                return true;
            }
            if (id == PanelId.Crew && w.Crew.Count == 0)
            {
                if (crewPop.IsOpen)
                {
                    crewPop.Close();
                }
                else
                {
                    OpenCrewPopover();
                }
                return true;
            }
            ClosePopovers();
            return false;
        }

        private void BuyRecruitUnlock()
        {
            if (recruitDef != null && !w.Upgrades.RequirementMet(recruitDef))
            {
                recruitPop.Close();
                Panels.FocusWebNode("crew.recruit");
                return;
            }
            if (!w.Upgrades.TryBuy("crew.recruit"))
            {
                MineAudio.Cue("reject");
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            recruitPop.Close();
            slowTimer = 0f;
        }

        /// <summary>Price, button and progress of the open unlock panel; texts only when price, state or money changed.</summary>
        private void RefreshRecruitPopover()
        {
            long price = recruitDef != null ? w.Upgrades.NextCost(recruitDef) : 0;
            bool afford = w.Wallet.CanAfford(price);
            int state = afford ? 1 : 0;
            System.Numerics.BigInteger money = w.Wallet.BalanceCents;
            float t = afford || price <= 0 ? 1f : Mathf.Clamp01((float)((double)money / price));
            recruitPopProgress.anchorMax = new Vector2(t, 1f);
            long missing = afford ? 0 : (long)(price - money);
            long shortKey = afford ? -1 : UiFmt.MoneyKey(missing);
            // Words only when the price, the state or the shortfall as written changed (P9).
            if (price == popPriceShown && state == popStateShown && shortKey == popShortShown)
            { return; }
            popPriceShown = price;
            popStateShown = state;
            popShortShown = shortKey;
            recruitPopPrice.text = UiFmt.Money(price);
            recruitPopBuy.SetInteractable(afford);
            recruitPopBuy.SetText(afford ? loc.F("pop.unlock_hiring", UiFmt.Money(price)) : loc.F("pop.short", UiFmt.Money(missing)));
            recruitPopProgress.parent.gameObject.SetActive(!afford);
        }

        private void UpdatePopovers()
        {
            if (recruitPop.IsOpen)
            {
                if (w.Recruitment.Unlocked)
                {
                    recruitPop.Close();
                }
                else
                {
                    RefreshRecruitPopover();
                }
            }
            if (crewPop.IsOpen)
            {
                if (w.Crew.Count > 0)
                {
                    crewPop.Close();
                }
                else
                {
                    RefreshCrewPopover();
                }
            }
        }

        // ------------------------------------------------------------------ update

        /// <summary>Ten times a second: selection, badges and locks; the crew is counted every third time.</summary>
        private void UpdateRail()
        {
            PanelId open = Panels.Open;
            // "More" is lit while one of its sheets is open, and while its own menu is; a locked button while the small
            // panel it opened is up (critique round 3, E7).
            bool moreOpen = open == PanelId.Log || open == PanelId.Settings || open == PanelId.Goal || (Menu.IsOpen && ReferenceEquals(Menu.Owner, railButtons[RailMore]));
            for (int i = 0; i < railButtons.Length; i++)
            {
                bool lit = i == RailMore ? moreOpen : open == railPanels[i];
                if (i == RailRecruit)
                {
                    lit |= recruitPop.IsOpen;
                }
                else if (i == RailCrew)
                {
                    lit |= crewPop.IsOpen;
                }
                railButtons[i].SetSelected(lit);
            }
            int locked = w.Recruitment.Unlocked ? 0 : 1;
            if (locked != railRecruitLocked)
            {
                railRecruitLocked = locked;
                railButtons[RailRecruit].SetLocked(locked == 1);
                recruitTipKey = int.MinValue;
            }
            int resumes = locked == 1 ? 0 : w.Recruitment.Pending.Count;
            if (resumes != lastResumes)
            {
                // The count only: an arrival is announced by the glyph (HudController.RecruitSignal), never by the badge.
                recruitBadge.Set(resumes > 0 ? (resumes > 99 ? "99+" : resumes.ToString(CultureInfo.InvariantCulture)) : null);
                lastResumes = resumes;
            }
            if (slowCount % 3 == 0 || crewCount < 0)
            {
                CountCrew();
            }
            if (!upgradeEverBought && slowCount % 5 == 0)
            {
                UpdateUpgradeDot();
            }
        }

        /// <summary>Which of the three HUD groups a worker counts in. Every state maps to exactly one, so they add up.</summary>
        public static int CrewGroup(WorkerState s)
        {
            switch (s)
            {
                case WorkerState.Mining:
                    return 0;
                case WorkerState.MovingToJob:
                case WorkerState.ReturningToCamp:
                case WorkerState.Selling:
                case WorkerState.ReturningToWork:
                case WorkerState.FollowingPlayer:
                    return 1;
                default:
                    return 2;
            }
        }

        private void CountCrew()
        {
            List<WorkerAgent> crew = w.Crew.Workers;
            int mining = 0;
            int moving = 0;
            int idle = 0;
            int stuck = 0;
            bool trouble = false;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                WorkerState s = a.State;
                int g = CrewGroup(s);
                if (g == 0)
                {
                    mining++;
                }
                else if (g == 1)
                {
                    moving++;
                }
                else
                {
                    idle++;
                    // Only a blocked worker is trouble (critique round 3, D11): one with no work to be had is waiting,
                    // a normal state, and no longer lights the red dot.
                    if (s == WorkerState.Stuck)
                    {
                        stuck++;
                        trouble = true;
                    }
                }
            }
            crewMining = mining;
            crewMoving = moving;
            crewIdle = idle;
            crewStuck = stuck;
            crewCount = crew.Count;
            int crewLocked = crewCount == 0 ? 1 : 0;
            if (crewLocked != railCrewLocked)
            {
                railCrewLocked = crewLocked;
                railButtons[RailCrew].SetLocked(crewLocked == 1);
                crewTipKey = -1;
            }
            if (trouble != crewTrouble)
            {
                crewTrouble = trouble;
                crewAlert.Set(trouble ? "" : null);
            }
        }

        /// <summary>First-time guidance only: a dot on Upgrades while something can be bought and nothing ever was.</summary>
        private void UpdateUpgradeDot()
        {
            UpgradeDef[] defs = w.Defs.Upgrades;
            bool any = false;
            for (int i = 0; i < defs.Length; i++)
            {
                UpgradeDef d = defs[i];
                if (d.category == "Automation")
                {
                    // Bought in the automation sheet, not at the upgrade terminal.
                    continue;
                }
                if (w.Upgrades.Level(d.id) > 0)
                {
                    upgradeEverBought = true;
                    any = false;
                    break;
                }
                // CanBuy, not price alone: a row locked by depth or by its effect must not light the dot (BACKLOG RV-2).
                if (!any && w.Upgrades.CanBuy(d))
                {
                    any = true;
                }
            }
            upgradeDot.Set(any ? "" : null);
        }

        /// <summary>
        /// Locked: the price in Amber and what a click does now, "눌러서 해금" only when it can be paid, else how much is
        /// missing (M1: the tip said "click to unlock" while the click only showed the shortfall).
        /// </summary>
        private void FillRecruitTip()
        {
            bool locked = !w.Recruitment.Unlocked;
            long price = locked && recruitDef != null ? w.Upgrades.NextCost(recruitDef) : 0;
            long missing = 0;
            if (locked)
            {
                System.Numerics.BigInteger gap = price - w.Wallet.BalanceCents;
                missing = gap > 0 ? (long)gap : 0;
            }
            long key = locked ? -1L - missing : w.Recruitment.Pending.Count;
            if (key == recruitTipKey)
            { return; }
            recruitTipKey = key;
            if (locked)
            {
                recruitTip.Desc = loc.T("tip.recruit_desc");
                recruitTip.SetLockedPrice(UiFmt.Money(price), missing > 0 ? loc.F("pop.short", UiFmt.Money(missing)) : loc.T("tip.recruit_click"));
                return;
            }
            recruitTip.Desc = key > 0 ? loc.F("tip.recruit_waiting", key) : loc.T("tip.recruit_none");
            recruitTip.SetLocked(null);
        }

        private void FillCrewTip()
        {
            long key = crewCount <= 0 ? 0L : 1L + crewMining + ((long)crewMoving << 16) + ((long)crewIdle << 32) + ((long)crewStuck << 48);
            if (key == crewTipKey)
            { return; }
            crewTipKey = key;
            if (crewCount <= 0)
            {
                crewTip.Desc = loc.T("tip.crew_none");
                crewTip.SetLocked(loc.T("tip.crew_locked"));
                return;
            }
            // The head count lives here now, not on a badge (H11).
            crewTip.Desc = loc.F("tip.crew_desc", crewMining.ToString("N0", CultureInfo.InvariantCulture), crewMoving.ToString("N0", CultureInfo.InvariantCulture), crewIdle.ToString("N0", CultureInfo.InvariantCulture), crewCount.ToString("N0", CultureInfo.InvariantCulture));
            if (crewStuck > 0)
            {
                crewTip.SetStatus(UiKit.Ic("warning"), loc.F("tip.crew_stuck", crewStuck), Theme.Danger);
            }
            else
            {
                crewTip.SetLocked(null);
            }
        }
    }
}
