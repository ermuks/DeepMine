"""Re-key the baked character clips pose-to-pose, in the manner of the hand-keyed Build_Swing_Down.anim.

Each clip gets a list of beats: a source time (where the pose is read from the old dense clip) and a new time, with
an optional overshoot (the pose carried past itself, a share of the stroke that led into it). Every bone is keyed at the
beats only (ClampedAuto, so holds are holds and extremes are flat), and groups of bones are shifted off the arms' beat:
the body leads into an anticipation and lags after a hit, the head lags more, the antennae and the pack drag most and
swing past. Nothing lines up on one frame on purpose (inertia).

python retime.py [--out DIR] [clip names...]   (default: every clip but Build_Swing_Down, written in place)
"""
import copy
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from anim_io import Clip, Key, clamped_auto, step_keys  # noqa: E402

ROOT = 'D:/Unity Sources/100K/Assets/DeepMinePrototype/Art/CharacterClips/'

ARMS = ('NearUpperArm', 'NearForearm', 'NearHand', 'Pickaxe', 'FarUpperArm', 'FarForearm', 'FarHand')
BODY = ('Visual', 'Pelvis', 'Torso', 'NearUpperLeg', 'NearLowerLeg', 'NearBoot', 'FarUpperLeg', 'FarLowerLeg', 'FarBoot')
HEAD = ('Head', 'Helmet')
DRAG = ('AntennaFar', 'AntennaNear', 'Backpack')


def group(path):
    name = path.split('/')[-1] if path else ''
    if name in ARMS:
        return 'arms'
    if name in HEAD:
        return 'head'
    if name in DRAG:
        return 'drag'
    return 'body'


# Shift (seconds) per group for each kind of beat. 'wind' = the top of an anticipation (body gets there first),
# 'hit' = a strike landing (the arms stop, the rest keeps going), 'pose' = an ordinary pose.
SHIFT = {
    'wind': {'arms': 0.0, 'body': -0.07, 'head': -0.03, 'drag': 0.03},
    'hit': {'arms': 0.0, 'body': 0.09, 'head': 0.11, 'drag': 0.15},
    'pose': {'arms': 0.0, 'body': 0.03, 'head': 0.05, 'drag': 0.08},
    'none': {'arms': 0.0, 'body': 0.0, 'head': 0.0, 'drag': 0.0},
}
# How far past a pose each group swings when the beat has an overshoot (multiplies the beat's own share).
SWING = {'arms': 1.0, 'body': 0.8, 'head': 1.2, 'drag': 2.2}


def B(src, dst, kind='pose', over=0.0, hold=False, snap=False, amp=1.0, d=None):
    """src: time in the old clip; dst: time in the new one; over: overshoot share of the stroke into this pose;
    hold: same pose as the previous key (a still); snap: arrive fast (steep in-tangent, no ease-in)."""
    # amp: the pose pushed further from rest (arms and tool), d: degrees added per bone name at this beat
    return {'src': src, 'dst': dst, 'kind': kind, 'over': over, 'hold': hold, 'snap': snap, 'amp': amp, 'd': d or {}}


# --------------------------------------------------------------------------------------------- per-clip beats
# One-shot swing: rest, anticipation, strike in ~5 frames, recoil past the hit, still, back. Times as in the user's clip.
def swing(src_wind, src_hit, src_end, wind=0.40, hit=0.48, over=0.25, still=0.70, extra=(), snap=1.0):
    beats = [B(0, 0, 'none')]
    beats += list(extra)
    beats += [B(src_wind, wind, 'wind', amp=1.12, d={'Torso': 4, 'Pickaxe': 25 * snap}),
              B(src_hit, hit, 'hit', snap=True, d={'Pickaxe': -35 * snap, 'Torso': -4}),
              B(src_hit, 0.57, 'hit', over=over, d={'Pickaxe': -45 * snap, 'Torso': -6}),
              B(src_hit, still, 'hit', over=over * 0.8, hold=True, d={'Pickaxe': -45 * snap, 'Torso': -6}),
              B(src_end, 1.0, 'pose')]
    return beats


def tool_push(src_aim, src_work, src_end, shake):
    """Power tools: snap the tool into place with a kick, lean in and judder while it works, pull out."""
    beats = [B(0, 0, 'none'),
             B(src_aim, 0.16, 'wind', snap=True),
             B(src_aim, 0.22, 'hit', over=0.18)]
    # the work: hold the tool in with a fast judder (alternating keys)
    t, i = 0.28, 0
    while t < 0.74:
        beats.append(B(src_work, t, 'none', over=shake * (1 if i % 2 == 0 else -1)))
        t += 0.05
        i += 1
    beats += [B(src_work, 0.78, 'pose'), B(src_end, 1.0, 'pose')]
    return beats


