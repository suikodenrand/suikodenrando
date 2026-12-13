"""Production table builders for the supported Windows game. No game or save writes."""
from hashlib import sha256
import json
from pathlib import Path
import struct

POSITIONS = Path(__file__).with_name('field_positions.json')
S2 = ('767d62e1d6c5928ae3e13393a2b63b91', '18bc1dbf46aa9bb4fb8d00a487a8eba6',
      'cfefe39679d4125608b046272f420d75432725e6a73df2fda874252bcd8826b0')
ENGLISH = ('700bf7ec8ded4a20613b92988e3f8142', '190e33d65abe8654eb9179796e996469',
           'dfcd2baaadabbd9d352eae756b522773c0f6806e1c916165099db630ac8419a2')


def read_asset(folder, descriptor):
    name, guid, digest = descriptor
    path = folder / (name + '.bundle')
    raw = path.read_bytes()
    if sha256(raw).hexdigest() != digest:
        raise ValueError('Unsupported game bundle ' + path.name)
    import UnityPy
    if UnityPy.__version__ != '1.25.4':
        raise ValueError('Use UnityPy 1.25.4')
    UnityPy.config.FALLBACK_UNITY_VERSION = '2022.3.28f1'
    env = UnityPy.load(raw)
    return env.container[guid].deref().parse_as_dict()


def encode(obj, *, pretty=False, crlf=False):
    options = dict(indent=2) if pretty else dict(separators=(',', ':'))
    text = json.dumps(obj, ensure_ascii=False, **options) + '\n'
    return (text.replace('\n', '\r\n') if crlf else text).encode()


def s1_tables(binary, metadata, positions, build):
    stats, equipment, ranges = [], [], []
    # In native initialization order. The protagonist's id is zero-initialized.
    for actor, hp, item, base, growth in positions['characters']:
        ident = binary[actor] if actor is not None else 0
        current, maximum = struct.unpack_from('<HH', binary, hp)
        if current != maximum or not maximum:
            raise ValueError('Invalid initial HP pair')
        stats.append(dict(id=ident, level=1, maxHp=maximum, stats=list(metadata[base:base + 6]),
                          growth=list(metadata[growth:growth + 7])))
        equipment.append(dict(id=ident, weaponId=binary[item]))
    for index, position in enumerate(positions['ranges'], start=1):
        code = binary[position]
        ranges.append(dict(id=index, range={1: 'S', 2: 'L', 3: 'M'}[code], nativeType=code))
    if len({row['id'] for row in stats}) != 78 or len(ranges) != 79:
        raise ValueError('Invalid S1 table size')
    stats.sort(key=lambda row: row['id'])
    equipment.sort(key=lambda row: row['id'])
    numeric = dict(schema=1, gameBuildSha256=build, statOrder=['STR', 'DEX', 'DEF', 'SPD', 'MAG', 'LUK'],
                   characters=stats, hpGrowth=struct.unpack_from('<48i', metadata, 8850304),
                   statGrowth=struct.unpack_from('<48i', metadata, 8865504),
                   magicThresholds=struct.unpack_from('<36i', metadata, 8851824))
    gear = dict(schema=1, gameBuildSha256=build, characters=equipment, weapons=ranges)
    return {'s1-donor-stats.json': encode(numeric), 's1-donor-weapons.json': encode(gear)}


