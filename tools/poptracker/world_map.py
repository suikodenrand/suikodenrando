"""Generate the Toran survey for Stars of Destiny's PopTracker pack.

The game plug-in already includes a derived, shaded survey (no game
textures). The map and its marker coordinates share the flight code's field
origins. Use Pillow and Segoe UI / Georgia (or DejaVu Sans / Serif) at build time.
"""
from pathlib import Path
import math
import re
import zlib

try:
    from PIL import Image, ImageDraw, ImageFont
except ImportError:
    Image = None  # Computing marker positions does not need rendering support.

SURVEY = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey"
SIZE = 902, 720

# Native MAPINFO entrance offsets (villageZX - 5, villageZY - 1).
# Use one approach for locations with several doors or two linked charts.
# Each label is placed outside a clear area reserved for a 14px check.
_PLACES = {
    "va1": ("Gregminster", 0, 58, 38, "N"),
    "va2": ("Rockland", 0, 89, 42, "S"),
    "va3": ("Lenankamp", 0, 55, 71, "E"),
    "va4": ("Magician's Island", 0, 81, 5, "E"),
    "va5": ("Sarady", 0, 17, 7, "E"),
    "va6": ("Kwaba", 0, 45, 101, "E"),
    "va7": ("Mt. Seifu", 0, 113, 41, "E"),
    "va8": ("Mt. Tigerwolf", 0, 28, 46, "W"),
    "vb1": ("Seika", 1, 81, 11, "E"),
    "vb2": ("Kaku", 1, 65, 32, "E"),
    "vb3": ("Kouan", 1, 59, 59, "E"),
    "vb4": ("Garan", 1, 16, 61, "E"),
    "vb5": ("Toran Lake Castle", 9, 94, 72, "W"),
    "vb6": ("Great Forest", 1, 81, 82, "E"),
    "vb8": ("Pirates' Fortress", 9, 30, 56, "E"),
    "vc1": ("Dwarf Trail", 2, 97, 49, "E"),
    "vc2": ("Village of the Dwarves", 2, 123, 37, "W"),
    "vc3": ("Dwarves' Vault", 2, 122, 24, "W"),
    "vc4": ("Village of the Elves", 2, 63, 57, "W"),
    "vc6": ("Pannu Yakuta", 2, 86, 78, "W"),
    "vd1": ("Antei", 3, 61, 41, "E"),
    "vd2": ("Teien", 3, 106, 47, "W"),
    "vd3": ("Rikon", 3, 107, 71, "E"),
    "vd4": ("Liukan's Hermitage", 10, 46, 79, "E"),
    "vd5": ("Soniere", 3, 66, 81, "E"),
    "vd6": ("Scarleticia", 3, 34, 49, "W"),
    "vd7": ("Northern Checkpoint", 3, 73, 21, "S"),
    "ve1": ("Warriors' Village", 4, 57, 31, "E"),
    "ve2": ("Qlon", 4, 19, 29, "W"),
    "ve3": ("Neclord's Castle", 4, 38, 68, "W"),
    "ve4": ("Lorimar", 3, 32, 70, "W"),
    "vf1": ("Dragons' Den", 3, 14, 24, "S"),
    "vf2": ("Seek Valley", 5, 9, 61, "E"),
    "vf3": ("Dragon Knights' Fortress", 5, 61, 38, "N"),
    "vg1": ("Kirov", 6, 65, 85, "E"),
    "vg2": ("Kalekka", 6, 63, 48, "W"),
    "vg3": ("Secret Factory", 6, 62, 22, "W"),
    "vh1": ("Moravia", 7, 74, 65, "W"),
    "vs2": ("Shasarazade", 9, 102, 17, "W"),
}
SITES = {asset: info[0] for asset, info in _PLACES.items()}

# Interior assets and late-story variants share their main entrance.
ALIASES = {
    "va9": "va1", "vaa": "va1", "vac": "va1", "vad": "va1", "vz1": "va1",
    "vz2": "va2", "vz3": "va3", "vz5": "va5", "vz7": "va1", "vz8": "va1",
    "vb5g": "vb5", "vb7": "vb5", "vb7a": "vb5", "vb7d": "vb5", "vb9": "vb5",
    "vc5": "vc4", "ve5": "ve2", "ve6": "ve3", "vs1": "vs2",
    # Mace's cabin is reached through Seek Valley (vf2:6/10), and both
    # versions of the Village of the Past share Qlon's cave (ve2:22/23).
    "vf4": "vf2", "vi1": "ve2", "vi2": "ve2",
}


