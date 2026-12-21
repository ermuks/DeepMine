using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const int RowPitch = 139;
        private const float ScrollHeight = 584;
        private static readonly Color NoteInk = MineArt.Paint(0x372632);
        private static readonly Color NoteBrick = MineArt.Paint(0x91382f);
        private static readonly Color NoteTeal = MineArt.Paint(0x135c53);
        private static readonly Color NoteMuted = MineArt.Paint(0x655442);
        private static readonly Color NoteStock = MineArt.Paint(0xfff4c3);
        private static readonly PlayerSkill[][] GearSkills =
        {
            new[] {PlayerSkill.Range, PlayerSkill.Efficiency, PlayerSkill.MiningSpeed},
            new[] {PlayerSkill.MoveSpeed, PlayerSkill.ClimbSpeed, PlayerSkill.Carry},
            new[] {PlayerSkill.Capacity, PlayerSkill.Stamina, PlayerSkill.Dynamite}
        };

        private sealed class GearTab
        {
            internal RectTransform Root, Expanded;
            internal Text Name, Count;
            internal Image Picture;
            internal TrainingPaper Paper;
            internal readonly Text[] Lines = new Text[3];
        }

        private sealed class NoteEntry
        {
            internal PlayerNode Node;
            internal RectTransform Root;
            internal Image Fill, Mark, CheckWell, Icon;
            internal Text Name;
            internal readonly List<Image> Links = new List<Image>(3);
        }

        private RectTransform notebookRoot, notebookCanvas, noteContent, noteViewport, noteClose, noteChoice;
        private CanvasGroup noteOpen;
        private ScrollRect noteScroll;
        private readonly List<NoteEntry> noteEntries = new List<NoteEntry>(30);
        private readonly GearTab[] gearTabs = new GearTab[3];
        private Text notebookCash, noteTitle, noteEffect, noteDescription, notePassive, noteState, noteRank, noteRow, noteSection;
        private Image noteRowFill;
        private UiKit.UiButton noteBuy, noteJump, noteNext;
        private RectTransform noteReceipt;
        private Image noteGlyph;
        private TrainingPaper tail;
        private int notePage = -1;
        private PlayerNode chosen;
        private float tabTime, unfoldTime, scrollStart, scrollGoal, scrollTime;
        private Vector2 noteCanvasSize;
        private long noteQuote;

        public RectTransform ManagementRect { get; private set; }
        public RectTransform TrainingPageRect(PlayerPage page) => notebookRoot == null ? null : gearTabs[(int)page].Root;
        public RectTransform TrainingBuyRect => chosen == null ? null : noteBuy.Rt;
        public RectTransform TrainingNodeRect(PlayerNode n) =>
            n != null && chosen != null && n.Page == chosen.Page ? noteEntries[n.Index].Root : null;

        private string ManagementTitle() => ColonyText("사무소 운영", "Office management", "事務所経営");

        private string GearTitle(int page) => page == 0 ? ColonyText("곡괭이", "Pickaxe", "つるはし") :
            page == 1 ? ColonyText("신발", "Boots", "靴") : ColonyText("배낭", "Backpack", "リュック");

        private string TrainingName(PlayerSkill skill) => skill switch
        {
            PlayerSkill.Range => ColonyText("채굴 범위", "Reach", "採掘範囲"),
            PlayerSkill.Efficiency => ColonyText("경암 채굴", "Hard rock", "硬岩採掘"),
            PlayerSkill.MiningSpeed => ColonyText("채굴 속도", "Swing speed", "採掘速度"),
            PlayerSkill.MoveSpeed => ColonyText("이동 속도", "Walking speed", "移動速度"),
            PlayerSkill.ClimbSpeed => ColonyText("기어오르기", "Climbing speed", "登る速さ"),
            PlayerSkill.Carry => ColonyText("운반 속도", "Haul speed", "運搬速度"),
            PlayerSkill.Stamina => ColonyText("채굴 위력", "Dig power", "採掘力"),
            PlayerSkill.Capacity => ColonyText("배낭 용량·탐사등", "Pack + lantern", "容量・探知灯"),
            _ => ColonyText("다이너마이트", "Dynamite", "ダイナマイト")
        };

        private string AttachmentPreview(PlayerNode node)
        {
            int last = node.Level - 1, rank = node.Level;
            string Change(int before, int after, string unit, bool bonus = false)
            {
                string Value(int n)
                {
                    if (!bonus && n == 0) return "—";
                    return (bonus && n > 0 ? "+" : "") + n + unit;
                }
                return before == after ? Value(before) : Value(before) + " → " + Value(after);
            }
            if (node.Skill == PlayerSkill.Range)
                return ColonyText("쐐기날  ·  직접 연쇄 채굴 시 양옆도 파냅니다",
                    "Wedge  ·  Your chain hits cut both sides", "くさび  ·  手掘りの連鎖で両側も掘削")
                    + "\n" + ColonyText("추가 굴착 지름  ", "Side cut diameter  ", "追加掘削の直径  ")
                    + Change(w.WedgeDiameter(last), w.WedgeDiameter(rank), " cm");
            if (node.Skill == PlayerSkill.Capacity)
                return ColonyText("단서 탐지 반경 보너스  ", "Clue range bonus  ", "手がかりの探知距離ボーナス  ")
                    + Change(w.ScanBoost(last), w.ScanBoost(rank), "%", true)
                    + "\n" + ColonyText("도감 예측 거리  ", "Relic forecast  ", "図鑑の予測距離  ")
                    + Change(w.SignalBoost(last), w.SignalBoost(rank), " m", true);
            return "";
        }

        private string TrainingDescription(PlayerNode node) => node.Skill switch
        {
            PlayerSkill.Range => ColonyText("한 번에 파는 지름", "Dig diameter", "一度に掘れる直径"),
            PlayerSkill.Efficiency => ColonyText("경암 채굴 추가 시간", "Extra time on hard rock", "硬岩の追加時間"),
            PlayerSkill.MiningSpeed => ColonyText("위력과 지층 보정 전 기본 채굴 속도", "Base swings per second", "毎秒の基本採掘回数"),
            PlayerSkill.MoveSpeed => ColonyText("평지 보행", "On level ground", "平地歩行"),
            PlayerSkill.ClimbSpeed => ColonyText("벽 오르기", "Climbing walls", "壁登り"),
            PlayerSkill.Carry => ColonyText("광물 운반 중 가속", "Bonus carrying ore", "鉱石運搬時の加速"),
            PlayerSkill.Stamina => ColonyText("채굴 가속 · 경암에 특히 효과적", "Faster digging, especially on hard rock", "硬い岩ほど採掘が速くなります"),
            PlayerSkill.Capacity => ColonyText("운반 무게 증가  ·  현장 합류 시 내 주변 자동 탐지",
                "Carry more  ·  Auto-scan around you when you join", "運搬量アップ  ·  現場合流時に自分の周囲を自動探知"),
            _ => ColonyText("직접 채굴 24회마다 60초간 자동 투척", "24 manual hits charge 60s of auto mining", "手掘り24回で60秒間自動投下")
        };

        private static Sprite TrainingGlyph(PlayerSkill skill) => UiKit.Ic(skill == PlayerSkill.Efficiency ? "pickaxe" :
            skill == PlayerSkill.Stamina ? "dig_power" :
            skill == PlayerSkill.ClimbSpeed ? "upgrade" : SkillGlyph(PlayerTraining.Id(skill)));

        private static RectTransform PaperBox(Transform parent, string name, float x, float y, float width, float height)
        {
            var rt = UiKit.Rect(name, parent);
            UiKit.TopLeft(rt, x, y, width, height);
            return rt;
        }

        private static Image NoteFill(Transform parent, Color color, float x, float y, float width, float height)
        {
            var image = UiKit.Flat("Ink", parent, color);
            image.raycastTarget = false;
            UiKit.TopLeft(image.rectTransform,x,y,width,height);
            return image;
        }

        private static Text NoteText(Transform parent, string text, int size, Color ink, float x, float y,
            float width, float height, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var label = UiKit.Line(parent, text, size, ink, anchor);
            label.raycastTarget = false;
            UiKit.TopLeft(label.rectTransform,x,y,width,height);
            return label;
        }

        private static void NoteButton(RectTransform rt, UnityEngine.Events.UnityAction action, Color highlight)
        {
            var target = rt.gameObject.AddComponent<Image>();
            target.color = Color.clear;
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(action);
            var hover = b.gameObject.AddComponent<NotebookHover>();
            hover.Rim = UiKit.EdgeFrame(rt);
            hover.Rim.color = highlight;
            hover.Rim.raycastTarget = false;
            hover.Rim.enabled = false;
        }

        private string EquipmentTitle() => ColonyText("내 장비 강화", "My equipment", "自分の装備強化");

        private void OpenNotebook()
        {
            if (SkillWebOpen || !StageHubOpen || stageBusy) return;
            hud.Panels.Close();
            MineAudio.Cue("skills");
            notebookRoot = OfficeLayer("Training notebook", layer);
            UiKit.OwnCanvas(notebookRoot, true);
            var background = TrainingPaper.Draw(notebookRoot, TrainingPaper.Style.Leather);
            background.raycastTarget = true;
            var header = StageHeader(notebookRoot, EquipmentTitle(),
                out notebookCash);
            var management = UiKit.Button(header, UiKit.Ic("coin"), ManagementTitle(), Theme.F18,
                ButtonKind.Secondary, OpenSkillWeb);
            ManagementRect = management.Rt;
            if(w.StageNumber>=6 && !w.SignOwned)
                management.Tip(ManagementTitle(),null,ColonyText("이곳에서 진입 금지 팻말도 살 수 있어요.",
                    "Buy a crew exclusion sign here.","ここで立入禁止の看板も購入できます。"));
            MineArt.ShiftButton(management);
            UiKit.Place(ManagementRect,Vector2.one,Vector2.one,Vector2.one,new Vector2(-76,-11),new Vector2(276,48));
            var closeNote = WindowClose(header, background, 48, () => StageBack(), "Esc");
            MineArt.ShiftButton(closeNote);
            noteClose = closeNote.Rt;
            UiKit.Place(noteClose,Vector2.one,Vector2.one,Vector2.one,new Vector2(-14,-11),new Vector2(48,48));
            notebookCanvas = UiKit.Rect("Notebook spread", notebookRoot);
            UiKit.Center(notebookCanvas,0,-46,1520,860);
            noteCanvasSize = Vector2.zero;
            notePage = -1;
            tabTime = 0;
            chosen = null;
            // The sheet unfolds behind the moving tabs, never across their labels.
            var spread = OfficeLayer("Open pages", notebookCanvas);
            for (int i=0; i<3; ++i) MakeGearTab(i);
            noteOpen = spread.gameObject.AddComponent<CanvasGroup>();
            BuildTrainingPage(spread);
            BuildNotebookCard(spread);
            noteOpen.gameObject.SetActive(false);
            RefreshNotebook();
            TickNotebook(0);
        }

        private void CloseNotebook()
        {
            if (notebookRoot == null) return;
            notebookRoot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(notebookRoot.gameObject);
            notebookRoot = null;
            notePage = -1;
            ManagementRect = null;
            chosen = null;
            noteEntries.Clear();
            Array.Clear(gearTabs, 0, gearTabs.Length);
            RefreshHubUnlock();
        }

        private void MakeGearTab(int page)
        {
            var tab = gearTabs[page] = new GearTab();
            var root = tab.Root = UiKit.Rect("Gear " + (PlayerPage)page, notebookCanvas);
            tab.Paper = TrainingPaper.Draw(root, TrainingPaper.Style.Tab);
            string glyphName = (PlayerPage)page == PlayerPage.Pickaxe ? "pickaxe" :
                (PlayerPage)page == PlayerPage.Boots ? "boot" : "backpack";
            tab.Picture = UiKit.Icon(root, UiKit.Ic(glyphName), 64, Color.white);
            tab.Picture.name = "Equipment";
            tab.Name = NoteText(root,GearTitle(page),Theme.F32,UiKit.ActionInk,0,0,0,0);
            tab.Count = NoteText(root,"",Theme.F18,UiKit.ActionInk,0,0,0,0);
            tab.Expanded = OfficeLayer("Rank summary",root);
            UiKit.TopLeft(UiKit.Icon(tab.Expanded,UiKit.Ic("chevron_right"),32,UiKit.ActionInk).rectTransform,296,202,32,32);
            NoteButton(root, () => SelectGear(page), Color.white);
            // Before trying this piece of equipment, compare the actual first
            // improvements side by side instead of listing nine future ranks.
            var first = PlayerTraining.Nodes((PlayerPage)page)[0];
            if (!w.TrainingOwned(first))
            {
                NoteText(tab.Expanded,TrainingName(first.Skill),Theme.F18,NoteInk,36,256,300,46);
                NoteText(tab.Expanded,w.TrainingEffect(first),Theme.F24,NoteTeal,36,302,300,46);
                var firstCost = w.TrainingCost(first);
                bool canBuy = w.Wallet.CanAfford(firstCost);
                string price = canBuy ? UiFmt.Money(firstCost) :
                    PriceShortfall(firstCost);
                NoteText(tab.Expanded,price,Theme.F18,canBuy ? NoteInk : NoteBrick,36,348,300,46);
                return;
            }
            for(int i=0; i<3; i++)
            {
                var stat = GearSkills[page][i];
                var glyph = UiKit.Icon(tab.Expanded,TrainingGlyph(stat),30,Color.white);
                UiKit.TopLeft(glyph.rectTransform,48,265+i*46,30,30);
                string title = stat == PlayerSkill.Range ? ColonyText("채굴 범위·쐐기날","Reach + wedge","採掘範囲・くさび")
                    : TrainingName(stat);
                NoteText(tab.Expanded,title,Theme.F18,NoteInk,88,256+i*46,178,46,TextAnchor.MiddleLeft);
                tab.Lines[i] = NoteText(tab.Expanded,"",Theme.F18,NoteTeal,262,256+i*46,80,46,TextAnchor.MiddleRight);
            }
        }

        private void PlaceGearTabs(float k)
        {
            // Use whole screen pixels per atlas dot at both ends of the animation.
            // Interpolate the two sizes continuously while the cards fold.
            float unit = gearTabs[0].Picture.sprite.rect.width / (hud.UiScale * notebookCanvas.localScale.x);
            float IconSize(float size, float space) =>
                Mathf.Max(1,Mathf.Min(Mathf.Round(size/unit),Mathf.Floor(space/unit))) * unit;
            float d = Mathf.Lerp(IconSize(160,168),IconSize(64,74),k);
            for(int i=0; i<3; i++)
            {
                var tab = gearTabs[i];
                float height = Mathf.Lerp(416,94,k);
                float x = 760 + (i-1)*Mathf.Lerp(422,381,k);
                float y = Mathf.Lerp(420,56,k);
                UiKit.TopLeft(tab.Root,x-180,y-height*.5f,360,height);
                UiKit.TopLeft(tab.Picture.rectTransform,Mathf.Lerp(180,53,k)-d/2,Mathf.Lerp(99,44,k)-d/2,d,d);
                UiKit.TopLeft(tab.Name.rectTransform,Mathf.Lerp(28,87,k),Mathf.Lerp(183,14,k),Mathf.Lerp(304,160,k),46);
                UiKit.TopLeft(tab.Count.rectTransform,Mathf.Lerp(28,243,k),Mathf.Lerp(216,20,k),Mathf.Lerp(304,96,k),36);
                tab.Expanded.gameObject.SetActive(k < .05f);
            }
        }
        private void BuildTrainingPage(RectTransform spread)
        {
            var paper = PaperBox(spread,"Ruled paper",84,123,660,709);
            TrainingPaper.Draw(paper,TrainingPaper.Style.Page).raycastTarget = true;
            noteSection = NoteText(paper,"",Theme.F18,NoteInk,91,13,142,46,TextAnchor.MiddleLeft);
            var track=NoteFill(paper,MineArt.Paint(0xd4bc89),242,30,266,12);
            noteRowFill=NoteFill(track.transform,NoteTeal,0,0,0,12);
            noteRow = NoteText(paper,"",Theme.F18,NoteTeal,520,13,102,46,TextAnchor.MiddleRight);
            NoteFill(paper,NoteBrick,81,60,541,2);
            noteViewport = PaperBox(paper,"Tree viewport",75,65,570,ScrollHeight);
            var surface = noteViewport.gameObject.AddComponent<Image>();
            surface.color = Color.clear;
            noteViewport.gameObject.AddComponent<RectMask2D>();
            noteScroll = noteViewport.gameObject.AddComponent<ScrollRect>();
            noteScroll.viewport = noteViewport;
            noteScroll.movementType = ScrollRect.MovementType.Clamped;
            noteScroll.vertical = true;
            noteScroll.horizontal = false;
            noteScroll.scrollSensitivity = 56;
            noteScroll.inertia = false;
            // The gutter shows how much of the tree is below the fold and
            // doubles as a drag target. Wheel and page dragging still work.
            var hit=UiKit.Flat("Training scrollbar",noteViewport,Color.clear);
            hit.raycastTarget=true;
            UiKit.TopLeft(hit.rectTransform,534,8,34,ScrollHeight-16);
            var rail=NoteFill(hit.transform,MineArt.Paint(0xd4bc89),12,0,10,ScrollHeight-16);
            var thumb=UiKit.Flat("Training thumb",rail.transform,NoteTeal);
            thumb.raycastTarget=false;
            UiKit.Stretch(thumb.rectTransform,0,0,0,0);
            var bar=hit.gameObject.AddComponent<Scrollbar>();
            bar.transition=Selectable.Transition.None;
            bar.navigation=new Navigation { mode=Navigation.Mode.None };
            bar.direction=Scrollbar.Direction.BottomToTop;
            bar.handleRect=thumb.rectTransform;
            bar.targetGraphic=thumb;
            noteScroll.verticalScrollbar=bar;
            noteScroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            noteNext = UiKit.Button(paper,UiKit.Ic("chevron_right"),ColonyText("다음 강화 보기", "View next", "次の強化を見る"),
                Theme.F18,ButtonKind.Secondary,() => SelectTraining(NextNode(), true));
            noteNext.Rt.name = "View next upgrade";
            UiKit.TopLeft(noteNext.Rt,224,649,272,48);
            MineArt.ShiftButton(noteNext);
        }

        private void BuildNotebookCard(RectTransform spread)
        {
            var card = PaperBox(spread,"Training card",827,181,582,435);
            TrainingPaper.Draw(card,TrainingPaper.Style.Note).raycastTarget = true;
            tail = TrainingPaper.Draw(card, TrainingPaper.Style.Pointer);
            tail.raycastTarget = true;
            UiKit.TopLeft(tail.rectTransform,-80,0,86,435);
            noteGlyph = UiKit.Icon(card,UiKit.Ic("pickaxe"),62,Color.white);
            UiKit.TopLeft(noteGlyph.rectTransform,36,33,62,62);
            noteTitle = NoteText(card,"",Theme.F32,NoteInk,115,25,360,60,TextAnchor.MiddleLeft);
            noteRank = NoteText(card,"",Theme.F18,NoteBrick,409,28,136,56,TextAnchor.MiddleRight);
            NoteFill(card,NoteInk,34,110,512,3);
            noteDescription = NoteText(card,"",Theme.F18,NoteInk,20,132,542,36);
            noteDescription.name = "Training description";
            noteEffect = NoteText(card,"",Theme.F24,NoteTeal,20,174,542,53);
            noteEffect.name = "Training effect";
            notePassive = NoteText(card,"",Theme.F18,NoteTeal,20,195,542,62);
            notePassive.name = "Training attachment";
            noteState = NoteText(card,"",Theme.F18,NoteBrick,25,259,532,48);
            noteState.name = "Training quote";
            noteBuy = UiKit.Button(card,UiKit.Ic("upgrade"),"",Theme.F24,ButtonKind.PaperAction,PurchaseTraining);
            noteBuy.Rt.name = "Training purchase";
            MineArt.ShiftButton(noteBuy);
            UiKit.TopLeft(noteBuy.Rt,40,321,502,74);
            noteReceipt = UiKit.Rect("Upgrade applied",card);
            UiKit.TopLeft(noteReceipt,40,321,502,74);
            var check = UiKit.Icon(noteReceipt,UiKit.Ic("check"),24,NoteTeal);
            check.raycastTarget = false;
            UiKit.Center(check.rectTransform,-85,0,24,24);
            NoteText(noteReceipt,ColonyText("강화 완료","Upgraded","強化済み"),Theme.F24,NoteTeal,24,0,478,74);
            noteJump = UiKit.Button(card,UiKit.Ic("chevron_right"),"",Theme.F18,ButtonKind.PaperAction,
                () => SelectTraining(w.TrainingMissing(chosen),true));
            UiKit.TopLeft(noteJump.Rt,40,321,502,74);
            MineArt.ShiftButton(noteJump);
        }

        private void SelectGear(int index)
        {
            if (notePage == index) { SelectTraining(NextNode(),true); return; }
            bool opening = notePage < 0;
            notePage = index;
            if (opening) tabTime = 0;
            unfoldTime = opening ? -.20f : 0;
            noteOpen.gameObject.SetActive(true);
            noteOpen.alpha = 0;
            // Keep visible paper in front of the dismissible leather while unfolding.
            noteOpen.interactable = false;
            if (noteContent != null)
            {
                noteContent.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(noteContent.gameObject);
            }
            noteEntries.Clear();
            var nodes = PlayerTraining.Nodes((PlayerPage)index);
            noteContent = PaperBox(noteViewport,"Training tree",0,0,570,(nodes[nodes.Length-1].Row+1)*RowPitch);
            noteScroll.content = noteContent;
            var links = OfficeLayer("Prerequisites", noteContent);
            foreach (var node in nodes)
            {
                var entry = new NoteEntry { Node = node };
                noteEntries.Add(entry);
                float x = 285 + 140*node.Column, y = 12 + RowPitch*node.Row;
                if (node.Row > 0)
                {
                    // Draw a split or a merge between successive rows. The two
                    // purchased halves of a fork have separate ink colours.
                    int prior = nodes[node.Index-1].Row == node.Row ? node.Index-2 : node.Index-1;
                    if (nodes[prior].Column == 0)
                    {
                        entry.Links.Add(NoteFill(links,NoteInk,283,y-36,4,19));
                        entry.Links.Add(NoteFill(links,NoteInk,Mathf.Min(285,x)-2,y-20,Mathf.Abs(285-x)+4,4));
                        entry.Links.Add(NoteFill(links,NoteInk,x-2,y-20,4,22));
                    }
                    else
                    {
                        foreach(int side in new[]{-1,1})
                        {
                            var parent = noteEntries[side < 0 ? prior-1 : prior];
                            parent.Links.Add(NoteFill(links,NoteInk,283+140*side,y-36,4,19));
                            parent.Links.Add(NoteFill(links,NoteInk,side<0 ? 143 : 283,y-20,144,4));
                        }
                        entry.Links.Add(NoteFill(links,NoteInk,283,y-20,4,22));
                    }
                }
                var rt = entry.Root = PaperBox(noteContent,"Rank " + node.Skill + " " + node.Level,x-104,y,208,105);
                entry.Fill = NoteFill(rt,Color.white,66,0,76,76);
                entry.Fill.type = Image.Type.Sliced;
                entry.Fill.pixelsPerUnitMultiplier = .25f;
                entry.Icon = UiKit.Icon(rt,TrainingGlyph(node.Skill),46,Color.white);
                UiKit.TopLeft(entry.Icon.rectTransform,81,15,46,46);
                entry.CheckWell = NoteFill(rt,NoteInk,119,49,32,32);
                entry.Mark = UiKit.Icon(rt,UiKit.Ic("lock"),24,Color.white);
                UiKit.TopLeft(entry.Mark.rectTransform,123,53,24,24);
                var tag = NoteFill(rt,NoteStock,6,81,196,24);
                tag.color = new Color32(255,244,195,230);
                entry.Name = NoteText(rt,TrainingName(node.Skill)+"  "+node.Level,Theme.F18,NoteInk,0,79,208,28);
                NoteButton(rt,() => SelectTraining(node,false),NoteTeal);
            }
            var pointer = NoteFill(noteContent,NoteInk,30,21,30,30);
            pointer.sprite = UiKit.Ic("chevron_right");
            pointer.preserveAspect = true;
            noteChoice = pointer.rectTransform;
            scrollTime = 1;
            chosen = NextNode();
            JumpToRow(chosen.Row, false);
            RefreshNotebook();
            TickNotebook(0);
            MineAudio.Cue("open");
        }

        private PlayerNode NextNode()
        {
            var nodes = PlayerTraining.Nodes((PlayerPage)notePage);
            foreach (var n in nodes) if (!w.TrainingOwned(n)) return n;
            return nodes[nodes.Length-1];
        }

        private void JumpToRow(int row, bool animate)
        {
            scrollStart = noteContent.anchoredPosition.y;
            scrollGoal = Mathf.Clamp(row * RowPitch - 165,0,noteContent.sizeDelta.y - ScrollHeight);
            scrollTime = animate && !DeviceSettings.ReduceMotion ? 0 : 1;
            if (scrollTime >= 1) noteContent.anchoredPosition = new Vector2(0,scrollGoal);
        }

        private void SelectTraining(PlayerNode node, bool centre)
        {
            if (node == null || node.Page != (PlayerPage)notePage) return;
            chosen = node;
            if (centre) JumpToRow(node.Row,true);
            RefreshNotebook();
        }

        private void PurchaseTraining()
        {
            if (chosen == null || notePage < 0 || skillRoot != null || stageBusy || w.TrainingOwned(chosen)) return;
            if (noteQuote != w.TrainingCost(chosen) || !w.BuyTraining(chosen))
            {
                RefreshNotebook();
                noteBuy.Shake();
                return;
            }
            MineAudio.Cue("upgrade");
            w.NoteIntervention(InterventionKind.Upgrade);
            if (host is GameBootstrap boot) boot.SaveGame(true);
            // Keep the actual change visible. The next node is still one click
            // away, but a double click must not spend the next price.
            RefreshNotebook();
        }

        private void RefreshNotebook()
        {
            if (notebookRoot == null) return;
            notebookCash.text = UiFmt.Money(w.Wallet.BalanceCents);
            for (int i=0; i<3; i++)
            {
                var tab = gearTabs[i];
                int acquired = 0;
                for (int k=0; k<3; k++)
                {
                    int rank = w.TrainingLevel(GearSkills[i][k]);
                    if (tab.Lines[k] != null) tab.Lines[k].text = rank + " / 10";
                    acquired += rank;
                }
                tab.Count.text = acquired + " / 30";
                tab.Paper.SelectTab(notePage == i);
            }
            if (chosen == null) return;
            foreach (var entry in noteEntries)
            {
                bool own = w.TrainingOwned(entry.Node);
                bool available = w.TrainingOpen(entry.Node);
                // Browsing a locked rank is allowed. The arrow follows the preview
                // while the dark locked stamp and the completed check stay in place.
                bool current = entry.Node == chosen;
                entry.Fill.sprite = MineArt.ActionFace(current, own || available);
                if (current && noteChoice.parent != entry.Root)
                    noteChoice.SetParent(entry.Root,false);
                entry.CheckWell.enabled = own;
                entry.Mark.sprite = UiKit.Ic(own ? "check" : "lock");
                entry.Mark.enabled = !available;
                entry.Icon.color = own || available ? Color.white : UiKit.MutedIcon;
                entry.Mark.color = own ? Color.white : Theme.Alpha(Color.white,.68f);
                entry.Name.color = own ? NoteTeal : available ? NoteInk : NoteMuted;
                foreach(var link in entry.Links)
                    link.color = own ? NoteTeal : available ? MineArt.Paint(0xb36a37) : MineArt.Paint(0xad997a);
            }
            bool owned = w.TrainingOwned(chosen);
            var missing = owned ? null : w.TrainingMissing(chosen);
            noteTitle.text = TrainingName(chosen.Skill);
            noteGlyph.sprite = TrainingGlyph(chosen.Skill);
            noteRank.text = chosen.Level + " / 10";
            noteDescription.text = TrainingDescription(chosen);
            noteEffect.text = w.TrainingEffect(chosen);
            notePassive.text = AttachmentPreview(chosen);
            bool attached = notePassive.text.Length > 0;
            UiKit.TopLeft(noteDescription.rectTransform,20,attached ? 117 : 132,542,36);
            UiKit.TopLeft(noteEffect.rectTransform,20,attached ? 148 : 174,542,attached ? 46 : 53);
            noteSection.text = ColonyText((chosen.Row+1)+"번째 줄","Row "+(chosen.Row+1),(chosen.Row+1)+"段目");
            int done = 0, count = 0;
            foreach(var n in noteEntries)
                if (n.Node.Row == chosen.Row) { ++count; if (w.TrainingOwned(n.Node)) ++done; }
            noteRow.text = done + " / " + count;
            UiKit.TopLeft(noteRowFill.rectTransform,0,0,Mathf.Round(266f*done/count),12);
            noteQuote = w.TrainingCost(chosen);
            // The receipt never turns into a second purchase under the same pointer.
            noteReceipt.gameObject.SetActive(owned);
            noteNext.SetKind(owned && !w.TrainingOwned(NextNode()) ? ButtonKind.PaperAction : ButtonKind.Secondary);
            noteBuy.Rt.gameObject.SetActive(!owned && missing == null);
            noteJump.Rt.gameObject.SetActive(missing != null);
            if (owned)
            {
                noteBuy.SetInteractable(false);
                noteState.text = "";
                return;
            }
            noteState.color = NoteBrick;
            if (missing != null)
            {
                int left = 0, total = 0;
                foreach (var n in noteEntries)
                    if (n.Node.Row == missing.Row) { ++total; if (!w.TrainingOwned(n.Node)) ++left; }
                noteState.text = ColonyText((missing.Row+1)+"번째 줄 완성 필요",
                    "Complete row "+(missing.Row+1)+" first", "先に"+(missing.Row+1)+"段目を完成")
                    +"   "+(total-left)+" / "+total;
                noteJump.SetText(TrainingName(missing.Skill)+" "+missing.Level);
                return;
            }
            bool affordable = w.Wallet.CanAfford(noteQuote);
            noteBuy.SetInteractable(affordable);
            noteBuy.SetIcon(UiKit.Ic(affordable ? "upgrade" : "coin"));
            noteBuy.SetText(loc.F("up.buy", UiFmt.Money(noteQuote)));
            noteState.color = affordable ? NoteTeal : NoteBrick;
            noteState.text = affordable ? ColonyText("강화 후 잔액  ","Balance after upgrade  ","強化後の残高  ") +
                    UiFmt.Money(w.Wallet.BalanceCents-noteQuote) :
                PriceShortfall(noteQuote);
        }
        private void TickNotebook(float dt)
        {
            var size = hud.LogicalSize;
            if (size != noteCanvasSize)
            {
                noteCanvasSize = size;
                float scale = Mathf.Min((size.x-32)/1520f,(size.y-100)/860f);
                notebookCanvas.localScale = new Vector3(scale,scale,1);
                PlaceGearTabs(notePage < 0 ? 0 : 1);
            }
            if (notePage < 0) return;
            if (tabTime < 1)
            {
                tabTime = DeviceSettings.ReduceMotion ? 1 : Mathf.Min(1,tabTime + dt/.39f);
                PlaceGearTabs(1-Mathf.Pow(1-tabTime,3));
            }
            if (unfoldTime < 1)
            {
                unfoldTime = DeviceSettings.ReduceMotion ? 1 : Mathf.Min(1,unfoldTime + dt/.46f);
                float u = Mathf.Clamp01(unfoldTime);
                noteOpen.alpha = Mathf.Min(1,u*3);
                noteOpen.interactable = u >= .8f;
                ((RectTransform)noteOpen.transform).anchoredPosition = new Vector2(0, -24*Mathf.Pow(1-u,2));
                foreach(var entry in noteEntries)
                {
                    float distance = Mathf.Abs(entry.Node.Row * RowPitch - scrollGoal) / RowPitch;
                    float drop = Mathf.Clamp01((u - Mathf.Min(5,distance)*.105f)/.43f);
                    entry.Root.localScale = new Vector3(1,1-Mathf.Pow(1-drop,3),1);
                }
            }
            if (scrollTime < 1)
            {
                scrollTime = Mathf.Min(1,scrollTime + dt/.26f);
                noteContent.anchoredPosition = new Vector2(0,Mathf.SmoothStep(scrollStart,scrollGoal,scrollTime));
            }
            float rowCentre = 50 + chosen.Row * RowPitch - noteContent.anchoredPosition.y;
            bool aim = rowCentre > 0 && rowCentre < ScrollHeight;
            if (tail.enabled != aim) tail.enabled = aim;
            if (aim) tail.Aim(rowCentre + 7);
        }
    }
}
