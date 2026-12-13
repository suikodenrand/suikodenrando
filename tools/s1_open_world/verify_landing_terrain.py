"""Rebuild or verify the airship's regional landing tables from a supported HD install.

    python verify_landing_terrain.py --game "<Steam game folder>"

Requires UnityPy 1.25.4, NumPy and Pillow. Add --write to regenerate the C#
data. For repeated runs, --hd-flags accepts the output directory from
verify_hd_landing_ground.py. The game files are read-only.
"""

import argparse
import base64
import gc
import hashlib
import json
from pathlib import Path
import struct
import textwrap
import warnings
import zlib

import numpy as np
import UnityPy

from native_audit import require
from verify_hd_landing_ground import chart_assets, classify, FILES
from verify_lake_route import GAME_HASH

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/SuikodenRandomizer.Unified/ToranSurvey/ToranLandingTerrainData.cs"
WIDTH, HEIGHT = 130, 103
# Native region 8 has no traversable overworld chart.
CHARTS = ("a", "b", "c", "d", "e", "f", "g", "h", None, "j", "k", "z")
BUNDLES = {
    "screen": ("d5ad722a9eaaebd8f314f86a708b1bbf", "0a52b2d1b64ac8e2552dd1fa7e40ff6cba73651c2b25bcd826f8803b45296634"),
    "field": ("6ee0d97a8bc32fea45a1bb08e4accc9e", "8e225eefb8a5463528496502c2a8582d1242f2276ee8e24fbe60c6dc5edab600"),
}

# Visually reviewed SRN terrain artwork with open centers, including grass,
# tracks, bare ground and paving. Some ground also occurs below a chart's
# native foot threshold, e.g. when viewing the shore from the sailing chart.
OPEN_TILES = {
    "a": "76 99-100 103 105 109-110 117-118 120 125 128-129 133 135 139 142 144 147 161 163 191-192 195 199 209-210 212-213 215-218 222-226 231 236 239 244-245 247-253 257-258 261-266 269-270 272-280 282-284 287-288 290-292 295 301-303 306",
    "b": "84 99 106 138-139 141 145-147 150 152 154-156 158 175 190-191 194 204 240-293",
    "c": "110-112 125 128-129 131 133 135 140 142 144 146 151 154-155 157 161-162 168 173 192 199-200 204 206-208 215-239 241-247 249-265 284-291 296 301-303",
    "d": "47 97 99 104 128 131 135 148 152 155-158 161 167-168 173-175 178 181 191-193 200-201 221 228-229 237 245 250-282 286-290 292 294-302",
    "e": "24 36 42 46 52 62 88 91 97-98 104 115 124-125 136 144 146-147 199-214 216-242 244-264 266-267 269-271 273-276 280-281 283-287 289 291 293-297 299-302 304-305 307-316 318",
    "f": "38 42 65 69 84-87 93 106-108 110 113-115 124 132 144 147 151 197 201-215 217-219 222-243 245-259 261 263-264",
    "g": "90 94 132 135 138 143-144 149 155 159-160 165 168 171 174 178 182 191-192 198-199 201 203 208 210-212 215 219-232 235-240 243-255 259 267 279 284-285 288-300",
    "h": "43 91 97 121 123 125 132 146-147 151 154 158-163 172-174 177-179 182 192-193 197-244 250 252 270-271 273-275",
    "j": "38 55-56 58 60-62 73-74 77 80 82 89-90 121-122 124 126-127 132-141 147-152 154-160 163-165 168-171 174 177-179 181-184 189-192 194-196 198-213 216 218-219 224-226 232 236 241 247-249 256 258 260-261 264-268 274 283",
    "k": "90 114-115 120 136 153 157-159 163-165 169 175 192-195 199 204-205 208 211-212 218-219 221 226 233-248 250-285 294",
    "z": "76 99-100 103 105 109-110 117-118 120 125 128-129 133 135 139 142 144 147 161 163 191-192 195 199 209-210 212-213 215-218 222-226 231 236 239 244-245 247-253 257-258 261-266 269-270 272-280 282-284 287-288 290-292 295 301-303 306",
}

# Upper left of each native two-by-two MAPINFO entry; coordinates are
# villageZX - 5, villageZY - 1 in fieldMain. Values outside the viewport
# also occur in the original data.
ENTRANCES = {
    "a": [(17, 7), (18, 25), (28, 46), (45, 101), (55, 71), (58, 38), (81, 5), (89, 42), (113, 41), (126, 62)],
    "b": [(16, 61), (44, 32), (58, 104), (59, 59), (65, 32), (81, 1), (81, 11), (81, 82), (99, 101)],
    "c": [(36, 16), (54, 35), (63, 57), (86, 78), (97, 49), (111, 49), (122, 24), (123, 37)],
    "d": [(14, 24), (32, 70), (34, 49), (61, 41), (66, 81), (73, 21), (106, 47), (107, 71), (126, 53)],
    "e": [(19, 29), (38, 68), (57, 31), (66, 15)],
    "f": [(9, 61), (61, 38), (80, 42)],
    "g": [(62, 22), (63, 48), (63, 49), (65, 85)],
    "h": [(74, 65), (81, 90)],
    "j": [(30, 56), (39, 95), (42, 10), (44, 32), (58, 104), (94, 72), (99, 101), (102, 17), (115, 73)],
    "k": [(46, 79), (46, 81), (77, 14)],
    "z": [(-5, 0), (17, 7), (18, 25), (28, 46), (45, 101), (55, 71), (58, 38), (89, 42), (113, 41)],
}


