"""Rebuild HD airship landing exclusions from the supported Steam installation.

Requires Python 3.11+, UnityPy 1.25.4, Pillow and NumPy. With --output-dir,
emit three JSON mappings of chart ID to excluded [x,y] field coordinates.
The output contains derived navigation flags. No meshes or textures are saved.
"""

import argparse
import base64
import gc
import hashlib
import json
from pathlib import Path
import re
import struct
import warnings

import numpy as np
from PIL import Image, ImageDraw
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

from native_audit import require


WIDTH, HEIGHT = 130, 103
SAMPLES = 5
CATALOG_SHA = "58050334a4a236ae06e97a5d6b6f1c715ba5171bb03a4fe8c6890c55cca9d7ec"
# Median local Z on the flat native walking terrain, in chart prefab units.
PLAINS = dict(a=33, b=44, c=40, d=37, e=0, f=2, g=38, h=-1, j=-5, k=4)
FILES = ("hd-obstructions.json", "hd-obstructions-forest.json", "hd-obstructions-relief.json")


def chart_assets(game):
    directory = game / "Suikoden I and II HD Remaster_Data/StreamingAssets/aa"
    raw = (directory / "catalog.json").read_bytes()
    require(hashlib.sha256(raw).hexdigest() == CATALOG_SHA, "Unsupported Addressables catalog")
    catalog = json.loads(raw.decode("utf-8-sig"))
    keys = base64.b64decode(catalog["m_KeyDataString"])
    buckets = base64.b64decode(catalog["m_BucketDataString"])
    packed = base64.b64decode(catalog["m_EntryDataString"])
    records = list(struct.iter_unpack("<7i", packed[4:]))
    slots = []
    cursor = 4
    while cursor < len(buckets):
        offset, count = struct.unpack_from("<ii", buckets, cursor)
        rows = struct.unpack_from(f"<{count}i", buckets, cursor + 8)
        size = struct.unpack_from("<i", keys, offset + 1)[0] if keys[offset] == 0 else 0
        slots.append((keys[offset + 5:offset + 5 + size], rows))
        cursor += 8 + count * 4

    def bundles(index, visited):
        if index in visited:
            return
        visited.add(index)
        asset, _, dependency, _, _, _, kind = records[index]
        if catalog["m_resourceTypes"][kind]["m_ClassName"].endswith(".IAssetBundleResource"):
            yield directory / "StandaloneWindows64" / Path(catalog["m_InternalIds"][asset]).name
        if dependency >= 0:
            for child in slots[dependency][1]:
                yield from bundles(child, visited)

    for index, (asset, _, _, _, _, key, _) in enumerate(records):
        match = re.fullmatch(rb"gsd1-hd-map-([a-hjk])_data", slots[key][0])
        if match:
            yield match[1].decode(), catalog["m_InternalIds"][asset], list(bundles(index, set()))


def local_matrix(transform):
    p, s, q = transform.m_LocalPosition, transform.m_LocalScale, transform.m_LocalRotation
    x, y, z, w = q.x, q.y, q.z, q.w
    rotation = np.array([
        [1 - 2*(y*y + z*z), 2*(x*y - z*w), 2*(x*z + y*w)],
        [2*(x*y + z*w), 1 - 2*(x*x + z*z), 2*(y*z - x*w)],
        [2*(x*z - y*w), 2*(y*z + x*w), 1 - 2*(x*x + y*y)],
    ])
    matrix = np.eye(4)
    matrix[:3, :3] = rotation @ np.diag([s.x, s.y, s.z])
    matrix[:3, 3] = (p.x, p.y, p.z)
    return matrix


def field_nodes(reference, parent_matrix, parent_path, parent_active=True):
    transform = reference.read()
    obj = transform.m_GameObject.read()
    path = parent_path + "/" + obj.m_Name
    matrix = np.eye(4) if obj.m_Name == "Scroll" else parent_matrix @ local_matrix(transform)
    active = parent_active and obj.m_IsActive
    yield obj, path, matrix, active
    for child in transform.m_Children:
        yield from field_nodes(child, matrix, path, active)


