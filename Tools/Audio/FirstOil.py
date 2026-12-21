"""Render First Oil from local Deep Mine takes and VSCO single notes. Python 3 + NumPy."""
from functools import lru_cache
from pathlib import Path
import wave

import numpy as np

HERE = Path(__file__).resolve().parent
RES = HERE.parents[1] / "Assets/DeepMinePrototype/Resources"
OUT = RES / "FirstOil"
RATE = 48000
LENGTH = 17.6
rng = np.random.default_rng(1318)


def clock(length):
    return np.arange(round(length * RATE)) / RATE


def envelope(t, attack=.002, release=.035):
    edge = np.minimum(t / attack, (t[-1] - t) / release)
    return np.sin(np.minimum(edge, 1) * np.pi / 2) ** 2


def noise(t, low, high):
    f = np.fft.rfftfreq(len(t), 1/RATE)
    spectrum = np.fft.rfft(rng.normal(size=len(t)))
    spectrum /= np.sqrt((1 + (low / np.maximum(1, f))**6) * (1 + (f / high)**6))
    x = np.fft.irfft(spectrum, n=len(t))
    return x / x.std()


@lru_cache(None)
def take(name):
    path = HERE / "VSCO" if "-" in name else RES / "MineSound"
    with wave.open(str(path / (name + ".wav")), "rb") as wav:
        assert wav.getnchannels() == 1 and wav.getsampwidth() == 2
        return np.frombuffer(wav.readframes(wav.getnframes()), "<i2") / 32768., wav.getframerate()


class Track:
    def __init__(self, length=LENGTH):
        self.x = np.zeros((round(length * RATE), 2))

    def add(self, at, wavelet, gain, pan=0):
        start = round(at * RATE)
        buf = self.x[start:start+len(wavelet)]
        angle = (pan + 1) * np.pi / 4
        buf += wavelet[:len(buf), None] * (gain * np.array([np.cos(angle), np.sin(angle)]))

    def sample(self, at, name, gain, pan=0, speed=1, duration=5):
        x, rate = take(name)
        t = clock(min(duration, len(x) / rate / speed))
        y = np.interp(t * speed * rate, np.arange(len(x)), x)
        self.add(at, y * envelope(t, .0008, min(.09, duration * .22)), gain, pan)

    def air(self, at, length, low, high, gain, peak, pan=0):
        t = clock(length)
        self.add(at, noise(t, low, high) * envelope(t, peak, length - peak), gain, pan)

    def space(self, length, amount):
        # Early asymmetric reflections, then a band-limited diffuse tail.
        dry = self.x.copy()
        t = clock(length)
        size = 1 << (len(dry) + len(t) - 1).bit_length()
        send = np.fft.rfft(dry.mean(axis=1), size)
        for c in (0, 1):
            ir = noise(t, 155, 3900) * np.exp(-6*t/length) * np.minimum(t/.058, 1)
            ir *= amount / np.linalg.norm(ir)
            ir[round(RATE * (.064 + c * .015))] += .14
            ir[round(RATE * (.163 - c * .027))] += .08
            self.x[:, c] += np.fft.irfft(send * np.fft.rfft(ir, size), size)[:len(dry)]

    def save(self, name, drive, ceiling):
        y = ceiling * np.tanh(self.x * drive / ceiling)
        y *= envelope(clock(len(y) / RATE), .001, .36)[:, None]
        with wave.open(str(OUT / (name+".wav")), "wb") as out:
            out.setparams((2, 2, RATE, 0, "NONE", ""))
            out.writeframes(np.rint(y * 32767).astype("<i2").tobytes())
        print(name, "peak %.1f dBFS, RMS %.1f dBFS" %
              (20*np.log10(abs(y).max()), 10*np.log10(np.mean(y*y))))


def hz(note):
    return 440 * 2**((note - 69) / 12)


