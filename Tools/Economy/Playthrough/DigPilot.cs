using System;

namespace DeepMine
{
    /// <summary>
    /// Issues ordinary player orders. The caller drives the clock, workers, purchases and shift changes.
    /// The pilot never moves the miner directly, edits terrain or sells inventory itself.
    /// </summary>
    public sealed class DigPilot
    {
        readonly GameWorld w;
        readonly PlayerAgent p;
        double nextDecision, nextDescent, idleSince, lastX, lastY;
        double lastFailure = -1e9;
        int attempts;

        readonly int losses;
        readonly double crewStart;
        bool moveToPost;
        readonly bool explore, orders;
        PlayerCommand lateral;
        int sideSign;
        public int LeftAims { get; private set; }
        public int RightAims { get; private set; }
        public int LeftPicks { get; private set; }
        public int RightPicks { get; private set; }
        public int Rallies { get; private set; }
        int directOrders;
        double nextRally;
        int directedOrders;
        double turnBackAt = double.PositiveInfinity;

        // A detour only occupies a short window of a completed shift. The
        // normal return, inactivity and failed-order rules still apply.
        public bool PursuingRelic => explore && losses == 0 && attempts < 3 && directedOrders < 80 &&
            w.Clock.SimTime < turnBackAt && p.CanStartMining &&
            w.RelicBearing(out _, out _, out _);

        public DigPilot(GameWorld world, int losses, bool explore = true, bool orders = true)
        {
            this.explore = explore;
            this.orders = orders;
            this.losses = losses;
            // A second collapse at the same depth band is a reason to change
            // plans. Move onto the post and let the crew pioneer a different
            // route before returning to the face. This costs normal game time.
            moveToPost = losses >= 2 && world.Crew.Count > 0;
            crewStart = moveToPost ? world.Clock.SimTime + 90 : double.NegativeInfinity;
            w = world;
            p = world.Player;
            idleSince = w.Clock.SimTime;
        }

        // Measure only voluntarily following a marker or relic. Clearing the
        // footing, escaping a cave-in and unblocking a shaft never count.
        bool ExploreClick(long x, long y, double targetX, double targetY)
        {
            var command = p.EnqueueAimedMine(x, y, targetX, targetY);
            if (command == null) return false;
            double dx = targetX - p.Motor.X, dy = targetY - p.Motor.Y;
            if (Math.Abs(dx) >= .12 && 2 * Math.Abs(dx) >= Math.Abs(dy))
            {
                lateral = command;
                sideSign = Math.Sign(dx);
                if (sideSign < 0) LeftAims++; else RightAims++;
            }
            return true;
        }

        public void ObserveStrike(Agent agent, MiningShape shape, StrikeResult result)
        {
            if (agent != p || lateral == null || p.Current != lateral) return;
            lateral = null;
            if (result.Removed <= 0) return;
            if (sideSign < 0) LeftPicks++; else RightPicks++;
        }

        // The simulation has no camera or fog texture. Only follow an ordinary
        // seam if we can prove that a nearby surface is open. Use less than
        // the full-brightness radius, and the same two-mark opening limit.
        private bool VisibleTarget(out long x, out long y)
        {
            x = y = 0;
            w.TickExploration(0);
            bool lamp = w.LanternSignalMeters>0;
            long near = (long)(w.Defs.Balance.revealNearMeters * WorldConstants.CellsPerMeter * .7);
            long foot = DMath.CellOfMeters(p.Motor.Y);
            int seams = 0;
            foreach (var f in w.LocalFinds)
            {
                if (f.Kind == FindKind.Seam && !lamp)
                {
                    if (w.StageNumber == 1 && ++seams > 2) continue;
                    // The first solid cell along this ray must be within 24 cm
                    // of the marker. Rare silhouettes remain visible in darkness.
                    if (!MiningTargeting.ResolveImpactCell(w, p, f.X, f.Y, out long faceX, out long faceY)) continue;
                    long dx = f.X-faceX, dy = f.Y-faceY;
                    if (dx*dx + dy*dy > near*near) continue;
                }
                if (f.Y - foot > 42 || !w.Terrain.IsSolid(f.X, f.Y) ||
                    !MiningTargeting.ResolveImpactCell(w, p, f.X, f.Y, out long hx, out long hy) ||
                    !StageDigAim.Diggable(w, p, hx, hy) || w.Generator.NextToMelt(hx,hy)) continue;
                x = hx;
                y = hy;
                return true;
            }
            return false;
        }