SPECS = {
    'Dig_Pickaxe_Down': swing(0.22, 0.55, 1.0, extra=[B(0.08, 0.09, 'none')]),
    'Dig_Pickaxe_Up': swing(0.30, 0.55, 1.0, extra=[B(0.12, 0.12, 'none')], snap=0.0),
    'Build_Swing_Up': swing(0.30, 0.55, 1.0, extra=[B(0.12, 0.12, 'none')], snap=0.0),
    'Dig_Shovel_Down': [B(0, 0, 'none'), B(0.22, 0.34, 'wind'), B(0.57, 0.42, 'hit', snap=True), B(0.57, 0.50, 'hit', over=0.15),
                        B(0.60, 0.60, 'hit', hold=True), B(0.80, 0.70, 'wind', snap=True), B(0.80, 0.76, 'hit', over=0.25), B(1.0, 1.0, 'pose')],
    'Dig_Shovel_Up': [B(0, 0, 'none'), B(0.22, 0.34, 'wind'), B(0.57, 0.42, 'hit', snap=True), B(0.57, 0.50, 'hit', over=0.15),
                      B(0.62, 0.60, 'hit', hold=True), B(0.80, 0.70, 'wind', snap=True), B(0.80, 0.76, 'hit', over=0.25), B(1.0, 1.0, 'pose')],
    'Dig_Drill_Down': tool_push(0.17, 0.62, 1.0, 0.06),
    'Dig_Drill_Up': tool_push(0.17, 0.62, 1.0, 0.06),
    'Dig_PowerDrill_Down': tool_push(0.17, 0.62, 1.0, 0.09),
    'Dig_PowerDrill_Up': tool_push(0.17, 0.62, 1.0, 0.09),
    'Dig_LaserCutter_Down': tool_push(0.15, 0.40, 1.0, 0.02),
    'Dig_LaserCutter_Up': tool_push(0.15, 0.40, 1.0, 0.02),
    # Planting a charge: duck down fast, set it, hold, stand up.
    'Dig_MiningCharge_Down': [B(0, 0, 'none'), B(0.30, 0.22, 'wind'), B(0.60, 0.34, 'hit', snap=True), B(0.60, 0.42, 'hit', over=0.2),
                              B(0.60, 0.62, 'hit', hold=True), B(1.0, 1.0, 'pose')],
    'Dig_MiningCharge_Up': [B(0, 0, 'none'), B(0.30, 0.22, 'wind'), B(0.60, 0.34, 'hit', snap=True), B(0.60, 0.42, 'hit', over=0.2),
                            B(0.60, 0.62, 'hit', hold=True), B(1.0, 1.0, 'pose')],
    # Throw: a long wind back with the whole body, a whip in 5 frames, a long follow-through.
    'Throw_Dynamite_Down': [B(0, 0, 'none'), B(0.08, 0.24, 'wind'), B(0.27, 0.32, 'hit', snap=True), B(0.27, 0.40, 'hit', over=0.2),
                            B(0.40, 0.58, 'hit', hold=True), B(0.9643, 0.9643, 'pose')],
    'Throw_Dynamite_Up': [B(0, 0, 'none'), B(0.08, 0.24, 'wind'), B(0.27, 0.32, 'hit', snap=True), B(0.27, 0.40, 'hit', over=0.2),
                          B(0.40, 0.58, 'hit', hold=True), B(0.9643, 0.9643, 'pose')],
}

# Loops: keyed at their own extremes, every group phase-shifted (seconds) so the head and antennae trail the body.
LOOP_LAG = {'arms': 0.0, 'body': 0.0, 'head': 0.035, 'drag': 0.07}
LOOPS = {'Move_Walk': 8, 'Move_ClimbWall': 6, 'Move_ClimbLadder_Back': 6, 'Move_Fall': 6, 'Stand_Idle_Breathing': 6,
         'Stand_HandOverLoad': 6, 'Stand_RidePlatform': 8}


def overshoot_value(cv, beats, idx, swing_mul):
    b = beats[idx]
    v = cv.eval(b['src'])
    if not b['over']:
        return v
    # the stroke that led here: from the previous beat with a different pose
    prev = None
    for j in range(idx - 1, -1, -1):
        if beats[j]['src'] != b['src']:
            prev = cv.eval(beats[j]['src'])
            break
    if prev is None:
        return v
    stroke = v - prev
    if abs(stroke) < 1e-6:
        # a pose that does not move here: judder around it by a fixed small amount (degrees or units)
        scale = 3.0 if 'Euler' in cv.attr else 0.004
        return v + scale * b['over'] / 0.06 * swing_mul * 0.5
    return v + stroke * b['over'] * swing_mul