def score():
    m = Track()

    def key(at, n, g, pan=0, duration=2.2, mallet=False):
        instrument = "marimba" if mallet else "upright"
        roots = (65, 72, 79, 83) if mallet else (43, 48, 55, 60, 67, 72, 79)
        base = min(roots, key=lambda b: abs(n - b))
        m.sample(at, f"{instrument}-{base}", g, pan, hz(n)/hz(base), duration)

    def bow(at, notes, length, gain, rise):
        t = clock(length)
        for i, n in enumerate(notes):
            # Slightly different bow starts and vibrato on the two sides.
            for side in (-1, 1):
                phase = 2*np.pi*hz(n)*(t*(1 + .0015*side) + .000065 *
                                        np.sin(2*np.pi*5*t + i + side))
                y = sum(np.sin(h*phase + rng.uniform(0, 6.28)) / h**1.52 for h in range(1, 9))
                m.add(at, y * envelope(t, rise, min(.48, length/3)), gain, side*.64)

    # Two-bar descent. The small rising phrase at the headframe returns in
    # a higher register when the five illuminated sections meet the surface.
    beat = .81
    for i, (bass, voices, tune) in enumerate([
        (42, (54, 61, 65), (66, 73, 75, 73)),
        (39, (51, 58, 61), (70, 66, 63, 61)),
        (35, (47, 54, 58), (59, 66, 70, 73)),
        (42, (49, 54, 58), (66, 61, 58, 54)),
        (44, (47, 56, 63), (59, 63, 66, 71)),
        (39, (51, 58, 65), (70, 73, 75, 78)),
        (37, (49, 56, 66), (73, 68, 66, 65)),
    ]):
        at = .16 + 2*beat*i
        key(at, bass, .72, -.08, 1.83)
        bow(at, voices, 2.1 if i != 6 else 1.3, .014 + .002*i, .6)
        for j, n in enumerate(tune):
            time = at + beat*j/2
            if time > 10.85:
                break
            key(time, n, (.60, .32, .47, .28)[j], (-.29, .22, .12, -.17)[j], 1.32)
            if (i in (0, 2, 5) and j % 2 == 0) or (i == 4 and j > 0):
                key(time+.012, n+12, .22, .37, .84, True)
            if 3 <= i <= 5:
                key(time+.204, voices[j % 3]+12, .20, -.43, .34, True)
        if i >= 2:
            key(at+beat, bass+7, .34, .10, .67)

    # Descend to the reservoir, leave an opening for the steel impact.
    key(11.53, 30, .83)
    key(11.55, 42, .60)
    bow(11.57, [42, 49, 54, 58], 1.42, .028, .36)
    for i, n in enumerate((73, 75, 78, 80, 82)):
        at = 12.40 + .34*i
        key(at, n, .57, .56-.28*i, 1.1, True)
        key(at+.014, n-12, .66, .35-.175*i, 1.35)
        key(at+.171, (54, 58, 59, 63, 66)[i], .35, .25, .86)
    for at, bass, chord in [(12.37, 35, [47, 54, 58, 63]), (13.41, 39, [51, 58, 66, 70]),
                             (14.09, 37, [49, 56, 61, 65])]:
        key(at, bass, .85, -.06, 1.3)
        bow(at, chord, 1.38, .029, .39)
    for i, n in enumerate([80, 78, 77]):
        key(14.10+.34*i, n, .65, .28-.18*i, .89)
    key(14.95, 73, .46, -.36, .45, True)
    for i, n in enumerate((30, 42, 49, 58, 61, 66, 73, 78)):
        key(15.20+i*.012, n, .74 if i < 2 else .46, (i-3)*.096, 2.38)
    bow(15.16, [42, 54, 58, 66, 73], 2.14, .025, .16)
    for i, n in enumerate((78, 82, 85, 87, 90)):
        key(15.25+.098*i, n, .31-i*.042, -.36+.17*i, 1, True)
    m.space(2.26, .39)
    m.save("FirstOilScore", .80, .55)


def thump(track, at, gain, pitch=64, length=.56):
    t = clock(length)
    phase = 2*np.pi*(pitch*t + 4*(1-np.exp(-t*36)))
    body = np.sin(phase) + .36*np.sin(2.02*phase) + .17*np.sin(2.99*phase)
    track.add(at, body * envelope(t, .004, length) * np.exp(-3*t/length), gain)


def ring(track, at, pitch, gain, pan=0, length=.74):
    t = clock(length)
    y = sum(np.sin(2*np.pi*pitch*factor*t) * np.exp(-t*(3+i*1.3)/length) / (i+1)
            for i, factor in enumerate((1, 2.013, 2.71, 4.17, 5.42)))
    track.add(at, y * envelope(t, .002, length*.24), gain, pan)


