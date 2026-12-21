using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DeepMine
{
    public sealed partial class GameBootstrap
    {
        private void RecordStageEdge(InputAction.CallbackContext context)
        {
            if (world == null || !world.StageRules || menuOpen || mode != InteractionMode.Normal) return;
            // Both edges can arrive before Update. The UI module may close the window
            // before ProcessStageClicks raycasts, exposing terrain under the same tap.
            var front = hud?.Front;
            if (front != null && (front.StagePageOpen || front.SystemOpen || front.ConfirmOpen)) return;
            Vector2 at = context.control.device is Mouse mouse ? mouse.position.ReadValue() : input.PointerPosition;
            stageEdges.Add((at,context.performed));
        }

        private bool OverStageUi(Vector2 screen)
        {
            // Update can run before the UI module updates its hover cache.
            var system = EventSystem.current;
            if (system == null) return false;
            if (stageEventSystem != system)
            {
                stageEventSystem = system;
                stagePointer = new PointerEventData(system);
            }
            stagePointer.Reset();
            stagePointer.position = screen;
            system.RaycastAll(stagePointer, stageUiHits);
            bool over = stageUiHits.Count != 0;
            stageUiHits.Clear();
            return over;
        }

        private void ProcessStageClicks()
        {
            if (world.StageRules && !menuOpen && mode == InteractionMode.Normal &&
                !hud.Front.StageHubOpen && !hud.Front.StagePageOpen && !hud.Front.SystemOpen && !hud.Front.ConfirmOpen && !hud.KeyboardCaptured)
            {
                // Process input against the frame the player saw, before fast-forward
                // can advance the camera or land the old command's impact.
                foreach (var edge in stageEdges)
                {
                    bool over = OverStageUi(edge.screen);
                    if (edge.down && !over)
                        pressedGround = cameraCtl.ScreenToWorld(edge.screen);
                    TickPanGesture(edge.screen, over, pressedGround, edge.down, !edge.down);
                }
                if (leftGesture.Active)
                    TickPanGesture(input.PointerPosition, false, pressedGround, false, false);
            }
            else if (world.StageRules && leftGesture.Active)
            {
                leftGesture.Cancel();
                cameraCtl.ExternalDrag = false;
            }
            stageEdges.Clear();
        }

        private void HandleWorldPointer()
        {
            bool overUi = hud.PointerOverUi;
            Vector2 screen = input.PointerPosition;
            WorldPoint p = cameraCtl.ScreenToWorld(screen);
            cursor.BeginMarkers();
            cursor.TickEcho();
            DrawQueueMarkers();
            if (!world.StageRules)
                TickPanGesture(screen, overUi, p, input.LeftClick.WasPressedThisFrame(),
                    input.LeftClick.WasReleasedThisFrame() || !input.LeftClick.IsPressed());
            if (world.StageRules)
            {
                PointerStage(leftGesture.Active && !leftGesture.Dragging ? pressedGround : p, overUi);
                cursor.EndMarkers();
                return;
            }
            if (overUi)
            {
                // A world tooltip must not linger once the pointer is on a panel (only UI tips may show there).
                if (!hud.UiHover)
                {
                    hud.HoverText = null;
                }
                cursor.HideBrush();
                if (mode == InteractionMode.Normal)
                {
                    cursor.HideRect();
                }
                cursor.EndMarkers();
                return;
            }
            hud.HoverText = null;
            hud.UiHover = false;
            switch (mode)
            {
                case InteractionMode.Normal:
                    PointerNormal(p);
                    break;
                case InteractionMode.BuildOutpost:
                    PointerBuildOutpost(p);
                    break;
                case InteractionMode.Demolish:
                    PointerDemolish(p);
                    break;
            }
            cursor.EndMarkers();
        }

        private bool CanHoldDig()
        {
            if (world == null || !world.StageRules || world.StagePhase != StagePhase.Running ||
                world.ReturningToPost || world.Player.StageOut || !world.Player.CanStartMining ||
                (heldDigWorld != null && (heldDigWorld != world || heldDigRun != world.StageRuns)) ||
                (!Application.isFocused && !Application.isBatchMode) || !moveInput.DigHold.IsPressed() ||
                paused || mode != InteractionMode.Normal || menuOpen || hud.KeyboardCaptured ||
                hud.PointerOverUi || hud.Panels.Open != PanelId.None || hud.Front.SystemOpen ||
                hud.Front.ConfirmOpen || hud.Front.StagePageOpen || hud.Front.StageFading ||
                hud.Front.ColonyMapOpen || leftGesture.Active || input.LeftClick.IsPressed() ||
                input.MiddleClick.IsPressed() || input.RightClick.IsPressed() ||
                input.LeftClick.WasReleasedThisFrame() || input.RightClick.WasPressedThisFrame() ||
                input.MiddleClick.WasReleasedThisFrame() || input.Cancel.WasPressedThisFrame()) return false;
            var at = input.PointerPosition;
            return at.x >= 0 && at.y >= 0 && at.x < ViewSize.Width && at.y < ViewSize.Height;
        }

        private void StopHeldDig()
        {
            // Never touch a separately ordered action or interrupt an already committed swing.
            if (heldDigWorld != null && heldDigWorld == world && heldDigRun == world.StageRuns && heldDigOrder != null)
            {
                var p = world.Player;
                if (p.Current == heldDigOrder && heldDigOrder.Phase != CommandPhase.Acting && p.Queue.Count == 0)
                    p.CancelAll(world);
                else p.Queue.Remove(heldDigOrder);
            }
            heldDigWorld = null;
            heldDigOrder = null;
        }

        private void TickHeldDig(WorldPoint pointer)
        {
            // Only a fresh press can start a new sequence. A modal, sale, speed pause or
            // exhausted bag ends it even if the user keeps the key down through the change.
            if (heldDigWorld == null && !moveInput.DigHold.WasPressedThisFrame()) return;
            var p = world.Player;
            if (!CanHoldDig() || heldDigOrder?.Phase == CommandPhase.Failed ||
                (p.Current != null && p.Current.Type != PlayerCommandType.Mine))
            {
                StopHeldDig();
                return;
            }
            heldDigWorld = world;
            heldDigRun = world.StageRuns;
            if (p.PendingCount != 0 || p.IsSwinging || p.Job != null || !p.ReadyToStrike(world) ||
                ((p.Motor.Airborne || p.Motor.SinkPending(world.Nav)) &&
                 (aimTy + .5) * WorldConstants.CellSize <= p.Motor.Y)) return;
            // Use the same resolved face, walking rules, stamina and reward as a single click.
            // No backlog can form, even if the aim moves while the pick is falling.
            heldDigOrder = p.EnqueueAimedMine(aimTx, aimTy, pointer.x, pointer.y);
            if (heldDigOrder == null) StopHeldDig();
            else ReserveStrike(heldDigOrder, aimTx, aimTy);
        }

        /// <summary>
        /// Stage rules: a left click digs towards the pointer (TickPanGesture tells
        /// a click from a drag of the view), the right button sends him there (OrderAt). The outline shows where
        /// a click would land now. Automatic mining never captures the pointer.
        /// </summary>
        private void PointerStage(WorldPoint p, bool overUi)
        {
            hud.UiHover = overUi && hud.UiHover;
            if (!overUi)
            {
                hud.HoverText = null;
            }
            cursor.HideRect();
            PlayerAgent pl = world.Player;
            bool running = mode == InteractionMode.Normal && !hud.Front.WorkshopOpen &&
                world.StagePhase == StagePhase.Running && !world.ReturningToPost && !pl.StageOut;
            if (hud.Front.PlacingCrewSign)
            {
                StopHeldDig();
                cursor.HideBrush();
                cursor.HideReserve();
                AimInReach = false;
                aimShownFrame = -1;
                if (!running || input.RightClick.WasPressedThisFrame()) hud.Front.CancelCrewSign();
                else hud.Front.AimCrewSign(p.CellX, p.CellY, !overUi);
                return;
            }
            DrawReservation(running);
            if (overUi || !running)
            {
                StopHeldDig();
                cursor.HideBrush();
                return;
            }
            if (input.RightClick.WasPressedThisFrame())
            {
                OrderAt(p);
            }
            // The place a left click would dig, as the click itself resolves it (StageDigAim). Bright when he can strike it
            // from where he stands, dim when he has to go there first. Never highlight a rejected target.
            AimInReach = false;
            if (pl.CanStartMining && StageAimAt(p))
            {
                TickHeldDig(p);
                // A camera drag cannot land a strike. Keep a committed reservation,
                // but suppress the hover preview until the view is released.
                if (leftGesture.Dragging || input.MiddleClick.IsPressed())
                {
                    aimShownFrame = -1;
                    cursor.HideBrush();
                    return;
                }
                MiningShape shape = MiningTargeting.BuildShape(world, pl, defs.GetTool(pl.ToolId), aimTx, aimTy);
                bool here = StageDigAim.CanHit(world, pl, pl.Motor.X, pl.Motor.Y, aimTx, aimTy);
                AimInReach = here;
                aimShownFrame = Time.frameCount;
                if (heatFrame != aimFrame)
                {
                    heatFrame = aimFrame;
                    AimNearMagma = StageDigAim.OpensMagma(world, shape) && TerrainView != null && TerrainView.CanShowClue(aimTx,aimTy);
                }
                cursor.ShowRing((aimTx + 0.5) * WorldConstants.CellSize, (aimTy + 0.5) * WorldConstants.CellSize,
                    shape.Size * 0.5 * WorldConstants.CellSize, AimNearMagma ? Theme.Danger : here ? Theme.Bone : Theme.Mid,
                    inReach: here, hazard: AimNearMagma);
            }
            else
            {
                // A chain can remove the face before the player lands on the newly exposed
                // floor. Don't reserve a stale target in midair. Check the aim on landing.
                if (heldDigWorld != null && !pl.IsSwinging && !pl.Motor.Airborne && !pl.Motor.SinkPending(world.Nav))
                    StopHeldDig();
                cursor.HideBrush();
            }
        }

        public bool ExploreAim(out long x, out long y)
        {
            x = aimTx;
            y = aimTy;
            return aimOk && aimShownFrame == Time.frameCount && hud != null && !hud.PointerOverUi;
        }

        /// <summary>
        /// The pointer's StageDigAim answer, worked out again only when the pointer enters another cell, my miner moves,
        /// the ground changes, or after a few frames: the ring costs nothing while the pointer rests.
        /// </summary>
        private bool StageAimAt(WorldPoint p)
        {
            AgentMotor m = world.Player.Motor;
            long epoch = world.Terrain.ContentEpoch + world.Terrain.TotalCellsRemoved;
            if (p.CellX == aimFromX && p.CellY == aimFromY && m.X == aimFootX && m.Y == aimFootY && epoch == aimEpoch && Time.frameCount - aimFrame < 6)
            { return aimOk; }
            aimFromX = p.CellX;
            aimFromY = p.CellY;
            aimFootX = m.X;
            aimFootY = m.Y;
            aimEpoch = epoch;
            aimFrame = Time.frameCount;
            aimOk = StageDigAim.Resolve(world, world.Player, p.x, p.y, out aimTx, out aimTy, out _, out _, out _);
            return aimOk;
        }

        /// <summary>The reserved place's ring while its Mine order is waiting, under way or walking there.</summary>
        private void DrawReservation(bool running)
        {
            PlayerAgent pl = world.Player;
            if (reserved != null && (!running || (pl.Current != reserved && !pl.Queue.Contains(reserved))))
            {
                reserved = null;
            }
            if (reserved == null || !StageDigAim.IsTarget(world, pl, reserved.StrikeX, reserved.StrikeY))
            {
                cursor.HideReserve();
                return;
            }
            reserveX = (reserved.StrikeX + 0.5) * WorldConstants.CellSize;
            reserveY = (reserved.StrikeY + 0.5) * WorldConstants.CellSize;
            cursor.ShowReserve(reserveX, reserveY, reserveRadius, ReserveRing);
        }

        /// <summary>
        /// Stage rules, a left click: dig there. The place is reserved (one only: a new click replaces it) and my miner
        /// strikes the face, opening a route to a buried point if needed. A new
        /// aim can interrupt the wind-up, but a committed strike always settles.
        /// </summary>
        private void StageStrikeAt(WorldPoint p)
        {
            if (world.ReturningToPost) return;
            PlayerAgent pl = world.Player;
            if (world.StagePhase != StagePhase.Running || pl.StageOut)
            { return; }
            if (!pl.CanStartMining)
            {
                hud.RefuseDig(pl.Backpack.IsFull ? "fail.backpack_full" : "fail.no_stamina", p.CellX, p.CellY);
                MineAudio.Cue("reject");
                return;
            }
            // An invalid click must neither cancel a valid route nor reserve a blocked cell.
            PlayerCommand c = pl.ClickMine(world, p.x, p.y, speed);
            if (c == null)
            {
                InputProbe.Log("stage dig_refused");
                return;
            }
            StageAimIssued?.Invoke(c);
            ReserveStrike(c, c.StrikeX, c.StrikeY);
            InputProbe.Log("stage dig " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        private void ReserveStrike(PlayerCommand c, long ex, long ey)
        {
            PlayerAgent pl = world.Player;
            reserved = c;
            reserveX = (ex + 0.5) * WorldConstants.CellSize;
            reserveY = (ey + 0.5) * WorldConstants.CellSize;
            reserveRadius = MiningTargeting.BuildShape(world, pl, defs.GetTool(pl.ToolId), ex, ey).Size * 0.5 * WorldConstants.CellSize;
        }

        /// <summary>Last resort for ground far from any opening: the face met on the straight way to my miner, who stands in open space.</summary>
        private bool FaceTowardPlayer(long cx, long cy)
        {
            AgentMotor m = world.Player.Motor;
            long px = DMath.CellOfMeters(m.X);
            long py = DMath.CellOfMeters(m.Y + defs.Balance.agentHeightMeters * 0.5);
            return TerrainQuery.FaceToward(world.Terrain, cx, cy, px, py, out strikeToX, out strikeToY);
        }
    }
}
