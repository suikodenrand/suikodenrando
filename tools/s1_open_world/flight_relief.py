"""Render the historical flight survey from project tables. No external map input."""
import base64
from pathlib import Path
import re
import zlib

import numpy as np
from PIL import Image, ImageFilter


SURVEY = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey"
# The extra 20 tiles on each side form a continuous sea around the mainland.
RIM = 20
NAMES = ("Gregminster", "Seika and Kaku", "Great Forest", "Teien", "Warriors’ Village",
         "Dragon Knights", "Kirov", "Moravia", "", "Lake Toran", "Rikon River")


def unpack(text):
    return zlib.decompress(base64.b64decode("".join(re.findall(r'"([^"]+)"', text))), -15)


def load():
    routes = (SURVEY / "ToranFlightRoutes.cs").read_text(encoding="utf-8")
    origins = {int(a): (int(x), int(y)) for a, x, y in re.findall(r"new\((\d+), (-?\d+), (-?\d+)\)", routes)}
    survey = (SURVEY / "ToranAirshipHeightsData.cs").read_text(encoding="utf-8")
    tables = re.findall(r'(?m)^        (\d+) =>\s+((?:"[A-Za-z0-9+/=]+"(?: \+\s+|,))+)', survey)
    heights = {int(a): np.frombuffer(unpack(lines), dtype="<i2").reshape(205, 259) / 4 for a, lines in tables}
    ground = unpack((SURVEY / "ToranLandingTerrainData.cs").read_text(encoding="utf-8"))
    berths = (SURVEY / "ToranAirshipBerths.cs").read_text(encoding="utf-8")
    sites = [(int(a), int(x), int(y), name) for a, x, y, name in
             re.findall(r'\(new\((\d+), (\d+), (\d+)\), "([^"]+)"\)', berths)]
    sites.append((3, 106, 52, "Teien shipyard"))
    if len(origins) != 10 or heights.keys() != origins.keys() or len(ground) != 40680 or len(sites) != 43:
        raise ValueError("Review changed flight tables before generating a world.")
    # Additional places use entrance positions (native villageZX - 5, villageZY - 1).
    sites += [(0, 81, 5, "Magician’s Island"), (5, 9, 61, "Seek Valley"), (9, 30, 56, "Pirates’ Fortress"),
              (9, 94, 72, "Toran Lake Castle"), (9, 102, 17, "Shasarazade"), (3, 106, 47, "Teien")]
    return origins, heights, ground, sites


def extend_coast(land, elevation, covered):
    """Taper cropped map edges into illustrative coastal shelves outside the survey."""
    y, x = np.indices(land.shape, dtype="f")
    interior = Image.fromarray(covered.astype(np.uint8) * 255).filter(ImageFilter.BoxBlur(11))
    border = np.clip((1 - np.asarray(interior, dtype="f")/255) * 1.65, 0, 1)
    reach = (15 + 5*np.sin(x*.102 + np.cos(y*.14)) + 5*np.cos(y*.128 - np.sin(x*.13))
             + 2*np.sin(x*.46+y*.41) + 1.5*np.sin(y*.78-x*.61))
    # No generated land reaches the outer edge of the repeating ocean.
    def neighbours(values):
        return (np.roll(values, 1, 0) + np.roll(values, -1, 0)
                + np.roll(values, 1, 1) + np.roll(values, -1, 1))

    for distance in range(1, 31):
        count = neighbours(covered.astype("f"))
        fringe = ~covered & (count > 0)
        for plane in (land, elevation):
            plane[fringe] = neighbours(plane)[fringe] / count[fringe]
        elevation[fringe] *= .84
        land[fringe] *= np.clip((reach[fringe]-distance+2)/4, 0, 1)
        covered |= fringe
    # Round off the truncated slopes at the ends of the original sheets.
    for plane, steps in ((land, 13), (elevation, 24)):
        for _ in range(steps):
            plane += border * .16 * (neighbours(plane) - 4*plane)


