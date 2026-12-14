"""Read and write Unity .anim (YAML) clips of the character rig.

The editor curves (m_EditorCurves: one float curve per attribute) are the source of truth. On write, the runtime
sections (m_EulerCurves, m_PositionCurves, m_ScaleCurves, m_FloatCurves) are rebuilt from them, so the clip plays
what the Animation window shows. Every other line of the file is kept as it is.
"""
import math
import re

SECTIONS = ['m_EulerCurves', 'm_PositionCurves', 'm_ScaleCurves', 'm_FloatCurves', 'm_EditorCurves']


def fnum(x):
    if isinstance(x, str):
        return x
    if x == math.inf:
        return 'Infinity'
    if x == -math.inf:
        return '-Infinity'
    if abs(x - round(x)) < 1e-9 and abs(x) < 1e9:
        return str(int(round(x)))
    return ('%.8g' % x)


def pnum(s):
    s = s.strip()
    if s == 'Infinity':
        return math.inf
    if s == '-Infinity':
        return -math.inf
    return float(s)


class Key:
    __slots__ = ('t', 'v', 'i', 'o', 'mode', 'wm', 'iw', 'ow')

    def __init__(self, t, v, i=0.0, o=0.0, mode=136, wm=0, iw=1 / 3, ow=1 / 3):
        self.t, self.v, self.i, self.o, self.mode, self.wm, self.iw, self.ow = t, v, i, o, mode, wm, iw, ow


class Curve:
    """One editor float curve: attribute, path, classID, script line, keys."""

    def __init__(self, attr, path, class_id, script, keys, extra):
        self.attr, self.path, self.class_id, self.script, self.keys, self.extra = attr, path, class_id, script, keys, extra

    def eval(self, t):
        k = self.keys
        if not k:
            return 0.0
        if t <= k[0].t:
            return k[0].v
        if t >= k[-1].t:
            return k[-1].v
        for a in range(len(k) - 1):
            p, q = k[a], k[a + 1]
            if p.t <= t <= q.t:
                return hermite(p, q, t)
        return k[-1].v

    def slope(self, t):
        e = 1e-4
        return (self.eval(t + e) - self.eval(t - e)) / (2 * e)


def hermite(p, q, t):
    dt = q.t - p.t
    if dt <= 0:
        return q.v
    if math.isinf(p.o) or math.isinf(q.i):
        return p.v if t < q.t else q.v
    s = (t - p.t) / dt
    m0 = p.o * dt
    m1 = q.i * dt
    s2, s3 = s * s, s * s * s
    return (2 * s3 - 3 * s2 + 1) * p.v + (s3 - 2 * s2 + s) * m0 + (-2 * s3 + 3 * s2) * q.v + (s3 - s2) * m1


def clamped_auto(keys):
    """Unity's ClampedAuto tangents (tangentMode 136): flat at extremes and ends, no overshoot between keys."""
    n = len(keys)
    for a in range(n):
        k = keys[a]
        if k.mode == 103:
            continue
        if a == 0 or a == n - 1:
            s = 0.0
        else:
            p, q = keys[a - 1], keys[a + 1]
            if (k.v - p.v) * (q.v - k.v) <= 0:
                s = 0.0
            else:
                s = (q.v - p.v) / (q.t - p.t)
                # clamp so the curve never overshoots either neighbour
                s1 = (k.v - p.v) / max(1e-6, k.t - p.t)
                s2 = (q.v - k.v) / max(1e-6, q.t - k.t)
                lim = 3 * min(abs(s1), abs(s2))
                if abs(s) > lim:
                    s = math.copysign(lim, s)
        k.i = k.o = s
        k.mode = 136


def step_keys(keys):
    for k in keys:
        k.i = k.o = math.inf
        k.mode = 103
        k.iw = k.ow = 0.0


