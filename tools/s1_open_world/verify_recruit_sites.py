"""Check recruit and keeper positions and local keeper art against HD village exports.

Run python tools/s1_open_world/verify_recruit_sites.py --txt <UABEA text export folder>.
Add --corpus <original event corpus folder> for the entrance-to-talk-square flood fill.
This also uses decoded-commands.jsonl beside the corpus directory.
Uses only the standard library. The exports and the source are read-only.
"""
import argparse
from functools import lru_cache
from collections import defaultdict, deque
import json
from pathlib import Path
import re

from native_audit import require

SITES = Path(__file__).resolve().parents[2] / "src/SuikodenRandomizer.Unified/ToranSurvey/ToranWorldSites.cs"

# Additional Open World doors and arrivals absent from the original exports.
PATCHED_TRIGGERS = {
    ("vb3", 0): (7, (11, 47, 13, 48)),  # Lepant's mansion
    ("vf2", 0): (1, (13, 22, 28, 23)),  # Seek Valley south exit
}
PATCHED_ARRIVALS = {
    ("vb3", 0): [(29, 45), (12, 49), (50, 21)],
    ("vd3", 4): [(35, 9)],
    ("ve3", 1): [(31, 58)],
    ("vs1", 1): [(23, 40)],
}

# One draw per room, so alternate squares can never coexist. Retain all
# draw indices in tight interiors without weakening clearance from native NPCs.
ALTERNATE_SPACING = {
    ("va2", 10): 5, ("va4", 3): 5, ("va5", 0): 5, ("va6", 0): 4,
    ("va8", 6): 5, ("va8", 8): 5, ("vc6", 15): 5, ("vf1", 1): 5,
    ("vf1", 2): 4, ("vf1", 6): 5, ("vh1", 6): 3,
}

# GSD1 GoEventForm instruction lengths, including the opcode. Conditions are
# conjunctive. A flag operand can itself look like a coordinate or terminator.
FORM_LENGTH = {
    1: 3, 2: 3, 3: 1, 4: 2, 5: 1, 6: 1, 7: 3, 8: 3, 9: 3, 10: 3,
    11: 3, 12: 3, 13: 2, 14: 2, 15: 2, 16: 2, 17: 2, 18: 2, 19: 3,
    20: 3, 21: 2, 22: 2, 23: 2, 24: 2, 25: 2, 26: 1,
}


def trigger_bounds(form):
    # Original PLAYER_X/Y use strict bounds, PX_NEW/PY_NEW include both
    # ends. A missing axis spans the whole map. Reserve conditional triggers
    # too, since NPCs can be present under different combinations of flags.
    lo, hi = [0, 0], [255, 255]
    position = False
    cursor = 0
    while cursor < len(form):
        op = form[cursor]
        if op == 6:
            if position and all(a <= b for a, b in zip(lo, hi)):
                return (*lo, *hi)
            return None
        size = FORM_LENGTH.get(op)
        require(size and cursor + size <= len(form), f"Invalid eventForm at {cursor}: {form}")
        if op in (1, 2, 11, 12):
            position = True
            axis = 0 if op in (1, 11) else 1
            inset = 1 if op in (1, 2) else 0
            lo[axis] = max(lo[axis], form[cursor + 1] + inset)
            hi[axis] = min(hi[axis], form[cursor + 2] - inset)
        cursor += size
    raise ValueError(f"Unterminated eventForm: {form}")


def position_triggers(events):
    # Exit events frequently have x=y=0. Decode their eventForm even when
    # there is no visible actor, and stop at the first instruction terminator.
    for index, event in enumerate(events.split(" 0 EVENT_WK data")[1:]):
        raw = event.split(" vector eventForm", 1)[1].split(" vector eventCom", 1)[0]
        form = list(map(int, re.findall(r" UInt8 data = (\d+)", raw)))
        require(len(form) == number(raw, "size"), f"Incomplete eventForm for event {index}")
        bounds = trigger_bounds(form)
        if bounds:
            # All four coordinate opcodes occupy three bytes. Any extra
            # condition (including direction or input) makes this optional.
            cursor = 0
            while form[cursor] in (1, 2, 11, 12):
                cursor += 3
            yield index, bounds, form[cursor] == 6 and number(event, "flag1") == 0


