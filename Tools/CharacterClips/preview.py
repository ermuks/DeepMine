"""python preview.py out.png clip1.anim [clip2.anim ...]: 12 frames per clip, one row each."""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from anim_io import Clip
import render

def tool_of(name):
    for k in ('PowerDrill', 'Drill', 'LaserCutter', 'MiningCharge', 'Shovel'):
        if k in name:
            return k
    return 'Pickaxe'

def run(out, files, n=12, W=120, H=140, scale=0.5):
    nodes = render.load_prefab()
    cells = []
    for f in files:
        c = Clip(f)
        name = os.path.basename(f)
        for i in range(n):
            t = c.stop * i / (n if c.loop else n - 1)
            cells.append(render.draw(nodes, c, t, tool_of(name), W=W, H=H, scale=scale))
    render.sheet(out, cells, n, W, H)

if __name__ == '__main__':
    run(sys.argv[1], sys.argv[2:])