def atlas():
    origins, heights, ground, sites = load()
    left = min(x for x, y in origins.values()) - RIM
    top = min(y for x, y in origins.values()) - RIM
    width = max(x for x, y in origins.values()) + 130 + RIM - left
    height = max(y for x, y in origins.values()) + 103 + RIM - top
    coverage = np.zeros((height, width), dtype=np.uint8)
    field = np.zeros((height * 2, width * 2, 3), dtype=np.float32)
    iy, ix = np.mgrid[:205, :259]
    # Resolve overlaps once in world space. A region's featureless skirt has
    # much less influence than its interior. The lake maps omit inland relief.
    margin = np.minimum.reduce([ix, 258-ix, iy, 204-iy]) / 2
    for area, (x, y) in origins.items():
        u, v = x-left, y-top
        coverage[v:v+103, u:u+130] += 1
        z = heights[area]
        if np.any(z == 32767 / 4):
            raise ValueError("Missing height samples")
        # Each prefab uses a different vertical origin. Plains form a large,
        # flat shelf, lower in depth than water. The lake has more water than land.
        flat = -4.75 if area == 9 else float(np.median(z))
        if area == 5:
            flat = 1.75
        relief = flat-z
        offset = area * 3390 + 42
        bits = np.unpackbits(np.frombuffer(ground, np.uint8, 1674, offset), bitorder="little")
        clear = bits[:130*103].reshape(103, 130)[(iy+1)//2, (ix+1)//2]
        weight = np.minimum(1, (margin+1)/14)**2 * (.45 if area in (9, 10) else 1.)
        # Separate land fraction and positive relief so a tall peak cannot
        # turn an otherwise unambiguous lake into land.
        sample = field[v*2:v*2+205, u*2:u*2+259]
        sample[:, :, 0] += weight
        sample[:, :, 1] += weight * (relief > -16)
        sample[:, :, 2] += weight * np.where(relief > 6, relief, np.where(clear, 0, -7))

    land, elevation = field[:, :, 1:].transpose(2, 0, 1) / np.maximum(field[:, :, 0], 1e-7)
    extend_coast(land, elevation, field[:, :, 0] > 0)
    places = []
    for a, x, y, name in sites:
        ox, oy = origins[a]
        u, v = x+ox-left, y+oy-top
        if not (0 <= x < 130 and 0 <= y < 103 and coverage[v, u]):
            raise ValueError(f"Unmapped site {name}")
        places.append([name, u, v, a, x, y])
    # A single label per destination, with alternate approaches retained for testing.
    charts = [[NAMES[a], x-left, y-top] for a, (x, y) in origins.items()]
    inner = coverage[RIM:-RIM, RIM:-RIM]
    print(f"{inner.shape[1]} x {inner.shape[0]}, {(inner > 0).sum()} mapped, "
          f"{(inner > 1).sum()} overlap, {(inner == 0).sum()} gaps. {len(places)} sites.")
    return land, elevation, dict(w=width, h=height, sites=places, maps=charts, rim=RIM)


def relief_image(land, elevation):
    """Draw an illustrative shaded map from scalar data, with a periodic sea."""
    h, w = land.shape
    size = (w*3, h*3)
    rng = np.random.default_rng(108)

    def scale(data):
        return np.asarray(Image.fromarray(data.astype("f")).resize(size, Image.Resampling.BICUBIC))

    def noise(n):
        return scale(rng.standard_normal((h//n, w//n), dtype=np.float32))

    def smooth(data, radius):
        pixels = np.clip(data * 255, 0, 255).astype(np.uint8)
        return np.asarray(Image.fromarray(pixels).filter(ImageFilter.GaussianBlur(radius)), dtype="f") / 255

    def mix(a, b, f):
        k = np.clip(f, 0, 1)[..., None]
        return a * (1-k) + b*k

    def color(r, g, b):
        return np.array([r, g, b], dtype="f")

    # Soften the square outer cutoffs. Artificial coastline is decorative only.
    shore = scale(land)
    large, detail = noise(12), noise(2)
    wet = smooth(shore, 10)
    coast = shore * .64 + wet * .36 + detail * .037 + large * .08
    coast = smooth(coast, 1.2)
    mask = coast > .5
    blur = smooth(mask, 16)
    tint = np.clip(.40+large*.09+noise(4)*.06, .05, .95)
    z = scale(elevation)
    rises = np.maximum(z-4, 0)
    gy, gx = np.gradient(rises)
    light = np.clip((gx + gy*.7) / (np.sqrt(1.8 + gx*gx + gy*gy)), -1, 1)
    grass = mix(color(131,160,92), color(207,192,122), tint)
    woods = mix(color(29,89,70), color(77,129,76), .6+tint*.22+detail*.15)
    ground = mix(grass, woods, (-z-1)/5)
    stone = mix(color(96,98,85), color(183,165,131), rises/160)
    relief = mix(ground, stone, (z-4)/38)
    relief = mix(relief, color(245,240,212), (rises-142+18*large)/64)
    relief += (46*light + 5*detail + 7*large)[..., None]
    relief = mix(relief, color(230,204,139), (.66-coast)*5)
    yy, xx = np.ogrid[:size[1], :size[0]]
    waves = np.sin(xx*2*np.pi*11/size[0]+1.8*np.cos(yy*2*np.pi*12/size[1])) * np.sin(yy*2*np.pi*57/size[1])
    sea = mix(color(19,61,86), color(49,148,157), blur*1.9)
    sea = mix(sea, color(151,215,191), (coast-.29)*4)
    sea += (waves*1.9).astype("f")[..., None]
    rgb = mix(sea, relief, (coast-.475)*20)
    return Image.fromarray(np.clip(rgb, 0, 255).astype("uint8"))


def encode_relief(image):
    # Small self-contained survey for the minimap and the first flight while
    # the game streams its own HD artwork. Rows start at the northern edge.
    indexed = image.quantize(256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    palette = bytes(indexed.getpalette()).ljust(768, b"\0")
    if indexed.size != (2460, 1962) or len(palette) != 768:
        raise ValueError("Invalid survey dimensions or palette")
    compressor = zlib.compressobj(9, wbits=-15)
    packed = compressor.compress(palette + indexed.tobytes()) + compressor.flush()
    return packed


def generate():
    land, elevation, _ = atlas()
    return encode_relief(relief_image(land, elevation))
