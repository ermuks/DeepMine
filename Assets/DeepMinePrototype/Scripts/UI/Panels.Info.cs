using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The three quiet sheets: the dialogue log (pooled lines, newest first, a repeated line counted instead of
    /// repeated; critique round 3, D7: 10 px above and below every line, a 24 px fade where the list goes on under the
    /// well's edge; round 4, S3: one line per message, cut with "…" and whole in the row's tooltip when it does not fit),
    /// settings (switches, the key list and the developer tools folded away) and the goal (one hero number, a bar, five facts).
    /// </summary>
    public sealed partial class PanelManager
    {
        // ------------------------------------------------------------------ log

        private const int LogLines = 80;
        private const float LogTop = 40f + Theme.S12;
        /// <summary>The well with no line yet is tall enough for its one sentence.</summary>
        private const float LogEmptyHeight = 96f;
        private const float LogNameWidth = 96f;
        /// <summary>The time column ("방금", "40초", "12분") and its gap to the words (S3: 48 and 16 left lone words on a second line).</summary>
        private const float LogTimeWidth = 32f;
        private const float LogTimeGap = 8f;
        /// <summary>Above and below every line (D7: two-line lines made the pitch uneven).</summary>
        private const float LogRowPad = 10f;
        private const float LogLineHeight = 22f;
        private const float LogFadeHeight = 24f;
        private const string LogEllipsis = "…";

        private sealed class LogRow
        {
            public RectTransform Rt;
            public Text Speaker;
            public Text Body;
            public Text Time;
            public UiTip Tip;
            public DialogueLine Line;
            public float Height;
            public int Count;
            public int AgeStep = -1;
        }

        private UiKit.Scroller logScroller;
        private readonly LogRow[] logRows = new LogRow[LogLines];
        private int logHead = -1;
        private int logUsed;
        private DialogueLine logLast;
        private int logCountShown = -1;
        private float logAgeTimer;
        private Text logEmpty;
        private UiKit.Toggle logBubbles;
        private float logBodyWidth;
        private Image logFade;

        private void BuildLog(View v)
        {
            RectTransform root = v.Root;
            // The well, less 8 px before the name and 16 after the time (the scrollbar's side), the name, 16 px, the words,
            // 8 px and the time.
            float inner = v.Width - 2f * UiKit.Sheet.Pad;
            logBodyWidth = inner - In - LogNameWidth - Theme.S16 - LogTimeGap - LogTimeWidth - Theme.S16;
            Text name = UiKit.Lift(UiKit.Line(root, loc.T("log.bubbles"), Theme.F15, Theme.Mid, TextAnchor.MiddleLeft));
            float width = Mathf.Ceil(name.preferredWidth);
            UiKit.TopLeft(name.rectTransform, In, 0f, width, 40f);
            logBubbles = UiKit.MakeToggle(root, on => host.BubblesEnabled = on);
            UiKit.TopLeft(logBubbles.Rt, In + width + Theme.S8, 4f, 44f, 32f);
            logBubbles.Set(host.BubblesEnabled, true);
            // The lines are a list: in a well under the switch (S1).
            v.Wells.Add(UiKit.MakeBodyWell(root, 0f, LogTop, 0f, 0f));
            logScroller = UiKit.MakeScroller(root, 56f);
            UiKit.Stretch(logScroller.Root, 0, 0, 0, LogTop);
            // The list goes on under the well's lower edge: its last line fades out there instead of being cut (D7).
            // Clear of the well's rounded corners; shown only while there is more below.
            logFade = UiKit.Flat("Fade", root, Theme.Well);
            logFade.sprite = UiKit.FadeUp;
            logFade.raycastTarget = false;
            UiKit.BottomStrip(logFade.rectTransform, Theme.S8, Theme.S8, 0f, LogFadeHeight);
            logFade.enabled = false;
            logScroller.Scroll.onValueChanged.AddListener(OnLogScroll);
            logEmpty = UiKit.Label(root, loc.T("log.empty"), Theme.F15, Theme.Mid, TextAnchor.MiddleCenter);
            UiKit.Stretch(logEmpty.rectTransform, Theme.S24, 0, Theme.S24, LogTop);
        }

        /// <summary>
        /// A new line takes over the oldest row of the ring, unless it says what the newest row already says: then that
        /// row counts it ("×8"). Rows are put in their places again when a line came; ages ("24초 전") are looked at once
        /// a second and written only when they read differently.
        /// </summary>
        private void RefreshLog()
        {
            logBubbles.Set(host.BubblesEnabled);
            List<DialogueLine> log = w.Dialogue.Log;
            int count = log.Count;
            DialogueLine last = count > 0 ? log[count - 1] : null;
            bool changed = count != logCountShown || !ReferenceEquals(last, logLast);
            if (changed)
            {
                TakeLogLines(log, count, last);
            }
            logAgeTimer -= 0.1f;
            if (!changed && logAgeTimer > 0f)
            { return; }
            logAgeTimer = 1f;
            double now = w.Clock.SimTime;
            for (int i = 0; i < logUsed; i++)
            {
                LogRow r = logRows[(logHead - i + LogLines) % LogLines];
                int step = UiFmt.AgoStep(now - r.Line.Time);
                if (step == r.AgeStep)
                { continue; }
                r.AgeStep = step;
                r.Time.text = LogAgo(step);
            }
        }

        /// <summary>"방금", "40초", "12분", "3시간": the column itself says "ago" (S3: "40초 전" needs 44 px of a 32 px column).</summary>
        private string LogAgo(int step)
        {
            if (step <= 0)
            { return loc.T("log.ago_now"); }
            if (step < 100)
            { return UiFmt.Glue(loc.F("log.ago_s", step * 10)); }
            if (step < 10000)
            { return UiFmt.Glue(loc.F("log.ago_m", step - 100)); }
            return UiFmt.Glue(loc.F("log.ago_h", step - 10000));
        }

        private void OnLogScroll(Vector2 position)
        {
            ShowLogFade();
        }

        /// <summary>The fade at the well's edge while lines are hidden under it.</summary>
        private void ShowLogFade()
        {
            RectTransform content = logScroller.Content;
            float hidden = content.sizeDelta.y - logScroller.View.rect.height - content.anchoredPosition.y;
            bool show = hidden > 1f;
            if (logFade.enabled != show)
            {
                logFade.enabled = show;
            }
        }

        /// <summary>The body of the log sheet: the switch and the lines as they are (S2); the screen limits the rest.</summary>
        private float LogHeight()
        {
            return LogTop + Mathf.Max(LogEmptyHeight, logScroller.Content.sizeDelta.y);
        }

        private void TakeLogLines(List<DialogueLine> log, int count, DialogueLine last)
        {
            // How many lines were added since the last look (the list drops its oldest line once it is full).
            int fresh = count;
            for (int i = count - 1; i >= 0 && logLast != null; i--)
            {
                if (ReferenceEquals(log[i], logLast))
                {
                    fresh = count - 1 - i;
                    break;
                }
            }
            fresh = Mathf.Min(fresh, LogLines);
            for (int i = count - fresh; i < count; i++)
            {
                DialogueLine line = log[i];
                LogRow newest = logHead >= 0 ? logRows[logHead] : null;
                if (newest != null && logUsed > 0 && newest.Line.Text == line.Text)
                {
                    // The same words again, whoever says them: one row that counts ("×8" after the words, Low), with the
                    // last speaker and time.
                    newest.Line = line;
                    newest.Count++;
                    newest.AgeStep = -1;
                    newest.Speaker.text = line.SpeakerName;
                    SetLogBody(newest);
                    continue;
                }
                logHead = (logHead + 1) % LogLines;
                logUsed = Mathf.Min(logUsed + 1, LogLines);
                BindLogRow(logHead, line);
            }
            logCountShown = count;
            logLast = last;
            if (count == 0)
            {
                // The log was emptied (another mine was loaded): no row is left over.
                for (int i = 0; i < LogLines; i++)
                {
                    if (logRows[i] != null)
                    {
                        logRows[i].Rt.gameObject.SetActive(false);
                    }
                }
                logUsed = 0;
                logHead = -1;
            }
            float y = 0f;
            int session = -1;
            for (int i = 0; i < logUsed; i++)
            {
                LogRow r = logRows[(logHead - i + LogLines) % LogLines];
                if (session != -1 && r.Line.SessionId != session)
                {
                    // Another conversation: a little air instead of a rule.
                    y += Theme.S12;
                }
                session = r.Line.SessionId;
                r.Rt.anchoredPosition = new Vector2(0f, -y);
                y += r.Height;
            }
            logScroller.SetContentHeight(y);
            logEmpty.gameObject.SetActive(count == 0);
            ShowLogFade();
        }

        private void BindLogRow(int index, DialogueLine line)
        {
            LogRow r = logRows[index];
            if (r == null)
            {
                r = new LogRow();
                r.Rt = UiKit.Rect("Line", logScroller.Content);
                r.Rt.anchorMin = new Vector2(0f, 1f);
                r.Rt.anchorMax = new Vector2(1f, 1f);
                r.Rt.pivot = new Vector2(0.5f, 1f);
                r.Speaker = UiKit.Bold(r.Rt, "", Theme.F15, Theme.Bone, TextAnchor.UpperLeft);
                UiKit.TopLeft(r.Speaker.rectTransform, In, LogRowPad, LogNameWidth, LogLineHeight);
                r.Body = UiKit.Label(r.Rt, "", Theme.F15, Theme.Bone, TextAnchor.UpperLeft);
                r.Body.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.TopLeft(r.Body.rectTransform, In + LogNameWidth + Theme.S16, LogRowPad, logBodyWidth, LogLineHeight);
                r.Time = UiKit.Small(r.Rt, "", TextAnchor.UpperRight);
                r.Time.color = Theme.Low;
                r.Time.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Place(r.Time.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-Theme.S16, -(LogRowPad + 2f)), new Vector2(LogTimeWidth, 20f));
                // A line cut short is whole in its tooltip, beside the sheet (only then does the row take the pointer).
                r.Tip = Outside(UiTip.Set(r.Rt.gameObject, null));
                r.Tip.enabled = false;
                r.Height = LogLineHeight + 2f * LogRowPad;
                r.Rt.sizeDelta = new Vector2(0f, r.Height);
                logRows[index] = r;
            }
            r.Rt.gameObject.SetActive(true);
            r.Line = line;
            r.Count = 1;
            r.AgeStep = -1;
            r.Speaker.text = line.SpeakerName;
            SetLogBody(r);
        }

        /// <summary>
        /// The words of a line on one line (S3), the count glued to the last word ("×2" never alone on a line); when they
        /// do not fit, the words are cut with "…" before the count and the row's tooltip holds them whole. On change only.
        /// </summary>
        private void SetLogBody(LogRow r)
        {
            string text = r.Line.Text;
            string count = r.Count > 1 ? "  <size=13><color=" + Theme.LowHex + ">×" + r.Count.ToString(CultureInfo.InvariantCulture) + "</color></size>" : "";
            string shown = text + count;
            bool cut = LogWidth(r.Body, shown) > logBodyWidth;
            if (cut)
            {
                // The longest start of the words that fits with "…" and the count after it.
                int lo = 0;
                int hi = text.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (LogWidth(r.Body, text.Substring(0, mid).TrimEnd() + LogEllipsis + count) <= logBodyWidth)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }
                shown = text.Substring(0, lo).TrimEnd() + LogEllipsis + count;
            }
            r.Body.text = shown;
            r.Body.raycastTarget = cut;
            r.Tip.enabled = cut;
            if (cut)
            {
                r.Tip.Title = r.Line.SpeakerName;
                r.Tip.Desc = text;
            }
        }

        /// <summary>For screenshots: the newest log line that is cut short (its tooltip holds it whole), or null.</summary>
        private RectTransform FirstCutLogRow()
        {
            for (int i = 0; i < logUsed; i++)
            {
                LogRow r = logRows[(logHead - i + LogLines) % LogLines];
                if (r.Tip.enabled)
                { return r.Rt; }
            }
            return null;
        }

        /// <summary>How wide a text is in the style of this label, in canvas units.</summary>
        private static float LogWidth(Text label, string s)
        {
            TextGenerator gen = label.cachedTextGeneratorForLayout;
            return gen.GetPreferredWidth(s, label.GetGenerationSettings(Vector2.zero)) / label.pixelsPerUnit;
        }

        // ------------------------------------------------------------------ settings

        private const float OptionHeight = 56f;
        private const float OptionButtonWidth = 132f;
        private const float KeyRowHeight = 28f;
        private const float KeyColumn = 72f;
        private const float FoldFade = 0.12f;
        private static readonly float[] devSpeeds = { 1f, 2f, 5f, 20f };

        private UiKit.Scroller settingsScroller;
        private UiKit.Toggle settingsBubbles;
        private UiKit.Toggle settingsLamps;
        private UiKit.Toggle settingsDialogue;
        private UiKit.Segmented settingsSpeed;
        private RectTransform helpHeader;
        private RectTransform helpBlock;
        private CanvasGroup helpGroup;
        private Image helpChevron;
        private RectTransform devHeader;
        private RectTransform devBlock;
        private CanvasGroup devGroup;
        private Image devChevron;
        private float settingsFixedHeight;
        private float helpBlockHeight;
        private float devBlockHeight;
        private bool settingsHelpOpen;
        private bool settingsHelpChosen;
        private bool settingsDevOpen;

        private void BuildSettings(View v)
        {
            settingsScroller = UiKit.MakeScroller(v.Root, OptionHeight);
            UiKit.Stretch(settingsScroller.Root, 0, 0, 0, 0);
            RectTransform content = settingsScroller.Content;
            float y = 0f;
            RectTransform row = OptionRow(content, y, OptionHeight, loc.T("settings.language"), null);
            UiKit.Segmented language = UiKit.MakeTrackSegmented(row, 3, 76f, 28f, i => SwitchLanguage((Language)i));
            language.SetItem(0, null, "한국어");
            language.SetItem(1, null, "English");
            language.SetItem(2, null, "日本語");
            UiKit.Lift(language.Items[0].Label);
            UiKit.Lift(language.Items[1].Label);
            UiKit.Lift(language.Items[2].Label);
            language.Select((int)loc.Current, true);
            AtRight((RectTransform)language.Rt.parent, In, 236f, 36f);
            y += OptionHeight;
            // On or off is one control everywhere: the switch. Segments are for a choice among several. Buttons carry
            // words only; the one glyph left is the Danger one of starting over (S9).
            row = OptionRow(content, y, OptionHeight, loc.T("log.bubbles"), null);
            settingsBubbles = OptionSwitch(row, on => host.BubblesEnabled = on);
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("settings.lamps"), null);
            settingsLamps = OptionSwitch(row, on => host.HeadlampsEnabled = on);
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("settings.hud"), null);
            UiKit.UiButton hide = OptionButton(row, In, null, loc.T("settings.hide"), ButtonKind.Secondary, () => hud.SetChromeVisible(false), OptionButtonWidth);
            hide.Tip(loc.T("settings.hud"), "H");
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("settings.save_title"), loc.T("settings.save_caption"));
            UiKit.UiButton load = OptionButton(row, In, null, loc.T("settings.load_short"), ButtonKind.Secondary, () => host.LoadGame(), OptionButtonWidth);
            load.Tip(loc.T("settings.load_short"), "F9");
            UiKit.UiButton save = OptionButton(row, In + OptionButtonWidth + Theme.S8, null, loc.T("settings.save_short"), ButtonKind.Secondary, () => host.SaveGame(), OptionButtonWidth);
            save.Tip(loc.T("settings.save_short"), "F5");
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("settings.tutorial"), null);
            OptionButton(row, In, null, loc.T("settings.replay"), ButtonKind.Secondary, () => host.StartTutorial(), OptionButtonWidth);
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("front.to_menu"), loc.T("settings.menu_caption"));
            OptionButton(row, In, null, loc.T("settings.leave"), ButtonKind.Secondary, () => host.OpenMainMenu(), OptionButtonWidth);
            y += OptionHeight;
            row = OptionRow(content, y, OptionHeight, loc.T("front.restart"), loc.T("settings.restart_caption"));
            OptionButton(row, In, "restart", loc.T("settings.restart"), ButtonKind.Danger, () => hud.Front.AskRestart(), OptionButtonWidth);
            y += OptionHeight;
            settingsFixedHeight = y;
            if (!settingsHelpChosen)
            {
                // The only list of the controls: open until the tutorial has been played through, folded after.
                settingsHelpOpen = !TutorialDone();
            }
            helpHeader = FoldHeader(content, loc.T("settings.controls"), null, out helpChevron, () =>
            {
                settingsHelpOpen = !settingsHelpOpen;
                settingsHelpChosen = true;
                LayoutSettings();
                RevealFold(helpBlock, helpGroup, settingsHelpOpen);
            });
            helpBlock = BuildHelpBlock(content, v.Width - 2f * UiKit.Sheet.Pad);
            helpGroup = helpBlock.gameObject.AddComponent<CanvasGroup>();
            // The developer tools exist only in a development build or with -dmDev (S10): a player never sees them.
            // Automation does not use them (it calls the host).
            if (DevToolsShown)
            {
                devHeader = FoldHeader(content, loc.T("dev.title"), loc.T("dev.caption"), out devChevron, () =>
                {
                    settingsDevOpen = !settingsDevOpen;
                    LayoutSettings();
                    RevealFold(devBlock, devGroup, settingsDevOpen);
                });
                devBlock = BuildDevBlock(content);
                devGroup = devBlock.gameObject.AddComponent<CanvasGroup>();
            }
            LayoutSettings();
        }

        private static bool DevToolsShown
        {
            get { return Debug.isDebugBuild || GameBootstrap.HasArg("-dmDev"); }
        }

        /// <summary>Every step of the tutorial is a fact of this mine already (see FrontEnd.StepDone).</summary>
        private bool TutorialDone()
        {
            for (int i = 0; i < FrontEnd.TutorialSteps; i++)
            {
                if (!FrontEnd.StepDone(w, i))
                { return false; }
            }
            return true;
        }

        /// <summary>The switch at the right end of an option row. The owner sets it from the game's state (RefreshSettings).</summary>
        private static UiKit.Toggle OptionSwitch(RectTransform row, Action<bool> onChange)
        {
            UiKit.Toggle t = UiKit.MakeToggle(row, onChange);
            // Its hit area is 4 px wider than the pill on both sides: the pill itself ends 12 px from the row's edge.
            AtRight(t.Rt, In - 4f, 44f, 32f);
            return t;
        }

        /// <summary>A text button at the right end of an option row. width 0: as wide as its words need. right: its distance from the row's edge.</summary>
        private static UiKit.UiButton OptionButton(RectTransform row, float right, string icon, string label, ButtonKind kind, UnityEngine.Events.UnityAction onClick, float width)
        {
            UiKit.UiButton b = UiKit.Button(row, icon != null ? UiKit.Ic(icon) : null, label, Theme.F15, kind, onClick);
            if (width <= 0f)
            {
                width = Mathf.Max(88f, Mathf.Ceil(b.Label.preferredWidth) + 2f * Theme.S16 + (icon != null ? Theme.IconInline + Theme.S8 : 0f));
            }
            AtRight(b.Rt, right, width, Theme.ControlH);
            return b;
        }

        /// <summary>A row that opens and closes the block under it: the whole row is the button, a chevron at its right end shows which way.</summary>
        private RectTransform FoldHeader(RectTransform content, string label, string caption, out Image chevron, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform row = OptionRow(content, 0f, OptionHeight, label, caption, action: true);
            UiKit.UiButton b = UiKit.Blank(row, ButtonKind.Ghost, onClick);
            UiKit.Stretch(b.Rt, 0, 1, 0, 0);
            b.Rt.SetAsFirstSibling();
            chevron = UiKit.Icon(row, UiKit.Ic("chevron_down"), Theme.IconInline, UiKit.ActionInk);
            AtRight(chevron.rectTransform, In + 10f, Theme.IconInline, Theme.IconInline);
            return row;
        }

        /// <summary>A block that was just unfolded comes in with a fade and an 8 px rise (120 ms); the sheet has its new height already.</summary>
        private static void RevealFold(RectTransform block, CanvasGroup group, bool open)
        {
            if (!open)
            { return; }
            Vector2 rest = block.anchoredPosition;
            block.anchoredPosition = rest - new Vector2(0f, 8f);
            group.alpha = 0f;
            UiMotion.Pos(block, rest, FoldFade, Ease.OutCubic);
            UiMotion.Alpha(group, 1f, FoldFade, Ease.OutCubic);
        }

        private RectTransform BuildHelpBlock(RectTransform content, float inner)
        {
            RectTransform block = UiKit.Rect("Controls", content);
            float y = Theme.S8;
            // The mouse is drawn, not spelt: a Hangul word in a 13 px keycap smudges.
            HelpLine(block, 0f, y, null, null, "mouse_right", loc.T("help.right_d"));
            y += KeyRowHeight;
            string[] keys = { "G", GameKeys.LabelOf(GameAction.FocusPlayer), null, "WASD", "Esc", "T", "P", "H", "L", "F10", "F5", "F3" };
            string[] second = { null, null, null, null, null, null, null, null, null, null, "F9", null };
            string[] glyphs = { null, null, "mouse_wheel", null, null, null, null, null, null, null, null, null };
            string[] texts = { "help.g_d", "help.space_d", "help.wheel_d", "help.wasd_d", "help.esc_d", "help.t_d", "help.p_d", "help.h_d", "help.l_d", "help.f10_d", "help.f5_d", "help.f3_d" };
            float half = Mathf.Floor(inner * 0.5f);
            for (int i = 0; i < keys.Length; i++)
            {
                HelpLine(block, (i % 2) * half, y, keys[i], second[i], glyphs[i], loc.T(texts[i]));
                if (i % 2 == 1)
                {
                    y += KeyRowHeight;
                }
            }
            helpBlockHeight = y + Theme.S8;
            UiKit.DividerBottom(block, In);
            return block;
        }

        /// <summary>One key (or two) as keycaps, or a mouse glyph, in a fixed column and what it does beside it.</summary>
        private static void HelpLine(RectTransform block, float x, float y, string key, string key2, string glyph, string text)
        {
            float used = Theme.IconInline;
            if (glyph != null)
            {
                Image icon = UiKit.Icon(block, UiKit.Ic(glyph), Theme.IconInline, Theme.Mid);
                UiKit.TopLeft(icon.rectTransform, x + In, y + 4f, Theme.IconInline, Theme.IconInline);
            }
            else
            {
                Image cap = UiKit.Keycap(block, key);
                used = cap.rectTransform.sizeDelta.x;
                UiKit.TopLeft(cap.rectTransform, x + In, y + 4f, used, 20f);
            }
            if (key2 != null)
            {
                Image cap2 = UiKit.Keycap(block, key2);
                UiKit.TopLeft(cap2.rectTransform, x + In + used + 4f, y + 4f, cap2.rectTransform.sizeDelta.x, 20f);
                used += 4f + cap2.rectTransform.sizeDelta.x;
            }
            // The words start in one column; a key too wide for it (a long word in another language) pushes its own line on.
            Text t = UiKit.Lift(UiKit.Caption(block, text, TextAnchor.MiddleLeft));
            UiKit.TopLeft(t.rectTransform, x + In + Mathf.Max(KeyColumn, used + Theme.S8), y, 400f, KeyRowHeight);
        }

        private RectTransform BuildDevBlock(RectTransform content)
        {
            RectTransform block = UiKit.Rect("Dev", content);
            RectTransform row = OptionRow(block, 0f, OptionHeight, loc.T("dev.speed"), null);
            settingsSpeed = UiKit.MakeTrackSegmented(row, devSpeeds.Length, 52f, 28f, i =>
            {
                host.SetSpeed(devSpeeds[i]);
                RefreshSettings();
            });
            for (int i = 0; i < devSpeeds.Length; i++)
            {
                settingsSpeed.SetItem(i, null, "×" + devSpeeds[i].ToString("0", CultureInfo.InvariantCulture));
                UiKit.Lift(settingsSpeed.Items[i].Label);
            }
            AtRight((RectTransform)settingsSpeed.Rt.parent, In, devSpeeds.Length * 52f + 8f, 36f);
            // Whether workers start conversations at all: a tool for whoever tunes them, not a choice of the player's.
            row = OptionRow(block, OptionHeight, OptionHeight, loc.T("log.dialogue"), null);
            settingsDialogue = OptionSwitch(row, on => w.Dialogue.Enabled = on);
            row = OptionRow(block, 2f * OptionHeight, OptionHeight, loc.T("dev.cheats"), null);
            float right = In;
            UiKit.UiButton perf = OptionButton(row, right, null, loc.T("dev.perf"), ButtonKind.Secondary, () => hud.TogglePerf(), 0f);
            right += perf.Rt.sizeDelta.x + Theme.S8;
            UiKit.UiButton spawn = OptionButton(row, right, null, loc.T("dev.spawn20"), ButtonKind.Secondary, () => host.DevSpawnWorkers(20), 0f);
            right += spawn.Rt.sizeDelta.x + Theme.S8;
            UiKit.UiButton million = OptionButton(row, right, null, "+" + UiFmt.Money(100000000), ButtonKind.Secondary, () => host.DevAddMoney(100000000), 0f);
            right += million.Rt.sizeDelta.x + Theme.S8;
            OptionButton(row, right, null, "+" + UiFmt.Money(100000), ButtonKind.Secondary, () => host.DevAddMoney(100000), 0f);
            devBlockHeight = 3f * OptionHeight;
            return block;
        }

        /// <summary>Puts the two folding blocks where they belong and gives the sheet the height of what is shown.</summary>
        private void LayoutSettings()
        {
            float y = settingsFixedHeight;
            UiKit.TopStrip(helpHeader, 0f, 0f, y, OptionHeight);
            y += OptionHeight;
            helpBlock.gameObject.SetActive(settingsHelpOpen);
            helpChevron.rectTransform.localScale = new Vector3(1f, settingsHelpOpen ? -1f : 1f, 1f);
            if (settingsHelpOpen)
            {
                UiKit.TopStrip(helpBlock, 0f, 0f, y, helpBlockHeight);
                y += helpBlockHeight;
            }
            if (devHeader != null)
            {
                UiKit.TopStrip(devHeader, 0f, 0f, y, OptionHeight);
                y += OptionHeight;
                devBlock.gameObject.SetActive(settingsDevOpen);
                devChevron.rectTransform.localScale = new Vector3(1f, settingsDevOpen ? -1f : 1f, 1f);
                if (settingsDevOpen)
                {
                    UiKit.TopStrip(devBlock, 0f, 0f, y, devBlockHeight);
                    y += devBlockHeight;
                }
            }
            settingsScroller.SetContentHeight(y);
            views[(int)PanelId.Settings].Height = y;
            ContentResized(PanelId.Settings);
        }

        /// <summary>Unfolds or folds the key list and the developer tools of the settings sheet (automation screenshots).</summary>
        public void SetFoldsOpen(bool on)
        {
            settingsDevOpen = on;
            settingsHelpOpen = on;
            settingsHelpChosen = true;
            if (views[(int)PanelId.Settings].Built)
            {
                LayoutSettings();
            }
        }

        /// <summary>The switches follow the game: the same setting can be changed from the log sheet or by a key.</summary>
        private void RefreshSettings()
        {
            settingsBubbles.Set(host.BubblesEnabled);
            settingsLamps.Set(host.HeadlampsEnabled);
            if (settingsDialogue == null)
            { return; }
            settingsDialogue.Set(w.Dialogue.Enabled);
            int speed = -1;
            for (int i = 0; i < devSpeeds.Length; i++)
            {
                if (Mathf.Abs(host.SpeedMultiplier - devSpeeds[i]) < 0.01f)
                {
                    speed = i;
                }
            }
            settingsSpeed.Select(speed);
        }

        /// <summary>Switching language rebuilds the whole HUD, so the settings sheet is reopened on the new one (in place, without the slide).</summary>
        private void SwitchLanguage(Language language)
        {
            if (loc.Current == language)
            { return; }
            bool help = settingsHelpOpen;
            bool dev = settingsDevOpen;
            host.SetLanguage(language);
            GameBootstrap boot = host as GameBootstrap;
            if (boot != null && boot.Hud != null && boot.Hud.Panels != this)
            {
                PanelManager next = boot.Hud.Panels;
                next.settingsHelpOpen = help;
                next.settingsHelpChosen = true;
                next.settingsDevOpen = dev;
                next.Show(PanelId.Settings, false);
            }
        }

        // ------------------------------------------------------------------ goal

        private const float GoalRowHeight = 40f;
        private static readonly string[] goalKeys = { "goal.reached", "goal.mined", "goal.earned", "goal.crew", "goal.played", "goal.oil_field" };

        private Text goalHero;
        private Text goalLeft;
        private UiKit.Bar goalBar;
        private readonly Text[] goalValues = new Text[6];
        private int goalOilShown = -1;
        private Text goalFoot;
        private Image goalDevNote;
        private float goalTimer;
        private long goalDepthShown = long.MinValue;
        private long goalReachedShown = long.MinValue;
        private long goalMinedShown = long.MinValue;
        private System.Numerics.BigInteger goalEarnedShown = -1;
        private int goalCrewShown = -1;
        private long goalPlayedShown = -1;
        private int goalFootShown = -1;

        private void BuildGoal(View v)
        {
            RectTransform root = v.Root;
            goalHero = UiKit.Bold(root, "", Theme.F32, Theme.Bone, TextAnchor.MiddleLeft);
            goalHero.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(goalHero.rectTransform, In, In, 0f, 44f);
            goalLeft = UiKit.Line(root, "", Theme.F15, Theme.Mid, TextAnchor.LowerRight);
            UiKit.TopStrip(goalLeft.rectTransform, In, In, 0f, 38f);
            Text caption = UiKit.Caption(root, loc.T(w.StageRules ? "goal.mine_depth" : "goal.hero_caption"), TextAnchor.MiddleLeft);
            UiKit.TopStrip(caption.rectTransform, In, In, 44f, 20f);
            goalBar = UiKit.MakeBar(root, Theme.Bone);
            UiKit.TopStrip(UiKit.BarRect(goalBar), In, In, 72f, 6f);
            float y = 72f + 6f + Theme.S12;
            for (int i = 0; i < goalKeys.Length; i++)
            {
                RectTransform row = UiKit.Rect("Fact", root);
                UiKit.TopStrip(row, 0f, 0f, y, GoalRowHeight);
                string key = w.StageRules && i == 1 ? "goal.now" : goalKeys[i];
                Text label = UiKit.Lift(UiKit.Line(row, loc.T(key), Theme.F15, Theme.Mid, TextAnchor.MiddleLeft));
                UiKit.Stretch(label.rectTransform, In, 0, In, 0);
                goalValues[i] = UiKit.Lift(UiKit.Bold(row, "", Theme.F15, i == 2 ? Theme.Amber : Theme.Bone, TextAnchor.MiddleRight));
                goalValues[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Stretch(goalValues[i].rectTransform, In, 0, In, 0);
                UiKit.DividerBottom(row, In);
                y += GoalRowHeight;
            }
            y += Theme.S12;
            goalFoot = UiKit.Label(root, "", Theme.F15, Theme.Mid, TextAnchor.UpperLeft);
            goalFoot.lineSpacing = 1.15f;
            UiKit.TopStrip(goalFoot.rectTransform, In, In + Theme.IconInline + Theme.S8, y, 44f);
            // Developer tools were used in this mine: said by a quiet glyph and its tooltip, not by a line of text.
            goalDevNote = UiKit.Icon(root, UiKit.Ic("info"), Theme.IconInline, Theme.Low);
            goalDevNote.raycastTarget = true;
            UiKit.Place(goalDevNote.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-In, -y), new Vector2(Theme.IconInline, Theme.IconInline));
            UiTip.Set(goalDevNote.gameObject, loc.T("goal.dev_title"), null, loc.T("goal.dev_note"));
            goalDevNote.gameObject.SetActive(false);
            v.Height = y + 44f;
        }

        /// <summary>Depth and totals change slowly: looked at twice a second, each text written only when its number changed.</summary>
        private void RefreshGoal()
        {
            goalTimer -= 0.1f;
            if (goalTimer > 0f)
            { return; }
            goalTimer = 0.5f;
            bool changed = false;
            // The stage campaign counts the deepest excavation by anyone, including a timed activation.
            double depth = w.StageRules ? w.StageDeepMeters : w.Player.DepthMeters;
            long depthKey = (long)Math.Round(depth * 10.0);
            if (depthKey != goalDepthShown)
            {
                changed = true;
                goalDepthShown = depthKey;
                goalHero.text = UiFmt.Length(depth);
                goalLeft.text = loc.F("goal.of", HudController.GoalText(w));
                goalBar.Set(Mathf.Clamp01((float)(depth / HudController.GoalDepthMeters(w))));
            }
            long reached = (long)Math.Round(w.MaxReachedDepthMeters * 10.0);
            if (reached != goalReachedShown)
            {
                goalReachedShown = reached;
                goalValues[0].text = UiFmt.Length(w.MaxReachedDepthMeters);
            }
            long detail = w.StageRules ? (long)Math.Round(w.Player.DepthMeters * 10.0) : w.MaxMinedDepthCells;
            if (detail != goalMinedShown)
            {
                goalMinedShown = detail;
                goalValues[1].text = UiFmt.Length(w.StageRules ? w.Player.DepthMeters : w.MaxMinedDepthCells * WorldConstants.CellSize);
            }
            if (w.Wallet.LifetimeEarnedCents != goalEarnedShown)
            {
                changed = true;
                goalEarnedShown = w.Wallet.LifetimeEarnedCents;
                goalValues[2].text = UiFmt.Money(goalEarnedShown);
            }
            if (w.Crew.Count != goalCrewShown)
            {
                changed = true;
                goalCrewShown = w.Crew.Count;
                goalValues[3].text = loc.F("hud.crew_total", goalCrewShown.ToString("N0", CultureInfo.InvariantCulture));
            }
            // In whole minutes ("12분", "3시간 20분"); under a minute, in steps of ten seconds.
            long played = w.Clock.SimTime < 60.0 ? (long)(w.Clock.SimTime / 10.0) * 10 : (long)(w.Clock.SimTime / 60.0) * 60;
            if (played != goalPlayedShown)
            {
                changed = true;
                goalPlayedShown = played;
                goalValues[4].text = UiFmt.Span(played, loc);
            }
            // The campaign ends on installation. Classic mode tracks the first crude sale.
            if (w.StageRules)
            {
                int status = w.OilPipeInstalled ? 2 : w.OilFieldReached ? 1 : 0;
                if (status != goalOilShown)
                {
                    goalOilShown = status;
                    goalValues[5].text = status == 0 ? "–" : loc.T(status == 1 ? "stage.oil_found" : "goal.pipe_done");
                    goalValues[5].color = status == 2 ? Theme.Positive : Theme.Bone;
                    goalFoot.text = loc.T(status == 0 ? "goal.pipe_hint" : status == 1 ? "goal.pipe_install" : "stage.oil_thanks");
                    goalFoot.color = status == 2 ? Theme.Positive : status == 1 ? Theme.Amber : Theme.Mid;
                }
                if (goalDevNote.gameObject.activeSelf != w.DevToolsUsed) goalDevNote.gameObject.SetActive(w.DevToolsUsed);
                return;
            }
            int oil = (w.OilFieldReached ? 1 : 0) + (w.OilFirstSoldAt >= 0 ? 2 : 0);
            if (oil != goalOilShown)
            {
                goalOilShown = oil;
                goalValues[5].text = oil == 0 ? "–" : UiFmt.Glue(loc.F(oil >= 2 ? "goal.oil_sold_at" : "goal.oil_reached_at", GameClockText(w.OilFieldReached ? w.OilFieldReachedAt : w.OilFirstSoldAt), GameClockText(w.OilFirstSoldAt)));
            }
            int foot = (w.GoalReached ? 2 : 0) + (w.DevToolsUsed ? 1 : 0);
            // The closing words quote depth, earnings, crew and time: written again only when one of those moved.
            if (foot == goalFootShown && !(w.GoalReached && changed))
            { return; }
            goalFootShown = foot;
            goalFoot.color = w.GoalReached ? Theme.Positive : Theme.Mid;
            goalFoot.text = w.GoalReached ? loc.F("goal.text", UiFmt.Length(w.Player.DepthMeters), UiFmt.Money(w.Wallet.LifetimeEarnedCents), w.Crew.Count, UiFmt.Span(w.Clock.SimTime, loc)) : loc.T("goal.hint");
            goalDevNote.gameObject.SetActive(w.DevToolsUsed);
        }

        /// <summary>Game time since the start as "3:07" (hours:minutes).</summary>
        private static string GameClockText(double seconds)
        {
            long minutes = (long)(seconds / 60.0);
            return (minutes / 60).ToString(CultureInfo.InvariantCulture) + ":" + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
