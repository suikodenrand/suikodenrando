"""Original 24-grid pixel art for Stars of Destiny. No image libraries needed."""

from math import ceil, cos, pi, sin
from pathlib import Path
import struct
import zlib


# Each material goes from a dark shadow to an almost white glint.
INK, MID, SKY, ICE, WHITE = "091227 1d4169 4a92c9 91e6ff fffbe8".split()
BRASS, OCHRE, GOLD, LEMON, CREAM = "804029 c47932 f9b930 ffe66a fff3bc".split()
WINE, CRIMSON, RED, CORAL = "631e42 b82b49 fa4c47 ff9260".split()
PINE, MOSS, JADE, MINT = "12515b 168d7e 46da94 c0ff9a".split()
VIOLET, PLUM, IRIS, LILAC = "34275f 6647ae a47aef f6bdff".split()


def _png(path, rows):
    def chunk(tag, payload):
        return (struct.pack(">I", len(payload)) + tag + payload
                + struct.pack(">I", zlib.crc32(tag + payload)))

    header = struct.pack(">2I5B", len(rows[0]), len(rows), 8, 6, 0, 0, 0)
    raw = b"".join(b"\0" + b"".join(line) for line in rows)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


class Sprite:
    def __init__(self):
        self.grid = {}

    def dot(self, color, x, y):
        if 0 <= x < 24 and 0 <= y < 24:
            self.grid[x, y] = color

    def box(self, color, x, y, right, bottom):
        for j in range(y, bottom + 1):
            for i in range(x, right + 1):
                self.dot(color, i, j)

    def line(self, color, *xy):
        for i in range(0, len(xy) - 2, 2):
            x, y, u, v = xy[i:i + 4]
            n = max(1, abs(u - x), abs(v - y))
            for k in range(n + 1):
                self.dot(color, round(x + k * (u - x) / n), round(y + k * (v - y) / n))

    def poly(self, color, *xy):
        edges = list(zip(xy[::2], xy[1::2]))
        for y in range(min(xy[1::2]), max(xy[1::2])):
            hits = sorted(x + (y - a) * (u - x) / (b - a)
                          for (x, a), (u, b) in zip(edges, edges[1:] + edges[:1])
                          if min(a, b) <= y < max(a, b))
            for left, right in zip(hits[::2], hits[1::2]):
                self.box(color, ceil(left), y, int(right), y)
        self.line(color, *xy, *xy[:2])

    def oval(self, color, cx, cy, rx, ry=None):
        ry = rx if ry is None else ry
        for y in range(ceil(cy - ry), int(cy + ry) + 1):
            for x in range(ceil(cx - rx), int(cx + rx) + 1):
                if ((cx - x) / rx) ** 2 + ((cy - y) / ry) ** 2 <= 1.035:
                    self.dot(color, x, y)

    def star(self, x, y, color=LEMON, size=1):
        self.line(color, x - size, y, x + size, y)
        self.line(color, x, y - size, x, y + size)
        if size >= 2:
            self.box(color, x - 1, y - 1, x + 1, y + 1)
        self.dot(WHITE, x, y)

    def render(self, dim=False, scale=2):
        pixels = {}
        for (x, y), color in self.grid.items():
            r, g, b = bytes.fromhex(color)
            if dim:
                luma = (r * 3 + g * 6 + b) // 26
                r, g, b = 9 + luma * 3 // 4, 21 + luma * 4 // 5, 37 + luma
            pixels[x, y] = bytes((r, g, b, 255))
        for x, y in self.grid:
            for i, j in ((0, -1), (0, 1), (-1, 0), (1, 0)):
                pixels.setdefault((x + i, y + j), bytes.fromhex(INK + "ff"))
        return [[pixels.get((x // scale, y // scale), bytes(4)) for x in range(24 * scale)]
                for y in range(24 * scale)]


def _soul(s):
    s.oval(INK, 12, 12, 11)
    s.oval(PLUM, 12, 12, 10)
    s.oval(VIOLET, 12, 12, 9)
    s.line(IRIS, 5, 7, 9, 5, 15, 5, 19, 9, 19, 15, 15, 19, 9, 19)
    s.line(LILAC, 12, 3, 12, 7, 7, 12, 12, 17, 12, 21)
    s.line(LILAC, 12, 7, 17, 12, 12, 17)
    s.oval(INK, 12, 12, 3)
    s.oval(IRIS, 12, 12, 2)
    s.star(12, 12, WHITE)
    s.star(5, 15, LILAC)
    s.star(18, 5, CREAM)


def _seal(s, number):
    s.oval(BRASS, 11.5, 12, 10.5)
    s.oval(GOLD, 11.5, 11.5, 10.5)
    s.oval(LEMON, 11, 11, 10)
    s.oval(OCHRE, 11.5, 11.5, 9.5)
    s.oval(WINE, 11.5, 11.5, 8.7)
    s.oval(CRIMSON, 11, 11, 8)
    s.oval("e24034", 10, 9, 6.2)
    s.line(CORAL, 5, 10, 6, 7, 9, 5)
    s.line(GOLD, 6, 19, 10, 21, 14, 21, 17, 19)
    s.line(WHITE, 3, 8, 6, 4, 9, 3)
    s.star(5, 5, CREAM)
    patterns = (
        [(12, 12)],
        [(8, 8), (15, 15)],
        [(12, 7), (7, 15), (16, 15)],
        [(8, 8), (15, 8), (8, 15), (15, 15)],
        [(8, 8), (15, 8), (12, 12), (8, 15), (15, 15)],
        [(9, 6), (14, 6), (6, 12), (17, 12), (9, 17), (14, 17)],
        [(9, 6), (14, 6), (6, 12), (12, 12), (17, 12), (9, 17), (14, 17)],
    )
    for x, y in patterns[number - 1]:
        size = 3 if number == 1 else 2 if number < 5 else 1
        s.line(WINE, x - size, y + 1, x + size, y + 1)
        s.dot(WINE, x, y + size + 1)
        s.star(x, y, LEMON, size)


def _airship(s):
    s.poly(CRIMSON, 9, 8, 2, 3, 3, 9, 1, 14, 8, 12)
    s.line(CORAL, 2, 3, 7, 6)
    s.line(GOLD, 3, 8, 6, 9)
    s.oval(BRASS, 13, 9, 9.5, 6.6)
    s.oval(OCHRE, 13, 8, 9, 6.1)
    s.oval(GOLD, 13, 7.5, 9, 4.6)
    s.oval(CREAM, 13, 6, 8, 3)
    s.line(WHITE, 7, 6, 10, 4, 16, 4)
    for x in (8, 15):
        s.line(BRASS, x + 1, 3, x - 1, 7, x, 12, x + 2, 15, x + 2, 17)
        s.line(LEMON, x + 2, 3, x, 7, x + 1, 11)
    s.line(WINE, 4, 9, 21, 9)
    s.line(CRIMSON, 4, 8, 21, 8)
    s.star(12, 9)
    s.poly(MID, 4, 15, 9, 17, 19, 17, 21, 15, 19, 19, 15, 21, 9, 21, 6, 19)
    s.line(GOLD, 5, 16, 9, 18, 18, 18, 21, 15)
    s.line(SKY, 8, 19, 16, 19)
    for x in (10, 13, 16):
        s.dot(ICE, x, 19)
    s.line(ICE, 3, 16, 3, 20)
    s.box(GOLD, 3, 17, 6, 18)


def _boat(s):
    s.line(OCHRE, 11, 2, 11, 18)
    s.line(GOLD, 12, 2, 12, 16)
    s.poly(RED, 12, 2, 18, 3, 12, 5)
    s.poly(ICE, 10, 5, 10, 14, 2, 14)
    s.poly(WHITE, 10, 5, 8, 12, 4, 13)
    s.poly(CREAM, 13, 6, 20, 14, 13, 14)
    s.line(WHITE, 13, 7, 18, 13)
    s.poly(BRASS, 1, 15, 8, 16, 17, 16, 22, 14, 19, 19, 6, 20)
    s.line(GOLD, 2, 15, 6, 16, 17, 16, 22, 14)
    s.line(OCHRE, 6, 18, 18, 18)
    for x in (8, 11, 14, 17):
        s.dot(LEMON, x, 18)
    s.line(SKY, 2, 19, 6, 21, 10, 20, 15, 21, 21, 19)
    s.line(ICE, 4, 20, 7, 20, 10, 19, 14, 20, 16, 20, 19, 19)


def _chest(s):
    s.poly(BRASS, 2, 8, 5, 4, 18, 4, 21, 8, 21, 20, 2, 20)
    s.box(WINE, 3, 8, 20, 19)
    s.box(CRIMSON, 3, 8, 20, 11)
    s.box(RED, 4, 6, 19, 8)
    s.line(CORAL, 5, 6, 18, 6)
    s.box(CRIMSON, 4, 14, 19, 17)
    s.line(RED, 4, 14, 18, 14)
    for x in (3, 17):
        s.box(OCHRE, x, 7, x + 2, 19)
        s.box(GOLD, x, 7, x + 1, 18)
        s.line(LEMON, x, 8, x + 1, 5, x + 2, 5)
        s.dot(WHITE, x, 7)
        s.dot(BRASS, x, 16)
    s.line(GOLD, 3, 19, 20, 19)
    s.box(INK, 2, 11, 21, 12)
    s.line(LEMON, 2, 10, 21, 10)
    s.line(OCHRE, 2, 12, 21, 12)
    s.box(BRASS, 8, 9, 15, 16)
    s.box(GOLD, 9, 9, 14, 15)
    s.line(CREAM, 9, 9, 14, 9)
    s.box(INK, 11, 11, 12, 12)
    s.line(WINE, 12, 13, 12, 14)
    s.star(18, 5)


def _fighter(s):
    s.poly(PINE, 2, 20, 5, 16, 9, 14, 15, 14, 21, 18, 22, 22, 2, 22)
    s.poly(MOSS, 2, 20, 4, 17, 8, 15, 7, 22, 2, 22)
    s.poly(JADE, 2, 20, 4, 17, 8, 16, 5, 18)
    s.poly(GOLD, 6, 16, 18, 15, 12, 22)
    s.poly(RED, 6, 16, 17, 16, 12, 20)
    s.line(CORAL, 8, 16, 11, 18, 15, 17)
    s.poly("362031", 4, 10, 5, 5, 9, 3, 14, 2, 19, 5, 19, 14, 16, 17, 7, 17)
    s.poly("cc7458", 6, 8, 17, 8, 17, 14, 13, 17, 10, 17, 7, 15)
    s.poly("ffd18d", 7, 9, 16, 9, 16, 14, 13, 16, 10, 16, 8, 14)
    for x in (10, 14):
        s.line(INK, x, 11, x, 12)
        s.dot(WHITE, x - 1, 12)
        s.dot("ef9266", x - 1, 13)
    s.line(BRASS, 11, 15, 12, 15, 13, 14)
    s.poly(BRASS, 4, 10, 6, 4, 18, 6, 19, 12, 16, 9, 14, 10,
           14, 8, 10, 10, 11, 8, 7, 11, 7, 14, 5, 12)
    s.line(OCHRE, 7, 9, 10, 7, 9, 9)
    s.poly(MOSS, 4, 7, 6, 4, 10, 2, 16, 2, 19, 5, 19, 9, 13, 7)
    s.poly(JADE, 5, 6, 9, 3, 16, 3, 18, 5, 10, 5)
    s.line(MINT, 7, 5, 11, 3, 15, 3)
    s.line(LEMON, 5, 7, 14, 6, 18, 7)
    s.poly(JADE, 18, 6, 22, 3, 21, 7, 19, 8, 22, 10, 22, 13, 19, 11)


def _boss(s):
    for flip in (False, True):
        def wing(color, *points):
            s.poly(color, *(23 - v if flip and i % 2 == 0 else v for i, v in enumerate(points)))
        wing(OCHRE, 1, 2, 7, 7, 8, 11, 3, 9)
        wing(LEMON, 1, 2, 4, 7, 7, 8)
        wing(WINE, 1, 9, 8, 10, 7, 17, 2, 18, 4, 15)
        wing(RED, 1, 9, 8, 10, 7, 14, 4, 12)
        wing(CORAL, 1, 9, 6, 10, 5, 11)
    s.poly(WINE, 5, 8, 11, 3, 13, 3, 18, 8, 18, 15, 15, 21, 9, 21, 5, 15)
    s.poly(CRIMSON, 5, 8, 11, 3, 13, 3, 18, 8, 16, 16, 8, 16)
    s.poly(RED, 6, 8, 11, 3, 13, 3, 17, 8, 12, 13)
    s.poly(GOLD, 10, 7, 12, 1, 13, 7, 12, 9)
    s.line(CREAM, 12, 2, 11, 6)
    s.poly(INK, 5, 9, 10, 11, 10, 14, 6, 12)
    s.poly(INK, 18, 9, 13, 11, 13, 14, 17, 12)
    s.line(LEMON, 7, 11, 9, 12)
    s.line(LEMON, 16, 11, 14, 12)
    s.box(INK, 8, 16, 15, 19)
    s.box(CRIMSON, 10, 19, 13, 20)
    s.line(CREAM, 9, 16, 9, 18)
    s.line(CREAM, 14, 16, 14, 18)
    s.box(RED, 9, 14, 14, 15)
    s.dot(WINE, 10, 15)
    s.dot(WINE, 13, 15)


def _crown(s):
    s.poly(OCHRE, 2, 6, 8, 11, 12, 3, 16, 11, 21, 6, 19, 20, 4, 20)
    s.poly(GOLD, 2, 6, 8, 11, 12, 3, 16, 11, 21, 6, 18, 16, 5, 16)
    s.poly(LEMON, 2, 6, 7, 11, 6, 15, 5, 15)
    s.poly(LEMON, 9, 12, 12, 4, 12, 14, 6, 15)
    s.line(CREAM, 5, 17, 18, 17)
    s.line(GOLD, 5, 19, 18, 19)
    for x, y in ((3, 6), (12, 3), (20, 6)):
        s.oval(GOLD, x, y, 1.9)
        s.star(x, y)
    s.poly(CRIMSON, 9, 13, 12, 9, 15, 13, 12, 16)
    s.star(12, 12, CORAL)
    s.box(PLUM, 5, 12, 6, 13)
    s.box(PLUM, 17, 12, 18, 13)


def _connected(s, active):
    c, bright, shade = (JADE, MINT, PINE) if active else (RED, CORAL, WINE)
    s.oval(shade, 12, 12, 10)
    s.oval(MID, 12, 12, 9)
    s.oval(INK, 12, 12, 8)
    for offset in (0, 4):
        y = 6 + offset
        s.line(c, 4 + offset, y + 3, 9 + offset // 2, y, 15 - offset // 2, y, 20 - offset, y + 3)
        s.line(bright, 5 + offset, y + 3, 9 + offset // 2, y + 1, 15 - offset // 2, y + 1, 19 - offset, y + 3)
    s.oval(c, 12, 16, 2)
    s.dot(WHITE, 12, 15)
    if not active:
        s.line(INK, 4, 18, 18, 4)
        s.line(RED, 5, 19, 19, 5)
        s.line(CORAL, 6, 19, 20, 5)


def _map(s):
    s.poly(GOLD, 2, 6, 8, 3, 15, 6, 21, 3, 21, 18, 15, 21, 8, 18, 2, 21)
    s.poly(CREAM, 2, 6, 8, 3, 8, 17, 2, 20)
    s.poly(WHITE, 15, 6, 21, 3, 21, 17, 15, 20)
    s.poly(JADE, 3, 8, 7, 5, 9, 7, 7, 10, 3, 11)
    s.poly(MOSS, 8, 6, 12, 8, 11, 12, 8, 10)
    s.poly(JADE, 15, 14, 19, 12, 20, 16, 16, 18)
    s.line(SKY, 10, 5, 13, 9, 12, 12, 14, 19)
    for x, y in ((4, 17), (6, 15), (8, 15), (10, 14), (12, 14), (14, 12)):
        s.dot(BRASS, x, y)
    s.line(CRIMSON, 15, 8, 19, 12)
    s.line(CRIMSON, 15, 12, 19, 8)
    s.line(RED, 16, 8, 19, 11)
    s.line(RED, 16, 12, 19, 9)


def _lock(s):
    s.oval(SKY, 11.5, 9, 7)
    s.oval(ICE, 11.5, 8, 6)
    s.oval(INK, 11.5, 9, 4)
    s.line(WHITE, 6, 8, 7, 5, 10, 3, 14, 3)
    s.box(BRASS, 3, 10, 20, 21)
    s.box(GOLD, 3, 10, 19, 19)
    s.box(LEMON, 4, 11, 6, 18)
    s.line(CREAM, 4, 10, 18, 10)
    s.box(OCHRE, 17, 11, 19, 18)
    s.oval(INK, 11.5, 14, 2.4)
    s.box(INK, 11, 15, 12, 18)


def sprites():
    for draw in (_soul, _airship, _boat, _chest, _fighter, _boss, _crown, _map, _lock):
        sprite = Sprite()
        draw(sprite)
        yield draw.__name__[1:], sprite
    for index in range(1, 8):
        sprite = Sprite()
        _seal(sprite, index)
        yield "seal" + str(index), sprite
    for state in (True, False):
        sprite = Sprite()
        _connected(sprite, state)
        yield "connected" if state else "disconnected", sprite


def build(out_dir):
    """Write the standalone sprites and legible unavailable-state alternatives."""
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, sprite in sprites():
        _png(out_dir / (name + ".png"), sprite.render())
        _png(out_dir / (name + "_off.png"), sprite.render(dim=True))