def field_geometry(pointer, matrix):
    mesh = MeshHandler(pointer.read())
    mesh.process()
    vertices = np.asarray(mesh.m_Vertices) @ matrix[:3, :3].T + matrix[:3, 3]
    # Native DispFieldBG plus the common HD field scale places the center of
    # field tile 0,0 at (-4160, 3296) in Scroll axes. Tile centers become n+.5.
    vertices[:, 0] = vertices[:, 0] / 64 + 65.5
    vertices[:, 1] = 52 - vertices[:, 1] / 64
    return vertices, mesh


def surface_meshes(reference, parent_matrix, parent_path):
    for obj, path, matrix, _ in field_nodes(reference, parent_matrix, parent_path):
        terrain = "/mdl_" in path and "water" not in obj.m_Name and obj.m_Name != "sea_model"
        if terrain or "/symbol/" in path:
            parts = {p.component.type.name: p.component for p in obj.m_Component}
            if "MeshRenderer" not in parts or "MeshFilter" not in parts:
                continue
            materials = []
            for pointer in parts["MeshRenderer"].read().m_Materials:
                try:
                    materials.append(pointer.read() if pointer.path_id else None)
                except FileNotFoundError:  # Built-in Unity materials have no game bundle.
                    materials.append(None)
            names = [m.m_Name if m else "" for m in materials]
            physical_prop = (any(re.match("mat_sym_|mat_.*tree|mat_.*rock", name) for name in names)
                             and not any("cloud" in name or "effect" in name for name in names))
            pointer = parts["MeshFilter"].read().m_Mesh
            if pointer.path_id and (terrain or physical_prop):
                vertices, mesh = field_geometry(pointer, matrix)
                yield terrain, vertices, mesh, materials


def footprint(vertices, faces):
    # Subsample projected triangles, including buildings whose bounding boxes
    # span unoccupied land. Require 1/4 of a tile to be occupied by this mesh.
    scale = 8
    mask = Image.new("1", (WIDTH * scale, HEIGHT * scale))
    draw = ImageDraw.Draw(mask)
    points = np.rint(vertices[:, :2] * scale).astype(int)
    for group in faces:
        for triangle in group:
            draw.polygon(points[list(triangle)].ravel().tolist(), fill=1)
    return np.asarray(mask).reshape(HEIGHT, scale, WIDTH, scale).sum(axis=(1, 3)) >= 16


def draw_terrain(vertices, uvs, triangles, texture, frame, depth):
    for triangle in triangles:
        indices = list(triangle)
        points = vertices[indices]
        x0, y0 = np.maximum(np.floor(points[:, :2].min(axis=0)).astype(int), 0)
        x1, y1 = np.minimum(np.ceil(points[:, :2].max(axis=0)).astype(int), [depth.shape[1]-1, depth.shape[0]-1])
        if x0 > x1 or y0 > y1:
            continue
        a, b, c = points
        determinant = (b[1]-c[1])*(a[0]-c[0]) + (c[0]-b[0])*(a[1]-c[1])
        if abs(determinant) < 1e-10:
            continue
        y, x = np.mgrid[y0:y1+1, x0:x1+1]
        wt_a = ((b[1]-c[1])*(x+.5-c[0]) + (c[0]-b[0])*(y+.5-c[1])) / determinant
        wt_b = ((c[1]-a[1])*(x+.5-c[0]) + (a[0]-c[0])*(y+.5-c[1])) / determinant
        wt_c = 1 - wt_a - wt_b
        z = wt_a*a[2] + wt_b*b[2] + wt_c*c[2]
        region = np.s_[y0:y1+1, x0:x1+1]
        hits = (wt_a >= -1e-5) & (wt_b >= -1e-5) & (wt_c >= -1e-5) & (z < depth[region])
        if hits.any():
            if frame is not None:
                uv = np.column_stack([wt_a[hits], wt_b[hits], wt_c[hits]]) @ uvs[indices]
                h, w = texture.shape[:2]
                frame[region][hits] = texture[((1-uv[:, 1])*h).astype(int) % h, (uv[:, 0]*w).astype(int) % w]
            depth[region][hits] = z[hits]