def coordinates():
    """Project the game field offsets into pixel centers on the north-up survey."""
    table = (SURVEY / "ToranFlightRoutes.cs").read_text(encoding="utf-8-sig")
    origins = {int(a): (int(x), int(y)) for a, x, y in
               re.findall(r"new\((\d+), (-?\d+), (-?\d+)\)", table)}
    if set(origins) != {0, 1, 2, 3, 4, 5, 6, 7, 9, 10}:
        raise ValueError("The flight chart index changed. Review the Toran map.")
    x0, y0 = (min(v[i] for v in origins.values()) - 20 for i in range(2))
    w = max(v[0] for v in origins.values()) + 130 + 20 - x0
    h = max(v[1] for v in origins.values()) + 103 + 20 - y0
    if (w, h) != (410, 327):
        raise ValueError("The flight chart bounds changed. Review the Toran map.")
    out = {}
    for code, (_, area, x, y, _) in _PLACES.items():
        ox, oy = origins[area]
        out[code] = (round((x + ox - x0) * SIZE[0] / w),
                     round((y + oy - y0) * SIZE[1] / h))
    return out


def _font(size, *names):
    for name in names:
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    raise OSError(f"Install one of these fonts to draw the tracker map: {names}")


def _terrain():
    raw = zlib.decompress((SURVEY / "ToranFlightRelief.dat").read_bytes(), -15)
    if len(raw) != 768 + 2460 * 1962:
        raise ValueError("Unexpected survey resolution or palette.")
    surface = Image.frombytes("P", (2460, 1962), raw[768:])
    # Recolour the relief via its indexed palette, preserving the contours in
    # the in-game atlas. The quieter values keep check colours legible.
    palette = []
    for r, g, b in zip(raw[:768:3], raw[1:768:3], raw[2:768:3]):
        if b > g - 4 and b > r + 8:
            depth = max(0., min(1., (g - 60.) / 94.))
            r, g, b = 9 + 23 * depth, 27 + 74 * depth, 52 + 68 * depth
        else:
            r, g, b = 10 + r * .69, 19 + g * .73, 24 + b * .77
        palette.extend((round(r), round(g), round(b)))
    surface.putpalette(palette)
    return _coasts(surface.convert("RGB")).resize(SIZE, Image.Resampling.LANCZOS)


def _coasts(image):
    """Soften three cropped survey sheet edges in the unplayable margins."""
    def adjust(x, y):
        # Displacements apply only inside these thin peripheral strips.
        # The zero weight on each side keeps the interior survey unchanged.
        sx = x * SIZE[0] / image.width
        sy = y * SIZE[1] / image.height
        def weight(v, midpoint, radius):
            return max(0, 1 - abs(v - midpoint) / radius)
        def headlands(t):
            return 7 + 7*math.sin(t*.066) + 4*math.sin(t*.17) + 2*math.cos(t*.43)
        dx = (weight(sx, 314, 34) * headlands(sy) *
              min(1, weight(sy, 79, 74)*2))
        dy = ((weight(sy, 429, 30) - weight(sy, 260, 38)) *
              min(1, weight(sx, 115, 116)*2) * headlands(sx))
        return x + dx * image.width / SIZE[0], y + dy * image.height / SIZE[1]

    for rect in ((275, 7, 350, 155), (0, 219, 233, 300), (0, 398, 233, 460)):
        x0, y0, x1, y1 = [round(value * image.size[i % 2] / SIZE[i % 2])
                          for i, value in enumerate(rect)]
        mesh = []
        for y in range(y0, y1, 6):
            for x in range(x0, x1, 6):
                r, b = min(x + 6, x1), min(y + 6, y1)
                mesh.append(((x - x0, y - y0, r - x0, b - y0),
                             (*adjust(x, y), *adjust(x, b), *adjust(r, b), *adjust(r, y))))
        image.paste(image.transform((x1 - x0, y1 - y0), Image.Transform.MESH, mesh,
                                    Image.Resampling.BICUBIC), (x0, y0))
    return image