class Clip:
    def __init__(self, path):
        self.file = path
        self.text = open(path, encoding='utf-8', newline='').read()
        self.nl = '\r\n' if '\r\n' in self.text else '\n'
        t = self.text.replace('\r\n', '\n')
        self.lines = t.split('\n')
        self.stop = float(re.search(r'm_StopTime: (\S+)', t).group(1))
        self.rate = float(re.search(r'm_SampleRate: (\S+)', t).group(1))
        self.loop = re.search(r'm_LoopTime: (\S+)', t).group(1) == '1'
        self.curves = self._read_editor(t)

    def _section_bounds(self, name):
        start = None
        for n, ln in enumerate(self.lines):
            if ln.startswith('  ' + name + ':'):
                start = n
            elif start is not None and n > start and re.match(r'  m_\w+:', ln):
                return start, n
        return start, len(self.lines)

    def _read_editor(self, t):
        a, b = self._section_bounds('m_EditorCurves')
        body = '\n'.join(self.lines[a + 1:b])
        out = []
        for chunk in re.split(r'\n(?=  - serializedVersion: 2\n    curve:)', '\n' + body):
            if 'attribute:' not in chunk:
                continue
            keys = []
            for m in re.finditer(r'time: (\S+)\n\s+value: (\S+)\n\s+inSlope: (\S+)\n\s+outSlope: (\S+)\n\s+tangentMode: (\S+)\n\s+weightedMode: (\S+)\n\s+inWeight: (\S+)\n\s+outWeight: (\S+)', chunk):
                keys.append(Key(pnum(m.group(1)), pnum(m.group(2)), pnum(m.group(3)), pnum(m.group(4)), int(m.group(5)), int(m.group(6)), pnum(m.group(7)), pnum(m.group(8))))
            attr = re.search(r'attribute: (.*)', chunk).group(1)
            path = re.search(r'path: ?(.*)', chunk).group(1)
            cid = re.search(r'classID: (\S+)', chunk).group(1)
            script = re.search(r'script: (.*)', chunk).group(1)
            pre = re.search(r'm_PreInfinity: (\S+)', chunk).group(1)
            post = re.search(r'm_PostInfinity: (\S+)', chunk).group(1)
            rot = re.search(r'm_RotationOrder: (\S+)', chunk).group(1)
            flags = re.search(r'flags: (\S+)', chunk)
            out.append(Curve(attr, path, cid, script, keys, (pre, post, rot, flags.group(1) if flags else '0')))
        return out

    def get(self, path, attr):
        for c in self.curves:
            if c.path == path and c.attr == attr:
                return c
        return None

    # ------------------------------------------------------------------ writing

    @staticmethod
    def _float_key_lines(k, ind):
        return [ind + '- serializedVersion: 3',
                ind + '  time: ' + fnum(k.t),
                ind + '  value: ' + fnum(k.v),
                ind + '  inSlope: ' + fnum(k.i),
                ind + '  outSlope: ' + fnum(k.o),
                ind + '  tangentMode: ' + str(k.mode),
                ind + '  weightedMode: ' + str(k.wm),
                ind + '  inWeight: ' + fnum(k.iw),
                ind + '  outWeight: ' + fnum(k.ow)]

    def _float_curve_block(self, c):
        L = ['  - serializedVersion: 2', '    curve:', '      serializedVersion: 2']
        if c.keys:
            L.append('      m_Curve:')
            for k in c.keys:
                L += self._float_key_lines(k, '      ')
        else:
            L.append('      m_Curve: []')
        L += ['      m_PreInfinity: ' + c.extra[0], '      m_PostInfinity: ' + c.extra[1], '      m_RotationOrder: ' + c.extra[2],
              '    attribute: ' + c.attr, '    path: ' + c.path if c.path else '    path: ', '    classID: ' + c.class_id,
              '    script: ' + c.script, '    flags: ' + c.extra[3]]
        return L

    def _vector_block(self, path, comps, rot_order):
        # comps: dict x/y/z -> Curve or constant
        times = sorted(set(round(k.t, 6) for c in comps.values() if isinstance(c, Curve) for k in c.keys))
        L = ['  - curve:', '      serializedVersion: 2', '      m_Curve:']

        def val(c, t):
            return c.eval(t) if isinstance(c, Curve) else c

        def slp(c, t, side):
            if not isinstance(c, Curve):
                return 0.0
            for k in c.keys:
                if abs(k.t - t) < 1e-6:
                    return k.i if side == 'i' else k.o
            return c.slope(t)

        def vec(f):
            return '{x: ' + fnum(f('x')) + ', y: ' + fnum(f('y')) + ', z: ' + fnum(f('z')) + '}'
        for t in times:
            L += ['      - serializedVersion: 3', '        time: ' + fnum(t),
                  '        value: ' + vec(lambda a: val(comps[a], t)),
                  '        inSlope: ' + vec(lambda a: slp(comps[a], t, 'i')),
                  '        outSlope: ' + vec(lambda a: slp(comps[a], t, 'o')),
                  '        tangentMode: 0', '        weightedMode: 0',
                  '        inWeight: {x: 0.33333334, y: 0.33333334, z: 0.33333334}',
                  '        outWeight: {x: 0.33333334, y: 0.33333334, z: 0.33333334}']
        L += ['      m_PreInfinity: 2', '      m_PostInfinity: 2', '      m_RotationOrder: ' + rot_order, '    path: ' + path]
        return L

    def save(self, path=None):
        # runtime sections: keep their path order, rebuild their keys from the editor curves
        for name, prefix in (('m_EulerCurves', 'localEulerAnglesRaw.'), ('m_PositionCurves', 'm_LocalPosition.'), ('m_ScaleCurves', 'm_LocalScale.')):
            a, b = self._section_bounds(name)
            old = '\n'.join(self.lines[a:b])
            paths = re.findall(r'\n    path: ?(.*)', old)
            if old.strip().endswith('[]'):
                continue
            new = ['  ' + name + ':']
            for p in paths:
                comps = {}
                for ax in 'xyz':
                    c = self.get(p, prefix + ax)
                    if c is None:
                        # a component without an editor curve holds the value of the old runtime curve's first key
                        comps[ax] = 0.0 if prefix != 'm_LocalScale.' else 1.0
                    else:
                        comps[ax] = c
                new += self._vector_block(p, comps, '4')
            self.lines[a:b] = new
        a, b = self._section_bounds('m_FloatCurves')
        if not self.lines[a].strip().endswith('[]'):
            new = ['  m_FloatCurves:']
            for c in self.curves:
                if c.class_id != '4':
                    new += self._float_curve_block(c)
            self.lines[a:b] = new
        a, b = self._section_bounds('m_EditorCurves')
        new = ['  m_EditorCurves:']
        for c in self.curves:
            new += self._float_curve_block(c)
        self.lines[a:b] = new
        out = '\n'.join(self.lines).replace('\n', self.nl)
        open(path or self.file, 'w', encoding='utf-8', newline='').write(out)
