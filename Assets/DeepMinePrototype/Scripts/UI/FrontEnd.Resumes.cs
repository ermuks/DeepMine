using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Stage rules: the resumes between digs, on the whole screen. The left 61.6 % holds the pile as cards (face, name,
    /// level, one overall score); the right 38.4 % the chosen one in full. A chosen card grows a hire button at its foot;
    /// a hired one keeps its place, dimmed, under a "hired" stamp, until the next dig takes the pile away. Esc goes back.
    /// </summary>
    public sealed partial class FrontEnd
    {
        private const float ResumeListShare = 0.616f;
        private const float ResumeTop = 96f;
        private const float HiredBodyAlpha = 0.76f;
        private static readonly Color StampInk = new Color32(169, 56, 47, 255);
        private static readonly Color FilePaper = new Color32(247, 226, 184, 255);
        private static readonly Color FileInk = new Color32(54, 40, 46, 255);
        private static readonly Color FileRust = new Color32(122, 68, 44, 255);
        private static readonly Color FileRuling = new Color32(206, 169, 124, 255);
        private static readonly Color FileTeal = new Color32(33, 104, 103, 255);

        private sealed class ResumeTile
        {
            public Resume Resume;
            public UiKit.UiButton Button;
            public CanvasGroup Body;
            public RectTransform Selection;
            public Text Fee;
            public RectTransform Stamp;
            public UiKit.UiButton Hire;
            public long HireCost = -1;
            public int HireState = -1;
        }

        private RectTransform resumeRoot;
        private RectTransform resumeDesk;
        private RectTransform resumeRoster;
        private Text resumeMoney;
        private string resumeMoneyShown;
        private Text resumeRound;
        private int resumeRoundShown = -1;
        private readonly List<ResumeTile> resumeTiles = new List<ResumeTile>();
        /// <summary>Hired from this pile: they stay on the sheet (stamped) until the next dig brings a new pile.</summary>
        private readonly List<Resume> resumesHired = new List<Resume>();
        private ResumeTile resumeChosen;
        /// <summary>The pile, best score first: the order "hire all" takes them in.</summary>
        private readonly List<ResumeTile> resumeByScore = new List<ResumeTile>();
        private UiKit.UiButton resumeHireAll;
        private int resumeHireAllCount = -1;
        private long resumeHireAllCost = -1;
        private RectTransform resumeDetail;
        private float resumePoll;

        public bool ResumesOpen
        {
            get { return resumeRoot != null; }
        }

        private void OpenResumes()
        {
            if (resumeRoot != null || w.Upgrades.Level("crew.recruit") <= 0)
            { return; }
            MineAudio.Cue("paper");
            CloseSkillWeb();
            hud.Panels.Close();
            resumeRoot = UiKit.Rect("Resumes", layer);
            UiKit.Stretch(resumeRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(resumeRoot, true);
            CanvasGroup group = resumeRoot.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            UiMotion.Alpha(group, 1f, 0.16f, Ease.OutCubic);
            Image ground = UiKit.Flat("Ground", resumeRoot, Theme.Ink900Solid);
            ground.raycastTarget = true;
            UiKit.Stretch(ground.rectTransform, 0, 0, 0, 0);
            MineArt.Wall(resumeRoot);
            resumeDesk = UiKit.Rect("HiringOffice", resumeRoot);
            SizeResumeDesk();
            RectTransform header = UiKit.Rect("RosterHeader", resumeDesk);
            UiKit.TopStrip(header, 0f, 0f, 0f, 80f);
            MineArt.Frame(header, Theme.Ink800Solid);
            Image hat = UiKit.Icon(header, UiKit.Ic("helmet"), 36f, Theme.Amber);
            UiKit.TopLeft(hat.rectTransform, 28f, 22f, 36f, 36f);
            Text title = UiKit.Bold(header, loc.T("stage.resumes"), Theme.F32, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopLeft(title.rectTransform, 82f, 16f, 244f, 48f);
            resumeRound = UiKit.Bold(header, "", Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(resumeRound.rectTransform, 326f, 20f, 310f, 40f);
            resumeRoundShown = -1;
            resumeHireAll = UiKit.Button(header, UiKit.Ic("recruit"), "", Theme.F18, ButtonKind.Primary, HireAllResumes);
            UiKit.Place(resumeHireAll.Rt, new Vector2(ResumeListShare, 0.5f), new Vector2(ResumeListShare, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(312f, 50f));
            Image coin = UiKit.Icon(header, UiKit.Ic("coin"), 28f, Theme.Amber);
            UiKit.Place(coin.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-310f, 0f), new Vector2(28f, 28f));
            resumeMoney = UiKit.Bold(header, "", Theme.F24, Theme.Amber, TextAnchor.MiddleLeft);
            resumeMoney.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(resumeMoney.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-88f, 0f), new Vector2(210f, 40f));
            resumeMoneyShown = null;
            UiKit.UiButton close = UiKit.IconButton(header, UiKit.Ic("close"), 48f, ButtonKind.Secondary, () => StageBack());
            UiKit.Place(close.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(48f, 48f));
            resumeRoster = UiKit.Rect("Applicants", resumeDesk);
            UiKit.Stretch(resumeRoster, 0f, 0f, 12f, ResumeTop);
            resumeRoster.anchorMax = new Vector2(ResumeListShare, 1f);
            BuildResumeClipboard();
            resumeHireAllCount = -1;
            resumeHireAllCost = -1;
            BuildResumeCards();
            ChooseResume(resumeTiles.Count > 0 ? resumeTiles[0] : null);
            resumePoll = 0f;
            RefreshResumes();
        }

        private void CloseResumes()
        {
            if (resumeRoot == null)
            { return; }
            UnityEngine.Object.Destroy(resumeRoot.gameObject);
            resumeRoot = null;
            resumeDesk = null;
            resumeRoster = null;
            resumeRound = null;
            resumeTiles.Clear();
            resumeByScore.Clear();
            resumeHireAll = null;
            resumeChosen = null;
            resumeDetail = null;
            RefreshHubUnlock();
        }

        // Keep the whole pile in view at the minimum logical size. Cap the office on ultra-wide displays.
        private void SizeResumeDesk()
        {
            Vector2 room = hud.LogicalSize;
            Vector2 size = new Vector2(Mathf.Min(1816f, Mathf.Floor(room.x) - 64f), Mathf.Min(984f, Mathf.Floor(room.y) - 56f));
            if (resumeDesk.sizeDelta != size)
            {
                UiKit.Center(resumeDesk, 0f, 0f, size.x, size.y);
            }
        }

        private static RectTransform ResumeBlock(Transform parent, string name, Color tint)
        {
            Image image = UiKit.Flat(name, parent, tint);
            image.raycastTarget = false;
            return image.rectTransform;
        }

        private void BuildResumeClipboard()
        {
            RectTransform board = UiKit.Rect("Clipboard", resumeDesk);
            UiKit.Stretch(board, 12f, 0f, 0f, ResumeTop);
            board.anchorMin = new Vector2(ResumeListShare, 0f);
            MineArt.Frame(board, new Color32(107, 64, 49, 255), true);
            UiKit.Stretch(ResumeBlock(board, "Backing", FileRust), 24f, 16f, 16f, 32f);
            UiKit.Stretch(ResumeBlock(board, "PageEdge", FileRuling), 22f, 20f, 20f, 28f);
            resumeDetail = ResumeBlock(board, "Application", FilePaper);
            UiKit.Stretch(resumeDetail, 20f, 26f, 24f, 24f);
            RectTransform clip = UiKit.Rect("Clip", board);
            UiKit.Place(clip, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 4f), new Vector2(164f, 44f));
            MineArt.Frame(clip, new Color32(74, 77, 97, 255));
            MineArt.Rivet(clip, 14f, 18f);
            MineArt.Rivet(clip, 144f, 18f);
            UiKit.Center(ResumeBlock(clip, "Slot", Theme.Ink900Solid), 0f, 0f, 84f, 8f);
        }

        private void BuildResumeCards()
        {
            resumeTiles.Clear();
            List<Resume> pile = new List<Resume>();
            for (int i = 0; i < resumesHired.Count; i++)
            {
                pile.Add(resumesHired[i]);
            }
            List<Resume> pending = w.Recruitment.Pending;
            for (int i = 0; i < pending.Count; i++)
            {
                pile.Add(pending[i]);
            }
            pile.Sort((a, b) => a.serial.CompareTo(b.serial));
            const int cols = 2;
            int rows = Mathf.Max(5, (pile.Count + cols - 1) / cols);
            for (int i = 0; i < pile.Count; i++)
            {
                ResumeTile tile = MakeResumeCard(pile[i]);
                int x = i % cols;
                int y = i / cols;
                RectTransform card = tile.Button.Rt;
                card.anchorMin = new Vector2(x * 0.5f, 1f - (y + 1f) / rows);
                card.anchorMax = new Vector2((x + 1f) * 0.5f, 1f - (float)y / rows);
                card.offsetMin = new Vector2(x == 0 ? 0f : 6f, y == rows - 1 ? 0f : 5f);
                card.offsetMax = new Vector2(x == 0 ? -6f : 0f, y == 0 ? 0f : -5f);
                resumeTiles.Add(tile);
            }
            if (pile.Count == 0)
            {
                Text empty = UiKit.Label(resumeRoster, loc.T("recruit.empty"), Theme.F24, Theme.Bone, TextAnchor.MiddleCenter);
                UiKit.Stretch(empty.rectTransform, 0, 0, 0, 0);
            }
            resumeByScore.Clear();
            for (int i = 0; i < resumeTiles.Count; i++)
            {
                resumeByScore.Add(resumeTiles[i]);
            }
            resumeByScore.Sort((a, b) =>
            {
                int byScore = ResumeScore(b.Resume).CompareTo(ResumeScore(a.Resume));
                return byScore != 0 ? byScore : a.Resume.serial.CompareTo(b.Resume.serial);
            });
        }

        private ResumeTile MakeResumeCard(Resume r)
        {
            ResumeTile tile = new ResumeTile();
            tile.Resume = r;
            tile.Button = UiKit.Blank(resumeRoster, ButtonKind.Secondary, () => ChooseResume(tile));
            RectTransform rt = tile.Button.Rt;
            tile.Selection = UiKit.Rect("Chosen", rt);
            UiKit.Stretch(tile.Selection, 0, 0, 0, 0);
            MineArt.Frame(tile.Selection, new Color32(65, 56, 68, 255), true);
            tile.Selection.gameObject.SetActive(false);
            RectTransform body = UiKit.Rect("Body", rt);
            UiKit.Center(body, 0f, 0f, 0f, 120f);
            body.anchorMin = new Vector2(0f, 0.5f);
            body.anchorMax = new Vector2(1f, 0.5f);
            tile.Body = body.gameObject.AddComponent<CanvasGroup>();
            tile.Body.interactable = false;
            tile.Body.blocksRaycasts = false;
            ResumePortrait(body, r, 72f, 58f, 1);
            const float left = 136f;
            Text name = UiKit.Bold(body, r.Name(w.Defs.ResumeText, loc.IsKorean), Theme.F24, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopStrip(name.rectTransform, left, 80f, 4f, 34f);
            Text level = UiKit.Line(body, "Lv " + r.Level.ToString(CultureInfo.InvariantCulture), Theme.F18, Theme.Mid, TextAnchor.MiddleRight);
            UiKit.TopStrip(level.rectTransform, left, 24f, 6f, 30f);
            Text score = UiKit.Bold(body, loc.F("resume.score", ResumeScore(r)), Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            UiKit.TopStrip(score.rectTransform, left, 20f, 38f, 28f);
            float gaugeX = left + Mathf.Max(112f, Mathf.Ceil(score.preferredWidth) + 12f);
            UiKit.TopStrip(ResumeBlock(body, "ScoreTrack", Theme.Ink900Solid), gaugeX, 24f, 48f, 10f);
            RectTransform track = UiKit.Rect("Score", body);
            UiKit.TopStrip(track, gaugeX + 2f, 26f, 50f, 6f);
            RectTransform rank = ResumeBlock(track, "Rank", new Color32(117, 212, 185, 255));
            UiKit.Stretch(rank, 0, 0, 0, 0);
            rank.anchorMax = new Vector2(ResumeScore(r) * 0.01f, 1f);
            tile.Fee = UiKit.Line(body, "", Theme.F18, Theme.Amber, TextAnchor.MiddleLeft);
            UiKit.TopStrip(tile.Fee.rectTransform, left + 30f, 20f, 76f, 32f);
            Image coin = UiKit.Icon(tile.Fee.transform, UiKit.Ic("coin"), 20f, Theme.Amber);
            UiKit.TopLeft(coin.rectTransform, -30f, 6f, 20f, 20f);
            tile.Hire = UiKit.Button(rt, UiKit.Ic("recruit"), "", Theme.F18, ButtonKind.Primary, () => HireChosen(tile));
            UiKit.Place(tile.Hire.Rt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(58f, -32f), new Vector2(-156f, 44f));
            tile.Hire.Rt.gameObject.SetActive(false);

            // Replace the fee with an ink stamp. The name and rating stay visible for comparison.
            RectTransform stamp = ResumeBlock(rt, "Stamp", FilePaper);
            UiKit.Place(stamp, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(left, -32f), new Vector2(148f, 36f));
            StampEdge(stamp, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 3f));
            StampEdge(stamp, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 3f));
            StampEdge(stamp, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(3f, 0f));
            StampEdge(stamp, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(3f, 0f));
            Text ink = UiKit.Bold(stamp, loc.T("stage.hired"), Theme.F18, StampInk, TextAnchor.MiddleCenter);
            ink.raycastTarget = false;
            UiKit.Stretch(ink.rectTransform, 0, 0, 0, 0);
            tile.Stamp = stamp;
            stamp.gameObject.SetActive(false);
            return tile;
        }

        // Both views share one dot grid. Only the magnification changes on the clipboard.
        private void ResumePortrait(Transform parent, Resume r, float x, float y, int scale)
        {
            RectTransform plinth = UiKit.Rect("Plinth", parent);
            UiKit.TopLeft(plinth, x - 50f * scale, y - 56f * scale, 100f * scale, 104f * scale);
            Color ore = UiKit.ShirtOf(r.variant);
            UiKit.TopLeft(ResumeBlock(plinth, "Stone", Theme.Ink900Solid), 6f * scale, 83f * scale, 88f * scale, 14f * scale);
            UiKit.TopLeft(ResumeBlock(plinth, "Vein", ore), 9f * scale, 86f * scale, 82f * scale, 8f * scale);
            UiKit.TopLeft(ResumeBlock(plinth, "Lip", Color.Lerp(ore, Color.white, 0.35f)), 14f * scale, 83f * scale, 72f * scale, 3f * scale);
            UiKit.TopLeft(ResumeBlock(plinth, "Shadow", Theme.Ink900Solid), 30f * scale, 83f * scale, 40f * scale, 4f * scale);
            MinerPortrait.Place(plinth, r.variant, new Vector2(.5f, 1), new Vector2(0, -83f * scale), scale);
        }

        private static void StampEdge(RectTransform stamp, Vector2 min, Vector2 max, Vector2 size)
        {
            Image edge = UiKit.Flat("Edge", stamp, StampInk);
            edge.raycastTarget = false;
            edge.rectTransform.anchorMin = min;
            edge.rectTransform.anchorMax = max;
            edge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            edge.rectTransform.anchoredPosition = Vector2.zero;
            edge.rectTransform.sizeDelta = size;
        }

        /// <summary>0..100: the three work stats, each placed in the range a resume can have, averaged.</summary>
        private int ResumeScore(Resume r)
        {
            RecruitmentData rd = w.Defs.Recruitment;
            float a = Mathf.InverseLerp(rd.mineRateMin, rd.mineRateMax, r.mineRate);
            float b = Mathf.InverseLerp(rd.moveKmhMin, rd.moveKmhMax, r.moveKmh);
            float c = Mathf.InverseLerp(rd.staminaMin, rd.staminaMax, r.maxStamina);
            return Mathf.RoundToInt((a + b + c) / 3f * 100f);
        }

        private bool ResumeHired(Resume r)
        {
            return resumesHired.Contains(r);
        }

        private void ChooseResume(ResumeTile tile)
        {
            if (resumeChosen != null)
            {
                if (tile != null && resumeChosen != tile)
                { MineAudio.Cue("paper"); }
                resumeChosen.Button.SetSelected(false);
                resumeChosen.Selection.gameObject.SetActive(false);
                resumeChosen.Hire.Rt.gameObject.SetActive(false);
            }
            resumeChosen = tile;
            if (tile != null)
            {
                tile.Button.SetSelected(true);
                tile.Selection.gameObject.SetActive(true);
                tile.HireState = -1;
            }
            WriteResumeDetail();
            RefreshResumes();
        }

        private void HireChosen(ResumeTile tile)
        {
            if (tile == null || ResumeHired(tile.Resume))
            { return; }
            long cost = w.HireCostOf(tile.Resume);
            if (w.Hire(tile.Resume, null, cost) == null)
            {
                tile.Hire.Shake();
                return;
            }
            StampHired(tile);
            MineAudio.Cue("hire");
            WriteResumeDetail();
            RefreshResumes();
        }

        private void StampHired(ResumeTile tile)
        {
            resumesHired.Add(tile.Resume);
            tile.Hire.Rt.gameObject.SetActive(false);
            tile.Stamp.gameObject.SetActive(true);
            tile.Stamp.localScale = new Vector3(1.4f, 1.4f, 1f);
            UiMotion.Scale(tile.Stamp, 1f, 0.16f, Ease.OutCubic);
            tile.Body.alpha = HiredBodyAlpha;
        }

        /// <summary>
        /// Who "hire all" takes now, best score first: as many as this round's hires and the crew limit leave room for,
        /// each at the price it will have by then (the fee grows with the crew), skipping whoever the money does not reach.
        /// </summary>
        private void PlanHireAll(out int count, out long total)
        {
            count = 0;
            total = 0;
            int room = w.WorkerRoom(null);
            int crew = w.Crew.Count;
            for (int i = 0; i < resumeByScore.Count && count < room; i++)
            {
                Resume r = resumeByScore[i].Resume;
                if (ResumeHired(r))
                { continue; }
                long cost = w.HireCostAtLevel(r.Level, crew + count);
                if (cost > 4000000000000000000L - total || !w.Wallet.CanAfford(total + cost))
                { continue; }
                total += cost;
                count++;
            }
        }

        private void HireAllResumes()
        {
            if (resumeHireAllCount <= 0)
            { return; }
            int hired = 0;
            for (int i = 0; i < resumeByScore.Count && w.WorkerRoom(null) > 0; i++)
            {
                ResumeTile tile = resumeByScore[i];
                if (ResumeHired(tile.Resume))
                { continue; }
                long cost = w.HireCostOf(tile.Resume);
                if (!w.Wallet.CanAfford(cost) || w.Hire(tile.Resume, null, cost) == null)
                { continue; }
                StampHired(tile);
                hired++;
            }
            if (hired == 0)
            {
                resumeHireAll.Shake();
                return;
            }
            // One stamp sound for the whole transaction, regardless of the number of workers.
            MineAudio.Cue("hire");
            WriteResumeDetail();
            RefreshResumes();
        }

        /// <summary>Money, the stamps and the chosen card's hire button (written only when they change).</summary>
        private void RefreshResumes()
        {
            if (resumeRoot == null)
            { return; }
            string money = UiFmt.Money(w.Wallet.BalanceCents);
            if (money != resumeMoneyShown)
            {
                resumeMoneyShown = money;
                resumeMoney.text = money;
            }
            int perRound = w.HiresPerRound;
            int used = Math.Min(w.HiresThisRound, perRound);
            int roundKey = used * 1000 + perRound;
            if (roundKey != resumeRoundShown)
            {
                resumeRoundShown = roundKey;
                resumeRound.text = loc.F("stage.hires_round", used, perRound);
                resumeRound.color = used >= perRound ? Theme.Amber : Theme.Mid;
            }
            int allCount;
            long allCost;
            PlanHireAll(out allCount, out allCost);
            int waiting = 0;
            for (int i = 0; i < resumeTiles.Count; i++)
            {
                waiting += ResumeHired(resumeTiles[i].Resume) ? 0 : 1;
            }
            // "All" means all: the button is live only when every resume left can be hired now (room and money).
            if (allCount != waiting || waiting == 0)
            {
                allCount = 0;
                allCost = 0;
            }
            if (allCount != resumeHireAllCount || allCost != resumeHireAllCost)
            {
                resumeHireAllCount = allCount;
                resumeHireAllCost = allCost;
                resumeHireAll.SetText(allCount > 0 ? loc.F("stage.hire_all", allCount) + "  " + UiFmt.Money(allCost) : loc.T("stage.hire_all_none"));
                resumeHireAll.SetKind(allCount > 0 ? ButtonKind.Primary : ButtonKind.Secondary);
                resumeHireAll.SetInteractable(allCount > 0);
            }
            for (int i = 0; i < resumeTiles.Count; i++)
            {
                ResumeTile tile = resumeTiles[i];
                bool hired = ResumeHired(tile.Resume);
                if (tile.Stamp.gameObject.activeSelf != hired)
                {
                    tile.Stamp.gameObject.SetActive(hired);
                    tile.Body.alpha = hired ? HiredBodyAlpha : 1f;
                }
                bool show = tile == resumeChosen && !hired;
                if (tile.Hire.Rt.gameObject.activeSelf != show)
                {
                    tile.Hire.Rt.gameObject.SetActive(show);
                }
                bool fee = !hired && !show;
                if (tile.Fee.gameObject.activeSelf != fee)
                {
                    tile.Fee.gameObject.SetActive(fee);
                }
                if (hired)
                { continue; }
                long cost = w.HireCostOf(tile.Resume);
                if (cost != tile.HireCost)
                {
                    tile.HireCost = cost;
                    tile.HireState = -1;
                    tile.Fee.text = UiFmt.Money(cost);
                }
                if (!show)
                { continue; }
                bool room = w.WorkerRoom(null) > 0;
                bool can = room && w.Wallet.CanAfford(cost);
                int state = room ? (can ? 2 : 1) : 0;
                if (state == tile.HireState)
                { continue; }
                tile.HireState = state;
                tile.Hire.SetText(room ? loc.T("recruit.hire") + "  " + UiFmt.Money(cost) : loc.T("stage.hires_next"));
                tile.Hire.SetKind(can ? ButtonKind.Primary : ButtonKind.Secondary);
                tile.Hire.SetInteractable(can);
            }
        }

        /// <summary>The right 38.4 %: everything on the chosen resume.</summary>
        private void WriteResumeDetail()
        {
            if (resumeDetail == null)
            { return; }
            for (int i = resumeDetail.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(resumeDetail.GetChild(i).gameObject);
            }
            if (resumeChosen == null)
            { return; }
            Resume r = resumeChosen.Resume;
            ResumeTextData t = w.Defs.ResumeText;
            bool ko = loc.IsKorean;
            const float pad = 30f;
            // The applicant number and work history read like a paper filing card.
            ResumePortrait(resumeDetail, r, 102f, 88f, 2);
            const float head = 202f;
            Text id = UiKit.Line(resumeDetail, "#" + r.serial.ToString("0000", CultureInfo.InvariantCulture), Theme.F18, FileRust, TextAnchor.MiddleRight);
            UiKit.TopStrip(id.rectTransform, head, pad, 14f, 24f);
            Text name = UiKit.Bold(resumeDetail, r.Name(t, ko), ko ? Theme.F32 : Theme.F24, FileInk, TextAnchor.MiddleLeft);
            UiKit.TopStrip(name.rectTransform, head, pad, 38f, 44f);
            string grade = "Lv " + r.Level.ToString(CultureInfo.InvariantCulture) + "    " + loc.F("resume.score", ResumeScore(r));
            if (ResumeHired(r))
            {
                grade += "    " + loc.T("stage.hired");
            }
            Text level = UiKit.Bold(resumeDetail, grade, Theme.F18, ResumeHired(r) ? StampInk : FileTeal, TextAnchor.MiddleLeft);
            UiKit.TopStrip(level.rectTransform, head, pad, 82f, 26f);
            FitResumeText(level);
            Text sub = UiKit.Label(resumeDetail, loc.F("resume.age", r.age) + "  ·  " + loc.T("resume.prevjob") + " " + t.previousJobs.Get(r.previousJob, ko), Theme.F18, FileInk, TextAnchor.UpperLeft);
            UiKit.TopStrip(sub.rectTransform, head, pad, 116f, 62f);
            FitResumeText(sub);
            UiKit.TopStrip(ResumeBlock(resumeDetail, "Binding", FileRust), pad, pad, 186f, 3f);
            Text statsCaption = UiKit.Bold(resumeDetail, loc.T("resume.stats"), Theme.F18, FileRust, TextAnchor.MiddleLeft);
            UiKit.TopStrip(statsCaption.rectTransform, pad, pad, 190f, 32f);
            RecruitmentData rd = w.Defs.Recruitment;
            float spare = Mathf.Max(0f, resumeDetail.rect.height - 698f);
            float pitch = 60f + Mathf.Floor(spare * 0.1f);
            float y = 230f;
            ResumeStat("pickaxe", loc.T("stat.mineRate"), r.mineRate.ToString("0.00", CultureInfo.InvariantCulture) + loc.T("unit.per_sec"), Mathf.InverseLerp(rd.mineRateMin, rd.mineRateMax, r.mineRate), new Color32(197, 112, 42, 255), pad, y);
            float speedKmh = w.PreviewHire(r).WalkSpeedMps * 3.6f;
            ResumeStat("boot", loc.T("stat.moveSpeed"), speedKmh.ToString("0.0", CultureInfo.InvariantCulture) + " km/h", Mathf.InverseLerp(rd.moveKmhMin, rd.moveKmhMax, r.moveKmh), FileTeal, pad, y + pitch);
            ResumeStat("heart", loc.T("stat.stamina"), r.maxStamina.ToString("0", CultureInfo.InvariantCulture), Mathf.InverseLerp(rd.staminaMin, rd.staminaMax, r.maxStamina), StampInk, pad, y + pitch * 2f);
            y += pitch * 3f + 6f;
            UiKit.TopStrip(ResumeBlock(resumeDetail, "Rule", FileRust), pad, pad, y, 2f);
            float row = 50f + Mathf.Floor(spare * 0.13f);
            ResumeInfo(loc.T("resume.school"), t.schools.Get(r.school, ko) + " · " + t.majors.Get(r.major, ko), pad, y, row);
            ResumeInfo(loc.T("resume.hobby"), t.hobbies.Get(r.hobby, ko), pad, y + row, row);
            ResumeInfo(loc.T("resume.skill"), t.skills.Get(r.skill, ko), pad, y + row * 2f, row);
            ResumeInfo(loc.T("resume.family"), t.families.Get(r.family, ko), pad, y + row * 3f, row);
            ResumeInfo(loc.T("resume.motivation"), "\"" + t.motivations.Get(r.motivation, ko) + "\"", pad, y + row * 4f, row);
        }

        private void ResumeStat(string glyph, string label, string value, float share, Color tint, float pad, float y)
        {
            Image icon = UiKit.Icon(resumeDetail, UiKit.Ic(glyph), 20f, tint);
            UiKit.TopLeft(icon.rectTransform, pad, y + 3f, 20f, 20f);
            Text l = UiKit.Line(resumeDetail, label, Theme.F18, FileInk, TextAnchor.MiddleLeft);
            UiKit.TopStrip(l.rectTransform, pad + 30f, pad, y, 26f);
            Text v = UiKit.Bold(resumeDetail, value, Theme.F18, FileInk, TextAnchor.MiddleRight);
            UiKit.TopStrip(v.rectTransform, pad, pad, y, 26f);
            RectTransform track = ResumeBlock(resumeDetail, "Scale", FileInk);
            UiKit.TopStrip(track, pad, pad, y + 30f, 14f);
            RectTransform well = ResumeBlock(track, "Well", FileRuling);
            UiKit.Stretch(well, 2f, 2f, 2f, 2f);
            RectTransform fill = ResumeBlock(well, "Rating", tint);
            UiKit.Stretch(fill, 0, 0, 0, 0);
            fill.anchorMax = new Vector2(share, 1f);
            UiKit.TopStrip(ResumeBlock(fill, "Reflection", Color.Lerp(tint, FilePaper, 0.34f)), 0, 0, 0, 3f);
            for (int i = 1; i < 10; i++)
            {
                RectTransform notch = ResumeBlock(well, "Tick", FileInk);
                UiKit.Place(notch, new Vector2(i * 0.1f, 0f), new Vector2(i * 0.1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 0f));
            }
        }

        private void ResumeInfo(string label, string value, float pad, float y, float row)
        {
            Text l = UiKit.Bold(resumeDetail, label, Theme.F18, FileRust, TextAnchor.MiddleLeft);
            UiKit.TopLeft(l.rectTransform, pad, y, 118f, row);
            FitResumeText(l);
            Text v = UiKit.Label(resumeDetail, value, Theme.F18, FileInk, TextAnchor.MiddleLeft);
            UiKit.TopStrip(v.rectTransform, pad + 124f, pad, y, row);
            v.lineSpacing = .88f;
            FitResumeText(v);
            UiKit.TopStrip(ResumeBlock(resumeDetail, "Rule", FileRuling), pad, pad, y + row - 1f, 1f);
        }

        // Long translated work histories can take three lines. Keep both sizes on the font's pixel grid.
        private static void FitResumeText(Text text)
        {
            if (text.preferredHeight <= text.rectTransform.rect.height)
            { return; }
            text.fontSize = Theme.F15;
            text.font = MineArt.Typeface(Theme.F15);
        }

        private void TickResumes(float dt)
        {
            if (resumeRoot == null)
            { return; }
            if (resumeDesk != null)
            {
                Vector2 before = resumeDesk.sizeDelta;
                SizeResumeDesk();
                if (before != resumeDesk.sizeDelta)
                {
                    WriteResumeDetail();
                }
            }
            resumePoll -= dt;
            if (resumePoll <= 0f)
            {
                resumePoll = 0.1f;
                RefreshResumes();
            }
        }
    }
}
