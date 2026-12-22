using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // Preserve the original interaction coordinates. Art extends above and below them.
        private static readonly Rect RoomArt = new Rect(0, -MineArt.OfficeBleed, 1920, MineArt.OfficeRows * MineArt.OfficeDot);
        private static readonly Vector2 RoomSize = new Vector2(1920, 819);
        private const float BayWidth = 1088f;
        private const float OriginalWidth = 1920f + BayWidth;
        private float AnnexWidth { get; set; }
        private float OfficeWidth => RoomSize.x + AnnexWidth;
        private readonly RawImage[] breakRooms = new RawImage[5];
        private readonly Texture2D[] breakArt = new Texture2D[3];
        private int firstRoom;
        private int roomStaff;
        private static readonly Rect DoorLeaf = new Rect(1704, 216, 160, 360);
        private RectTransform officeRoom, officeControls, officeTargets, officePrompt, officeLeaf, officeOpening;
        // The bathhouse has its own permanent sign and button instead of a floating label.
        private readonly OfficeProp[] officeProps = new OfficeProp[(int)OfficeItem.Bathhouse];
        private RectTransform officeLesson, guideArea;
        private OfficeDetails officeDetails;
        private bool officeLocked;
        private float panNotice;
        private OfficeActors officeActors;
        private OfficePan officePan;
        private Vector2 staffView;
        private int displayedCrew;
        private UiKit.UiButton skipCheck;
        private UiKit.UiButton observeCrew, manageCrew;
        private bool reportCrewGrowth, reportFirstDraw;
        private Text panCaption;
        private Image guideKey, guideEye;
        private float officeSensitivity = 1f;
        private OfficeDiamondWipe commuteWipe;
        private const float RunSeconds = 6f;
        private const float CoverSeconds = 1f, HoldSeconds = 1f, RevealSeconds = 1f;
        private double commuteTime;
        private bool skippedRun;
        private bool officeWasOnShift;
        private int officeClockSeconds;

        internal bool Commuting => commuteWipe != null;
        internal float CommuteSeconds => (float)commuteTime;

        private static RectTransform OfficeLayer(string name, RectTransform parent)
        {
            var rt = UiKit.Rect(name, parent);
            UiKit.Stretch(rt, 0, 0, 0, 0);
            return rt;
        }

        // Re-use the exact same texels on either side of the actor layer.
        private RectTransform OfficeArt(Texture2D art, string name, Rect area)
        {
            RectTransform rt = UiKit.Rect(name, officeRoom);
            UiKit.Place(rt, Vector2.zero, Vector2.zero, Vector2.zero, area.position, area.size);
            RawImage part = rt.gameObject.AddComponent<RawImage>();
            part.texture = art;
            part.uvRect = new Rect((area.position - RoomArt.position) / RoomArt.size, area.size / RoomArt.size);
            part.raycastTarget = false;
            return rt;
        }

        // Each new hire adds floor space to the left. The art is tiled at a
        // fixed scale, so neither a locker nor a worker changes size.
        private void FitCrew(int count)
        {
            roomStaff = count;
            AnnexWidth = OfficeActors.WingFor(count);
        }

        private void BuildLockerRoom()
        {
            for (int i=0;i<breakArt.Length;i++) breakArt[i] = MineArt.OfficeBay(i);
            firstRoom = -1;
            // Recycle a viewport-sized set of intact bays on large saves.
            for (int i=0;i<breakRooms.Length;i++)
            {
                var rt = UiKit.Rect("Crew lounge",officeRoom);
                UiKit.Place(rt,Vector2.zero,Vector2.zero,Vector2.zero,RoomArt.position,new Vector2(BayWidth,RoomArt.height));
                breakRooms[i] = rt.gameObject.AddComponent<RawImage>();
                breakRooms[i].raycastTarget = true;
            }
            DressWing();
        }

        private void DressWing()
        {
            float right=(officeRoom.anchoredPosition.x-hud.LogicalSize.x)/officeRoom.localScale.x;
            int start=Mathf.Max(0,Mathf.FloorToInt(right/BayWidth)-1);
            if(firstRoom==start) return;
            firstRoom=start;
            for(int i=0;i<breakRooms.Length;i++)
            {
                int index=firstRoom+i;
                int variant=index%breakArt.Length;
                var wall=breakRooms[i];
                wall.rectTransform.anchoredPosition = new Vector2(-(index+1)*BayWidth,RoomArt.y);
                wall.texture = breakArt[variant];
            }
        }

        private void BuildOffice()
        {
            Image backdrop = UiKit.Flat("Office backdrop", hubRoot, new Color32(23, 15, 24, 255));
            UiKit.Stretch(backdrop.rectTransform, 0, 0, 0, 0);
            backdrop.raycastTarget = true;
            officeRoom = UiKit.Rect("Office room", hubRoot);
            UiKit.Place(officeRoom, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, RoomSize);
            officePan = officeRoom.gameObject.AddComponent<OfficePan>();
            officePan.Sensitivity = officeSensitivity;
            var art = MineArt.Office();
            FitCrew(w.Crew.ActiveCount);
            BuildLockerRoom();
            FrameOfficeAtRest();
            OfficeArt(art,"Interior",RoomArt).GetComponent<RawImage>().raycastTarget = true;

            // The door swings inward about its right jamb. The orange line is the
            // light from the office falling across the threshold of the corridor.
            var opening = UiKit.Flat("Mine entrance", officeRoom, new Color32(21, 18, 34, 255));
            opening.raycastTarget = false;
            officeOpening = opening.rectTransform;
            UiKit.Place(officeOpening, Vector2.zero, Vector2.zero, Vector2.zero, DoorLeaf.position, DoorLeaf.size);
            // The same sunset and hoist seen through the office window lie beyond the door.
            var outside = UiKit.Rect("Distant hoist",officeOpening).gameObject.AddComponent<RawImage>();
            outside.texture = MineArt.OfficeView();
            outside.raycastTarget = false;
            outside.color = new Color32(184,168,178,255);
            UiKit.TopStrip(outside.rectTransform,0,0,0,176);
            var sill = UiKit.Flat("Threshold", officeOpening, new Color32(219, 131, 78, 255));
            sill.raycastTarget = false;
            UiKit.BottomStrip(sill.rectTransform, 2, 2, 0, 5);
            officeLeaf = OfficeArt(art, "Swing door", DoorLeaf);
            officeLeaf.pivot = Vector2.right;
            officeLeaf.anchoredPosition = new Vector2(DoorLeaf.xMax, DoorLeaf.y);
            officeOpening.gameObject.SetActive(false);

            var behind = OfficeLayer("At the desk", officeRoom);
            OfficeArt(art, "Desk front", new Rect(664, 208, 560, 200));
            FurnishOffice(OfficeLayer("Office furnishings", officeRoom));
            officeLocked = false;
            // Paint contours on the furniture. Workers crossing the floor
            // occlude them, but the captions and hit targets stay in front.
            var accents = UiKit.Rect("Office details", officeRoom);
            UiKit.Place(accents, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, RoomSize);
            officeDetails = accents.gameObject.AddComponent<OfficeDetails>();
            officeDetails.raycastTarget = false;
            var floor = OfficeLayer("Office floor", officeRoom);
            officeActors = OfficeActors.Create(host, behind, floor, MineArt.OfficeDot, new Vector2(975, 362),
                new Vector2(1785, 215), AnnexWidth);
            PlaceOffice(officePan.Fraction);

            officeTargets = OfficeLayer("Office actions", officeRoom);
            var hints = OfficeLayer("Prop captions", officeTargets);

            OfficeProp Bind(OfficeItem item, string name, Rect area, string icon,
                string caption, Vector2 point, float width, UnityEngine.Events.UnityAction action)
            {
                return officeProps[(int)item] = OfficeProp.Create(officeTargets, hints, name, area, icon, caption, point, width, () =>
                {
                    if (stageBusy || host.MenuOpen || SystemOpen || ConfirmOpen || StagePageOpen ||
                        ColonyMapOpen || hud.Panels.Open != PanelId.None || officePan.Dragging) return;
                    action();
                });
            }

            // The left drawer opens personal gear, the right one opens shared upgrades.
            // Keep the old notebook link too, so Back returns to the actual entry point.
            const float split = 119 * MineArt.OfficeDot;
            var desk = Bind(OfficeItem.Desk, "Manager desk", new Rect(663, 210, split - 663, 199),
                "backpack", EquipmentTitle(), new Vector2(808, 296), 208, OpenNotebook);
            desk.AddSign(202);
            var operations = Bind(OfficeItem.Operations, "Office management", new Rect(split, 210, 1226 - split, 199),
                "coin", ColonyText("사무소 운영","Manage office","事務所経営"), new Vector2(1088, 296), 214, OpenSkillWeb);
            operations.AddSign(210);
            if (w.ContinuousMining) BuildMarketMonitor();
            else
            {
                var lamp = UiKit.Flat("Reading lamp", desk.Bounds, Color.clear);
                UiKit.Place(lamp.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero,
                    new Vector2(31, 199), new Vector2(115, 94));
                lamp.raycastTarget = true;
            }
            bool next = !w.ContinuousMining && !w.FinalStage && w.StageCleared && w.NextStageUnlocked;
            var door = Bind(OfficeItem.Door, "Office exit", new Rect(1683, 215, 206, 389), "pickaxe",
                w.ContinuousMining ? OfficeEntryText() : loc.T(next ? "stage.dig_next" : "stage.dig"),
                new Vector2(1784, 284), 168, StartDig);
            if (w.ContinuousMining) door.AddSign(158);
            var board = Bind(OfficeItem.Board, "Resume board", new Rect(1263, 311, 382, 291),
                "supplies", loc.T("stage.resumes"), new Vector2(1456, 356), 198, () =>
                {
                    if (StageResumesOpen) OpenResumes();
                    else MineAudio.Cue("reject");
                });
            board.AddSign(182);
            Bind(OfficeItem.Window, "Mine window", new Rect(65, 430, 383, 217),
                "exit", loc.T("stage.main"), new Vector2(254, 689), 202, ReturnToTitle);
            var ledger = Bind(OfficeItem.Ledger, "Relic ledger", new Rect(1076, 391, 119, 143),
                "relic_book", loc.T("relic.title"), new Vector2(1136, 576), 287, OpenRelicBook);
            ledger.AddTotal();
            hubRelicCount = ledger.Detail;
            RefreshRelicCounts();
            officeControls = OfficeLayer("Office controls", hubRoot);
            if (w.ContinuousMining) BuildOfficeBathhouse();
            BuildStaff();
        }

        // These stay in the room through the walkout, behind the passing miners.
        private void FurnishOffice(RectTransform behind)
        {
            // Keep the title and localised count legible over the painted plaques.
            var title = MineArt.Title(behind);
            title.raycastTarget = false;
            title.preserveAspect = true;
            UiKit.Place(title.rectTransform,Vector2.zero,Vector2.zero,Vector2.zero,
                new Vector2(164,568),new Vector2(176,40));
            displayedCrew = w.Crew.ActiveCount;

            var cover = UiKit.Rect("Ledger on stand",behind).gameObject.AddComponent<RawImage>();
            UiKit.Place(cover.rectTransform,Vector2.zero,Vector2.zero,Vector2.zero,
                new Vector2(1080,392),new Vector2(112,136));
            cover.texture = MineArt.OfficeBook();
            cover.raycastTarget = false;
        }

        private void BuildOfficeControls(RectTransform header)
        {
            BuildWorkshopLauncher();
            BuildCrewLauncher();
            // Keep the key visible. Its legend expands towards the left on inspection.
            var guide = UiKit.Rect("Office guide", officeControls);
            UiKit.Place(guide, Vector2.right, Vector2.right, Vector2.right, new Vector2(-24,24), new Vector2(124,54));
            MineArt.ShiftPlate(guide);
            guideKey = MineArt.ShiftKey(guide,"Alt",56);
            UiKit.TopLeft(guideKey.rectTransform, 12, 9, 56, 34);
            guideEye = UiKit.Icon(guide, UiKit.Ic("observe"), 32, Color.white);
            guideEye.raycastTarget = false;
            UiKit.TopLeft(guideEye.rectTransform, 78, 11, 32, 32);
            guideArea = guide;
            panCaption = UiKit.Line(guide, GuideText(), Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.Stretch(panCaption.rectTransform, 70, 2, 8, 0);
            panCaption.raycastTarget = false;
            panCaption.enabled = false;
            panNotice = 0f;
            if (w.ContinuousMining)
            {
                observeCrew = UiKit.Button(header, UiKit.Ic("observe"), WatchFieldText(), Theme.F18,
                    ButtonKind.Secondary, () => WatchHaul());
                observeCrew.Rt.name = "Observe mine";
                MineArt.ShiftButton(observeCrew);
                observeCrew.Tip(ColonyText("인부들의 작업을 지켜보고 원하는 때에 직접 합류하세요.",
                    "Watch your crew and join when you want.", "作業の様子を見て、好きな時に合流できます。"));
                PlaceObserveButton();
            }
            else if (w.CanSkipCommute)
            {
                skipCheck = UiKit.Blank(header, ButtonKind.Secondary, ToggleCommute);
                skipCheck.Label = UiKit.Line(skipCheck.Rt,
                    ColonyText("출근 연출 스킵하기", "Skip departure", "出勤演出をスキップ"),
                    Theme.F18, Color.white, TextAnchor.MiddleCenter);
                skipCheck.Rt.name = "Skip departure";
                UiKit.Place(skipCheck.Rt, Vector2.one, Vector2.one, Vector2.one, new Vector2(-24,-11), new Vector2(254,48));
                MineArt.ShiftButton(skipCheck);
                var box = UiKit.Flat("Checkbox", skipCheck.Rt, UiKit.ActionInk).rectTransform;
                UiKit.Center(box, -99, 0, 28, 28);
                var well = UiKit.Flat("Check well",box,new Color32(255,246,205,255));
                UiKit.Center(well.rectTransform, 0, 0, 24, 24);
                skipCheck.Icon = UiKit.Icon(box, UiKit.Ic("check"), 22, Color.white);
                UiKit.Center(skipCheck.Icon.rectTransform, 0, 0, 22, 22);
                skipCheck.Icon.gameObject.SetActive(w.SkipCommute);
                skipCheck.SetSelected(w.SkipCommute,true);
                UiKit.Stretch(skipCheck.Label.rectTransform, 48, 0, 8, 0);
                skipCheck.Apply();
            }
            officePrompt = UiKit.Rect("Skip this departure", hubRoot);
            UiKit.Place(officePrompt, Vector2.right, Vector2.right, Vector2.right,
                new Vector2(-32, 32), new Vector2(310, 62));
            MineArt.ShiftPlate(officePrompt);
            var key = MineArt.ShiftKey(officePrompt,"Space",82);
            UiKit.TopLeft(key.rectTransform,12,13,82,34);
            var skip = UiKit.Line(officePrompt, ColonyText("바로 일하러 가기!", "Get to work!", "すぐに出発！"),
                Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.Stretch(skip.rectTransform,94,2,8,0);
            officePrompt.gameObject.SetActive(false);
        }

        private string JoinFieldText() => ColonyText("현장 합류", "Join crew", "現場合流");
        // The room may already be assembled behind the end-of-shift report.
        // Prepare its next departure captions now, while pending still blocks clicks.
        private bool ReadyForShift => w.TimedShifts && !w.OnShift;
        private string OfficeEntryText() => ReadyForShift ? ColonyText("근무 시작", "Start shift", "勤務開始") :
            w.Crew.ActiveCount == 0 ? ColonyText("현장 복귀", "To mine", "現場に戻る") : JoinFieldText();
        private string WatchFieldText() => ReadyForShift ? ColonyText("인부 파견", "Send crew", "作業員派遣") :
            ColonyText("현장 관전", "Watch crew", "現場を観戦");
        private string GuideText() => ColonyText("소품 안내", "Show actions", "操作ガイド");

        private void PlaceObserveButton()
        {
            if (observeCrew == null) return;
            bool compact = hud.LogicalSize.x < StripWidth + 2 * (224 + 40 + 12);
            UiKit.Place(observeCrew.Rt, Vector2.one, Vector2.one, Vector2.one,
                new Vector2(-24, compact ? -104 : -11), new Vector2(200, 48));
        }

        private void ToggleCommute()
        {
            if (stageBusy || !w.CanSkipCommute) return;
            w.SkipCommute = !w.SkipCommute;
            skipCheck.Icon.gameObject.SetActive(w.SkipCommute);
            skipCheck.SetSelected(w.SkipCommute,true);
            if (host is GameBootstrap boot) boot.SaveGame(true);
            else host.SaveGame();
        }

        private void FrameOfficeAtRest()
        {
            staffView = hud.LogicalSize;
            float frame = staffView.x / RoomScale(staffView);
            float left = (RoomSize.x - frame) * (frame > RoomSize.x ? .87f : .68f);
            // Keep the inset door sign readable at 4:3 without losing the window.
            if (frame < RoomSize.x) left = Mathf.Max(left, Mathf.Min(364, DoorLeaf.xMax + 8 - frame));
            officePan.Frame((AnnexWidth + left) / Mathf.Max(1, OfficeWidth - frame));
        }

        private static float RoomScale(Vector2 view)
        {
            // Leave the window and the brass door handle in view at rest on 4:3.
            // The extra ceiling and floor strips give us 205 units of vertical leeway.
            float height = view.y - 80;
            float standard = Mathf.Max(height / 952f, view.x * 1.04f / RoomSize.x);
            float narrow = Mathf.Max(height / 1024f, view.x * 1.26f / RoomSize.x);
            float wide = Mathf.Max(height / 884f, view.x * 1.03f / OriginalWidth);
            return Mathf.Max(view.x / OriginalWidth, Mathf.Min(wide, Mathf.Min(standard, narrow)));
        }

        private void PlaceOffice(float fraction, float cameraMove = 0)
        {
            Vector2 view = hud.LogicalSize;
            float scale = RoomScale(view);
            scale = Mathf.Lerp(scale, Mathf.Max(scale, view.y / RoomSize.y), cameraMove);
            view.y -= 80 * (1f - cameraMove);
            Vector2 overflow = new Vector2(OfficeWidth, RoomSize.y) * scale - view;
            // On very wide monitors crop the ceiling and floor equally. Never cut
            // off the desk or the door just to fill a panoramic display.
            officeRoom.localScale = new Vector3(scale, scale, 1);
            float floor = -overflow.y * .5f;
            if (overflow.y < 0) floor = Mathf.Max(-overflow.y * .28f, -overflow.y - 105f * scale);
            officeRoom.anchoredPosition = new Vector2(AnnexWidth * scale - overflow.x * Mathf.Clamp01(fraction), floor);
            DressWing();
        }

        private void SetOfficeTargetsActive(bool visible)
        {
            officeTargets.gameObject.SetActive(visible);
            officeDetails.gameObject.SetActive(visible);
        }

        // Sample real costs and stock with the mine report, not once per rendered frame.
        private bool CanImproveCrew()
        {
            // One owned food suffices to test eligibility. All portions stop at the same promotion gate.
            int food = 0;
            while (food < SupplyCatalog.FoodCount && w.SupplyCount(food) == 0) ++food;
            foreach (var worker in w.Crew.Workers)
            {
                if (worker.Dismissing || worker.Dismissed) continue;
                if (w.CanPromote(worker) || (food < SupplyCatalog.FoodCount && w.FeedLimit(worker, food) > 0))
                    return true;
                for (int i = 0; i < trainingRows.Length; ++i)
                {
                    long price = w.StaffPrice(worker, (StaffStat)i);
                    if (price > 0 && w.Wallet.CanAfford(price)) return true;
                }
            }
            return false;
        }

        private void StyleOfficeActions(OfficeProp board)
        {
            // Once the first load arrives, the terminal takes over from Watch.
            bool free = officeLesson == null && !w.CanInstallOilPipe;
            bool live = free && w.ContinuousMining && host.TutorialStep < 0;
            bool manage = manageCrew.Interactable && (w.ContinuousMining ? live && reportCrewGrowth : free);
            bool supply = live && !manage && reportFirstDraw && !board.Locked;
            bool watch = live && !manage && !supply && !host.IsPaused && observeCrew.Interactable &&
                !stockLight.gameObject.activeSelf && w.StageNumber == 1 && !w.HasLeftOffice &&
                w.DrawCount == 0 && w.Wallet.LifetimeEarnedCents.IsZero;
            manageCrew.SetKind(manage ? ButtonKind.Primary : ButtonKind.Secondary);
            observeCrew?.SetKind(watch ? ButtonKind.Primary : ButtonKind.Secondary);
            board.SetSignPriority(supply);
            if (w.TimedShifts)
                officeProps[(int)OfficeItem.Door].SetSignPriority((ReadyForShift || w.Crew.ActiveCount == 0) && !manage && !supply && !watch &&
                    !w.CanInstallOilPipe && (!stockLight.gameObject.activeSelf || officeLesson == StageHubRect((int)OfficeItem.Door)));
        }

        private void TickOffice(float dt)
        {
            if (MarketOpen) return;
            if (w.ContinuousMining) TickOfficeBathhouse();
            if (BathhouseOpen) return;
            if (TickStaff(dt)) return;
            int count=w.Crew.ActiveCount;
            bool showWorkshop = ShowWorkshopLauncher;
            if (workshopLauncher.gameObject.activeSelf != showWorkshop)
            {
                workshopLauncher.gameObject.SetActive(showWorkshop);
                PlaceCrewLauncher(showWorkshop);
            }
            if (staffView != hud.LogicalSize || count != roomStaff)
            {
                PlaceObserveButton();
                FitCrew(count);
                if (staffView != hud.LogicalSize) FrameOfficeAtRest();
                else
                {
                    // Preserve the stretch of floor the player was watching.
                    float roomZoom=RoomScale(staffView);
                    officePan.Frame((AnnexWidth*roomZoom-officeRoom.anchoredPosition.x) /
                        Mathf.Max(1,OfficeWidth*roomZoom-staffView.x));
                }
                PlaceOffice(officePan.Fraction);
                officeActors.FrameFloor(AnnexWidth);
            }
            var board = officeProps[(int)OfficeItem.Board];
            bool locked = !StageResumesOpen;
            if (officeLocked != locked)
            {
                officeLocked = locked;
                board.SetHiring(locked, locked ?
                    ColonyText("복귀 후 이용 가능", "Available after return", "帰還後に利用可能") : loc.T("stage.resumes"));
            }

            bool ready = !stageBusy && !ColonyMapOpen && !ConfirmOpen;
            Vector2 view = hud.LogicalSize;
            if (ready)
            {
                officePan.Read(host.PointerScreen, OfficeWidth * RoomScale(view), view.x, dt);
                if (officeSensitivity != officePan.Sensitivity)
                {
                    officeSensitivity = officePan.Sensitivity;
                    guideKey.gameObject.SetActive(false);
                    UiKit.Stretch(panCaption.rectTransform,8,2,8,0);
                    panNotice = 1.25f;
                    panCaption.text = ColonyText("휠 감도", "Pan sensitivity", "移動感度") + "   " +
                        Mathf.RoundToInt(100 * officeSensitivity) + "%";
                }
            }
            if (panNotice > 0 && (panNotice -= dt) <= 0)
            {
                panCaption.text = GuideText();
                guideKey.gameObject.SetActive(true);
                UiKit.Stretch(panCaption.rectTransform,70,2,8,0);
            }
            PlaceOffice(officePan.Fraction);
            officeActors.Tick(-1);
            if (displayedCrew != officeActors.WaitingCount)
            {
                displayedCrew = officeActors.WaitingCount;
                hubCrewCount.text = UiFmt.Count(w.Crew.ActiveCount);
                manageCrew.SetInteractable(displayedCrew > 0);
            }
            float scale = officeRoom.localScale.x;
            Vector2 origin = -officeRoom.anchoredPosition / scale;
            Rect visible = new Rect(origin, (view - new Vector2(0, 92)) / scale);
            var keyboard = Keyboard.current;
            bool inspect = ready && !officePan.Dragging && !officeActors.Hovering;
            bool all = inspect && ((keyboard != null && keyboard.leftAltKey.isPressed) ||
                RectTransformUtility.RectangleContainsScreenPoint(guideArea, host.PointerScreen,
                    ViewSize.Offscreen ? host.CameraCtl.Cam : null));
            bool expand = all || panNotice > 0;
            if (panCaption.enabled != expand)
            {
                panCaption.enabled = expand;
                guideEye.enabled = !expand;
                guideArea.sizeDelta = new Vector2(expand ? 236 : 124, 54);
            }
            if (w.ContinuousMining) ShowReportNames(all || (inspect &&
                RectTransformUtility.RectangleContainsScreenPoint(officeReport, host.PointerScreen,
                    ViewSize.Offscreen ? host.CameraCtl.Cam : null)));
            int hover = -1, lesson = -1, available = 0;
            for (int i = 0; i < officeProps.Length; i++)
            {
                var prop = officeProps[i];
                if (ready && prop.isActiveAndEnabled && !prop.Locked) available |= 1 << i;
                if (inspect && prop.Hovered) hover = i;
                if (inspect && officeLesson == prop.Bounds) lesson = i;
                prop.ShowLabel(all || (inspect && prop.Hovered), visible);
            }
            // Alt clamps labels to the viewport. Stack the two desk labels only
            // if a cropped view would place them on top of each other.
            if (all)
            {
                var left = officeProps[(int)OfficeItem.Desk].Label;
                var right = officeProps[(int)OfficeItem.Operations].Label;
                if (right.anchoredPosition.x - left.anchoredPosition.x < (left.rect.width + right.rect.width) * .5f)
                    right.anchoredPosition += Vector2.down * 56;
            }
            if (ready && w.ContinuousMining && bathDoor.Interactable)
            {
                available |= 1 << (int)OfficeItem.Bathhouse;
                if (inspect && bathDoor.Fx.Hover) hover = (int)OfficeItem.Bathhouse;
            }
            if (w.ContinuousMining)
            {
                TickMarketMonitor(all);
                if (ready) available |= 1 << (int)OfficeItem.Market;
                if (inspect && marketDoor.Fx.Hover) hover = (int)OfficeItem.Market;
                if (inspect && (officeLesson == marketDoor.Rt ||
                    (host.TutorialStep < 0 && w.Market.Trades == 0 && stockLight.gameObject.activeSelf &&
                     !reportCrewGrowth && !reportFirstDraw && !w.CanInstallOilPipe)))
                    lesson = (int)OfficeItem.Market;
            }
            officeActors.RespectCaptions(officeProps);
            bool teaching = hover < 0 && !all && lesson >= 0;
            int focus = teaching ? lesson : hover;
            if (focus >= 0 && (available & (1 << focus)) == 0) focus = -1;
            StyleOfficeActions(board);
            officeDetails.Tick(available, focus,
                inspect && !all && hover < 0 && !teaching && !DeviceSettings.ReduceMotion, dt);
        }

        private void ReturnToOffice()
        {
            if (stageBusy || Commuting || w.StagePhase != StagePhase.Running) return;
            if (!w.ContinuousMining && w.ReturningToPost) w.CancelReturn();
            else
            {
                if (w.ContinuousMining && host.IsPaused) host.TogglePause();
                w.RequestStageEnd();
            }
            stripPoll = 0f;
        }

        private void StartDig()
        {
            if (stageBusy || w.ShiftPending || hubRoot == null || StagePageOpen || ConfirmOpen || ColonyMapOpen ||
                host.MenuOpen || w.StagePhase != StagePhase.Hub) return;

            stageBusy = true;
            // The first trip introduces the door. Later visits only use a
            // short wipe; the crew are already at their work faces.
            skippedRun = w.ContinuousMining ? w.HasLeftOffice || DeviceSettings.ReduceMotion : w.SkipCommute;
            if (!skippedRun) officeControls.gameObject.SetActive(false);
            SetOfficeTargetsActive(false);
            UiTooltip.Press();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            RectTransform cover = OfficeLayer("Departure diamonds", (RectTransform)layer.parent);
            UiKit.OwnCanvas(cover, true);
            commuteWipe = cover.gameObject.AddComponent<OfficeDiamondWipe>();
            commuteWipe.raycastTarget = true;
            commuteTime = skippedRun ? RunSeconds : 0;
            TickCommute(0);
        }

        internal void SkipOfficeRun()
        {
            if (!Commuting || commuteTime >= RunSeconds) return;
            skippedRun = true;
            commuteTime = RunSeconds;
        }

        // One presentation clock, independent of pause and the mine's speed.
        // The wipe lives above the whole HUD so that it survives removing the office.
        private void TickCommute(float dt)
        {
            commuteTime += dt * (w.ContinuousMining ? (skippedRun ? 6f : 3.5f) : 1f);
            float t = CommuteSeconds;
            const float swap = RunSeconds + CoverSeconds;
            const float uncover = swap + HoldSeconds;
            const float end = uncover + RevealSeconds;
            if (hubRoot != null)
            {
                officePrompt.gameObject.SetActive(t < RunSeconds);
                if (!skippedRun) AnimateDeparture(t);
                // A shift may end while the owner is on the way through the door.
                // Keep the office available for settlement instead of entering a new shift.
                if (t >= swap && !w.ShiftPending)
                {
                    hud.Panels.Close();
                    HideHub();
                    if (w.ContinuousMining && host.IsPaused) host.TogglePause();
                    w.StartStage();
                    stageSeen = w.StagePhase;
                    if (w.ContinuousMining)
                        host.CameraCtl.LookAt(w.Player.Motor.X, w.Player.Motor.Y + .6);
                    else host.CameraCtl.ReturnToPlayer();
                }
            }
            float amount = t < uncover ? (t - RunSeconds) / CoverSeconds : (end - t) / RevealSeconds;
            commuteWipe.SetCover(Mathf.Clamp01(amount));
            if (t < end) return;
            commuteWipe.gameObject.SetActive(false);
            Object.Destroy(commuteWipe.gameObject);
            commuteWipe = null;
            stageBusy = false;
        }

        private void AnimateDeparture(float t)
        {
            officeActors.Tick(Mathf.Min(t, RunSeconds));
            float open = officeActors.DoorOpen01;
            officeOpening.gameObject.SetActive(open > 0);
            officeLeaf.sizeDelta = new Vector2(DoorLeaf.width * Mathf.Cos(1.46f * open), DoorLeaf.height);
            // Reframe before the leader starts running even if the camera was left at the lockers.
            float travel=Mathf.Max(1,OfficeWidth-hud.LogicalSize.x/RoomScale(hud.LogicalSize));
            float start = Mathf.SmoothStep(officePan.Fraction, Mathf.Max(0,1-120f/travel), t / .28f);
            float pan = Mathf.SmoothStep(start, 1, Mathf.InverseLerp(975, 1560, officeActors.LeaderX));
            PlaceOffice(pan, Mathf.SmoothStep(0f, 1f, t / .42f));
        }
    }
}
