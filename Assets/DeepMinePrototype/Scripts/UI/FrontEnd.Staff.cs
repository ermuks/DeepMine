using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private sealed class TrainingRow
        {
            internal Text Level, Current, Next;
            internal Image Back, Stripe;
            internal Color Rest;
            internal UiKit.UiButton Train;
            internal long Price;
            internal int Count;
        }

        private readonly TrainingRow[] trainingRows = new TrainingRow[5];
        private TrainingRow justTrained;
        private float trainingFeedbackUntil;
        private readonly List<WorkerAgent> staff = new List<WorkerAgent>();
        private const int StaffPerPage = 10;
        private const int StaffWidth = 1260, StaffHeight = 800, StaffPageTop = 224;
        private int staffIndex, staffPage;
        private WorkerAgent selectedStaff;
        private RectTransform staffRoot, staffStats, staffRoster;
        private CanvasGroup staffFade;
        private MenuMinerGraphic staffHero;
        private UiKit.UiButton staffDirectory, staffPrev, staffNext, staffFavorite;
        private WorkerStar staffStar;
        private Text staffName, staffTrait, staffSpecialty, staffQuirk, staffCount, staffMoney, staffNumber;
        private InputField staffEdit;
        private bool staffEditing, staffBatch, staffMaxChosen;
        private UiKit.UiButton staffSingle,staffMaximum;
        private Text staffGearTitle;
        private Image staffGearArt;
        private bool StaffShiftHeld => !staffEditing && Keyboard.current != null &&
            (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
        private bool StaffBatchRequested => staffMaxChosen || StaffShiftHeld;
        private Vector2 staffFrom;
        private float staffStartScale, staffTime;

        public bool StaffOpen => staffRoot != null;
        internal WorkerAgent SelectedStaff => selectedStaff;

        private void BuildStaff()
        {
            officeActors.Connect(officeTargets, officePan, OpenStaff);
        }

        private void OpenStaff(int slot) => ShowStaffCard(slot, true);

        private void BuildCrewLauncher()
        {
            manageCrew = UiKit.Blank(officeControls, ButtonKind.Primary, OpenCrewDirectory);
            var root = manageCrew.Rt;
            root.name = "Manage crew";
            PlaceCrewLauncher(ShowWorkshopLauncher);
            var icon = UiKit.Icon(root, UiKit.Ic("crew"), 36, Color.white);
            UiKit.TopLeft(icon.rectTransform, 14, 12, 36, 36);
            manageCrew.Label = FieldText(root, ColonyText("인부 관리", "Manage", "人員管理"),
                54, 4, 108, 50, Theme.F18, Color.white, TextAnchor.MiddleCenter);
            var total = UiKit.Rect("Headcount", root);
            UiKit.TopLeft(total, 166, 10, 110, 40);
            MineArt.ShiftInset(total).raycastTarget = false;
            hubCrewCount = FieldText(total, UiFmt.Count(w.Crew.ActiveCount), 4, 0, 102, 40, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            hubCrewCount.name = "Crew total";
            MineArt.ShiftButton(manageCrew);
            manageCrew.SetInteractable(displayedCrew > 0);
        }

        private void PlaceCrewLauncher(bool workshop) =>
            UiKit.TopLeft(manageCrew.Rt, Theme.Edge + (workshop ? 260 : 0), 106, 290, 62);

        private void OpenCrewDirectory()
        {
            if (!StageHubOpen || StaffOpen || officeActors == null || officeActors.WaitingCount == 0) return;
            // Start in the part of a long lounge the player is looking at, without a sweep to slot zero.
            float centre = (hud.LogicalSize.x * .5f - officeRoom.anchoredPosition.x) / officeRoom.localScale.x;
            int slot = 0;
            float nearest = float.MaxValue;
            for (int i = 0; i < officeActors.WaitingCount; ++i)
            {
                float distance = Mathf.Abs(officeActors.FeetAt(i).x - centre);
                if (distance >= nearest) continue;
                nearest = distance;
                slot = i;
            }
            ShowStaffCard(slot, true);
            if (StaffOpen && staff.Count > 1) ToggleStaffRoster();
        }

        private void ShowStaffCard(int slot, bool playOpen)
        {
            if (stageBusy || StagePageOpen || host.MenuOpen || SystemOpen || ConfirmOpen || ColonyMapOpen ||
                hud.Panels.Open != PanelId.None || officePan.Dragging) return;
            var worker = officeActors.WaitingAt(slot);
            if (worker == null) return;
            staff.Clear();
            foreach (var a in w.Crew.Workers)
                if (!a.Dismissing && !a.Dismissed) staff.Add(a);
            int index = staff.IndexOf(worker);
            if (index < 0) return;

            UiTooltip.Press();
            staffTime = 0;
            staffFrom = officeRoom.anchoredPosition;
            staffStartScale = officeRoom.localScale.x;
            officeControls.gameObject.SetActive(false);
            SetOfficeTargetsActive(false);
            staffRoot = OfficeLayer("Staff profile", layer);
            UiKit.OwnCanvas(staffRoot, true);

            var shade = UiKit.WindowShade("Office shade", staffRoot);
            staffFade = shade.gameObject.AddComponent<CanvasGroup>();

            var card = UiKit.Rect("Employee card", shade.transform);
            UiKit.Center(card, 0, 0, StaffWidth, StaffHeight);
            MineArt.WindowPlate(card, 96).raycastTarget = true;
            BuildStaffPortrait(card);
            BuildTrainingCard(card, shade);
            staffHero = OfficeLayer("Worker in focus", staffRoot).gameObject.AddComponent<MenuMinerGraphic>();
            ShowStaff(index);
            TickStaff(0);
            if (playOpen) MineAudio.Cue("open");
        }

        private bool TickStaff(float dt)
        {
            if (!StaffOpen) return false;
            if (officeActors == null || selectedStaff == null || selectedStaff.Dismissing ||
                w.Crew.Get(selectedStaff.Id) != selectedStaff)
            {
                CloseStaff();
                return false;
            }
            // uGUI normally consumes Return first. A keyboard routed directly through
            // the Input System can still have an active field here. Deselect through
            // uGUI so the pending IME syllable is appended before onEndEdit.
            var keyboard = Keyboard.current;
            if (staffEditing && staffEdit.isFocused && keyboard != null &&
                (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                EventSystem.current.SetSelectedGameObject(null);
            if (staffBatch != StaffBatchRequested) UpdateTraining();
            if (staffStats.gameObject.activeInHierarchy) PaintTrainingFocus();
            staffTime += dt;
            float t = DeviceSettings.ReduceMotion ? 1f : Mathf.Clamp01(staffTime / .32f);
            float ease = 1f - Mathf.Pow(1f - t, 3);
            staffFade.alpha = Mathf.Min(1f, t * 1.5f);
            staffFade.interactable = t >= .55f;
            officeActors.Tick(-1);
            // Zoom the actual room beneath the card. The selected ant's foot
            // coordinates do not change even when it was walking at click time.
            float scale = Mathf.Lerp(staffStartScale, Mathf.Max(14f / officeActors.WorkerDot, staffStartScale * 1.14f), ease);
            Vector2 anchor = hud.LogicalSize * .5f + new Vector2(-414, StaffHeight * .5f - 478);
            officeRoom.localScale = new Vector3(scale, scale, 1);
            var desired = Vector2.Lerp(staffFrom, anchor - officeActors.FocusFeet * scale, ease);
            // At the noticeboard the camera reaches the end of the painted wall.
            // The portrait can finish the trip to the card without exposing a void.
            var camera = new Vector2(
                Mathf.Clamp(desired.x, hud.LogicalSize.x - RoomSize.x * scale, AnnexWidth * scale),
                Mathf.Clamp(desired.y, hud.LogicalSize.y - (RoomSize.y + 126) * scale, 125 * scale));
            officeRoom.anchoredPosition = camera;
            DressWing();
            officeActors.ProjectFocus((desired - camera) / scale);
            return true;
        }

        private void CloseStaff() => HideStaffCard(true);

        private void HideStaffCard(bool playBack)
        {
            if (!StaffOpen) return;
            CommitStaffName();
            if (officeActors != null)
            {
                officeActors.Unfocus();
                officeControls.gameObject.SetActive(true);
                SetOfficeTargetsActive(true);
                PlaceOffice(officePan.Fraction);
            }
            staffRoot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(staffRoot.gameObject);
            staffRoot = staffRoster = null;
            staffPromotion = staffFood = null;
            staffMeal = null;
            staffHero = null;
            staffFavorite = null;
            staffStar = null;
            selectedStaff = null;
            staff.Clear();
            RefreshHubSales();
            if (playBack) MineAudio.Cue("back");
        }

        private static Text StaffLine(RectTransform parent, string value, int size, Color color, TextAnchor alignment,
            float x, float y, float width, float height)
        {
            var line = UiKit.Line(parent, value, size, color, alignment);
            line.supportRichText = false;
            UiKit.TopLeft(line.rectTransform, x, y, width, height);
            return line;
        }

        private static UiKit.UiButton StaffArrow(RectTransform parent, string name, bool back, float x, float y, Action press)
        {
            var arrow = UiKit.IconButton(parent, UiKit.Ic("chevron_right"), 50, 24, ButtonKind.Secondary, () => press());
            MineArt.ShiftButton(arrow);
            arrow.Rt.name = name;
            if (back) arrow.Icon.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            UiKit.TopLeft(arrow.Rt, x, y, 50, 50);
            return arrow;
        }

        private void BuildStaffPortrait(RectTransform card)
        {
            var inset = UiKit.Rect("Portrait well", card);
            UiKit.TopLeft(inset, 22, 22, 388, 542);
            MineArt.ShiftInset(inset);
            staffNumber = StaffLine(inset, "", Theme.F18, Theme.Amber, TextAnchor.MiddleLeft, 24, 14, 145, 40);
            staffTrait = StaffLine(inset, "", Theme.F15, Theme.Positive, TextAnchor.MiddleRight, 150, 14, 214, 40);
            UiKit.TopStrip(UiKit.Divider(inset).rectTransform, 24, 24, 60, 2);
            // A shadow at the point where the projected boots come to rest.
            var shadow = UiKit.Flat("Footing", inset, new Color32(8, 8, 18, 173));
            UiKit.TopLeft(shadow.rectTransform, 99, 449, 190, 12);
            staffPrev = StaffArrow(inset, "Staff previous", true, 24, 470, () => StepStaff(-1));
            staffNext = StaffArrow(inset, "Staff next", false, 314, 470, () => StepStaff(1));
            staffCount = StaffLine(inset, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter, 82, 470, 224, 50);
            staffFavorite = UiKit.Button(card, null, ColonyText("즐겨찾기", "Favorite", "お気に入り"),
                Theme.F18, ButtonKind.Secondary, ToggleStaffFavorite);
            staffFavorite.Rt.name = "Staff favorite";
            MineArt.ShiftButton(staffFavorite);
            UiKit.TopLeft(staffFavorite.Rt, 22, 576, 188, 60);
            var badge = UiKit.Rect("Favorite star", staffFavorite.Rt);
            badge.SetAsFirstSibling();
            var size = badge.gameObject.AddComponent<LayoutElement>();
            size.preferredHeight = size.preferredWidth = 30;
            staffStar = badge.gameObject.AddComponent<WorkerStar>();
            staffStar.raycastTarget = false;
            staffDirectory = UiKit.Button(card, UiKit.Ic("crew"), ColonyText("인부 명부", "Crew roster", "従業員名簿"),
                Theme.F18, ButtonKind.Secondary, ToggleStaffRoster);
            staffDirectory.Rt.name = "Staff roster";
            MineArt.ShiftButton(staffDirectory);
            UiKit.TopLeft(staffDirectory.Rt, 222, 576, 188, 60);
            BuildRankPanel(card);
        }

        private void ToggleStaffFavorite()
        {
            if (!StaffOpen) return;
            CommitStaffName();
            if (!w.SetStaffFavorite(selectedStaff, !selectedStaff.Favorite)) return;
            RefreshStaffFavorite();
            if (staffRoster != null) BuildStaffRoster();
            SaveStaff();
        }

        private void RefreshStaffFavorite()
        {
            bool saved = selectedStaff.Favorite;
            staffFavorite.SetSelected(saved,true);
            staffStar.Filled = saved;
            staffStar.color = UiKit.ActionInk;
            staffFavorite.Tip(saved ? ColonyText("즐겨찾기 해제", "Remove favorite", "お気に入りから外す")
                : ColonyText("즐겨찾기 추가", "Add favorite", "お気に入りに追加"), null,
                saved ? ColonyText("채굴 중 상태 목록에서 숨깁니다", "Hide this worker while mining", "採掘中の状態一覧から外します")
                      : ColonyText("채굴 중 인부의 작업 상태를 표시합니다", "Show this worker’s activity in the mine", "採掘中の作業状況を表示します"));
        }

        private void BuildTrainingCard(RectTransform card, Image shade)
        {
            var pane = UiKit.Rect("Worker records", card);
            UiKit.TopLeft(pane, 434, 22, 802, 754);
            staffName = StaffLine(pane, "", Theme.F24, Theme.Bone, TextAnchor.MiddleLeft, 14, 3, 407, 58);
            staffName.name = "Staff name";
            staffEdit = UiKit.Input(pane, null, "", 425);
            staffEdit.name = "Staff name input";
            staffEdit.characterLimit = GameWorld.StaffNameLimit;
            staffEdit.lineType = InputField.LineType.SingleLine;
            staffEdit.textComponent.font = MineArt.Typeface(Theme.F24);
            staffEdit.textComponent.fontSize = Theme.F24;
            staffEdit.targetGraphic.raycastTarget = true;
            staffEdit.onEndEdit.AddListener(_ => CommitStaffName());
            UiKit.TopLeft((RectTransform)staffEdit.transform, 0, 3, 425, 58);
            staffEdit.gameObject.SetActive(false);
            var pencil = UiKit.Blank(pane, ButtonKind.Secondary, BeginStaffEdit);
            MineArt.ShiftButton(pencil);
            pencil.Rt.name = "Rename worker";
            UiKit.TopLeft(pencil.Rt, 433, 7, 50, 50);
            var art = UiKit.Rect("Pencil", pencil.Rt);
            UiKit.Center(art, 0, 0, 30, 30);
            art.gameObject.AddComponent<StaffPencil>().raycastTarget = false;
            UiKit.TopLeft(UiKit.Icon(pane, UiKit.Ic("coin"), 26, Color.white).rectTransform, 514, 19, 26, 26);
            staffMoney = StaffLine(pane, "", Theme.F24, Theme.Amber, TextAnchor.MiddleRight, 544, 7, 182, 50);
            var close = WindowClose(pane, shade, 50, CloseStaff);
            MineArt.ShiftButton(close);
            close.Rt.name = "Staff close";
            UiKit.TopLeft(close.Rt, 752, 7, 50, 50);

            BuildStaffExperience(pane);
            staffStats = UiKit.Rect("Training rows", pane);
            UiKit.TopLeft(staffStats, 0, StaffPageTop, 802, 530);
            staffSingle=CareButton(staffStats,"Staff single",ColonyText("1단계","One","1段階"),
                ()=>SetStaffBatch(false),0,0,104,38);
            staffMaximum=CareButton(staffStats,"Staff maximum",ColonyText("최대 [Shift]","Max [Shift]","最大 [Shift]"),
                ()=>SetStaffBatch(true),112,0,168,38);
            StaffLine(staffStats, ColonyText("현재", "Current", "現在"), Theme.F15,
                Theme.Mid, TextAnchor.MiddleRight, 300, 0, 63, 36);
            StaffLine(staffStats, ColonyText("강화 후", "After", "強化後"), Theme.F15,
                Theme.Mid, TextAnchor.MiddleRight, 397, 0, 145, 36);
            StaffLine(staffStats, ColonyText("강화 비용", "Upgrade cost", "強化費用"), Theme.F15,
                Theme.Mid, TextAnchor.MiddleCenter, 570, 0, 218, 36);
            TrainingLine(StaffStat.Stamina, "dig_power", ColonyText("채굴 위력", "Dig power", "採掘力"));
            TrainingLine(StaffStat.Mining, "dig_speed", ColonyText("채굴 속도", "Mining", "採掘速度"));
            TrainingLine(StaffStat.Walk, "boot", ColonyText("이동 속도", "Walking", "移動速度"));
            TrainingLine(StaffStat.Climb, "depth", ColonyText("등반 속도", "Climbing", "登坂速度"));
            TrainingLine(StaffStat.Capacity, "backpack", ColonyText("배낭 용량", "Capacity", "積載量"));
            var note = UiKit.Rect("Specialty", staffStats);
            UiKit.TopLeft(note, 0, 436, 802, 94);
            MineArt.ShiftInset(note);
            staffSpecialty = FieldText(note, "", 22, 10, 542, 32, Theme.F18, Theme.Amber);
            staffQuirk = FitStaffLine(FieldText(note, "", 22, 44, 542, 38, Theme.F18, Theme.Bone));
            var equipment = UiKit.Blank(note, ButtonKind.Secondary, OpenStaffGear);
            equipment.Rt.name = "Staff gear";
            MineArt.ShiftButton(equipment);
            UiKit.TopLeft(equipment.Rt, 582, 17, 202, 60);
            staffGearArt = UiKit.Icon(equipment.Rt,null,34,Color.white);
            UiKit.TopLeft(staffGearArt.rectTransform,12,13,44,34);
            staffGearTitle = FieldText(equipment.Rt,"",60,6,132,48,Theme.F18,UiKit.ActionInk,TextAnchor.MiddleCenter);
        }

        private void TrainingLine(StaffStat stat, string icon, string title)
        {
            int i = (int)stat;
            var row = trainingRows[i] = new TrainingRow();
            row.Rest = MineArt.Paint((i & 1) == 0 ? 0x211627 : 0x342236);
            row.Back = UiKit.Flat(stat.ToString(), staffStats, row.Rest);
            var rt = row.Back.rectTransform;
            UiKit.TopLeft(rt, 0, 42 + i * 76, 802, 72);
            row.Stripe = UiKit.Flat("Training focus",rt,Theme.Info);
            row.Stripe.raycastTarget = false;
            row.Stripe.enabled = false;
            UiKit.TopLeft(row.Stripe.rectTransform,0,4,6,64);
            UiKit.TopLeft(UiKit.Icon(rt, UiKit.Ic(icon), 32, Color.white).rectTransform, 14, 20, 32, 32);
            StaffLine(rt, title, Theme.F18, Theme.Bone, TextAnchor.MiddleLeft, 56, 0, 105, 72);
            row.Level = StaffLine(rt, "", Theme.F15, Theme.Mid, TextAnchor.MiddleRight, 162, 0, 62, 72);
            row.Current = FitStaffLine(StaffLine(rt, "", Theme.F18, Theme.Bone, TextAnchor.MiddleRight, 226, 0, 137, 72));
            UiKit.TopLeft(UiKit.Icon(rt, UiKit.Ic("chevron_right"), 16, Theme.Low).rectTransform, 381, 28, 16, 16);
            row.Next = FitStaffLine(StaffLine(rt, "", Theme.F18, Theme.Positive, TextAnchor.MiddleRight, 405, 0, 137, 72));
            // Keep the price right-aligned across all rows, including Shift quotes.
            row.Train = UiKit.Blank(rt, ButtonKind.Buy, () => TrainOne(stat), false);
            row.Train.Rt.name = "Staff train " + stat;
            UiKit.TopLeft(row.Train.Rt, 570, 9, 218, 54);
            row.Train.Icon = UiKit.Icon(row.Train.Rt,UiKit.Ic("upgrade"),28,Color.white);
            UiKit.TopLeft(row.Train.Icon.rectTransform,16,12,28,28);
            row.Train.Label = FitStaffLine(StaffLine(row.Train.Rt,"",Theme.F18,Color.white,
                TextAnchor.MiddleRight,52,0,148,52));
            row.Train.Label.fontStyle = FontStyle.Bold;
            MineArt.ShiftButton(row.Train);
        }

        private void PaintTrainingFocus()
        {
            if (justTrained != null && UiTime.Now >= trainingFeedbackUntil) justTrained = null;
            foreach (var row in trainingRows)
            {
                bool success = row == justTrained;
                bool focus = row.Train.Fx.Hover && row.Train.Interactable;
                row.Back.color = success ? MineArt.Paint(0x204539) : focus ? MineArt.Paint(0x233e59) : row.Rest;
                row.Stripe.enabled = success || focus;
                row.Stripe.color = success ? Theme.Positive : Theme.Info;
                row.Current.color = success ? Theme.Positive : Theme.Bone;
            }
        }

        private string StaffValueText(StaffStat stat, int steps)
        {
            double value = w.StaffValue(selectedStaff, stat, steps);
            if (stat == StaffStat.Mining)
                value = w.StaffSwingRate(value, selectedStaff.MaxStamina);
            return FormatStaffValue(stat,value);
        }

        private string FormatStaffValue(StaffStat stat,double value)
        {
            string n = value.ToString(stat == StaffStat.Stamina ? "#,0.##" : "#,0.00", CultureInfo.InvariantCulture);
            return stat switch
            {
                StaffStat.Mining => n + loc.T("unit.per_sec"),
                StaffStat.Walk or StaffStat.Climb => n + " m/s",
                StaffStat.Capacity => n + " kg",
                _ => n
            };
        }

        private void UpdateTraining()
        {
            staffBatch = StaffBatchRequested;
            staffSingle.SetSelected(!staffBatch,true);
            staffMaximum.SetSelected(staffBatch,true);
            staffMoney.text = UiFmt.Money(w.Wallet.BalanceCents);
            for (int i = 0; i < trainingRows.Length; i++)
            {
                var row = trainingRows[i];
                var stat = (StaffStat)i;
                row.Price = w.StaffPrice(selectedStaff, stat);
                bool full = row.Price < 0;
                row.Count = 1;
                bool affordable = !full && w.Wallet.CanAfford(row.Price);
                if (affordable && staffBatch)
                {
                    row.Price = w.StaffBatchPrice(selectedStaff, stat, out row.Count);
                    affordable = row.Count > 0 && row.Price > 0;
                }
                row.Level.text = staffBatch && affordable ? "+" + row.Count : "Lv " + w.StaffLevel(selectedStaff, stat);
                row.Level.color = staffBatch && affordable ? Theme.Positive : Theme.Mid;
                row.Current.text = StaffValueText(stat, 0);
                row.Next.text = full ? "MAX" : StaffValueText(stat, row.Count);
                row.Train.SetText(full ? "" : UiFmt.Money(row.Price));
                row.Train.SetIcon(UiKit.Ic(full ? "check" : affordable ? "upgrade" : "coin"));
                UiKit.TopLeft(row.Train.Icon.rectTransform,full ? 95 : 16,12,28,28);
                row.Train.SetInteractable(affordable);
            }
        }

        private void SetStaffBatch(bool maximum)
        {
            if (maximum != staffMaxChosen) MineAudio.Cue("toggle", .64f);
            staffMaxChosen = maximum;
            UpdateTraining();
        }

        private void TrainOne(StaffStat stat)
        {
            if (!StaffOpen || staffRoster != null || staffPromotion != null || staffFood != null) return;
            CommitStaffName();
            // Never charge the new batch if the key changed between render and click.
            if (staffBatch != StaffBatchRequested) { UpdateTraining(); return; }
            var row = trainingRows[(int)stat];
            bool bought = staffBatch
                ? w.TrainStaffBatch(selectedStaff, stat, row.Count, row.Price)
                : w.TrainStaff(selectedStaff, stat, row.Price);
            if (bought)
            {
                // A mouse batch is one explicit purchase, never a sticky spending
                // mode when moving to a different ability or worker.
                staffMaxChosen=false;
                if (!DeviceSettings.ReduceMotion)
                {
                    justTrained = row;
                    trainingFeedbackUntil = UiTime.Now + .45f;
                }
                MineAudio.Cue("train");
                SaveStaff();
                RefreshStaffExperience();
            }
            else MineAudio.Cue("reject");
            UpdateTraining();
        }

        private void SaveStaff()
        {
            RefreshHubSales();
            if (host is GameBootstrap boot) boot.SaveGame(true);
            else host.SaveGame();
        }

        private void BeginStaffEdit()
        {
            if (!StaffOpen || staffEditing) return;
            staffEditing = true;
            staffName.gameObject.SetActive(false);
            staffEdit.gameObject.SetActive(true);
            staffEdit.SetTextWithoutNotify(selectedStaff.Name(loc.IsKorean));
            staffEdit.Select();
            staffEdit.ActivateInputField();
        }

        private void CommitStaffName()
        {
            if (!staffEditing) return;
            staffEditing = false;
            string next = staffEdit.text.Trim();
            string oldName = selectedStaff.Name(loc.IsKorean);
            if (!staffEdit.wasCanceled && next != oldName)
            {
                if (w.RenameStaff(selectedStaff, next)) SaveStaff();
                else MineAudio.Cue("reject");
            }
            var events = EventSystem.current;
            if (events != null && !events.alreadySelecting && events.currentSelectedGameObject == staffEdit.gameObject)
                events.SetSelectedGameObject(null);
            staffEdit.gameObject.SetActive(false);
            staffName.text = selectedStaff.Name(loc.IsKorean);
            staffName.gameObject.SetActive(true);
            if (staffRoster != null) BuildStaffRoster();
        }

        private void StepStaff(int delta) => ShowStaff((staffIndex + delta + staff.Count) % staff.Count);

        private void ShowStaff(int index)
        {
            CommitStaffName();
            staffIndex = index;
            selectedStaff = staff[index];
            justTrained = null;
            staffMaxChosen=false;
            TryBackFromStaffPromotion();
            HideStaffRoster();
            officeActors.Focus(selectedStaff, staffHero);
            staffName.text = selectedStaff.Name(loc.IsKorean);
            bool multiple = staff.Count > 1;
            staffCount.gameObject.SetActive(multiple);
            staffPrev.Rt.gameObject.SetActive(multiple);
            staffNext.Rt.gameObject.SetActive(multiple);
            staffCount.text = multiple ? (index + 1) + " / " + staff.Count : "";
            staffNumber.text = "#" + selectedStaff.Resume.serial.ToString("0000", CultureInfo.InvariantCulture);
            staffTrait.text = CrewTraitLabel(selectedStaff.Resume);
            staffSpecialty.text = loc.Current == Language.Japanese ? "特技" :
                w.Defs.ResumeText.skills.Get(selectedStaff.Resume.skill, loc.IsKorean);
            staffQuirk.text = StaffQuirk(selectedStaff.Resume);
            var worn=selectedStaff.EquippedGear;
            int level=w.GearRank(selectedStaff,worn);
            staffGearArt.sprite=level>0 ? MineArt.StaffTool(worn,level) : UiKit.Ic("pickaxe");
            staffGearTitle.text=PersonalGearTitle+(level>0 ? "  +"+level : "");
            staffPrev.SetInteractable(multiple);
            staffNext.SetInteractable(multiple);
            staffDirectory.SetInteractable(multiple);
            RefreshStaffFavorite();
            UpdateTraining();
            RefreshStaffExperience();
        }

        private void ToggleStaffRoster()
        {
            CommitStaffName();
            TryBackFromStaffPromotion();
            if (staffRoster != null)
            {
                HideStaffRoster();
                return;
            }
            staffPage = staffIndex / StaffPerPage;
            staffStats.gameObject.SetActive(false);
            staffDirectory.SetText(ColonyText("개인 강화", "Training", "個人強化"));
            BuildStaffRoster();
        }

        private void HideStaffRoster()
        {
            if (staffRoster == null) return;
            staffRoster.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(staffRoster.gameObject);
            staffRoster = null;
            staffStats.gameObject.SetActive(true);
            staffDirectory.SetText(ColonyText("인부 명부", "Crew roster", "従業員名簿"));
        }

        // A bounded page instead of a button per employee in the scene.
        private void BuildStaffRoster()
        {
            if (staffRoster != null)
            {
                staffRoster.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(staffRoster.gameObject);
            }
            staffRoster = UiKit.Rect("Crew directory", staffStats.parent);
            UiKit.TopLeft(staffRoster, 0, StaffPageTop, 802, 530);
            int pages = (staff.Count + StaffPerPage - 1) / StaffPerPage;
            int start = staffPage * StaffPerPage;
            bool production=staff.Exists(a=>a.ShiftMinedGrams>0 || a.ShiftSoldGrams>0);
            string caption=production ? ColonyText("직접 채굴 / 입고","Mined / Delivered","採掘 / 入庫") : CrewCountText();
            bool bulk=w.BulkTargetTonnes>0;
            StaffLine(staffRoster,caption,Theme.F18,Theme.Bone,TextAnchor.MiddleLeft,12,0,548,bulk?28:52);
            if(bulk) StaffLine(staffRoster,BulkProgress(),Theme.F15,Theme.Positive,TextAnchor.MiddleLeft,12,28,548,25);
            if (pages > 1)
            {
                StaffLine(staffRoster, (staffPage + 1) + " / " + pages, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter, 625, 0, 120, 52);
                StaffArrow(staffRoster, "Roster previous", true, 570, 0, () => { --staffPage; BuildStaffRoster(); })
                    .SetInteractable(staffPage > 0);
                StaffArrow(staffRoster, "Roster next", false, 752, 0, () => { ++staffPage; BuildStaffRoster(); })
                    .SetInteractable(staffPage + 1 < pages);
            }
            bool showMealKey=false;
            for (int offset = 0; offset < StaffPerPage && offset + start < staff.Count; ++offset)
            {
                int slot = start + offset;
                var worker = staff[slot];
                var item = UiKit.Blank(staffRoster, ButtonKind.Secondary,
                    () => ShowStaff(slot));
                item.Rt.name = "Staff entry " + (slot + 1);
                MineArt.ShiftButton(item);
                UiKit.TopLeft(item.Rt, offset % 2 * 407, 68 + offset / 2 * 92, 395, 83);
                MinerPortrait.Place(item.Rt, worker.Variant, Vector2.zero, new Vector2(39, 12), 1, 62, stars:worker.Stars);
                Color ink = UiKit.ActionInk;
                var gear=worker.EquippedGear;
                int rank=w.GearRank(worker,gear);
                FitStaffLine(StaffLine(item.Rt, worker.Name(loc.IsKorean), Theme.F15, ink, TextAnchor.MiddleLeft, 79, 5, rank>0?140:216, 25));
                if(rank>0)
                {
                    var art=UiKit.Icon(item.Rt,MineArt.StaffTool(gear,rank),25,Color.white);
                    UiKit.TopLeft(art.rectTransform,224,5,34,25);
                    StaffLine(item.Rt,"+"+rank,Theme.F15,ink,TextAnchor.MiddleLeft,263,5,36,25);
                }
                RankStars.Add(item.Rt,worker.Stars,301,10,80,16);
                if (worker.Favorite)
                {
                    var badge = UiKit.Flat("Favorite badge",item.Rt,Theme.Ink900);
                    badge.raycastTarget=false;
                    UiKit.TopLeft(badge.rectTransform, 5, 5, 25, 25);
                    var mark=UiKit.Rect("Pinned",badge.transform);
                    UiKit.Center(mark,0,0,21,21);
                    var star = mark.gameObject.AddComponent<WorkerStar>();
                    star.color = Theme.Bone;
                    star.raycastTarget = false;
                }
                string id = "#" + worker.Resume.serial.ToString("0000", CultureInfo.InvariantCulture);
                string record=production ? UiFmt.Mass(worker.ShiftMinedGrams)+"   /   "+UiFmt.Mass(worker.ShiftSoldGrams)
                    : id + "    " + CrewTraitLabel(worker.Resume);
                FitStaffLine(StaffLine(item.Rt,record,Theme.F15,
                    UiKit.ActionDetail,TextAnchor.MiddleLeft,79,28,302,24));
                showMealKey |= RosterExperience(item.Rt,worker,slot==staffIndex);
                item.SetCardSelected(slot == staffIndex);
            }
            if (showMealKey)
            {
                var food=UiKit.Icon(staffRoster,MineArt.DrawItem(0),26,Color.white);
                food.raycastTarget=false;
                UiKit.TopLeft(food.rectTransform,279,bulk?1:13,26,26);
                FitStaffLine(StaffLine(staffRoster,ColonyText("음식 조합 시 등급","Meal grade gain","食事で上がる等級"),
                    Theme.F15,Theme.Bone,TextAnchor.MiddleLeft,311,0,246,bulk?28:52)).name="Meal key";
            }
        }

        // Keep the résumé specialty. The punchline is stable across shifts,
        // and never consumes a roll from mining or recruitment.
        private string StaffQuirk(Resume r)
        {
            // Applicants can share a résumé skill. Pair it with a second set
            // of stories selected by the persistent, immutable application number.
            return (r.serial / 2) % 2 == 1 ? OtherStaffQuirk(r.skill) : r.skill switch
            {
                0 => ColonyText("구덩이를 메울 때도 일단 한 삽 더 판다.", "Digs one more scoop before filling a hole.", "穴を埋める前にもう一度掘る。"),
                1 => ColonyText("회식 때도 남의 가방을 다 들고 간다.", "Carries everyone’s bags home after dinner.", "飲み会では全員のバッグを持って帰る。"),
                2 => ColonyText("어두운 갱도에서도 간식 창고는 바로 찾는다.", "Always finds the snack cupboard in the dark.", "真っ暗でもお菓子の棚は見つける。"),
                3 => ColonyText("눈을 감아도 냉장고 불이 꺼진 걸 안다.", "Can tell the fridge light is off with eyes closed.", "目を閉じても冷蔵庫の消灯が分かる。"),
                4 => ColonyText("돌한테 농담했다가 돌처럼 굳었다.", "Told a rock a joke. It stayed stone-faced.", "石に冗談を言ったが反応は固かった。"),
                5 => ColonyText("월급날까지 남은 시간은 초 단위로 안다.", "Counts the seconds until payday.", "給料日まで秒単位で数えられる。"),
                6 => ColonyText("도시락 뚜껑을 너무 튼튼하게 고쳤다.", "Welded the lid on a lunchbox a little too well.", "弁当のふたを頑丈に溶接しすぎた。"),
                7 => ColonyText("금 간 돌에도 반창고를 붙여 준다.", "Puts bandages on cracked rocks.", "ひびの入った石にも絆創膏を貼る。"),
                8 => ColonyText("도시락 냄새로 오늘 요일을 맞힌다.", "Knows the day of the week by the smell of lunch.", "弁当の匂いで曜日が分かる。"),
                9 => ColonyText("광차를 주차할 때 꼭 후진으로 댄다.", "Insists on backing mine carts into parking spaces.", "トロッコは必ずバックで駐車。"),
                10 => ColonyText("여섯 나라 말로 퇴근을 외칠 수 있다.", "Can call it a day in six languages.", "六か国語で退勤を宣言できる。"),
                11 => ColonyText("자갈도 크기순으로 줄을 세운다.", "Lines up pebbles in size order.", "小石も大きさ順に並べる。"),
                12 => ColonyText("메아리랑 듀엣으로 노래한다.", "Sings duets with an echo.", "こだまとデュエットする。"),
                13 => ColonyText("자판기 앞에서 품절이 풀리길 기다린다.", "Waits for the vending machine to restock itself.", "自販機の売り切れが直るまで待つ。"),
                14 => ColonyText("사장님 발소리와 빈 광차 소리를 구별한다.", "Can tell the boss’s steps from an empty cart.", "社長の足音と空のトロッコを聞き分ける。"),
                15 => ColonyText("고장 난 시계도 하루 두 번은 맞게 고친다.", "Fixes a stopped clock to be right twice a day.", "止まった時計も一日二回は合うように直す。"),
                16 => ColonyText("체조할 때 더듬이도 따로 풀어 준다.", "Warms up each antenna before a workout.", "体操前は触角もほぐす。"),
                17 => ColonyText("잠이 안 오면 광석 대신 양을 캐 본다.", "Digs for sheep whenever sleep won’t come.", "眠れない夜は鉱石の代わりに羊を掘る。"),
                18 => ColonyText("돌에 이름을 붙여서 팔 때마다 인사한다.", "Names every stone and waves it goodbye.", "石に名をつけて売る時に別れを告げる。"),
                _ => ColonyText("혼자서도 회식 인원 점호를 한다.", "Takes a roll call even when dining alone.", "一人の宴会でも点呼する。")
            };
        }

        private string OtherStaffQuirk(int skill) => skill switch
        {
            0 => ColonyText("제일 아끼는 삽은 휴가 갈 때도 챙긴다.", "Takes a favorite shovel on holiday.", "旅行にもお気に入りのシャベルを持っていく。"),
            1 => ColonyText("장바구니는 꼭 한 번에 다 옮겨야 직성이 풀린다.", "Insists on carrying every grocery bag in one trip.", "買い物袋は一度に全部運ぶ主義。"),
            2 => ColonyText("길을 잃으면 일단 왔던 길에 별점을 매긴다.", "Rates the scenic route whenever lost.", "道に迷うと通った道に星をつける。"),
            3 => ColonyText("불을 끄고도 짝짝이 양말을 골라 낸다.", "Spots odd socks with the lights off.", "暗闇でも左右違う靴下を見抜ける。"),
            4 => ColonyText("안 웃긴 농담은 갱도 깊숙이 묻어 둔다.", "Buries bad jokes at the bottom of the shaft.", "滑った冗談は坑道の奥に埋める。"),
            5 => ColonyText("간식은 소수점 둘째 자리까지 나눈다.", "Divides snacks to two decimal places.", "おやつを小数第二位まで均等に分ける。"),
            6 => ColonyText("부러진 과자도 붙일 수 있을 거라 믿는다.", "Is sure a broken biscuit could be welded.", "割れたビスケットも溶接できると信じている。"),
            7 => ColonyText("삐걱대는 광차의 맥박부터 짚어 본다.", "Checks a squeaky cart for a pulse.", "きしむトロッコの脈を取る。"),
            8 => ColonyText("수프에 소금을 넣을 때도 순도를 따진다.", "Checks the purity of the salt in the soup.", "スープに入れる塩の純度にこだわる。"),
            9 => ColonyText("빈 광차를 몰 때도 출발 전에 인사한다.", "Greets the passengers even on an empty cart.", "空のトロッコでも乗客に挨拶する。"),
            10 => ColonyText("광석 이름은 잘 몰라도 메뉴판은 다 읽는다.", "Knows every menu better than the mineral guide.", "鉱石の名前は知らなくてもメニューは読める。"),
            11 => ColonyText("가끔 먼지도 한 줄로 세운다.", "Sometimes lines up the dust too.", "時々ほこりも一列に並べる。"),
            12 => ColonyText("광차 바퀴 소리로 화음을 맞춘다.", "Harmonizes with squeaky cart wheels.", "トロッコの車輪の音に合わせて歌う。"),
            13 => ColonyText("커피가 식을 때까지 한 모금도 안 마신다.", "Waits until the coffee goes cold.", "コーヒーが冷めるまで一口も飲まない。"),
            14 => ColonyText("냉장고 문 여는 소리만 듣고 간식을 맞힌다.", "Identifies snacks by the sound of the fridge.", "冷蔵庫の音だけでおやつが分かる。"),
            15 => ColonyText("남은 나사를 모아 새 기계를 만들 계획이다.", "Plans to build a machine out of leftover screws.", "余ったねじで新しい機械を作る予定。"),
            16 => ColonyText("점심시간엔 도시락 뚜껑으로 근력 운동을 한다.", "Lifts lunchbox lids for strength training.", "昼休みは弁当のふたで筋トレ。"),
            17 => ColonyText("밤새 잠드는 법을 연구한다.", "Stays up all night studying sleep.", "眠り方を徹夜で研究する。"),
            18 => ColonyText("돌멩이만 보고도 어느 갱도 출신인지 맞힌다.", "Knows a pebble’s home tunnel at a glance.", "小石を見れば出身の坑道が分かる。"),
            _ => ColonyText("혼자 광차를 탈 때도 출발 박수를 친다.", "Applauds every departure, even alone.", "一人でも出発のたびに拍手する。")
        };
    }
}
