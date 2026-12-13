"""Read build-bound S1 event records. A successful match is static evidence only."""

import hashlib
import json
import warnings
from collections import defaultdict


def require(condition, message):
    if not condition:
        raise ValueError(message)


def check_event(spec, physical_map, event):
    key = spec["event"]
    put, form, commands = (list(event[field]) for field in ("eventPut", "eventForm", "eventCom"))
    identity = [physical_map, *(event[field] for field in ("x", "y", "flag1", "image", "putno")),
                put, form, commands]
    encoded = json.dumps(identity, separators=(",", ":")).encode("ascii")
    require(hashlib.sha256(encoded).hexdigest() == spec["digest"], f"{key} event identity differs")

    # Bind each claimed grant or transfer to its complete event identity.
    if "role" in spec:
        role = spec["role"]
        require(put[:3] == [0x11, role, 0x06], f"{key} membership placement gate")
        require(form[:5] == [0x14, 0xff, 1, 0x05, 0x06], f"{key} castle level and interaction gates")
        for offset in spec["member_offsets"]:
            require(commands[offset:offset + 2] == [0x45, role], f"{key} membership at {offset}")
        require(commands[spec["end_offset"]] == 0xfd, f"{key} accepted path terminator")
    elif "item" in spec:
        index, mask = spec["flag_byte"], spec["flag_mask"]
        require(event["flag1"] == 0x20 and put[:5] == [8, index, mask, 6, 0]
                and form[:5] == [8, index, mask, 5, 6], f"{key} chest collection gate")
        require(commands[:3] == [9, index, mask] and commands[5:9] == [0x49, spec["item"], 0x49, 0xff],
                f"{key} chest flag, item and message boundaries")
    else:
        for offset, expected in spec["anchors"].items():
            start = int(offset)
            require(commands[start:start + len(expected)] == expected, f"{key} command at {start}")


class EventAudit:
    """Check reviewed command boundaries. Byte-pattern searches can mistake operands for opcodes."""

    def __init__(self, manifest):
        specs = manifest["checks"] + manifest["support_events"]
        self.specs = {s["event"]: s for s in specs}
        require(len(self.specs) == len(specs), "Duplicate full event identity")
        self.flag = manifest["founding_flag"]
        self.uses = defaultdict(list)
        sites = set()
        for use in self.flag["uses"]:
            key = (use["event"], use["stream"], use["offset"])
            require(key not in sites, f"Duplicate flag site {key}")
            sites.add(key)
            self.uses[use["event"]].append(use)
        self.wanted = self.specs.keys() | self.uses.keys()
        self.seen = set()

    def check(self, key, physical_map, event):
        require(key not in self.seen, f"Duplicate event {key}")
        if key in self.specs:
            check_event(self.specs[key], physical_map, event)
        opcodes = {"require_set": 7, "require_clear": 8, "write_set": 9}
        for use in self.uses.get(key, ()):
            operation, stream, offset = use["operation"], use["stream"], use["offset"]
            allowed = ("eventCom",) if operation == "write_set" else ("eventForm", "eventPut")
            require(stream in allowed, f"{key} invalid stream for {operation}")
            expected = [opcodes[operation], self.flag["byte"], self.flag["mask"]]
            require(list(event[stream][offset:offset + 3]) == expected, f"{key} flag use at {stream}+{offset}")
        self.seen.add(key)

    def results(self):
        require(self.seen == self.wanted, f"Missing original events {sorted(self.wanted - self.seen)}")
        writes = sum(use["operation"] == "write_set" for use in self.flag["uses"])
        return {"event_records": len(self.seen), "full_event_identities": len(self.specs),
                "flag_reads": len(self.flag["uses"]) - writes, "flag_writes": writes}


def audit_area_table(manifest, path):
    areas = json.loads(path.read_text(encoding="utf-8-sig"))["areas"]
    rows = {(a["areaIndex"], v["villageIndex"]): v for a in areas for v in a["villages"]}
    for entry in manifest["map_entries"]:
        key = (entry["area"], entry["village"])
        row = rows.get(key)
        require(row is not None, f"Missing MAPINFO entry {key}")
        actual = (row["assetName"], row["mapEMapNo"], row["inCheck"],
                  [row["villageZX"], row["villageZY"]], [row["mapFZX"], row["mapFZY"]])
        expected = (entry["asset"], entry["event_map"], entry["in_check"], entry["field_xy"], entry["entry_xy"])
        require(actual == expected, f"MAPINFO entry {key} differs from {entry['asset']}")
    return len(manifest["map_entries"])


def audit_corpus(manifest, directory):
    audit = EventAudit(manifest)
    with (directory / "original-events.jsonl").open(encoding="utf-8-sig") as stream:
        for line in stream:
            event = json.loads(line)
            asset = event["assetName"]
            key = f"{asset}:{event['mapIndex']}:{event['eventIndex']}"
            if key not in audit.wanted:
                continue
            require(event["game"] == "GSD1" and event["source"]["sha256"] == manifest["assets"][asset]["sha256"],
                    f"{key} original bundle provenance")
            audit.check(key, event["mapMetadata"]["mapPutMapnum"], event)
    return {**audit.results(), "map_entries": audit_area_table(manifest, directory / "area-villages.json")}


def audit_game(manifest, game):
    try:
        import UnityPy
    except ImportError as error:
        raise ValueError("Reading Unity bundles requires UnityPy 1.25.4 for this Python interpreter.") from error

    with (game / "GameAssembly.dll").open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == manifest["game_sha256"],
                "GameAssembly.dll differs from the reviewed HD build")
    data_dir = game / "Suikoden I and II HD Remaster_Data"
    bundles = data_dir / "StreamingAssets" / "aa" / "StandaloneWindows64"
    # The bundle headers omit the player version. Confirm the fallback in the installed player.
    with (data_dir / "globalgamemanagers").open("rb") as stream:
        require(b"2022.3.28f1" in stream.read(256), "Unexpected Unity player version")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    audit = EventAudit(manifest)
    for asset, pin in manifest["assets"].items():
        bundle = bundles / (pin["bundle"] + ".bundle")
        with bundle.open("rb") as stream:
            require(hashlib.file_digest(stream, "sha256").hexdigest() == pin["sha256"], f"{asset} bundle differs")
        with warnings.catch_warnings():
            warnings.filterwarnings("ignore", message="No valid Unity version found, defaulting.*")
            env = UnityPy.load(str(bundle))
            data = env.container[pin["guid"]].deref().parse_as_dict()
        require(data["m_Name"] == asset, f"{asset} object identity")
        maps = data["eventData"]
        for entry in manifest["map_entries"]:
            if entry["asset"] == asset:
                table = maps[entry["event_map"]]
                require(table["mapEventMax"] == len(table["eventDat"]), f"{asset} entry event table")
        for key in sorted(audit.wanted):
            name, table_index, record_index = key.split(":")
            if name == asset:
                table = maps[int(table_index)]
                audit.check(key, table["mapPutMapnum"], table["eventDat"][int(record_index)])
    return {**audit.results(), "game_build": manifest["game_sha256"], "bundles": len(manifest["assets"])}
