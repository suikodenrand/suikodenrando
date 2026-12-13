"""Check the new fountain spawn, nearby airship and Magician's Island return against HD map collision."""

import argparse
from collections import deque
from pathlib import Path

import UnityPy

from native_audit import require
from verify_lake_route import read_asset
from verify_landing_terrain import read_bundle


GREGMINSTER = ("dc921e25d0587da1e02fc964b6303eb2", "6a0134084f110be4fa1973cb5e3714be4e7f296d2a58663e50afd91ad8d9a096",
               251756517831713252, "va1")
STREET_ART = ("46dcddc44c94deac9af01c3cede53697", "00f367d14affe365bb67434e708c3c4ca08b87a064c324c759c8d8478def527d",
              5639365759155851260, "va1_map_00_00")
MAGICIANS_ISLAND = ("8a16194873b4d3fbc45f17b22e03bb1e", "2b06fbbb757e667bfb8c059a2225ea3d494297f40476c1fdff5df123f43a86e9",
                    4142333533901938455, "va4")
ISLAND_ART = (STREET_ART[0], STREET_ART[1], 7164644071633477072, "va4_map_00_00")


def blocked_tiles(street, art):
    width = 2 * street["width"]
    height = 2 * street["height"]
    blocked = set()
    for y in range(height):
        for x in range(width):
            tile = street["index"][y // 2 * street["width"] + x // 2]
            bits = street["atari_data"][tile // 2] >> (4 * ((tile + 1) % 2))
            if bits & (1 << (x % 2 + 2 * (y % 2))):
                blocked.add((x, y))
    for prop in street["tatemono_data"] + street["human_data"]:
        for frame in art["anime_table"][prop["anime_no"]]["timer_table"]:
            pattern = art["pattern_table"][frame["pattern_no"]]
            require(pattern["center_x"] == 0 and pattern["center_y"] == 0, "Unexpected street prop origin")
            columns = pattern["size_x"] // 8
            for i, value in enumerate(pattern["atari_data"]):
                if value & 3:
                    blocked.add((prop["map_x"] + i % columns, prop["map_y"] + i // columns))
    return blocked


def verify(game):
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    bundles = game / "Suikoden I and II HD Remaster_Data/StreamingAssets/aa/StandaloneWindows64"
    village = read_asset(bundles, GREGMINSTER)
    art = read_asset(bundles, STREET_ART)
    street = village["map_table"][0]
    fountain = street["tatemono_data"][131]
    require((fountain["map_x"], fountain["map_y"], fountain["anime_no"]) == (94, 38, 40), "Fountain moved")
    require([f["pattern_no"] for f in art["anime_table"][40]["timer_table"]] == [40, 41], "Fountain animation changed")
    blocked = blocked_tiles(street, art)
    width, height = 2 * street["width"], 2 * street["height"]
    actors = village["eventData"][0]["eventDat"]
    for i, actor in enumerate(actors):
        if i in {25, 26, 38, 39, 40, 41, 42, 43, 44, 45, 46} or actor["flag1"] != 3:
            continue
        blocked.update((actor["x"] + dx, actor["y"] + dy) for dx in (0, 1) for dy in (0, 1))
    require((101, 58) in blocked and actors[27]["x"] == 101 and actors[27]["y"] == 61,
            "Expected the south fountain rim and the nearby townsperson")
    require(actors[0]["eventForm"][:6] == [11, 90, 112, 12, 109, 109] and actors[0]["eventCom"][:3] == [3, 255, 253],
            "South gate no longer exits into the native overworld")

    def walkable(x, y):
        return 0 <= x < width - 1 and 0 <= y < height - 1 and all(
            (x + dx, y + dy) not in blocked for dx in (0, 1) for dy in (0, 1))

    start = (101, 59)
    require(walkable(*start), "The player intersects town collision at the fountain")
    steps = {start: 0}
    pending = deque([start])
    while pending:
        x, y = pending.popleft()
        for point in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            if point not in steps and walkable(*point):
                steps[point] = steps[x, y] + 1
                pending.append(point)
    exit_steps = [steps[x, 109] for x in range(90, 113) if (x, 109) in steps]
    require(exit_steps, "No route from the fountain around street actors and buildings to Gregminster's south gate")
    recruit = actors[35]
    require((recruit["x"], recruit["y"], recruit["image"]) == (34, 76, 122) and
            any(p in steps for p in ((32, 76), (36, 76), (34, 74), (34, 78))),
            "No walkable talking position beside the western Gregminster recruit")
    for door in (3, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24):
        form = actors[door]["eventForm"]
        require(form[0] == 11 and form[3] == 12 and form[6:8] == [4, 0], "Unexpected street door form")
        last_row = form[5] + int(door in (3, 6, 16))
        require(any((x, y) in steps for x in range(form[1], form[2] + 1) for y in range(form[4], last_row + 1)),
                f"Building art or a town actor blocks Gregminster door {door}")
    field = read_bundle(bundles, "screen", "_data_srn")["a"]
    data = read_bundle(bundles, "field", "_data")["a"]
    # The Gregminster MAPINFO landmark is (63,39), which occupies the four
    # native collision cells at x=58..59, y=38..39. The berth is directly south.
    for y in (40, 41):
        require(field["index"][(y + 9) * 160 + 58 + 15] >= data["atari"], "Gregminster's field exit/airship is obstructed")
    print(f"Gregminster: verified all 11 street doors, {min(exit_steps)} steps from the fountain (101,59) to the south gate, "
          "and the airship at (58,41).")
    island = read_asset(bundles, MAGICIANS_ISLAND)
    island_blocked = blocked_tiles(island["map_table"][0], read_asset(bundles, ISLAND_ART))
    for actor in island["eventData"][0]["eventDat"]:
        if actor["flag1"] & 3 == 3:
            island_blocked.update((actor["x"] + dx, actor["y"] + dy) for dx in (0, 1) for dy in (0, 1))
    require(all((x, y) not in island_blocked for x in (23, 24) for y in range(23, 34)),
            "The southbound walk from the island arrival to its return trigger is obstructed")
    print("Magician's Island: verified the path across the clearing from the native arrival to the southern field exit.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    verify(parser.parse_args().game)
