using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Recruit: the applicants as rows of a list in a well on the left, the chosen one's resume on the right. One Amber
    /// button hires for the price it shows; keeping, turning away, choosing who to compare with and hiring in someone's
    /// place are small buttons with tooltips. The three stats that decide come first, each change 8 px left of its
    /// value; the life story is folded under "이력 보기" (S4). Rows are pooled and re-bound only when the queue or the
    /// choice changed. The sheet is as tall as what it holds; with nobody waiting it is one small block 400 wide whose
    /// biggest number is the time until the next applicant (S2). With one applicant there is no list to choose from: the
    /// resume alone, 520 wide (critique round 3, D5). Keeping a resume is a button with its word, "보관". The list's well
    /// is as tall as its cards; when the shown applicant leaves (hired, sent away) or the list column comes or goes, the
    /// old content fades to a quarter in 60 ms where it was while the sheet eases, and the new one rises from there (round 4, S5).
    /// Overhaul v5 (storyboard 3 and 4): a card ends in the ore the applicant may mine and its level, and its second
    /// line is the price, so twelve applicants are compared without a click; the resume says "Lv 22" large with the ore
    /// under it. A resume counts as looked at when its card is clicked, or after one second shown by itself on the open
    /// screen; until then its portrait carries a small dot. While this screen is open a full queue is left as it is
    /// (the clock stands at 00:00 with a pause glyph); when arrivals have stopped the clock's place says so. Applicants
    /// who left since the last visit are a "−n" beside the count, once. The price shown is the price charged.
    /// </summary>
    public sealed partial class PanelManager
    {
        private const float RecruitWidth = 820f;
        private const float RecruitEmptyWidth = 400f;
        /// <summary>One applicant: the resume alone (D5).</summary>
        private const float RecruitSingleWidth = 520f;
        private const float CardWidth = 300f;
        private const float CardHeight = 72f;
        private const float CardStep = CardHeight;
        private const float RecruitTop = 32f + Theme.S12;
        private const float StatRowHeight = 44f;
        private const float InfoRowHeight = 30f;
        private const float FoldHeight = 32f;
        private const float HireWidth = 184f;
        private const float EmptyBlock = 120f;
        private const float RecruitFade = 0.12f;
        /// <summary>
        /// The content of the sheet before a hire or a refusal fades in this (S5), evenly, to a quarter: one set of widgets
        /// shows both, so faded to nothing the sheet was an empty shell for a frame or two (h2a). The new content comes from there.
        /// </summary>
        private const float RecruitOut = 0.06f;
        private const float RecruitDip = 0.25f;

        private sealed class ResumeCard
        {
            public UiKit.UiButton Button;
            public MinerPortrait Face;
            public Image Shoulders;
            public Text Name;
            public Text Sub;
            public Image Held;
            public Image Divider;
            public Resume Resume;
            /// <summary>The ore the applicant may mine at hire, and the level, at the card's right end.</summary>
            public Image Ore;
            public Text Level;
            /// <summary>Not looked at yet: a 6 px dot at the portrait's corner (a shape, not a colour).</summary>
            public Image Unseen;
            public long Cost = -1;
        }

        private Resume selectedResume;
        private int replaceIndex = -1;
        private Text recruitCount;
        private Text recruitNext;
        private UiKit.BodyWell recruitWell;
        /// <summary>1: the list column is shown (two applicants or more), 0: the resume alone, -1: not laid out yet.</summary>
        private int recruitListShown = -1;
        private UiKit.Scroller cardScroller;
        private readonly List<ResumeCard> resumeCards = new List<ResumeCard>();
        private RectTransform resumePane;
        private CanvasGroup resumeGroup;
        private float resumeHeight;
        private RectTransform recruitEmpty;
        private CanvasGroup recruitEmptyGroup;
        private Text recruitHero;
        private UiKit.Bar recruitBar;
        private MinerPortrait resumeFace;
        private Image resumeShoulders;
        private Text resumeName;
        private Text resumeSub;
        private UiKit.UiButton compareButton;
        private readonly Text[] statValues = new Text[3];
        private readonly Text[] statDeltas = new Text[3];
        private readonly Text[] infoValues = new Text[5];
        private float historyTop;
        private UiKit.UiButton historyButton;
        private Image historyChevron;
        private RectTransform historyBlock;
        private CanvasGroup historyGroup;
        private float historyBlockHeight;
        private bool historyOpen;
        private RectTransform answerRow;
        private UiKit.UiButton holdButton;
        private UiKit.UiButton rejectButton;
        private UiTip holdTip;
        private UiKit.UiButton replaceButton;
        private UiTip replaceTip;
        private UiKit.BuyButton hireButton;
        private string hirePriceText;
        private int recruitSignature = int.MinValue;
        private int recruitCountShown = -1;
        private int recruitSecsShown = -1;
        private Resume resumeShown;
        private int recruitEmptyShown = -1;
        private long hireCostShown = -1;
        private int hireStateShown = -1;
        private int compareShown = int.MinValue;
        private int compareCrewShown = -1;
        private Resume compareResumeShown;
        private System.Numerics.BigInteger hireShortShown = -1;
        /// <summary>How many cards the list's well is as tall as (S5).</summary>
        private int recruitWellCards = -1;
        /// <summary>The old content is fading out (S5): the new one is laid out when it is gone, at recruitSwapUntil.</summary>
        private bool recruitSwap;
        private float recruitSwapUntil;
        private bool recruitSwapGrows;
        private Vector2 recruitSwapFrom;
        /// <summary>The new content is being bound after a swap: the view fades in as one, so its parts do not fade on their own.</summary>
        private bool recruitQuiet;
        /// <summary>Set by whoever covers the sheet without closing it (the Esc panel): reading time does not add up under it.</summary>
        public bool RecruitCovered;
        private readonly ResumeReadTimer readTimer = new ResumeReadTimer();
        private bool recruitScreenUp;
        private RectTransform recruitEvicted;
        private Text recruitEvictedText;
        private UiTip recruitEvictedTip;
        private int recruitEvictedShown;
        private int recruitEvictedDrawn = -1;
        private RectTransform recruitStage;
        private Image recruitStageOre;
        private UiTip recruitStageTip;
        private int recruitStageShown = -1;
        private Image recruitHeldGlyph;
        private Vector2 recruitNextAt;
        private Text resumeLevel;
        private Image resumeOre;
        private Text resumeUntil;
        private int recruitCardWrites;

        /// <summary>Cards and resumes written since the sheet was made: no more while nothing changes.</summary>
        public int RecruitWrites
        {
            get { return recruitCardWrites; }
        }

        private void BuildRecruit(View v)
        {
            RectTransform root = v.Root;
            recruitCount = UiKit.Lift(UiKit.Bold(root, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            recruitCount.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(recruitCount.rectTransform, In, 0f, CardWidth, 32f);
            // What the old footnote said, for whoever asks: looks and life story never change the numbers.
            // The picture stays 20 px; what the pointer has to find is 32 x 32 round it.
            Image infoHit = UiKit.Flat("InfoHit", root, Theme.Clear);
            UiKit.Place(infoHit.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-In + 6f, 0f), new Vector2(32f, 32f));
            Image info = UiKit.Icon(infoHit.transform, UiKit.Ic("info"), Theme.IconInline, Theme.Low);
            UiKit.Center(info.rectTransform, 0f, 0f, Theme.IconInline, Theme.IconInline);
            UiTip.Set(infoHit.gameObject, loc.T("recruit.info_title"), null, loc.T("resume.note"));
            recruitNext = UiKit.Lift(UiKit.Caption(root, "", TextAnchor.MiddleRight));
            recruitNextAt = new Vector2(-(In + Theme.IconInline + Theme.S8), 0f);
            UiKit.Place(recruitNext.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), recruitNextAt, new Vector2(300f, 32f));
            // Held at 00:00 while this screen is open: a still glyph after the clock, the size of its digits.
            recruitHeldGlyph = UiKit.Icon(root, UiKit.Ic("pause", Theme.IconSmall), Theme.IconSmall, Theme.Mid);
            UiKit.Place(recruitHeldGlyph.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(recruitNextAt.x, -8f), new Vector2(Theme.IconSmall, Theme.IconSmall));
            recruitHeldGlyph.gameObject.SetActive(false);
            BuildRecruitChips(root);
            // The applicants are a list: rows in a well, the chosen one raised (S1).
            recruitWell = UiKit.MakeBodyColumn(root, 0f, RecruitTop, CardWidth);
            v.Wells.Add(recruitWell);
            cardScroller = UiKit.MakeScroller(root, CardStep);
            RectTransform list = cardScroller.Root;
            list.anchorMin = new Vector2(0f, 0f);
            list.anchorMax = new Vector2(0f, 1f);
            list.pivot = new Vector2(0f, 1f);
            list.offsetMin = new Vector2(0f, 0f);
            list.offsetMax = new Vector2(CardWidth, -RecruitTop);
            BuildRecruitEmpty(root);
            resumePane = UiKit.Rect("Resume", root);
            UiKit.Stretch(resumePane, CardWidth + Theme.S16, 0, In, RecruitTop);
            recruitListShown = 1;
            resumeGroup = resumePane.gameObject.AddComponent<CanvasGroup>();
            BuildResumePane(resumePane);
            resumeHeight = LayoutResume();
        }

        /// <summary>
        /// Nobody waiting. What the player wants to know then is when someone comes: that is the one big number, with a
        /// thin bar filling towards it. Centred in a sheet that is only as tall and as wide as this.
        /// </summary>
        private void BuildRecruitEmpty(RectTransform root)
        {
            recruitEmpty = UiKit.Rect("Empty", root);
            UiKit.TopStrip(recruitEmpty, 0f, 0f, RecruitTop, EmptyBlock);
            recruitEmptyGroup = recruitEmpty.gameObject.AddComponent<CanvasGroup>();
            Image icon = UiKit.Icon(recruitEmpty, UiKit.Ic("recruit"), Theme.IconRail, Theme.Seen(Theme.Bone, 0.45f));
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(Theme.IconRail, Theme.IconRail));
            Text caption = UiKit.Lift(UiKit.Caption(recruitEmpty, loc.T("recruit.next_caption"), TextAnchor.MiddleCenter));
            UiKit.TopStrip(caption.rectTransform, 0f, 0f, Theme.IconRow + Theme.S8, 20f);
            recruitHero = UiKit.Bold(recruitEmpty, "", Theme.F32, Theme.Bone, TextAnchor.MiddleCenter);
            recruitHero.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(recruitHero.rectTransform, 0f, 0f, Theme.IconRow + Theme.S8 + 20f, 44f);
            recruitBar = UiKit.MakeBar(recruitEmpty, Theme.Bone);
            UiKit.Place(UiKit.BarRect(recruitBar), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -(Theme.IconRow + Theme.S8 + 20f + 44f + Theme.S8)), new Vector2(200f, 4f));
            recruitEmpty.gameObject.SetActive(false);
        }

        /// <summary>The resume: who, the three numbers that decide, the life story folded away, the answer buttons.</summary>
        private void BuildResumePane(RectTransform pane)
        {
            Image disc = UiKit.Pill("Disc", pane, Theme.ControlFill);
            disc.sprite = UiKit.CircleSprite;
            disc.type = Image.Type.Simple;
            disc.raycastTarget = false;
            UiKit.TopLeft(disc.rectTransform, 0f, 0f, 64f, 64f);
            // The shirt under the face, as in the crew's list (D9).
            resumeShoulders = UiKit.Shoulders(disc.transform, 64f);
            resumeFace = MinerPortrait.Badge(disc.transform, 64f);
            resumeName = UiKit.Bold(pane, "", Theme.F24, Theme.Bone, TextAnchor.MiddleLeft);
            resumeName.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(resumeName.rectTransform, 80f, ResumeLevelWidth, 4f, 32f);
            resumeSub = UiKit.Line(pane, "", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopStrip(resumeSub.rectTransform, 80f, ResumeLevelWidth, 38f, 22f);
            // The level is the resume's biggest number, top right; under it the ore that level may mine ("석탄까지").
            Text lv = UiKit.Lift(UiKit.Caption(pane, "Lv", TextAnchor.LowerRight));
            UiKit.Place(lv.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-64f, -6f), new Vector2(40f, 24f));
            resumeLevel = UiKit.Bold(pane, "", Theme.F32, Theme.Bone, TextAnchor.MiddleRight);
            resumeLevel.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(resumeLevel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, 2f), new Vector2(60f, 40f));
            resumeUntil = UiKit.Lift(UiKit.Caption(pane, "", TextAnchor.MiddleRight));
            resumeUntil.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(resumeUntil.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -40f), new Vector2(120f, 22f));
            resumeOre = UiKit.Icon(pane, null, Theme.IconInline, Color.white);
            UiKit.Place(resumeOre.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -41f), new Vector2(Theme.IconInline, Theme.IconInline));
            // Work stats first: they are the only part of a resume that changes what the worker does.
            float y = 64f + Theme.S24;
            Text statsCaption = UiKit.Lift(UiKit.Caption(pane, loc.T("resume.stats"), TextAnchor.MiddleLeft));
            UiKit.TopStrip(statsCaption.rectTransform, 0f, 0f, y, 32f);
            // Who the numbers are measured against: a chip, since a click on it changes that.
            compareButton = UiKit.Button(pane, UiKit.Ic("chevron_right"), "", Theme.F15, ButtonKind.Secondary, CycleCompare);
            compareButton.Icon.transform.SetAsLastSibling();
            UiKit.Size(compareButton.Icon, 16f, 16f);
            HorizontalLayoutGroup compareRow = compareButton.Rt.GetComponent<HorizontalLayoutGroup>();
            compareRow.padding = new RectOffset(12, 8, 0, 0);
            compareRow.spacing = 4;
            compareButton.Tip(loc.T("recruit.compare_title"), null, loc.T("recruit.compare_tip")).At(TipSide.Above);
            UiKit.Place(compareButton.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -y), new Vector2(160f, 32f));
            y += 32f + Theme.S4;
            string[] statKeys = { "stat.mineRate", "stat.moveSpeed", "stat.stamina" };
            for (int i = 0; i < 3; i++)
            {
                RectTransform row = UiKit.Rect("Stat", pane);
                UiKit.TopStrip(row, 0f, 0f, y, StatRowHeight);
                Text label = UiKit.Lift(UiKit.Line(row, loc.T(statKeys[i]), Theme.F15, Theme.Mid, TextAnchor.MiddleLeft));
                UiKit.Stretch(label.rectTransform, 0, 0, 0, 0);
                statValues[i] = UiKit.Lift(UiKit.Bold(row, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight));
                statValues[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Place(statValues[i].rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(120f, 0f));
                // Right-aligned, 8 px left of its value's first digit (placed when the value is written).
                statDeltas[i] = UiKit.Lift(UiKit.Small(row, "", TextAnchor.MiddleRight));
                UiKit.Place(statDeltas[i].rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-(120f + Theme.S8), 0f), new Vector2(80f, 0f));
                UiKit.DividerBottom(row, 0f);
                y += StatRowHeight;
            }
            y += Theme.S12;
            historyTop = y;
            // The life story: who wants to read it opens it; it is closed by default and stays as the player left it.
            historyButton = UiKit.Blank(pane, ButtonKind.Ghost, ToggleHistory);
            UiKit.TopStrip(historyButton.Rt, -In, -In, y, FoldHeight);
            Text fold = UiKit.Lift(UiKit.Line(historyButton.Rt, loc.T("recruit.history"), Theme.F15, UiKit.ActionInk, TextAnchor.MiddleLeft));
            UiKit.Stretch(fold.rectTransform, In, 0, 0, 0);
            historyChevron = UiKit.Icon(historyButton.Rt, UiKit.Ic("chevron_down"), Theme.IconSmall, UiKit.ActionInk);
            UiKit.Place(historyChevron.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(In + Mathf.Ceil(fold.preferredWidth) + Theme.S8 + Theme.IconSmall * 0.5f, 0f), new Vector2(Theme.IconSmall, Theme.IconSmall));
            historyBlock = UiKit.Rect("History", pane);
            historyGroup = historyBlock.gameObject.AddComponent<CanvasGroup>();
            string[] infoKeys = { "resume.school", "resume.hobby", "resume.skill", "resume.family", "resume.motivation" };
            float hy = Theme.S4;
            for (int i = 0; i < infoKeys.Length; i++)
            {
                // What each line is, in Mid at the size of body text; what it says, in Bone beside it.
                Text label = UiKit.Lift(UiKit.Caption(historyBlock, loc.T(infoKeys[i]), TextAnchor.MiddleLeft));
                UiKit.TopLeft(label.rectTransform, 0f, hy, 96f, InfoRowHeight);
                if (i < infoKeys.Length - 1)
                {
                    infoValues[i] = UiKit.Lift(UiKit.Line(historyBlock, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
                    UiKit.TopStrip(infoValues[i].rectTransform, 104f, 0f, hy, InfoRowHeight);
                    hy += InfoRowHeight;
                    continue;
                }
                // The last line is a sentence in the applicant's words: it may take two lines, and has room for them.
                infoValues[i] = UiKit.Label(historyBlock, "", Theme.F15, Theme.Bone, TextAnchor.UpperLeft);
                infoValues[i].verticalOverflow = VerticalWrapMode.Truncate;
                UiKit.TopStrip(infoValues[i].rectTransform, 104f, 0f, hy + 4f, 44f);
                hy += 48f;
            }
            historyBlockHeight = hy;
            // The answer to this resume, right under it: keep or turn away on the left, hire on the right.
            answerRow = UiKit.Rect("Answer", pane);
            Image line = UiKit.Flat("Divider", answerRow, Theme.Hairline);
            line.raycastTarget = false;
            UiKit.TopStrip(line.rectTransform, 0f, 0f, 0f, 1f);
            float by = Theme.S12 + 1f;
            // Keeping carries its word (D5: a bookmark alone said nothing).
            holdButton = UiKit.Button(answerRow, UiKit.Ic("hold"), loc.T("recruit.hold"), Theme.F15, ButtonKind.Secondary, ToggleHold);
            float holdWidth = Theme.S12 + Theme.IconInline + Theme.S8 + Mathf.Ceil(holdButton.Label.preferredWidth) + Theme.S12;
            UiKit.TopLeft(holdButton.Rt, 0f, by, holdWidth, Theme.ControlH);
            holdTip = holdButton.Tip(loc.T("recruit.hold"), null, loc.T("recruit.hold_tip")).At(TipSide.Above);
            // 12 px from "keep": the one that sends the applicant away is not a slip of the pointer from it.
            UiKit.UiButton reject = UiKit.IconButton(answerRow, UiKit.Ic("reject"), Theme.ControlH, Theme.IconInline, ButtonKind.Danger, RejectSelected);
            UiKit.TopLeft(reject.Rt, holdWidth + Theme.S12, by, Theme.ControlH, Theme.ControlH);
            rejectButton = reject;
            reject.Tip(loc.T("recruit.reject"), null, loc.T("recruit.reject_tip")).At(TipSide.Above);
            hireButton = UiKit.MakeBuyButton(answerRow, 0f, HireWidth, HireSelected);
            UiKit.Place(hireButton.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -by), new Vector2(HireWidth, Theme.ControlH));
            hireButton.Tip.Provider = this;
            hireButton.Tip.At(TipSide.Above);
            // Hiring in someone's place is not guessable from two arrows: the button carries its word, the tooltip what it swaps.
            replaceButton = UiKit.Button(answerRow, UiKit.Ic("swap"), loc.T("recruit.replace_short"), Theme.F15, ButtonKind.Secondary, ReplaceSelected);
            float replaceWidth = Theme.S12 + Theme.IconInline + Theme.S8 + Mathf.Ceil(replaceButton.Label.preferredWidth) + Theme.S12;
            UiKit.Place(replaceButton.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-(HireWidth + Theme.S8), -by), new Vector2(replaceWidth, Theme.ControlH));
            replaceTip = replaceButton.Tip(loc.T("recruit.replace_short"), null, loc.T("recruit.replace_tip")).At(TipSide.Above);
        }

        /// <summary>Puts the life story (if open) and the answer row under the stats. Returns the resume's height.</summary>
        private float LayoutResume()
        {
            float y = historyTop + FoldHeight;
            historyBlock.gameObject.SetActive(historyOpen);
            historyChevron.rectTransform.localScale = new Vector3(1f, historyOpen ? -1f : 1f, 1f);
            if (historyOpen)
            {
                UiKit.TopStrip(historyBlock, 0f, 0f, y, historyBlockHeight);
                y += historyBlockHeight;
            }
            y += Theme.S12;
            float answer = 1f + Theme.S12 + Theme.ControlH;
            UiKit.TopStrip(answerRow, 0f, 0f, y, answer);
            return y + answer;
        }

        /// <summary>Opens or folds the life story; the sheet grows or shrinks in place and the block comes in with a fade and a rise.</summary>
        private void ToggleHistory()
        {
            historyOpen = !historyOpen;
            resumeHeight = LayoutResume();
            if (historyOpen)
            {
                RevealFold(historyBlock, historyGroup, true);
            }
            MeasureRecruit(views[(int)PanelId.Recruit]);
            ContentResized(PanelId.Recruit);
        }

        /// <summary>For screenshots: the life story of the shown resume open or folded.</summary>
        public void SetHistoryOpen(bool on)
        {
            if (historyOpen == on || !views[(int)PanelId.Recruit].Built)
            { return; }
            ToggleHistory();
        }

        /// <summary>
        /// Width and body height for what the queue holds: the empty block 400 wide, one resume alone 520 wide (D5), else
        /// the list beside the resume.
        /// </summary>
        private void MeasureRecruit(View v)
        {
            int n = w.Recruitment.Pending.Count;
            v.Width = n == 0 ? RecruitEmptyWidth : (n == 1 ? RecruitSingleWidth : RecruitWidth);
            v.Height = RecruitTop + (n == 0 ? EmptyBlock : (n == 1 ? resumeHeight : Mathf.Max(resumeHeight, n * CardStep)));
        }

        /// <summary>The list column only from two applicants on; with one, the resume takes the whole body.</summary>
        private void LayoutRecruitColumns(int n)
        {
            int list = n >= 2 ? 1 : 0;
            if (list == recruitListShown)
            { return; }
            recruitListShown = list;
            recruitWell.Rt.gameObject.SetActive(list == 1);
            cardScroller.Root.gameObject.SetActive(list == 1);
            UiKit.Stretch(resumePane, list == 1 ? CardWidth + Theme.S16 : In, 0, In, RecruitTop);
        }

        private ResumeCard CardAt(int index)
        {
            if (index < resumeCards.Count)
            {
                resumeCards[index].Button.Rt.gameObject.SetActive(true);
                return resumeCards[index];
            }
            ResumeCard c = new ResumeCard();
            c.Button = UiKit.Blank(cardScroller.Content, ButtonKind.Ghost, () =>
            {
                if (selectedResume != c.Resume)
                { MineAudio.Cue("paper"); }
                selectedResume = c.Resume;
                // A click is a look: seen at once (and from now on this one may make room for a new applicant).
                w.Recruitment.MarkSeen(c.Resume);
                RefreshRecruit();
            });
            UiKit.TopStrip(c.Button.Rt, 0f, 0f, index * CardStep, CardHeight);
            // The chosen applicant is the raised row of the list, with the bar of a selection on its left edge.
            c.Button.SetSelectedColors(Theme.Amber, UiKit.ActionInk);
            c.Button.SetAccent(true, Theme.Bone);
            Image disc = UiKit.Pill("Disc", c.Button.Rt, Theme.ControlFill);
            disc.sprite = UiKit.CircleSprite;
            disc.type = Image.Type.Simple;
            disc.raycastTarget = false;
            UiKit.TopLeft(disc.rectTransform, In, Theme.S12, 48f, 48f);
            c.Shoulders = UiKit.Shoulders(disc.transform, 48f);
            c.Face = MinerPortrait.Badge(disc.transform, 48f);
            c.Name = UiKit.Bold(c.Button.Rt, "", Theme.F18, UiKit.ActionInk, TextAnchor.MiddleLeft);
            c.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(c.Name.rectTransform, In + 48f + Theme.S12, CardLevelWidth, 12f, 26f);
            // The price where the two work stats were (Q-M5): Amber, as every price. The stats are on the resume.
            c.Sub = UiKit.Bold(c.Button.Rt, "", Theme.F15, UiKit.ActionGain, TextAnchor.MiddleLeft);
            c.Sub.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(c.Sub.rectTransform, In + 48f + Theme.S12, In + 24f, 40f, 20f);
            c.Level = UiKit.Bold(c.Button.Rt, "", Theme.F18, UiKit.ActionInk, TextAnchor.MiddleRight);
            c.Level.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(c.Level.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-In, -12f), new Vector2(36f, 26f));
            c.Ore = UiKit.Icon(c.Button.Rt, null, Theme.IconInline, Color.white);
            UiKit.Place(c.Ore.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-(In + 36f + Theme.S4), -15f), new Vector2(Theme.IconInline, Theme.IconInline));
            c.Held = UiKit.Icon(c.Button.Rt, UiKit.Ic("hold"), 16f, UiKit.ActionDetail);
            UiKit.Place(c.Held.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-In, -42f), new Vector2(16f, 16f));
            c.Unseen = UiKit.Pill("New", c.Button.Rt, UiKit.ActionInk);
            c.Unseen.sprite = UiKit.CircleSprite;
            c.Unseen.type = Image.Type.Simple;
            c.Unseen.raycastTarget = false;
            UiKit.TopLeft(c.Unseen.rectTransform, In + 48f - 4f, Theme.S12 - 2f, 6f, 6f);
            c.Divider = UiKit.DividerBottom(c.Button.Rt, In);
            resumeCards.Add(c);
            return c;
        }

        // ------------------------------------------------------------------ actions

        /// <summary>For screenshots: the next worker to compare the applicant with.</summary>
        public void CompareNext()
        {
            CycleCompare();
        }

        /// <summary>For screenshots: keeps the shown resume, or lets it go again.</summary>
        public void HoldSelected()
        {
            ToggleHold();
        }

        private void ToggleHold()
        {
            if (selectedResume == null)
            { return; }
            selectedResume.onHold = !selectedResume.onHold;
            MineAudio.Cue("toggle");
            RefreshRecruit();
        }

        private void RejectSelected()
        {
            if (selectedResume == null)
            { return; }
            Resume r = selectedResume;
            SelectNeighbour(r);
            w.Recruitment.Remove(r);
            MineAudio.Cue("paper");
            RefreshRecruit();
        }

        private void HireSelected()
        {
            if (selectedResume == null)
            { return; }
            Resume r = selectedResume;
            SelectNeighbour(r);
            // The price on the button is the price charged: if the crew changed under it, nothing is paid (QA-2).
            WorkerAgent a = w.Hire(r, null, hireCostShown);
            if (a == null)
            {
                MineAudio.Cue("reject");
                selectedResume = r;
                RefreshRecruit();
                return;
            }
            MineAudio.Cue("hire");
            w.NoteIntervention(InterventionKind.Hire);
            hud.ShowToast("hired", loc.F("toast.hired", a.Name(loc.IsKorean)), Theme.Positive);
            RefreshRecruit();
        }

        private void ReplaceSelected()
        {
            if (selectedResume == null || replaceIndex < 0 || replaceIndex >= w.Crew.Count)
            { return; }
            Resume r = selectedResume;
            WorkerAgent old = w.Crew.Workers[replaceIndex];
            SelectNeighbour(r);
            WorkerAgent a = w.Hire(r, old, hireCostShown);
            if (a == null)
            {
                MineAudio.Cue("reject");
                selectedResume = r;
                RefreshRecruit();
                return;
            }
            MineAudio.Cue("hire");
            w.NoteIntervention(InterventionKind.Hire);
            w.NoteIntervention(InterventionKind.Dismiss);
            w.Crew.Dismiss(old);
            hud.ShowToast("hired", loc.F("toast.replaced", old.Name(loc.IsKorean), a.Name(loc.IsKorean)), Theme.Positive);
            replaceIndex = -1;
            RefreshRecruit();
        }

        /// <summary>Each click picks the next worker to compare with (and to replace); after the last one, the crew average again.</summary>
        private void CycleCompare()
        {
            replaceIndex = w.Crew.Count == 0 ? -1 : (replaceIndex + 1 >= w.Crew.Count ? -1 : replaceIndex + 1);
            RefreshRecruit();
        }

        /// <summary>The resume after the one that is about to leave the queue (or the one before it) is shown next.</summary>
        private void SelectNeighbour(Resume leaving)
        {
            selectedResume = RecruitSheetLogic.Neighbour(w.Recruitment.Pending, leaving);
        }

        // ------------------------------------------------------------------ refresh

        private void RefreshRecruit()
        {
            if (recruitSwap)
            {
                // The old content is still fading out: the new one is laid out when it is gone (S5).
                if (open == PanelId.Recruit && UiTime.Now < recruitSwapUntil)
                { return; }
                EndRecruitSwap();
                return;
            }
            List<Resume> pending = w.Recruitment.Pending;
            if (selectedResume == null || !pending.Contains(selectedResume))
            {
                selectedResume = pending.Count > 0 ? pending[0] : null;
            }
            int signature = RecruitSheetLogic.Signature(pending, selectedResume);
            if (signature != recruitSignature)
            {
                if (!recruitQuiet && BeginRecruitSwap(pending))
                { return; }
                recruitSignature = signature;
                LayoutRecruitColumns(pending.Count);
                BindCards(pending);
                BindResume(selectedResume);
            }
            if (pending.Count != recruitCountShown)
            {
                recruitCountShown = pending.Count;
                recruitCount.text = loc.F("recruit.count", pending.Count);
                recruitEvictedDrawn = -1;
            }
            RefreshRecruitChips();
            RefreshCardCosts(pending.Count);
            ShowNextApplicant(pending.Count == 0);
            // As tall as what it holds (the resume, or the list if that is longer) and 400 wide when nobody waits (S2);
            // the list's well as tall as its cards (S5).
            View view = views[(int)PanelId.Recruit];
            float width = view.Width;
            float height = view.Height;
            MeasureRecruit(view);
            bool well = FitRecruitWell(pending.Count);
            if (!recruitQuiet && (view.Width != width || view.Height != height || well))
            {
                ContentResized(PanelId.Recruit);
            }
            if (selectedResume == null)
            { return; }
            RefreshHire();
            RefreshComparison();
        }

        /// <summary>The list's well is as tall as its cards (S5: beside an open life story it went on empty for 330 px). True when that changed.</summary>
        private bool FitRecruitWell(int n)
        {
            if (n == recruitWellCards)
            { return false; }
            recruitWellCards = n;
            recruitWell.MaxHeight = Mathf.Max(1, n) * CardStep;
            return true;
        }

        /// <summary>0: nobody waits, 1: the resume alone, 2: the list beside it.</summary>
        private static int RecruitLayout(int n)
        {
            return n <= 0 ? 0 : (n == 1 ? 1 : 2);
        }

        /// <summary>
        /// The shown applicant left (hired, sent away) or the list column comes or goes while the sheet is up (S5: laid
        /// out anew at once, the view showed an empty shell for a frame). The old content stays as it was, pinned to the
        /// top right corner, and fades to a quarter over 60 ms while the sheet eases to its new size (a sheet that grows waits
        /// for the new content, D1); then the new content is laid out and fades in (EndRecruitSwap). Clicks are taken
        /// all along: they act on the logical state, which is the new one already.
        /// </summary>
        private bool BeginRecruitSwap(List<Resume> pending)
        {
            if (open != PanelId.Recruit || showing || !sheet.IsOpen || !window.gameObject.activeInHierarchy)
            { return false; }
            bool left = resumeShown != null && !pending.Contains(resumeShown);
            if (!left && RecruitLayout(pending.Count) == RecruitLayout(recruitCountShown))
            { return false; }
            View v = views[(int)PanelId.Recruit];
            recruitSwap = true;
            recruitSwapUntil = UiTime.Now + RecruitOut;
            recruitSwapFrom = sheet.Size;
            Vector2 pinned = v.Root.rect.size;
            UiMotion.Stop(v.Root);
            UiKit.Place(v.Root, Vector2.one, Vector2.one, Vector2.one, Vector2.zero, pinned);
            UiMotion.Alpha(v.Group, RecruitDip, RecruitOut, Ease.Linear);
            MeasureRecruit(v);
            Vector2 size = SizeOf(v);
            recruitSwapGrows = size.x > recruitSwapFrom.x || size.y > recruitSwapFrom.y;
            sheet.SetSize(size, UiKit.Sheet.ResizeTime, Ease.OutCubic, recruitSwapGrows ? RecruitOut : 0f);
            area.sizeDelta = size;
            hud.PanelChanged();
            return true;
        }

        /// <summary>The old content is faint: the new one is bound at the new size and fades up as one, its wells easing with the sheet.</summary>
        private void EndRecruitSwap()
        {
            recruitSwap = false;
            View v = views[(int)PanelId.Recruit];
            UiKit.Stretch(v.Root, 0, 0, 0, 0);
            recruitQuiet = true;
            RefreshRecruit();
            recruitQuiet = false;
            if (open != PanelId.Recruit || !sheet.IsOpen)
            { return; }
            if (recruitSwapGrows)
            {
                // The sheet starts to grow now: the wells come from the size it had and go with it.
                FitWells(v, recruitSwapFrom, 0f);
            }
            FitWells(v, sheet.Size, recruitSwapGrows ? UiKit.Sheet.ResizeTime : 0f);
            UiMotion.Alpha(v.Group, 1f, RecruitFade, Ease.OutCubic);
        }

        /// <summary>
        /// When the next applicant comes: a caption in the header while there are resumes to read, the hero number with
        /// its bar while there are none. Written when the second changed.
        /// </summary>
        private void ShowNextApplicant(bool empty)
        {
            int state = empty ? 1 : 0;
            if (state != recruitEmptyShown)
            {
                bool first = recruitEmptyShown < 0;
                recruitEmptyShown = state;
                recruitSecsShown = -1;
                recruitEmpty.gameObject.SetActive(empty);
                recruitNext.gameObject.SetActive(!empty);
                if (empty)
                {
                    // The last applicant was hired or sent away: the block comes with a fade, not as a blank sheet.
                    bool at = first || recruitQuiet;
                    recruitEmptyGroup.alpha = at ? 1f : 0f;
                    UiMotion.Alpha(recruitEmptyGroup, 1f, at ? 0f : RecruitFade, Ease.OutCubic);
                }
            }
            double left = w.Recruitment.NextResumeAt - w.Clock.SimTime;
            RecruitHeaderKind kind = RecruitSheetLogic.Header(w.Recruitment.QueueState(), true, left);
            bool known = kind != RecruitHeaderKind.Unknown;
            // One key for what is written: the second for a running clock, a negative code for the three still states.
            int secs = kind == RecruitHeaderKind.Timer ? RecruitSheetLogic.Seconds(left) : -2 - (int)kind;
            if (secs == recruitSecsShown)
            { return; }
            recruitSecsShown = secs;
            string clock = kind == RecruitHeaderKind.Timer ? UiFmt.Clock(secs) : (known ? UiFmt.Clock(0) : "--:--");
            if (!empty)
            {
                bool held = kind == RecruitHeaderKind.HeldAtZero;
                // Arrivals stopped: the word in the clock's place, not a clock stuck at 00:00 (QA-3).
                recruitNext.text = kind == RecruitHeaderKind.Full ? loc.T("resume.queue_full") : loc.F("recruit.next", clock);
                if (recruitHeldGlyph.gameObject.activeSelf != held)
                {
                    recruitHeldGlyph.gameObject.SetActive(held);
                    recruitNext.rectTransform.anchoredPosition = held ? recruitNextAt - new Vector2(Theme.IconSmall + Theme.S4, 0f) : recruitNextAt;
                }
                return;
            }
            recruitHero.text = clock;
            float whole = w.Recruitment.IntervalSeconds(w.Upgrades.Value("crew.resumeRate"));
            recruitBar.Set(kind == RecruitHeaderKind.Timer ? 1f - Mathf.Clamp01(secs / Mathf.Max(1f, whole)) : 0f);
        }

        private void BindCards(List<Resume> pending)
        {
            ResumeTextData names = w.Defs.ResumeText;
            for (int i = 0; i < pending.Count; i++)
            {
                Resume r = pending[i];
                ResumeCard c = CardAt(i);
                c.Button.SetSelected(r == selectedResume);
                c.Held.enabled = r.onHold;
                c.Unseen.enabled = !r.seen;
                // The last row has no rule under it: the well's edge ends the list.
                c.Divider.enabled = i < pending.Count - 1;
                if (c.Resume == r)
                { continue; }
                c.Resume = r;
                c.Cost = -1;
                recruitCardWrites++;
                c.Face.Show(r.variant);
                c.Shoulders.color = UiKit.ShirtOf(r.variant);
                c.Name.text = r.Name(names, loc.IsKorean);
                c.Level.text = r.Level.ToString(CultureInfo.InvariantCulture);
                c.Ore.sprite = OreSpriteOfTier(w.Recruitment.TierOf(r));
            }
            for (int i = pending.Count; i < resumeCards.Count; i++)
            {
                resumeCards[i].Button.Rt.gameObject.SetActive(false);
                resumeCards[i].Resume = null;
            }
            cardScroller.SetContentHeight(pending.Count * CardStep);
        }

        private void BindResume(Resume r)
        {
            bool has = r != null;
            resumePane.gameObject.SetActive(has);
            if (!ReferenceEquals(r, resumeShown))
            {
                // Another applicant (the one before was hired or sent away, or another card was clicked): the resume
                // fades in, so the change is seen as a change and not as a jump.
                bool at = resumeShown == null || recruitQuiet;
                resumeShown = r;
                if (has)
                {
                    resumeGroup.alpha = at ? 1f : 0f;
                    UiMotion.Alpha(resumeGroup, 1f, at ? 0f : RecruitFade, Ease.OutCubic);
                }
            }
            if (!has)
            { return; }
            ResumeTextData t = w.Defs.ResumeText;
            bool ko = loc.IsKorean;
            resumeFace.Show(r.variant);
            resumeShoulders.color = UiKit.ShirtOf(r.variant);
            resumeName.text = r.Name(t, ko);
            resumeSub.text = loc.F("resume.age", r.age) + "  ·  " + loc.T("resume.prevjob") + " " + t.previousJobs.Get(r.previousJob, ko);
            infoValues[0].text = t.schools.Get(r.school, ko) + " · " + t.majors.Get(r.major, ko);
            infoValues[1].text = t.hobbies.Get(r.hobby, ko);
            infoValues[2].text = t.skills.Get(r.skill, ko);
            infoValues[3].text = t.families.Get(r.family, ko);
            infoValues[4].text = "\"" + t.motivations.Get(r.motivation, ko) + "\"";
            recruitCardWrites++;
            // Level, then the ore it reaches: the two facts behind the price (S2a).
            int tier = w.Recruitment.TierOf(r);
            MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, tier);
            resumeLevel.text = r.Level.ToString(CultureInfo.InvariantCulture);
            resumeUntil.text = loc.F("resume.until_ore", ore != null ? ore.Name(ko) : "");
            resumeOre.sprite = OreSpriteOfTier(tier);
            resumeOre.rectTransform.anchoredPosition = new Vector2(-(Mathf.Ceil(resumeUntil.preferredWidth) + Theme.S4), -41f);
            holdButton.SetSelected(r.onHold);
            holdTip.Title = loc.T(r.onHold ? "recruit.unhold" : "recruit.hold");
            hireStateShown = -1;
            compareShown = int.MinValue;
        }

        /// <summary>The one buying button: the price when it can be paid, the price with the line of progress when not, the limit when the crew is full.</summary>
        private void RefreshHire()
        {
            // This applicant's own price (level and crew size): the one Hire is called with.
            long cost = selectedResume != null ? w.HireCostOf(selectedResume) : w.CurrentHireCost;
            bool room = w.WorkerRoom(null) > 0;
            bool afford = w.Wallet.CanAfford(cost);
            int state = !room ? 2 : (afford ? 0 : 1);
            if (cost != hireCostShown || state != hireStateShown)
            {
                hireCostShown = cost;
                hireStateShown = state;
                hirePriceText = loc.F("recruit.hire_price", Price(cost));
                hireShortShown = -1;
                if (state == 0)
                {
                    hireButton.SetBuy(hirePriceText);
                    hireButton.SetTip(null, null, null);
                }
                else if (state == 2)
                {
                    hireButton.SetLocked(loc.F("recruit.full", w.MaxWorkers.ToString("N0", CultureInfo.InvariantCulture)));
                    hireButton.SetTip(null, null, null);
                }
                else
                {
                    hireButton.SetTip(loc.T("recruit.hire"), UiKit.Ic("coin"), null);
                }
            }
            if (state == 1)
            {
                hireButton.SetShort(hirePriceText, (float)((double)w.Wallet.BalanceCents / Math.Max(1L, cost)));
            }
        }

        private void FillHireTip(UiTip tip)
        {
            if (!ReferenceEquals(tip, hireButton.Tip) || hireStateShown != 1)
            { return; }
            System.Numerics.BigInteger missing = hireCostShown - w.Wallet.BalanceCents;
            if (missing == hireShortShown)
            { return; }
            hireShortShown = missing;
            tip.Status = loc.F("up.need", UiFmt.Money(missing));
        }

        /// <summary>The applicant against one chosen worker, or against the crew average when none is chosen. Rewritten only when one of the three changed.</summary>
        private void RefreshComparison()
        {
            Resume r = selectedResume;
            int n = w.Crew.Count;
            if (replaceIndex >= n)
            {
                replaceIndex = -1;
            }
            WorkerAgent cmp = replaceIndex >= 0 ? w.Crew.Workers[replaceIndex] : null;
            int cmpId = cmp != null ? cmp.Id : -1;
            bool afford = hireStateShown != 1;
            replaceButton.SetInteractable(cmp != null && afford);
            if (cmpId == compareShown && n == compareCrewShown && ReferenceEquals(r, compareResumeShown))
            { return; }
            compareShown = cmpId;
            compareCrewShown = n;
            compareResumeShown = r;
            float rate = 0f;
            float speed = 0f;
            float stamina = 0f;
            if (cmp != null)
            {
                rate = cmp.MineRate;
                speed = cmp.WalkSpeed * 3.6f;
                stamina = cmp.MaxStamina;
            }
            else if (n > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    var worker = w.Crew.Workers[i];
                    rate += worker.MineRate;
                    speed += worker.WalkSpeed * 3.6f;
                    stamina += worker.MaxStamina;
                }
                rate /= n;
                speed /= n;
                stamina /= n;
            }
            bool has = cmp != null || n > 0;
            compareButton.SetText(loc.F("recruit.compare", cmp != null ? cmp.Name(loc.IsKorean) : loc.T("recruit.compare_avg")));
            compareButton.Rt.sizeDelta = new Vector2(Mathf.Ceil(compareButton.Label.preferredWidth) + 12f + 4f + 16f + 8f, 32f);
            compareButton.Rt.gameObject.SetActive(n > 0);
            replaceTip.SetLocked(cmp != null ? null : loc.T("recruit.replace_pick"));
            HirePreview offer = w.PreviewHire(r);
            statValues[0].text = Num(offer.MineRate, "0.00") + loc.T("unit.per_sec");
            float speedKmh = offer.WalkSpeedMps * 3.6f;
            statValues[1].text = Num(speedKmh, "0.0") + " km/h";
            statValues[2].text = Num(offer.MaxStamina, "0.##");
            for (int i = 0; i < statValues.Length; i++)
            {
                // The change reads with its value: 8 px left of the value's first digit, not at a column 70-130 px away (S4).
                float valueWidth = Mathf.Ceil(statValues[i].preferredWidth);
                statDeltas[i].rectTransform.anchoredPosition = new Vector2(-(valueWidth + Theme.S8), 0f);
            }
            SetDelta(statDeltas[0], offer.MineRate - rate, has, "0.00");
            SetDelta(statDeltas[1], speedKmh - speed, has, "0.0");
            SetDelta(statDeltas[2], offer.MaxStamina - stamina, has, "0.##");
        }

        // ------------------------------------------------------------------ overhaul v5: chips, seen, hold

        private const float CardLevelWidth = In + 36f + Theme.S4 + Theme.IconInline + Theme.S8;
        private const float ResumeLevelWidth = 124f;

        /// <summary>Beside the count: "−n" (applicants who left since the last visit) and the ore new applicants come qualified for.</summary>
        private void BuildRecruitChips(RectTransform root)
        {
            Image left = UiKit.Pill("Left", root, Theme.ControlFill);
            left.raycastTarget = true;
            recruitEvicted = left.rectTransform;
            recruitEvictedText = UiKit.Lift(UiKit.Bold(recruitEvicted, "", Theme.F13, Theme.Mid, TextAnchor.MiddleCenter));
            recruitEvictedText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(recruitEvictedText.rectTransform, 0, 0, 0, 0);
            recruitEvictedTip = UiTip.Set(recruitEvicted.gameObject, "");
            recruitEvicted.gameObject.SetActive(false);
            Image stage = UiKit.Pill("Stage", root, Theme.ControlFill);
            stage.raycastTarget = true;
            recruitStage = stage.rectTransform;
            Image glyph = UiKit.Icon(recruitStage, UiKit.Ic("recruit", Theme.IconSmall), Theme.IconSmall, Theme.Mid);
            UiKit.TopLeft(glyph.rectTransform, 8f, 3f, Theme.IconSmall, Theme.IconSmall);
            recruitStageOre = UiKit.Icon(recruitStage, null, Theme.IconSmall, Color.white);
            UiKit.TopLeft(recruitStageOre.rectTransform, 8f + Theme.IconSmall + Theme.S4, 3f, Theme.IconSmall, Theme.IconSmall);
            recruitStageTip = UiTip.Set(recruitStage.gameObject, "");
        }

        /// <summary>The two chips follow the count's width; written when the count, the "−n" or the stage changed.</summary>
        private void RefreshRecruitChips()
        {
            int stage = w.Recruitment.UnlockedStage;
            if (recruitEvictedShown == recruitEvictedDrawn && stage == recruitStageShown)
            { return; }
            float x = In + Mathf.Ceil(recruitCount.preferredWidth) + Theme.S8;
            bool gone = recruitEvictedShown > 0;
            if (recruitEvictedShown != recruitEvictedDrawn)
            {
                recruitEvictedDrawn = recruitEvictedShown;
                recruitEvicted.gameObject.SetActive(gone);
                if (gone)
                {
                    recruitEvictedText.text = "−" + recruitEvictedShown.ToString(CultureInfo.InvariantCulture);
                    recruitEvictedTip.Title = loc.F("recruit.evicted", recruitEvictedShown);
                }
            }
            if (gone)
            {
                float width = Mathf.Ceil(recruitEvictedText.preferredWidth) + 16f;
                UiKit.TopLeft(recruitEvicted, x, 5f, width, 22f);
                x += width + Theme.S8;
            }
            if (stage != recruitStageShown)
            {
                recruitStageShown = stage;
                ProgressionRules rules = w.Defs.Progression;
                recruitStageOre.sprite = OreSpriteOfTier(CrewLadderLogic.TierOfStage(rules, stage));
                recruitStageTip.Title = loc.F("recruit.stage_range", w.Recruitment.LevelMin(stage), w.Recruitment.LevelMax(stage));
                int tier;
                int level;
                MaterialDef ore = w.NextStageRequirement(out tier, out level) ? CrewLadderLogic.OreOfTier(w.Defs, tier) : null;
                recruitStageTip.Desc = ore != null ? loc.F("recruit.unlock_cond", level, ore.Name(loc.IsKorean)) : null;
            }
            UiKit.TopLeft(recruitStage, x, 5f, 8f + Theme.IconSmall + Theme.S4 + Theme.IconSmall + 8f, 22f);
        }

        /// <summary>A card's price follows the crew size (and the level): written only when the number changed.</summary>
        private void RefreshCardCosts(int n)
        {
            for (int i = 0; i < n && i < resumeCards.Count; i++)
            {
                ResumeCard c = resumeCards[i];
                if (c.Resume == null)
                { continue; }
                long cost = w.HireCostOf(c.Resume);
                if (cost == c.Cost)
                { continue; }
                c.Cost = cost;
                c.Sub.text = Price(cost);
            }
        }

        /// <summary>
        /// Every frame, sheet open or not (HudController calls it): while the resume screen is up a full queue is held
        /// as it is and the resume shown by itself gathers reading time; the frame the screen leaves, the hold ends, so
        /// the waiting applicant comes then. Opening it takes the "−n" for this visit and acknowledges it.
        /// </summary>
        public void TickRecruitScreen(float dt)
        {
            bool up = open == PanelId.Recruit && sheet != null && sheet.IsOpen && views[(int)PanelId.Recruit].Built;
            if (!up)
            {
                if (recruitScreenUp)
                {
                    recruitScreenUp = false;
                    w.Recruitment.ReleaseArrivals();
                }
                return;
            }
            if (!recruitScreenUp)
            {
                recruitScreenUp = true;
                recruitEvictedShown = w.Recruitment.EvictedSinceAck;
                w.Recruitment.AcknowledgeEvictions();
                RefreshRecruitChips();
            }
            w.Recruitment.HoldArrivals(w.Clock.SimTime);
            if (readTimer.Tick(recruitSwap ? null : selectedResume, !RecruitCovered, dt) && w.Recruitment.MarkSeen(selectedResume))
            {
                RefreshRecruit();
            }
        }

        /// <summary>For input probes and screenshots: the card of the i-th applicant (null when the list is not shown).</summary>
        public RectTransform RecruitCardRect(int index)
        {
            return open == PanelId.Recruit && recruitListShown == 1 && index >= 0 && index < resumeCards.Count && resumeCards[index].Resume != null ? resumeCards[index].Button.Rt : null;
        }

        /// <summary>For screenshots: holds up the tooltip of the "−n" chip or of the stage chip.</summary>
        public void FlashRecruitChipTip(bool evicted, float seconds)
        {
            UiTooltip.Flash(evicted ? recruitEvictedTip : recruitStageTip, seconds);
        }

        private static void SetDelta(Text t, float d, bool has, string format)
        {
            if (!has)
            {
                t.text = "";
                return;
            }
            string s = d.ToString(format, CultureInfo.InvariantCulture);
            bool zero = s.TrimStart('-').Trim('0', '.').Length == 0;
            t.color = zero ? Theme.Low : (d > 0f ? Theme.Positive : Theme.Danger);
            t.text = zero ? "±0" : (d > 0f ? "+" + s : s);
        }
    }
}
