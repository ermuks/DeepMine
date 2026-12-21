using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const int GearPageSize=6;
        private sealed class EquipmentRow
        {
            internal RectTransform Line;
            internal Text Name, Grade;
            internal RankStars Stars;
            internal MinerPortrait Portrait;
            internal WorkerAgent Worker;
            internal readonly Image[] Art=new Image[3], Ready=new Image[3];
            internal readonly Text[] Rank=new Text[3], State=new Text[3];
        }

        private RectTransform gearRoster,trainingRecord,gearReceipt;
        private readonly EquipmentRow[] equipmentRows=new EquipmentRow[GearPageSize];
        private readonly Text[] plateLabels=new Text[3];
        private readonly Image[,] plateSteps=new Image[3,3];
        private UiKit.UiButton previousKitPage,nextKitPage;
        private Text kitPageLabel,gearResult,gearResultEffect;
        private Image masterArt,priorTool,resultTool;
        private float receiptTime;
        private int kitPage;

        private void ShowBenchPage(bool roster)
        {
            ClearGearReceipt();
            personalBench.gameObject.SetActive(!roster);
            gearRoster.gameObject.SetActive(roster);
            personalTab.SetSelected(!roster,true);
            rosterTab.SetSelected(roster,true);
            if(roster)
            {
                int ordinal=0;
                foreach(var a in w.Crew.Workers)
                {
                    if(a.Id==benchWorkerId) break;
                    if(AvailableForGear(a)) ordinal++;
                }
                kitPage=ordinal/GearPageSize;
            }
            toolAge=0;
            RefreshWorkshop();
        }

        private void BuildGradePlate(RectTransform slot,int i)
        {
            var plate=FieldFrame(slot,"Tool grade",326,16,86,70);
            plateLabels[i]=FieldText(plate,"",4,4,78,40,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            plateLabels[i].name="Grade "+StaffTools[i];
            for(int k=0;k<3;k++)
            {
                var bar=plateSteps[i,k]=UiKit.Flat("Tool step",plate,Theme.Mid);
                bar.raycastTarget=false;
                UiKit.TopLeft(bar.rectTransform,12+k*22,48,18,8);
            }
        }

        private void PaintGradePlate(int i,int grade)
        {
            var tint=grade switch { 0 => Theme.Mid, 1 => Theme.Bone, 2 => Theme.Amber, _ => Theme.Positive };
            plateLabels[i].text=grade==0 ? "–" : "+"+grade;
            plateLabels[i].color=tint;
            for(int k=0;k<3;k++) plateSteps[i,k].color=k<grade ? tint : (Color)MineArt.Paint(0x574852);
        }

        // Fixed-size rows keep dispatch refreshes independent of total crew size.
        private void BuildGearRoster(RectTransform frame)
        {
            gearRoster=UiKit.Rect("Equipment roster",frame);
            UiKit.TopLeft(gearRoster,0,0,1168,534);
            FieldText(gearRoster,ColonyText("– 미제작","– Unmade","– 未製作"),34,20,106,48,Theme.F15,Theme.Mid);
            previousKitPage=StaffArrow(gearRoster,"Gear page back",true,144,19,()=>{kitPage--;RefreshWorkshop();});
            kitPageLabel=FieldText(gearRoster,"",199,19,104,50,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            nextKitPage=StaffArrow(gearRoster,"Gear page forward",false,308,19,()=>{kitPage++;RefreshWorkshop();});
            for(int i=0;i<3;i++)
                FieldText(gearRoster,ToolTitle(StaffTools[i]),378+254*i,20,246,48,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);

            for(int i=0;i<GearPageSize;i++)
            {
                var row=equipmentRows[i]=new EquipmentRow();
                row.Line=UiKit.Rect("Gear worker "+(i+1),gearRoster);
                UiKit.TopLeft(row.Line,28,81+74*i,1116,68);
                var owner=UiKit.Blank(row.Line,ButtonKind.Secondary,()=>
                {
                    if(AvailableForGear(row.Worker)) ShowGearWorker(row.Worker);
                });
                owner.Rt.name="Gear owner "+(i+1);
                MineArt.ShiftButton(owner);
                UiKit.TopLeft(owner.Rt,0,0,340,68);
                row.Portrait=MinerPortrait.Place(owner.Rt,0,Vector2.zero,new Vector2(43,6),1,56);
                row.Name=FieldText(owner.Rt,"",92,4,232,34,Theme.F18,UiKit.ActionInk);
                row.Stars=RankStars.Add(owner.Rt,1,92,41,80,16);
                row.Grade=FieldText(owner.Rt,"",182,36,142,26,Theme.F15,UiKit.ActionDetail);
                row.Name.supportRichText=false;
                for(int j=0;j<3;j++)
                {
                    var item=StaffTools[j];
                    var cell=UiKit.Blank(row.Line,ButtonKind.Secondary,()=>
                    {
                        if(!AvailableForGear(row.Worker)) return;
                        benchWorkerId=row.Worker.Id;
                        benchVariant=-1;
                        SelectTool(item);
                    });
                    cell.Rt.name="Gear cell "+(i+1)+" "+item;
                    MineArt.ShiftButton(cell);
                    UiKit.TopLeft(cell.Rt,350+254*j,0,246,68);
                    row.Art[j]=UiKit.Icon(cell.Rt,null,50,Color.white);
                    UiKit.TopLeft(row.Art[j].rectTransform,10,9,68,50);
                    row.Rank[j]=FieldText(cell.Rt,"",78,8,46,52,Theme.F24,UiKit.ActionInk,TextAnchor.MiddleCenter);
                    row.Ready[j]=UiKit.Icon(cell.Rt,UiKit.Ic("upgrade"),24,Color.white);
                    row.Ready[j].name="Gear ready "+(i+1)+" "+item;
                    UiKit.TopLeft(row.Ready[j].rectTransform,122,22,24,24);
                    row.State[j]=FieldText(cell.Rt,"",146,12,92,44,Theme.F15,UiKit.ActionDetail,TextAnchor.MiddleCenter);
                }
            }
        }

        private void PaintGearRoster(int count)
        {
            int pages=Mathf.Max(1,(count+GearPageSize-1)/GearPageSize);
            kitPage=Mathf.Clamp(kitPage,0,pages-1);
            kitPageLabel.gameObject.SetActive(pages>1);
            previousKitPage.Rt.gameObject.SetActive(pages>1);
            nextKitPage.Rt.gameObject.SetActive(pages>1);
            previousKitPage.SetInteractable(kitPage>0);
            nextKitPage.SetInteractable(kitPage<pages-1);
            kitPageLabel.text=(kitPage+1)+" / "+pages;
            int skip=kitPage*GearPageSize,n=0;
            foreach(var a in w.Crew.Workers)
            {
                if(!AvailableForGear(a)) continue;
                if(skip>0) { skip--; continue; }
                var row=equipmentRows[n++];
                row.Line.gameObject.SetActive(true);
                if(row.Worker!=a || row.Portrait.Stars!=a.Stars) row.Portrait.Show(a.Variant,a.Stars);
                row.Worker=a;
                row.Name.text=a.Name(loc.IsKorean);
                row.Stars.Set(a.Stars);
                row.Grade.text=GradeFraction(a);
                for(int j=0;j<3;j++)
                {
                    var tool=StaffTools[j];
                    int rank=w.GearLevel(a,tool);
                    bool equipped=a.EquippedGear==tool;
                    row.Art[j].sprite=MineArt.StaffTool(tool,rank);
                    row.Rank[j].text=rank==0 ? "–" : "+"+rank;
                    row.Rank[j].color=rank==0 ? UiKit.ActionDetail : UiKit.ActionInk;
                    row.Ready[j].gameObject.SetActive(rank>0 && w.CanMakeGear(a,tool));
                    row.State[j].text=rank==0 ? "" : equipped ?
                        ColonyText("착용","Equipped","装備中") : ColonyText("보관","Stored","保管中");
                    row.State[j].color=equipped ? UiKit.ActionGain : UiKit.ActionDetail;
                }
                if(n==GearPageSize) break;
            }
            for(;n<GearPageSize;n++)
            {
                equipmentRows[n].Line.gameObject.SetActive(false);
                equipmentRows[n].Worker=null;
            }
        }

        // A receipt temporarily replaces the progress line for the next goal.
        // It never blocks switching workers, equipment or starting a shift.
        private void BuildGearReceipt()
        {
            gearReceipt=FieldFrame(personalBench,"Gear receipt",486,164,646,125,true);
            priorTool=UiKit.Icon(gearReceipt,null,50,Color.white);
            UiKit.TopLeft(priorTool.rectTransform,16,38,68,50);
            var arrow=UiKit.Icon(gearReceipt,UiKit.Ic("chevron_right"),24,Theme.Amber);
            UiKit.TopLeft(arrow.rectTransform,88,50,24,24);
            resultTool=UiKit.Icon(gearReceipt,null,75,Color.white);
            UiKit.TopLeft(resultTool.rectTransform,120,25,102,75);
            gearResult=FieldText(gearReceipt,"",244,15,382,46,Theme.F24,Theme.Amber);
            gearResult.name="Gear result";
            gearResultEffect=FieldText(gearReceipt,"",244,65,382,42,Theme.F18,Theme.Positive);
            gearReceipt.gameObject.SetActive(false);
        }

        private void ShowGearReceipt(int prior)
        {
            int rank=prior+1;
            priorTool.sprite=MineArt.StaffTool(benchTool,prior);
            priorTool.color=prior==0 ? (Color)new Color32(176,166,181,110) : Color.white;
            resultTool.sprite=MineArt.StaffTool(benchTool,rank);
            string label=prior==0 ? ColonyText("제작 완료","Crafted","製作完了") :
                ColonyText("강화 완료","Upgraded","強化完了");
            gearResult.text=label+"    "+(prior==0 ? "" : "+"+prior+" → ")+"+"+rank;
            gearResultEffect.text=benchTool==StaffGear.Cart
                ? ColonyText("적재량  ","Load  ","積載量  ")+"×"+(prior+1)+" → ×"+(rank+1)
                : ColonyText("탐색 범위  ","Search range  ","探索範囲  ")+(prior>0 ? prior*2+" m → " : "")+rank*2+" m";
            trainingRecord.gameObject.SetActive(false);
            gearReceipt.gameObject.SetActive(true);
            receiptTime=2.25f;
        }

        private void ClearGearReceipt()
        {
            receiptTime=0;
            gearReceipt.gameObject.SetActive(false);
            trainingRecord.gameObject.SetActive(true);
        }

        private void TickGearReceipt(float dt)
        {
            if(receiptTime<=0) return;
            receiptTime-=dt;
            if(receiptTime<=0) { ClearGearReceipt(); return; }
            float t=Mathf.Clamp01((2.25f-receiptTime)/.35f);
            float lift=DeviceSettings.ReduceMotion ? 0f : Mathf.Round(9*Mathf.Sin(t*Mathf.PI));
            resultTool.rectTransform.anchoredPosition=new Vector2(120,-25+lift);
        }
    }
}
