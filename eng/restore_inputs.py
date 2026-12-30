"""Prepare the local build inputs from the supported game and included MIT assets."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
PINS = json.loads((ROOT / 'eng/inputs.json').read_bytes())
GAME = 'e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a'
METADATA = 'abb6489ca1ef1728f9de74f64a64d9c109f5ddd5ba9046226ea964b15b62f964'
DATA = 'Suikoden I and II HD Remaster_Data'


def checked(data, digest, label):
    if sha256(data).hexdigest() != digest:
        raise ValueError('Unexpected input bytes for ' + label)
    return data


def native_inputs(game):
    binary = checked((game / 'GameAssembly.dll').read_bytes(), GAME, 'GameAssembly.dll')
    metadata = game / DATA / 'il2cpp_data/Metadata/global-metadata.dat'
    raw = checked(metadata.read_bytes(), METADATA, metadata.name)
    return binary, raw


def codec(raw):
    template = (ROOT / 'eng/NativeSaveCodec.cs.in').read_bytes().replace(b'\r\n', b'\n')
    # Fixed save format field in this exact metadata revision. Never print its contents.
    return template.replace(b'__LOCAL_FORMAT_CONSTANT__', raw[433358:433390])


def loop_flag(path):
    """Read only the AFS2 index and first HCA header. No music is decoded."""
    if not path.exists():
        return None
    with path.open('rb') as stream:
        head = stream.read(16)
        count, alignment = struct.unpack_from('<IH', head, 8)
        width, id_width = head[5:7]
        if (head[:4] != b'AFS2' or width not in (1, 2, 4, 8) or id_width not in (1, 2, 4, 8)
                or not 0 < count <= 4096 or not alignment):
            raise ValueError('Unsupported bank index ' + path.name)
        ids = [int.from_bytes(stream.read(id_width), 'little') for _ in range(count)]
        stream.seek(width * ids.index(0), 1)
        start = int.from_bytes(stream.read(width), 'little')
        end = int.from_bytes(stream.read(width), 'little')
        start += -start % alignment
        if not 0 < start < end <= path.stat().st_size:
            raise ValueError('Invalid bank bounds ' + path.name)
        stream.seek(start)
        header = stream.read(8)
        size = int.from_bytes(header[6:8], 'big')
        if (bytes(b & 127 for b in header[:4]) != b'HCA\0'
                or not 8 <= size <= min(4096, end - start)):
            raise ValueError('Unsupported HCA header ' + path.name)
        header += stream.read(size - 8)
    lengths = {b'fmt\0': 16, b'comp': 16, b'dec\0': 12, b'vbr\0': 8, b'ath\0': 6,
               b'loop': 16, b'ciph': 6, b'rva\0': 8}
    cursor = 8
    chunks = []
    while cursor + 4 <= size - 2:
        tag = bytes(b & 127 for b in header[cursor:cursor + 4])
        if tag == b'pad\0':
            break
        length = 5 + header[cursor + 4] if tag == b'comm' else lengths.get(tag)
        if not length or cursor + length > size - 2:
            raise ValueError('Unsupported HCA chunk ' + path.name)
        chunks.append(tag)
        cursor += length
    if b'fmt\0' not in chunks:
        raise ValueError('Missing format ' + path.name)
    return b'loop' in chunks


def catalog(game):
    records = []
    for number in ('1', '2'):
        folder = game / DATA / 'StreamingAssets/Sound' / ('BGM' + number)
        for acb in sorted(folder.glob('*.acb')):
            # All 256 production banks use cue 0. Exactly one has a different cue name.
            cue = 'YORU_HD' if acb.stem == 'XA_23_HD' else acb.stem
            if cue.encode() + b'\0' not in acb.read_bytes():
                raise ValueError('Unexpected cue in ' + acb.name)
            records.append(dict(Game='S' + number, Bank=acb.stem, CueName=cue,
                                CueId=0, OriginalLoop=loop_flag(acb.with_suffix('.awb'))))
    if len(records) != 256:
        raise ValueError('Expected 256 game music banks')
    return (json.dumps(records, indent=2) + '\n').encode()


def tracker(resources):
    import PIL
    if sys.version_info[:3] != (3, 13, 7) or PIL.__version__ != '11.0.0':
        raise ValueError('Use CPython 3.13.7 and Pillow 11.0.0 to build the PopTracker pack')
    # Build in a new root with no previous tracker or image cache.
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        files = ['tools/poptracker/' + name for name in ('build.py', 'icons.py', 'world_map.py', 'init.lua')]
        files += ['src/SuikodenRandomizer.Core/' + name for name in
                  ('CombatCatalog.cs', 'Discovery/OpenWorldPayoutChest.cs')]
        files += ['src/SuikodenRandomizer.Unified/ToranSurvey/' + name for name in
                  ('SealSoulEater.cs', 'Spoilers/SpoilerCatalog.Data.cs', 'ToranEncounterPlan.cs',
                   'ToranFlightRoutes.cs', 'ToranFlightRelief.dat')]
        for name in files:
            dest = root / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(resources[name] if name in resources else (ROOT / name).read_bytes())
        subprocess.run([sys.executable, '-B', 'tools/poptracker/build.py', '--out', 'pack.zip'],
                       cwd=root, check=True)
        return (root / 'pack.zip').read_bytes()


PROJECT = ROOT / 'assets/project'
ANNOTATIONS = 'f5ab8a6ad6013029178b62df709b156add65a230312b2a32719e16d449ed0780'


def soundtrack(gallery, catalog, annotations):
    labels = {(row['Game'], row['Bank']): row for row in gallery}
    expected = {(row['Game'], row['Bank']) for row in catalog}
    if len(annotations) != len(expected) or {(r['Game'], r['Bank']) for r in annotations} != expected:
        raise ValueError('Unexpected soundtrack bank inventory')
    rows = []
    for item in annotations:
        key = item['Game'], item['Bank']
        row = dict(labels.get(key, dict(Game=key[0], Bank=key[1], Title='', GalleryTitle='',
                                       Usage='', GalleryNumber=None, Evidence='')))
        for field, value in item.items():
            if field in ('Game', 'Bank'):
                continue
            if field in row:
                raise ValueError('Annotation overrides gallery field ' + field)
            if isinstance(value, dict):
                game, bank, column = value['gallery']
                if (game, bank) not in labels or column not in ('Title', 'GalleryTitle', 'Usage'):
                    raise ValueError('Unknown gallery reference')
                value = labels[game, bank][column]
            row[field] = value
        rows.append(row)
    return (json.dumps(rows, ensure_ascii=False, indent=2) + '\n').replace('\n', '\r\n').encode()


def restore(game):
    data = (PROJECT / 'MusicSoundtrack.annotations.json').read_bytes().replace(b'\r\n', b'\n')
    annotations = json.loads(checked(data, ANNOTATIONS, 'soundtrack annotations'))
    values = {}
    for name, pin in PINS.items():
        if pin['origin'] == 'project':
            value = (PROJECT / Path(name).name).read_bytes()
            values[name] = checked(value, pin['sha256'], name)
    from game_resources import generate

    binary, metadata = native_inputs(game)
    music = catalog(game)
    generated = generate(binary, metadata, game / DATA, json.loads(music))
    generated['MusicSoundtrack.json'] = soundtrack(
        json.loads(generated['MusicDescriptions.json']), json.loads(music), annotations)
    generated['NativeSaveCodec.cs'] = codec(metadata)
    generated['MusicCatalog.json'] = music
    for name, pin in PINS.items():
        if pin['origin'] in ('donor', 'gallery', 'banks', 'metadata', 'annotations'):
            values[name] = checked(generated.pop(Path(name).name), pin['sha256'], name)
    if generated:
        raise ValueError('Unexpected generated resources')
    sys.path.insert(0, str(ROOT / 'tools/s1_open_world'))
    import flight_relief
    name, = [path for path, pin in PINS.items() if pin['origin'] == 'relief']
    values[name] = checked(flight_relief.generate(), PINS[name]['sha256'], name)
    name, = [path for path, pin in PINS.items() if pin['origin'] == 'tracker']
    values[name] = checked(tracker(values), PINS[name]['sha256'], name)
    if values.keys() != PINS.keys():
        raise ValueError('Unexpected input inventory')
    pending = {}
    for name, value in values.items():
        dest = ROOT / name
        if not dest.resolve().is_relative_to(ROOT) or dest.resolve() != dest:
            raise ValueError('Unsafe destination ' + name)
        if dest.exists():
            if dest.read_bytes() != value:
                raise ValueError('Refusing to replace ' + name)
        else:
            pending[dest] = value
    for dest, value in pending.items():
        dest.parent.mkdir(parents=True, exist_ok=True)
        with dest.open('xb') as stream:
            stream.write(value)
    print(f'Checked {len(values)} inputs, prepared {len(pending)}.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game', type=Path, required=True, help='Supported game root, read only')
    restore(parser.parse_args().game)
