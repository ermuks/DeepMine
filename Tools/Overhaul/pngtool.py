# Minimal PNG reader/writer (8-bit RGB/RGBA, no external libraries) for the pixel-art review.
# Usage:
#   python pngtool.py crop <in.png> <out.png> x y w h [scale]      nearest-neighbour crop (y from top), optional enlarge
#   python pngtool.py runs <in.png> x y w h                         histogram of horizontal/vertical same-colour run lengths
#   python pngtool.py diff <a.png> <b.png> x y w h [dx]            changed-pixel count between two frames (b shifted by dx px)
import struct
import sys
import zlib


def read_png(path):
    with open(path, 'rb') as f:
        data = f.read()
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('not a png')
    pos = 8
    idat = []
    w = h = bitdepth = ctype = None
    while pos < len(data):
        ln = struct.unpack('>I', data[pos:pos + 4])[0]
        typ = data[pos + 4:pos + 8]
        chunk = data[pos + 8:pos + 8 + ln]
        pos += 12 + ln
        if typ == b'IHDR':
            w, h, bitdepth, ctype = struct.unpack('>IIBB', chunk[:10])
        elif typ == b'IDAT':
            idat.append(chunk)
        elif typ == b'IEND':
            break
    if bitdepth != 8 or ctype not in (2, 6):
        raise ValueError('only 8-bit RGB/RGBA supported')
    bpp = 3 if ctype == 2 else 4
    raw = zlib.decompress(b''.join(idat))
    stride = w * bpp
    out = bytearray(h * stride)
    prev = bytearray(stride)
    p = 0
    for y in range(h):
        ft = raw[p]
        p += 1
        line = bytearray(raw[p:p + stride])
        p += stride
        if ft == 1:
            for i in range(bpp, stride):
                line[i] = (line[i] + line[i - bpp]) & 255
        elif ft == 2:
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 255
        elif ft == 3:
            for i in range(stride):
                a = line[i - bpp] if i >= bpp else 0
                line[i] = (line[i] + ((a + prev[i]) >> 1)) & 255
        elif ft == 4:
            for i in range(stride):
                a = line[i - bpp] if i >= bpp else 0
                b = prev[i]
                c = prev[i - bpp] if i >= bpp else 0
                pa = abs(b - c)
                pb = abs(a - c)
                pc = abs(a + b - 2 * c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 255
        out[y * stride:(y + 1) * stride] = line
        prev = line
    return w, h, bpp, out


def write_png(path, w, h, rgb):
    raw = bytearray()
    for y in range(h):
        raw.append(0)
        raw.extend(rgb[y * w * 3:(y + 1) * w * 3])

    def chunk(t, d):
        c = struct.pack('>I', len(d)) + t + d
        return c + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n')
        f.write(chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)))
        f.write(chunk(b'IDAT', zlib.compress(bytes(raw), 6)))
        f.write(chunk(b'IEND', b''))


def pixel(img, x, y):
    w, h, bpp, buf = img
    i = (y * w + x) * bpp
    return buf[i], buf[i + 1], buf[i + 2]


def crop(img, x0, y0, cw, ch, scale=1):
    out = bytearray(cw * scale * ch * scale * 3)
    ow = cw * scale
    for y in range(ch * scale):
        for x in range(ow):
            r, g, b = pixel(img, x0 + x // scale, y0 + y // scale)
            i = (y * ow + x) * 3
            out[i] = r
            out[i + 1] = g
            out[i + 2] = b
    return ow, ch * scale, out


def runs(img, x0, y0, cw, ch):
    hist_h = {}
    hist_v = {}
    for y in range(y0, y0 + ch):
        run = 1
        for x in range(x0 + 1, x0 + cw):
            if pixel(img, x, y) == pixel(img, x - 1, y):
                run += 1
            else:
                hist_h[run] = hist_h.get(run, 0) + 1
                run = 1
    for x in range(x0, x0 + cw):
        run = 1
        for y in range(y0 + 1, y0 + ch):
            if pixel(img, x, y) == pixel(img, x, y - 1):
                run += 1
            else:
                hist_v[run] = hist_v.get(run, 0) + 1
                run = 1
    return hist_h, hist_v


def main():
    cmd = sys.argv[1]
    if cmd == 'crop':
        img = read_png(sys.argv[2])
        x, y, cw, ch = (int(v) for v in sys.argv[4:8])
        scale = int(sys.argv[8]) if len(sys.argv) > 8 else 1
        w, h, rgb = crop(img, x, y, cw, ch, scale)
        write_png(sys.argv[3], w, h, rgb)
    elif cmd == 'runs':
        img = read_png(sys.argv[2])
        x, y, cw, ch = (int(v) for v in sys.argv[3:7])
        hh, hv = runs(img, x, y, cw, ch)
        print('horizontal', sorted(hh.items())[:24])
        print('vertical', sorted(hv.items())[:24])
    elif cmd == 'diff':
        a = read_png(sys.argv[2])
        b = read_png(sys.argv[3])
        x, y, cw, ch = (int(v) for v in sys.argv[4:8])
        dx = int(sys.argv[8]) if len(sys.argv) > 8 else 0
        n = 0
        for yy in range(y, y + ch):
            for xx in range(x, x + cw):
                if pixel(a, xx, yy) != pixel(b, xx - dx, yy):
                    n += 1
        print(n, 'of', cw * ch)


if __name__ == '__main__':
    main()
