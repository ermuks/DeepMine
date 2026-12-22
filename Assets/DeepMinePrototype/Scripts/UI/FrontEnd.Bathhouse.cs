using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const int BathPageSize = 8;
        private Image bathEntrance;
        private Text bathSign;
        private long shownBathReserve;
        private UiKit.UiButton bathDoor;
        private UiKit.Bar bathFill;
        private BathView bath;
        private WorkerAgent lastBather;
        public bool BathhouseOpen => bath != null;

        private sealed class BathRow
        {
            internal UiKit.UiButton Button;
            internal WorkerAgent Worker;
            internal Image Portrait;
            internal RankStars Stars;
            internal Text Name, Number, Rank, Need;
        }

        // UiKit.Line allows horizontal overflow. Use a fixed single-line
        // budget for each cell, with a shorter translation before a smaller
        // native font. Do not drop any part of an XP amount or staff number.
        private static void BathLine(Text line, string text, string compact = null, float width = 0)
        {
            if(width<=0) width=line.rectTransform.rect.width;
            if(line.text==text && !line.resizeTextForBestFit && line.preferredWidth<=width-4) return;
            line.resizeTextForBestFit=false;
            void Size(int size)
            {
                line.fontSize=size;
                line.font=MineArt.Typeface(size);
            }
            Size(line.resizeTextMaxSize);
            line.text=text;
            if(line.preferredWidth<=width-4) return;
            if(!string.IsNullOrEmpty(compact)) line.text=compact;
            if(line.preferredWidth>width-4 && line.fontSize>Theme.F18) Size(Theme.F18);
            if(line.preferredWidth>width-4) Size(Theme.F15);
        }

        // Only the alias may be ellipsized. A full serial and the complete
        // preview remain visible, including on saves with 16 CJK characters.
        private static void BathName(Text line,string name,string prefix="",string suffix="")
        {
            line.resizeTextForBestFit=false;
            line.text=prefix+name+suffix;
            float width=line.rectTransform.rect.width-4;
            if(line.preferredWidth<=width) return;
            var parts=new StringInfo(name);
            for(int keep=parts.LengthInTextElements-1;keep>0;keep--)
            {
                line.text=prefix+parts.SubstringByTextElements(0,keep)+"…"+suffix;
                if(line.preferredWidth<=width) return;
            }
            line.text=prefix+suffix;
        }

        private sealed class BathView
        {
            internal RectTransform Root;
            internal Image Scene, Portrait, Bench, OrderRule;
            internal Text Balance, Level, Progress, Speed, Next, Depth, Funds, Reserve;
            internal Text Page, Forecast, Notice, Empty, Selected;
            internal UiKit.Bar Fill;
            internal UiKit.UiButton Upgrade, Previous, NextPage, Grade, Rank, Enter, Review, Watch;
            internal readonly BathRow[] Rows = new BathRow[BathPageSize];
            internal readonly List<WorkerAgent> Crew = new List<WorkerAgent>();
            internal WorkerAgent Target;
            internal int Index, ShownLevel, BeforeXp, BeforeStars, QuotedXp, Received, PreviousGrade;
            internal long Cost, ReserveBefore;
            internal float Poll, SoakSeconds;
            internal bool Upgraded, ToPromotion;
        }

        private string BathTitle(int level) => level switch
        {
            1 => ColonyText("나무 대야","Wooden tub","木のたらい"),
            2 => ColonyText("드럼통 욕조","Barrel bath","ドラム缶風呂"),
            3 => ColonyText("공동 목욕탕","Public baths","共同浴場"),
            4 => ColonyText("천연 온천","Hot spring","天然温泉"),
            _ => ColonyText("지하 황금 온천","Golden cavern spring","地下黄金温泉")
        };

        private float BathFraction => Mathf.Clamp01(1f - (float)(w.BathhouseSecondsLeft /
            GameWorld.BathhouseInterval(w.BathhouseLevel)));
        private int SteamFrame => DeviceSettings.ReduceMotion || host.IsPaused ? 0 :
            ((int)(Time.unscaledTime * 3f)) & 3;

        private void BuildOfficeBathhouse()
        {
            // The doorway is behind staff. Their buttons stay in front as they pass.
            var art = UiKit.Rect("Bathhouse entrance", officeRoom);
            UiKit.Place(art,Vector2.zero,Vector2.zero,Vector2.zero,
                new Vector2(464,208),new Vector2(24,44) * MineArt.OfficeDot);
            art.SetSiblingIndex(officeDetails.transform.GetSiblingIndex());
            bathEntrance=UiKit.Icon(art,MineArt.BathhouseDoor(w.BathhouseLevel,0),192,Color.white);
            UiKit.Stretch(bathEntrance.rectTransform,0,0,0,0);
            bathSign=FieldText(art,"",9,8,174,36,Theme.F24,Theme.Bone,TextAnchor.MiddleCenter);
            bathSign.name="Bathhouse sign";
            shownBathReserve=-1;
            bathFill=UiKit.MakeBar(art,Theme.Positive);
            MineArt.ShiftGauge(bathFill);
            UiKit.TopLeft(UiKit.BarRect(bathFill),26,48,140,8);
            bathDoor=UiKit.Blank(officeTargets,ButtonKind.Secondary,OpenBathhouse,false);
            bathDoor.Rt.name="Open bathhouse";
            UiKit.ClearHit(bathDoor);
            UiKit.Place(bathDoor.Rt,Vector2.zero,Vector2.zero,Vector2.zero,
                new Vector2(464,208),new Vector2(192,352));
            TickOfficeBathhouse();
        }

        private void TickOfficeBathhouse()
        {
            bathEntrance.sprite=MineArt.BathhouseDoor(w.BathhouseLevel,SteamFrame);
            bathFill.Set(BathFraction);
            // The bar is time to the next refill, not the amount already banked.
            if(shownBathReserve!=w.BathReserveXp)
            {
                shownBathReserve=w.BathReserveXp;
                string title=ColonyText("목욕탕","Baths","浴場");
                if(shownBathReserve>0)
                {
                    // The full, exact balance is always available inside.
                    string amount=shownBathReserve>=1_000_000 ? "1M+" : shownBathReserve.ToString("N0",CultureInfo.InvariantCulture);
                    title+="  "+amount+" XP";
                }
                BathLine(bathSign,title);
            }
            bathSign.color=bathDoor.Fx.Hover ? (Color)OfficeDetails.FocusInk : Theme.Bone;
        }

        private bool BathReady => BathhouseOpen && !stageBusy && !host.MenuOpen && !SystemOpen && !ConfirmOpen &&
            !ColonyMapOpen && hud.Panels.Open==PanelId.None && w.StagePhase==StagePhase.Hub;

        private void OpenBathhouse()
        {
            if(!w.ContinuousMining || stageBusy || !StageHubOpen || StagePageOpen || host.MenuOpen ||
                SystemOpen || ConfirmOpen || ColonyMapOpen || officePan.Dragging || hud.Panels.Open!=PanelId.None ||
                w.StagePhase!=StagePhase.Hub) return;
            UiTooltip.Press();
            var v=bath=new BathView();
            v.Root=OfficeLayer("Bathhouse",layer);
            UiKit.OwnCanvas(v.Root,true);
            var shade = UiKit.WindowShade("Bathhouse shade", v.Root);
            var card=UiKit.Rect("Bathhouse panel",v.Root);
            UiKit.Center(card,0,0,1512,816);
            MineArt.WindowPlate(card, 79).raycastTarget=true;
            UiKit.TopLeft(UiKit.Icon(card,MineArt.BathhouseIcon(),56,Color.white).rectTransform,26,14,56,56);
            FieldText(card,ColonyText("광산 목욕탕","Mine baths","鉱山浴場"),96,14,444,54,Theme.F32,Theme.Amber);
            v.Reserve=FieldText(card,"",556,14,554,54,Theme.F24,Theme.Positive,TextAnchor.MiddleCenter);
            v.Reserve.name="Bath reserve";
            v.Balance=FieldText(card,"",1120,14,284,52,Theme.F24,Theme.Amber,TextAnchor.MiddleRight);
            var close = WindowClose(card, shade, 50, () => StageBack(), "Esc");
            close.Rt.name="Bath close";
            MineArt.ShiftButton(close);
            UiKit.TopLeft(close.Rt,1434,16,50,50);
            BuildBathSpring(v,card);
            BuildBathRoster(v,card);
            BuildBathOrder(v,card);
            if(lastBather!=null && w.Crew.Get(lastBather.Id)==lastBather && !lastBather.Dismissing && !lastBather.Dismissed)
            {
                CollectBathers(v);
                v.Target=lastBather;
                v.Index=Mathf.Max(0,v.Crew.IndexOf(lastBather))/BathPageSize;
            }
            RefreshBath();
            MineAudio.Cue("open");
        }

        private void CloseBathhouse()
        {
            if(!BathhouseOpen) return;
            var root=bath.Root;
            bath=null;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }

        private void BuildBathSpring(BathView v, RectTransform card)
        {
            var pane=FieldFrame(card,"Spring",24,94,600,698);
            v.Level=FieldText(pane,"",20,10,560,46,Theme.F24,Theme.Bone,TextAnchor.MiddleCenter);
            v.Level.name="Bath level";
            v.Scene=UiKit.Icon(pane,null,560,Color.white);
            v.Scene.name="Bath scene";
            UiKit.TopLeft(v.Scene.rectTransform,20,62,560,300);
            v.Progress=FieldText(pane,"",20,370,560,42,Theme.F24,Theme.Positive,TextAnchor.MiddleCenter);
            v.Progress.name="Bath progress";
            v.Fill=UiKit.MakeBar(pane,Theme.Positive);
            MineArt.ShiftGauge(v.Fill);
            UiKit.TopLeft(UiKit.BarRect(v.Fill),22,417,556,14);
            v.Speed=FieldText(pane,"",20,438,560,36,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            UiKit.TopStrip(UiKit.Divider(pane).rectTransform,20,20,485,2);
            v.Next=FieldText(pane,"",20,494,560,42,Theme.F24,Theme.Amber,TextAnchor.MiddleCenter);
            v.Depth=FieldText(pane,"",20,539,560,35,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            v.Funds=FieldText(pane,"",20,574,560,35,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            v.Upgrade=CareButton(pane,"Bath upgrade","",UpgradeBath,20,618,560,60);
            FitStaffLine(v.Upgrade.Label);
        }

        private void BuildBathRoster(BathView v, RectTransform card)
        {
            FieldText(card,ColonyText("휴식할 인부","Choose a worker","休憩する作業員"),644,92,282,48,Theme.F24,Theme.Bone);
            FieldText(card,ColonyText("승진까지 남은 XP","XP to promotion","昇進までの残りXP"),
                928,92,312,48,Theme.F18,Theme.Positive,TextAnchor.MiddleRight);
            v.Previous=StaffArrow(card,"Bath previous",true,1270,90,()=>BathPage(-1));
            v.NextPage=StaffArrow(card,"Bath next",false,1438,90,()=>BathPage(1));
            v.Page=FieldText(card,"",1322,91,114,48,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            v.Empty=FieldText(card,ColonyText("인부를 채용하면 목욕탕을 이용할 수 있어요.",
                "Hire a worker to use the baths.","作業員を採用すると浴場を利用できます。"),
                645,265,838,74,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            v.Bench=UiKit.Icon(card,MineArt.BathhouseBench(),820,Color.white);
            v.Bench.name="Bathhouse bench";
            v.Bench.raycastTarget=false;
            UiKit.TopLeft(v.Bench.rectTransform,654,347,820,145);
            for(int i=0;i<v.Rows.Length;i++)
            {
                var r=v.Rows[i]=new BathRow();
                var b=r.Button=UiKit.Blank(card,ButtonKind.Secondary,()=>ChooseBather(r.Worker),false);
                b.Rt.name="Bath worker "+i;
                UiKit.TopLeft(b.Rt,640+429*(i%2),151+88*(i/2),419,80);
                MineArt.ShiftButton(b);
                r.Portrait=UiKit.Icon(b.Rt,null,68,Color.white);
                UiKit.TopLeft(r.Portrait.rectTransform,6,5,68,68);
                r.Name=FieldText(b.Rt,"",80,5,216,34,Theme.F18,UiKit.ActionInk);
                r.Name.supportRichText=false;
                r.Number=FieldText(b.Rt,"",307,5,98,34,Theme.F18,UiKit.ActionDetail,TextAnchor.MiddleRight);
                r.Stars=RankStars.Add(b.Rt,1,80,47,80,16);
                r.Rank=FieldText(b.Rt,"",166,39,84,31,Theme.F18,UiKit.ActionDetail);
                r.Need=FieldText(b.Rt,"",250,39,155,31,Theme.F18,UiKit.ActionGain,TextAnchor.MiddleRight);
            }
        }

        private void BuildBathOrder(BathView v,RectTransform card)
        {
            var box=FieldFrame(card,"Bath visit",640,512,848,280);
            v.Portrait=UiKit.Icon(box,null,72,Color.white);
            UiKit.TopLeft(v.Portrait.rectTransform,18,9,72,72);
            v.Selected=FieldText(box,"",100,18,468,54,Theme.F24,Theme.Bone);
            v.Selected.name="Bath selected";
            v.Selected.supportRichText=false;
            v.Watch=CareButton(box,"Bath watch",ColonyText("현장 따라보기","Watch at work","現場を追う"),WatchBather,588,16,240,52);
            v.OrderRule=UiKit.Divider(box);
            UiKit.TopStrip(v.OrderRule.rectTransform,20,20,88,2);
            v.Forecast=FieldText(box,"",18,98,812,44,Theme.F24,Theme.Bone,TextAnchor.MiddleCenter);
            v.Forecast.name="Bath forecast";
            v.Notice=FieldText(box,"",18,148,812,38,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            v.Notice.name="Bath notice";
            v.Grade=CareButton(box,"Bath grade",ColonyText("다음 등급","Next grade","次の等級"),()=>SetBathGoal(false),20,200,190,60);
            v.Rank=CareButton(box,"Bath rank","",()=>SetBathGoal(true),220,200,230,60);
            v.Enter=CareButton(box,"Bath enter","",ConfirmBath,474,198,354,64);
            v.Review=CareButton(box,"Bath review",ColonyText("승진 심사 보기","Review promotion","昇進審査を見る"),ReviewBather,474,198,354,64);
            FitStaffLine(v.Enter.Label);
        }

        private void TickBathhouse(float dt)
        {
            if(host.MenuOpen || w.StagePhase!=StagePhase.Hub) { CloseBathhouse(); return; }
            if(!host.IsPaused && bath.Received>0) bath.SoakSeconds+=dt;
            if((bath.Poll-=dt)<=0) RefreshBath();
        }

        private void CollectBathers(BathView v)
        {
            v.Crew.Clear();
            foreach(var a in w.Crew.Workers)
                if(!a.Dismissing && !a.Dismissed) v.Crew.Add(a);
        }

        private static string BathNumber(WorkerAgent a) => "#"+a.Resume.serial.ToString("0000");
        private string BathRate(int level)
        {
            int minutes=(int)(GameWorld.BathhouseInterval(level)/60);
            return ColonyText(minutes+"분마다 ", "Every "+minutes+" min  ", minutes+"分ごとに ")+
                "+"+GameWorld.BathhouseXp(level)+" XP";
        }

        private void RefreshBath()
        {
            var v=bath;
            v.Poll=.2f;
            v.Balance.text=UiFmt.Money(w.Wallet.BalanceCents);
            BathLine(v.Reserve,ColonyText("휴식 XP  ","Rest XP  ","休憩 XP  ")+
                w.BathReserveXp.ToString("#,0",CultureInfo.InvariantCulture));
            CollectBathers(v);
            if(v.Target!=null && !v.Crew.Contains(v.Target)) ResetBathTarget(null);
            PaintSpring(v);
            int pages=Mathf.Max(1,(v.Crew.Count+BathPageSize-1)/BathPageSize);
            v.Index=Mathf.Clamp(v.Index,0,pages-1);
            v.Page.text=(v.Index+1)+" / "+pages;
            v.Page.gameObject.SetActive(pages>1);
            v.Previous.Rt.gameObject.SetActive(pages>1);
            v.NextPage.Rt.gameObject.SetActive(pages>1);
            v.Previous.SetInteractable(v.Index>0);
            v.NextPage.SetInteractable(v.Index+1<pages);
            v.Empty.gameObject.SetActive(v.Crew.Count==0);
            int onPage=v.Crew.Count-v.Index*BathPageSize;
            v.Bench.gameObject.SetActive(onPage>0 && onPage<=4);
            for(int i=0;i<v.Rows.Length;i++)
            {
                var row=v.Rows[i];
                int j=v.Index*BathPageSize+i;
                row.Worker=j<v.Crew.Count?v.Crew[j]:null;
                var a=row.Worker;
                row.Button.Rt.gameObject.SetActive(a!=null);
                if(a==null) continue;
                row.Button.SetCardSelected(a==v.Target);
                BathName(row.Name,a.Name(loc.IsKorean));
                BathLine(row.Number,BathNumber(a));
                row.Stars.Set(a.Stars);
                BathLine(row.Rank,GradeFraction(a),w.Grade(a)+"/"+w.GradeCap(a));
                row.Portrait.sprite=MinerPortrait.Standing(a.Variant,a.Stars);
                int gap=w.PromotionXp(a)-a.StarXp;
                if(gap<=0) BathLine(row.Need,RecipientNeed(a));
                else
                {
                    string xp=StaffAmount(gap)+" XP";
                    bool top=a.Stars==GameWorld.TopStars;
                    BathLine(row.Need,top ? ColonyText("최고 "+xp,"Max "+xp,"最大 "+xp) : xp);
                }
            }
            PaintBathOrder(v);
        }

        private void PaintSpring(BathView v)
        {
            int level=v.ShownLevel=w.BathhouseLevel;
            bool full=level==GameWorld.BathhouseMaxLevel;
            BathLine(v.Level,ColonyText(level+"단계","Lv "+level,"段階 "+level)+"    "+BathTitle(level));
            int guest=v.Received<=0 ? 0 : v.SoakSeconds<.65f && !DeviceSettings.ReduceMotion ? 1 : 2;
            v.Scene.sprite=MineArt.BathhouseScene(level,SteamFrame,guest);
            v.Fill.Set(BathFraction);
            string clock=UiFmt.Clock((int)Math.Ceiling(w.BathhouseSecondsLeft));
            BathLine(v.Progress,(ReadyForShift ? ColonyText("대기   ","Paused   ","待機   ") :
                ColonyText("충전   ","Refill   ","補充   "))+clock);
            BathLine(v.Speed, BathRate(level)+"    ·    "+(w.TimedShifts ?
                ColonyText("근무 중 · 배속 제외","On shift · Real time","勤務中 · 倍速なし") :
                ColonyText("배속 제외","Ignores game speed","倍速なし")));
            v.Cost=GameWorld.BathhouseCost(level+1);
            v.Upgrade.Rt.name=v.Upgraded?"Bath upgraded":"Bath upgrade";
            v.Upgrade.Rt.gameObject.SetActive(!full || v.Upgraded);
            if(full)
            {
                BathLine(v.Next,ColonyText("최고 단계","Fully upgraded","最高段階"));
                v.Depth.color=Theme.Positive;
                v.Funds.color=Theme.Mid;
                v.Depth.text="";
                v.Funds.text="";
                if(v.Target!=null)
                {
                    var a=v.Target;
                    int gap=w.PromotionXp(a)-a.StarXp;
                    int missing=gap-(int)Math.Min(Math.Max(0,gap),w.BathReserveXp);
                    if(gap>0)
                    {
                        string caption=a.Stars==GameWorld.TopStars ?
                            ColonyText("최고 등급까지 ","To max grade  ","最高等級まで ") :
                            ColonyText("승진 심사까지 ","To review  ","昇進審査まで ");
                        BathLine(v.Depth, BathNumber(a)+"   ·   "+caption+StaffAmount(gap)+" XP");
                        int fills=(Math.Max(0,missing)+GameWorld.BathhouseXp(level)-1)/GameWorld.BathhouseXp(level);
                        int remaining=(int)Math.Ceiling(w.BathhouseSecondsLeft+Math.Max(0,fills-1)*GameWorld.BathhouseInterval(level));
                        BathLine(v.Funds, missing>0 ?
                            ColonyText("필요한 온천수가 찰 때까지 ","Water ready in ","必要な湯量まで ")+UiFmt.Clock(remaining) :
                            ColonyText("온천수가 충분합니다","Enough water now","湯量は十分です"));
                    }
                    else if(a.Stars<GameWorld.TopStars)
                    {
                        BathLine(v.Next,ColonyText("승진 심사비   ","Promotion fee   ","昇進費用   ")+UiFmt.Money(w.PromotionCost(a)));
                        string parts="";
                        for(int i=0;i<3;i++)
                        {
                            int need=w.PromotionNeed(a,i);
                            if(need==0) continue;
                            string name=i==0 ? ColonyText("철재","Iron","鉄材") :
                                i==1 ? ColonyText("구리","Copper","銅") : ColonyText("수정","Crystal","水晶");
                            if(parts.Length>0) parts+="    ·    ";
                            parts+=name+" "+need;
                            if(w.GearStock(i)<need) v.Depth.color=Theme.Amber;
                        }
                        BathLine(v.Depth,parts);
                    }
                    else if(v.Received>0)
                    {
                        BathLine(v.Next,ColonyText("입욕 전후 잔량","Rest XP balance","入浴前後の残量"));
                        BathLine(v.Depth,v.ReserveBefore.ToString("N0",CultureInfo.InvariantCulture)+" → "+
                            (v.ReserveBefore-v.Received).ToString("N0",CultureInfo.InvariantCulture)+" XP");
                    }
                }
            }
            else
            {
                int next=level+1, goal=GameWorld.BathhouseDepth(next);
                bool enough=w.Wallet.CanAfford(v.Cost);
                BathLine(v.Next,ColonyText("다음  ","Next  ","次  ")+BathTitle(next)+"    ·    "+BathRate(next));
                v.Depth.color=w.StageDeepMeters>=goal?Theme.Positive:Theme.Amber;
                BathLine(v.Depth,ColonyText("도달 깊이   ","Depth   ","到達深度   ")+
                    (int)Math.Floor(w.StageDeepMeters)+" / "+goal+" m");
                v.Funds.color=enough ? Theme.Mid : Theme.Amber;
                BathLine(v.Funds,enough ? ColonyText("모아 둔 XP와 진행률 유지","Rest XP and progress carry over","休憩XPと進行度を維持") :
                    PriceShortfall(v.Cost));
            }
            if(full && !v.Upgraded) return;
            v.Upgrade.SetText(v.Upgraded ? ColonyText("확장 완료  ·  확인","Upgraded  ·  OK","拡張完了  ·  確認") :
                ColonyText("목욕탕 확장  ","Upgrade  ","浴場を拡張  ")+UiFmt.Money(v.Cost));
            v.Upgrade.SetKind(v.Upgraded?ButtonKind.Secondary:ButtonKind.Buy);
            v.Upgrade.SetInteractable(v.Upgraded || w.CanUpgradeBathhouse);
        }

        private void UpgradeBath()
        {
            if(!BathReady) return;
            var v=bath;
            if(v.Upgraded)
            {
                v.Upgraded=false;
                MineAudio.Cue("click", .64f);
            }
            else if(w.UpgradeBathhouse(v.ShownLevel,v.Cost))
            {
                v.Upgraded=true;
                SaveStaff();
                MineAudio.Cue("upgrade");
            }
            else MineAudio.Cue("reject");
            RefreshBath();
        }

        private void BathPage(int by)
        {
            if(!BathReady) return;
            bath.Index+=by;
            ResetBathTarget(null);
            RefreshBath();
            MineAudio.Cue("paper", .66f);
        }

        private void ResetBathTarget(WorkerAgent a)
        {
            bath.Target=a;
            bath.ToPromotion=false;
            bath.Received=0;
            bath.SoakSeconds=0;
        }

        private void ChooseBather(WorkerAgent a)
        {
            if(!BathReady || a==null || w.Crew.Get(a.Id)!=a) return;
            ResetBathTarget(a);
            lastBather=a;
            RefreshBath();
            MineAudio.Cue("paper");
        }

        private void SetBathGoal(bool toPromotion)
        {
            if(!BathReady || bath.Target==null) return;
            if (bath.ToPromotion != toPromotion) MineAudio.Cue("toggle", .64f);
            bath.ToPromotion=toPromotion;
            bath.Received=0;
            RefreshBath();
        }

        private string BathOrderPrompt(BathView v)
        {
            if(v.Crew.Count==0) return ""; // The empty roster already explains hiring.
            foreach(var worker in v.Crew)
            {
                if(w.BathReserveXp==0 && worker.StarXp<w.PromotionXp(worker))
                    return ColonyText("휴식 XP가 충전되면 이용 가능",
                        "Waiting for rest XP","休憩 XP の補充待ち");
                if(w.PreviewBathXp(worker,v.ToPromotion)>0)
                    return ColonyText("지금 목욕할 인부를 선택하세요.",
                        "Select a worker above","入浴する作業員を選択");
            }
            return ColonyText("지금 휴식 XP를 받을 수 있는 인부가 없어요.",
                "No worker can receive rest XP right now.","今は休憩 XP を受け取れる作業員がいません。");
        }

        private void PaintBathOrder(BathView v)
        {
            var a=v.Target;
            bool any=a!=null;
            bool top=any && a.Stars==GameWorld.TopStars;
            bool capped=any && a.StarXp>=w.PromotionXp(a);
            bool review=capped && !top;
            bool done=v.Received>0;
            v.BeforeStars=a?.Stars??0;
            v.BeforeXp=a?.StarXp??0;
            v.QuotedXp=any && !done?w.PreviewBathXp(a,v.ToPromotion):0;
            v.Portrait.gameObject.SetActive(any);
            v.OrderRule.enabled=any;
            UiKit.TopLeft(v.Forecast.rectTransform,18,any ? 98 : 76,812,44);
            if(any)
            {
                v.Portrait.sprite=MinerPortrait.Standing(a.Variant,a.Stars);
                BathName(v.Selected,a.Name(loc.IsKorean),BathNumber(a)+"   "+JobTitle(a.Stars)+"  ");
            }
            else v.Selected.text="";
            v.Watch.Rt.gameObject.SetActive(any);
            v.Watch.SetText(ReadyForShift ? ColonyText("파견 후 따라보기","Send & watch","派遣して追う") :
                ColonyText("현장 따라보기","Watch at work","現場を追う"));
            v.Watch.SetInteractable(!w.ShiftPending && any && CanWatchWorker(a) && !w.ReturningToPost);
            v.Grade.SetSelected(!v.ToPromotion,true);
            v.Rank.SetSelected(v.ToPromotion,true);
            v.Grade.SetInteractable(any && !capped);
            v.Rank.SetInteractable(any && !capped);
            v.Rank.SetText(top ? ColonyText("최고 등급까지","To max grade","最高等級まで"):
                ColonyText("승진까지","To promotion","昇進まで"));
            v.Review.Rt.gameObject.SetActive(review);
            v.Review.SetKind(review && w.CanPromote(a) ? ButtonKind.Light : ButtonKind.Secondary);
            v.Enter.Rt.gameObject.SetActive(!review);
            v.Enter.SetInteractable(v.QuotedXp>0);
            v.Enter.SetKind(v.QuotedXp>0 ? ButtonKind.Light : ButtonKind.Secondary);
            BathLine(v.Enter.Label,done ? ColonyText("목욕 완료","Rested","入浴完了") :
                ColonyText("목욕 보내기","Take a bath","入浴させる")+
                (v.QuotedXp>0?"   +"+v.QuotedXp+" XP":""),width:330);
            v.Forecast.color=done?Theme.Positive:Theme.Bone;
            v.Notice.color=Theme.Mid;
            if(!any)
            {
                BathLine(v.Forecast,BathOrderPrompt(v));
                v.Notice.text="";
                return;
            }
            int gain=done?v.Received:v.QuotedXp;
            int before=done?v.PreviousGrade:w.Grade(a);
            int after=done?w.Grade(a):ProjectedGrade(a,a.StarXp+gain);
            if(gain>0)
            {
                string grades=before==after ? GradeText(after) : loc.Current==Language.English ?
                    $"Grade {before} → {after}" : GradeText(before)+" → "+GradeText(after);
                BathLine(v.Forecast,grades+"    ·    +"+gain+" XP    ·    "+
                    GradeAmount(done ? w.GradeXp(a) : ProjectedRemainder(a,a.StarXp+gain)));
            }
            else BathLine(v.Forecast,GradeTrack(a)+"    ·    "+GradeAmount(w.GradeXp(a)));
            if(done && after>before)
                BathLine(v.Notice,TrainingSummary(a,before,after));
            else if(capped)
            {
                v.Notice.color=review && !w.CanPromote(a) ? Theme.Amber : Theme.Positive;
                BathLine(v.Notice,review && !w.CanPromote(a) ?
                    ColonyText("등급 달성  ·  심사에서 비용과 재료 확인",
                        "Grade complete  ·  Review costs and materials","等級達成  ·  審査で費用と素材を確認") : RecipientNeed(a));
            }
            else if(!done && gain==0)
                BathLine(v.Notice,ColonyText("온천수를 데우고 있어요.","Warming up the water.","お湯を沸かしています。"));
            else if(after>before) BathLine(v.Notice,TrainingSummary(a,before,after));
            else
            {
                int left=GameWorld.XpPerGrade-(done ? w.GradeXp(a) : ProjectedRemainder(a,a.StarXp+gain));
                BathLine(v.Notice,ColonyText($"다음 등급까지 {left} XP",$"Next grade in {left} XP",$"次の等級まで {left} XP"));
            }
        }

        private void ConfirmBath()
        {
            if(!BathReady) return;
            var v=bath;
            var a=v.Target;
            if(a==null || v.Received!=0 || v.QuotedXp<=0) return;
            int before=w.Grade(a);
            long reserve=w.BathReserveXp;
            if(a.StarXp!=v.BeforeXp || a.Stars!=v.BeforeStars || !w.TakeBath(a,v.ToPromotion,v.QuotedXp))
            {
                RefreshBath();
                MineAudio.Cue("reject");
                return;
            }
            v.PreviousGrade=before;
            v.ReserveBefore=reserve;
            v.Received=v.QuotedXp;
            v.SoakSeconds=0;
            SaveStaff();
            MineAudio.Cue("bathe");
            RefreshBath();
        }

        private void ReviewBather()
        {
            if(!BathReady) return;
            var a=bath.Target;
            if(a==null || a.Stars>=GameWorld.TopStars || a.StarXp<w.PromotionXp(a)) return;
            pendingPromotionReview=a;
            CloseBathhouse();
        }

        private void WatchBather()
        {
            if(!BathReady || w.ReturningToPost || !w.DispatchOnly) return;
            var a=bath.Target;
            if(!CanWatchWorker(a) || w.Crew.Get(a.Id)!=a || !w.StartDispatch()) return;
            if(w.TimedShifts && host.IsPaused) host.TogglePause();
            stageSeen=w.StagePhase;
            CloseBathhouse();
            HideHub();
            host.CameraCtl.ObserveWorker(a);
        }
    }
}
