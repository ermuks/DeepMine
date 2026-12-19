using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// The mine itself is already saved, down to the centimetre. Only save the history
    /// that cannot be inferred from its shape. Packed triplets keep JSON saves small.
    /// </summary>
    [Serializable]
    public sealed class ColonySave
    {
        public int[] trails; // anchor in cm (x,y), then crossings | neighbour mask | struck
        public int[] depots; // sale point in cm (x,y), then deliveries
        public double meters;
        public int passageCount, passageOpenings;
        public PassageVisit latestPassage;
        public int expressTrips, expressCarts, expressDeliveries, expressLayer, expressLoads;
        public double expressMeters, expressSaved, expressTravel, expressCartMeters, expressCartSaved;
        public ExpressGate[] expressGates;
        public RelayGate[] cutSpans;
        public int relayStock;
        public RelaySave relay;
    }

    public sealed partial class GameWorld
    {
        public const int ColonyRoadThreshold = 3;
        public const int ColonyRailThreshold = 10;
        public const int ColonyExpressThreshold = 25;

        // Each address is a metre square. The drawing anchor stays on the actual
        // route through the square. Eight bits describe only observed crossings.
        internal sealed class ColonyTile
        {
            internal int X, Y, Traffic, Links;
            internal bool Dug;
            internal bool LegacyBoost, Winch;
            internal double Mx => (X + .5) * WorldConstants.CellSize;
            internal double My => (Y + .5) * WorldConstants.CellSize;
            internal int Col => (int)Math.Floor(Mx);
            internal int Row => (int)Math.Floor(My);
            internal bool Road => Traffic >= ColonyRoadThreshold;
            internal bool Rail => Traffic >= ColonyRailThreshold;
        }

        internal sealed class ColonyDepot
        {
            internal int X, Y, Deliveries;
            internal double Mx => X * WorldConstants.CellSize;
            internal double My => Y * WorldConstants.CellSize;
        }

        private sealed class ColonyTrack
        {
            internal double X, Y;
            internal int Placement;
            internal bool Loaded, Express;
            internal double WinchStart;
            internal int GateLayer;
            internal PassageTrail Trail;
        }

        private readonly Dictionary<Agent, ColonyTrack> colonyTracks = new Dictionary<Agent, ColonyTrack>();
        private readonly Dictionary<long, ColonyTile> colonyIndex = new Dictionary<long, ColonyTile>(WaypointComparer.Instance);
        internal readonly List<ColonyTile> ColonyTiles = new List<ColonyTile>();
        internal readonly List<ColonyDepot> ColonyDepots = new List<ColonyDepot>();
        private int colonyRun;
        public int ColonyTileCount => ColonyTiles.Count;
        public int ColonyRoadCount { get; private set; }
        public int ColonyStationCount => ColonyDepots.Count;
        public int ColonyHauls { get; private set; }
        public double ColonyMeters { get; private set; }
        internal int ColonyRevision { get; private set; }

        internal ColonyTile ColonyAt(int col, int row)
        {
            colonyIndex.TryGetValue(DMath.PackXY(col, row), out ColonyTile t);
            return t;
        }

        // The first four directions (NE, N, NW, W) cover each bidirectional
        // segment exactly once when rendering the network.
        internal ColonyTile ColonyLink(ColonyTile t, int d)
        {
            if ((t.Links & (1 << d)) == 0) return null;
            return ColonyAt(t.Col + (d < 2 ? 1 - d : -1), t.Row + (d == 3 ? 0 : 1));
        }

        internal int ColonyRoadTier(ColonyTile tile)
        {
            if (tile == null || !tile.Road) return 0;
            if (tile.Traffic >= ColonyExpressThreshold && StageDeepMeters >= 300) return 3;
            return tile.Rail && StageDeepMeters >= 100 ? 2 : 1;
        }

        internal int LoadedSpeedBonus(ColonyTile tile) =>
            10 * ColonyRoadTier(tile) + (tile?.LegacyBoost == true ? 5 : 0);

        private ColonyTile RegisterColonyTile(int x, int y)
        {
            long key = DMath.PackXY((int)Math.Floor(x * WorldConstants.CellSize), (int)Math.Floor(y * WorldConstants.CellSize));
            if (colonyIndex.TryGetValue(key, out ColonyTile t)) return t;
            t = new ColonyTile { X = x, Y = y };
            ColonyTiles.Add(t);
            colonyIndex.Add(key, t);
            ColonyRevision++;
            return t;
        }

        public void OnColonyStrike(Agent a, MiningShape shape, StrikeResult result)
        {
            if (!StageRules || result == null || result.Removed <= 0 || a == null) return;
            // This is a work site, never evidence that a whole block or even the
            // centre of the strike is empty. The map reads air from TerrainStore.
            RegisterColonyTile((int)shape.CenterX, (int)Math.Min(-1, shape.CenterY)).Dug = true;
        }

        public void OnColonySale(Agent a, SaleReceipt r, Facility sale = null)
        {
            if (!StageRules || r == null || r.CellsSold <= 0 || a == null) return;
            // Sale can clear the pack on the same tick as arrival. Count the
            // last leg before invalidating the trail, including a short journey.
            if (colonyTracks.TryGetValue(a, out ColonyTrack track) && track.Loaded && colonyRun == StageRuns)
                FollowColonyRoute(a, track, false);
            Facility post = sale ?? StageSalePoint;
            if (post == null || !post.IsSalePoint) return;
            if (ContinuousMining && a is WorkerAgent && sale!=null && sale.id==StagePostId &&
                StageBaseDepth>=200 && relayStock<RelayCapacity) relayStock++;
            AddDepotDelivery((int)Math.Round(post.x * WorldConstants.CellsPerMeter),
                (int)Math.Round(post.y * WorldConstants.CellsPerMeter), 1);
        }

        private void AddDepotDelivery(int x, int y, int count)
        {
            ColonyDepot depot = null;
            for (int i = 0; i < ColonyDepots.Count; i++)
                if (ColonyDepots[i].X == x && ColonyDepots[i].Y == y) { depot = ColonyDepots[i]; break; }
            if (depot == null)
            {
                depot = new ColonyDepot { X = x, Y = y };
                ColonyDepots.Add(depot);
            }
            count = Math.Min(count, int.MaxValue - ColonyHauls);
            depot.Deliveries += count;
            ColonyHauls += count;
            ColonyRevision++;
        }

        // Movement only. Mine yield, stamina and unloaded path selection do not
        // depend on the map being open or on the speed at which it is rendered.
        public float ColonyTravelFactor(Agent miner)
        {
            if (!StageRules || miner == null || miner.Backpack.IsEmpty || miner.StageOut || miner.StageHidden ||
                !MineRunning) return 1f;
            float travel = LoadedTravelFactor(miner);
            if (ColonyRoadCount == 0) return travel;
            ColonyTile t = ColonyAt((int)Math.Floor(miner.Motor.X), (int)Math.Floor(miner.Motor.Y));
            return travel * (1f + .01f * LoadedSpeedBonus(t));
        }

        public void TickColony(float dt)
        {
            if (!StageRules || !MineRunning || dt <= 0f) return;
            if (colonyRun != StageRuns)
            {
                colonyRun = StageRuns;
                colonyTracks.Clear();
            }
            if (ContinuousMining) TickRelay(dt);
            TrackCarrier(Player);
            var workers = Crew.Workers;
            for (int i = 0; i < workers.Count; i++) TrackCarrier(workers[i]);
        }

        private void TrackCarrier(Agent a)
        {
            if (a.StageHidden || a.StageOut || a.Backpack.IsEmpty)
            {
                if (colonyTracks.TryGetValue(a, out ColonyTrack empty))
                {
                    empty.Loaded = empty.Express = false;
                    empty.Trail?.Reset();
                }
                return;
            }
            if (!colonyTracks.TryGetValue(a, out ColonyTrack track))
            {
                track = new ColonyTrack();
                colonyTracks.Add(a, track);
            }
            FollowColonyRoute(a, track, true);
        }

        private void FollowColonyRoute(Agent a, ColonyTrack t, bool loaded)
        {
            AgentMotor motor = a.Motor;
            double x = motor.X, y = motor.Y;
            double dx = x - t.X, dy = y - t.Y;
            double length2 = dx * dx + dy * dy;
            if (!a.IsPlayer && Mining.Passages != null)
            {
                if (!t.Loaded || t.Placement != motor.PlacementSerial || length2 > 2.25)
                {
                    t.Express = false;
                    t.Trail?.Reset();
                }
                else if (length2 > 0 && Mining.Passages.HasOpenings)
                {
                    if (t.Trail == null) t.Trail = new PassageTrail();
                    Mining.Passages.Move(a, t.Trail, t.X, t.Y, x, y);
                }
                if (!loaded) t.Trail?.Reset();
            }
            // A placement, sale teleport or slot transfer cannot draw a line
            // through rock. In normal play a step is a fraction of one metre.
            if (t.Loaded && t.Placement == motor.PlacementSerial && length2 > 0 && length2 <= 2.25)
            {
                ColonyMeters += Math.Sqrt(length2);
                int dc = (int)Math.Floor(x) - (int)Math.Floor(t.X);
                int dr = (int)Math.Floor(y) - (int)Math.Floor(t.Y);
                if ((dc | dr) != 0 && Math.Abs(dc) <= 1 && Math.Abs(dr) <= 1)
                {
                    var prev = RouteAnchor(t.X, t.Y);
                    var next = RouteAnchor(x, y);
                    // Only carriers that crossed the new gap can extend the
                    // track. Following one rail must not paint the whole mine.
                    if (t.Express && motor.DistanceTravelled - t.WinchStart < 65)
                        prev.Winch = next.Winch = true;
                    int direction = dr > 0 ? 1 - dc : dr < 0 ? 5 + dc : dc > 0 ? 7 : 3;
                    prev.Links |= 1 << direction;
                    next.Links |= 1 << ((direction + 4) & 7);
                    if (prev.Traffic == 0) prev.Traffic = 1;
                    if (next.Traffic < ushort.MaxValue && ++next.Traffic == ColonyRoadThreshold) ColonyRoadCount++;
                    ColonyRevision++;
                }
            }
            t.X = x;
            t.Y = y;
            if (!loaded && t.Express)
            {
                CompleteExpressDelivery(t, Facilities.SalePointAtFoot(x,y));
                t.Express = false;
            }
            t.Loaded = loaded;
            t.Placement = motor.PlacementSerial;
        }

        private ColonyTile RouteAnchor(double x, double y)
        {
            int cx = (int)DMath.CellOfMeters(x), cy = (int)DMath.CellOfMeters(y);
            var tile = RegisterColonyTile(cx, cy);
            if (tile.Traffic == 0) { tile.X = cx; tile.Y = cy; }
            return tile;
        }

        public ColonySave CaptureColony()
        {
            if (!StageRules) return null;
            var data = new ColonySave
            {
                meters = ColonyMeters, trails = new int[3 * ColonyTiles.Count], depots = new int[3 * ColonyDepots.Count],
                passageCount = PassageCount, passageOpenings = PassageOpenings, latestPassage = LatestPassage?.Copy(),
                expressTrips = ExpressTrips, expressCarts = ExpressCartTrips, expressDeliveries = ExpressDeliveries,
                expressLayer = expressLayer, expressLoads = expressLoads,
                cutSpans = cutSpans.ToArray(), relayStock = relayStock, relay = relay?.Copy(),
                expressMeters = ExpressMeters, expressSaved = ExpressSecondsSaved, expressTravel = ExpressTravelSeconds,
                expressCartMeters = ExpressCartMeters, expressCartSaved = ExpressCartSecondsSaved,
                expressGates = ContinuousMining ? Mining.Passages?.CaptureGates() : null
            };
            int p = 0;
            foreach (var tile in ColonyTiles)
            {
                data.trails[p++] = tile.X;
                data.trails[p++] = tile.Y;
                data.trails[p++] = tile.Traffic | (tile.Links << 16) | (tile.Dug ? 1 << 24 : 0) |
                    (tile.LegacyBoost ? 1 << 25 : 0) | (tile.Winch ? 1 << 26 : 0);
            }
            p = 0;
            foreach (var depot in ColonyDepots)
            {
                data.depots[p++] = depot.X;
                data.depots[p++] = depot.Y;
                data.depots[p++] = depot.Deliveries;
            }
            return data;
        }

        public void RestoreColony(ColonySave data)
        {
            colonyTracks.Clear();
            colonyIndex.Clear();
            ColonyTiles.Clear();
            ColonyDepots.Clear();
            ColonyRevision++;
            ColonyRoadCount = ColonyHauls = 0;
            ColonyMeters = 0;
            ResetPassages(data);
            RestoreExpress(data);
            RestoreRelay(data);
            if (ContinuousMining) Mining.Passages?.RestoreGates(data?.expressGates);
            if (data == null || !StageRules) return;
            if (data.meters > 0 && !double.IsInfinity(data.meters)) ColonyMeters = data.meters;
            for (int p = 0; p + 2 < (data.trails?.Length ?? 0); p += 3)
            {
                var tile = RegisterColonyTile(data.trails[p], data.trails[p + 1]);
                if (tile.Road) ColonyRoadCount--;
                int flags = data.trails[p + 2];
                tile.Traffic = flags & 65535;
                tile.Links = (flags >> 16) & 255;
                tile.Dug = (flags & (1 << 24)) != 0;
                tile.LegacyBoost = (flags & (1 << 25)) != 0;
                tile.Winch = ContinuousMining && (flags & (1 << 26)) != 0;
                if (tile.Road) ColonyRoadCount++;
            }
            for (int p = 0; p + 2 < (data.depots?.Length ?? 0); p += 3)
                if (data.depots[p + 2] > 0) AddDepotDelivery(data.depots[p], data.depots[p + 1], data.depots[p + 2]);
        }
    }
}
