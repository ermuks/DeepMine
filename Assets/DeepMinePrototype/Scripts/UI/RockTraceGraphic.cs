using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Paint discoveries on the terrain's art grid, beneath its fog.
    /// Gameplay, hit tests and mineral sampling keep their exact cell coordinates.</summary>
    public sealed partial class RockTraceGraphic : MonoBehaviour
    {
        private const int OreLimit = 3;
        private const int OreId = GameWorld.VisibleFinds + 1;
        private const int Coal = 0x201721;
        private readonly DigFind[] visibleFinds = new DigFind[GameWorld.VisibleFinds];
        private readonly List<Vector3> vertices = new List<Vector3>(4096);
        private readonly List<Vector3> facets = new List<Vector3>(4096);
        private readonly List<int> indices = new List<int>(6144);
        private readonly List<Color32> colors = new List<Color32>(4096);
        private readonly Vector2Int[] orePoints = new Vector2Int[OreLimit];
        private static readonly Vector2Int[] Walk = {
            new Vector2Int(0,10), new Vector2Int(4,9), new Vector2Int(7,7), new Vector2Int(9,4),
            new Vector2Int(10,0), new Vector2Int(9,-4), new Vector2Int(7,-7), new Vector2Int(4,-9),
            new Vector2Int(0,-10), new Vector2Int(-4,-9), new Vector2Int(-7,-7), new Vector2Int(-9,-4),
            new Vector2Int(-10,0), new Vector2Int(-9,4), new Vector2Int(-7,7), new Vector2Int(-4,9)
        };
        private static readonly int AimId = Shader.PropertyToID("_Aim");
        private Mesh picture, surveyMesh;
        private MeshRenderer batch, surveyBatch;
        private Material ink, surveyInk;
        private GameWorld world;
        private TerrainRenderer view;
        private Func<long, long, byte> loadedMaterial;
        private int count, origin, focused = -1;
        private long scanX, scanY;
        private bool dirty = true, fallback;
        private float nextScan, pulse;
        private long targetX, targetY;
        private DigFind target;
        private long aimedX, aimedY, oreX, oreY;
        private int oreSlot;
        private const int Unit = WorldArtGrid.CellsPerDot;
        private long baseX, baseY;
        private int slot;

        public int AmberTips { get; private set; }
        public int WetTips { get; private set; }
        public int ExposedVeins { get; private set; }

        private void Open(GameWorld w, TerrainRenderer terrain)
        {
            world = w;
            loadedMaterial = MaterialAt;
            view = terrain;
            world.Terrain.CellsChanged += OnCut;
            var shader = Resources.Load<Shader>("DeepMineRockTrace");
            if (shader == null) return;
            ink = new Material(shader) { name = "Exposed rock" };
            fallback = RenderMaterials.SolidMask == null || RenderMaterials.Lit == null;
            if (fallback) ink.SetInt("_GroundTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            batch = CreateBatch("Rock traces",ink,1,out picture);
            // Already excavated survey sites may be in air. They are still
            // occluded by fog, just like the solid-only ore and fossils.
            surveyInk = new Material(ink) { name = "Survey sites" };
            surveyInk.SetInt("_GroundTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            surveyBatch = CreateBatch("Survey sites",surveyInk,1,out surveyMesh);
        }

        private MeshRenderer CreateBatch(string name, Material material, int order, out Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(view.transform,false);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = view.SortingOrder + order;
            renderer.enabled = false;
            return renderer;
        }

        private void OnDisable()
        {
            if (batch != null) batch.enabled = false;
            if (surveyBatch != null) surveyBatch.enabled = false;
            surveyCount = -1;
            dirty = true;
            focused = -1;
            target = default;
        }

        private void OnDestroy()
        {
            if (world != null) world.Terrain.CellsChanged -= OnCut;
            if (batch != null) Destroy(batch.gameObject);
            if (picture != null) Destroy(picture);
            if (surveyBatch != null) Destroy(surveyBatch.gameObject);
            if (surveyMesh != null) Destroy(surveyMesh);
            if (ink != null) Destroy(ink);
            if (surveyInk != null) Destroy(surveyInk);
        }

        private void OnCut(long x0,long y0,long x1,long y1)
        {
            if (dirty) return;
            for (int i=0; i<count; i++)
            {
                var f = visibleFinds[i];
                if (f.X >= x0-48 && f.X <= x1+48 && f.Y >= y0-48 && f.Y <= y1+48)
                { dirty = true; return; }
            }
            if (scanX >= x0-150 && scanX <= x1+150 && scanY >= y0-210 && scanY <= y1+150)
                nextScan = 0;
        }

        // Never ask the generator to make a chunk for decoration.
        private bool ReadMaterial(long x, long y, out byte id)
        {
            var c = world.Terrain.GetChunkOrNull(ChunkCoord.FromCell(x,y));
            id = WorldConstants.Air;
            if (c == null || !c.Loaded) return y >= 0;
            if (!c.AllAir)
                id = c.Cells[(int)(((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) |
                                   (x & WorldConstants.ChunkMask))];
            return true;
        }

        private byte MaterialAt(long x, long y) => ReadMaterial(x,y,out byte id) ? id : WorldConstants.Air;

        private bool Mineral(byte id) => id != WorldConstants.Air && id != world.Generator.MagmaMaterial &&
            id != world.BridgeMaterial && world.Defs.Materials.Get(id)?.IsRock == false;

        // Reuse the actual hover result. A second independent probe can
        // generate a chunk and disagree with the text while the cursor moves.
        internal void Target(long x, long y, DigFind find)
        {
            targetX=x; targetY=y;
            target=find;
        }

        internal void Draw(GameWorld w, GameBootstrap host, bool showSurvey)
        {
            if (host == null || host.TerrainView == null || PixelCapture.Isolate)
            {
                OnDisable();
                return;
            }
            if (world == null) Open(w,host.TerrainView);
            if (batch == null) return;
            UpdateSurvey(w,showSurvey);
            int n = 0;
            for (int i=0; i<w.LocalFinds.Count; i++)
            {
                var f = w.LocalFinds[i];
                if (!view.CanShowClue(f.X,f.Y) || !w.Terrain.IsSolid(f.X,f.Y)) continue;
                if (visibleFinds[n].Kind != f.Kind || visibleFinds[n].Layer != f.Layer ||
                    visibleFinds[n].X != f.X || visibleFinds[n].Y != f.Y || visibleFinds[n].Side.Wet != f.Side.Wet ||
                    visibleFinds[n].Direction != f.Direction || visibleFinds[n].Side.Sign != f.Side.Sign) dirty = true;
                visibleFinds[n++] = f;
            }
            if (n != count || origin != GameBootstrap.Origin.RebaseCount) dirty = true;
            count = n;
            origin = GameBootstrap.Origin.RebaseCount;
            long px = DMath.CellOfMeters(w.Player.Motor.X), py = DMath.CellOfMeters(w.Player.Motor.Y);
            if (Time.unscaledTime >= nextScan && (nextScan == 0 || Math.Abs(px-scanX)+Math.Abs(py-scanY)>14))
                dirty = true;

            DigFind aim = default;
            long ax = 0, ay = 0;
            if (w.Player.CanStartMining && !w.ReturningToPost && host.ExploreAim(out ax,out ay) &&
                ax == targetX && ay == targetY && view.CanShowClue(ax,ay))
                aim = target;
            if (aim.Kind != FindKind.Vein) ax = ay = 0;
            if (ax != aimedX || ay != aimedY || (aim.Kind == FindKind.Vein && (aim.X != oreX || aim.Y != oreY)))
                dirty = true;
            if (dirty)
            {
                aimedX=ax; aimedY=ay;
                oreX=aim.X; oreY=aim.Y;
                scanX=px; scanY=py;
                nextScan=Time.unscaledTime+.18f;
                Rebuild(aim);
                dirty=false;
            }
            if (!batch.enabled) return;
            int focus = aim.Kind == FindKind.Vein ? oreSlot : -1;
            if (aim.Kind != FindKind.None && aim.Kind != FindKind.Vein)
                for (int i=0;i<count;i++)
                    if (visibleFinds[i].X == aim.X && visibleFinds[i].Y == aim.Y) { focus=i+1; break; }
            if (focus != focused)
            {
                focused = focus;
                pulse = Time.unscaledTime;
            }
            float age = (Time.unscaledTime-pulse)*2.6f;
            ink.SetVector(AimId,new Vector4(focus,host.AimInReach ? .44f : .20f,age,
                !DeviceSettings.ReduceMotion && host.AimInReach && age < 1.3f ? .54f : 0f));
        }

        private void Rebuild(DigFind aim)
        {
            vertices.Clear(); colors.Clear(); indices.Clear(); facets.Clear();
            WetTips = AmberTips = ExposedVeins = 0;
            oreSlot = -1;
            for (int i=0; i<count; ++i)
            {
                var f = visibleFinds[i];
                Place(f.X,f.Y,i+1);
                if (f.Side.Sign != 0)
                {
                    if (f.Side.Wet) WetTips++; else AmberTips++;
                }
                Inlay(f);
            }
            if (aim.Kind == FindKind.Vein)
            {
                var id = MaterialAt(aimedX,aimedY);
                if (Mineral(id) && MaterialAt(oreX,oreY)==id)
                {
                    DrawOre(aimedX,aimedY,oreX-aimedX,oreY-aimedY,id);
                    oreSlot=OreId;
                }
            }
            ExposedOre();
            Upload(batch,picture);
        }

        private void Upload(MeshRenderer renderer, Mesh mesh)
        {
            renderer.enabled = vertices.Count != 0;
            mesh.Clear();
            if (!renderer.enabled) return;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,facets);
            mesh.SetTriangles(indices,0);
        }

        private void Place(long x,long y,int index)
        {
            slot=index;
            baseX=(long)WorldArtGrid.DotIndex(x)*Unit;
            baseY=(long)WorldArtGrid.DotIndex(y)*Unit;
        }

        // Radial probes start in air and stop on the first opaque cell.
        // A lone particle has no depth and receives no vein treatment.
        private void ExposedOre()
        {
            long y = scanY + (long)(world.Defs.Balance.reachOriginHeight*100);
            foreach (var ray in Walk)
            {
                if (ExposedVeins == OreLimit) return;
                for (int d=1;d<=105;d++)
                {
                    long x0=scanX + ray.x*d/10, y0=y + ray.y*d/10;
                    if (!ReadMaterial(x0,y0,out byte id)) break;
                    if (id==WorldConstants.Air) continue;
                    if (!Mineral(id) || y0<world.StageFloorCellY || !view.CanShowClue(x0,y0) ||
                        world.Generator.NextToMelt(x0,y0)) break;
                    bool spaced=true;
                    for (int i=0;i<ExposedVeins;i++)
                        if (Math.Abs(orePoints[i].x-x0)+Math.Abs(orePoints[i].y-y0)<42) spaced=false;
                    for (int i=0;i<count;i++)
                        if (Math.Abs(visibleFinds[i].X-x0)+Math.Abs(visibleFinds[i].Y-y0)<36) spaced=false;
                    if (!spaced) break;
                    var player = world.Player;
                    var swing = MiningTargeting.BuildShape(world, player, world.Defs.GetTool(player.ToolId), x0, y0);
                    var vein = world.VeinContinuation(swing, id, loadedMaterial);
                    if (vein.Kind == FindKind.Vein) DrawOre(x0, y0, vein.X-x0, vein.Y-y0, id);
                    break;
                }
            }
        }

        private void DrawOre(long x,long y,long dx,long dy,byte id)
        {
            Place(x,y,OreId+ExposedVeins);
            orePoints[ExposedVeins++]=new Vector2Int((int)x,(int)y);
            int color=world.Defs.Materials.Get(id).MapRgb;
            if (color<0) color=0xb9aba6;
            // Follow the real connected mineral, one sample per art dot.
            // Keep the precise point of contact even on a thin exposed lip.
            bool vertical = Math.Abs(dy) > Math.Abs(dx);
            long major = vertical ? dy : dx;
            int sign = major < 0 ? -1 : 1;
            double slope = major == 0 ? 0 : (double)(vertical ? dx : dy)/major;
            ulong seed = DMath.Hash2(x,y,world.Seed);
            for (int i=0; i<=8; ++i)
            {
                int a = i*sign;
                int b = (int)Math.Round(a*slope);
                int u = vertical ? b : a, v = vertical ? a : b;
                if (i>0 && !InVein(u,v)) continue;
                bool lit = i==0 || i<6 && ((seed>>i)&3)==0;
                Dot(u,v,lit ? 0xffe3a6 : color,lit ? (byte)236 : (byte)176,.56f,1-i/8f);
                int side = ((seed>>(i+10))&1)==0 ? -1 : 1;
                int su = vertical ? u+side : u, sv = vertical ? v : v+side;
                if (InVein(su,sv))
                    Dot(su,sv,i<3 ? color : Coal,i<3 ? (byte)184 : (byte)63,.24f,1-i/8f);
            }

            bool InVein(int u,int v)
            {
                long sx=baseX+u*Unit+Unit/2, sy=baseY+v*Unit+Unit/2;
                return MaterialAt(sx,sy)==id && view.CanShowClue(sx,sy);
            }
        }

        private void Dot(int x,int y,int rgb,byte alpha,float shine=0,float phase=0)
        {
            long left=baseX+x*Unit, bottom=baseY+y*Unit;
            if (fallback && slot!=0 && !world.Terrain.IsSolid(left+Unit/2,bottom+Unit/2)) return;
            // Quantise once in absolute cells, before floating-origin subtraction.
            // Using the exact same edge on adjacent quads also avoids seams.
            var origin=GameBootstrap.Origin;
            Quad(origin.CellToUnity(left,bottom,0),origin.CellToUnity(left+Unit,bottom+Unit,0),
                rgb,alpha,shine,phase);
        }

        private void Quad(Vector3 lo,Vector3 hi,int rgb,byte alpha,float shine,float phase)
        {
            int i=vertices.Count;
            vertices.Add(lo);
            vertices.Add(new Vector3(lo.x,hi.y,0));
            vertices.Add(hi);
            vertices.Add(new Vector3(hi.x,lo.y,0));
            var color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,alpha);
            var effect=new Vector3(slot,shine,phase);
            for (int v=0;v<4;v++) {colors.Add(color); facets.Add(effect);}
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }
    }
}