def overlaps_trigger(bounds, x, y):
    left, top, right, bottom = bounds
    return x <= right and x + 1 >= left and y <= bottom and y + 1 >= top


def load_routes(corpus):
    entries, exits = defaultdict(set), defaultdict(set)
    for key, points in PATCHED_ARRIVALS.items():
        entries[key].update(points)
    entries["va4", 0].add((25, 20))
    for area in json.loads((corpus / "area-villages.json").read_text(encoding="utf-8-sig"))["areas"]:
        for village in area["villages"]:
            entries[village["assetName"], village["mapEMapNo"]].add((village["mapFZX"], village["mapFZY"]))
    # Look up transfers at decoded instruction boundaries. Command operands can
    # contain 0x03 (VILLAGEOUT) too. Only automatic, unguarded exits block paths.
    with (corpus.parent / "decoded-commands.jsonl").open(encoding="utf-8-sig") as stream:
        for record in map(json.loads, stream):
            key = record["assetName"], record["mapIndex"]
            for command in record["nodes"]:
                if command["name"] != "VILLAGEOUT":
                    continue
                exits[key].add(record["eventIndex"])
                args = command["operands"]
                if len(args) >= 3 and args[0] < 250 and args[0] != key[1]:
                    entries[key[0], args[0]].add(tuple(args[1:3]))
    return entries, exits


