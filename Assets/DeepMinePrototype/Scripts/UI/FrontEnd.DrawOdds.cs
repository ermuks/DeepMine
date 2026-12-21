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
        private readonly RectTransform[] oddsRows=new RectTransform[SupplyCatalog.Count];
        private readonly Text[] oddsEffect=new Text[SupplyCatalog.Count];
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
            var crew=FieldFrame(root,"Worker drop rates",24,62,1176,82);
            for(int i=0;i<workerStarOdds.Length;i++)
            {
                int left=15+i*232;
                if(i>0)
                {
                    var divider=UiKit.Flat("Rank divider",crew,Theme.Hairline);
                    divider.raycastTarget=false;
                    UiKit.TopLeft(divider.rectTransform,left-8,13,2,56);
                }
                MinerPortrait.Place(crew,1,Vector2.zero,new Vector2(left+20,13),1,56,stars:i+1);
                RankStars.Add(crew,i+1,left+49,17,80,16,true);
                FitStaffLine(FieldText(crew,JobTitle(i+1),left+42,36,94,30,Theme.F15,Theme.Bone,TextAnchor.MiddleCenter));
                var rate=workerStarOdds[i]=FitStaffLine(FieldText(crew,"",left+137,21,80,40,
                    Theme.F18,Theme.Positive,TextAnchor.MiddleCenter));
                rate.name="Worker rate "+(i+1);
            }
            for(int g=0;g<2;g++)
            {
                var panel=FieldFrame(root,g==0?"Food chances":"Parts chances",24+g*596,154,580,424);
                oddsGroups[g]=FieldText(panel,"",24,6,228,36,Theme.F18,Theme.Amber);
                FieldText(panel,ColonyText("1개당","Per item","1個分"),221,6,126,36,Theme.F15,Theme.Mid);
                FieldText(panel,ColonyText("수량","Qty","数量"),352,6,68,36,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
                FieldText(panel,ColonyText("확률","Chance","確率"),428,6,126,36,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
                for(int row=0;row<12;row++)
                {
                    int i=g*12+row;
                    var line=oddsRows[i]=UiKit.Rect("Drop "+i,panel);
                    var strip=UiKit.Flat("Tint",line,new Color32(219,188,229,13));
                    strip.raycastTarget=false;
                    UiKit.TopLeft(strip.rectTransform,14,1,552,52);
                    UiKit.TopLeft(UiKit.Icon(line,MineArt.DrawItem(i),24,Color.white).rectTransform,23,15,24,24);
                    oddsItem[i]=FitStaffLine(FieldText(line,"",58,0,153,54,Theme.F18,Theme.Bone));
                    oddsEffect[i]=FitStaffLine(FieldText(line,"",221,0,164,54,Theme.F15,Theme.Amber));
                    oddsEffect[i].horizontalOverflow=HorizontalWrapMode.Wrap;
                    oddsEffect[i].verticalOverflow=VerticalWrapMode.Truncate;
                    oddsQty[i]=FieldText(line,"",386,0,34,54,Theme.F18,Theme.Mid,TextAnchor.MiddleRight);
                    oddsChance[i]=FieldText(line,"",428,0,126,54,Theme.F18,Theme.Positive,TextAnchor.MiddleRight);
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
            int chance=w.DrawWorkerPercent(0);
            bool full=chance==0;
            int left=w.DrawRemaining(0);
            // Only the no-worker path enters this calculation. It cannot reset
            // a counter, so a guarantee inside the pack makes the result exact.
            double any=full?0:left<=10?100:100*(1-Math.Pow(1-DrawCatalog.WorkerPercent(tier)/100.0,10));
            oddsTitle.text=ColonyText("다음 1회 확률","Next draw odds","次の1回の確率");
            oddsWorker.text=ColonyText("인부 합류   ","New worker   ","作業員の加入   ")+Percent(chance);
            for(int i=0;i<workerStarOdds.Length;i++)
                workerStarOdds[i].text=DepotPercent(DrawCatalog.StarPercent(tier,i+1,chance));
            oddsBundle.text=ColonyText("10회 중 인부 1명 이상   ","1+ worker in ten   ","10回で1人以上   ")+Percent(any);
            double food=(100-chance)*DrawCatalog.FoodPercent(tier)/100.0;
            oddsGroups[0].text=ColonyText("음식   ","Food   ","食品   ")+Percent(food);
            oddsGroups[1].text=ColonyText("강화 재료   ","Materials   ","強化素材   ")+Percent(100-chance-food);
            int row=0;
            for(int i=0;i<SupplyCatalog.Count;i++)
            {
                if(i==SupplyCatalog.FoodCount) row=0;
                bool stocked=DrawCatalog.Weight(tier,i)>0;
                oddsRows[i].gameObject.SetActive(stocked);
                if(!stocked) continue;
                UiKit.TopLeft(oddsRows[i],0,46+row++*53,580,54);
                oddsItem[i].text=SupplyCatalog.Name(i,CatalogLanguage);
                oddsEffect[i].text=SupplyCatalog.IsFood(i) ? "+"+SupplyCatalog.FoodXp(i)+" XP" :
                    SupplyCatalog.Effect(i,CatalogLanguage,"  ");
                oddsQty[i].text="×"+DrawCatalog.Quantity(tier,i);
                oddsChance[i].text=Percent(DrawCatalog.ItemPercent(tier,i,chance));
            }
            int cap=w.DrawGuarantee(0);
            string limit=left==cap ? "" : w.DrawHires==0
                ? ColonyText($"  (이후 최대 {cap}회)",$"  (then max {cap})",$"  (以降は最大{cap}回)")
                : ColonyText($"  (최대 {cap}회)",$"  (max {cap})",$"  (最大{cap}回)");
            oddsCounter.text=full ? ColonyText("인부 정원 도달 · 아이템만 지급 · 확정 횟수 유지",
                "Crew full. Only items drop. Guarantee progress is preserved.","定員のためアイテムのみ。確定までの回数は維持されます。") :
                ColonyText("기본 ","Base ","基本 ")+DrawCatalog.WorkerPercent(tier)+"%   ·   "+
                ColonyText($"{left}회 안에 인부 확정",$"Worker within {left} draws",$"あと{left}回以内に加入確定")+limit+
                ColonyText("   ·   직급·훈련 전 채굴 위력  ","   ·   Base mining power  ","   ·   役職・研修前の採掘力  ")+w.DrawStaminaRange(tier);
            oddsPolicy.text=ColonyText("첫 인부 10회 이내  ·  지층별 보급품 및 합류 확률 변동  ·  확률 반올림",
                "First hire within 10 draws. Supplies and hiring odds vary by depth. Rates rounded.",
                "初回の加入は10回以内。品物と加入率は地層別。確率は四捨五入。");
        }
    }
}
