"""Run with Python and Pillow from tools/poptracker. No installed PopTracker required."""
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from zipfile import ZipFile

import build


class TrackerPack(unittest.TestCase):
    def test_pack(self):
        with tempfile.TemporaryDirectory() as tmp:
            target = Path(tmp) / "pack.zip"
            build.build(target)
            # A repeat on the same toolchain must be byte-identical. Other
            # Python builds can use zlib-ng, which encodes identical data differently.
            repeat = Path(tmp) / "repeat.zip"
            build.build(repeat)
            self.assertEqual(hashlib.sha256(target.read_bytes()).digest(),
                             hashlib.sha256(repeat.read_bytes()).digest())
            with ZipFile(target) as pack:
                self.assertIsNone(pack.testzip())
                if build.OUTPUT.exists():
                    with ZipFile(build.OUTPUT) as published:
                        self.assertEqual(pack.namelist(), published.namelist())
                        for name in pack.namelist():
                            self.assertEqual(pack.read(name), published.read(name), name)
                manifest = json.loads(pack.read("manifest.json"))
                self.assertEqual(set(manifest["variants"]), {"seals"})
                for variant, info in manifest["variants"].items():
                    self.assertEqual(info["flags"], ["uat"])
                    items = json.loads(pack.read(variant + "/items.json"))
                    codes = {i["codes"] for i in items}
                    self.assertEqual(len(codes), len(items))
                    heroes = [i for i in items if i["codes"].startswith("fighter_") and i["codes"][-1].isdigit()]
                    self.assertEqual(len(heroes), 75)
                    self.assertEqual(len({i["name"] for i in heroes}), 75)
                    self.assertEqual(sum(c.startswith("guard_") and c[-1].isdigit() for c in codes), 7)
                    self.assertTrue({"permadeath", "roster_line", "joined_total", "living_total", "fallen_total",
                                     "field_total", "route_pass", "route_boat", "route_core"} <= codes)
                    data = pack.read(variant + "/data.lua").decode("utf-8")
                    watch = data.split('["watch"]={', 1)[1].split("}", 1)[0]
                    for key in ("wide_travel", "wind_rune_core", "kwaba_pass", "boat", "airship"):
                        self.assertIn(f'"{key}"', watch)
                    for code in ("route_core", "route_flight"):
                        for suffix in ("", "_off"):
                            self.assertIn(f"{variant}/panels/{code}{suffix}.png", pack.namelist())
                    for i in heroes:
                        self.assertEqual(i["type"], "progressive")
                        self.assertFalse(i["allow_disabled"])
                        self.assertEqual(len(i["stages"]), 3)
                        self.assertEqual(len({stage["img"] for stage in i["stages"]}), 3)
                        for stage in i["stages"]:
                            self.assertIn(variant + "/" + stage["img"], pack.namelist())
                        for prefix in ("fighter_", "starter_", "lost_"):
                            self.assertIn('"' + prefix + i["codes"].split("_")[1] + '"', data)
                    for i in items:
                        for key in ["img", "disabled_img"]:
                            if key in i:
                                self.assertTrue(i[key] in pack.namelist() or variant + "/" + i[key] in pack.namelist(), i)
                    locations = json.loads(pack.read(variant + "/locations.json"))
                    self.assertEqual(len(locations), 39)
                    sections = [s for site in locations for s in site["sections"]]
                    self.assertEqual(sum("Room " in s["name"] for s in sections), 145)
                    walking = {build.SITES[code]: count for code, count in (("vc1", 7), ("vc4", 0), ("vd7", 1))}
                    self.assertEqual({site["name"] for site in locations if "wide_travel" in json.dumps(site)}, set(walking))
                    for site in locations:
                        self.assertEqual(len(set(s["name"] for s in site["sections"])), len(site["sections"]))
                        if site["name"] in walking:
                            checks = site["sections"]
                            self.assertEqual(sum("Room " in s["name"] for s in checks), walking[site["name"]])
                            self.assertEqual(sum("recruit" in s["name"].lower() for s in checks), 4)
                            for check in checks:
                                self.assertEqual(check["access_rules"], ["boat", "wide_travel,kwaba_pass"])
                        for s in [site] + site["sections"]:
                            for rule in s.get("access_rules", []) + s.get("visibility_rules", []):
                                self.assertTrue(set(rule.split(",")) <= codes, rule)
                    layouts = json.loads(pack.read(variant + "/layouts.json"))
                    self.assertIn("tracker_broadcast", layouts)
                    self.assertIn("roster_line", json.dumps(layouts["tracker_broadcast"]))
                    self.assertEqual([t["title"] for t in layouts["tracker_default"]["tabs"]],
                                     ["World", "Finale", "Recruits", "Developer"])
                    self.assertNotIn("seal_location_", json.dumps(layouts["tracker_default"]["tabs"][:3]))
                    self.assertFalse(any("rumor" in code or "local_" in code for code in codes))
                    ruins = next(l for l in locations if l["name"] == "Toran Lake Castle")
                    self.assertEqual(next(s["access_rules"] for s in ruins["sections"] if "boss" in s["name"]), ["boat"])
                    fortress = next(l for l in locations if l["name"] == "Pirates' Fortress")
                    self.assertEqual(fortress["visibility_rules"], ["show_vb8"])
                    self.assertEqual([s["name"] for s in fortress["sections"]],
                                     ["Defeat the fortress guardian", "Recruit 1", "Recruit 2", "Recruit 3", "Other recruits"])
                    self.assertEqual(fortress["sections"][0]["visibility_rules"], ["fortress_available"])
                    self.assertTrue(all(s["access_rules"] == ["kwaba_pass,boat"] for s in fortress["sections"]))
                    self.assertIn('["@Pirates\' Fortress/Defeat the fortress guardian"]="fortress_defeated"', data)
                    def check_grid(node):
                        if isinstance(node, list):
                            for item in node:
                                check_grid(item)
                        elif isinstance(node, dict):
                            for row in node.get("rows", []):
                                self.assertTrue(set(row) <= codes)
                            for child in node.values():
                                check_grid(child)
                    check_grid(layouts)
                    self.assertTrue({"ruins", "fountain", "gide", "hydra", "seal7", "soul_level"} <= codes)
                    self.assertFalse(any(c.startswith(("mission_", "gate_", "ready_")) for c in codes))
                    self.assertEqual(sum(c.startswith("soul_") and c[-1].isdigit() for c in codes), 4)
                    self.assertEqual(next(s["access_rules"] for s in sections if s["name"] == "Present the seven seals"),
                                     [",".join("seal" + str(n) for n in range(1,8))])
                    for path in pack.namelist():
                        if path.endswith((".json", ".lua")):
                            body = pack.read(path).lower()
                            for token in (b"liberation", b"key_earring", b"mission_", b"gate_", b"ready_"):
                                self.assertNotIn(token, body, path)
                    self.assertFalse({"art/earring.png", "art/blueprints.png", "art/kirinji.png",
                                      "art/orders.png", "art/astral.png"} & set(pack.namelist()))

    def test_logic(self):
        spells, _, _ = build.source()
        self.assertEqual(spells, [(0, "Finger of Death"), (2, "Black Shadow"), (4, "Hell"), (6, "Final Judgment")])
        for code in ("vc1", "vc4", "vc5", "vd7"):
            self.assertEqual(build.entrance(code), ["boat", "wide_travel,kwaba_pass"])
        for code in ("vd5", "vi1", "vb7", "vc2", "vc3", "vc6", "vd2"):
            self.assertEqual(build.entrance(code), ["boat"])
        self.assertEqual(build.entrance("vb6"), ["kwaba_pass"])
        self.assertEqual(build.entrance("vh1"), ["airship"])
        self.assertEqual(build.entrance("vad"), ["gide"])
        self.assertEqual(build.entrance("vac"), ["fountain"])
        self.assertEqual(build.entrance("va7"), [])


if __name__ == "__main__":
    unittest.main()
