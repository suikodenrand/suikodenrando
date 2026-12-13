"""Verify top-down symbol sampling addresses against the installed Suikoden I HD maps.

Use --write to regenerate the table with Python 3.11+, NumPy and UnityPy 1.25.4.
Only output-pixel coordinates and texture sampling addresses are retained.
"""
import argparse
import base64
import gc
from pathlib import Path
import re
import struct
import textwrap
import warnings
import zlib

import numpy as np
import UnityPy

from native_audit import require
from verify_hd_landing_ground import chart_assets, field_geometry, field_nodes


TARGET = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey/ToranWorldSymbols.cs"
# A checkpoint can have two approaches but only one model. Pick one complete
# copy for each, including for the boat maps which duplicate inland symbols.
OWNERS = dict(a=(35, 37, 39, 41, 42, 73), b=(43, 44, 45, 46, 47, 54),
              c=(49, 50, 51, 53), d=(55, 56, 57, 58, 59, 62, 67, 74),
              e=(63, 64, 65), f=(66, 77), g=(60, 61, 69), h=(68, 76),
              j=(70, 71, 78), k=(72,))
W, H = 130 * 16, 103 * 16


def samples(vertices, mesh):
    # Slightly tilt the little models toward the camera so that the facade
    # remains visible. The footprint stays anchored on the native ground.
    xy = vertices[:, :2].copy()
    xy[:, 1] += (vertices[:, 2] - np.percentile(vertices[:, 2], 92)) * (.35 / 64)
    xy = xy * 16 - .5
    uv = np.asarray(mesh.m_UV0)[:, :2]
    result = {}
    for material, triangles in enumerate(mesh.get_triangles()):
        for triangle in triangles:
            ids = list(triangle)
            p = xy[ids]
            left, top = np.ceil(p.min(axis=0)).astype(int)
            right, bottom = np.floor(p.max(axis=0)).astype(int)
            left, top = max(left, 0), max(top, 0)
            right, bottom = min(right, W-1), min(bottom, H-1)
            if left > right or top > bottom:
                continue
            (ax, ay), (bx, by) = p[1:]-p[0]
            det = ax*by-ay*bx
            if abs(det) < 1e-8:
                continue
            y, x = np.mgrid[top:bottom+1, left:right+1]
            u, v = x-p[0, 0], y-p[0, 1]
            b, c = (u*by-v*bx)/det, (ax*v-ay*u)/det
            valid = (b >= 0) & (c >= 0) & (b+c <= 1)
            if not valid.any():
                continue
            weights = np.column_stack(((1-b-c)[valid], b[valid], c[valid]))
            depths = weights @ vertices[ids, 2]
            coords = np.clip(np.floor((weights @ uv[ids])*256), 0, 255).astype(int)
            for dest, depth, (s, t) in zip((y[valid]*W+x[valid]), depths, coords):
                if dest not in result or depth < result[dest][0]:
                    result[dest] = depth, material, t*256+s
    return result


def extract(game):
    rows = []
    source = TARGET.with_name("ToranWorldArt.cs").read_text(encoding="utf-8")
    paths = re.findall(r'"([^"]*)"', source.split("string[] TerrainPaths =", 1)[1].split("};", 1)[0])
    require(len(paths) == 11 and not paths[8], "Review the flight terrain path table")
    checked = set()
    for tag, asset, bundles in chart_assets(game):
        env = UnityPy.load(*map(str, bundles))
        root = env.container[asset].read()
        found = set()
        scaler = f"/{tag}_data/Rot/Scroll/Scaler/"
        terrain = scaler + paths[ord(tag) - ord("a")]
        for obj, path, matrix, active in field_nodes(root.m_Component[0].component, np.eye(4), ""):
            if path == terrain:
                parts = {p.component.type.name: p.component for p in obj.m_Component}
                require(active and "MeshRenderer" in parts, f"No active terrain mesh at {path}")
                material = parts["MeshRenderer"].read().m_Materials[0].read()
                tex = dict(material.m_SavedProperties.m_TexEnvs)["_MainTex"].m_Texture.read()
                require(tex.m_Name == f"tex_{tag}_data", f"Unexpected terrain texture at {path}")
                checked.add(tag)
                continue
            match = re.fullmatch(r"sym_(\d+)(?: \(1\))?", obj.m_Name.strip())
            if not match or not active or "/symbol/" not in path or int(match[1]) not in OWNERS[tag]:
                continue
            require(path == scaler + "symbol/" + obj.m_Name, f"Unexpected landmark path {path}")
            parts = {p.component.type.name: p.component for p in obj.m_Component}
            if "MeshFilter" not in parts or "MeshRenderer" not in parts:
                continue
            materials = parts["MeshRenderer"].read().m_Materials
            vertices, mesh = field_geometry(parts["MeshFilter"].read().m_Mesh, matrix)
            pixels = samples(vertices, mesh)
            groups = {}
            for dest, (_, slot, source) in sorted(pixels.items()):
                groups.setdefault(slot, []).append((dest, source))
            for slot, table in groups.items():
                material = materials[slot].read()
                tex = dict(material.m_SavedProperties.m_TexEnvs)["_MainTex"].m_Texture.read()
                require((tex.m_Width, tex.m_Height) == (256, 256), "Review changed symbol UV layout")
                # Most symbols share a single atlas across all submeshes.
                data, last = bytearray(), 0
                for dest, source in table:
                    data.extend(struct.pack("<IH", dest-last, source))
                    last = dest
                rows.append((ord(tag)-97, obj.m_Name, slot, bytes(data)))
                found.add(int(match[1]))
        require(found == set(OWNERS[tag]), f"Missing native symbols on {tag}: {set(OWNERS[tag])-found}")
        require(tag in checked, f"Missing flight terrain {terrain}")
        print(f"Field {tag}: verified terrain and {len(found)} native symbols", flush=True)
        del env, root
        gc.collect()
    require(checked == set("abcdefghjk"), f"Unexpected HD terrain set {checked}")
    return sorted(rows)


def render(rows):
    data = bytearray()
    for area, name, slot, table in rows:
        token = name.encode("ascii")
        data.extend(struct.pack("<BBB", area, slot, len(token)))
        data.extend(token)
        data.extend(struct.pack("<I", len(table)))
        data.extend(table)
    blob = base64.b64encode(zlib.compress(data, 9, wbits=-15)).decode()
    literals = " +\n".join('        "' + part + '"' for part in textwrap.wrap(blob, 112))
    return ("// Generated by tools/s1_open_world/verify_flight_symbols.py. Sampling addresses only.\n"
            "namespace SuikodenRandomizer.AvatarPlugin;\n\n"
            "internal static partial class ToranWorldArt\n{\n"
            "    private const string SymbolAddresses =\n" + literals + ";\n}\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    warnings.filterwarnings("ignore", message="No valid Unity version.*")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    rows = extract(args.game)
    code = render(rows)
    if args.write:
        TARGET.write_text(code, encoding="utf-8", newline="\n")
    else:
        def decode(source):
            return zlib.decompress(base64.b64decode("".join(re.findall(r'"([^"]+)"', source))), -15)
        require(decode(TARGET.read_text(encoding="utf-8")) == decode(code), "Symbol mapping has changed")
    print(f"Verified {sum(len(row[-1])//6 for row in rows)} projected landmark pixels.")
