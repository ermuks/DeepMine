namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private bool NearbyTrace(long x, long y, out FindKind kind)
        {
            long closest = 180 * 180;
            kind = FindKind.None;
            for (int i = 0; i < w.LocalPatches.Count; ++i)
            {
                var p = w.Exploration.Patches[w.LocalPatches[i]];
                if (!p.Trace || !(host is GameBootstrap boot) || boot.TerrainView == null ||
                    !boot.TerrainView.CanShowClue(p.X,p.Y)) continue;
                long dx = p.X - x, dy = p.Y - y, d2 = dx * dx + dy * dy;
                if (d2 > closest) continue;
                closest = d2;
                kind = p.Kind;
            }
            return kind != FindKind.None;
        }
    }

    public sealed partial class RockTraceGraphic
    {
        private readonly SurveyPatch[] sites = new SurveyPatch[6];
        private int surveyCount = -1;

        private void UpdateSurvey(GameWorld w, bool show)
        {
            int count = 0;
            bool changed = origin != GameBootstrap.Origin.RebaseCount;
            if (show)
            {
                // Keep the existing six-site limit and give unexamined traces
                // priority. The screen bounds cull sites, never set their size.
                for (int pass=0; pass<2 && count<sites.Length; ++pass)
                for (int i=0; i<w.LocalPatches.Count && count<sites.Length; ++i)
                {
                    var p=w.Exploration.Patches[w.LocalPatches[i]];
                    if (p.Trace!=(pass==0) || !p.Trace && p.Kind==FindKind.Fossil) continue;
                    var at=RenderView.ScreenPoint((p.X+.5)*WorldConstants.CellSize,(p.Y+.5)*WorldConstants.CellSize);
                    if (at.x<0 || at.y<0 || at.x>ViewSize.Width || at.y>ViewSize.Height ||
                        !view.CanShowClue(p.X,p.Y)) continue;
                    var prior=sites[count];
                    if (prior.X!=p.X || prior.Y!=p.Y || prior.Trace!=p.Trace || prior.Kind!=p.Kind) changed=true;
                    sites[count++]=p;
                }
            }
            if (!changed && count==surveyCount) return;
            surveyCount=count;
            vertices.Clear(); colors.Clear(); indices.Clear(); facets.Clear();
            for (int i=0; i<count; ++i)
            {
                var p=sites[i];
                Place(p.X,p.Y,0);
                if (p.Trace) StampRecoverableTrace();
                else if (p.Kind==FindKind.Spring) Stamp(Pool,Ice,false);
                else Stamp(Caps,Moss,false);
            }
            Upload(surveyBatch,surveyMesh);
        }
    }
}
