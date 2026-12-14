using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The crew ladder on top of Upgrades › Crew (storyboard 7, S5 and S5b): six ore tiles with the level each needs.
    /// Two marks stand over the tiles and may stand over different ones: the crew glyph over the best ore a worker on
    /// the payroll may mine, the recruit glyph over the ore new applicants come qualified for. Under the tile that
    /// opens the next recruit stage three small pictures say how: a worker grown on the job, carrying that ore, at the
    /// sale point; the ones already true are bright. Read twice a second, written only when a reading differs.
    /// Shown once hiring is bought (before that the tab has one usable row and the ladder would say nothing yet).
    /// </summary>
    public sealed partial class PanelManager
    {
        private const string LadderCategory = "Crew";
        private const float LadderHeight = 120f;
        private const float LadderMarkY = 8f;
        private const float LadderTileY = 32f;
        private const float LadderTile = 32f;
        private const float LadderLevelY = 66f;
        private const float LadderCondY = 88f;
        private const float LadderMove = 0.4f;
        private static readonly Color LadderDim = new Color(1f, 1f, 1f, 0.35f);

        private sealed class LadderNode
        {
            public UiKit.UiButton Button;
            public Image Ore;
            public Text Level;
            public float X;
            public int Lit = -1;
        }

        /// <summary>
        /// Set by the crew list's owner: shows the crew sorted by what is left to this tier's level and returns true.
        /// While null the tiles are pictures, not buttons (a click that only opened the list would promise a sort).
        /// </summary>
        public Func<int, bool> CrewTowardTier;

        private bool ladderVisible;
        private LadderNode[] ladderNodes;
        private RectTransform ladderCrewMark;
        private RectTransform ladderRecruitMark;
        private UiTip ladderCrewTip;
        private UiTip ladderRecruitTip;
        private RectTransform ladderProgress;
        private RectTransform ladderCond;
        private readonly Image[] ladderCondPics = new Image[3];
        private UiTip ladderCondTip;
        private CrewLadderView ladderShown;
        private bool ladderRead;
        private bool ladderClickable;
        private int ladderSkip;
        private int ladderWrites;
        private Sprite[] oreSprites;

        /// <summary>The ladder is about hiring and growing workers: it comes with the purchase that starts both.</summary>
        private bool LadderWanted()
        {
            return w.Recruitment.Unlocked;
        }

        /// <summary>A material's picture (the icon of its data, else Resources/Key.png); looked up once per material.</summary>
        private Sprite OreSprite(byte material)
        {
            if (oreSprites == null)
            {
                oreSprites = new Sprite[w.Defs.Materials.MaxId + 1];
            }
            if (material >= oreSprites.Length)
            { return null; }
            if (oreSprites[material] == null)
            {
                MaterialDef d = w.Defs.Materials.Get(material);
                if (d == null)
                { return null; }
                oreSprites[material] = cat.Sprite(d.IconPath) ?? cat.Sprite("Resources/" + d.Key + ".png");
            }
            return oreSprites[material];
        }

        private Sprite OreSpriteOfTier(int tier)
        {
            MaterialDef d = CrewLadderLogic.OreOfTier(w.Defs, tier);
            return d != null ? OreSprite(d.Id) : null;
        }

        private RectTransform BuildLadder(RectTransform content)
        {
            RectTransform block = UiKit.Rect("Ladder", content);
            UiKit.TopStrip(block, 0, 0, 0, LadderHeight);
            ProgressionRules rules = w.Defs.Progression;
            int n = rules.MaxTier;
            float inner = views[(int)PanelId.Upgrades].Width - 2f * UiKit.Sheet.Pad;
            float first = In + Theme.S24 + LadderTile * 0.5f;
            float step = n > 1 ? (inner - 2f * first) / (n - 1) : 0f;
            ladderNodes = new LadderNode[n];
            // The rail the tiles stand on, and the best worker's way to the next tile in Bone (not Amber: no money here).
            Image rail = UiKit.Flat("Rail", block, Theme.RowDivider);
            rail.raycastTarget = false;
            UiKit.TopLeft(rail.rectTransform, first, LadderTileY + LadderTile * 0.5f - 1f, step * (n - 1), 2f);
            Image progress = UiKit.Flat("Progress", block, Theme.Bone);
            progress.raycastTarget = false;
            ladderProgress = progress.rectTransform;
            UiKit.TopLeft(ladderProgress, first, LadderTileY + LadderTile * 0.5f - 1f, 0f, 2f);
            for (int i = 0; i < n; i++)
            {
                int tier = i + 1;
                LadderNode node = new LadderNode();
                node.X = first + i * step;
                node.Button = UiKit.Blank(block, ButtonKind.Ghost, () => PickLadderTier(tier));
                UiKit.TopLeft(node.Button.Rt, node.X - LadderTile * 0.5f, LadderTileY, LadderTile, LadderTile);
                Image tile = UiKit.Control("Tile", node.Button.Rt, Theme.ControlFill);
                tile.raycastTarget = false;
                UiKit.Stretch(tile.rectTransform, 0, 0, 0, 0);
                node.Ore = UiKit.Icon(node.Button.Rt, OreSpriteOfTier(tier), Theme.IconRail, Color.white);
                UiKit.Center(node.Ore.rectTransform, 0f, 0f, Theme.IconRail, Theme.IconRail);
                node.Level = UiKit.Lift(UiKit.Bold(block, "Lv " + rules.RequiredLevelOfTier(tier).ToString(CultureInfo.InvariantCulture), Theme.F13, Theme.Low, TextAnchor.MiddleCenter));
                node.Level.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.TopLeft(node.Level.rectTransform, node.X - 30f, LadderLevelY, 60f, 18f);
                MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, tier);
                Outside(node.Button.Tip(ore != null ? ore.Name(loc.IsKorean) : "", null, null));
                node.Button.SetInteractable(false);
                ladderNodes[i] = node;
            }
            ladderCrewMark = LadderMark(block, "crew", out ladderCrewTip);
            ladderCrewTip.Title = loc.T("menu.crew");
            ladderRecruitMark = LadderMark(block, "recruit", out ladderRecruitTip);
            ladderRecruitTip.Title = loc.T("menu.recruit");
            // What opens the next recruit stage: worker grown on the job › carrying the ore › sale point.
            ladderCond = UiKit.Rect("Next", block);
            UiKit.TopLeft(ladderCond, 0f, LadderCondY, 76f, 20f);
            Image hit = UiKit.Flat("Hit", ladderCond, Theme.Clear);
            // 32 px high under the pointer (the pictures stay 16): the tip is the only way to their words.
            UiKit.Stretch(hit.rectTransform, -4, -6, -4, -6);
            ladderCondTip = Outside(UiTip.Set(ladderCond.gameObject, ""));
            string[] glyphs = { "crew", null, "sell" };
            for (int i = 0; i < 3; i++)
            {
                ladderCondPics[i] = UiKit.Icon(ladderCond, glyphs[i] != null ? UiKit.Ic(glyphs[i], Theme.IconSmall) : null, Theme.IconSmall, Theme.Low);
                UiKit.TopLeft(ladderCondPics[i].rectTransform, i * 30f, 2f, Theme.IconSmall, Theme.IconSmall);
                if (i < 2)
                {
                    Image then = UiKit.Icon(ladderCond, UiKit.Ic("chevron_right", 12f), 12f, Theme.Low);
                    UiKit.TopLeft(then.rectTransform, i * 30f + 17f, 4f, 12f, 12f);
                }
            }
            Image line = UiKit.Flat("Divider", block, Theme.Hairline);
            line.raycastTarget = false;
            UiKit.TopStrip(line.rectTransform, In, In, LadderHeight - 5f, 1f);
            ladderVisible = LadderWanted();
            ladderRead = false;
            return block;
        }

        private RectTransform LadderMark(RectTransform block, string glyph, out UiTip tip)
        {
            Image mark = UiKit.Icon(block, UiKit.Ic(glyph, Theme.IconInline), Theme.IconInline, Theme.Bone);
            mark.raycastTarget = true;
            UiKit.TopLeft(mark.rectTransform, 0f, LadderMarkY, Theme.IconInline, Theme.IconInline);
            tip = Outside(UiTip.Set(mark.gameObject, ""));
            return mark.rectTransform;
        }

        private void PickLadderTier(int tier)
        {
            if (CrewTowardTier != null)
            {
                CrewTowardTier(tier);
            }
        }

        /// <summary>For screenshots and tests of the sheet: what the ladder shows now.</summary>
        /// <summary>For input checks: a tab of the open upgrade sheet (0 = mine, 1 = tools, 2 = crew, 3 = facilities).</summary>
        public RectTransform UpgradeTabRect(int index)
        {
            return open == PanelId.Upgrades && index >= 0 && index < upgradeTabs.Items.Length ? upgradeTabs.Items[index].Rt : null;
        }

        /// <summary>Resumes that left since the screen was last opened, as the "−n" chip shows it now.</summary>
        public int RecruitEvictedShown
        {
            get { return recruitEvictedShown; }
        }

        public bool LadderVisible
        {
            get { return ladderVisible; }
        }

        /// <summary>Times the ladder was drawn again: stays put while the crew and the stage do not change.</summary>
        public int LadderWrites
        {
            get { return ladderWrites; }
        }

        /// <summary>The resume the resume screen shows now.</summary>
        public Resume SelectedResume
        {
            get { return open == PanelId.Recruit ? selectedResume : null; }
        }

        public CrewLadderView LadderShown
        {
            get { return ladderShown; }
        }

        private void RefreshLadder(UpgradeList list)
        {
            if (LadderWanted() != ladderVisible)
            {
                // Hiring was bought: the ladder comes in above the rows and the sheet takes the new height in place.
                ladderVisible = !ladderVisible;
                PlaceUpgradeRows(list);
                UpgradeTabResized();
                ladderRead = false;
            }
            if (!ladderVisible)
            { return; }
            bool clickable = CrewTowardTier != null;
            if (clickable != ladderClickable)
            {
                ladderClickable = clickable;
                for (int i = 0; i < ladderNodes.Length; i++)
                {
                    ladderNodes[i].Button.SetInteractable(clickable);
                }
            }
            // One pass over the crew: twice a second is plenty for a level or a backpack.
            if (ladderRead && ++ladderSkip < 5)
            { return; }
            ladderSkip = 0;
            CrewLadderView v = CrewLadderLogic.Read(w);
            if (ladderRead && v.Same(ladderShown))
            { return; }
            ladderWrites++;
            bool first = !ladderRead;
            bool stageMoved = !first && v.RecruitTier != ladderShown.RecruitTier;
            ladderRead = true;
            ladderShown = v;
            ProgressionRules rules = w.Defs.Progression;
            int reached = Mathf.Max(v.CrewTier, v.RecruitTier);
            for (int i = 0; i < ladderNodes.Length; i++)
            {
                LadderNode node = ladderNodes[i];
                int lit = i + 1 <= reached ? 1 : 0;
                if (lit == node.Lit)
                { continue; }
                node.Lit = lit;
                node.Ore.color = lit == 1 ? Color.white : LadderDim;
                node.Level.color = lit == 1 ? Theme.Mid : Theme.Low;
            }
            // Both marks over one tile stand side by side; over different tiles each is centred on its own.
            bool together = v.CrewTier > 0 && v.CrewTier == v.RecruitTier;
            float half = Theme.IconInline * 0.5f;
            ladderCrewMark.gameObject.SetActive(v.CrewTier > 0);
            if (v.CrewTier > 0)
            {
                ladderCrewMark.anchoredPosition = new Vector2(ladderNodes[v.CrewTier - 1].X - half - (together ? half + 1f : 0f), -LadderMarkY);
                ladderCrewTip.Desc = "Lv " + v.CrewBestLevel.ToString(CultureInfo.InvariantCulture);
            }
            Vector2 recruitAt = new Vector2(ladderNodes[v.RecruitTier - 1].X - half + (together ? half + 1f : 0f), -LadderMarkY);
            if (stageMoved && !RecruitSignalClock.ReduceMotion && open == PanelId.Upgrades && sheet.IsOpen)
            {
                // A stage opened while the ladder is watched: the mark goes there in one move (S5b frame 4).
                UiMotion.Pos(ladderRecruitMark, recruitAt, LadderMove, Ease.OutCubic);
            }
            else
            {
                UiMotion.Stop(ladderRecruitMark);
                ladderRecruitMark.anchoredPosition = recruitAt;
            }
            int stage = w.Recruitment.UnlockedStage;
            ladderRecruitTip.Desc = loc.F("recruit.stage_range", w.Recruitment.LevelMin(stage), w.Recruitment.LevelMax(stage));
            // The best worker's way to the next tile.
            float from = v.CrewTier > 0 ? ladderNodes[v.CrewTier - 1].X : ladderNodes[0].X;
            float to = v.CrewTier > 0 && v.CrewTier < ladderNodes.Length ? ladderNodes[v.CrewTier].X : from;
            ladderProgress.sizeDelta = new Vector2(Mathf.Round(from - ladderNodes[0].X + (to - from) * v.ProgressPercent / 100f), 2f);
            ladderCond.gameObject.SetActive(v.NextTier > 0);
            if (v.NextTier <= 0)
            { return; }
            float inner = views[(int)PanelId.Upgrades].Width - 2f * UiKit.Sheet.Pad;
            float x = Mathf.Clamp(ladderNodes[v.NextTier - 1].X - 38f, In, inner - In - 76f);
            ladderCond.anchoredPosition = new Vector2(Mathf.Round(x), -LadderCondY);
            MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, v.NextTier);
            ladderCondPics[1].sprite = ore != null ? OreSprite(ore.Id) : null;
            ladderCondPics[0].color = v.Leveled ? Theme.Bone : Theme.Low;
            ladderCondPics[1].color = v.Carrying ? Color.white : LadderDim;
            // The sale is the step that opens the stage: it is never done while this stage is still the next one.
            ladderCondPics[2].color = Theme.Low;
            ladderCondTip.Title = loc.F("recruit.unlock_cond", v.NextLevel, ore != null ? ore.Name(loc.IsKorean) : "");
        }
    }
}