def reachable(entries, free, exits):
    # The engine tests the player's coordinate, not every tile under their
    # feet. Crossing a transfer to reach an otherwise walkable edge is invalid.
    visited = set()
    queue = deque(entries)
    while queue:
        x, y = point = queue.popleft()
        if point in visited or not all(free(x + i, y + j) for i in (0, 1) for j in (0, 1)):
            continue
        if any(a <= x <= c and b <= y <= d for a, b, c, d in exits):
            continue
        visited.add(point)
        queue.extend(((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))
    return visited


def number(text, key):
    match = re.search(rf" {key} = (-?\d+)", text)
    require(match, f"Missing {key} in map export")
    return int(match[1])


def section(text, key):
    return re.split(r"\n     [01] \w+ ", text.split(f" {key}\n", 1)[1], maxsplit=1)[0]


def load_art(paths, village, asset_id):
    files = paths[abs(asset_id)]
    matches = [p for p in files if p.name.startswith(village + "_map")] or files
    require(len(matches) == 1, f"{village} expected one scenery export for {asset_id}")
    return read_art(matches[0])


@lru_cache(maxsize=32)
def read_art(path):
    animations, patterns = path.read_text(encoding="utf-8-sig").split(" 0 PatternTable pattern_table", 1)
    frames = [set(map(int, re.findall(r" pattern_no = (\d+)", part)))
              for part in animations.split("    0 AnimeTable data")[1:]]
    sizes = []
    for part in patterns.split("    0 PatternTable data")[1:]:
        require(number(part, "center_x") == number(part, "center_y") == 0, "Unexpected scenery origin")
        w, h = (number(part, key) for key in ("size_x", "size_y"))
        collision = part.split(" vector atari_data", 1)[1].split(" Obj obj_table", 1)[0]
        sizes.append((w, h, list(map(int, re.findall(r"int data = (-?\d+)", collision)))))
    return frames, sizes


def scenery(data, frames, sizes):
    # Buildings, fences and trees often have collision only at their base.
    # Reserve the visible rectangle of every animation frame for placement.
    covered, solid = set(), set()
    for key in ("tatemono_data", "human_data"):
        for prop in section(data, key).split(" 0 TATEMONO_DATA data\n")[1:]:
            x, y = number(prop, "map_x"), number(prop, "map_y")
            animation = frames[number(prop, "anime_no")]
            require(animation, "Missing scenery frame")
            for frame in animation:
                w, h, bits = sizes[frame]
                # Partial 8-pixel cells are visible, but the collision table
                # only stores whole cells.
                columns = w // 8
                require(len(bits) == columns * (h // 8), f"Unexpected scenery collision data in frame {frame}")
                covered.update((x + dx, y + dy) for dx in range((w + 7) // 8) for dy in range((h + 7) // 8))
                solid.update((x + i % columns, y + i // columns) for i, value in enumerate(bits) if value & 3)
    return covered, solid


def event_clearances(village, room, events):
    # Include patched arrivals that differ from the exported game. All
    # distances are in map cells, using the top left of a 2x2 footprint.
    for point in PATCHED_ARRIVALS.get((village, room), ()):
        yield (*point, 5)
    for event in events.split(" 0 EVENT_WK data")[1:]:
        x, y = number(event, "x"), number(event, "y")
        if 0 < x < 254 and 0 < y < 254:
            placement = event.split(" vector eventPut", 1)[1].split(" vector eventForm", 1)[0]
            actor = number(event, "flag1") & 1 and number(placement, "size") > 0
            yield x, y, 10 if actor and number(event, "image") < 109 else 5


def check_room(village, room, data, points, covered, solid, events, triggers, routes):
    width, height = number(data, "width"), number(data, "height")
    indices, masks = (list(map(int, re.findall(r" data = (-?\d+)", section(data, key))))
                      for key in ("index", "atari_data"))
    require(len(indices) == width * height, f"{village}/{room} terrain size changed")

    def free(x, y):
        if (x, y) in solid or not (0 <= x < 2 * width and 0 <= y < 2 * height):
            return False
        tile = indices[y // 2 * width + x // 2]
        bit = (1 - tile % 2) * 4 + (y % 2) * 2 + x % 2
        return masks[tile // 2] & (1 << bit) == 0

    obstacles = list(event_clearances(village, room, events))
    key = village, room
    if routes:
        entries, exits = routes
        barriers = [bounds for index, bounds, automatic in triggers if automatic and index in exits[key]]
        accessible = reachable(entries[key], free, barriers)
        require(accessible, f"No usable native arrival in {village}/{room}")
    if key == ("vg3", 1):
        require(len(points) == 7 and len(set(points)) == 5, "Review weighted interior squares in vg3/1")
    for i, (x, y) in enumerate(points):
        failures = []
        feet = {(x + dx, y + dy) for dx in (0, 1) for dy in (0, 1)}
        if any((x + dx, y + dy) in covered for dx in range(-1, 3) for dy in range(-1, 3)):
            failures.append("scenery")
        if not all(free(*p) for p in feet):
            failures.append("terrain")
        if any(max(abs(x - a), abs(y - b)) < clearance for a, b, clearance in obstacles):
            failures.append("native actor, chest or arrival")
        approaches = ((x - 2, y), (x + 2, y), (x, y - 2), (x, y + 2))
        for index, bounds, _ in triggers:
            if overlaps_trigger(bounds, x, y):
                failures.append(f"actor on trigger {index} {bounds}")
            elif any(overlaps_trigger(bounds, a, b) for a, b in approaches):
                failures.append(f"talk approach on trigger {index} {bounds}")
        if sum(all(free(a + dx, b + dy) for dx in (0, 1) for dy in (0, 1)) for a, b in approaches) < 3:
            failures.append("narrow approach")
        if routes and not any(p in accessible for p in approaches):
            failures.append("no talk approach reachable without crossing an exit")
        if key != ("vg3", 1) and any(max(abs(x - a), abs(y - b)) < ALTERNATE_SPACING.get(key, 6)
                                    for a, b in points[:i]):
            failures.append("crowded")
        if failures:
            yield f"{village}/{room} ({x}, {y}) {', '.join(failures)}"


def verify_keeper_art(paths, village, room, data, images):
    # Native h2DACreate searches fp_no, then resolves the matching OPD.
    # Index zero is scenery. NPC sprites start at index one.
    ids = list(map(int, re.findall(r" fp_no = (-?\d+)", section(data, "hito_data"))))
    art = list(map(int, re.findall(r" m_PathID = (-?\d+)", section(data, "opd_table"))))
    for image in images:
        label = f"{village}/{room}, keeper image {image}"
        require(109 <= image < 255 and image in ids and ids.index(image) + 1 < len(art), f"Missing {label}")
        files = paths[abs(art[ids.index(image) + 1])]
        require(len(files) == 1, f"Missing or ambiguous OPD for {label}")
        raw = files[0].read_text(encoding="utf-8-sig")
        require(' string path = "person"' in raw and number(raw, "anime_kazu") >= 4,
                f"Missing four-direction field graphic for {label}")
        animations = raw.split("    0 AnimeTable data")[1:5]
        require(len(animations) == 4 and all(number(frame, "timer_kazu") > 0 for frame in animations),
                f"Invalid directional frames for {label}")


def verify(folder, source, corpus=None):
    routes = load_routes(corpus) if corpus else None
    paths = defaultdict(list)
    for path in folder.glob("*.txt"):
        match = re.search(r"-(\d+)\.txt$", path.name)
        if match:
            paths[int(match[1])].append(path)
    code = source.read_text(encoding="utf-8-sig")
    sprites = code.split("KeeperSprites = new()", 1)[1].split("};", 1)[0]
    keepers = {(v, int(m)): list(map(int, ids.split(", ")))
               for v, m, ids in re.findall(r'\[\("(\w+)", (\d+)\)\] = \[([\d, ]+)\]', sprites)}
    require(len(keepers) == sprites.count('[("') >= 40, "Review changed keeper pool or parser")
    text = code.split("Room[] Rooms =", 1)[1].split("};", 1)[0]
    rooms = re.findall(r'new\("(\w+)", (\d+), (\d+), \d+, \[(.*?)\]\)', text)
    require(len(rooms) == text.count('new("') >= 250, "Review changed meeting rooms or parser")
    require(len({(a, r) for a, r, *_ in rooms}) == len(rooms), "Duplicate room in meeting table")

    @lru_cache(maxsize=1)
    def export(village):
        files = list(folder.glob(f"{village}-CAB-*.txt"))
        require(len(files) == 1, f"Expected one village export for {village}")
        asset = files[0].read_text(encoding="utf-8-sig")
        return asset.split("    0 EVENT_VL data"), asset.split("    0 MAP data")

    errors = []
    total = keeper_total = trigger_total = 0
    for village, index, size, values in rooms:
        room = int(index)
        points = [(int(x), int(y)) for x, y in re.findall(r"new\((\d+), (\d+)\)", values)]
        require(len(points) == values.count("new(") > 0, f"{village}/{room} missing positions")
        total += len(points)
        records, maps = export(village)
        events = records[room + 1]
        require(number(events, "mapEventMax") == int(size), f"{village}/{room} event count changed")
        data = maps[number(events, "mapPutMapnum") + 1]
        if (village, room) in keepers:
            verify_keeper_art(paths, village, room, data, keepers[village, room])
            keeper_total += len(points)
        covered, solid = set(), set()
        if any(" 0 TATEMONO_DATA data" in section(data, key) for key in ("tatemono_data", "human_data")):
            frames, sizes = load_art(paths, village, number(section(data, "opd_table"), "m_PathID"))
            covered, solid = scenery(data, frames, sizes)
        if (village, room) == ("vb3", 0):
            require({(20, 70), (54, 71)} <= covered, "Missing Kouan fence in scenery export")
        triggers = list(position_triggers(events))
        trigger_total += len(triggers)
        if (village, room) in PATCHED_TRIGGERS:
            triggers.append((*PATCHED_TRIGGERS[village, room], False))
        errors.extend(check_room(village, room, data, points, covered, solid, events, triggers, routes))
    require(keepers.keys() <= {(v, int(m)) for v, m, *_ in rooms}, "Keeper room lacks verified positions")
    print(f"Checked {keeper_total} keeper positions in {len(keepers)} rooms with four-direction local sprites.")
    if routes:
        print("Checked approach paths from native and Open World arrivals with automatic exits blocked.")
    print(f"Checked {total} positions in {len(rooms)} rooms against {trigger_total} native and "
          f"{len(PATCHED_TRIGGERS)} Open World position triggers. "
          f"Found {len(errors)} conflicts.")
    require(not errors, "\n".join(errors))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--txt", type=Path, required=True)
    parser.add_argument("--corpus", type=Path)
    args = parser.parse_args()
    verify(args.txt, SITES, args.corpus)