def read_bundle(directory, name, suffix):
    basename, digest = BUNDLES[name]
    path = directory / (basename + ".bundle")
    with path.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == digest, f"Unsupported {name} bundle")
    env = UnityPy.load(str(path))
    assets = {}
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            data = obj.parse_as_dict()
            tag = data["m_Name"][0]
            if tag in OPEN_TILES and data["m_Name"] == tag + suffix:
                assets[tag] = data
    require(assets.keys() == OPEN_TILES.keys(), f"Missing {name} chart")
    return assets


def hd_exclusions(game, cached):
    if cached:
        results = {}
        for filename in FILES:
            per_region = json.loads((cached / filename).read_text(encoding="utf-8"))
            for key, pairs in per_region.items():
                tag = chr(ord("a") + int(key))
                result = results.setdefault(tag, np.zeros((HEIGHT, WIDTH), dtype=bool))
                if pairs:
                    x, y = np.array(pairs).T
                    result[y, x] = True
        return results
    results = {}
    for tag, asset, deps in chart_assets(game):
        props, trees, cliffs = classify(tag, asset, deps)
        results[tag] = props | trees | cliffs
        print(f"Read {tag.upper()} HD ground", flush=True)
        gc.collect()
    return results


def open_art(tag):
    result = np.zeros(320, dtype=bool)
    for token in OPEN_TILES[tag].split():
        numbers = list(map(int, token.split("-")))
        result[numbers[0]:numbers[-1] + 1] = True
    return result


def pack(bits):
    return np.packbits(bits, bitorder="little").tobytes()


def generate(game, cached):
    with (game / "GameAssembly.dll").open("rb") as assembly:
        require(hashlib.file_digest(assembly, "sha256").hexdigest() == GAME_HASH,
                "Unsupported native walking rules and town entry positions")
    directory = game / "Suikoden I and II HD Remaster_Data/StreamingAssets/aa/StandaloneWindows64"
    native = read_bundle(directory, "screen", "_data_srn")
    metadata = read_bundle(directory, "field", "_data")
    blocks = hd_exclusions(game, cached)
    raw = bytearray()
    for tag in CHARTS:
        if tag is None:
            raw.extend(bytes(320 // 8 + 2 + 2 * ((WIDTH * HEIGHT + 7) // 8)))
            continue
        screen = native[tag]
        require((screen["width"], screen["height"], len(screen["index"])) == (160, 120, 19200),
                f"Unexpected {tag} SRN dimensions")
        tiles = np.asarray(screen["index"]).reshape(120, 160)[9:9+HEIGHT, 15:15+WIDTH]
        art = open_art(tag)
        threshold = metadata[tag]["atari"]
        # Alternate Gregminster Z uses A's HD geometry with its own original
        # terrain IDs and village table. Copy before clearing entrance cells.
        visible = art[tiles] & ~blocks["a" if tag == "z" else tag]
        for x, y in ENTRANCES[tag]:
            if x + 1 >= 0 and y + 1 >= 0:
                visible[max(y, 0):y+2, max(x, 0):x+2] = False
        foot = tiles >= threshold
        if tag in ("a", "z"):
            # cell_chk also admits two low-numbered ground tiles on Gregminster
            # in foot mode, unconditionally, before the threshold comparison.
            foot |= (tiles == 76) | (tiles == 161)
        walkable = visible & foot
        raw.extend(pack(art))
        raw.extend(struct.pack("<H", threshold))
        raw.extend(pack(visible))
        raw.extend(pack(walkable))
        print(f"Field {tag.upper()} - {walkable.sum()} open walking tiles, {visible.sum()} open surface tiles")
    return raw


def render(raw):
    compressor = zlib.compressobj(9, wbits=-15)
    packed = base64.b64encode(compressor.compress(raw) + compressor.flush()).decode("ascii")
    chunks = textwrap.wrap(packed, 112)
    literals = " +\n".join(f'        "{chunk}"' for chunk in chunks)
    return ("// Generated by tools/s1_open_world/verify_landing_terrain.py from supported game data.\n"
            "namespace SuikodenRandomizer.AvatarPlugin;\n\n"
            "internal static partial class ToranLandingTerrain\n{\n"
            "    private const string PackedMaps =\n" + literals + ";\n}\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--hd-flags", type=Path)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    warnings.filterwarnings("ignore", message="No valid Unity version.*")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    raw = generate(args.game, args.hd_flags)
    if args.write:
        TARGET.write_text(render(raw), encoding="utf-8", newline="\n")
    else:
        # Compare decompressed data to allow compatible zlib implementations.
        lines = [line.strip().split('"')[1] for line in TARGET.read_text(encoding="utf-8").splitlines()
                 if line.lstrip().startswith('"')]
        require(zlib.decompress(base64.b64decode("".join(lines)), wbits=-15) == raw,
                "Airship terrain table differs from the installed game")
    print(f"Checked {len(raw)} terrain table bytes")


if __name__ == "__main__":
    main()