def foley():
    f = Track()
    hit = f.sample
    hit(.016, "install", .95)
    hit(.051, "land_2", .56, -.18, .78)
    thump(f, .043, .22, 83)
    ring(f, .37, hz(73), .050, .15)
    # Passing the shaft mouth, timber supports, then the first hand-dug vein.
    f.air(.42, 2.22, 74, 470, .029, .64, -.35)
    f.air(.71, 1.58, 260, 1740, .012, .41, .38)
    for i, at in enumerate((.81, 1.21, 1.56, 1.89)):
        hit(at, "rung_"+str(i%3+1), .38-i*.052, .48-i*.30, .64+.08*i)
    hit(2.15, "swing_3", .56, -.52, .81)
    hit(2.30, "earth_2", .92, -.34)
    hit(2.32, "stone_1", .54, -.27, .78)
    thump(f, 2.31, .16, 93, .34)
    hit(2.81, "earth_4", .46, .10, .91)
    hit(3.41, "softrock_3", .45, .31, .86)
    hit(3.47, "cavern", .33, .42, .66)
    hit(4.25, "swing_1", .60, .34, .81)
    hit(4.40, "ore_2", .83, .18, .87)
    hit(4.43, "stone_3", .58, .18, .74)
    ring(f, 4.403, hz(78), .085, .21)
    hit(4.79, "softrock_4", .49, -.45)
    hit(5.19, "ore_5", .58, -.19, 1.15)
    hit(5.58, "vein_2", .54, -.39, .82)
    f.air(2.13, 6.89, 55, 175, .016, 3.1)
    # A loaded cart crosses the screen. Paired wheel joints speed up.
    hit(6.39, "land_1", .83, -.51, .69)
    hit(6.415, "collect_3", .60, -.5, .8)
    f.air(6.21, 1.98, 100, 620, .042, .68)
    for i, at in enumerate((6.45, 6.75, 7.02, 7.26, 7.47, 7.66, 7.83, 7.98)):
        pan = -.7 + .2*i
        g = .55 - .032*abs(4-i)
        hit(at, "rung_"+str(1+i%3), g, pan, .55+.04*i)
        hit(at+.068, "step_"+str(1+i%5), g*.65, pan+.08, .80)
        ring(f, at, hz(66+i%2*7), .031, pan, .156)
    hit(8.214, "swing_2", .46, .54, .91)
    hit(8.351, "blast_1", .72, .08, .87)
    thump(f, 8.36, .26, 73)
    hit(8.51, "cavern", .67, -.44, .73)
    hit(8.74, "sand_4", .46, .47, .6)
    f.air(8.34, 1.74, 88, 896, .032, .49, -.36)
    hit(9.44, "wet_2", .36, .25, .79)
    # Tube seats, the hoist accelerates, then cuts out before contact.
    hit(10.235, "toggle_1", .72, .08, .69)
    ring(f, 10.247, hz(61), .105, .03, .57)
    f.air(10.48, .89, 144, 2200, .059, .69)
    for i, at in enumerate((10.55, 10.77, 10.94, 11.07, 11.17, 11.25)):
        hit(at, "rung_"+str(1+i%3), .41, .13*(-1)**i, .76+.065*i, .102)
    t = clock(.79)
    f.add(10.55, np.sin(2*np.pi*(352*t - 159*t*t)) * envelope(t, .3, .17), .044)
    hit(11.50, "blast_2", .91, -.09, .79)
    hit(11.505, "ore_1", .79, .17, .66)
    thump(f, 11.502, .52, 51, 1.13)
    ring(f, 11.51, hz(54), .17, -.08, 1.2)
    hit(11.58, "stone_3", .55, .48, .71)
    hit(11.64, "cavern", .48, -.44, .57)
    f.air(11.5, 1.12, 40, 270, .093, .094)
    # OilAnimation.Print lights the deepest (rightmost) panel first.
    # The miners' jumps follow the same right-to-left wave.
    for i in range(5):
        at, pan = 12.40+i*.34, .63-i*.315
        hit(at, "toggle_"+str(i%2+1), .53, pan, .86+.085*i)
        f.air(at, .49, 430, 3060, .019, .067, pan)
        ring(f, at+.016, hz((85, 87, 90, 92, 94)[i]), .057, pan, .46)
    for i in range(12):
        hit(13.56+.106*i, "step_"+str(i%5+1), .22, .62-.11*i, 1.05+.051*(i%4))
    f.air(14.32, .86, 230, 4200, .048, .74)
    # Die stamping the commemorative plate, latch, then a sustained brass ring.
    thump(f, 15.201, .38, 71, .82)
    hit(15.20, "land_2", .86, -.06, .62)
    hit(15.209, "ore_4", .81, .15, .91)
    hit(15.29, "clear", .58, .15, 1.08)
    ring(f, 15.216, hz(66), .145, -.1, 1.94)
    ring(f, 15.226, hz(78)*1.002, .080, .26, 1.47)
    hit(15.43, "crystal", .34, -.21, .74)
    f.space(1.53, .30)
    f.save("FirstOilFoley", .98, .56)


def well(pressure):
    w = Track(3.6)
    if pressure:
        w.air(.19, 1.84, 445, 4770, .049, .23, .33)
        w.air(.27, 2.76, 128, 1340, .062, .48, -.34)
        w.air(.23, 1.66, 68, 194, .042, .19)
        for i, at in enumerate((.27, .54, .90, 1.24, 1.85, 2.66)):
            w.sample(at, "spring" if i % 2 else "oil", .72 - i*.065, .22*(-1)**i, 1.22-.083*i)
    else:
        w.air(.36, 2.94, 72, 720, .033, .76)
        for i in range(4):
            at = .35 + .68*i
            w.sample(at, "rung_"+str(i%3+1), .67, -.18, .60)
            thump(w, at, .17, 85, .45)
            w.sample(at+.12, "oil", .66, .17, .78+.06*(i%2))
            w.sample(at+.352, "wet_"+str(i%2+1), .46, .34, .84)
    w.space(1.04, .20)
    w.save("FirstOilPressure" if pressure else "FirstOilSteady", 1, .42)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    score()
    foley()
    well(False)
    well(True)
