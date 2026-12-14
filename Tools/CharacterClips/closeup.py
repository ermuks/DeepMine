"""python closeup.py out.png "t1,t2,..." clip1 [clip2 ...]: the given times, one row per clip, large."""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from anim_io import Clip
import render, preview
out, times, files = sys.argv[1], [float(x) for x in sys.argv[2].split(',')], sys.argv[3:]
nodes = render.load_prefab()
cells = []
for f in files:
    c = Clip(f)
    for t in times:
        cells.append(render.draw(nodes, c, min(t, c.stop), preview.tool_of(os.path.basename(f)), W=170, H=190, scale=0.75))
render.sheet(out, cells, len(times), 170, 190)
