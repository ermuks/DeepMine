using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Build: two tiles (outpost, demolish) with their cost in Amber, then the structures that stand already,
    /// in a well. A tile always shows what building costs; one that is not unlocked yet adds a line "🔒 해금 $1,500 · 강화"
    /// (critique round 3, A1: the unlock's price alone read as the price of the building), and a click on it leads to that
    /// upgrade: it never starts a placement that could not be finished. A structure row says where it is (depth,
    /// length); who rides and who waits is its tooltip (S7), so the row is written only when the structure changes (P7).
    /// Until something stands, the demolish tile and the list of what stands are not there at all (critique round 4,
    /// S2: a tile that could not be used and an empty list): the sheet is the building tile.
    /// </summary>
    public sealed partial class PanelManager
    {
        /// <summary>Three tiles share the well's edges, 16 px from the frame (D3); 168 wide gives "🔒 해금 $1,500 · 강화" one line.</summary>
        private const float BuildTileWidth = 168f;
        private const float TileHeight = 156f;
        private const float TileGap = 8f;
        /// <summary>Everything in a tile starts 12 px in: two short lines of 15 px fit without a lone word on the second.</summary>
        private const float TilePad = 12f;
        private const float StructureRowHeight = 56f;
        private const float StructureListTop = TileHeight + Theme.S16 + 28f;

        private sealed class BuildTile
        {
            public UiKit.UiButton Button;
            public Image Icon;
            public GameObject Badge;
            public Image Place;
            public UiHoverTint Reveal;
            public Text Name;
            public Image CostLock;
            public Text Cost;
            public Text Line;
            public UiTip Tip;
            public InteractionMode Mode;
            public string UnlockId;
            public string UnlockCategory;
            public long Shown = long.MinValue;
        }

        private sealed class StructureRow
        {
            public RectTransform Rt;
            public Image Icon;
            public Text Title;
            public Text Sub;
            public Image Divider;
            public UiKit.UiButton Remove;
            public UiTip Tip;
            public Facility Outpost;
            public Bridge Bridge;
            public long Key = long.MinValue;
        }

        /// <summary>0 outpost, 1 demolish.</summary>
        private readonly BuildTile[] buildTiles = new BuildTile[2];
        private readonly List<StructureRow> structureRows = new List<StructureRow>();
        private UiKit.Scroller structureScroller;
        private UiKit.BodyWell structureWell;
        private Text structureCaption;
        private int structureSignature = int.MinValue;
        private int structureCount;
        /// <summary>1: the demolish tile and the list are shown (something stands), 0: not, -1: not laid out yet.</summary>
        private int structuresShown = -1;

        private void BuildBuild(View v)
        {
            buildTiles[0] = MakeBuildTile(v.Root, 0f, "outpost", "build.name.outpost", "build.outpost.d", "build.outpost", InteractionMode.BuildOutpost);
            buildTiles[1] = MakeBuildTile(v.Root, BuildTileWidth + TileGap, "demolish", "build.name.demolish", "build.demolish.d", null, InteractionMode.Demolish);
            structureCaption = UiKit.Caption(v.Root, loc.T("build.existing"), TextAnchor.MiddleLeft);
            UiKit.TopStrip(structureCaption.rectTransform, In, In, TileHeight + Theme.S16, 20f);
            structureWell = UiKit.MakeBodyWell(v.Root, 0f, StructureListTop, 0f, 0f);
            v.Wells.Add(structureWell);
            structureScroller = UiKit.MakeScroller(v.Root, StructureRowHeight);
            UiKit.Stretch(structureScroller.Root, 0, 0, 0, StructureListTop);
        }

        /// <summary>Underground sale points and bridges that stand now, counted from the world (the rows may not be laid out yet).</summary>
        private int StructuresStanding()
        {
            IList<Facility> facilities = w.Facilities.All;
            int n = w.Bridges.Count;
            for (int i = 0; i < facilities.Count; i++)
            {
                if (facilities[i].kind == FacilityKind.Outpost)
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>The Build sheet: two tiles, the caption and one row per structure; the building tile alone while nothing stands (S2).</summary>
        private void MeasureBuild(View v)
        {
            int n = StructuresStanding();
            int tiles = n == 0 ? 1 : 2;
            v.Width = tiles * BuildTileWidth + (tiles - 1) * TileGap + 2f * UiKit.Sheet.Pad;
            v.Height = n == 0 ? TileHeight : StructureListTop + n * StructureRowHeight;
        }

        /// <summary>The demolish tile and the list of what stands come with the first structure and go with the last.</summary>
        private void ShowStructures(bool any)
        {
            int state = any ? 1 : 0;
            if (state == structuresShown)
            { return; }
            structuresShown = state;
            buildTiles[1].Button.Rt.gameObject.SetActive(any);
            structureCaption.gameObject.SetActive(any);
            structureWell.Rt.gameObject.SetActive(any);
            structureScroller.Root.gameObject.SetActive(any);
        }

        /// <summary>A tile, 160 x 156: glyph, name, cost in Amber, two lines in Mid (15 px, S7). Under the pointer it lights and shows the place glyph.</summary>
        private BuildTile MakeBuildTile(Transform parent, float x, string icon, string nameKey, string descKey, string unlockId, InteractionMode mode)
        {
            BuildTile t = new BuildTile();
            t.Mode = mode;
            t.UnlockId = unlockId;
            t.Button = UiKit.Blank(parent, ButtonKind.Secondary, () =>
            {
                host.SetMode(t.Mode);
                Close();
            });
            UiKit.TopLeft(t.Button.Rt, x, 0f, BuildTileWidth, TileHeight);
            t.Tip = Outside(t.Button.Tip(loc.T(nameKey), null, descKey != null ? loc.T(descKey) : null));
            if (unlockId != null)
            {
                // Locked: a click says no and shows the upgrade that opens it.
                UpgradeDef def = w.Defs.GetUpgrade(unlockId);
                t.UnlockCategory = def != null ? def.category : "Facilities";
                t.Button.LockedClick = () => FocusUpgrade(t.UnlockCategory, t.UnlockId);
            }
            t.Icon = UiKit.Icon(t.Button.Rt, UiKit.Ic(icon), Theme.IconRail, mode == InteractionMode.Demolish ? Theme.Danger : Theme.Bone);
            UiKit.TopLeft(t.Icon.rectTransform, TilePad, TilePad, Theme.IconRail, Theme.IconRail);
            Image disc = UiKit.Pill("Lock", t.Icon.transform, Theme.Ink900Solid);
            disc.sprite = UiKit.CircleSprite;
            disc.type = Image.Type.Simple;
            disc.raycastTarget = false;
            UiKit.Place(disc.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(2f, -2f), new Vector2(18f, 18f));
            Image glyph = UiKit.Icon(disc.transform, UiKit.Ic("lock"), Theme.IconSmall, Theme.Bone);
            UiKit.Center(glyph.rectTransform, 0f, 0f, Theme.IconSmall, Theme.IconSmall);
            t.Badge = disc.gameObject;
            t.Badge.SetActive(false);
            // "Put it here": seen only under the pointer, top right, so a tile reads as something to click (S7).
            t.Place = UiKit.Icon(t.Button.Rt, UiKit.Ic("place"), Theme.IconSmall, Color.white);
            UiKit.Place(t.Place.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-TilePad, -(TilePad + 4f)), new Vector2(Theme.IconSmall, Theme.IconSmall));
            t.Reveal = t.Button.Rt.gameObject.AddComponent<UiHoverTint>();
            t.Reveal.Init(t.Place, Theme.Alpha(Theme.Bone, 0f), Theme.Bone, null);
            float textWidth = BuildTileWidth - 2f * TilePad;
            t.Name = UiKit.Bold(t.Button.Rt, loc.T(nameKey), Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            t.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(t.Name.rectTransform, TilePad, 52f, textWidth, 24f);
            t.Cost = UiKit.Line(t.Button.Rt, "", Theme.F15, Theme.Amber, TextAnchor.MiddleLeft);
            UiKit.TopLeft(t.Cost.rectTransform, TilePad, 80f, textWidth, 22f);
            // 15 px Mid like every second line of a sheet (S7); a long one takes the second line it has room for.
            t.Line = UiKit.Label(t.Button.Rt, "", Theme.F15, Theme.Mid, TextAnchor.UpperLeft);
            t.Line.supportRichText = true;
            t.Line.verticalOverflow = VerticalWrapMode.Truncate;
            UiKit.TopLeft(t.Line.rectTransform, TilePad, 106f, textWidth, 40f);
            // Locked: a lock before the line "해금 $1,500 · 강화" (A1), in Mid like the line.
            t.CostLock = UiKit.Icon(t.Button.Rt, UiKit.Ic("lock"), Theme.IconSmall, Theme.Mid);
            UiKit.TopLeft(t.CostLock.rectTransform, TilePad, 109f, Theme.IconSmall, Theme.IconSmall);
            return t;
        }

        /// <summary>For screenshots: a tile as it looks under the pointer (its fill and the place glyph), or back at rest.</summary>
        public void HoverBuildTile(int index, bool on)
        {
            BuildTile t = index >= 0 && index < buildTiles.Length ? buildTiles[index] : null;
            if (t == null)
            { return; }
            if (on)
            {
                t.Button.Fx.OnPointerEnter(null);
                t.Reveal.OnPointerEnter(null);
                return;
            }
            t.Button.Fx.OnPointerExit(null);
            t.Reveal.OnPointerExit(null);
        }

        private void RefreshBuild()
        {
            IList<Facility> facilities = w.Facilities.All;
            int signature = 17;
            for (int i = 0; i < facilities.Count; i++)
            {
                if (facilities[i].kind == FacilityKind.Outpost)
                {
                    signature = signature * 31 + 100000 + facilities[i].id;
                }
            }
            for (int i = 0; i < w.Bridges.Count; i++)
            {
                signature = signature * 31 + 200000 + w.Bridges[i].Id;
            }
            if (signature != structureSignature)
            {
                structureSignature = signature;
                LayoutStructures(facilities);
            }
            for (int i = 0; i < buildTiles.Length; i++)
            {
                RefreshBuildTile(buildTiles[i]);
            }
            for (int i = 0; i < structureCount; i++)
            {
                RefreshStructureRow(structureRows[i]);
            }
        }

        private void RefreshBuildTile(BuildTile t)
        {
            bool unlocked = t.UnlockId == null || w.Upgrades.Level(t.UnlockId) > 0;
            UpgradeDef def = unlocked ? null : w.Defs.GetUpgrade(t.UnlockId);
            long price = def != null ? w.Upgrades.NextCost(def) : 0;
            long key = unlocked ? 1L : -1L - price;
            if (key == t.Shown)
            { return; }
            t.Shown = key;
            t.Button.SetInteractable(unlocked);
            t.Badge.SetActive(!unlocked);
            t.Place.gameObject.SetActive(unlocked);
            t.CostLock.gameObject.SetActive(!unlocked);
            t.Name.color = unlocked ? Theme.Bone : Theme.Mid;
            Color iconColor = t.Mode == InteractionMode.Demolish ? Theme.Danger : Theme.Bone;
            t.Icon.color = unlocked ? iconColor : Theme.Seen(iconColor, 0.45f);
            t.Line.rectTransform.anchoredPosition = new Vector2(unlocked ? TilePad : TilePad + Theme.IconSmall + 4f, t.Line.rectTransform.anchoredPosition.y);
            t.Line.rectTransform.sizeDelta = new Vector2(BuildTileWidth - 2f * TilePad - (unlocked ? 0f : Theme.IconSmall + 4f), t.Line.rectTransform.sizeDelta.y);
            BalanceData b = w.Defs.Balance;
            // What building costs is always on the tile, locked or not (A1): the unlock is a line of its own under it,
            // with only its price in Amber, so it never reads as the price of the building.
            string locked = unlocked ? null : loc.F("build.tile.unlock", "<color=" + Theme.AmberHex + ">" + Price(price) + "</color>");
            switch (t.Mode)
            {
                case InteractionMode.BuildOutpost:
                    t.Cost.color = Theme.Amber;
                    t.Cost.text = Price(b.outpostCostCents);
                    t.Line.text = locked ?? loc.T("build.tile.outpost.line");
                    break;
                default:
                    t.Cost.color = Theme.Positive;
                    t.Cost.text = loc.T("build.tile.demolish.cost");
                    t.Line.text = loc.T("build.tile.demolish.line");
                    break;
            }
        }

        /// <summary>
        /// Rows are pooled and re-assigned only when a structure was built or removed; each kind is counted from 1 ("지하
        /// 판매소 #1", S7). The sheet takes the new height in place.
        /// </summary>
        private void LayoutStructures(IList<Facility> facilities)
        {
            int n = 0;
            int outposts = 0;
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                if (f.kind != FacilityKind.Outpost)
                { continue; }
                StructureRow r = StructureRowAt(n++);
                r.Outpost = f;
                r.Bridge = null;
                r.Key = long.MinValue;
                r.Icon.sprite = UiKit.Ic("outpost", Theme.IconRail);
                r.Title.text = loc.F("build.row.outpost", ++outposts);
                // Its row says all there is (its depth): no tooltip to repeat it.
                r.Tip.enabled = false;
            }
            for (int i = 0; i < w.Bridges.Count; i++)
            {
                StructureRow r = StructureRowAt(n++);
                r.Outpost = null;
                r.Bridge = w.Bridges[i];
                r.Key = long.MinValue;
                r.Icon.sprite = UiKit.Ic("bridge", Theme.IconRail);
                r.Title.text = loc.F("build.row.bridge", i + 1);
                // Depth and length are its whole story, on the row itself.
                r.Tip.enabled = false;
            }
            structureCount = n;
            for (int i = 0; i < structureRows.Count; i++)
            {
                if (i >= n)
                {
                    structureRows[i].Rt.gameObject.SetActive(false);
                }
                else
                {
                    // The last row has no rule under it: the well's edge ends the list.
                    structureRows[i].Divider.enabled = i < n - 1;
                }
            }
            ShowStructures(n > 0);
            structureScroller.SetContentHeight(n * StructureRowHeight);
            MeasureBuild(views[(int)PanelId.Build]);
            ContentResized(PanelId.Build);
        }

        private StructureRow StructureRowAt(int index)
        {
            if (index < structureRows.Count)
            {
                structureRows[index].Rt.gameObject.SetActive(true);
                return structureRows[index];
            }
            StructureRow r = new StructureRow();
            r.Rt = UiKit.ListRow(structureScroller.Content, index * StructureRowHeight, StructureRowHeight, true);
            r.Divider = r.Rt.Find("Divider").GetComponent<Image>();
            r.Tip = Outside(UiTip.Set(r.Rt.gameObject, null));
            r.Tip.Provider = this;
            r.Icon = UiKit.Icon(r.Rt, null, Theme.IconRail, Theme.Bone);
            UiKit.TopLeft(r.Icon.rectTransform, In, (StructureRowHeight - Theme.IconRail) * 0.5f, Theme.IconRail, Theme.IconRail);
            float textX = In + Theme.IconRail + Theme.S12;
            r.Title = UiKit.Bold(r.Rt, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft);
            r.Title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopStrip(r.Title.rectTransform, textX, 100f, 8f, 22f);
            r.Sub = UiKit.Caption(r.Rt, "", TextAnchor.MiddleLeft);
            UiKit.TopStrip(r.Sub.rectTransform, textX, 100f, 30f, 18f);
            // Two actions, one kind of button: neither has a surface until the pointer is on it, and the one that
            // destroys is quiet (Mid) until then. The glyph of the outer one ends on the content inset.
            float edge = In - (40f - Theme.IconInline) * 0.5f;
            r.Remove = UiKit.IconButton(r.Rt, UiKit.Ic("demolish"), 40f, Theme.IconInline, ButtonKind.Ghost, () => RemoveStructure(r));
            r.Remove.SetFg(Theme.Mid, Theme.Danger);
            AtRight(r.Remove.Rt, edge, 40f, 40f);
            Outside(r.Remove.Tip(loc.T("build.remove"), null, loc.T("build.remove_tip"))).Against(r.Rt);
            UiKit.UiButton go = UiKit.IconButton(r.Rt, UiKit.Ic("eye"), 40f, Theme.IconInline, ButtonKind.Ghost, () => ShowStructure(r));
            AtRight(go.Rt, edge + 40f + 4f, 40f, 40f);
            Outside(go.Tip(loc.T("build.goto"), null, loc.T("build.goto_tip"))).Against(r.Rt);
            structureRows.Add(r);
            return r;
        }

        /// <summary>Depth and length change only when the structure does (it is extended or taken down): the key is those, nothing that moves.</summary>
        private void RefreshStructureRow(StructureRow r)
        {
            if (r.Outpost != null)
            {
                long depth = (long)(-r.Outpost.y * 10.0);
                if (depth == r.Key)
                { return; }
                r.Key = depth;
                r.Sub.text = loc.F("build.row.outpost_sub", HudController.DepthShort(-r.Outpost.y));
                return;
            }
            if (r.Bridge != null)
            {
                long span = (long)r.Bridge.TopNy * 100000L + (r.Bridge.Nx1 - r.Bridge.Nx0);
                if (span == r.Key)
                { return; }
                r.Key = span;
                r.Sub.text = loc.F("build.row.lift_sub", UiFmt.Length(r.Bridge.DepthMeters), UiFmt.Length(r.Bridge.LengthMeters));
                r.Remove.SetInteractable(true);
            }
        }

        private void ShowStructure(StructureRow r)
        {
            if (r.Outpost != null)
            {
                LookAt(r.Outpost.x, r.Outpost.y + 1.0);
                return;
            }
            if (r.Bridge != null)
            {
                WorldPoint c = r.Bridge.Center;
                LookAt(c.x, c.y + 0.6);
            }
        }

        private void RemoveStructure(StructureRow r)
        {
            if (r.Outpost != null)
            {
                w.DemolishOutpost(r.Outpost);
            }
            else if (r.Bridge != null)
            {
                w.DemolishBridge(r.Bridge);
            }
            RefreshBuild();
        }
    }
}