        // No coordinates of hidden objects are read here. Aim along the same
        // eight-way signal and proximity band presented by the field HUD.
        private bool FollowSignal()
        {
            if (!PursuingRelic || !w.RelicBearing(out int dx, out int dy, out int band)) return false;
            bool close = band == 1;
            // Steep signals should not distract us from normal downward cuts.
            if (!w.StageCleared && !close && (dx == 0 || band == 4 && dy != 0)) return false;
            var eye = p.ReachOrigin(w);
            double vx = dx == 0 ? 0 : dx;
            double vy = dy == 0 ? -.15 : dy * (dx == 0 ? 1 : .67);
            for (int sweep = 0; sweep < 3; ++sweep)
            {
                double aimX = eye.x + (sweep == 2 ? 0 : vx * 2.4);
                double aimY = eye.y + (sweep == 0 ? vy * 2.4 : sweep == 1 ? -.26 : -1);
                if (!TerrainQuery.Raycast(w.Terrain, eye.x, eye.y, aimX, aimY, 2.8,
                    out long x, out long y, out _)) continue;
                if (!StageDigAim.IsTarget(w,p,x,y) || w.Generator.NextToMelt(x,y)) continue;
                double mx = (x+.5) * WorldConstants.CellSize, my = (y+.5) * WorldConstants.CellSize;
                if (!close && sweep == 2 && dx != 0 && dy >= 0) continue;
                if (StageDigAim.Resolve(w,p,mx,my,out long tx,out long ty,out _,out _,out _) &&
                    ExploreClick(tx,ty,mx,my))
                {
                    ++directedOrders;
                    return true;
                }
            }
            return false;
        }

