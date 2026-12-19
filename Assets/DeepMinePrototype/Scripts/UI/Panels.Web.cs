using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The upgrade web: every upgrade and unlock is a node at its place in Upgrades.json ("web": [column, row]), joined to
    /// what opens it ("from", else "requires"). It starts as one node and its neighbours: a node shows once one of the
    /// nodes it hangs from is owned, the ones after it stand as locks, the rest is not there yet. A click on a node buys
    /// its next level; a click on a tool that is owned takes it in hand. Read ten times a second, written only when a
    /// node's reading differs.
    /// </summary>
    public sealed partial class PanelManager
    {
        private const float WebCellW = 128f;
        private const float WebCellH = 96f;
        private const float WebNodeW = 118f;
        private const float WebNodeH = 82f;
        private const int WebHidden = 0;
        private const int WebHinted = 1;
        private const int WebShown = 2;
        private const string WebBaseTool = "pickaxe";

        private sealed class WebNode
        {
            /// <summary>Null for the tool everyone starts with (a node to take it in hand again).</summary>
            public UpgradeDef Def;
            /// <summary>The tool this node stands for (owned: a click takes it in hand), or null.</summary>
            public string ToolId;
            public UiKit.UiButton Button;
            public Image Icon;
            public Text Name;
            public Text Level;
            public Text Status;
            public Image Held;
            public UiTip Tip;
            public Sprite Glyph;
            public string Title;
            public Vector2 Centre;
            public int[] Links;
            public Image[] Lines;
            public int Reveal = -1;
            public long Key = long.MinValue;
            public bool Owned;
        }

        private WebNode[] webNodes;
        private RectTransform webRoot;
        private float webWidth;
        private float webHeight;
        /// <summary>Nodes written since the web was made (0 more while nothing changes).</summary>
        private int webWrites;

        public int WebWrites
        {
            get { return webWrites; }
        }

        private static bool InWeb(UpgradeDef d)
        {
            return d.web != null && d.web.Length >= 2;
        }

        private int WebIndexOf(string id)
        {
            for (int i = 0; i < webNodes.Length; i++)
            {
                if (webNodes[i].Def != null && webNodes[i].Def.id == id)
                { return i; }
            }
            return -1;
        }

        /// <summary>The web's size from the places in the data (asked before the view is built).</summary>
        private void MeasureWeb(View v)
        {
            UpgradeDef[] defs = w.Defs.Upgrades;
            float minX = 0f;
            float maxX = 0f;
            float minY = 0f;
            float maxY = 0f;
            bool any = false;
            for (int i = 0; i < defs.Length; i++)
            {
                if (!InWeb(defs[i]))
                { continue; }
                float x = defs[i].web[0];
                float y = defs[i].web[1];
                if (!any || x < minX) { minX = x; }
                if (!any || x > maxX) { maxX = x; }
                if (!any || y < minY) { minY = y; }
                if (!any || y > maxY) { maxY = y; }
                any = true;
            }
            webMinX = minX;
            webMinY = minY;
            webWidth = (maxX - minX + 1f) * WebCellW;
            webHeight = (maxY - minY + 1f) * WebCellH;
            v.Width = webWidth + 2f * UiKit.Sheet.Pad;
            v.Height = webHeight;
        }

        /// <summary>The node of the first tool that is bought (-1: none): the starting tool's node follows it.</summary>
        private int webDrill = -1;
        private float webMinX;
        private float webMinY;

        private Vector2 WebCentre(float gx, float gy)
        {
            return new Vector2((gx - webMinX + 0.5f) * WebCellW, -(gy - webMinY + 0.5f) * WebCellH);
        }

        private void BuildWeb(View v)
        {
            MeasureWeb(v);
            v.Wells.Add(UiKit.MakeBodyWell(v.Root, 0f, 0f, 0f, 0f));
            webRoot = UiKit.Rect("Web", v.Root);
            UiKit.TopLeft(webRoot, 0f, 0f, webWidth, webHeight);
            RectTransform lines = UiKit.Rect("Links", webRoot);
            UiKit.Stretch(lines, 0, 0, 0, 0);
            UpgradeDef[] defs = w.Defs.Upgrades;
            int count = 0;
            int drill = -1;
            for (int i = 0; i < defs.Length; i++)
            {
                if (!InWeb(defs[i]))
                { continue; }
                if (defs[i].id == "tool.drill")
                {
                    drill = count;
                }
                count++;
            }
            // The starting tool has no upgrade: it gets a node beside the first tool that is bought, to be taken in hand again.
            bool baseTool = drill >= 0;
            webDrill = drill;
            webNodes = new WebNode[count + (baseTool ? 1 : 0)];
            int n = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                UpgradeDef d = defs[i];
                if (!InWeb(d))
                { continue; }
                WebNode node = new WebNode();
                node.Def = d;
                node.ToolId = d.id.StartsWith("tool.", StringComparison.Ordinal) ? d.id.Substring(5) : null;
                node.Title = loc.T(d.nameKey);
                node.Glyph = UiKit.Ic(UpgradeIcon(d.id));
                node.Centre = WebCentre(d.web[0], d.web[1]);
                webNodes[n++] = node;
            }
            if (baseTool)
            {
                WebNode node = new WebNode();
                node.ToolId = WebBaseTool;
                ToolDef tool = w.Defs.GetTool(WebBaseTool);
                node.Title = tool != null ? loc.T(tool.nameKey) : WebBaseTool;
                node.Glyph = UiKit.Ic(ToolIcon(WebBaseTool));
                UpgradeDef d = webNodes[drill].Def;
                node.Centre = WebCentre(d.web[0] - 1f, d.web[1]);
                webNodes[n] = node;
            }
            for (int i = 0; i < webNodes.Length; i++)
            {
                WebNode node = webNodes[i];
                node.Links = WebLinksOf(node, i == drill && baseTool ? webNodes.Length - 1 : -1);
                node.Lines = new Image[node.Links.Length];
                for (int k = 0; k < node.Links.Length; k++)
                {
                    node.Lines[k] = MakeWebLine(lines, node.Centre, webNodes[node.Links[k]].Centre);
                }
            }
            for (int i = 0; i < webNodes.Length; i++)
            {
                MakeWebNode(webNodes[i]);
            }
        }

        /// <summary>The nodes this one hangs from: "from" when the data names them, else "requires"; extra: one more (the starting tool for the first bought one).</summary>
        private int[] WebLinksOf(WebNode node, int extra)
        {
            UpgradeDef d = node.Def;
            int count = extra >= 0 ? 1 : 0;
            if (d != null)
            {
                if (d.from != null && d.from.Length > 0)
                {
                    for (int i = 0; i < d.from.Length; i++)
                    {
                        count += WebIndexOfDef(d.from[i]) >= 0 ? 1 : 0;
                    }
                }
                else if (!string.IsNullOrEmpty(d.requires) && WebIndexOfDef(d.requires) >= 0)
                {
                    count++;
                }
            }
            int[] links = new int[count];
            int at = 0;
            if (extra >= 0)
            {
                links[at++] = extra;
            }
            if (d != null)
            {
                if (d.from != null && d.from.Length > 0)
                {
                    for (int i = 0; i < d.from.Length; i++)
                    {
                        int k = WebIndexOfDef(d.from[i]);
                        if (k >= 0)
                        {
                            links[at++] = k;
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(d.requires) && WebIndexOfDef(d.requires) >= 0)
                {
                    links[at++] = WebIndexOfDef(d.requires);
                }
            }
            return links;
        }

        private int WebIndexOfDef(string id)
        {
            for (int i = 0; i < webNodes.Length; i++)
            {
                if (webNodes[i] != null && webNodes[i].Def != null && webNodes[i].Def.id == id)
                { return i; }
            }
            return -1;
        }

        private static Image MakeWebLine(RectTransform parent, Vector2 a, Vector2 b)
        {
            Image line = UiKit.Flat("Link", parent, Theme.RowDivider);
            line.raycastTarget = false;
            Vector2 d = b - a;
            UiKit.Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), (a + b) * 0.5f, new Vector2(d.magnitude, 2f));
            line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            return line;
        }

        /// <summary>A node, 118 x 82: glyph 24, name 13 bold, one line under it (price, depth to reach, or done); its level in the corner.</summary>
        private void MakeWebNode(WebNode node)
        {
            node.Button = UiKit.Blank(webRoot, ButtonKind.Secondary, () => OnWebNode(node));
            RectTransform rt = node.Button.Rt;
            UiKit.Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), node.Centre, new Vector2(WebNodeW, WebNodeH));
            node.Icon = UiKit.Icon(rt, node.Glyph, Theme.IconRail, Theme.Bone);
            UiKit.Place(node.Icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(Theme.IconRail, Theme.IconRail));
            node.Name = UiKit.Lift(UiKit.Bold(rt, node.Title, Theme.F13, Theme.Bone, TextAnchor.MiddleCenter));
            node.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(node.Name.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(-4f, 18f));
            node.Status = UiKit.Lift(UiKit.Line(rt, "", Theme.F13, Theme.Mid, TextAnchor.MiddleCenter));
            node.Status.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(node.Status.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(-4f, 18f));
            node.Level = UiKit.Lift(UiKit.Line(rt, "", Theme.F13, Theme.Low, TextAnchor.MiddleRight));
            node.Level.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Place(node.Level.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-6f, -4f), new Vector2(40f, 16f));
            node.Held = UiKit.Pill("Held", rt, Theme.Positive);
            node.Held.sprite = UiKit.CircleSprite;
            node.Held.type = Image.Type.Simple;
            node.Held.raycastTarget = false;
            UiKit.Place(node.Held.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(8f, 8f));
            node.Held.gameObject.SetActive(false);
            node.Tip = node.Button.Tip(node.Title, null, node.Def != null ? loc.T(node.Def.descKey) : null);
            Outside(node.Tip);
            rt.gameObject.SetActive(false);
        }

        private void OnWebNode(WebNode node)
        {
            if (node.Reveal != WebShown)
            { return; }
            if (node.ToolId != null && w.IsToolOwned(node.ToolId))
            {
                if (w.EquipPlayerTool(node.ToolId))
                {
                    RefreshWeb();
                }
                return;
            }
            if (node.Def == null || !w.Upgrades.TryBuy(node.Def.id))
            {
                // Nothing was bought (not enough money, or locked): the node says no.
                MineAudio.Cue("reject");
                UiMotion.Shake(node.Button.Rt, 3f, 0.18f);
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            RefreshWeb();
            RectTransform rt = node.Button.Rt;
            rt.localScale = new Vector3(1.14f, 1.14f, 1f);
            UiMotion.Scale(rt, 1f, 0.28f, Ease.OutBack);
        }

        /// <summary>Opens the web and nods at one node: where a locked button of the HUD or of a sheet leads.</summary>
        public void FocusWebNode(string id)
        {
            Show(PanelId.Skills);
            if (open != PanelId.Skills || webNodes == null)
            { return; }
            int i = WebIndexOf(id);
            if (i < 0 || webNodes[i].Reveal == WebHidden)
            { return; }
            RectTransform rt = webNodes[i].Button.Rt;
            rt.localScale = new Vector3(1.2f, 1.2f, 1f);
            UiMotion.Scale(rt, 1f, 0.5f, Ease.OutBack, 0.15f);
        }

        /// <summary>For probes and shots: the node of an upgrade while the web is open and the node is there.</summary>
        public RectTransform WebNodeRect(string id)
        {
            if (open != PanelId.Skills || webNodes == null)
            { return null; }
            int i = WebIndexOf(id);
            return i >= 0 && webNodes[i].Reveal != WebHidden ? webNodes[i].Button.Rt : null;
        }

        private void RefreshWeb()
        {
            if (webNodes == null)
            { return; }
            for (int i = 0; i < webNodes.Length; i++)
            {
                WebNode node = webNodes[i];
                node.Owned = node.Def == null || w.Upgrades.Level(node.Def.id) > 0;
            }
            for (int i = 0; i < webNodes.Length; i++)
            {
                WebNode node = webNodes[i];
                int reveal = node.Owned || node.Links.Length == 0 ? WebShown : WebHidden;
                if (node.Def == null)
                {
                    // The starting tool stands beside the first tool that is bought, once that one is on show.
                    reveal = webDrill >= 0 && webNodes[webDrill].Reveal == WebShown ? WebShown : WebHidden;
                }
                for (int k = 0; k < node.Links.Length && reveal != WebShown; k++)
                {
                    WebNode from = webNodes[node.Links[k]];
                    if (from.Def == null)
                    { continue; }
                    if (from.Owned)
                    {
                        reveal = WebShown;
                    }
                    else if (WebOpened(from))
                    {
                        reveal = WebHinted;
                    }
                }
                ShowWebNode(node, reveal);
            }
        }

        /// <summary>The node is owned, a root, or hangs from an owned node: it is on show (what hangs from it stands as a lock).</summary>
        private bool WebOpened(WebNode node)
        {
            if (node.Owned || node.Links.Length == 0)
            { return true; }
            for (int k = 0; k < node.Links.Length; k++)
            {
                // The starting tool is always owned and opens nothing.
                if (webNodes[node.Links[k]].Def != null && webNodes[node.Links[k]].Owned)
                { return true; }
            }
            return false;
        }

        private void ShowWebNode(WebNode node, int reveal)
        {
            bool held = node.ToolId != null && node.ToolId == w.PlayerToolId;
            int state = UpgradeRowView.Done;
            int level = 0;
            long cost = 0;
            UpgradeRowView view = default(UpgradeRowView);
            if (node.Def != null && reveal == WebShown)
            {
                view = UpgradeRowLogic.Read(w, node.Def);
                state = view.State;
                level = view.Level;
                cost = view.Cost;
            }
            long key = ((long)reveal << 60) ^ ((long)state << 56) ^ ((long)level << 48) ^ (held ? 1L << 47 : 0L) ^ ((long)view.Version << 40) ^ (cost & 0xFFFFFFFFFFL);
            if (key == node.Key)
            { return; }
            bool came = reveal == WebShown && node.Reveal >= 0 && node.Reveal != WebShown;
            node.Key = key;
            node.Reveal = reveal;
            webWrites++;
            RectTransform rt = node.Button.Rt;
            rt.gameObject.SetActive(reveal != WebHidden);
            for (int k = 0; k < node.Lines.Length; k++)
            {
                node.Lines[k].gameObject.SetActive(webNodes[node.Links[k]].Def == null ? reveal == WebShown : reveal != WebHidden);
                node.Lines[k].color = node.Owned && webNodes[node.Links[k]].Owned ? Theme.Low : Theme.RowDivider;
            }
            if (reveal == WebHidden)
            { return; }
            bool ready = reveal == WebShown && (state == UpgradeRowView.Affordable ||
                (node.ToolId != null && w.IsToolOwned(node.ToolId)));
            node.Button.SetInteractable(ready);
            node.Level.color = ready ? UiKit.ActionDetail : UiKit.MutedInk;
            if (reveal == WebHinted)
            {
                // Not reached yet: a lock where the glyph would be, no name and no price.
                node.Icon.sprite = UiKit.Ic("lock", Theme.IconSmall);
                node.Icon.color = UiKit.MutedIcon;
                node.Name.text = "";
                node.Status.text = "";
                node.Level.text = "";
                node.Held.gameObject.SetActive(false);
                node.Tip.Title = "?";
                node.Tip.Desc = null;
                node.Tip.SetStatus(null, null, Theme.Mid);
                return;
            }
            node.Icon.sprite = node.Glyph;
            node.Icon.color = ready ? Color.white : UiKit.MutedIcon;
            node.Name.text = node.Title;
            node.Name.color = ready ? UiKit.ActionInk : UiKit.MutedInk;
            node.Held.gameObject.SetActive(held);
            node.Tip.Title = node.Title;
            node.Tip.Desc = node.Def != null ? loc.T(node.Def.descKey) : null;
            UpgradeDef d = node.Def;
            bool unlock = d == null || d.unit == "unlock";
            node.Level.text = unlock ? "" : UpgradeRowLogic.LevelChip(w.Upgrades, d);
            string change = null;
            if (d != null && !unlock && !(UpgradeRowLogic.IsPowerRow(d) && w.HardRock != null))
            {
                string now = FormatValue(d, w.Upgrades.Value(d.id));
                change = state == UpgradeRowView.Done ? now : now + "  →  " + FormatValue(d, w.Upgrades.NextValue(d));
            }
            else if (d != null && UpgradeRowLogic.IsPowerRow(d) && w.HardRock != null)
            {
                change = PowerLine(view);
            }
            switch (state)
            {
                case UpgradeRowView.Affordable:
                    node.Status.text = Price(cost);
                    node.Status.color = UiKit.ActionGain;
                    node.Tip.SetStatus(null, change, Theme.Positive);
                    break;
                case UpgradeRowView.Short:
                    node.Status.text = Price(cost);
                    node.Status.color = UiKit.MutedInk;
                    node.Tip.SetStatus(null, change, Theme.Mid);
                    break;
                case UpgradeRowView.DepthLocked:
                    // Locked behind depth: a lock for the glyph and how deep the mine must be.
                    node.Icon.sprite = UiKit.Ic("lock", Theme.IconSmall);
                    node.Status.text = UiFmt.Length(view.NeedDepthMeters);
                    node.Status.color = UiKit.MutedInk;
                    node.Tip.SetLocked(loc.F("up.tier_lock", UiFmt.Length(view.NeedDepthMeters)));
                    break;
                case UpgradeRowView.Requires:
                {
                    UpgradeDef req = string.IsNullOrEmpty(d.requires) ? null : w.Defs.GetUpgrade(d.requires);
                    string name = req != null ? loc.T(req.nameKey) : "";
                    node.Status.text = "";
                    node.Tip.SetLocked(loc.F("up.after", name));
                    break;
                }
                case UpgradeRowView.Done:
                    node.Status.text = "";
                    node.Tip.SetStatus(null, change, Theme.Mid);
                    break;
                default:
                    node.Status.text = "–";
                    node.Status.color = UiKit.MutedInk;
                    node.Tip.SetStatus(null, change, Theme.Mid);
                    break;
            }
            if (came && !DeviceSettings.ReduceMotion)
            {
                // A node that just opened swells into place: the purchase is seen in what it set free.
                rt.localScale = new Vector3(0.7f, 0.7f, 1f);
                UiMotion.Scale(rt, 1f, 0.3f, Ease.OutBack, 0.08f);
            }
        }
    }
}
