using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // Slot i always owns the same item within its tab. Sorting moves the
        // button itself, never the ID used by its click or a pending receipt.
        private const int SupplyPageSize = SupplyCatalog.FoodCount;
        private readonly int[] supplyOrder = new int[SupplyPageSize];
        private readonly int[] displayedSupplyStock = new int[SupplyCatalog.Count];
        private readonly UiKit.UiButton[] supplyCells = new UiKit.UiButton[SupplyPageSize];
        private readonly Image[] supplyIcons = new Image[SupplyPageSize];
        private readonly RankStars[] supplyRanks = new RankStars[SupplyPageSize];
        private readonly Text[] supplyAmounts = new Text[SupplyPageSize];
        private readonly Text[] supplyYield = new Text[SupplyPageSize];
        private readonly RectTransform[] partStrips = new RectTransform[SupplyPageSize];
        private readonly Image[,] partIcons = new Image[SupplyPageSize,3];
        private readonly Text[,] partGains = new Text[SupplyPageSize,3];
        private Text supplyEmpty;
        private RectTransform supplyPanel;
        private readonly Text[] supplyParts = new Text[3];
        private UiKit.UiButton supplyFoods,supplyMaterials,supplyUse,supplyAll,supplyRecipient,supplyGrade;
        private UiKit.UiButton supplyMix;
        private UiKit.UiButton supplyBatchToggle,supplyBatchConfirm;
        private int[] supplyBatch;
        private bool supplyBatchDone;
        private GameWorld.MealPlan supplyMeal;
        private Text supplyTitle,supplyOwned,supplyHeading,supplyEffect,supplyStatus,supplyHint,supplyProgress;
        private RankStars supplyDetailRank, recipientStars;
        private Image supplyPortrait,recipientTrack,recipientFill,recipientPreview;
        private RectTransform supplyStocks;
        private int supplyId = -1;
        private RectTransform supplyGrid,recipientList;
        private readonly System.Collections.Generic.List<WorkerAgent> recipients=new System.Collections.Generic.List<WorkerAgent>();
        private WorkerAgent recipient;
        private WorkerAgent pendingPromotionReview;
        private UiKit.UiButton returnToReview;
        private bool RecipientReady => RecipientValid && recipient.Stars<GameWorld.TopStars &&
            recipient.StarXp>=w.PromotionXp(recipient);
        private int recipientPage;
        private const int RecipientsPerPage=6;
        private int confirmOverflow;
        private int lastFoodGain,lastFoodPortion;
        // Keep deliberate singles repeatable. A completed batch must not turn
        // into an active one-item purchase under a second click.
        private bool SupplyReceipt => lastFoodGain>0 && (supplyMeal!=null || lastFoodPortion>1);
        private int foodPortion=1;
        private bool ChoosingRecipient => recipientList!=null;
        private int supplyProcessed;

        private void BuildSupplies(RectTransform parent)
        {
            recipient=null;
            recipients.Clear();
            recipientList=null;
            recipientPage=confirmOverflow=lastFoodGain=0;
            foodPortion=1;
            supplyGrid=UiKit.Rect("Inventory grid",parent);
            UiKit.TopLeft(supplyGrid,0,0,764,690);
            supplyFoods=UiKit.Button(supplyGrid,null,ColonyText("음식","Food","食料"),
                Theme.F18,ButtonKind.Secondary,()=>OpenSupplyGroup(0));
            supplyFoods.Rt.name="Food supplies";
            // The tab recolors monochrome glyphs. Keep the item in its own palette.
            var bread=UiKit.Icon(supplyFoods.Rt,MineArt.DrawItem(0),30,Color.white);
            bread.transform.SetAsFirstSibling();
            var breadSlot=bread.gameObject.AddComponent<LayoutElement>();
            breadSlot.preferredWidth=breadSlot.preferredHeight=30;
            UiKit.TopLeft(supplyFoods.Rt,24,24,358,64);
            MineArt.ShiftButton(supplyFoods);
            supplyMaterials=UiKit.Button(supplyGrid,UiKit.Ic("upgrade"),ColonyText("강화 재료","Materials","強化素材"),
                Theme.F18,ButtonKind.Secondary,()=>OpenSupplyGroup(SupplyPageSize));
            supplyMaterials.Rt.name="Material supplies";
            UiKit.TopLeft(supplyMaterials.Rt,394,24,358,64);
            MineArt.ShiftButton(supplyMaterials);
            supplyEmpty=FieldText(supplyGrid,"",24,235,728,90,Theme.F24,Theme.Mid,TextAnchor.MiddleCenter);
            for (int i=0;i<SupplyPageSize;i++)
            {
                int slot=i;
                var cell=supplyCells[i]=UiKit.Blank(supplyGrid,ButtonKind.Secondary,()=>
                    ChooseSupplySlot((supplyId<SupplyPageSize ? 0 : SupplyPageSize)+slot));
                MineArt.ShiftButton(cell);
                supplyIcons[i]=UiKit.Icon(cell.Rt,MineArt.DrawItem(i,SupplyCatalog.Stars(i)),72,Color.white);
                supplyRanks[i]=RankStars.Add(cell.Rt,SupplyCatalog.Stars(i),90,21,100,20);
                cell.Label=FitStaffLine(FieldText(cell.Rt,"",90,43,134,40,Theme.F18,Color.white));
                supplyAmounts[i]=FitStaffLine(FieldText(cell.Rt,"",90,80,134,34,Theme.F15,UiKit.ActionDetail,TextAnchor.MiddleRight));
                supplyYield[i]=FitStaffLine(FieldText(cell.Rt,"",12,74,212,40,Theme.F18,UiKit.ActionGain,TextAnchor.MiddleCenter));
                supplyYield[i].horizontalOverflow=HorizontalWrapMode.Wrap;
                // Each material slot has a stable item ID even when sorted.
                // Keep iron / copper / crystal aligned with the stock row.
                int item=i+SupplyPageSize;
                var strip=partStrips[i]=UiKit.Rect("Parts per item",cell.Rt);
                for(int p=0;p<3;p++)
                {
                    int per=SupplyCatalog.Part(item,p);
                    if(per==0) continue;
                    var icon=partIcons[i,p]=UiKit.Icon(strip,MineArt.WorkshopGood(p),24,Color.white);
                    UiKit.TopLeft(icon.rectTransform,70*p,8,24,24);
                    partGains[i,p]=FieldText(strip,"+"+per,70*p+27,0,40,40,Theme.F18,UiKit.ActionGain);
                }
                cell.Apply();
            }

            var panel=supplyPanel=FieldFrame(parent,"Supply detail",774,24,426,642);
            supplyStatus=FieldText(panel,"",18,12,390,42,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            supplyBatchToggle=CareButton(panel,"Preview materials","",ToggleMaterialBatch,219,10,187,52);
            supplyPortrait=UiKit.Icon(panel,MineArt.DrawItem(0,SupplyCatalog.Stars(0)),120,Color.white);
            UiKit.TopLeft(supplyPortrait.rectTransform,26,78,120,120);
            supplyDetailRank=RankStars.Add(panel,SupplyCatalog.Stars(0),166,72,100,20);
            supplyTitle=FieldText(panel,"",166,94,240,56,Theme.F24,Theme.Bone);
            supplyOwned=FieldText(panel,"",166,150,240,42,Theme.F18,Theme.Mid);
            var effects=FieldFrame(panel,"Supply effects",20,222,386,178,true);
            supplyHeading=FieldText(effects,"",12,10,362,42,Theme.F18,Theme.Amber,TextAnchor.MiddleCenter);
            supplyEffect=FieldText(effects,"",12,52,362,112,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);

            supplyRecipient=UiKit.Button(panel,UiKit.Ic("crew"),"",Theme.F18,ButtonKind.Secondary,OpenRecipientList,false);
            supplyRecipient.Rt.name="Select recipient";
            supplyRecipient.Label.supportRichText=false;
            UiKit.TopLeft(supplyRecipient.Rt,20,410,386,60);
            MineArt.ShiftButton(supplyRecipient);
            supplyMix=CareButton(panel,"Supply mix",MixLabel(false),ToggleSupplyMeal,219,410,187,60);
            supplyMix.Tip(ColonyText("1~3성 음식 조합 미리보기","Preview a mix of 1–3 star food","星1～3の組み合わせを確認"));
            recipientStars=RankStars.Add(effects,1,20,68,100,20);
            recipientTrack=UiKit.Flat("Recipient XP track",effects,Theme.Track);
            UiKit.TopLeft(recipientTrack.rectTransform,20,105,346,12);
            recipientPreview=UiKit.Flat("Recipient XP preview",recipientTrack.transform,Theme.Amber);
            recipientFill=UiKit.Flat("Recipient XP earned",recipientTrack.transform,Theme.Positive);
            recipientTrack.raycastTarget=recipientPreview.raycastTarget=recipientFill.raycastTarget=false;
            supplyProgress=FieldText(panel,"",28,345,370,42,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);
            supplyProgress.name="Food XP";
            supplyHint=FieldText(panel,"",20,406,386,74,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            returnToReview=CareButton(panel,"Back to promotion","",ReviewRecipient,20,410,386,52);
            returnToReview.Label.supportRichText=false;
            supplyStocks=UiKit.Rect("Workshop parts on hand",panel);
            UiKit.TopLeft(supplyStocks,20,470,386,54);
            for (int p=0;p<3;p++)
            {
                var icon=UiKit.Icon(supplyStocks,MineArt.WorkshopGood(p),36,Color.white);
                UiKit.TopLeft(icon.rectTransform,1+p*130,8,36,36);
                supplyParts[p]=FieldText(supplyStocks,"",39+p*130,4,87,44,Theme.F15,Theme.Bone);
            }

            supplyUse=UiKit.Button(panel,null,"",Theme.F18,ButtonKind.Light,()=>UseSelectedSupply(false),false);
            supplyUse.Rt.name="Use supply";
            MineArt.ShiftButton(supplyUse);
            supplyAll=UiKit.Button(panel,null,"",Theme.F18,ButtonKind.Secondary,()=>UseSelectedSupply(true),false);
            supplyAll.Rt.name="Process all";
            UiKit.TopLeft(supplyAll.Rt,219,540,187,74);
            MineArt.ShiftButton(supplyAll);
            supplyGrade=CareButton(panel,"Supply grade","",ToggleGradePortion,219,540,187,74);
            supplyGrade.Rt.gameObject.SetActive(false);
            supplyBatchConfirm=CareButton(panel,"Confirm materials","",ProcessMaterialBatch,20,540,386,74);
            supplyBatchConfirm.SetKind(ButtonKind.Light);
            supplyId=-1;
            supplyProcessed=0;
            RefreshSupplies();
        }

        // A promotion review should put sources of missing parts first.
        // Compare actual per-unit yields, never invent an exchange rate.
        private bool SuppliesMissingPart(int id)
        {
            if (!RecipientReady) return false;
            for (int p=0;p<3;p++)
                if (SupplyCatalog.Part(id,p)>0 && w.GearStock(p)<w.PromotionNeed(recipient,p)) return true;
            return false;
        }

        private bool SupplyPrecedes(int id,int other)
        {
            if (SupplyCatalog.IsFood(id))
                return SupplyCatalog.FoodXp(id)>SupplyCatalog.FoodXp(other);
            bool needed=SuppliesMissingPart(id);
            if (needed!=SuppliesMissingPart(other)) return needed;
            for (int p=0;p<3;p++)
            {
                int amount=SupplyCatalog.Part(id,p), previous=SupplyCatalog.Part(other,p);
                if (amount!=previous) return amount>previous;
            }
            return false;
        }

        private int FirstSupply(int start)
        {
            int first=-1;
            for (int i=start;i<start+SupplyPageSize;++i)
                if (w.SupplyCount(i)>0 && (first<0 || SupplyPrecedes(i,first))) first=i;
            return first;
        }

        private void OpenSupplyGroup(int start)
        {
            int found=FirstSupply(start);
            SelectSupply(found>=0 ? found : start);
        }

        private void SelectSupply(int id)
        {
            if ((uint)id>=SupplyCatalog.Count) return;
            supplyBatch=null;
            supplyBatchDone=false;
            supplyMeal=null;
            lastFoodGain=confirmOverflow=0;
            foodPortion=1;
            supplyId=id;
            supplyProcessed=0;
            PaintSupplies();
        }

        private void ChooseSupplySlot(int id)
        {
            if(supplyBatch==null || supplyBatchDone) { SelectSupply(id); return; }
            if(!w.CanBatchSupply(id) || w.SupplyCount(id)==0) return;
            supplyBatch[id]=supplyBatch[id]>0 ? 0 : w.SupplyCount(id);
            PaintSupplies();
        }

        private void ToggleMaterialBatch()
        {
            if(supplyBatch!=null) { SelectSupply(supplyId); return; }
            if(SupplyCatalog.IsFood(supplyId)) return;
            supplyBatch=new int[SupplyCatalog.Count];
            supplyBatchDone=false;
            for(int id=SupplyCatalog.FoodCount;id<SupplyCatalog.Count;id++)
                if(w.CanBatchSupply(id)) supplyBatch[id]=w.SupplyCount(id);
            PaintSupplies();
        }

        private void ProcessMaterialBatch()
        {
            if(supplyBatch==null || supplyBatchDone || depot?.Page!=DepotPage.Supplies) return;
            if(w.TryProcessSupplies(supplyBatch))
            {
                // Leave the receipt in place. A second click must never
                // process the previously inspected (possibly rare) stack.
                supplyBatchDone=true;
                SaveWorkshop();
                MineAudio.Cue("forge");
            }
            else MineAudio.Cue("reject");
            PaintSupplies();
        }

        private void ToggleSupplyMeal()
        {
            if(ChoosingRecipient || !RecipientValid || !SupplyCatalog.IsFood(supplyId)) return;
            supplyMeal=supplyMeal==null ? w.PlanMeal(recipient,false) : null;
            confirmOverflow=lastFoodGain=0;
            PaintSupplies();
        }

        private void ToggleGradePortion()
        {
            if(ChoosingRecipient || !RecipientValid || !SupplyCatalog.IsFood(supplyId)) return;
            if(supplyMeal!=null)
                supplyMeal=w.PlanMeal(recipient,!supplyMeal.ToPromotion);
            else
            {
                int step=ToNextGrade(recipient,supplyId);
                foodPortion=foodPortion==1 && step>1 && w.FeedLimit(recipient,supplyId)>=step ? step : 1;
            }
            confirmOverflow=lastFoodGain=0;
            PaintSupplies();
        }

        private void UseSelectedSupply(bool all)
        {
            if (ChoosingRecipient || supplyBatch!=null) return;
            if(SupplyCatalog.IsFood(supplyId))
            {
                if(!RecipientValid) return;
                if(RecipientReady)
                {
                    ReviewRecipient();
                    return;
                }
                if(SupplyReceipt) return;
                if(supplyMeal!=null)
                {
                    if(!w.FeedMeal(recipient,supplyMeal))
                    {
                        supplyMeal=null;
                        MineAudio.Cue("reject");
                    }
                    else
                    {
                        lastFoodGain=supplyMeal.Gain;
                        foodPortion=1;
                        SaveWorkshop();
                        MineAudio.Cue("meal");
                    }
                    PaintSupplies();
                    return;
                }
                if(w.FeedLimit(recipient,supplyId)<foodPortion) return;
                int gain=w.PreviewFoodXp(recipient,supplyId,foodPortion);
                if(gain<=0) return;
                int overflow=SupplyCatalog.FoodXp(supplyId)*foodPortion-gain;
                if(overflow>0 && confirmOverflow!=overflow)
                {
                    lastFoodGain=0;
                    confirmOverflow=overflow;
                    PaintSupplies();
                    return;
                }
                confirmOverflow=lastFoodGain=0;
                int previousFoodXp=recipient.StarXp;
                if(w.FeedWorker(recipient,supplyId,foodPortion))
                {
                    lastFoodGain=recipient.StarXp-previousFoodXp;
                    lastFoodPortion=foodPortion;
                    foodPortion=1;
                    SaveWorkshop();
                    MineAudio.Cue("meal");
                }
                else MineAudio.Cue("reject");
                PaintSupplies();
                return;
            }
            int quantity=all ? displayedSupplyStock[supplyId] : 1;
            if (all && w.SupplyCount(supplyId)!=quantity)
            {
                PaintSupplies();
                return;
            }
            if (!w.UseSupply(supplyId,quantity))
            {
                PaintSupplies();
                MineAudio.Cue("reject");
                return;
            }
            supplyProcessed=quantity;
            SaveWorkshop();
            PaintSupplies();
            MineAudio.Cue("forge");
        }

        private void ReviewRecipient()
        {
            if(!RecipientReady || !ResumesOpen || DrawShowing || ChoosingRecipient) return;
            // The depot hides the office. Wait for it to seat any new hires
            // before focusing the worker, never an old list slot.
            pendingPromotionReview=recipient;
            CloseResumes();
        }

        private void OpenPendingPromotion()
        {
            var worker=pendingPromotionReview;
            pendingPromotionReview=null;
            for(int i=0;i<officeActors.WaitingCount;i++)
            {
                if(officeActors.WaitingAt(i)!=worker) continue;
                ShowStaffCard(i, false);
                if(StaffOpen && selectedStaff==worker) ReviewRank();
                return;
            }
        }

        private bool RecipientValid => recipient!=null && !recipient.Dismissing && !recipient.Dismissed && w.Crew.Get(recipient.Id)==recipient;

        private void OpenRecipientList()
        {
            if(ChoosingRecipient) { HideRecipientList(); return; }
            if(!SupplyCatalog.IsFood(supplyId)) return;
            recipients.Clear();
            foreach(var a in w.Crew.Workers)
                if(!a.Dismissing && !a.Dismissed) recipients.Add(a);
            if(recipients.Count==0) return;
            recipientPage=Mathf.Max(0,recipients.IndexOf(recipient))/RecipientsPerPage;
            foodPortion=1;
            supplyMeal=null;
            confirmOverflow=lastFoodGain=0;
            supplyGrid.gameObject.SetActive(false);
            DrawRecipientPage();
        }

        private void HideRecipientList()
        {
            if(!ChoosingRecipient) return;
            recipientList.gameObject.SetActive(false);
            Object.Destroy(recipientList.gameObject);
            recipientList=null;
            supplyGrid.gameObject.SetActive(true);
            PaintSupplies();
        }

        private string RecipientNeed(WorkerAgent a)
        {
            if(w.Grade(a)==w.GradeCap(a))
            {
                if(a.Stars==GameWorld.TopStars) return ColonyText("최고 등급","Max grade","最高等級");
                return w.CanPromote(a) ? ColonyText("승진 가능","Ready to promote","昇進可能")
                    : ColonyText("등급 달성","Grade complete","等級達成");
            }
            int left=GameWorld.XpPerGrade-w.GradeXp(a);
            return ColonyText($"다음 등급까지 {left} XP",$"{left} XP to next grade",$"次の等級まで {left} XP");
        }

        private void DrawRecipientPage()
        {
            if(ChoosingRecipient)
            {
                recipientList.gameObject.SetActive(false);
                Object.Destroy(recipientList.gameObject);
            }
            var list=recipientList=UiKit.Rect("Recipients",depot.Supplies);
            UiKit.TopLeft(list,24,24,728,642);
            FieldText(list,ColonyText("인부 선택","Choose worker","作業員を選択"),2,0,308,62,Theme.F24,Theme.Amber);
            int pages=(recipients.Count+RecipientsPerPage-1)/RecipientsPerPage;
            FieldText(list,(recipientPage+1)+" / "+pages,395,0,92,62,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            void Nav(string name,string text,int x,int width,bool on,UnityEngine.Events.UnityAction action)
            {
                var b=UiKit.Button(list,null,text,Theme.F18,ButtonKind.Secondary,action,false);
                b.Rt.name=name;
                UiKit.TopLeft(b.Rt,x,0,width,62);
                MineArt.ShiftButton(b);
                b.SetInteractable(on);
            }
            Nav("Recipient previous","<",330,60,recipientPage>0,()=>{ --recipientPage; DrawRecipientPage(); });
            Nav("Recipient next",">",492,60,recipientPage+1<pages,()=>{ ++recipientPage; DrawRecipientPage(); });
            Nav("Cancel recipient",ColonyText("취소","Cancel","キャンセル"),576,152,true,HideRecipientList);
            int offset=recipientPage*RecipientsPerPage;
            for(int i=0;i<RecipientsPerPage && offset+i<recipients.Count;i++)
            {
                var a=recipients[offset+i];
                bool current=recipient==a;
                var card=UiKit.Blank(list,ButtonKind.Secondary,()=>
                {
                    recipient=a;
                    HideRecipientList();
                });
                card.Rt.name="Recipient "+a.Id;
                UiKit.TopLeft(card.Rt,i%2*370,84+i/2*189,358,176);
                MineArt.ShiftButton(card);
                var sprite=MinerPortrait.Standing(a.Variant,a.Stars);
                UiKit.TopLeft(UiKit.Icon(card.Rt,sprite,96,Color.white).rectTransform,14,40,96,96);
                RankStars.Add(card.Rt,a.Stars,125,20,90,18);
                var ink=UiKit.ActionInk;
                FieldText(card.Rt,JobTitle(a.Stars),218,10,122,38,Theme.F15,ink,TextAnchor.MiddleRight);
                var name=FieldText(card.Rt,a.Name(loc.IsKorean),125,43,217,36,Theme.F18,ink);
                name.supportRichText=false;
                FieldText(card.Rt,GradeFraction(a),125,81,113,34,Theme.F15,UiKit.ActionDetail);
                int gain=w.PreviewFoodXp(a,supplyId,1);
                string preview=gain>0 ? "+"+gain+" XP" : "";
                FieldText(card.Rt,preview,239,81,103,34,Theme.F15,UiKit.ActionGain,TextAnchor.MiddleRight);
                FieldText(card.Rt,RecipientNeed(a),125,121,217,37,Theme.F15,ink);
                card.SetCardSelected(current);
            }
            PaintSupplies();
        }

        private void RefreshSupplies()
        {
            if (supplyTitle==null) return;
            supplyBatch=null;
            supplyBatchDone=false;
            supplyMeal=null;
            foodPortion=1;
            lastFoodGain=confirmOverflow=0;
            HideRecipientList();
            // The depot is built before any draw. When coming back to it,
            // prefer a usable item over the empty placeholder from opening.
            supplyProcessed=0;
            if (supplyId<0 || w.SupplyCount(supplyId)==0)
            {
                supplyId=FirstSupply(0);
                if (supplyId<0) supplyId=Mathf.Max(0,FirstSupply(SupplyPageSize));
            }
            PaintSupplies();
        }

        // A grant may arrive while this page is open. Leave an existing
        // preview tied to its original quote instead of spending new stock.
        private void RefreshSupplyStock()
        {
            for(int id=0;id<displayedSupplyStock.Length;id++)
            {
                if(displayedSupplyStock[id]==w.SupplyCount(id)) continue;
                if(ChoosingRecipient) DrawRecipientPage();
                else PaintSupplies();
                return;
            }
        }

        private int SupplyUsage(int id) => supplyBatch!=null ? supplyBatch[id] : supplyMeal?.Count(id) ?? 0;

        private void PlaceSupply(int i,int position,int columns)
        {
            bool wide=columns==1;
            int width=(728+10)/columns-10;
            var slot=supplyCells[i];
            UiKit.TopLeft(slot.Rt,24+(position%columns)*(width+10),106+(position/columns)*143,width,130);
            int size=wide ? 72 : 48;
            UiKit.TopLeft(supplyIcons[i].rectTransform,wide ? 20 : 14,wide ? 29 : 18,size,size);
            UiKit.TopLeft(slot.Label.rectTransform,wide ? 106 : 72,wide ? 21 : 36,wide ? 226 : width-84,40);
            UiKit.TopLeft(supplyRanks[i].rectTransform,wide ? 106 : 72,wide ? 76 : 14,wide ? 100 : 80,wide ? 20 : 16);
            UiKit.TopLeft(supplyAmounts[i].rectTransform,wide ? 210 : 154,wide ? 69 : 5,wide ? 115 : width-166,34);
            UiKit.TopLeft(supplyYield[i].rectTransform,wide ? 338 : 12,wide ? 28 : 75,wide ? 370 : width-24,wide ? 74 : 40);
            UiKit.TopLeft(partStrips[i],wide ? 418 : (width-210)/2,wide ? 45 : 75,210,40);
        }

        private int PaintSupplyGrid(bool food)
        {
            int foods=0,materials=0,visible=0,eligible=0;
            for(int id=0;id<displayedSupplyStock.Length;id++)
            {
                int count=displayedSupplyStock[id]=w.SupplyCount(id);
                if(count<=0) continue;
                if(SupplyCatalog.IsFood(id)) ++foods;
                else ++materials;
            }
            supplyFoods.SetText(ColonyText($"음식  {foods}종",$"Food  ({foods})",$"食料  {foods}種"));
            supplyMaterials.SetText(ColonyText($"강화 재료  {materials}종",$"Materials  ({materials})",$"強化素材  {materials}種"));
            supplyFoods.SetSelected(food,true);
            supplyMaterials.SetSelected(!food,true);
            int start=food ? 0 : SupplyPageSize;
            bool batch=supplyBatch!=null, receipt=batch ? supplyBatchDone : supplyMeal!=null && lastFoodGain>0;
            for (int i=0;i<SupplyPageSize;++i)
            {
                int id=start+i;
                // Completed multi-item transactions retain their signed
                // receipt until dismissed, including stacks just depleted.
                bool show=displayedSupplyStock[id]>0 || (receipt && SupplyUsage(id)>0);
                supplyCells[i].Rt.gameObject.SetActive(show);
                if(!show) continue;
                int at=visible++;
                while(at>0 && SupplyPrecedes(id,supplyOrder[at-1]))
                {
                    supplyOrder[at]=supplyOrder[at-1];
                    --at;
                }
                supplyOrder[at]=id;
            }

            int columns=visible<=4 ? 1 : visible<=8 ? 2 : 3;
            for (int position=0;position<visible;position++)
            {
                int id=supplyOrder[position],i=id-start;
                PlaceSupply(i,position,columns);
                var slot=supplyCells[i];
                slot.Rt.name="Supply "+id;
                slot.SetText(SupplyCatalog.Name(id,CatalogLanguage));
                int count=displayedSupplyStock[id], used=SupplyUsage(id);
                if(!food && count>0 && w.CanBatchSupply(id)) ++eligible;
                bool enabled=!batch || receipt || w.CanBatchSupply(id);
                slot.SetInteractable(enabled);
                slot.SetCardSelected((batch || supplyMeal!=null) ? !receipt && used>0 : supplyId==id);
                supplyAmounts[i].text=used>0 && receipt ? "−"+UiFmt.Count(used) :
                    used>0 && used<=count ? UiFmt.Count(count)+" → "+UiFmt.Count(count-used) :
                    "× "+UiFmt.Count(count);
                supplyAmounts[i].color=enabled ? UiKit.ActionDetail : UiKit.MutedInk;
                int stars=SupplyCatalog.Stars(id);
                supplyRanks[i].Set(stars);
                supplyIcons[i].sprite=MineArt.DrawItem(id,stars);
                partStrips[i].gameObject.SetActive(!food);
                supplyYield[i].gameObject.SetActive(food);
                if(!food)
                {
                    // Rare materials sit on a dark, disabled card during batch preview.
                    for(int p=0;p<3;p++)
                    {
                        if(partGains[i,p]==null) continue;
                        partGains[i,p].color=enabled ? UiKit.ActionGain : UiKit.MutedInk;
                        partIcons[i,p].color=enabled ? Color.white : UiKit.MutedIcon;
                    }
                    continue;
                }
                int xp=SupplyCatalog.FoodXp(id);
                string benefit="+"+xp+" XP";
                if(columns==1 && count>1)
                {
                    string total=((long)count*xp).ToString("N0",CultureInfo.InvariantCulture);
                    benefit+="\n"+ColonyText($"총 {total} XP",$"{total} XP total",$"合計 {total} XP");
                }
                supplyYield[i].text=benefit;
            }
            supplyEmpty.gameObject.SetActive(visible==0);
            if(visible==0)
                supplyEmpty.text=food ? ColonyText("보관 중인 음식이 없어요.","No food in storage.","保管中の食料はありません。") :
                    ColonyText("가공할 재료가 없어요.","No materials to process.","加工できる素材はありません。");
            return eligible;
        }

        private string MaterialYield(int id,int count)
        {
            if(count<=1) return SupplyCatalog.Effect(id,CatalogLanguage,"\n");
            string lines="";
            for(int p=0;p<3;p++)
            {
                int unit=SupplyCatalog.Part(id,p);
                if(unit==0) continue;
                string name=p==0 ? ColonyText("철재","Iron","鉄材") :
                    p==1 ? ColonyText("구리","Copper","銅") : ColonyText("수정","Crystal","水晶");
                if(lines.Length>0) lines+="\n";
                lines+=name+"  +"+unit+"   /   +"+((long)count*unit).ToString("N0",CultureInfo.InvariantCulture);
            }
            return lines;
        }

        private void PaintSupplies()
        {
            if (supplyTitle==null) return;
            bool food=SupplyCatalog.IsFood(supplyId);
            if(!food || !RecipientValid) supplyMeal=null;
            bool mixed=supplyMeal!=null;
            bool batch=supplyBatch!=null;
            string language=CatalogLanguage;
            if(!batch && !mixed && lastFoodGain==0 && supplyProcessed==0 && w.SupplyCount(supplyId)==0)
            {
                int next=FirstSupply(food ? 0 : SupplyPageSize);
                if(next>=0)
                {
                    supplyId=next;
                    foodPortion=1;
                    confirmOverflow=0;
                }
            }
            int eligible=PaintSupplyGrid(food);
            bool empty=supplyEmpty.gameObject.activeSelf && !batch && !mixed && lastFoodGain==0 && supplyProcessed==0;
            bool showPanel=!empty || RecipientReady || ChoosingRecipient;
            supplyPanel.gameObject.SetActive(showPanel);
            if(supplyEmpty.gameObject.activeSelf) UiKit.TopLeft(supplyEmpty.rectTransform,24,235,showPanel ? 728 : 1176,90);
            if(!showPanel) return;
            supplyStatus.text=food ? ColonyText("인부 훈련","Worker training","作業員訓練")
                : ColonyText("공방 재료","Workshop material","工房素材");
            supplyStatus.color=Theme.Amber;
            bool offerBatch=batch || eligible>=2;
            supplyBatchToggle.Rt.gameObject.SetActive(offerBatch);
            supplyBatchConfirm.Rt.gameObject.SetActive(batch);
            supplyUse.Rt.gameObject.SetActive(!batch);
            UiKit.TopLeft(supplyStatus.rectTransform,18,12,offerBatch ? 192 : 390,42);
            if(offerBatch)
            {
                supplyStatus.text=ColonyText("공방 재료","Materials","工房素材");
                supplyBatchToggle.SetText(!batch ? ColonyText("모아 가공","Batch preview","まとめて加工") :
                    supplyBatchDone ? ColonyText("목록으로","Back","一覧へ") : ColonyText("취소","Cancel","キャンセル"));
            }
            supplyDetailRank.Set(SupplyCatalog.Stars(supplyId));
            supplyPortrait.sprite=MineArt.DrawItem(supplyId,SupplyCatalog.Stars(supplyId));
            supplyTitle.text=SupplyCatalog.Name(supplyId,language);
            int n=w.SupplyCount(supplyId);
            supplyOwned.text="× "+n.ToString("N0",CultureInfo.InvariantCulture);
            supplyDetailRank.gameObject.SetActive(!mixed && !batch);
            if(mixed)
            {
                supplyPortrait.sprite=UiKit.Ic("backpack");
                supplyTitle.text=MixLabel(false);
                supplyOwned.text=MealRange+"    ×"+supplyMeal.Quantity;
            }
            supplyStocks.gameObject.SetActive(!food);
            bool reviewing=!food && RecipientReady;
            returnToReview.Rt.gameObject.SetActive(reviewing && (!batch || supplyBatchDone));
            supplyHint.gameObject.SetActive(!reviewing || (batch && !supplyBatchDone));
            supplyAll.Rt.gameObject.SetActive(!food && !batch && n>1);
            supplyGrade.Rt.gameObject.SetActive(false);
            supplyRecipient.Rt.gameObject.SetActive(food);
            supplyMix.Rt.gameObject.SetActive(false);
            supplyProgress.gameObject.SetActive(food);
            recipientTrack.gameObject.SetActive(false);
            recipientStars.gameObject.SetActive(false);
            supplyUse.Rt.name="Use supply";
            UiKit.TopLeft(supplyUse.Rt,20,540,food || n<=1 ? 386 : 187,74);
            UiKit.TopLeft(supplyHint.rectTransform,20,food ? 472 : 406,386,64);
            supplyHint.color=Theme.Mid;
            if(food)
            {
                PaintRecipient(n);
            }
            else
            {
                supplyHeading.text=n>1 ? ColonyText("1개  /  전부","One  /  All","1個  /  全て") :
                    ColonyText("1개 가공","Per item","1個加工");
                UiKit.TopLeft(supplyEffect.rectTransform,12,52,362,112);
                supplyEffect.alignment=TextAnchor.MiddleCenter;
                supplyEffect.text=MaterialYield(supplyId,n);
                supplyUse.SetInteractable(w.CanUseSupply(supplyId));
                for(int p=0;p<3;p++)
                {
                    int stock=w.GearStock(p), need=reviewing ? w.PromotionNeed(recipient,p) : 0;
                    supplyParts[p].text=UiFmt.Count(stock)+(need>0 ? "/"+need : "");
                    supplyParts[p].color=need==0 ? Theme.Bone : stock<need ? Theme.Danger : Theme.Positive;
                }
                if(reviewing)
                    returnToReview.SetText(recipient.Name(loc.IsKorean)+ColonyText("   ·   승진 심사로","   ·   Review","   ·   昇進審査へ"));
                if(batch) { PaintMaterialBatch(); return; }
                if(empty)
                {
                    // A worker can still return to the promotion review
                    // even with nothing left to process.
                    supplyTitle.text=ColonyText("공방 재고","Workshop stock","工房在庫");
                    supplyPortrait.sprite=UiKit.Ic("backpack");
                    supplyDetailRank.gameObject.SetActive(false);
                    supplyOwned.text="";
                    supplyHeading.text=ColonyText("승진 재료","Promotion parts","昇進素材");
                    supplyEffect.text=ColonyText("보유량 / 필요량","In stock / Required","所持数 / 必要数");
                    supplyUse.Rt.gameObject.SetActive(false);
                    return;
                }
                supplyUse.SetText(ColonyText("1개 가공","Process one","1 個加工"));
                supplyAll.SetText(ColonyText("전부 가공 ","Process all ","全て加工 ")+"×"+UiFmt.Count(n));
                supplyAll.SetInteractable(n>1 && w.CanUseSupply(supplyId,n));
                supplyHint.text=supplyProcessed>0
                    ? ColonyText(supplyProcessed+"개 가공 완료  ·  공방 재고",
                        "Processed "+supplyProcessed+"  ·  Workshop stock",supplyProcessed+" 個加工済み  ·  工房在庫")
                    : ColonyText("공방 재고","Workshop stock","工房在庫");
                supplyHint.color=supplyProcessed>0 ? Theme.Positive : Theme.Mid;
            }
        }

        private void PaintMaterialBatch()
        {
            long total=0,iron=0,copper=0,crystal=0;
            int types=0;
            for(int id=SupplyCatalog.FoodCount;id<supplyBatch.Length;id++)
            {
                long n=supplyBatch[id];
                if(n==0) continue;
                ++types;
                total+=n;
                iron+=n*SupplyCatalog.Part(id,0);
                copper+=n*SupplyCatalog.Part(id,1);
                crystal+=n*SupplyCatalog.Part(id,2);
            }
            string Number(long n) => n.ToString("N0",CultureInfo.InvariantCulture);
            string amount=Number(total);
            supplyPortrait.sprite=UiKit.Ic("backpack");
            supplyTitle.text=ColonyText("1~3성 재료","1–3 star parts","星1～3の素材");
            supplyOwned.text=ColonyText(types+"종  ·  "+amount+"개",types+" types  ·  ×"+amount,types+"種  ·  "+amount+"個");
            supplyHeading.text=supplyBatchDone ? ColonyText("가공 완료","Processed","加工済み")
                : ColonyText("가공 시 획득","Parts to receive","加工で獲得");
            supplyEffect.text=ColonyText("철재  +","Iron  +","鉄材  +")+Number(iron)+"\n"+
                ColonyText("구리  +","Copper  +","銅  +")+Number(copper)+"\n"+
                ColonyText("수정  +","Crystal  +","水晶  +")+Number(crystal);
            bool ready=!supplyBatchDone && w.CanProcessSupplies(supplyBatch);
            supplyBatchConfirm.SetInteractable(ready);
            supplyBatchConfirm.SetText(supplyBatchDone ? ColonyText("가공 완료","Processed","加工済み") :
                ColonyText(amount+"개 가공","Process "+amount,amount+"個加工"));
            supplyHint.text=supplyBatchDone ? ColonyText("가공 후 공방 재고","Updated workshop stock","加工後の工房在庫") :
                !ready && total>0 ? ColonyText("재고를 확인하고 품목을 줄여 주세요.","Check stock or select fewer items.","在庫を確認して品数を減らしてください。") :
                ColonyText("왼쪽 재료를 눌러 추가하거나 뺄 수 있어요.","Click an item to include or exclude it.","左の素材を押して追加・除外できます。");
        }

        private void PaintRecipient(int count)
        {
            var a=RecipientValid ? recipient : null;
            bool hasWorkers=w.Crew.ActiveCount>0;
            bool choosing=ChoosingRecipient;
            bool mixed=supplyMeal!=null;
            bool preview=mixed && lastFoodGain==0;
            int perItem=SupplyCatalog.FoodXp(supplyId);
            int step=a==null ? 0 : ToNextGrade(a,supplyId);
            bool portion=!choosing && step>1 && w.FeedLimit(a,supplyId)>=step;
            if(!portion || foodPortion!=step) foodPortion=1;
            int gain=mixed ? supplyMeal.Gain : a==null ? 0 : w.PreviewFoodXp(a,supplyId,foodPortion);
            bool canFeed=a!=null && !choosing && !SupplyReceipt && (mixed || count>0) && gain>0;
            bool canMix=!choosing && CanMixFood(a);
            bool showMix=mixed || canMix;
            supplyMix.Rt.gameObject.SetActive(showMix);
            supplyMix.SetText(MixLabel(mixed));
            supplyMix.SetInteractable(mixed || canMix);
            UiKit.TopLeft(supplyRecipient.Rt,20,410,showMix ? 187 : 386,60);
            if(mixed && canMix)
            {
                supplyGrade.Rt.gameObject.SetActive(true);
                supplyGrade.SetText(supplyMeal.ToPromotion ? MealGoal(false) : ColonyText("최대 미리보기","Preview max","最大を確認"));
                UiKit.TopLeft(supplyUse.Rt,20,540,187,74);
            }
            else if(!mixed && portion)
            {
                supplyGrade.Rt.gameObject.SetActive(true);
                supplyGrade.SetText(foodPortion>1 ? ColonyText("1개로 변경","Select one","1個に変更") :
                    ColonyText("다음 등급까지","To next grade","次の等級まで"));
                UiKit.TopLeft(supplyUse.Rt,20,540,187,74);
            }
            supplyRecipient.Rt.gameObject.SetActive(!choosing);
            supplyRecipient.SetText(a==null ? ColonyText("인부 선택","Choose worker","作業員を選択") :
                ColonyText("인부 변경","Change worker","作業員を変更"));
            supplyRecipient.SetInteractable(hasWorkers);
            supplyRecipient.SetKind(a==null && hasWorkers && count>0 ? ButtonKind.Light : ButtonKind.Secondary);
            supplyUse.SetText(confirmOverflow>0 ? ColonyText("소멸 확인","Accept loss","余剰分を破棄") :
                ColonyText($"{foodPortion}개 먹이기",$"Feed {foodPortion}",$"{foodPortion}個与える"));
            if(SupplyReceipt) supplyUse.SetText(ColonyText("훈련 완료","Trained","訓練完了"));
            else if(preview) supplyUse.SetText(ColonyText("훈련 +","Train +","訓練 +")+gain+" XP");
            supplyUse.SetInteractable(canFeed);
            supplyHeading.text=ColonyText($"한 개당 +{perItem} XP",$"+{perItem} XP per item",$"1個で +{perItem} XP");
            bool selected=!choosing && a!=null;
            UiKit.TopLeft(supplyEffect.rectTransform,selected?126:12,selected?53:66,selected?240:362,50);
            supplyEffect.alignment=selected ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
            supplyEffect.supportRichText=false;
            supplyEffect.text=choosing ? ColonyText("왼쪽에서 인부 선택","Choose a worker on the left","左から作業員を選択") :
                a!=null ? a.Name(loc.IsKorean) : ColonyText("총 ","Total ","合計 ")+
                    ((long)count*perItem).ToString("N0",CultureInfo.InvariantCulture)+" XP";
            supplyProgress.text="";
            supplyHint.text="";
            if(choosing)
            {
                supplyHint.text=ColonyText("인부를 선택해도 음식은 그대로 남아요.","Selecting a worker uses no food.","選択だけでは食料を消費しません。");
                return;
            }
            if(a==null)
            {
                if(!hasWorkers) supplyHint.text=ColonyText("인부가 합류하면 먹일 수 있어요.","A worker needs to join first.","作業員が加入すると使えます。");
                else if(count==0) supplyHint.text=ColonyText("보관 중인 음식이 없어요.","None in storage.","在庫がありません。");
                return;
            }
            int target=w.PromotionXp(a);
            bool max=a.Stars==GameWorld.TopStars && a.StarXp>=target;
            supplyStatus.text=preview ? MealSummary(supplyMeal) : mixed ?
                ColonyText("조합 훈련 완료","Training complete","組み合わせ訓練完了") :
                ColonyText($"한 개당 +{perItem} XP",$"+{perItem} XP per item",$"1個で +{perItem} XP");
            supplyHeading.text=GradeFraction(a);
            recipientStars.gameObject.SetActive(true);
            recipientStars.Set(a.Stars);
            recipientTrack.gameObject.SetActive(true);
            int points=w.GradeXp(a);
            float Width(int xp) => Mathf.Round(346f*Mathf.Clamp01(xp/(float)GameWorld.XpPerGrade));
            UiKit.TopLeft(recipientFill.rectTransform,0,0,Width(points),12);
            UiKit.TopLeft(recipientPreview.rectTransform,0,0,Width(points+(canFeed && lastFoodGain==0 ? gain : 0)),12);
            int next=ProjectedGrade(a,a.StarXp+gain);
            if(lastFoodGain>0)
                supplyProgress.text=(max ? "MAX" : GradeText(w.Grade(a))+"   ·   "+GradeAmount(points))+"  (+"+lastFoodGain+")";
            else if(max) supplyProgress.text=RecipientNeed(a);
            else if(canFeed && next>w.Grade(a))
                supplyProgress.text=GradeText(w.Grade(a))+" → "+ProjectedTraining(a,a.StarXp+gain);
            else if(canFeed)
                supplyProgress.text=points+" → "+GradeAmount(points+gain);
            else supplyProgress.text=GradeAmount(points);
            if(max || a.StarXp>=target)
            {
                if(!max)
                {
                    supplyUse.Rt.name="Review recipient";
                    supplyUse.SetText(ColonyText("승진 심사 보기","Review promotion","昇進審査を見る"));
                    supplyUse.SetInteractable(true);
                }
                supplyHint.text=max ? ColonyText("다른 인부를 선택하세요.","Choose a different worker.","別の作業員を選択してください。") :
                    w.CarryXp(a)>0 ? CarryMessage(w.CarryXp(a)) : ColonyText("최대 등급 달성","Grade complete","等級達成");
                supplyHint.color=Theme.Amber;
                return;
            }
            if(SupplyReceipt)
            {
                supplyHint.text=portion || mixed ? RecipientNeed(a) :
                    ColonyText("계속하려면 음식을 선택하세요.","Choose food to continue.","続けるには食料を選択してください。");
                return;
            }
            if(!mixed && count==0)
            {
                supplyHint.text=ColonyText("이 음식은 모두 사용했어요.","None of this food left.","この食料は残っていません。");
                return;
            }
            int excess=mixed ? 0 : perItem*foodPortion-gain;
            int retained=a.StarXp+gain-target;
            if(excess>0)
            {
                supplyHint.color=Theme.Amber;
                supplyHint.text=ColonyText($"최고 등급 한도  ·  초과 {excess} XP 소멸",
                    $"Grade cap  ·  {excess} excess XP will be lost",$"最高等級  ·  余剰 {excess} XP 消滅");
            }
            else if(retained>0) supplyHint.text=CarryMessage(retained);
            else if(next>w.Grade(a) && lastFoodGain==0)
                supplyHint.text=StatComparison(a,w.Grade(a),next,StaffStat.Mining);
            else supplyHint.text=RecipientNeed(a);
        }
    }
}