def _ornaments(image):
    # Draw the compass, border and headings at high resolution.
    scale = 3
    w, h = SIZE
    layer = Image.new("RGBA", (w * scale, h * scale))
    d = ImageDraw.Draw(layer)
    gold = "#eed294"
    blue = "#88baca"
    def line(x1, y1, x2, y2, col, weight=1):
        d.line(tuple(round(t * scale) for t in (x1, y1, x2, y2)), col, round(weight * scale))

    def spaced(x, y, word, font, tracking, color):
        widths = [d.textlength(c, font) for c in word]
        x = x * scale - (sum(widths) + (len(widths) - 1) * tracking * scale) / 2
        for c, width in zip(word, widths):
            d.text((x, y * scale), c, font=font, fill=color, anchor="lm")
            x += width + tracking * scale

    d.rectangle((6 * scale, 6 * scale, (w - 6) * scale, (h - 6) * scale), outline="#988763", width=2)
    for x, dx in ((6, 1), (w - 6, -1)):
        for y, dy in ((6, 1), (h - 6, -1)):
            line(x, y, x + dx * 22, y, gold, 1.5)
            line(x, y, x, y + dy * 22, gold, 1.5)
            line(x, y + dy * 11, x + dx * 11, y, gold, 1)

    serif = ("georgia.ttf", "DejaVuSerif.ttf")
    sans = ("seguisb.ttf", "DejaVuSans.ttf")
    spaced(142, 50, "TORAN", _font(34 * scale, *serif), 5, gold)
    spaced(142, 84, "STARS OF DESTINY", _font(10 * scale, *sans), 2.8, blue)
    line(48, 70, 134, 70, "#8a826a")
    line(150, 70, 236, 70, "#8a826a")
    line(138, 70, 146, 70, gold, 1.4)
    line(142, 66, 142, 74, gold, 1.4)
    spaced(506, 301, "LAKE TORAN", _font(12 * scale, *serif), 1.7, "#95c4d6")
    cx, cy = 88, 173
    for radius in (33, 37):
        d.ellipse(tuple(t * scale for t in (cx - radius, cy - radius, cx + radius, cy + radius)),
                  outline="#527988", width=2)
    def point(angle, radius):
        return (round(scale * (cx + math.sin(angle) * radius)),
                round(scale * (cy - math.cos(angle) * radius)))
    for i in range(32):
        a = math.pi * i / 16
        d.line((point(a, 33), point(a, 37)), fill="#7395a5", width=2)
    for i in range(8):
        angle = math.pi * i / 4
        tip = point(angle, 44 if i % 2 == 0 else 29)
        for side, col in ((-1, gold), (1, "#87734f")):
            d.polygon((point(0, 0), point(angle + side * math.pi / 8, 9), tip), fill=col)
    d.ellipse(tuple(t * scale for t in (cx - 4, cy - 4, cx + 4, cy + 4)), fill="#0f233c", outline=gold, width=3)
    d.text((cx * scale, (cy - 53) * scale), "N", font=_font(12 * scale, *serif), fill=gold, anchor="mm")
    overlay = layer.resize(SIZE, Image.Resampling.LANCZOS)
    image.paste(overlay, (0, 0), overlay)


def _labels(image, markers):
    d = ImageDraw.Draw(image)
    fonts = {i: _font(i, "seguisb.ttf", "DejaVuSans.ttf") for i in (14, 16)}
    reservations = [(code, (x - 8, y - 8, x + 8, y + 8)) for code, (x, y) in markers.items()]
    for code, (x, y) in markers.items():
        label, _, _, _, side = _PLACES[code]
        capital = code == "va1"
        font = fonts[16 if capital else 14]
        left, top, right, bottom = d.textbbox((0, 0), label, font=font)
        w, h = right - left, bottom - top
        tx = x + 12 if side == "E" else x - 12 - w if side == "W" else x - w // 2
        ty = y + 12 if side == "S" else y - 12 - h if side == "N" else y - h // 2
        box = (tx - 2, ty - 2, tx + w + 2, ty + h + 2)
        for other, (u, v, r, b) in reservations:
            if box[0] < r and box[1] < b and box[2] > u and box[3] > v:
                raise ValueError(f"Toran labels overlap: {code} and {other}")
        if tx < 9 or ty < 9 or box[2] > SIZE[0] - 9 or box[3] > SIZE[1] - 9:
            raise ValueError(f"Toran label falls off map: {code}")
        reservations.append((label, box))
        d.text((tx - left, ty - top), label, fill="#ffda74" if capital else "#fff5d9",
               font=font, stroke_width=2, stroke_fill="#0c2131")
        d.ellipse((x - 4, y - 4, x + 4, y + 4), "#fff0bb", outline="#0a2036", width=2)


def build(out_dir):
    directory = Path(out_dir)
    directory.mkdir(parents=True, exist_ok=True)
    markers = coordinates()
    image = _terrain()
    _ornaments(image)
    _labels(image, markers)
    image.save(directory / "world.png", optimize=True)
    return {**markers, **{alias: markers[code] for alias, code in ALIASES.items()}}


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    build(parser.parse_args().output)