def canopy_mask(frame):
    pixels = frame.reshape(HEIGHT, SAMPLES, WIDTH, SAMPLES, 3).transpose(0, 2, 1, 3, 4).astype(float)
    red, green, blue = pixels.mean(axis=(2, 3)).transpose(2, 0, 1)
    spread = pixels[:, :, :, :, 1].std(axis=(2, 3))
    contrast = (abs(np.diff(pixels, axis=2)).mean(axis=(2, 3)) + abs(np.diff(pixels, axis=3)).mean(axis=(2, 3))) / 2
    # Dense painted canopies have dark green/olive color, fine bright crown
    # highlights and little blue variation. A nearby patch confirms continuity.
    tree = ((green >= 68) & (green <= 134) & (red < 112) & (blue < 39) & (green-red > 7) & (green-red < 35)
            & (spread > 25) & (contrast[:, :, 1] > 25) & (contrast[:, :, 2] < contrast[:, :, 1] * .47))
    pad = np.pad(tree.astype(int), 1)
    neighborhood = sum(pad[y:y+HEIGHT, x:x+WIDTH] for y in range(3) for x in range(3))
    return tree & (neighborhood >= 3)


def classify(tag, asset, paths):
    env = UnityPy.load(*map(str, paths))
    obj = env.container[asset].read()
    require(obj.m_Name == tag + "_data", f"Unexpected field prefab {obj.m_Name}")
    frame = np.empty((HEIGHT * SAMPLES, WIDTH * SAMPLES, 3), dtype="uint8")
    frame[:] = (38, 80, 146)
    depth = np.full(frame.shape[:2], 100000., dtype="float32")
    props = np.zeros((HEIGHT, WIDTH), dtype=bool)
    for terrain, vertices, mesh, materials in surface_meshes(obj.m_Component[0].component, np.eye(4), ""):
        groups = mesh.get_triangles()
        if terrain:
            vertices[:, :2] *= SAMPLES
            for material, triangles in zip(materials, groups):
                main = next(value for key, value in material.m_SavedProperties.m_TexEnvs if key == "_MainTex")
                image = np.asarray(main.m_Texture.read().image.convert("RGB"))
                draw_terrain(vertices, np.asarray(mesh.m_UV0), triangles, image, frame, depth)
        else:
            props |= footprint(vertices, groups)
    # Ignore distant corners of the tile. The central 3x3 samples describe
    # the hull's support. Steep faces, seabeds and absent HD geometry fail here.
    center = depth.reshape(HEIGHT, SAMPLES, WIDTH, SAMPLES).transpose(0, 2, 1, 3)[:, :, 1:4, 1:4]
    relief = (abs(np.median(center, axis=(2, 3)) - PLAINS[tag]) > 25) | (np.ptp(center, axis=(2, 3)) > 20)
    return props, canopy_mask(frame), relief


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--output-dir", type=Path)
    parser.add_argument("--verify-dir", type=Path, help="Compare with previously derived masks.")
    args = parser.parse_args()
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    warnings.filterwarnings("ignore", message="No valid Unity version.*")
    results = [{} for _ in FILES]
    for tag, asset, paths in chart_assets(args.game):
        counts = []
        for result, mask in zip(results, classify(tag, asset, paths)):
            y, x = np.where(mask)
            cells = list(zip(x.tolist(), y.tolist()))
            result[str(ord(tag)-ord("a"))] = cells
            counts.append(len(cells))
        print(f"Field {tag.upper()} – {counts[0]} symbol, {counts[1]} canopy and {counts[2]} relief exclusions", flush=True)
        gc.collect()
    require(all(len(result) == len(PLAINS) for result in results), "Missing overworld chart")
    if args.output_dir:
        args.output_dir.mkdir(exist_ok=True, parents=True)
    for name, result in zip(FILES, results):
        if args.verify_dir:
            previous = json.loads((args.verify_dir / name).read_text())
            require(result.keys() == previous.keys() and
                    all(set(map(tuple, previous[area])) == set(cells) for area, cells in result.items()),
                    f"Exclusions differ for {name}")
        if args.output_dir:
            (args.output_dir / name).write_text(json.dumps(result, separators=(",", ":")), encoding="utf-8")


if __name__ == "__main__":
    main()
