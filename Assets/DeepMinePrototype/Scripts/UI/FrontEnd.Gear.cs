using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private static readonly StaffGear[] StaffTools = { StaffGear.Pick, StaffGear.Survey, StaffGear.Cart };
        private readonly UiKit.UiButton[] toolSlots = new UiKit.UiButton[3];
        private readonly Text[] toolState = new Text[3], toolStock = new Text[3];
        private readonly Image[] toolArt = new Image[3];
        private RectTransform personalBench, toolMaterials, masterPlaque;
        private UiKit.UiButton rosterTab, personalTab, gearBack, gearForward, craftTool, equipTool;
        private UiKit.UiButton nextUpgrade;
        private Text toolName, toolRole, toolEffect, toolCredit, toolProgress, toolStatus, toolRank;
        private Text gearWorkerName, gearWorkerIndex, wearing, toolExperience, masterCount;
        private Text toolProof, toolProofProgress;
        private UiKit.Bar masteryGauge;
        private MinerPortrait gearPortrait;
        private int benchWorkerId, benchVariant;
        private StaffGear benchTool;
        private float toolAge;

        private string PersonalGearTitle => ColonyText("개인 장비","Worker gear","個人装備");

        private string ToolTitle(StaffGear gear) => gear switch
        {
            StaffGear.Pick => ColonyText("굴진 곡괭이","Tunnel pick","掘進つるはし"),
            StaffGear.Survey => ColonyText("탐맥등","Prospecting lamp","探鉱ランプ"),
            StaffGear.Cart => ColonyText("집하 수레","Collection cart","集荷トロッコ"),
            _ => ColonyText("기본 장비","Standard kit","基本装備")
        };

        private string GearDuty(StaffGear gear) => gear switch
        {
            StaffGear.Pick => ColonyText("갱도 개척","Tunneling","坑道開拓"),
            StaffGear.Survey => ColonyText("광석 탐색","Prospecting","鉱石探し"),
            StaffGear.Cart => ColonyText("동료 짐 운반","Crew pickup","仲間の荷物を運搬"),
            _ => ColonyText("일반 채굴","Mining","通常採掘")
        };

        private string ToolGrade(int rank) => rank == 0 ? ColonyText("미제작","Not crafted","未製作")
            : rank == 3 ? ColonyText("3강  ·  명인","Rank 3  ·  Master","3強  ·  名人")
            : ColonyText(rank + "강","Rank " + rank,rank + "強");

        private void OpenStaffGear()
        {
            if (!StaffOpen || selectedStaff == null) return;
            benchWorkerId = selectedStaff.Id;
            HideStaffCard(false);
            OpenWorkshop();
        }

        private void BuildGearBench(RectTransform frame)
        {
            UiKit.UiButton Tab(string key, string label, string icon, int x, UnityEngine.Events.UnityAction click)
            {
                var tab = UiKit.Button(frame,UiKit.Ic(icon),label,Theme.F18,ButtonKind.Secondary,click);
                tab.Rt.name = key;
                UiKit.TopLeft(tab.Rt,x,-66,236,58);
                MineArt.ShiftButton(tab);
                return tab;
            }
            personalTab = Tab("Personal gear",PersonalGearTitle,"pickaxe",30,() => ShowBenchPage(false));
            rosterTab = Tab("Gear roster",ColonyText("장비 명부","Gear roster","装備一覧"),"crew",276,() => ShowBenchPage(true));
            BuildGearRoster(frame);
            personalBench = UiKit.Rect("Equipment page",frame);
            UiKit.TopLeft(personalBench,0,0,1168,534);
            nextUpgrade = UiKit.Button(frame,UiKit.Ic("chevron_right"),"",Theme.F18,
                ButtonKind.Secondary,NextUpgrade);
            nextUpgrade.Rt.name = "Next upgrade";
            nextUpgrade.Icon.rectTransform.SetAsLastSibling();
            UiKit.TopLeft(nextUpgrade.Rt,858,-66,274,58);
            MineArt.ShiftButton(nextUpgrade);
            var inset = FieldFrame(personalBench,"Gear owner",30,30,428,146);
            gearBack = StaffArrow(inset,"Gear previous",true,12,48,() => StepGearWorker(-1));
            gearForward = StaffArrow(inset,"Gear next",false,366,48,() => StepGearWorker(1));
            gearPortrait = MinerPortrait.Place(inset,0,Vector2.zero,new Vector2(106,24),1,96);
            gearWorkerIndex = FieldText(inset,"",158,14,200,30,Theme.F15,Theme.Mid);
            gearWorkerName = FieldText(inset,"",158,44,200,48,Theme.F24,Theme.Bone);
            gearWorkerName.supportRichText = false;
            wearing = FieldText(inset,"",158,94,200,34,Theme.F15,Theme.Positive);
            gearWorkerName.horizontalOverflow = wearing.horizontalOverflow = HorizontalWrapMode.Wrap;
            gearWorkerName.verticalOverflow = wearing.verticalOverflow = VerticalWrapMode.Truncate;
            wearing.name="Worn equipment";
            for (int i=0;i<StaffTools.Length;i++)
            {
                var item = StaffTools[i];
                var slot = toolSlots[i] = UiKit.Blank(personalBench,ButtonKind.Secondary,() => SelectTool(item));
                slot.Rt.name = "Gear " + item;
                UiKit.TopLeft(slot.Rt,30,192+i*114,428,102);
                MineArt.ShiftButton(slot);
                var icon = toolArt[i] = UiKit.Icon(slot.Rt,MineArt.StaffTool(item,1),75,Color.white);
                UiKit.TopLeft(icon.rectTransform,12,13,102,75);
                slot.Label = FieldText(slot.Rt,ToolTitle(item),126,10,195,42,Theme.F24,Color.white);
                toolState[i] = FieldText(slot.Rt,"",126,54,196,34,Theme.F15,UiKit.ActionDetail);
                toolState[i].name = "State "+item;
                BuildGradePlate(slot.Rt,i);
                slot.Apply();
            }

            toolName = FieldText(personalBench,"",486,25,402,52,Theme.F32,Theme.Bone);
            toolRank = FieldText(personalBench,"",890,28,242,46,Theme.F24,Theme.Amber,TextAnchor.MiddleRight);
            toolRole = FieldText(personalBench,"",486,79,646,38,Theme.F18,Theme.Bone);
            toolEffect = FieldText(personalBench,"",486,118,646,36,Theme.F18,Theme.Positive);

            var record = trainingRecord = FieldFrame(personalBench,"Tool record",486,164,646,125);
            BuildGearReceipt();
            toolExperience = FieldText(record,"",18,8,440,38,Theme.F18,Theme.Bone);
            toolExperience.supportRichText = false;
            toolProgress = FieldText(record,"",464,8,164,38,Theme.F18,Theme.Amber,TextAnchor.MiddleRight);
            masteryGauge = UiKit.MakeBar(record,Theme.Positive);
            MineArt.ShiftGauge(masteryGauge);
            UiKit.TopLeft(UiKit.BarRect(masteryGauge),18,51,610,12);
            toolCredit = FieldText(record,"",18,70,610,44,Theme.F15,Theme.Mid);
            toolProof = FieldText(record,"",18,70,440,44,Theme.F18,Theme.Bone);
            toolProof.supportRichText = false;
            toolProofProgress = FieldText(record,"",464,70,164,44,Theme.F18,Theme.Amber,TextAnchor.MiddleRight);

            toolMaterials = UiKit.Rect("Gear materials",personalBench);
            UiKit.TopLeft(toolMaterials,486,305,646,82);
            string[] names = { ColonyText("철재","Iron","鉄材"),ColonyText("구리","Copper","銅"),
                ColonyText("수정","Crystal","水晶") };
            for (int i=0;i<3;i++)
            {
                var cell = FieldFrame(toolMaterials,names[i],i*218,0,210,82);
                var icon = UiKit.Icon(cell,MineArt.WorkshopGood(i),48,Color.white);
                UiKit.TopLeft(icon.rectTransform,12,16,48,48);
                FieldText(cell,names[i],66,6,134,32,Theme.F15,Theme.Bone,TextAnchor.MiddleCenter);
                toolStock[i] = FieldText(cell,"",62,34,140,40,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);
            }
            masterPlaque = FieldFrame(personalBench,"Master record",486,305,646,82);
            masterArt=UiKit.Icon(masterPlaque,null,50,Color.white);
            UiKit.TopLeft(masterArt.rectTransform,10,16,68,50);
            masterCount = FieldText(masterPlaque,"",82,5,548,34,Theme.F18,Theme.Amber);
            masterCount.supportRichText = false;
            FieldText(masterPlaque,ColonyText("다른 인부는 이 장비를 절반의 실적으로 2강까지 올릴 수 있어요.",
                "Other workers need half the progress to reach rank 2 with this tool.",
                "他の作業員はこの装備の2強に必要な実績が半分になります。"),
                82,40,548,32,Theme.F15,Theme.Bone);
            toolStatus = FieldText(personalBench,"",486,393,646,46,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            toolStatus.name = "Gear action status";
            equipTool = UiKit.Button(personalBench,null,"",Theme.F18,ButtonKind.Secondary,ToggleTool);
            equipTool.Rt.name = "Equip gear";
            UiKit.TopLeft(equipTool.Rt,486,448,202,72);
            MineArt.ShiftButton(equipTool);
            craftTool = UiKit.Button(personalBench,UiKit.Ic("coin"),"",Theme.F18,ButtonKind.Light,MakeTool,false);
            craftTool.Rt.name = "Craft gear";
            // In the master state this button also shows a player-given name.
            craftTool.Label.supportRichText = false;
            craftTool.Label.resizeTextForBestFit = true;
            craftTool.Label.resizeTextMinSize = Theme.F15;
            craftTool.Label.resizeTextMaxSize = Theme.F18;
            UiKit.TopLeft(craftTool.Rt,700,448,432,72);
            MineArt.ShiftButton(craftTool);
        }

        private static bool AvailableForGear(WorkerAgent a) => a != null && !a.Dismissing && !a.Dismissed;

        // The depot is only reachable from the office. A matching item can
        // contribute to the recipe without necessarily covering every cost.
        private bool CanProcessMissingPart(WorkerAgent owner)
        {
            if (!StageResumesOpen) return false;
            for (int part=0; part<3; part++)
            {
                if (w.GearStock(part)>=w.GearPart(owner,benchTool,part)) continue;
                for (int id=SupplyCatalog.FoodCount; id<SupplyCatalog.Count; id++)
                    if (SupplyCatalog.Part(id,part)>0 && w.CanUseSupply(id)) return true;
            }
            return false;
        }

        private void SelectBench()
        {
            var a=w.Crew.Get(benchWorkerId);
            if (!AvailableForGear(a)) { StepGearWorker(1); return; }
            ShowGearWorker(a);
        }

        private void StepGearWorker(int delta)
        {
            int count = w.Crew.Count;
            var current = w.Crew.Get(benchWorkerId);
            int at = current == null ? -1 : w.Crew.Workers.IndexOf(current);
            for (int i=0;i<count;i++)
            {
                at = (at+count+delta)%count;
                var a = w.Crew.Workers[at];
                if (!AvailableForGear(a)) continue;
                ShowGearWorker(a);
                return;
            }
            // A shift can finish while the workshop is open.
            personalBench.gameObject.SetActive(false);
            gearRoster.gameObject.SetActive(false);
            nextUpgrade.SetInteractable(false);
        }

        // Count each worker once, even if several stored tools can advance.
        // Prefer the tool in use, then look for another eligible tool.
        private StaffGear ReadyTool(WorkerAgent worker)
        {
            bool Ready(StaffGear item)
            {
                int rank = w.GearLevel(worker,item);
                return (rank == 1 || rank == 2) && w.CanMakeGear(worker,item);
            }
            if (!AvailableForGear(worker)) return StaffGear.None;
            var worn = worker.EquippedGear;
            if (worn!=StaffGear.None && Ready(worn)) return worn;
            foreach (var item in StaffTools)
                if (item!=worn && Ready(item)) return item;
            return StaffGear.None;
        }

        private void NextUpgrade()
        {
            var team = w.Crew.Workers;
            int at = team.IndexOf(w.Crew.Get(benchWorkerId));
            for (int offset=1;offset<=team.Count;offset++)
            {
                var worker = team[(at+offset)%team.Count];
                var ready = ReadyTool(worker);
                if (ready == StaffGear.None) continue;
                benchWorkerId = worker.Id;
                benchVariant = -1;
                SelectTool(ready);
                return;
            }
            RefreshWorkshop();
        }

        private void ShowGearWorker(WorkerAgent a)
        {
            benchWorkerId = a.Id;
            benchVariant = -1;
            SelectTool(a.EquippedGear == StaffGear.None ? StaffGear.Pick : a.EquippedGear);
        }

        private void SelectTool(StaffGear tool)
        {
            benchTool = tool;
            ShowBenchPage(false);
        }

        private void ToggleTool()
        {
            var a = w.Crew.Get(benchWorkerId);
            if (!AvailableForGear(a)) return;
            if (w.EquipGear(a,a.EquippedGear == benchTool ? StaffGear.None : benchTool))
            {
                toolAge = 0;
                ClearGearReceipt();
                SaveWorkshop();
            }
            RefreshWorkshop();
        }

        private void MakeTool()
        {
            var a = w.Crew.Get(benchWorkerId);
            if (!AvailableForGear(a)) return;
            int prior=w.GearLevel(a,benchTool);
            bool plan = prior>=3;
            if (plan ? w.CycleGearPlan(a,benchTool) : w.MakeGear(a,benchTool))
            {
                toolAge = 0;
                if(plan) ClearGearReceipt();
                else ShowGearReceipt(prior);
                MineAudio.Cue(plan ? "click" : "forge");
                SaveWorkshop();
            }
            else MineAudio.Cue("reject");
            RefreshWorkshop();
        }

        private string PlanTitle(WorkerAgent a)
        {
            int plan = w.GearPlan(a,benchTool);
            if (benchTool == StaffGear.Pick)
            {
                toolRole.text = ColonyText("지정한 방향부터 파고, 막히면 다른 길을 개척해요.",
                    "Digs in the chosen direction first, then tries another route.",
                    "指定方向を優先し、進めない場合は別の道を開きます。");
                return plan switch
                {
                    1 => ColonyText("왼쪽 개척","Dig left","左へ開拓"),
                    2 => ColonyText("오른쪽 개척","Dig right","右へ開拓"),
                    _ => ColonyText("아래로 굴진","Dig down","下へ掘進")
                };
            }
            if (benchTool == StaffGear.Survey)
            {
                var ore = plan==0 ? null : w.GearPriorityOre(a);
                if (ore == null) return ColonyText("고가 광석 우선","High value first","高価な鉱石を優先");
                toolRole.text = ColonyText("지정한 광석을 먼저 찾고, 없으면 다른 광석을 캐요.",
                    "Seeks the chosen ore first, then mines other deposits.",
                    "指定した鉱石を優先し、なければ他の鉱石を採掘します。");
                return PriorityOreName(ore) + ColonyText(" 우선"," first","を優先");
            }
            var mate = plan==0 ? null : w.GearPartner(a);
            if (mate == null) return ColonyText("자동 집하","Auto pickup","自動集荷");
            toolRole.text = ColonyText("지정한 동료의 짐을 먼저 받고, 없으면 다른 짐을 실어요.",
                "Collects from the chosen worker first, then from other miners.",
                "指定した仲間から優先的に集荷し、なければ他の仲間から受け取ります。");
            return mate.Name(loc.IsKorean) + ColonyText(" 우선"," first","を優先");
        }

        private string PriorityOreName(MaterialDef ore)
        {
            string key = "material." + ore.Key;
            return loc.Has(key) ? loc.T(key) : ore.Name(loc.IsKorean);
        }

        private string GoldEffect() => benchTool switch
        {
            StaffGear.Pick => ColonyText("채굴 속도 +12%","Mining speed +12%","採掘速度 +12%"),
            StaffGear.Survey => ColonyText("배낭 용량 +15%","Capacity +15%","積載量 +15%"),
            _ => ColonyText("운반 속도 +25%","Haul speed +25%","運搬速度 +25%")
        };

        private string GoldTask(WorkerAgent worker, int marks)
        {
            if (marks>=2) return ColonyText("장비를 바꿔도 각인 효과 유지",
                "Bonus stays active across tools","装備を替えても刻印効果は継続");
            if (marks==0) return benchTool switch
            {
                StaffGear.Pick => ColonyText("왼쪽과 오른쪽을 각각 지정해 굴진",
                    "Set left and right, dig both ways","左右をそれぞれ指定して掘進"),
                StaffGear.Survey => ColonyText("광석 2종을 각각 지정해 채굴",
                    "Target and mine two ore types","鉱石を2種指定して採掘"),
                _ => ColonyText("동료 2명을 각각 지정해 짐 배송",
                    "Choose and deliver for two miners","仲間を2人指定して荷物を配達")
            };
            long first = w.GearFirstMark(worker,benchTool);
            if (benchTool == StaffGear.Pick)
                return first == 1 ? ColonyText("왼쪽 완료  ·  오른쪽 지정 후 굴진",
                    "Left done  ·  Set right and dig","左は達成  ·  右を指定して掘進")
                    : ColonyText("오른쪽 완료  ·  왼쪽 지정 후 굴진",
                        "Right done  ·  Set left and dig","右は達成  ·  左を指定して掘進");
            if (benchTool == StaffGear.Survey)
            {
                var ore = first>0 && first<=byte.MaxValue ? w.Defs.Materials.Get((byte)first) : null;
                string label = ore==null ? ColonyText("광석 1종","First ore","鉱石1種") : PriorityOreName(ore);
                return label + ColonyText(" 완료  ·  다른 광석 지정 후 채굴",
                    " done  ·  Set and mine a new ore","達成  ·  他の鉱石を指定して採掘");
            }
            var partner = first>0 && first<=int.MaxValue ? w.Crew.Get((int)first) : null;
            string name = partner?.Name(loc.IsKorean) ?? ColonyText("동료 1명","First miner","仲間1人");
            return name + ColonyText(" 완료  ·  다른 동료 지정 후 배송",
                " done  ·  Serve a new miner","達成  ·  他の仲間を指定して配達");
        }

        private void TickGearBench(float dt)
        {
            if (!personalBench.gameObject.activeSelf) return;
            TickGearReceipt(dt);
            if (toolAge >= .3f) return;
            toolAge = DeviceSettings.ReduceMotion ? .3f : Mathf.Min(.3f,toolAge+dt);
            float lift = Mathf.Round(8*Mathf.Sin(Mathf.PI*toolAge/.3f));
            for (int i=0;i<3;i++)
                toolArt[i].rectTransform.anchoredPosition = new Vector2(12,-13+(StaffTools[i]==benchTool?lift:0));
        }

        private void RefreshGearBench()
        {
            var a = w.Crew.Get(benchWorkerId);
            if (!AvailableForGear(a)) { StepGearWorker(1); return; }
            if (benchVariant != a.Variant || gearPortrait.Stars!=a.Stars)
            {
                gearPortrait.Show(a.Variant,a.Stars);
                benchVariant = a.Variant;
            }
            int index = 0, count = 0, ready = 0;
            foreach (var worker in w.Crew.Workers)
            {
                if (!AvailableForGear(worker)) continue;
                ++count;
                if (worker == a) index=count;
                if (ReadyTool(worker)!=StaffGear.None) ++ready;
            }
            nextUpgrade.SetText(ColonyText("강화 가능 " + ready + "명","Ready  " + ready,"強化可能 " + ready + "人"));
            nextUpgrade.SetInteractable(ready>0);
            nextUpgrade.Rt.gameObject.SetActive(ready>0);
            rosterTab.SetInteractable(count>1);
            if (gearRoster.gameObject.activeSelf)
            {
                PaintGearRoster(count);
                return;
            }
            gearWorkerIndex.text = (count>1 ? index+" / "+count+"    " : "")+JobTitle(a.Stars);
            gearWorkerName.text = a.Name(loc.IsKorean);
            var currentGear = a.EquippedGear;
            string currentTool = ToolTitle(currentGear) + (currentGear == StaffGear.None ? "" : " +" + w.GearRank(a,currentGear));
            wearing.text = currentTool;
            gearBack.SetInteractable(count>1);
            gearForward.SetInteractable(count>1);
            for (int i=0;i<StaffTools.Length;i++)
            {
                var tool = StaffTools[i];
                int grade = w.GearLevel(a,tool);
                bool current = tool == benchTool;
                bool equipped = a.EquippedGear == tool;
                toolArt[i].sprite = MineArt.StaffTool(tool,grade);
                toolSlots[i].SetCardSelected(current);
                PaintGradePlate(i,grade);
                bool engraved = grade==3 && w.GearMarks(a,tool)==2;
                string state = grade==0 ? GearDuty(tool) : equipped
                    ? ColonyText("착용 중","Equipped","装備中") : ColonyText("보관 중","Stored","保管中");
                if(engraved) state += ColonyText("  ·  금장","  ·  Gold","  ·  金の刻印");
                else if(grade==3) state += ColonyText("  ·  명인","  ·  Master","  ·  名人");
                else if(grade>0 && w.CanMakeGear(a,tool)) state+=ColonyText("  ·  강화 가능","  ·  Ready","  ·  強化可");
                toolState[i].text = state;
                toolState[i].color = equipped ? UiKit.ActionGain : current ? UiKit.ActionInk : UiKit.ActionDetail;
            }
            int rank = w.GearLevel(a,benchTool);
            bool worn = a.EquippedGear == benchTool;
            bool master = rank >= 3;
            toolName.text = ToolTitle(benchTool);
            toolRank.text = ToolGrade(rank);
            toolRank.color=rank==0 ? Theme.Mid : Theme.Amber;
            DescribeTool(rank);

            int progress = master ? w.GearMarks(a,benchTool) : w.GearXP(a,benchTool);
            int need = master ? 2 : w.GearNeed(a,benchTool);
            int total = w.GearTotal(a,benchTool);
            string mentor = rank == 1 ? w.GearMentor(a,benchTool) : "";
            toolExperience.text = rank switch
            {
                0 => ColonyText("제작 후 실적 기록","Earn progress after crafting","製作後に実績を記録"),
                1 => !string.IsNullOrEmpty(mentor) ? mentor +
                    ColonyText("의 전수  ·  2강 실적 절반","  ·  Mentor  ·  Rank 2 target halved","の指導  ·  2強の条件半減")
                    : ColonyText("2강 실적","Rank 2 progress","2強の実績"),
                2 => ColonyText("명인 실적  ·  송유관 설치 후","Mastery after pipe installation","名人の実績  ·  パイプ設置後"),
                _ => (progress>=need ? ColonyText("금장 각인  ·  ","Gold mark  ·  ","金の刻印  ·  ")
                    : ColonyText("금장 보상  ·  ","Gold bonus  ·  ","刻印の報酬  ·  ")) + GoldEffect()
            };
            toolProgress.text = rank == 0 ? "" :
                UiFmt.Count(progress) + " / " + UiFmt.Count(need);
            toolProgress.color = master || progress<need ? Theme.Amber : Theme.Positive;
            masteryGauge.FillImage.color = master ? Theme.Amber : Theme.Positive;
            masteryGauge.Set(need>0 ? (float)progress/need : 0f);
            int proof = rank>=2 ? w.GearProof(a,benchTool) : 0;
            int proofNeed = rank>=2 ? w.GearProofNeed(benchTool) : 0;
            toolCredit.gameObject.SetActive(rank<2);
            toolProof.gameObject.SetActive(rank>=2);
            toolProofProgress.gameObject.SetActive(rank>=2);
            if (master)
            {
                toolProof.text = GoldTask(a,progress);
                toolProofProgress.text = ColonyText("누적 ","Total ","累計 ") + UiFmt.Count(total);
                toolProofProgress.color = Theme.Mid;
            }
            else if (rank==2)
            {
                toolProof.text = benchTool switch
                {
                    StaffGear.Pick => ColonyText("서로 다른 구역 개척  ·  4 m 단위",
                        "Distinct 4 m sections opened","異なる区画の開拓  ·  4 m単位"),
                    StaffGear.Survey => ColonyText("채굴한 광석의 종류",
                        "Distinct ore types mined","採掘した鉱石の種類"),
                    _ => ColonyText("동료의 짐을 집하장까지 배송",
                        "Coworker loads delivered","集荷場へ届けた仲間の荷物")
                };
                toolProofProgress.text = UiFmt.Count(proof) + " / " + UiFmt.Count(proofNeed);
                toolProofProgress.color = proof>=proofNeed ? Theme.Positive : Theme.Amber;
            }

            bool stocked = true;
            masterPlaque.gameObject.SetActive(master);
            toolMaterials.gameObject.SetActive(!master);
            if (master)
            {
                masterArt.sprite=MineArt.StaffTool(benchTool,rank);
                string record = benchTool switch
                {
                    StaffGear.Pick => ColonyText(proof+"구역 개척",proof+" sections",proof+"区画開拓"),
                    StaffGear.Survey => ColonyText("광석 "+proof+"종",proof+" ores","鉱石"+proof+"種"),
                    _ => ColonyText("동료 짐 "+proof+"회",proof+" deliveries","仲間の荷物"+proof+"回")
                };
                masterCount.text = gearWorkerName.text + "  ·  " + ToolTitle(benchTool) +
                    ColonyText(" 명인"," master","の名人") + "  ·  " + record;
            }
            else
            {
                for (int i=0;i<3;i++)
                {
                    int have = w.GearStock(i);
                    int cost = w.GearPart(a,benchTool,i);
                    toolStock[i].text = cost==0 ? "—"
                        : UiFmt.Count(have) + " / " + UiFmt.Count(cost);
                    toolStock[i].color = cost==0 ? Theme.Mid : have>=cost ? Theme.Positive : Theme.Amber;
                    if (have<cost) stocked = false;
                }
            }
            long price = w.GearPrice(a,benchTool);
            bool canCraft = !master && w.CanMakeGear(a,benchTool);
            bool canPlan = master && w.CanCycleGearPlan(a,benchTool);
            bool canEquip = rank>0 && w.CanEquipGear(a,worn ? StaffGear.None : benchTool);
            equipTool.SetInteractable(canEquip);
            bool replacing = !worn && currentGear != StaffGear.None;
            equipTool.SetText(worn ? ColonyText("장착 해제","Unequip","外す") :
                replacing && rank > 0 ? ColonyText("교체","Swap","交換") : ColonyText("장착","Equip","装備"));
            bool offerEquip = canEquip && !worn;
            equipTool.SetKind(offerEquip ? ButtonKind.Light : ButtonKind.Secondary);
            craftTool.SetKind(offerEquip ? ButtonKind.Buy : ButtonKind.Light);
            craftTool.SetText(master ? PlanTitle(a) :
                (rank==0 ? ColonyText("제작 후 장착","Craft & equip","製作して装備") :
                    ColonyText("강화","Upgrade","強化")) + "   " + UiFmt.Money(price));
            craftTool.SetIcon(UiKit.Ic(master ? "chevron_right" : "coin"));
            craftTool.SetInteractable(canCraft || canPlan);

            toolStatus.color = canCraft || canPlan ? Theme.Positive : Theme.Mid;
            if (w.DispatchRun && w.DispatchOnly && (a.StageOut || w.ReturningToPost))
                toolStatus.text = ColonyText("복귀 후 사무실에서 장비를 손볼 수 있어요.",
                    "Return to the office to work on gear.","帰還後に事務所で装備を整えられます。");
            else if (master && !worn && !canPlan)
                toolStatus.text = ColonyText("사무실에서 장착 후 우선 업무 변경",
                    "Equip at the office to change priority.","事務所で装備後、優先作業を変更");
            else if (master && benchTool==StaffGear.Cart && !canPlan)
                toolStatus.text = ColonyText("함께 채굴할 동료가 있어야 먼저 짐을 받을 인부를 고를 수 있어요.",
                    "Add a miner to the crew to choose who gets picked up first.",
                    "採掘する仲間がいると、集荷を優先する相手を選べます。");
            else if (master)
                toolStatus.text = ColonyText("우선 대상이 없으면 다른 업무를 진행합니다.",
                    "Other work continues if no target is available.","対象がなければ別の仕事をします。");
            else if (w.DispatchRun && w.DispatchOnly && !worn)
                toolStatus.text = ColonyText("파견 중에는 착용 장비만 강화 가능",
                    "On shift, upgrade equipped tools only.","派遣中は装備中の道具のみ強化可能");
            else if (rank==2 && !w.OilPipeInstalled)
                toolStatus.text = ColonyText("1 km 유전에 송유관을 설치하면 명인 실적이 쌓여요.",
                    "Install the 1 km oil pipe to start earning mastery.","1 km の油田にパイプを設置すると名人の実績を記録できます。");
            else if (rank==2 && (proof<proofNeed || progress<need) && worn)
                toolStatus.text = proof<proofNeed && progress>=need
                    ? ColonyText("실적을 채웠어요. 남은 명인 과제를 완성하세요.",
                        "Progress complete. Finish this tool's field task.","実績達成。残りの名人課題を達成しましょう。")
                    : toolCredit.text;
            else if ((progress<need && rank>0) || (rank==2 && proof<proofNeed))
                toolStatus.text = worn ? "" : ColonyText("장착 후 실적 누적",
                    "Equip to earn progress.","装備後に実績を記録");
            else if (!stocked)
            {
                toolStatus.color = Theme.Amber;
                toolStatus.text = CanProcessMissingPart(a)
                    ? loc.T("stage.resumes") + ColonyText(" → 보관함 → 강화 재료에서 가공",
                        " → Inventory → Materials → Process"," → 保管庫 → 強化素材で加工")
                    : ColonyText("광물 입고 시 재료 획득",
                        "Deliver ore to collect parts.","鉱石の入庫で材料を獲得");
            }
            else if (!w.Wallet.CanAfford(price))
            {
                string gap = UiFmt.Money(price-w.Wallet.BalanceCents);
                toolStatus.color = Theme.Amber;
                toolStatus.text = ColonyText(gap+" 부족",gap+" short",gap+" 不足");
            }
            else if (rank==0 && replacing)
                toolStatus.text = currentTool + "  →  " + ToolTitle(benchTool) +
                    ColonyText(" +1   ·   기존 장비는 보관됩니다"," +1   ·   Current tool kept"," +1   ·   元の装備は保管されます");
            else toolStatus.text = ""; // The enabled button states the action and its cost.
        }

        private void DescribeTool(int rank)
        {
            string Step(int n,int step,string unit) => rank==0 || rank>=3 || receiptTime>0
                ? (Mathf.Max(1,rank)*step+n) + unit
                : (rank*step+n) + unit + " → " + ((rank+1)*step+n) + unit;
            if (benchTool == StaffGear.Cart)
            {
                toolRole.text = w.ContinuousMining
                    ? ColonyText("인부 짐 수거 · 내 배낭은 절반부터",
                        "Crew pickup + your pack at 50%", "仲間の荷物と自分のリュック（半分から）を集荷")
                    : ColonyText("동료 광물 수거 → 집하장 배송",
                        "Crew pickup → Delivery to depot","仲間の鉱石を集荷 → 集荷場へ配達");
                toolEffect.text = ColonyText("집하 ","Stops ","集荷 ") + Step(0,1,"") +
                    ColonyText("    적재 ","    Load ","    積載 ") + "×" + Step(1,1,"") +
                    ColonyText("    운반 속도 +","    Haul +","    運搬速度 +") + Step(0,20,"%");
                toolCredit.text = ColonyText("배송 +1   ·   동료 짐 포함 시 실적 +2, 구리 +1 추가",
                    "Delivery +1   ·   Crew cargo adds +2 progress, +1 copper",
                    "配達 +1   ·   仲間の荷物で実績 +2、銅 +1 を追加");
            }
            else
            {
                bool pick = benchTool == StaffGear.Pick;
                toolRole.text = pick
                    ? ColonyText("아래로 굴진 → 바닥에서 좌우 개척",
                        "Dig down → Open side tunnels at the bottom","下に掘る → 底で左右に開拓")
                    : ColonyText("주변의 고가 광석 우선 채굴",
                        "Prioritizes nearby high-value ore","周囲の高価な鉱石を優先採掘");
                toolEffect.text = ColonyText("탐색 범위   ","Search range   ","探索範囲   ") +
                    Mathf.Max(1,rank)*2 + " m";
                if (rank>0 && rank<3 && receiptTime<=0)
                    toolEffect.text+="    →    "+ToolGrade(rank+1)+"   "+(rank+1)*2+" m";
                if (pick && w.ContinuousMining)
                    toolEffect.text += ColonyText("   ·   경암 추가 시간 −","   ·   Rock delay −","   ·   硬岩の追加時間 −") +
                        Step(0,GameWorld.PickReliefPercent(1),"%");
                toolCredit.text = pick
                    ? ColonyText("채굴 +1   ·   하방 굴진이나 바닥 개척 시 추가 실적 +2, 철재 +1",
                        "Mining +1   ·   Digging down or along the floor adds 2 progress and 1 iron",
                        "採掘 +1   ·   下掘りや底の開拓で実績 +2、鉄材 +1 を追加")
                    : ColonyText("채굴 +1   ·   광석을 캐면 추가 실적 +2, 수정 +1",
                        "Mining +1   ·   Finding ore adds 2 progress and 1 crystal",
                        "採掘 +1   ·   鉱石の採掘で実績 +2、水晶 +1 を追加");
            }
        }
    }
}
