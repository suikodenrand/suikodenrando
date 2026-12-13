"""Verify Discovery boat trips from an installed, supported HD game (Python 3.11+, UnityPy 1.25.4).

    python verify_lake_route.py --game "<game folder>"

Reads the original game assembly, lake tile map and pier event bundles. This is a
navigation-data check. Runtime patch entry and village events have separate tests.
"""

import argparse
import hashlib
import struct
import warnings
from collections import deque
from pathlib import Path

from native_audit import require


GAME_HASH = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a"
LAKE = ("d5ad722a9eaaebd8f314f86a708b1bbf", "0a52b2d1b64ac8e2552dd1fa7e40ff6cba73651c2b25bcd826f8803b45296634",
        -3579828638992838971, "j_data_srn")
LAKE_FIELD = ("6ee0d97a8bc32fea45a1bb08e4accc9e", "8e225eefb8a5463528496502c2a8582d1242f2276ee8e24fbe60c6dc5edab600",
              8381791628025711712, "j_data")
KAKU = ("3cf6bd57d020a40d34f3272e50534aab", "6d3591807b6c6f4c5139dc96487f36aafc263fce997b5f80da9d98189312ec0b",
        5882725928770774767, "vb2")
TEIEN = ("98a9126650a16eaac50d7cf36cb96977", "7de08d6cac007dba21378ad44e1814a71aa0428f26ee6d313dee39abe6b223ed",
         3993724758902861331, "vd2")
PIRATES = ("328c63641bf68655917fd4d87d8ba8bf", "00837eeaf997033b2e85a4cab1c1873a5e2f6046bc380bb91027c4000be2651b",
           3609464160546349561, "vb8")
SHASARAZADE = ("dcb762c62203fa19df0fba3f35f956b5", "958c949456c48dceaa9131193ab4ad1b9858631108aee845e0398c4356381573",
               -1102321423424020362, "vs2")


def read_asset(bundle_dir, asset):
    import UnityPy

    name, digest, object_id, expected = asset
    path = bundle_dir / (name + ".bundle")
    with path.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == digest, f"{expected} bundle changed")
    with warnings.catch_warnings():
        warnings.filterwarnings("ignore", message="No valid Unity version found, defaulting.*")
        env = UnityPy.load(str(path))
        obj = next(obj for obj in env.objects if obj.path_id == object_id)
        data = obj.parse_as_dict()
    require(data["m_Name"] == expected, f"Unexpected object at {object_id}")
    return data


def read_port(image, offset, village_id):
    # The supported G1_fdata_c initializer writes four adjacent MAPINFO
    # fields. Some instances prepare call arguments between those stores.
    code = image[offset:offset + 33]
    if code[7:10] == b"\x48\x8b\xd7" and code[17:20] == b"\x48\x8b\xcb":
        code = code[:7] + code[10:17] + code[20:]
    require(code[:3] == b"\xc7\x47\x10" and int.from_bytes(code[3:7], "little") == village_id
            and code[7:10] == b"\xc7\x47\x14" and code[14:18] == b"\x66\xc7\x47\x18"
            and code[20:23] == b"\xc7\x47\x1a", "Unrecognized MAPINFO initializer")
    in_check, floor, field_x = struct.unpack_from("<BBH", code, 10)
    field_y = struct.unpack_from("<H", code, 18)[0]
    require((in_check, floor) == (0, 0), "A town's native entry now needs a condition or selects a different floor")
    return (field_x, field_y), (code[23], code[24])


def field_origin(x, y):
    # fieldMain compares map_offset + (5,1) to each MAPINFO landmark.
    return x - 5, y - 1


def port_tiles(landmark):
    x, y = field_origin(*landmark)
    return {(x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1)}


def departure(village, index, *, verify_decline=False):
    script = bytes(village["eventData"][0]["eventDat"][index]["eventCom"])
    prompt = script.index(b"\x2f\x82")  # two choices, followed by the decline label
    accepted = prompt + 3
    require(script[accepted:accepted + 5] == bytes((0x42, 12, 3, 0xfb, 9)),
            f"Missing stock departure into Lake Toran at {village['m_Name']}/0 event {index}")
    if verify_decline:
        # The original choice handler scans individual bytes for the first
        # matching label. It must skip the whole transfer and then reach END.
        label = script.index(script[prompt + 2], accepted + 1)
        require(label >= accepted + 7 and script[label + 1] == 0xfd,
                f"Declining the boat fails to end the event at {village['m_Name']}/0 event {index}")
    return field_origin(script[accepted + 5], script[accepted + 6])


def cardinal_neighbors(x, y):
    return (x, y - 1), (x + 1, y), (x, y + 1), (x - 1, y)


def connected_land(tiles, start, minimum_tile):
    land = {(x, y) for y in range(103) for x in range(130) if tiles[(y + 9) * 160 + x + 15] >= minimum_tile}
    require(start in land, f"Expected land at {start}")
    component = {start}
    frontier = deque(component)
    while frontier:
        for point in cardinal_neighbors(*frontier.popleft()):
            if point in land and point not in component:
                component.add(point)
                frontier.append(point)
    return component


