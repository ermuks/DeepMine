using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    public sealed partial class GameBootstrap
    {
        private void DrawQueueMarkers()
        {
            // My miner's own digs only, as Bone rings (Amber is money; critique round 2, I4): the one under way at
            // half strength, the ones waiting their turn fainter.
            PlayerAgent pl = world.Player;
            if (pl.Current != null && (pl.Current.Type == PlayerCommandType.Mine || pl.Current.Type == PlayerCommandType.Dig))
            {
                cursor.Marker(pl.Current.CellX, pl.Current.CellY, hud.QueueChipHot ? DigRingHot : DigRing);
            }
            for (int i = 0; i < pl.Queue.Count; i++)
            {
                if (pl.Queue[i].Type == PlayerCommandType.Mine || pl.Queue[i].Type == PlayerCommandType.Dig)
                {
                    cursor.Marker(pl.Queue[i].CellX, pl.Queue[i].CellY, hud.QueueChipHot ? DigRingHot : DigRingQueued);
                }
            }
        }

        /// <summary>
        /// The worker under the pointer: only the workers the crew's spatial hash keeps near it are looked at (the hash
        /// is rebuilt every half second of game time, so the search reaches a little further than a body). Of several,
        /// the earliest hired.
        /// </summary>
        private WorkerAgent WorkerAt(WorldPoint p)
        {
            double halfWidth = defs.Balance.agentWidthMeters * 0.5;
            double height = defs.Balance.agentHeightMeters;
            nearPointer.Clear();
            world.Crew.QueryNear(p.x, p.y, height + 2.0, nearPointer);
            WorkerAgent best = null;
            for (int i = 0; i < nearPointer.Count; i++)
            {
                WorkerAgent a = nearPointer[i];
                if (Math.Abs(p.x - a.Motor.X) < halfWidth && p.y >= a.Motor.Y && p.y <= a.Motor.Y + height && (best == null || a.Id < best.Id))
                {
                    best = a;
                }
            }
            nearPointer.Clear();
            return best;
        }

        /// <summary>True when the hover text was built from these same values (then it is kept as it is).</summary>
        private bool SameHover(int kind, long a, long b, long c, long d)
        {
            if (kind == hoverKind && a == hoverA && b == hoverB && c == hoverC && d == hoverD && hoverText != null)
            { return true; }
            hoverKind = kind;
            hoverA = a;
            hoverB = b;
            hoverC = c;
            hoverD = d;
            return false;
        }

        /// <summary>True when the mode hint was built from these same values and is still the hint (then it is kept).</summary>
        private bool SameHint(int kind, long a, long b, long c, string reason)
        {
            kind += defs.Loc.IsKorean ? 0 : 16;
            if (kind == hintKind && a == hintA && b == hintB && c == hintC && ReferenceEquals(reason, hintReason) && !string.IsNullOrEmpty(modeHint))
            { return true; }
            hintKind = kind;
            hintA = a;
            hintB = b;
            hintC = c;
            hintReason = reason;
            return false;
        }

        /// <summary>The depth as Fmt.Depth writes it, as a number: centimetres under 1 km, metres from there.</summary>
        private static long DepthKey(double meters)
        {
            return meters < 1000.0 ? (long)Math.Round(meters * 100.0) : 1000000000L + (long)Math.Round(meters);
        }

        private void PointerNormal(WorldPoint p)
        {
            Localization loc = defs.Loc;
            long cx = p.CellX;
            long cy = p.CellY;
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            WorkerAgent hoveredWorker = WorkerAt(p);
            bool solid = world.Terrain.IsSolid(cx, cy);
            int lang = loc.IsKorean ? 0 : 16;
            if (hoveredWorker != null)
            {
                cursor.HideBrush();
                if (!SameHover(1 + lang, hoveredWorker.Id, (long)hoveredWorker.State, hoveredWorker.Backpack.MassGrams, hoveredWorker.Backpack.CapacityGrams))
                {
                    hoverText = hoveredWorker.Name(loc.IsKorean) + "\n" + loc.T("state." + hoveredWorker.State) + " · " + Fmt.Mass(hoveredWorker.Backpack.MassGrams) + "/" + Fmt.Mass(hoveredWorker.Backpack.CapacityGrams) + "\n" + loc.T("hint.lclick_select");
                }
                hud.HoverText = hoverText;
            }
            else if (f != null && !solid)
            {
                cursor.HideBrush();
                if (!SameHover(2 + lang, f.id, (long)f.kind, 0, 0))
                {
                    // The name alone: what a right click does here is learnt by doing it once.
                    hoverText = loc.T("facility." + f.kind);
                }
                hud.HoverText = hoverText;
            }
            else if (solid && world.IsBridgeCell(cx, cy))
            {
                // A bridge's planks: no dig outline, they are walked on (a right click goes there).
                cursor.HideBrush();
                if (!SameHover(5 + lang, DepthKey(-p.y), 0, 0, 0))
                {
                    hoverText = loc.T("build.name.bridge") + "\n" + Fmt.Depth(-p.y);
                }
                hud.HoverText = hoverText;
            }
            else if (solid && !terrainRenderer.IsRevealed(cx, cy))
            {
                // Too far from any open space to see what the rock holds: the outline goes to the face a click would strike.
                long ux;
                long uy;
                if (StrikeCellAt(cx, cy, false, out ux, out uy))
                {
                    long ux0;
                    long uy0;
                    long ux1;
                    long uy1;
                    MiningTargeting.BuildShape(world, world.Player, defs.GetTool(world.Player.ToolId), ux, uy).Bounds(out ux0, out uy0, out ux1, out uy1);
                    cursor.ShowBrush(ux0, uy0, ux1, uy1, Theme.Bone);
                    cursor.ShowLeash(p.x, p.y);
                }
                else
                {
                    cursor.HideBrush();
                }
                if (!SameHover(3 + lang, DepthKey(-p.y), 0, 0, 0))
                {
                    // Unseen ground already looks unseen: only the depth is worth a glance.
                    hoverText = Fmt.Depth(-p.y);
                }
                hud.HoverText = hoverText;
            }
            else if (solid)
            {
                // The outline is what one left click removes: one swing at the open face nearest to the pointer.
                byte mat = world.Terrain.GetMaterial(cx, cy);
                MaterialDef d = defs.Materials.Get(mat);
                ToolDef tool = defs.GetTool(world.Player.ToolId);
                long ex;
                long ey;
                bool exposed = StrikeCellAt(cx, cy, false, out ex, out ey);
                MiningShape shape = MiningTargeting.BuildShape(world, world.Player, tool, ex, ey);
                long x0;
                long y0;
                long x1;
                long y1;
                shape.Bounds(out x0, out y0, out x1, out y1);
                MaterialDef struck = exposed ? defs.Materials.Get(world.Terrain.GetMaterial(ex, ey)) : d;
                bool tooHard = struck != null && struck.Hardness > world.Player.Power;
                // Bone over every ground (green vanished on the grass), Danger for rock too hard (critique round 3, C6).
                Color c = !exposed ? Theme.Mid : (tooHard ? Theme.Danger : Theme.Bone);
                cursor.ShowBrush(x0, y0, x1, y1, c);
                cursor.ShowLeash(p.x, p.y);
                if (!SameHover(4 + lang, mat, DepthKey(-p.y), (long)(world.SellMultiplierPermille * 10), tooHard ? 1 : 0))
                {
                    string price = d != null ? UiFmt.Money(SaleService.PriceOf(d, 1, world.SellMultiplierPermille)) : "";
                    hoverText = (d != null ? d.Name(loc.IsKorean) : "?") + "  · " + loc.F("hint.material", d != null ? d.Hardness : 0, d != null ? Fmt.Mass(d.MassGrams) : "", price) + "\n" + Fmt.Depth(-p.y) + (tooHard ? "\n<color=#FF6B5C>" + loc.T("fail.too_hard") + "</color>" : "\n" + loc.T("hint.dig"));
                }
                hud.HoverText = hoverText;
            }
            else
            {
                cursor.HideBrush();
            }
            if (input.RightClick.WasPressedThisFrame())
            {
                OrderAt(p);
            }
        }

        /// <summary>
        /// The cell one left click strikes: the open face nearest to the pointed cell (a few cells away at most), or else
        /// the nearest face my miner can break within the dig reach of the pointer. False when there is none (the out
        /// cell is then the pointed one). The pointer asks every frame, so the answer is kept for a few frames per cell;
        /// a click asks afresh.
        /// </summary>
        private bool StrikeCellAt(long cx, long cy, bool fresh, out long tx, out long ty)
        {
            if (!fresh && cx == strikeFromX && cy == strikeFromY && Time.frameCount - strikeFrame < 6)
            {
                tx = strikeToX;
                ty = strikeToY;
                return strikeFound;
            }
            strikeFromX = cx;
            strikeFromY = cy;
            strikeFrame = Time.frameCount;
            strikeTooHard = false;
            strikeFound = TerrainQuery.FindNearestExposed(world.Terrain, cx, cy, 8, out strikeToX, out strikeToY);
            if (!strikeFound)
            {
                bool anySolid;
                DigTargeting.Scan(world, cx, cy, DigTargeting.HalfCells(world), world.Player.Power, digScratch, out anySolid, out strikeTooHard);
                if (digScratch.Count > 0)
                {
                    strikeToX = digScratch[0].X;
                    strikeToY = digScratch[0].Y;
                    strikeFound = true;
                }
                else if (TerrainQuery.FindNearestFace(world.Terrain, cx, cy, TerrainQuery.FaceRadius, TerrainQuery.FaceStride, out strikeToX, out strikeToY) || FaceTowardPlayer(cx, cy))
                {
                    // Buried ground: the strike goes to the nearest open face instead of being refused.
                    strikeFound = true;
                }
                else
                {
                    strikeToX = cx;
                    strikeToY = cy;
                }
            }
            tx = strikeToX;
            ty = strikeToY;
            return strikeFound;
        }

        /// <summary>What the right button does at this place in the world (automation: the same order, without the mouse).</summary>
        public void RightClickAt(double x, double y)
        {
            OrderAt(new WorldPoint(x, y));
        }

        /// <summary>
        /// The right button: the camp or an outpost = walk there and sell, the terminal = walk there and open upgrades,
        /// anywhere else = walk there (to the nearest place to stand, for ground). Digging is the left button's (DigAt).
        /// </summary>
        private void OrderAt(WorldPoint p)
        {
            if (hud.Front.PlacingCrewSign) { hud.Front.CancelCrewSign(); return; }
            if (world.DispatchOnly || hud.Front.WorkshopOpen) return;
            long cx = p.CellX;
            long cy = p.CellY;
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            bool solid = world.Terrain.IsSolid(cx, cy);
            if (f != null && !solid && (f.IsSalePoint || f.kind == FacilityKind.UpgradeTerminal))
            {
                if (f.IsSalePoint)
                {
                    world.Player.IssueSell(world, f);
                    InputProbe.Log("order sell " + f.kind);
                }
                else
                {
                    world.Player.IssueInteract(world, f);
                    InputProbe.Log("order interact " + f.kind);
                }
                return;
            }
            Bridge deck = solid ? world.BridgeAt(p.x, p.y) : null;
            if (deck != null && world.IsBridgeCell(cx, cy))
            {
                // Planks are walked on, never dug: a click on the deck means "go and stand there".
                world.Player.IssueMove(world, p.x, deck.TopNy * WorldConstants.NavCellMeters);
                InputProbe.Log("order move_bridge " + InputProbe.F(p.x));
                return;
            }
            world.Player.IssueMove(world, p.x, p.y);
            // The click is answered where it sends him.
            cursor.Echo(cx, cy);
            InputProbe.Log("order move " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        /// <summary>
        /// The left button on ground in the normal view: walk within reach and strike it ONCE (more clicks wait their
        /// turn, up to the queue limit). Open space and the planks of a bridge: nothing.
        /// </summary>
        private void DigAt(WorldPoint p)
        {
            Localization loc = defs.Loc;
            long cx = p.CellX;
            long cy = p.CellY;
            if (!world.Terrain.IsSolid(cx, cy) || world.IsBridgeCell(cx, cy))
            { return; }
            long tx;
            long ty;
            if (!StrikeCellAt(cx, cy, true, out tx, out ty))
            {
                hud.ShowToast(loc.T(DigTargeting.AnyProtected(world, cx, cy) ? "fail.foundation" : (strikeTooHard ? "fail.too_hard" : "fail.not_exposed")), Theme.Red);
                InputProbe.Log("order dig_refused");
                return;
            }
            if (!world.Player.EnqueueMine(tx, ty))
            {
                hud.ShowToast(loc.F("toast.queue_full", world.Player.QueueLimit), Theme.Red);
                InputProbe.Log("order dig_queue_full");
                return;
            }
            // One click, one strike: the click is answered where it strikes.
            cursor.Echo(tx, ty);
            InputProbe.Log("order dig " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        /// <summary>
        /// The left button on the world: a drag moves the view (past PointerGesture.DragThresholdPixels), a click digs
        /// (ClickAt). A press that starts on the HUD or a window belongs to it and starts nothing here.
        /// </summary>
        private void TickPanGesture(Vector2 screen, bool overUi, WorldPoint p, bool pressed, bool released)
        {
            if (mode != InteractionMode.Normal)
            {
                leftGesture.Cancel();
                cameraCtl.ExternalDrag = false;
                return;
            }
            if (pressed && !overUi)
            {
                leftGesture.Begin(screen);
            }
            if (!leftGesture.Active)
            { return; }
            bool wasDragging = leftGesture.Dragging;
            Vector2 d = leftGesture.Move(screen);
            if (leftGesture.Dragging)
            {
                if (!wasDragging)
                {
                    InputProbe.Log("pan_begin");
                }
                cameraCtl.ExternalDrag = true;
                cameraCtl.PanByPixels(d);
            }
            if (released)
            {
                bool dragged = leftGesture.Dragging;
                bool click = leftGesture.End();
                cameraCtl.ExternalDrag = false;
                if (dragged)
                {
                    InputProbe.Log("pan_end " + InputProbe.F(cameraCtl.FocusX) + " " + InputProbe.F(cameraCtl.FocusY));
                }
                if (click && !overUi)
                {
                    ClickAt(p);
                }
            }
        }

        /// <summary>A left click selects one destination under stage rules and queues a dig otherwise.</summary>
        public void JoinDispatch()
        {
            if (world == null || !world.JoinDispatch()) return;
            MineAudio.Cue("join");
            hud.Front.CloseWorkshop();
            stageEdges.Clear();
            leftGesture.Cancel();
            StopHeldDig();
            cameraCtl.ExternalDrag = false;
            cameraCtl.ReturnToPlayer();
            SaveGame(true);
        }

        internal void CancelSignGesture()
        {
            // Cancelling with the mouse still down must not turn its
            // eventual release into a mining order.
            leftGesture.Cancel();
            cameraCtl.ExternalDrag=false;
        }

        internal void ClickAt(WorldPoint p)
        {
            if (world.StageRules)
            {
                if (hud.Front.PlacingCrewSign) { hud.Front.PlaceCrewSign(p.CellX,p.CellY); return; }
                if (world.DispatchOnly || hud.Front.WorkshopOpen) return;
                StageStrikeAt(p);
                return;
            }
            DigAt(p);
        }

        /// <summary>
        /// The area tool is gone, but a save may still hold areas the player drew: CrewManager.SetZone(manual) leaves those
        /// ManualOrder and not Directed, while the director's areas are Directed and never ManualOrder. Nothing in the game
        /// could take a drawn area away any more, so those workers go back to free work when a world starts.
        /// </summary>
        private void ReleaseManualAreas()
        {
            List<WorkerAgent> crew = world.Crew.Workers;
            int n = 0;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (a.HasZone && a.ManualOrder && !a.Directed)
                {
                    world.Crew.SetOrder(a, WorkOrderMode.Auto);
                    n++;
                }
            }
            if (n > 0)
            {
                Debug.Log("[DeepMine] Manual work areas released on load: " + n);
            }
        }

        /// <summary>The bought instant return (G or the card button): my miner only, backpack kept, no waiting time.</summary>
        public void RecallPlayer()
        {
            RecallResult r = world.TryRecallPlayer();
            InputProbe.Log("recall " + r);
            if (r == RecallResult.Done)
            {
                MineAudio.Cue("return");
                world.NoteIntervention(InterventionKind.Recall);
                cameraCtl.ReturnToPlayer();
                hud.ShowToast(defs.Loc.T("toast.recalled"), Theme.Gold);
                return;
            }
            if (r == RecallResult.Locked && Time.unscaledTime - recallToastAt > 3f)
            {
                recallToastAt = Time.unscaledTime;
                hud.ShowToast(defs.Loc.T("toast.recall_locked"), Theme.Red);
            }
        }

        private void PointerBuildOutpost(WorldPoint p)
        {
            Localization loc = defs.Loc;
            if (input.RightClick.WasPressedThisFrame())
            {
                SetMode(InteractionMode.Normal);
                return;
            }
            outpostPlan = world.PlanOutpost(p);
            cursor.ShowOutpostPlan(outpostPlan);
            string reason = outpostPlan.ReasonKey != null ? loc.T(outpostPlan.ReasonKey) : loc.T("build.ok");
            if (!SameHint(2, outpostPlan.Cost, 0, 0, outpostPlan.ReasonKey))
            {
                modeHint = loc.F("mode.outpost", UiFmt.Money(outpostPlan.Cost), reason);
            }
            if (!input.LeftClick.WasPressedThisFrame())
            { return; }
            if (!outpostPlan.Valid)
            {
                hud.ShowToast(reason, Theme.Red);
                return;
            }
            Facility built = world.BuildOutpost(outpostPlan);
            if (built != null)
            {
                world.NoteIntervention(InterventionKind.BuildOutpost);
                hud.ShowToast(loc.T("toast.outpost_built"), Theme.Cyan);
                SetMode(InteractionMode.Normal);
            }
        }

        private void PointerDemolish(WorldPoint p)
        {
            Localization loc = defs.Loc;
            if (input.RightClick.WasPressedThisFrame())
            {
                SetMode(InteractionMode.Normal);
                return;
            }
            modeHint = loc.T("mode.demolish");
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            Bridge deck = world.BridgeAt(p.x, p.y);
            if (deck != null)
            {
                cursor.ShowRect(deck.Nx0 * WorldConstants.NavCellMeters, (deck.TopNy - 1) * WorldConstants.NavCellMeters, (deck.Nx1 + 1) * WorldConstants.NavCellMeters, deck.TopNy * WorldConstants.NavCellMeters, Theme.Red);
            }
            else if (f != null && f.kind == FacilityKind.Outpost)
            {
                cursor.ShowRect(f.x - f.halfWidth, f.y, f.x + f.halfWidth, f.y + 2.2, Theme.Red);
            }
            else
            {
                cursor.HideRect();
            }
            if (!input.LeftClick.WasPressedThisFrame())
            { return; }
            if (deck != null)
            {
                world.DemolishBridge(deck);
                world.NoteIntervention(InterventionKind.Demolish);
                hud.ShowToast(loc.T("toast.bridge_removed"), Theme.Cyan);
                return;
            }
            if (f != null && f.kind == FacilityKind.Outpost)
            {
                world.DemolishOutpost(f);
                world.NoteIntervention(InterventionKind.Demolish);
                hud.ShowToast(loc.T("toast.outpost_removed"), Theme.Cyan);
            }
        }
    }
}