def s2_tables(metadata, master, build):
    tables = master['all_data_table']
    stats, equipment = [], []
    for i, (fixed, mutable) in enumerate(zip(tables['c_kotei_dat'], tables['c_varia_dat'], strict=True)):
        stats.append(dict(Id=i, StartLevel=mutable['level'], MaxHp=mutable['max_hp'],
                          Stats=mutable['para'], Growth=fixed['seicyo_type']))
    for i, item in enumerate(master['arms_data']):
        code = tables['_serialized_ckd_info'][i]['data'][1] & 15
        equipment.append(dict(Id=i, WeaponClass=code, ArmsInfo=item['info'],
                              NameKeys=[item['name_1'], item['name_2'], item['name_3']],
                              RangeCode=(item['info'][0] >> 4) & 3))
    if len(stats) != 85 or len(equipment) != 84:
        raise ValueError('Invalid S2 table size')
    numeric = dict(Build=build, HpUp=struct.unpack_from('<48i', metadata, 8319328),
                   StatUp=struct.unpack_from('<49i', metadata, 8735416),
                   MpThresholds=[struct.unpack_from('<9h', metadata, p)
                                 for p in (8435488, 8698552, 8328736, 8340648)], Characters=stats)
    # Historical provenance field in the output schema. The intermediate export is unnecessary.
    gear = dict(Schema=1, Build=build,
                SourceJsonSha256='43cb75999aca77029d70e43b80ad02d7b421cf8f8b505c2a3b968f68827b399d',
                Characters=equipment)
    return {'S2DonorStats.json': encode(numeric, pretty=True), 'S2DonorWeapons.json': encode(gear)}


def split_title(label):
    if label.endswith(')'):
        depth = 0
        for i in range(len(label) - 1, -1, -1):
            if label[i] == ')':
                depth += 1
            elif label[i] == '(':
                depth -= 1
                if not depth and i and label[i - 1] == ' ':
                    return label[:i].rstrip(), label[i + 1:-1]
    return label, ''


def descriptions(binary, metadata, positions, english, catalog):
    texts = {row['id']: row['text'] for row in json.loads(english['m_Script'])['textList']}
    games = {row['Bank']: row['Game'] for row in catalog}
    start, _, base, _ = struct.unpack_from('<4I', metadata, 8)
    labels = {}
    for number, (literal, text_pos) in enumerate(positions['gallery'], start=1):
        length, offset = struct.unpack_from('<II', metadata, start + 8 * literal)
        bank = metadata[base + offset:base + offset + length].decode()
        text_id, = struct.unpack_from('<I', binary, text_pos)
        full = texts[text_id]
        title, usage = split_title(full)
        labels[bank] = dict(Game=games[bank], Bank=bank, Title=title, GalleryTitle=full, Usage=usage,
                            GalleryNumber=number, Evidence='Verified game Sound Gallery (English)')
    if len(labels) != 163:
        raise ValueError('Invalid gallery count')
    # Seven alternate banks from the project's original audio equivalence audit.
    for bank, other in [('SD_STR_AREAA_3', 'SD_STR_AREAA_2'), ('DANGION', 'DANGION_A'),
                        ('ENDING1', 'ENDING_ALL'), ('KANASHIMI2', 'KANASHIMI1'), ('NAIGI_A', 'NIGE1_B'),
                        ('NIGE3_A', 'XA_09'), ('RYOURI_D', 'RYOURI_D2')]:
        basis = labels[other]
        if games[bank] != basis['Game'] or bank in labels:
            raise ValueError('Invalid gallery alias')
        labels[bank] = dict(Game=games[bank], Bank=bank, Title=basis['Title'], GalleryTitle=basis['GalleryTitle'],
                            Usage='Alternate bank; same recording as ' + other, GalleryNumber=None,
                            Evidence='Exact original audio match to ' + other +
                            ' (Sound Gallery); scene and cue behavior can differ')
    return encode(sorted(labels.values(), key=lambda row: (row['Game'], row['Bank'])), pretty=True, crlf=True)


def generate(binary, metadata, data, catalog):
    """Caller verifies both native hashes before using version-specific field positions."""
    positions = json.loads(POSITIONS.read_bytes())
    build = sha256(binary).hexdigest()
    folder = data / 'StreamingAssets/aa/StandaloneWindows64'
    result = s1_tables(binary, metadata, positions, build)
    result.update(s2_tables(metadata, read_asset(folder, S2), build))
    result['MusicDescriptions.json'] = descriptions(binary, metadata, positions, read_asset(folder, ENGLISH), catalog)
    return result