def sailing_distance(tiles, start, target, ports):
    def navigable(x, y):
        # Native cell_chk admits these tiles to the fishing boat without any
        # whirlpool or story check. Deliberately prove a route on ordinary water.
        return 0 <= x <= 129 and 0 <= y <= 102 and tiles[(y + 9) * 160 + x + 15] <= 20

    require(navigable(*start) and start not in ports, f"Invalid starting water at {start}")
    frontier = deque([(start, 0)])
    seen = {start}
    while frontier:
        (x, y), depth = frontier.popleft()
        if (x, y) in target:
            return depth, (x, y)
        if (x, y) in ports:
            continue  # A different port would interrupt this trip.
        for p in cardinal_neighbors(x, y):
            if p not in seen and navigable(*p):
                seen.add(p)
                frontier.append((p, depth + 1))
    raise ValueError(f"No continuous sailing route from {start} to {sorted(target)}")


def verify(game):
    import UnityPy

    native = (game / "GameAssembly.dll").read_bytes()
    require(hashlib.sha256(native).hexdigest() == GAME_HASH, "Unsupported HD game assembly")
    kaku, kaku_pier = read_port(native, 0x11fd702, 15)
    teien, teien_pier = read_port(native, 0x11fd86e, 56)
    pirates, pirates_pier = read_port(native, 0x11fd7b7, 47)
    shasarazade, shasarazade_pier = read_port(native, 0x11fd69f, 80)
    require((kaku_pier, teien_pier, pirates_pier, shasarazade_pier) == ((18, 68), (87, 30), (20, 26), (13, 21)),
            "Unexpected native pier arrival")
    bundles = game / "Suikoden I and II HD Remaster_Data/StreamingAssets/aa/StandaloneWindows64"
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    lake = read_asset(bundles, LAKE)
    require((lake["width"], lake["height"], len(lake["index"])) == (160, 120, 19200), "Unexpected lake layout")
    kaku_boat = departure(read_asset(bundles, KAKU), 8, verify_decline=True)
    village = read_asset(bundles, TEIEN)
    teien_boat = departure(village, 16)
    require(teien_boat == departure(village, 17), "Teien's two boat prompts disagree on their departure point")
    fortress = read_asset(bundles, PIRATES)
    dock_trigger = fortress["eventData"][0]["eventDat"][0]["eventForm"]
    require(dock_trigger == [11, 18, 22, 12, 30, 30, 4, 2, 6, 6, 6, 6, 6],
            "Pirate's Fortress departure no longer triggers at the south pier")
    pirates_boat = departure(fortress, 0, verify_decline=True)
    shasarazade_boat = departure(read_asset(bundles, SHASARAZADE), 17, verify_decline=True)
    # All other distinct, nonzero landmark positions in area J of this native
    # build, including inactive and alternate versions of the castle and fortress.
    others = ((47, 11), (99, 73), (104, 102), (63, 105), (49, 33))
    ports = set().union(*(port_tiles(p) for p in (kaku, teien, pirates, shasarazade, *others)))
    for name, start, end, arrival in (
        ("Fresh start to Teien", field_origin(110, 75), teien, teien_pier),
        ("Kaku to Teien", kaku_boat, teien, teien_pier),
        ("Teien to Kaku", teien_boat, kaku, kaku_pier),
        ("Kaku to Pirate's Fortress", kaku_boat, pirates, pirates_pier),
        ("Pirate's Fortress to Kaku", pirates_boat, kaku, kaku_pier),
        ("Teien to Pirate's Fortress", teien_boat, pirates, pirates_pier),
        ("Pirate's Fortress to Teien", pirates_boat, teien, teien_pier),
        ("Teien to Shasarazade", teien_boat, shasarazade, shasarazade_pier),
        ("Shasarazade to Teien", shasarazade_boat, teien, teien_pier),
    ):
        distance, landing = sailing_distance(lake["index"], start, port_tiles(end), ports)
        print(f"{name}: {distance} cardinal steps on ordinary water, field origin {start} to {landing}, pier {arrival}")

    # From the reported berth, the player can walk into the fortress. The
    # fishing boat can come alongside the whole island's shallow-water rim.
    berth = (27, 54)
    threshold = read_asset(bundles, LAKE_FIELD)["atari"]
    foot = connected_land(lake["index"], berth, threshold)
    require(foot & port_tiles(pirates), "The reported berth no longer connects to the Pirate's Fortress entrance")
    island = connected_land(lake["index"], berth, 21)
    coast = {p for cell in island for p in cardinal_neighbors(*cell)} - island
    near_berth = {p for p in coast - ports if max(abs(p[0] - berth[0]), abs(p[1] - berth[1])) <= 2}
    require(near_berth == {(25, 52), (25, 56)}, "Unexpected shoreline beside the reported berth")
    for shore in sorted(near_berth):
        distance, _ = sailing_distance(lake["index"], pirates_boat, {shore}, ports)
        back, landing = sailing_distance(lake["index"], shore, port_tiles(pirates), ports)
        print(f"Pirate's Fortress departure {pirates_boat} to shore {shore} near parked airship {berth}: "
              f"{distance} sailing steps, then {back} steps back into the fortress at {landing}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    try:
        verify(parser.parse_args().game)
    except (ImportError, OSError, ValueError) as error:
        parser.exit(1, f"Lake route verification failed: {error}\n")
