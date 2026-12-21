"""Render short mono cues for MineAudio. Uses the local FirstOil instruments and takes."""
import wave
import numpy as np
from FirstOil import Track, RES, RATE, envelope, clock, ring, thump, hz

OUT = RES / "ShiftSound"


def level(x, window):
    # Same two K-weighting sections, 5 ms hop and mono transient reference
    # as Eleven/render.cjs. Work on the decoded signal at 48 kHz.
    p = q = m = n = 0.
    energies = np.zeros((len(x)+239)//240)
    for i, v in enumerate(x):
        a = 1.53512485958697*v+p
        p = -2.69169618940638*v+1.69065929318241*a+q
        q = 1.19839281085285*v-.73248077421585*a
        y = a + m
        m = -2*a+1.99004745483398*y+n
        n = a-.99007225036621*y
        energies[i//240] += y*y
    return -.691+10*np.log10(np.convolve(energies, np.ones(window//240)).max()/window)


def save(track, name, quick=False, room=0):
    if room:
        track.space(room, .19)
    x = track.x.mean(axis=1)
    x *= envelope(clock(len(x)/RATE), .0009, min(.048, len(x)/RATE/5))
    window = 4800 if quick else 9600
    x *= 10**((-20-level(x, window))/20)
    x = .74*np.tanh(x/.74)
    x *= min(.59/abs(x).max(), 10**((-20-level(x, window))/20))
    print(f"{name:15} {len(x)/RATE:.3f}s {level(x, window):.2f} K  {20*np.log10(abs(x).max()):.2f} peak")
    with wave.open(str(OUT / (name+".wav")), "wb") as out:
        out.setparams((1,2,RATE,0,"NONE",""))
        out.writeframes(np.rint(x*32767).astype("<i2").tobytes())


def field():
    f = Track(.52)
    f.sample(.002, "step_3", .75, speed=.85)
    f.sample(.057, "rung_3", .51, speed=.82)
    f.sample(.145, "toggle_1", .86)
    ring(f, .161, hz(78), .095, length=.34)
    save(f, "join")
    for i in range(3):
        # Close, muted follow-throughs for rapid ore hits. Keep the ore
        # recording, with the crystalline ring tucked behind the fracture.
        f = Track(.17)
        f.sample(.002, "ore_"+str(2*i+1), .49, speed=.78+i*.045, duration=.138)
        f.sample(.004, "stone_"+str(i+2), .77, speed=.86+i*.08, duration=.15)
        thump(f, .004, .18, 173+i*24, .09)
        f.x = (f.x+2*np.roll(f.x, 1, axis=0)+np.roll(f.x, 2, axis=0))/4
        save(f, "chip_"+str(i+1), True)

        f = Track(.46)
        f.air(0, .29, 76, 590, .065, .088)
        for j in range(3):
            f.sample(.003+j*(.072+i*.007), "rung_"+str((j+i)%3+1), .56-j*.11, speed=.69+j*.11)
        f.sample(.151, "collect_"+str(i+1), .47, speed=.84+i*.05)
        ring(f, .167, hz(63+i*2), .055, length=.27)
        save(f, "cart_"+str(i+1))

    f = Track(.87)
    f.sample(.002, "rung_3", .55, speed=.70)
    f.air(.02, .36, 139, 1800, .026, .12)
    f.sample(.147, "land_1", .64, speed=.85)
    f.sample(.196, "toggle_1", .46)
    ring(f, .195, hz(73), .144, length=.62)
    save(f, "winch", room=.64)
    f = Track(.72)
    f.sample(.003, "cavern", .65, speed=1.21)
    f.sample(.053, "step_4", .46)
    f.sample(.154, "step_2", .33)
    ring(f, .048, hz(66), .094, length=.28)
    ring(f, .171, hz(73), .093, length=.44)
    save(f, "passage", room=.83)
    f = Track(1.53)
    thump(f, .003, .28, 62, .88)
    f.sample(.01, "oil", .83, speed=.78)
    f.air(.025, 1.1, 113, 1325, .026, .14)
    f.sample(.20, "spring", .56, speed=.71)
    for i, n in enumerate((66,73,75)):
        ring(f, .13+.157*i, hz(n), .102, length=.91)
    save(f, "reservoir", room=1.16)


def office():
    for i in range(3):
        # Hand stamp, small ratchet and paper return.
        f = Track(.28)
        f.sample(.002, "rung_"+str(i+1), .89, speed=.78+.07*i)
        f.sample(.014, "click_"+str(i+1), .61, speed=.97)
        f.sample(.054, "paper_"+str(i%2+1), .37, speed=1.41, duration=.185)
        thump(f, .01, .125, 154+i*16, .12)
        save(f, "train_"+str(i+1), True)
    f = Track(.53)
    f.sample(.003, "ore_2", .81, speed=.72)
    f.sample(.018, "land_1", .54)
    f.sample(.109, "toggle_2", .64)
    ring(f, .013, hz(70), .116, length=.47)
    save(f, "forge")
    for i in range(2):
        f = Track(.36)
        f.sample(.004, "rung_"+str(2-i), .67, speed=1.18)
        f.sample(.05, "paper_"+str(i%2+1), .41, speed=1.27, duration=.25)
        f.sample(.128, "click_"+str(1+i), .47, speed=.86)
        ring(f, .015, 798+i*67, .071, length=.19)
        save(f, "meal_"+str(i+1))
        f = Track(.84)
        f.sample(.002, "wet_"+str(1+i), .62, speed=.81+.06*i)
        f.sample(.146, "spring", .56, speed=1.03+.11*i)
        f.air(.057, .69, 460, 3600, .017, .153)
        save(f, "bathe_"+str(1+i),room=.57)
    # A promotion recalls the upward figure at the mouth of the mine.
    f = Track(1.25)
    f.sample(.002, "land_2", .65, speed=.82)
    f.sample(.007, "toggle_2", .72)
    for at,n,base,g in ((.016,66,65,.57),(.116,73,72,.5),(.217,75,72,.44),(.354,78,79,.56)):
        f.sample(at, "marimba-"+str(base), g, speed=hz(n)/hz(base))
    f.sample(.344, "upright-55", .63, speed=hz(54)/hz(55))
    ring(f, .354, hz(78), .056, length=.76)
    save(f, "promote",room=1.27)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    field()
    office()
