using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform findLayer, findHint;
        internal RectTransform VisibleRockHint => findHint != null && findHint.gameObject.activeInHierarchy ? findHint : null;
        private RockTraceGraphic rockTraces;
        private Image findBadge;
        private Text findLabel;
        private int findShown;
        private float findUntil, findPoll;
        private float paidHintUntil;
        private long hintedX, hintedY;
        private FindKind hintedKind;
        private byte hintedMat;
        private decimal hintedRate;
        private Language hintedLanguage;
        private bool surveyAnnounced;

        private string DigText(string ko, string en, string ja) => ColonyText(ko, en, ja);

        private string FindName(FindKind kind)
        {
            switch (kind)
            {
                case FindKind.Seam: return DigText("균열", "Fault", "亀裂");
                case FindKind.Fossil: return DigText("고사리 화석", "Fern fossil", "シダの化石");
                case FindKind.Spring: return DigText("지하수", "Spring", "湧き水");
                case FindKind.Cavern: return DigText("동굴 입구", "Cave mouth", "洞窟の入口");
                case FindKind.Crystal: return DigText("수정 군락", "Crystal cluster", "水晶群");
                case FindKind.Oil: return DigText("원유 흔적", "Oil seep", "原油の跡");
                case FindKind.Vein: return DigText("광맥", "Vein", "鉱脈");
                case FindKind.Partition: return DigText("얇은 벽", "Thin wall", "薄い壁");
                default: return "";
            }
        }

        private string FindAction(FindKind kind)
        {
            switch (kind)
            {
                case FindKind.Cavern:
                case FindKind.Partition: return DigText("통로 열기", "Break through", "道を開く");
                case FindKind.Fossil:
                    return w.Exploration.Fossils > 0 ? DigText("넓게 파기", "Wide cut", "広く掘る") :
                        DigText("도감 예측 +22 m", "Relic forecast +22 m", "図鑑予測 +22 m");
                case FindKind.Spring: return DigText("30초간 채굴 속도 +25%", "Dig speed +25% for 30s", "30秒間採掘速度 +25%");
                case FindKind.Oil: return DigText("시료 채취", "Take sample", "試料を採取");
                case FindKind.Crystal: return DigText("부채꼴 연쇄", "Fan out", "扇状に連鎖");
                default: return DigText("연쇄 채굴", "Chain dig", "連鎖採掘");
            }
        }

        private void BuildFindLayer()
        {
            findLayer = UiKit.Rect("Rock clues", hud.WorldLayer);
            UiKit.Stretch(findLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(findLayer, false);
            findLayer.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            rockTraces = findLayer.gameObject.AddComponent<RockTraceGraphic>();
            findHint = UiKit.Rect("Rock detail", findLayer);
            UiKit.Place(findHint, Vector2.zero, Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, new Vector2(280, 40));
            MineArt.ShiftPlate(findHint);
            findBadge = UiKit.Icon(findHint, null, 32, Color.white);
            UiKit.TopLeft(findBadge.rectTransform, 6, 4, 32, 32);
            findLabel = UiKit.Line(findHint, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.TopStrip(findLabel.rectTransform, 38, 10, 0, 40);
            findHint.gameObject.SetActive(false);
        }

        private Vector2 FindPoint(long x, long y) => hud.WorldToCanvas((x + .5) * WorldConstants.CellSize, (y + .5) * WorldConstants.CellSize);

        private void ShowFindHint(FindKind kind, string text, Color color)
        {
            bool rock = kind == FindKind.Seam || kind == FindKind.Vein;
            findBadge.gameObject.SetActive(!rock);
            if (!rock) findBadge.sprite = MineArt.RockClue(kind);
            UiKit.TopStrip(findLabel.rectTransform, rock ? 10 : 38, 10, 0, 40);
            findLabel.text = text;
            findLabel.color = color;
            float width = Mathf.Clamp(Mathf.Ceil(findLabel.preferredWidth) + (rock ? 28 : 56), 154, 438);
            findHint.sizeDelta = new Vector2(width, 40);
        }

        private void ShowFindReward()
        {
            var f = w.LastFind;
            hintedX = f.X;
            hintedY = f.Y;
            hintedMat = 0;
            hintedKind = FindKind.None;
            findPoll = 0;
            // The strike already displays the actual payment in the world.
            if (f.Kind == FindKind.Seam || f.Kind == FindKind.Vein)
            {
                findUntil = 0;
                paidHintUntil = UiTime.Now + .45f;
                return;
            }
            findUntil = UiTime.Now + 1.25f;
            string reward;
            if (f.Kind == FindKind.Oil && !w.OilPipeInstalled)
                reward = DigText("시료 ", "Samples ", "試料 ") + UiFmt.Count(w.Exploration.OilSamples);
            else if (f.Kind == FindKind.Fossil && w.Exploration.Fossils == 1)
                reward = DigText("도감 예측 +22 m", "Relic forecast +22 m", "図鑑予測 +22 m");
            else if (f.Kind == FindKind.Crystal && w.Exploration.Crystals == 1)
                reward = DigText("도감 예측 +9 m", "Relic forecast +9 m", "図鑑予測 +9 m");
            else if (f.Kind == FindKind.Crystal || f.Kind == FindKind.Cavern)
                reward = DigText("발광균 주변 연쇄 +1", "Glowcaps · Chain +1", "光る菌の周囲で連鎖 +1");
            else if (f.Kind == FindKind.Spring) reward = FindAction(f.Kind);
            else if (w.LastWasTrace) reward = DigText("흔적 복원", "Trace restored", "痕跡復元");
            else if (w.LastFindGrams > 0) reward = "+" + UiFmt.Mass(w.LastFindGrams);
            else reward = DigText("발견", "Found", "発見");
            ShowFindHint(f.Kind, FindName(f.Kind) + "  ·  " + reward, Theme.Positive);
        }

        private void PollFindAim(long x, long y)
        {
            if (host is GameBootstrap boot &&
                boot.TerrainView != null && !boot.TerrainView.CanShowClue(x, y))
            {
                hintedMat = 0;
                return;
            }
            var s = MiningTargeting.BuildShape(w, w.Player, w.Defs.GetTool(w.Player.ToolId), x, y);
            var m = w.Terrain.GetMaterial(x, y);
            if (host is GameBootstrap preview && preview.AimNearMagma)
            {
                hintedMat = m;
                hintedRate = -1;
                int side = w.SignOverlaps((x + .5) * WorldConstants.CellSize, (y + .5) * WorldConstants.CellSize, 3)
                    ? w.Crew.Colony.WorkedSide : 0;
                string warning = side < 0
                    ? DigText("!  마그마 유출 위험 · 팻말 왼쪽에 채굴 흔적", "!  Magma hazard · Crew dug left of sign", "!  マグマ流出の危険 · 標識の左に採掘跡")
                    : side > 0
                    ? DigText("!  마그마 유출 위험 · 팻말 오른쪽에 채굴 흔적", "!  Magma hazard · Crew dug right of sign", "!  マグマ流出の危険 · 標識の右に採掘跡")
                    : DigText("!  마그마 유출 위험 · 옆으로 우회", "!  Magma hazard · Dig around it", "!  マグマ流出の危険 · 横に迂回");
                ShowFindHint(FindKind.Seam, warning, Theme.Amber);
                return;
            }
            var d = w.Defs.Materials.Get(m);
            var target = w.ExploreAimFind(s);
            // A nearby swing can still discover a covered site. Do not name
            // the buried find in the tooltip before its face is visible.
            if (target.Kind != FindKind.None && target.Kind != FindKind.Partition &&
                host is GameBootstrap owner && owner.TerrainView != null &&
                !owner.TerrainView.CanShowClue(target.X,target.Y)) target = default;
            rockTraces.Target(x, y, target);
            var kind = target.Kind;
            if (kind == FindKind.Seam || kind == FindKind.Vein)
            {
                // Highlight the actual rock face. The only label is the money
                // from OnVeinPaid once a strike has earned it.
                hintedMat = 0;
                return;
            }
            if (w.AimingAtStarterLip(x,y) && kind == FindKind.None)
            {
                hintedMat = m;
                hintedKind = kind;
                hintedRate = -1;
                ShowFindHint(FindKind.Cavern, DigText("얇은 턱  ·  운반길 열기", "Thin lip  ·  Open a shortcut", "薄い段差  ·  近道を開く"), Theme.Amber);
                return;
            }
            if (kind == FindKind.None && m != WorldConstants.Air && NearbyTrace(x, y, out var imprint))
            {
                hintedMat = m;
                hintedKind = imprint;
                ShowFindHint(imprint, FindName(imprint) + DigText(" 흔적 조사", " · Recover trace", "の痕跡を調査"), Theme.Positive);
                return;
            }
            decimal rate = w.SellMultiplierPermille;
            if (w.ContinuousMining) rate *= w.Market.Rate(m) / (decimal)OreMarket.Par;
            if (m == hintedMat && kind == hintedKind && rate == hintedRate && hintedLanguage == loc.Current) return;
            hintedMat = m;
            hintedKind = kind;
            hintedRate = rate;
            hintedLanguage = loc.Current;
            if (d == null || m == WorldConstants.Air) { hintedMat = 0; return; }
            if (kind != FindKind.None)
            {
                ShowFindHint(kind, FindName(kind) + "  ·  " + FindAction(kind), Theme.Amber);
                return;
            }
            // Ordinary rock stays quiet. Put a comparable sale value on an
            // exposed mineral, next to the aim circle rather than on a panel.
            if (d.IsRock || m == w.Generator.MagmaMaterial) { hintedMat = 0; return; }
            var price = w.ContinuousMining ? w.MarketUnitPrice(m) :
                SaleService.PriceOf(d, 1000L * Mathf.Max(1, Fmt.MassDivisor), rate) / d.MassGrams;
            string name = loc.Has("material." + d.Key) ? loc.T("material." + d.Key) : d.Name(loc.IsKorean);
            ShowFindHint(FindKind.Vein, name + "  ·  " + UiFmt.Money(price) + "/kg", Theme.Amber);
        }

        // Use the same intact, revealed rock that carries the black drop. An
        // unseen player's position (especially while watching) is not a target.
        private void TryShowOilTrace()
        {
            if (surveyAnnounced || w.DispatchOnly || w.OilFieldReached || w.OilPipeInstalled ||
                w.OilSamplesUsed >= GameWorld.SurveyLimit || ColonyMapOpen || w.ReturningToPost ||
                host.IsPaused || UiTime.Now < findUntil || UiTime.Now < paidHintUntil ||
                findShown != w.FindSerial || !(host is GameBootstrap game) || game.AimNearMagma ||
                game.TerrainView == null) return;
            var area = hud.LogicalSize;
            for (int i = 0; i < w.LocalFinds.Count; ++i)
            {
                var drop = w.LocalFinds[i];
                if (drop.Kind != FindKind.Oil || !game.TerrainView.CanShowClue(drop.X, drop.Y) ||
                    !w.Terrain.IsSolid(drop.X, drop.Y)) continue;
                var at = FindPoint(drop.X, drop.Y);
                if (at.x < 24 || at.x > area.x - 24 || at.y < 100 || at.y > area.y - 138) continue;
                hintedX = drop.X;
                hintedY = drop.Y;
                hintedMat = 0;
                surveyAnnounced = true;
                findUntil = UiTime.Now + 3f;
                ShowFindHint(FindKind.Oil,
                    DigText("검은 방울을 캐서 원유 시료 채취",
                        "Mine black drops for oil samples", "黒いしずくを掘って原油を採取"),
                    Theme.Amber);
                break;
            }
        }

        private void TickExplorationView(float dt)
        {
            TickWellOptions();
            bool show = stripOn && !stageBusy && !RelicBookOpen && w.StagePhase == StagePhase.Running;
            if (!show)
            {
                if (findLayer != null && findLayer.gameObject.activeSelf) findLayer.gameObject.SetActive(false);
                return;
            }
            if (findLayer == null) BuildFindLayer();
            if (!findLayer.gameObject.activeSelf) findLayer.gameObject.SetActive(true);
            if (w.StageBaseDepth < 600) surveyAnnounced = false;
            else TryShowOilTrace();
            Vector2 size = hud.LogicalSize;
            if (findShown != w.FindSerial)
            {
                findShown = w.FindSerial;
                if (findShown > 0) ShowFindReward();
            }
            bool reward = UiTime.Now < findUntil;
            bool hint = reward;
            if (!reward && UiTime.Now >= paidHintUntil && host is GameBootstrap game && game.ExploreAim(out long tx, out long ty))
            {
                if (UiTime.Now >= findPoll || tx != hintedX || ty != hintedY)
                {
                    findPoll = UiTime.Now + .12f;
                    hintedX = tx;
                    hintedY = ty;
                    PollFindAim(tx, ty);
                }
                hint = hintedMat != 0;
            }
            rockTraces.Draw(w, host as GameBootstrap, !ColonyMapOpen);
            var atHint = FindPoint(hintedX, hintedY);
            if (atHint.x < 0 || atHint.x > size.x || atHint.y < 0 || atHint.y > size.y) hint = false;
            if (findHint.gameObject.activeSelf != hint) findHint.gameObject.SetActive(hint);
            if (!hint) return;
            float pad = findHint.sizeDelta.x * .5f + 12;
            float scale = Mathf.Abs(FindPoint(100, 0).x - FindPoint(0, 0).x);
            float gap = reward ? 58 : 38 + Mathf.Min(115, w.Stage.digSizes[w.Player.RangeLevel] * .005f * scale);
            // A single strike can award both mined material and a discovery.
            // Keep both legible, preferring the original side of the strike.
            float x = Mathf.Clamp(atHint.x, pad, size.x - pad);
            float side = atHint.y > gap + 108 ? -1f : 1f;
            float y = Mathf.Clamp(atHint.y + side * gap, 100, size.y - 208);
            for (int i = 0; i < 6; ++i)
            {
                float candidate = atHint.y + (i < 3 ? side : -side) * (gap + (i % 3) * 52f);
                if (candidate < 100 || candidate > size.y - 208) continue;
                if (hud.OverlapsMineFeedback(new Rect(x - pad, candidate - 26f, pad * 2f, 52f))) continue;
                y = candidate;
                break;
            }
            findHint.anchoredPosition = new Vector2(x, y);
        }
    }

    internal static partial class MineArt
    {
        private static readonly Sprite[] clueSprites = new Sprite[(int)FindKind.Partition + 1];
        // Receipts and menu buttons only. Buried marks belong to the world mesh.
        internal static Sprite RockClue(FindKind kind)
        {
            int key = (int)kind;
            if (clueSprites[key] != null) return clueSprites[key];
            var g = new Grid(16, 16);
            const int dark = 0x211d32, ivory = 0xffedb2;
            if (kind == FindKind.Spring || kind == FindKind.Oil)
            {
                bool water = kind == FindKind.Spring;
                for (int y = 2; y < 14; ++y)
                {
                    int r = Mathf.Min((y - 1) / 2, 4, 15 - y);
                    g.Box(6 - r, y - 1, 2 * r + 3, 3, water ? 0x194577 : 0xffbb56);
                }
                for (int y = 3; y < 14; ++y)
                {
                    int r = Mathf.Min((y - 2) / 2, 4, 15 - y);
                    g.Box(7 - r, y, 2 * r + 1, 1, water ? 0x6be9ff : 0x15172e);
                }
                g.Line(5, 10, 6, 7, 0xffffff);
                g.Box(6, 12, 3, 1, water ? 0xb0ffff : 0x68648a);
                g.Dot(11, 4, ivory);
            }
            else if (kind == FindKind.Fossil || kind == FindKind.Seam || kind == FindKind.Vein)
            {
                bool fern = kind == FindKind.Fossil;
                var rows = fern ? RockTraceGraphic.Fern : RockTraceGraphic.Amber;
                var palette = fern ? RockTraceGraphic.LeafColors : RockTraceGraphic.Sun;
                for (int y=0;y<rows.Length;++y)
                    for (int x=0;x<rows[y].Length;++x)
                    {
                        char c=rows[y][x];
                        if (c=='.' || c==',' || c==':') continue;
                        g.Dot(8+x-rows[y].Length/2,8+y-rows.Length/2,palette.Color(c));
                    }
            }
            else if (kind == FindKind.Cavern || kind == FindKind.Partition)
            {
                for (int y = 3; y <= 13; ++y)
                {
                    int r = Mathf.Min(6, y - 1);
                    g.Box(6 - r, y - 1, r * 2 + 3, 2, 0x9fe2ce);
                    g.Box(7 - r, y, r * 2 + 1, 1, dark);
                }
                g.Line(4, 6, 5, 9, 0x78a1ad);
                g.Box(8, 4, 2, 3, 0x78a1ad);
                g.Line(10, 13, 11, 10, 0x78a1ad);
            }
            else if (kind == FindKind.Crystal)
            {
                for (int i = -1; i <= 1; ++i)
                {
                    int x = 7 + i * 5, y = i == 0 ? 1 : i < 0 ? 6 : 4;
                    g.Line(6 + i * 2, 11, x - 1, y + 1, dark, 4);
                    g.Line(7 + i * 2, 11, x, y + 1, 0xbf76ff, 2);
                    g.Line(7 + i * 2, 10, x, y, 0xe6caff);
                    g.Dot(x, y, 0xffffff);
                }
                g.Box(5, 13, 6, 1, 0x834bc1);
            }
            return clueSprites[key] = g.Sprite("Rock " + kind, 0);
        }
    }
}
