"""Generate synthetic inputs solely for the public managed tests."""
import json
import re
from pathlib import Path

from restore_inputs import GAME, ROOT


def write(name, data):
    folder = ROOT / 'artifacts/public-checks'
    folder.mkdir(exist_ok=True, parents=True)
    (folder / name).write_text(json.dumps(data), encoding='utf-8')


def main():
    # Use the public roster, including Tir and two special slots.
    catalog = (ROOT / 'src/SuikodenRandomizer.Core/CombatCatalog.cs').read_text(encoding='utf-8')
    field = re.search(r'\bCombatIds\s*=\s*\{([\d,\s]+)\}', catalog)
    if not field:
        raise ValueError('Missing Suikoden I roster')
    actors = sorted([8, 108, 109] + [int(s) for s in field[1].split(',') if s.strip()])
    if len(actors) != 78 or len(set(actors)) != 78:
        raise ValueError('Check the public combat roster')
    # Preserve the two constants asserted by TirShuffleChecks. Give each
    # remaining test actor a different weapon, without reading any game tables.
    weapons = {8: 1, 59: 67}
    available = iter(sorted(set(range(1, 80)) - set(weapons.values())))
    write('first-weapons.json', dict(schema=1, gameBuildSha256=GAME, characters=[
        dict(id=actor, weaponId=weapons[actor] if actor in weapons else next(available))
        for actor in actors
    ]))
    write('first.json', dict(schema=1, gameBuildSha256=GAME, characters=[
        dict(id=actor, level=1, maxHp=42 + i % 13,
             stats=[6 + (i + 3 * j) % 9 for j in range(6)])
        for i, actor in enumerate(actors)
    ]))
    # HeroCampaignCheck exercises two HP deltas, -8 and +11, at level 1.
    hp = {1: 41, 29: 33, 48: 30}
    write('second.json', dict(Build=GAME, Characters=[
        dict(Id=i, StartLevel=1, MaxHp=hp.get(i, 40 + i % 15),
             Stats=[5 + (i * 3 + j) % 11 for j in range(7)])
        for i in range(85)
    ], MpThresholds=[[5 + 25 * rank + 10 * n for n in range(9)] for rank in range(4)]))


if __name__ == '__main__':
    main()