        public void Step()
        {
            double now = w.Clock.SimTime;
            if (w.StagePhase != StagePhase.Running || w.ReturningToPost || p.StageOut || now < nextDecision) return;
            if (moveToPost)
            {
                moveToPost = false;
                if (orders) w.SetCrewOrder(CrewOrder.Down);
                p.IssueMove(w, w.StageSalePoint.x, w.StageSalePoint.y);
                return;
            }
            if (now < crewStart && !w.StageCleared) return;
            if (p.IsSwinging || p.Job != null || p.UnloadTimer > 0)
            {
                idleSince = now;
                attempts = 0;
                return;
            }
            if (p.LastFailTime > lastFailure)
            {
                lastFailure = p.LastFailTime;
                attempts++;
                nextDecision = now + .25;
                return;
            }
            var motor = p.Motor;
            if (Math.Abs(motor.X - lastX) + Math.Abs(motor.Y - lastY) > .04)
            {
                idleSince = now;
                lastX = motor.X;
                lastY = motor.Y;
            }
            if (w.StageCleared && double.IsPositiveInfinity(turnBackAt)) turnBackAt = now + 40;
            bool finished = (w.StageCleared && !PursuingRelic) || !p.CanStartMining;
            if (p.PendingCount != 0)
            {
                // Keep an active route until the objective is finished or movement stalls.
                if (!finished && now - idleSince < 8) return;
                p.CancelAll(w);
                attempts++;
            }
            idleSince = now;
            // Automatic unloading leaves the miner at the face. No sell order or
            // trip back to a remembered cell is part of the player's input.
            if (finished || !motor.Settled || motor.SinkPending(w.Nav)) return;
            if (p.ReadyToStrike(w) && FollowSignal()) return;
            if (losses == 0 && motor.Y + w.StageDeepMeters > 1.2 && now >= nextDescent &&
                (!w.StageCleared || motor.Y > w.StageSalePoint.y - 1))
            {
                nextDescent = now + 5;
                double x = w.StageDeepCellX * WorldConstants.CellSize;
                double y = .15 - w.StageDeepMeters;
                if (w.FindStandNodeNear(x, y, out int nx, out int ny))
                {
                    var dest = w.Nav.FootOf(nx, ny);
                    if (dest.y < motor.Y - .6)
                    {
                        p.IssueMove(w, dest.x, dest.y);
                        return;
                    }
                }
            }
            if (!p.ReadyToStrike(w)) return;
            // Follow a visible nearby marker with ordinary aimed pick orders.
            // Keep descending between detours, even if a wall hides several finds.
            if (explore && losses == 0 && attempts < 2 && ++directOrders % 3 != 0 &&
                VisibleTarget(out long markerX, out long markerY))
            {
                double ax = (markerX + .5) * WorldConstants.CellSize, ay = (markerY + .5) * WorldConstants.CellSize;
                if (StageDigAim.Resolve(w, p, ax, ay, out long hitX, out long hitY, out _, out _, out _) &&
                    ExploreClick(hitX, hitY, ax, ay))
                {
                    if (orders && w.Crew.Count >= 2 && now >= nextRally && w.SetCrewOrder(CrewOrder.Rally))
                    {
                        Rallies++;
                        nextRally = now + 30;
                    }
                    return;
                }
            }
            // After a fall into magma, carve a side tunnel from the post before descending.
            if (losses > 0)
            {
                int direction = losses % 2 == 1 ? -1 : 1;
                double drift = (motor.X - w.StageSalePoint.x) * direction;
                if (drift < 8 + 5 * losses && attempts < 3)
                {
                    double ax = motor.X + direction * 2.6;
                    double ay = motor.Y + .35;
                    if (StageDigAim.Resolve(w, p, ax, ay, out long tx, out long ty, out _, out _, out _)
                        && p.EnqueueAimedMine(tx, ty, ax, ay) != null) return;
                }
            }
            long cx = DMath.CellOfMeters(motor.X);
            long cy = DMath.CellOfMeters(motor.Y);
            // A starter pick is narrower than the boots. Clear both halves of the
            // ledge before digging further down so a narrow slit won't trap the miner.
            if (cy > w.StageFloorCellY)
            {
                int span = w.Stage.digSizes[p.RangeLevel];
                int half = span < 20 ? 5 : 0;
                for (long sy = cy - 1; sy >= Math.Max(cy - 25, w.StageFloorCellY); --sy)
                {
                    if (ClickFace(cx + half, sy) || (half > 0 && ClickFace(cx - half, sy))) return;
                    if (ClickFace(cx - 10, sy) || ClickFace(cx + 9, sy)) return;
                }
                // Aim again from the current foothold. A click on a distant wall that
                // has no route is not useful while a nearer edge can still be mined.
                for (int k = 0; k < 10; k++)
                {
                    double x = motor.X + (k % 2 == 0 ? 1 : -1) * (.1 + (k / 2) * .15);
                    double y = Math.Max(-w.StageGoalDepth, motor.Y - .65);
                    if (!StageDigAim.Resolve(w, p, x, y, out long tx, out long ty, out _, out _, out _)) continue;
                    if (!StageDigAim.SwingTowards(w, p, tx, ty, out _, out _)) continue;
                    if (p.EnqueueAimedMine(tx, ty, x, y) != null) return;
                }
            }

            // Widen around unbreakable ground, a foundation or a changing face.
            int side = (attempts / 2) % 2 == 0 ? 1 : -1;
            for (int i = 0; i < 8; i++)
            {
                int lane = (i + attempts) % 8;
                double x = motor.X + side * ((lane & 1) == 0 ? 1 : -1) * (.25 + .55 * (lane / 2));
                double y = Math.Max(-w.StageGoalDepth + .12, motor.Y - .12);
                if (!StageDigAim.Resolve(w, p, x, y, out long tx, out long ty, out _, out _, out _)) continue;
                if (p.EnqueueAimedMine(tx, ty, x, y) != null) return;
            }
            // Walk towards another edge, allowing time for a failed request to settle.
            p.IssueMove(w, motor.X + side * (2 + attempts % 5), motor.Y);
            attempts++;
            nextDecision = now + .5;
        }

        bool ClickFace(long x, long y)
        {
            if (!StageDigAim.IsTarget(w, p, x, y)) return false;
            double mx = (x + .5) * WorldConstants.CellSize;
            double my = (y + .5) * WorldConstants.CellSize;
            if (!StageDigAim.Resolve(w, p, mx, my, out long tx, out long ty, out _, out _, out _)) return false;
            if (attempts >= 2 && !StageDigAim.SwingTowards(w, p, tx, ty, out _, out _)) return false;
            return p.EnqueueAimedMine(tx, ty, mx, my) != null;
        }
    }
}
