using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private Text oddsTitle, oddsWorker, oddsBundle, oddsPolicy, oddsCounter;
        private readonly Text[] workerStarOdds=new Text[5];
        private readonly Text[] oddsItem=new Text[SupplyCatalog.Count];
        private readonly Text[] oddsQty=new Text[SupplyCatalog.Count];
        private readonly Text[] oddsChance=new Text[SupplyCatalog.Count];
        private readonly Text[] oddsGroups=new Text[2];

        private void BuildDrawOdds(RectTransform root)
        {
            oddsTitle=FieldText(root,"",32,10,396,44,Theme.F24,Theme.Amber);
            oddsWorker=FieldText(root,"",430,10,342,44,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);
            oddsBundle=FieldText(root,"",772,10,420,44,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            // The five numbers add to the displayed worker chance. Show
            // joint odds for the next draw, including an imminent guarantee.
            var crew=FieldFrame(root,"Worker drop rates",24,62,1176,56);
            FieldText(crew,ColonyText("인부 직급","Job title","役職"),18,8,134,40,Theme.F18,Theme.Amber);
            for(int i=0;i<workerStarOdds.Length;i++)
            {
                int left=158+i*202;
                if(i>0)
                {
                    var divider=UiKit.Flat("Rank divider",crew,Theme.Hairline);
                    divider.raycastTarget=false;
                    UiKit.TopLeft(divider.rectTransform,left-8,13,2,30);
                }
                RankStars.Add(crew,i+1,left+48-8*(i+1),7,80,16);
                FieldText(crew,JobTitle(i+1),left,23,96,28,Theme.F15,Theme.Bone,TextAnchor.MiddleCenter);
                var rate=workerStarOdds[i]=FieldText(crew,"",left+100,8,86,40,
                    Theme.F18,Theme.Positive,TextAnchor.MiddleLeft);
                rate.name="Worker rate "+(i+1);
            }
            for(int g=0;g<2;g++)
            {
                var panel=FieldFrame(root,g==0?"Food chances":"Parts chances",24+g*596,130,580,448);
                oddsGroups[g]=FieldText(panel,"",24,6,228,36,Theme.F18,Theme.Amber);
                FieldText(panel,ColonyText("등급","Rank","星"),262,6,88,36,Theme.F15,Theme.Mid);
                FieldText(panel,ColonyText("수량","Qty","数量"),352,6,68,36,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
                FieldText(panel,ColonyText("확률","Chance","確率"),428,6,126,36,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
                for(int row=0;row<12;row++)
                {
                    int i=g*12+row;
                    float y=46+row*32;
                    if ((row&1)==0)
                    {
                        var strip=UiKit.Flat("Tint",panel,new Color32(219,188,229,13));
                        strip.raycastTarget=false;
                        UiKit.TopLeft(strip.rectTransform,14,y,552,32);
                    }
                    // Keep this 1:1 thumbnail clean. Rank has its own column.
                    UiKit.TopLeft(UiKit.Icon(panel,MineArt.DrawItem(i),24,Color.white).rectTransform,23,y+4,24,24);
                    oddsItem[i]=FieldText(panel,"",58,y,198,32,Theme.F18,Theme.Bone);
                    RankStars.Add(panel,SupplyCatalog.Stars(i),262,y+8,80,16);
                    oddsQty[i]=FieldText(panel,"",352,y,68,32,Theme.F18,Theme.Mid,TextAnchor.MiddleRight);
                    oddsChance[i]=FieldText(panel,"",428,y,126,32,Theme.F18,Theme.Positive,TextAnchor.MiddleRight);
                }
            }
            oddsCounter=FieldText(root,"",28,582,1168,42,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            oddsPolicy=FieldText(root,"",28,625,1168,38,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
        }

        private static string DepotPercent(double value) =>
            value.ToString("0.#####",CultureInfo.InvariantCulture)+"%";

        private void RefreshDrawOdds(int tier)
        {
            string Percent(double value) => value.ToString("0.###",CultureInfo.InvariantCulture)+"%";
            int chance=w.DrawWorkerPercent(tier);
            bool full=chance==0;
            int left=w.DrawRemaining(tier);
            // Only the no-worker path enters this calculation. It cannot reset
            // a counter, so a guarantee inside the pack makes the result exact.
            double any=full?0:left<=10?100:100*(1-Math.Pow(1-DrawCatalog.WorkerPercent(tier)/100.0,10));
            oddsTitle.text=DrawCatalog.Name(tier,DepotLanguage)+ColonyText("  ·  다음 1회","  ·  Next draw","  ·  次の1回");
            oddsWorker.text=ColonyText("인부 합류   ","New worker   ","作業員の加入   ")+Percent(chance);
            for(int i=0;i<workerStarOdds.Length;i++)
                workerStarOdds[i].text=DepotPercent(DrawCatalog.StarPercent(tier,i+1,chance));
            oddsBundle.text=ColonyText("10회 중 인부 1명 이상   ","1+ worker in ten   ","10回で1人以上   ")+Percent(any);
            double food=(100-chance)*DrawCatalog.FoodPercent(tier)/100.0;
            oddsGroups[0].text=ColonyText("음식   ","Food   ","食品   ")+Percent(food);
            oddsGroups[1].text=ColonyText("강화 재료   ","Materials   ","強化素材   ")+Percent(100-chance-food);
            for(int i=0;i<SupplyCatalog.Count;i++)
            {
                oddsItem[i].text=SupplyCatalog.Name(i,DepotLanguage);
                oddsQty[i].text="×"+DrawCatalog.Quantity(tier,i);
                oddsChance[i].text=Percent(DrawCatalog.ItemPercent(tier,i,chance));
            }
            int cap=w.DrawGuarantee(tier);
            oddsCounter.text=full ? ColonyText("인부 정원 도달 · 아이템만 지급하며 확정 횟수는 유지됩니다.",
                "Crew full. Only items drop. Guarantee progress is preserved.","定員のためアイテムのみ。確定までの回数は維持されます。") :
                ColonyText("기본 "+DrawCatalog.WorkerPercent(tier)+"%   ·   이 등급은 최대 "+cap+"회   ·   "+left+"회 안에 인부 확정",
                "Base "+DrawCatalog.WorkerPercent(tier)+"%   ·   Tier limit "+cap+"   ·   Worker within "+left+" draws",
                "基本 "+DrawCatalog.WorkerPercent(tier)+"%   ·   この等級は最大"+cap+"回   ·   あと"+left+"回以内に加入確定");
            oddsPolicy.text=ColonyText("첫 인부는 전체 상자 합산 10회 이내, 이후 합류한 상자만 초기화됩니다. 인부 별은 무작위, 품목 별은 고정입니다. 확률은 반올림됩니다.",
                "First hire within 10 draws. Each hire resets its tier only. Worker ranks vary, item ranks are fixed. Rates rounded.",
                "初回は全箱合算10回以内、以降は加入した箱のみリセット。作業員の星は抽選、品物の星は固定です。確率は四捨五入。");
        }
    }
}
