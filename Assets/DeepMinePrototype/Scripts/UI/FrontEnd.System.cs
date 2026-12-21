using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The left system panel of Esc (storyboard S7, D11 P4): the main screen's own place and buttons, so it reads as
    /// "outside the game", over a mine that keeps running. Clicking the dim area goes back one page.
    /// The host blocks the game's keys and the camera while it is open. Pages: main list, settings
    /// (applied at once, the result shows behind the panel), controls (the live key table). Built on first use.
    /// </summary>
    public sealed partial class FrontEnd
    {
        private const float SystemSlide = 0.16f;
        private const float SystemDimFade = 0.12f;
        private const float SystemPageWidth = MenuWidth - 88f;
        private const float SystemRow = 60f;
        private const float SystemSegment = 48f;
        private const float SystemKeyRow = 50f;

        /// <summary>One line of the controls page: the action whose key cap is shown, and its word.</summary>
        private struct KeyLine
        {
            public GameAction A;
            public GameAction B;
            public string Key;
            public string Ko;
            public string En;

            public KeyLine(GameAction a, GameAction b, string key, string ko, string en)
            {
                A = a;
                B = b;
                Key = key;
                Ko = ko;
                En = en;
            }
        }

        private static readonly KeyLine[] keyLines =
        {
            new KeyLine(GameAction.FollowHold, GameAction.Count, "ctl.follow_hold", "카메라 따라가기 (누르고 있기)", "Camera follows my miner (hold)"),
            new KeyLine(GameAction.FocusPlayer, GameAction.Count, "ctl.follow", "카메라를 내 광부에게", "Camera to my miner"),
            new KeyLine(GameAction.ConfineCursor, GameAction.Count, "ctl.confine", "자유 카메라 (커서 가둠 · 화면 끝 이동)", "Free camera (cursor kept in, edges move the view)"),
            new KeyLine(GameAction.LookY, GameAction.Count, "ctl.look", "위아래 보기", "Look up and down"),
            new KeyLine(GameAction.Pan, GameAction.Count, "ctl.pan", "화면 이동", "Move the view"),
            new KeyLine(GameAction.Pause, GameAction.Count, "help.p_d", null, null),
            new KeyLine(GameAction.Recall, GameAction.Count, "help.g_d", null, null),
            new KeyLine(GameAction.CallAll, GameAction.Count, "help.t_d", null, null),
            new KeyLine(GameAction.HideHud, GameAction.Count, "help.h_d", null, null),
            new KeyLine(GameAction.QuickSave, GameAction.QuickLoad, "help.f5_d", null, null),
            new KeyLine(GameAction.Settings, GameAction.Count, "help.f10_d", null, null),
            new KeyLine(GameAction.Cancel, GameAction.Count, "ctl.menu", "닫기 · 메뉴", "Close · menu")
        };

        /// <summary>Set before a language switch from inside the panel: the rebuilt HUD opens it here again.</summary>
        public static SystemPage ReopenAt;

        /// <summary>Which page is up. State only: every change goes through OpenSystem, SystemBack, CloseSystem.</summary>
        public readonly SystemPanelState Sys = new SystemPanelState();

        private RectTransform sysRoot;
        private CanvasGroup sysDim;
        private RectTransform sysSide;
        private readonly RectTransform[] sysPages = new RectTransform[5];
        private const float SaveRow = 64f;
        private const int SaveRowsShown = 8;
        private UiKit.Scroller sysSaves;
        private readonly List<SaveEntry> sysSaveList = new List<SaveEntry>();
        private UiKit.Toggle sysBubbles;
        private UiKit.Toggle sysLamps;
        private UiKit.Toggle sysMotion;
        private readonly Dictionary<string, RectTransform> volumeControls = new Dictionary<string, RectTransform>();
        private UiKit.Segmented sysFollow;
        private Text followReason;
        private Action sysHidden;
        private bool sysUp;

        public bool SystemOpen
        {
            get { return Sys.Open; }
        }

        /// <summary>Where a control of the open panel is, for input checks. Null when it is not on screen.</summary>
        public RectTransform SystemProbe(string id)
        {
            if (!Sys.Open || sysRoot == null)
            { return null; }
            if (Sys.Page != SystemPage.Settings || id == null) return null;
            if (id == "sys_motion") return sysMotion.Rt;
            return volumeControls.TryGetValue(id, out RectTransform control) ? control : null;
        }

        public void OpenSystem(SystemPage page)
        {
            OpenSystem(page, false);
        }

        public void OpenSystem(SystemPage page, bool instant)
        {
            if (page == SystemPage.Closed)
            {
                CloseSystem(instant);
                return;
            }
            Sys.Show(page);
            SyncSystem(instant);
            if (page == SystemPage.Saves)
            {
                FillSaves();
            }
        }

        /// <summary>Esc inside the panel: a page under the main list goes back to it, the main list closes the panel.</summary>
        public void SystemBack()
        {
            Sys.Back();
            SyncSystem(false, back: true);
        }

        /// <summary>F10.</summary>
        public void ToggleSystemSettings()
        {
            Sys.ToggleSettings();
            SyncSystem(false);
        }

        public void CloseSystem(bool instant)
        {
            if (!Sys.Open && !sysUp)
            { return; }
            Sys.Close();
            SyncSystem(instant);
        }

        private void SyncSystem(bool instant, bool back = false)
        {
            bool open = Sys.Open;
            if (open && sysRoot == null)
            {
                BuildSystem();
            }
            if (sysRoot == null)
            { return; }
            if (open && Sys.Page == SystemPage.Settings)
            {
                // The title mixer may have changed the levels while this page was hidden.
                volumeControls["sys_master"].GetComponent<VolumeFader>().value = DeviceSettings.MasterVolume;
                volumeControls["sys_music"].GetComponent<VolumeFader>().value = DeviceSettings.MusicVolume;
                volumeControls["sys_effects"].GetComponent<VolumeFader>().value = DeviceSettings.EffectsVolume;
                volumeControls["sys_ambience"].GetComponent<VolumeFader>().value = DeviceSettings.AmbienceVolume;
            }
            bool pageChanged = open != sysUp;
            for (int i = 1; i < sysPages.Length; i++)
            {
                bool on = open && (int)Sys.Page == i;
                if (sysPages[i].gameObject.activeSelf != on)
                {
                    pageChanged = true;
                    sysPages[i].gameObject.SetActive(on);
                }
            }
            // A language change rebuilds this panel instantly and already has its switch sound.
            if (pageChanged && !instant) MineAudio.Cue(open && !back ? "open" : "back");
            if (open == sysUp)
            { return; }
            sysUp = open;
            // The follow view makes room for the panel from the frame it opens, at its final width.
            hud.SyncOcclusion(false);
            hud.SystemPanelShown(open);
            // The panel slides 0.16 s; with motion reduced it is simply there, and gone.
            float slide = instant ? 0f : DeviceSettings.Motion(SystemSlide);
            float fade = instant ? 0f : SystemDimFade;
            if (open)
            {
                sysRoot.gameObject.SetActive(true);
                SetCabinetSwitch(sysBubbles, host.BubblesEnabled, true);
                SetCabinetSwitch(sysLamps, host.HeadlampsEnabled, true);
                SetCabinetSwitch(sysMotion, DeviceSettings.ReduceMotion, true);
                sysFollow.Select(DeviceSettings.CameraFollow, true);
                SyncFollowRow();
                UiMotion.Stop(sysSide);
                sysSide.anchoredPosition = new Vector2(slide > 0f ? -MenuWidth : 0f, 0f);
                UiMotion.Pos(sysSide, Vector2.zero, slide, Ease.OutCubic);
                UiMotion.Alpha(sysDim, 1f, fade, Ease.OutCubic);
            }
            else
            {
                UiMotion.Pos(sysSide, new Vector2(-MenuWidth, 0f), slide, Ease.InCubic);
                UiMotion.Alpha(sysDim, 0f, Mathf.Max(fade, slide), Ease.InCubic, 0f, sysHidden);
                if (slide <= 0f && fade <= 0f)
                {
                    sysRoot.gameObject.SetActive(false);
                }
            }
        }

        private void SystemHidden()
        {
            if (!sysUp && sysRoot != null)
            {
                sysRoot.gameObject.SetActive(false);
            }
        }

        private void BuildSystem()
        {
            sysHidden = SystemHidden;
            sysRoot = UiKit.Rect("SystemPanel", layer);
            UiKit.Stretch(sysRoot, 0, 0, 0, 0);
            // First in the layer: a question asked from the panel, and the main screen, are drawn over it.
            sysRoot.SetAsFirstSibling();
            UiKit.OwnCanvas(sysRoot, true);
            // The mine goes on. The dim takes every click meant for the world or the HUD.
            Image dim = UiKit.Flat("Dim", sysRoot, Theme.SideScrim);
            WindowDismiss.Bind(dim, SystemBack);
            UiKit.Stretch(dim.rectTransform, 0, 0, 0, 0);
            sysDim = dim.gameObject.AddComponent<CanvasGroup>();
            sysDim.alpha = 0f;
            Image side = UiKit.Flat("Side", sysRoot, Theme.Ink900Solid);
            sysSide = side.rectTransform;
            sysSide.anchorMin = new Vector2(0f, 0f);
            sysSide.anchorMax = new Vector2(0f, 1f);
            sysSide.pivot = new Vector2(0f, 0.5f);
            sysSide.anchoredPosition = new Vector2(-MenuWidth, 0f);
            sysSide.sizeDelta = new Vector2(MenuWidth, 0f);
            MineArt.Wall(sysSide);
            RawImage slate = sysSide.GetComponentInChildren<RawImage>();
            if (slate != null)
            {
                slate.uvRect = new Rect(0f, 0f, 1f, 2f);
            }
            // The vertical shaft rail stays put as different pages open.
            RectTransform rail = SystemPlate(sysSide, "ShaftRail", MineArt.Ink);
            UiKit.Place(rail, new Vector2(1, 0), Vector2.one, new Vector2(1, 0.5f), Vector2.zero, new Vector2(10f, 0f));
            UiKit.Stretch(SystemPlate(rail, "Flange", MineArt.Steel), 2f, 0f, 6f, 0f);
            sysPages[(int)SystemPage.Main] = BuildSystemMain();
            sysPages[(int)SystemPage.Settings] = BuildSystemSettings();
            sysPages[(int)SystemPage.Controls] = BuildSystemControls();
            sysPages[(int)SystemPage.Saves] = BuildSystemSaves();
            sysRoot.gameObject.SetActive(false);
        }

        private static RectTransform SystemPlate(Transform parent, string name, Color color)
        {
            Image metal = UiKit.Flat(name, parent, color);
            metal.raycastTarget = false;
            return metal.rectTransform;
        }

        private RectTransform SystemPageRect(string name, float height, float width = SystemPageWidth)
        {
            RectTransform block = UiKit.Rect(name, sysSide);
            UiKit.Center(block, 0f, -20f, width, height);
            RectTransform casing = UiKit.Rect("Casing", block);
            UiKit.Stretch(casing, -24f, -30f, -24f, -30f);
            MineArt.WindowPlate(casing);
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? 14f : width + 28f;
                MineArt.Rivet(casing, x, 14f);
                MineArt.Rivet(casing, x, height + 40f);
            }
            // A caged work light over the switchboard, with alternating glass and brass stays.
            RectTransform lamp = UiKit.Rect("Lamp", casing);
            UiKit.Place(lamp, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 28f));
            MineArt.Frame(lamp, Theme.Ink900);
            UiKit.Center(SystemPlate(lamp, "Glass", MineArt.Brass), 0f, 0f, 86f, 10f);
            UiKit.Center(SystemPlate(lamp, "Light", Theme.Bone), 0f, 1f, 84f, 4f);
            for (int i = -1; i <= 1; i++)
            {
                UiKit.Center(SystemPlate(lamp, "Stay", Theme.Ink900), i * 26f, 0f, 4f, 14f);
                UiKit.Center(SystemPlate(casing, "Vent", MineArt.Ink), i * 36f, -height * 0.5f - 12f, 28f, 4f);
            }
            return block;
        }

        /// <summary>The main screen's block: the wordmark, then one column of buttons, "resume" first and lit.</summary>
        private RectTransform BuildSystemMain()
        {
            float top = 90f + Theme.S32;
            float height = top + 6f * MenuButtonHeight + 5f * Theme.S8;
            RectTransform block = SystemPageRect("Main", height, MenuButtonWidth);
            Image logo = MineArt.Title(block);
            UiKit.TopLeft(logo.rectTransform, (MenuButtonWidth - 360f) * 0.5f, 8f, 360f, 72f);
            float y = top;
            MenuButton(block, "play", hud.Word("esc.resume", "계속", "Resume"), ButtonKind.Light, y, () => CloseSystem(false));
            y += MenuButtonHeight + Theme.S8;
            MenuButton(block, "settings", loc.T("hud.settings"), ButtonKind.Secondary, y, () => OpenSystem(SystemPage.Settings));
            y += MenuButtonHeight + Theme.S8;
            // Saving and loading share one page: the list of kept saves. The quick keys still work on the running slot.
            MenuButton(block, "save", hud.Word("saves.title", "저장 · 불러오기", "Save · Load"), ButtonKind.Secondary, y, () => OpenSystem(SystemPage.Saves));
            y += MenuButtonHeight + Theme.S8;
            MenuButton(block, "pickaxe", loc.T("front.tutorial_again"), ButtonKind.Secondary, y, () =>
            {
                CloseSystem(false);
                host.StartTutorial();
            });
            y += MenuButtonHeight + Theme.S8;
            MenuButton(block, "exit", loc.T("front.to_menu"), ButtonKind.Secondary, y, () =>
            {
                CloseSystem(true);
                ReturnToTitle();
            });
            y += MenuButtonHeight + Theme.S8;
            // The existing question is asked first; nothing is thrown away by one click.
            MenuButton(block, "restart", loc.T("front.restart"), ButtonKind.Danger, y, AskRestart);
            return block;
        }

        private RectTransform SystemHeader(RectTransform block, string title)
        {
            UiKit.UiButton back = UiKit.Blank(block, ButtonKind.Ghost, SystemBack);
            UiKit.TopStrip(back.Rt, 0f, 0f, 0f, MenuButtonHeight);
            Image arrow = UiKit.Icon(back.Rt, UiKit.Ic("chevron_right"), 24f, UiKit.ActionInk);
            UiKit.Center(arrow.rectTransform, -SystemPageWidth * 0.5f + 24f, 0f, 24f, 24f);
            arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            Text heading = UiKit.Bold(back.Rt, title, Theme.F32, UiKit.ActionInk, TextAnchor.MiddleCenter);
            UiKit.Stretch(heading.rectTransform, 38f, 0f, 38f, 0f);
            UiKit.TopStrip(SystemPlate(block, "Rail", Theme.Hairline), 0f, 0f, MenuButtonHeight + 6f, 2f);
            UiKit.TopStrip(SystemPlate(block, "Groove", Theme.Ink900), 0f, 0f, MenuButtonHeight + 8f, 2f);
            return back.Rt;
        }

        /// <summary>A settings line: its name on the left, its control hung on the right end.</summary>
        private RectTransform SystemRowRect(RectTransform block, ref float y, string label)
        {
            RectTransform row = UiKit.Rect("Row", block);
            UiKit.TopLeft(row, 0f, y, SystemPageWidth, SystemRow - 4f);
            UiKit.BottomStrip(SystemPlate(row, "Rule", Theme.RowDivider), 0f, 0f, -3f, 2f);
            Text name = UiKit.Lift(UiKit.Line(row, label, Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(name.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(200f, 0f));
            y += SystemRow;
            return row;
        }

        private static void HangRight(RectTransform control, float width, float height)
        {
            UiKit.Place(control, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(width, height));
        }

        private string SwitchWord(bool on) => on ? ColonyText("켜짐", "On", "オン") : ColonyText("꺼짐", "Off", "オフ");

        private void SetCabinetSwitch(UiKit.Toggle toggle, bool on, bool instant)
        {
            toggle.Set(on, instant);
            toggle.Rt.Find("Switch/On").gameObject.SetActive(on);
            toggle.Rt.Find("Switch/Off").gameObject.SetActive(!on);
            toggle.Button.Tip(SwitchWord(on));
        }

        // On and off have distinct silhouettes even with the colour removed.
        private UiKit.Toggle CabinetSwitch(RectTransform row, Action<bool> onChange)
        {
            UiKit.Toggle toggle = null;
            UiKit.UiButton button = UiKit.Blank(row, ButtonKind.Ghost, () =>
            {
                SetCabinetSwitch(toggle, !toggle.On, false);
                onChange(toggle.On);
                MineAudio.Cue("toggle");
            });
            HangRight(button.Rt, 180f, 48f);
            UiKit.ClearHit(button);
            RectTransform track = SystemPlate(button.Rt, "Switch", Color.white);
            UiKit.Center(track, 48f, 0f, 36f, 20f);
            track.localScale = new Vector3(2f, 2f, 1f);
            Image tick = UiKit.Icon(track, MineArt.CardCheck(), 14f, Color.white);
            tick.name = "On";
            tick.raycastTarget = false;
            UiKit.Center(tick.rectTransform, -9f, 0f, 14f, 14f);
            UiKit.Center(SystemPlate(track, "Off", UiKit.ActionInk), 9f, 0f, 9f, 2f);
            RectTransform knob = SystemPlate(track, "Slider", MineArt.Ink);
            UiKit.Place(knob, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
            UiKit.Stretch(SystemPlate(knob, "Steel", Theme.Mid), 1f, 2f, 1f, 1f);
            UiKit.TopStrip(SystemPlate(knob, "Lip", Theme.Bone), 1f, 1f, 1f, 2f);
            for (int i = -1; i <= 1; i++)
            {
                UiKit.Center(SystemPlate(knob, "Grip", Theme.Ink600), i * 3f, 0f, 1f, 6f);
            }
            toggle = new UiKit.Toggle(button.Rt, button, track.GetComponent<Image>(), knob);
            return toggle;
        }

        private static void CabinetChoices(UiKit.Segmented choices)
        {
            choices.SetThumb(Theme.Amber, Theme.OnAmber, true);
            for (int i = 0; i < choices.Items.Length; i++)
            {
                Text label = choices.Items[i].Label;
                label.fontSize = Theme.F18;
                label.font = MineArt.Typeface(Theme.F18);
                UiKit.Lift(label);
            }
            HangRight((RectTransform)choices.Rt.parent, choices.Rt.sizeDelta.x + 8f, SystemSegment + 8f);
        }

        private RectTransform menuAudio;
        internal RectTransform MenuAudioButton { get; private set; }
        internal bool MenuAudioOpen => menuAudio != null;

        internal void ToggleMenuAudio()
        {
            if (menuRoot == null) return;
            if (menuAudio != null)
            {
                TitleModal(null);
                menuAudio.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(menuAudio.gameObject);
                menuAudio = null;
                MineAudio.Cue("back");
                return;
            }
            MineAudio.Cue("open");
            var shade = UiKit.WindowShade("Sound", menuRoot);
            menuAudio = shade.rectTransform;
            RectTransform panel = UiKit.Rect("Faders", menuAudio);
            UiKit.Center(panel, 0, 0, SystemPageWidth + 68, 360);
            MineArt.WindowPlate(panel, 78).raycastTarget = true;
            Text title = UiKit.Bold(panel, loc.T("settings.audio"), Theme.F32, Theme.Amber, TextAnchor.MiddleCenter);
            UiKit.TopStrip(title.rectTransform, 62, 62, 20, 48);
            var close = WindowClose(panel, shade, 48, ToggleMenuAudio);
            UiKit.Place(close.Rt, Vector2.one, Vector2.one, Vector2.one, new Vector2(-18, -18), new Vector2(48, 48));
            RectTransform body = UiKit.Rect("Levels", panel);
            UiKit.Stretch(body, 34, 24, 34, 84);
            float y = 0;
            VolumeControls(body, ref y);
            TitleModal(panel);
        }

        private void VolumeControls(RectTransform block, ref float y)
        {
            VolumeRow(block, ref y, "master", DeviceSettings.MasterVolume, v => DeviceSettings.MasterVolume = v);
            VolumeRow(block, ref y, "music", DeviceSettings.MusicVolume, v => DeviceSettings.MusicVolume = v);
            VolumeRow(block, ref y, "effects", DeviceSettings.EffectsVolume, v => DeviceSettings.EffectsVolume = v);
            VolumeRow(block, ref y, "ambience", DeviceSettings.AmbienceVolume, v => DeviceSettings.AmbienceVolume = v);
        }

        private void VolumeRow(RectTransform block, ref float y, string channel, int value, Action<int> set)
        {
            RectTransform row = SystemRowRect(block, ref y, loc.T("settings." + channel));
            string id = "sys_" + channel;
            RectTransform hit = UiKit.Flat(id, row, Theme.Clear).rectTransform;
            UiKit.TopLeft(hit, 144f, 4f, 220f, 48f);
            if (!MenuAudioOpen) volumeControls[id] = hit;
            // A 200-pixel travel gives every percent a two-pixel step. The thumb stays inside the hit box.
            UiKit.Center(SystemPlate(hit, "Socket", Theme.Ink900), 0, 0, 212f, 20f);
            RectTransform track = SystemPlate(hit, "Rail", Theme.Ink600);
            UiKit.Center(track, 0, 0, 200f, 12f);
            RectTransform fill = SystemPlate(track, "Level", Theme.Amber);
            UiKit.Stretch(fill, 0, 0, 0, 0);
            UiKit.TopStrip(SystemPlate(fill, "Edge", Theme.Bone), 0, 0, 0, 2f);
            for (int i = 1; i < 10; i++)
                UiKit.Center(SystemPlate(track, "Tick", Theme.Ink900), 20f * i - 100f, 0, 2f, 12f);
            RectTransform thumb = SystemPlate(track, "Grip", MineArt.Ink);
            thumb.sizeDelta = new Vector2(20f, 22f);
            UiKit.Stretch(SystemPlate(thumb, "Steel", Theme.Mid), 3f, 4f, 3f, 3f);
            UiKit.TopStrip(SystemPlate(thumb, "Lip", Theme.Bone), 3f, 3f, 3f, 4f);
            UiKit.Center(SystemPlate(thumb, "Ridge", Theme.Ink600), 0f, 0f, 4f, 12f);
            Text amount = UiKit.Line(row, value + "%", Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            HangRight(amount.rectTransform, 64f, 44f);

            VolumeFader slider = hit.gameObject.AddComponent<VolumeFader>();
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.transition = Selectable.Transition.None;
            slider.wholeNumbers = true;
            slider.maxValue = 100;
            slider.fillRect = fill;
            slider.handleRect = thumb;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(level =>
            {
                amount.text = (int)level + "%";
                set((int)level);
            });
        }

        private RectTransform BuildSystemSettings()
        {
            float y = MenuButtonHeight + Theme.S16;
            RectTransform block = SystemPageRect("Settings", y + 11f * SystemRow);
            var header = SystemHeader(block, loc.T("hud.settings"));
            var version = UiKit.Line(header, "v" + Application.version, Theme.F15, UiKit.ActionInk, TextAnchor.MiddleRight);
            version.name = "Build version";
            version.raycastTarget = false;
            UiKit.TopLeft(version.rectTransform, SystemPageWidth - 106, 0, 90, MenuButtonHeight);
            RectTransform row = SystemRowRect(block, ref y, loc.T("settings.language"));
            UiKit.Segmented language = UiKit.MakeTrackSegmented(row, 3, 90f, SystemSegment, i =>
            {
                Language pick = (Language)i;
                if (pick == loc.Current)
                { return; }
                // Rebuilds the HUD: the new one opens this page again.
                ReopenAt = SystemPage.Settings;
                host.SetLanguage(pick);
            });
            language.SetItem(0, null, "한국어");
            language.SetItem(1, null, "English");
            language.SetItem(2, null, "日本語");
            CabinetChoices(language);
            language.Select((int)loc.Current, true);
            VolumeControls(block, ref y);
            row = SystemRowRect(block, ref y, loc.T("log.bubbles"));
            sysBubbles = CabinetSwitch(row, on => host.BubblesEnabled = on);
            row = SystemRowRect(block, ref y, loc.T("settings.lamps"));
            sysLamps = CabinetSwitch(row, on => host.HeadlampsEnabled = on);
            row = SystemRowRect(block, ref y, loc.T("settings.hud"));
            UiKit.UiButton hide = UiKit.Button(row, null, loc.T("settings.hide"), Theme.F18, ButtonKind.Secondary, () =>
            {
                CloseSystem(false);
                hud.SetChromeVisible(false);
            });
            hide.Tip(loc.T("settings.hud"), GameKeys.LabelOf(GameAction.HideHud));
            HangRight(hide.Rt, 108f, 48f);
            row = SystemRowRect(block, ref y, hud.Word("settings.reduce_motion", "모션 줄이기", "Reduce motion"));
            sysMotion = CabinetSwitch(row, on =>
            {
                DeviceSettings.ReduceMotion = on;
                SyncFollowRow();
            });
            row = SystemRowRect(block, ref y, hud.Word("settings.camera_follow", "카메라 따라가기", "Camera follow"));
            sysFollow = UiKit.MakeTrackSegmented(row, 3, 80f, SystemSegment, i => DeviceSettings.CameraFollow = i);
            sysFollow.SetItem(0, null, hud.Word("settings.camera_follow_low", "약", "Loose"));
            sysFollow.SetItem(1, null, hud.Word("settings.camera_follow_mid", "보통", "Normal"));
            sysFollow.SetItem(2, null, hud.Word("settings.camera_follow_high", "강", "Tight"));
            CabinetChoices(sysFollow);
            sysFollow.Select(DeviceSettings.CameraFollow, true);
            followReason = UiKit.Line(row, ColonyText("모션 줄이기 사용 중", "Reduced motion is on", "モーション軽減中"),
                Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
            HangRight(followReason.rectTransform, 240f, SystemSegment);
            SyncFollowRow();
            row = SystemRowRect(block, ref y, loc.T("settings.controls"));
            UiKit.UiButton more = UiKit.IconButton(row, UiKit.Ic("chevron_right"), 48f, ButtonKind.Secondary, () => OpenSystem(SystemPage.Controls));
            HangRight(more.Rt, 48f, 48f);
            return block;
        }

        /// <summary>
        /// The kept saves: one button that saves the mine as it is now, then the list, newest first. A row is its
        /// save's title (day, crew, money) with the time it was written; a click loads it, the cross deletes it, and
        /// both ask first.
        /// </summary>
        private RectTransform BuildSystemSaves()
        {
            float y = MenuButtonHeight + Theme.S16;
            float listHeight = SaveRowsShown * SaveRow;
            RectTransform block = SystemPageRect("Saves", y + MenuButtonHeight + Theme.S16 + listHeight);
            SystemHeader(block, hud.Word("saves.title", "저장 · 불러오기", "Save · Load"));
            UiKit.UiButton save = UiKit.Button(block, UiKit.Ic("save"), hud.Word("saves.now", "지금 저장", "Save now"), Theme.F18, ButtonKind.Light, () =>
            {
                host.KeepSave();
                FillSaves();
            });
            UiKit.TopStrip(save.Rt, 0f, 0f, y, MenuButtonHeight);
            y += MenuButtonHeight + Theme.S16;
            sysSaves = UiKit.MakeScroller(block, SaveRow);
            UiKit.TopLeft(sysSaves.Root, 0f, y, SystemPageWidth, listHeight);
            return block;
        }

        public string SaveTitle(int day, int workers, System.Numerics.BigInteger cents)
        {
            return loc.IsKorean ? day + "일차 · 인부 " + workers + "명 · " + UiFmt.Money(cents) : "Day " + day + " · Crew " + workers + " · " + UiFmt.Money(cents);
        }

        /// <summary>20261207-140355 as 2026-12-07 14:03.</summary>
        private static string SaveTime(string stamp)
        {
            if (stamp == null || stamp.Length != 15)
            { return stamp; }
            return stamp.Substring(0, 4) + "-" + stamp.Substring(4, 2) + "-" + stamp.Substring(6, 2) + " " + stamp.Substring(9, 2) + ":" + stamp.Substring(11, 2);
        }

        private void FillSaves()
        {
            if (sysSaves == null)
            { return; }
            RectTransform content = sysSaves.Content;
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(content.GetChild(i).gameObject);
            }
            host.ListKeptSaves(sysSaveList);
            float rowWidth = SystemPageWidth - 44f - Theme.S4;
            for (int i = 0; i < sysSaveList.Count; i++)
            {
                SaveEntry e = sysSaveList[i];
                string title = SaveTitle(e.Day, e.Workers, e.Cents);
                float y = i * SaveRow;
                UiKit.UiButton row = UiKit.Button(content, null, null, Theme.F15, ButtonKind.Secondary, () => AskLoadSave(e.Slot, title));
                UiKit.TopLeft(row.Rt, 0f, y, rowWidth, SaveRow - Theme.S4);
                row.Tip(loc.T("settings.load_short"));
                var load = UiKit.Icon(row.Rt, UiKit.Ic("play"), 24, Color.white);
                load.raycastTarget = false;
                load.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                UiKit.TopLeft(load.rectTransform, rowWidth - 40, 18, 24, 24);
                Text name = UiKit.Line(row.Rt, title, Theme.F18, UiKit.ActionInk, TextAnchor.MiddleLeft);
                if (name.preferredWidth > rowWidth - 60f)
                {
                    name.fontSize = Theme.F15;
                    name.font = MineArt.Typeface(Theme.F15);
                }
                name.raycastTarget = false;
                name.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                UiKit.TopLeft(name.rectTransform, 12f, 5f, rowWidth - 60f, 24f);
                Text time = UiKit.Line(row.Rt, SaveTime(e.Stamp), Theme.F15, UiKit.ActionDetail, TextAnchor.MiddleLeft);
                time.raycastTarget = false;
                time.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                UiKit.TopLeft(time.rectTransform, 12f, 30f, rowWidth - 24f, 24f);
                UiKit.UiButton drop = UiKit.IconButton(content, UiKit.Ic("delete_save"), 44f, Theme.IconRail, ButtonKind.Danger, () => AskDeleteSave(e.Slot, title));
                UiKit.TopLeft(drop.Rt, rowWidth + Theme.S4, y + 8f, 44f, 44f);
                drop.Tip(hud.Word("saves.delete", "삭제", "Delete"), null);
            }
            sysSaves.SetContentHeight(sysSaveList.Count * SaveRow);
        }

        private void AskLoadSave(string slot, string title)
        {
            Ask(loc.T("settings.load_short"), title, loc.T("settings.load_short"), () =>
            {
                // Loading rebuilds the HUD: the panel is gone with the old one.
                CloseSystem(true);
                host.LoadKeptSave(slot);
            });
        }

        private void AskDeleteSave(string slot, string title)
        {
            Ask(hud.Word("saves.delete", "삭제", "Delete"), title, hud.Word("saves.delete", "삭제", "Delete"), () =>
            {
                host.DeleteKeptSave(slot);
                FillSaves();
            });
        }

        // Reduced motion locks damping without overwriting the player's follow preference.
        private void SyncFollowRow()
        {
            if (followReason == null)
            { return; }
            bool live = !DeviceSettings.ReduceMotion;
            sysFollow.Rt.gameObject.SetActive(live);
            followReason.gameObject.SetActive(!live);
        }

        /// <summary>Key caps and one short word each. The caps are the key table's own labels: a rebinding changes them here too.</summary>
        private RectTransform BuildSystemControls()
        {
            float y = MenuButtonHeight + Theme.S16;
            RectTransform block = SystemPageRect("Controls", y + (keyLines.Length + (w.StageRules ? 1 : 0)) * SystemKeyRow);
            SystemHeader(block, loc.T("settings.controls"));
            // Stage play uses mouse orders in place of instant return and crew recall.
            if (w.StageRules)
            {
                SystemControlRow(block, ref y, loc.T("help.left"), loc.T("ctl.mine"));
                SystemControlRow(block, ref y, GameKeys.LabelOf(GameAction.DigHold), loc.T("ctl.dig_hold"));
                SystemControlRow(block, ref y, loc.T("help.right"), loc.T("ctl.move_sell"));
            }
            for (int i = 0; i < keyLines.Length; i++)
            {
                KeyLine line = keyLines[i];
                if (w.StageRules && (line.A == GameAction.Recall || line.A == GameAction.CallAll))
                { continue; }
                string word = line.Ko == null ? loc.T(line.Key) : hud.Word(line.Key, line.Ko, line.En);
                SystemControlRow(block, ref y, GameKeys.LabelOf(line.A), word, line.B);
            }
            return block;
        }

        private static void SystemControlRow(RectTransform block, ref float y, string key, string word, GameAction second = GameAction.Count)
        {
            float x = SystemKeycap(block, key, 0f, y);
            if (second != GameAction.Count)
            {
                x = SystemKeycap(block, GameKeys.LabelOf(second), x, y);
            }
            Text t = UiKit.Label(block, word, Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            t.lineSpacing = .88f;
            float inset = Mathf.Max(104f, x + 8f);
            UiKit.TopLeft(t.rectTransform, inset, y, SystemPageWidth - inset, SystemKeyRow - 2f);
            if (t.preferredHeight > SystemKeyRow - 2f)
            {
                t.fontSize = Theme.F15;
                t.font = MineArt.Typeface(Theme.F15);
            }
            UiKit.TopStrip(SystemPlate(block, "Rule", Theme.RowDivider), 0f, 0f, y + SystemKeyRow - 2f, 2f);
            y += SystemKeyRow;
        }

        private static float SystemKeycap(RectTransform block, string label, float x, float y)
        {
            RectTransform cap = UiKit.Rect("Key", block);
            MineArt.Frame(cap, Theme.Ink600);
            Text key = UiKit.Bold(cap, label, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            float width = Mathf.Max(38f, Mathf.Ceil(key.preferredWidth * 0.5f) * 2f + 20f);
            UiKit.TopLeft(cap, x, y + 6f, width, 36f);
            UiKit.Stretch(key.rectTransform, 0f, 2f, 0f, 0f);
            return x + width + Theme.S4;
        }
    }

    internal sealed class VolumeFader : Slider
    {
        public override void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) DeviceSettings.AdjustVolume(true);
            base.OnPointerDown(e);
        }

        public override void OnPointerUp(PointerEventData e)
        {
            base.OnPointerUp(e);
            if (e.button == PointerEventData.InputButton.Left)
            {
                DeviceSettings.AdjustVolume(false);
                if (name == "sys_effects" || name == "sys_master") MineAudio.Cue("toggle");
            }
        }

        protected override void OnDisable()
        {
            // Escape can close the page while the mouse is still down.
            DeviceSettings.AdjustVolume(false);
            base.OnDisable();
        }
    }
}