def retime_oneshot(clip, beats):
    for cv in clip.curves:
        if not cv.keys:
            continue
        g = group(cv.path)
        if cv.attr == 'toolBehindKey':
            # keep the switch with the arms: on through the wind and strike, off after the hit settles
            src = copy.deepcopy(cv)
            keys = []
            for b in beats:
                keys.append(Key(b['dst'], 1.0 if src.eval(b['src']) > 0.5 else 0.0))
            # the switch happens with the arms, a key right before each change
            out = [keys[0]]
            for k in keys[1:]:
                if k.v != out[-1].v:
                    out.append(Key(max(out[-1].t + 1e-3, k.t - 0.02), k.v))
                out.append(k)
            cv.keys = dedupe(out)
            step_keys(cv.keys)
            continue
        src = copy.deepcopy(cv)
        flat = max(k.v for k in src.keys) - min(k.v for k in src.keys) < 1e-6
        keys = []
        for i, b in enumerate(beats):
            if flat:
                v = src.keys[0].v
            elif b['hold'] and keys:
                # a still: the arms freeze, the body settles a little toward the pose
                base = overshoot_value(src, beats, i, SWING[g])
                v = base if g == 'arms' else keys[-1][1] + (src.eval(b["src"]) - keys[-1][1]) * 0.5
            else:
                v = overshoot_value(src, beats, i, SWING[g])
            if not flat:
                rest = src.eval(0.0)
                if b['amp'] != 1.0 and g == 'arms' and 'Euler' in cv.attr:
                    v = rest + (v - rest) * b['amp']
                v += b['d'].get(cv.path.split('/')[-1], 0.0) if 'Euler' in cv.attr else 0.0
            t = b['dst'] + SHIFT[b['kind']][g]
            keys.append([t, v, b])
        # keep the order and stay inside the clip
        end = clip.stop
        for i, k in enumerate(keys):
            lo = keys[i - 1][0] + 1 / 60 if i > 0 else 0.0
            k[0] = min(max(k[0], lo), end)
        keys[0][0] = 0.0
        keys[-1][0] = end
        # a key squeezed onto the end by a shift is dropped (the end pose wins)
        out = []
        for i, (t, v, b) in enumerate(keys):
            if i < len(keys) - 1 and t >= end - 1e-6:
                continue
            out.append(Key(round(t, 6), v))
        cv.keys = dedupe(out)
        clamped_auto(cv.keys)
        # a snap: arrive at the pose steeply (the stroke speeds up into it), leave it flat
        for i, b in enumerate(beats):
            if b['snap']:
                for j, k in enumerate(cv.keys):
                    if abs(k.t - (b['dst'] + SHIFT[b['kind']][g])) < 1e-3 and j > 0:
                        p = cv.keys[j - 1]
                        lin = (k.v - p.v) / max(1e-6, k.t - p.t)
                        k.i = lin * 1.8
                        k.o = 0.0
                        k.mode = 1
                        # the key before leaves slowly (ease-in from the top of the wind)
                        p.o = 0.0
                        p.mode = 1 if p.mode != 136 else 1
                        p.i = p.i
    return clip


def dedupe(keys):
    out = []
    for k in keys:
        if out and abs(k.t - out[-1].t) < 1e-4:
            out[-1] = k
        else:
            out.append(k)
    return out


def retime_loop(clip, n):
    """Loops keep the body and arms exactly (the feet must not slide); the head, the antennae and the pack trail them
    by a phase lag and swing a little further (follow-through)."""
    period = clip.stop
    for cv in clip.curves:
        if not cv.keys or cv.attr == 'toolBehindKey':
            continue
        g = group(cv.path)
        if g not in ('head', 'drag'):
            continue
        src = copy.deepcopy(cv)
        if max(k.v for k in src.keys) - min(k.v for k in src.keys) < 1e-6:
            continue
        lag = LOOP_LAG[g]
        mean = sum(src.eval(period * i / 120) for i in range(120)) / 120
        gain = 1.25 if g == 'drag' and 'Euler' in cv.attr else 1.0
        steps = max(8, int(round(period * 30)))
        keys = []
        for i in range(steps + 1):
            t = period * i / steps
            v = src.eval((t - lag) % period)
            keys.append(Key(round(t, 6), mean + (v - mean) * gain))
        cv.keys = keys
        clamped_auto(cv.keys)
        for j in (0, len(keys) - 1):
            s1 = (keys[1].v - keys[-2].v) / max(1e-6, keys[1].t + period - keys[-2].t)
            keys[j].i = keys[j].o = s1
    return clip


def main():
    args = sys.argv[1:]
    out_dir = None
    if args and args[0] == '--out':
        out_dir = args[1]
        args = args[2:]
    names = args or [k for k in SPECS] + [k for k in LOOPS]
    for name in names:
        folder = name.split('_')[0]
        f = ROOT + folder + '/' + name + '.anim'
        if name == 'Build_Swing_Down':
            print('skip the hand-keyed clip')
            continue
        c = Clip(f)
        if name in SPECS:
            retime_oneshot(c, SPECS[name])
        elif name in LOOPS:
            retime_loop(c, LOOPS[name])
        else:
            print('no spec for', name)
            continue
        target = os.path.join(out_dir, name + '.anim') if out_dir else f
        c.save(target)
        n = sum(len(cv.keys) for cv in c.curves)
        print('%-24s keys %4d -> %s' % (name, n, target))


if __name__ == '__main__':
    main()
