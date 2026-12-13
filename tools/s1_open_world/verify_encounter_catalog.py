"""Verify Open World encounter pools against the supported HD installation."""

import argparse
import hashlib
from pathlib import Path
import re
import warnings
from collections import Counter

import UnityPy
from UnityPy.classes.PPtr import PPtr

from native_audit import require


BUNDLES = {
    "24a126bdfe9401c0050d09717b1a017d": "1355231eb05bab9bd188beea7eb671daf57c1fb138c73cd90fe9ffae7f6d24cd",
    "93c7024ec13b084ba49177ddc267dc34": "422de17c320dfb935aaa86982d286922a7c3e0ae054a21deeabfa8a0d2082c2d",
    "f321f1fee224d2008fb1ac8bf5e4da29": "7d9e2a958e2bebd38bbddcbe4e6f3e580d2d268025ffb4bf33a3a4b9aed7d16f",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    args = parser.parse_args()
    directory = args.game / "Suikoden I and II HD Remaster_Data/StreamingAssets/aa/StandaloneWindows64"
    paths = [directory / (key + ".bundle") for key in BUNDLES]
    for path in paths:
        require(hashlib.sha256(path.read_bytes()).hexdigest() == BUNDLES[path.stem], f"Unsupported {path.name}")
    warnings.filterwarnings("ignore", message="No valid Unity version.*")
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.28f1"
    data = UnityPy.load(*(str(path) for path in paths))
    records, banks = {}, {}
    for asset in data.objects:
        if asset.type.name != "MonoBehaviour":
            continue
        row = asset.read_typetree()
        records[(asset.assets_file.name, asset.path_id)] = row
        if "monster_party" in row:
            banks[row["id"]] = (asset, row)

    def resolve(owner, pointers):
        refs = [PPtr(**p, assetsfile=owner.assets_file).deref() for p in pointers]
        return [records[(ref.assets_file.name, ref.path_id)] for ref in refs]

    source = (Path(__file__).resolve().parents[2] /
              "src/SuikodenRandomizer.Unified/ToranSurvey/ToranEncounterCatalog.cs").read_text(encoding="utf-8")
    actual_regular = dict(re.findall(r'\("([^"]+)", "([1-6 -]+)"\)', source))
    bosses = set(re.findall(r'^\s*"([^"]+)", //', source, re.MULTILINE))
    expected, distinct, regular, eligible, all_rows = {}, set(), 0, 0, 0
    for bank, (asset, row) in sorted(banks.items()):
        formations = resolve(asset, row["monster_party"])
        actors = resolve(asset, row["monster_data"])
        all_rows += len(formations)
        for party in formations:
            count = party["monster_kazu"]
            require(1 <= count <= 6, f"Unsupported enemy count in {party['id']}")
            codes = [code for code in party["monster_code"] if code]
            require(len(codes) == count, f"Unexpected native enemy positions in {party['id']}")
            for index in codes:
                require(1 <= index <= len(actors), f"Invalid native enemy index in {party['id']}")
                require(len(actors[index - 1]["noryoku"]) == 6, "Unexpected base stat layout")
        if bank in bosses:
            require(len(actors) == len(formations) == 1 and formations[0]["monster_kazu"] == 1 and
                    formations[0]["party_flg"] == -1073741824 and not any(formations[0]["data"]["function_index"]),
                    f"Boss {bank} has a scripted victory, phase or incompatible formation")
        shapes = ["".join(str(n) for n in sorted(Counter(c for c in p["monster_code"] if c).values()))
                  if p["party_flg"] == 100 and not any(p["data"]["function_index"]) else "-" for p in formations]
        regular += sum(p["party_flg"] == 100 for p in formations)
        eligible += sum(any(shape in candidates.split() for key, candidates in actual_regular.items()
                            if key != bank and not actors[0]["id"].startswith(key + "_monster_data_"))
                        for shape in shapes if shape != "-")
        identity = tuple(p["id"] for p in formations)
        if any(shape != "-" for shape in shapes) and identity not in distinct:
            expected[bank] = " ".join(shapes)
            distinct.add(identity)
    require(actual_regular == expected and bosses <= banks.keys() and len(bosses) == 5, "Combat roster differs")
    plan = (Path(__file__).resolve().parents[2] /
            "src/SuikodenRandomizer.Core/OpenWorld/OpenWorldDropPlan.cs").read_text(encoding="utf-8")
    items = set(map(int, re.findall(r'\d+', plan.split("int[] Items =", 1)[1].split("};", 1)[0])))
    chances = dict((int(rate), int(count)) for rate, count in re.findall(r'\((\d+), (\d+)\)',
                  plan.split("[] Chances =", 1)[1].split("};", 1)[0]))
    actors = [row for row in records.values() if "mochi_kin" in row]
    pairs = [(item, chance) for actor in actors for item, chance in zip(actor["item"][::2], actor["item"][1::2])]
    require(all(len(actor["item"]) == 6 for actor in actors) and
            all(bool(item) == bool(chance) for item, chance in pairs), "Unsupported enemy drop records")
    require(items == {item for item, chance in pairs if chance} and
            chances == Counter(chance for item, chance in pairs if item), "Enemy drop pool or chance weights differ")
    print(f"{all_rows} native formations, {eligible}/{regular} ordinary formations eligible, "
          f"{len(expected)} distinct donor banks, {len(bosses)} interchangeable bosses, "
          f"{len(items)} drop IDs and {sum(chances.values())} populated drop slots")


if __name__ == "__main__":
    main()
