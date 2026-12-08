"""Draws the app icon: a magnifying glass over a sprout. Writes icon.ico and logo.png (no libraries needed).
Small icon sizes are classic bitmaps, because all-PNG icons can show blank on the desktop."""
import math, os, struct, sys, zlib


def mix(a, b, t):
    return tuple(int(x + (y - x) * t) for x, y in zip(a, b))


def segment(u, v, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    t = max(0.0, min(1.0, ((u - ax) * dx + (v - ay) * dy) / (dx * dx + dy * dy)))
    return math.hypot(u - ax - dx * t, v - ay - dy * t)


def leaf(u, v, cx, cy, angle, rx, ry):
    x, y = u - cx, v - cy
    a = x * math.cos(angle) - y * math.sin(angle)
    b = x * math.sin(angle) + y * math.cos(angle)
    return (a / rx) ** 2 + (b / ry) ** 2 < 1


def star(u, v, cx, cy, r):
    x, y = abs(u - cx) / r, abs(v - cy) / r
    return x < 1 and y < 1 and x ** 0.55 + y ** 0.55 < 1


def pixel(u, v):
    corner = 0.23
    dx = max(corner - u, u - (1 - corner), 0)
    dy = max(corner - v, v - (1 - corner), 0)
    edge = math.hypot(dx, dy)
    if edge > corner or not (0 <= u <= 1 and 0 <= v <= 1):
        return None
    c = mix((74, 32, 132), (20, 12, 40), min(1.0, (u * 0.4 + v * 0.8)))
    # neon rim
    rim = min(u, v, 1 - u, 1 - v) if edge == 0 else corner - edge
    if rim < 0.028:
        c = (185, 112, 255)

    cx, cy = 0.43, 0.43
    d = math.hypot(u - cx, v - cy)
    if segment(u, v, 0.60, 0.60, 0.79, 0.79) < 0.078:
        c = mix((255, 206, 92), (221, 148, 40), (u - 0.55) * 3 if u > 0.55 else 0)
    if d < 0.295:
        c = mix((255, 220, 120), (232, 160, 48), max(0.0, min(1.0, (u + v - 0.55) * 1.6)))
    if d < 0.228:
        c = mix((120, 200, 255), (48, 92, 190), max(0.0, min(1.0, (v - 0.22) * 2.1)))
        # soil, stem and two leaves
        if v > 0.545 + 0.025 * math.cos((u - cx) * 14) * -1:
            c = (120, 74, 48)
        if segment(u, v, 0.43, 0.56, 0.43, 0.42) < 0.019:
            c = (74, 178, 74)
        if leaf(u, v, 0.362, 0.385, 0.62, 0.088, 0.050) or leaf(u, v, 0.505, 0.368, -0.72, 0.095, 0.052):
            c = (128, 226, 98)
        if segment(u, v, 0.30, 0.34, 0.37, 0.27) < 0.014:
            c = (236, 248, 255)
    if star(u, v, 0.79, 0.22, 0.105) or star(u, v, 0.19, 0.76, 0.075):
        c = (255, 240, 190)
    return c


def render(n, ss=4):
    rows = []
    for y in range(n):
        row = []
        for x in range(n):
            total, hit = [0, 0, 0], 0
            for j in range(ss):
                for i in range(ss):
                    p = pixel((x + (i + .5) / ss) / n, (y + (j + .5) / ss) / n)
                    if p:
                        hit += 1
                        total = [a + b for a, b in zip(total, p)]
            row.append((total[0] // hit, total[1] // hit, total[2] // hit, hit * 255 // (ss * ss)) if hit else (0, 0, 0, 0))
        rows.append(row)
    return rows


def png(rows):
    n = len(rows)
    raw = b''.join(b'\x00' + bytes(v for px in row for v in px) for row in rows)

    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data) & 0xffffffff)

    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', n, n, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def bmp(rows):
    n = len(rows)
    head = struct.pack('<IiiHHIIiiII', 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    body = b''.join(bytes(v for r, g, b, a in row for v in (b, g, r, a)) for row in reversed(rows))
    return head + body + b'\x00' * (((n + 31) // 32) * 4 * n)


out = sys.argv[1]
sizes = [16, 24, 32, 48, 64, 128, 256]
big = png(render(256))
data = [bmp(render(n)) if n < 256 else big for n in sizes]
offset = 6 + 16 * len(sizes)
ico = struct.pack('<HHH', 0, 1, len(sizes))
for n, d in zip(sizes, data):
    ico += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(d), offset)
    offset += len(d)
open(os.path.join(out, 'icon.ico'), 'wb').write(ico + b''.join(data))
open(os.path.join(out, 'logo.png'), 'wb').write(big)
