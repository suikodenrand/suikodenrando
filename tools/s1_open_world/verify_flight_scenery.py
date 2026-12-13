"""Check the flight landmark masks against the installed HD field prefabs."""

import argparse
import gc
from pathlib import Path
import re
import warnings

import numpy as np
import UnityPy

from native_audit import require
from verify_hd_landing_ground import chart_assets, field_geometry, field_nodes


SOURCE = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey"


def symbols(asset, bundles, origin):
    env = UnityPy.load(*map(str, bundles))
    root = env.container[asset].read()
    for obj, path, matrix, active in field_nodes(root.m_Component[0].component, np.eye(4), ""):
        if not active or "/symbol/" not in path or not re.fullmatch(r"sym_\d+(?: \(1\))?", obj.m_Name.strip()):
            continue
        parts = {p.component.type.name: p.component for p in obj.m_Component}
        if "MeshFilter" not in parts or "MeshRenderer" not in parts or not parts["MeshRenderer"].read().m_Enabled:
            continue
        pointer = parts["MeshFilter"].read().m_Mesh
        if not pointer.path_id:
            continue
        vertices, _ = field_geometry(pointer, matrix)
        centre = (vertices[:, :2].min(axis=0) + vertices[:, :2].max(axis=0)) / 2 - .5
        yield centre[0] + origin[0], centre[1] + origin[1]


def verify(game):
    routes = (SOURCE / "ToranFlightRoutes.cs").read_text(encoding="utf-8")
    origins = {int(i): (int(x), int(y)) for i, x, y in re.findall(r"new\((\d+), (-?\d+), (-?\d+)\)", routes)}
    scenery = (SOURCE / "ToranFlightScenery.cs").read_text(encoding="utf-8")
    marks = re.findall(r"new\((-?\d+), (-?\d+), ([0-9 <|]+)\)", scenery)
    require(len(origins) == 10 and len(marks) >= 19, "The flight table format or coverage changed")
    warnings.filterwarnings("ignore", message="No valid Unity version.*")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    art = {}
    for tag, asset, bundles in chart_assets(game):
        area = ord(tag) - ord("a")
        art[area] = list(symbols(asset, bundles, origins[area]))
        gc.collect()
    require(art.keys() == origins.keys(), "Missing HD field artwork")
    for x, y, bits in marks:
        expected = {int(area) for area in re.findall(r"1 << (\d+)", bits)}
        # Neighbouring charts can place a copy of a town a tile or two away.
        actual = {area for area, points in art.items()
                  if any(max(abs(int(x)-px), abs(int(y)-py)) < 3 for px, py in points)}
        require(actual == expected, f"Symbol near {x},{y} expected in {expected}, found in {actual}")
    print(f"Verified {len(marks)} landmark masks against {len(art)} installed HD field prefabs.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, required=True)
    verify(parser.parse_args().game)
