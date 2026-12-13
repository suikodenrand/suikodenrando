"""Restore only reviewed data from the original mod. No code in the input runs."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
PINS = json.loads((ROOT / 'eng/inputs.json').read_bytes())
MANUAL = 'f3cbf77ccc965bdd0fb09184c81dd15fe0177504bc8da8bb350a34c84a574d7d'


def restore(path):
    pending = {}
    members = {row['member'] for row in PINS.values()}
    if path.is_dir():
        data = {name: (path / name).read_bytes() for name in members}
    else:
        if sha256(path.read_bytes()).hexdigest() != MANUAL:
            raise ValueError('Expected the original v1.0.1 mod-only Windows ZIP')
        with ZipFile(path) as z:
            data = {name: z.read(name) for name in members}
    for name, pin in PINS.items():
        dest = ROOT / name
        if not dest.resolve().is_relative_to(ROOT) or dest.resolve() != dest:
            raise ValueError('Unsafe destination ' + name)
        i = pin['offset']
        value = data[pin['member']][i:i + pin['size']]
        if name.endswith('/NativeSaveCodec.cs'):
            template = (ROOT/'eng/NativeSaveCodec.cs.in').read_bytes().replace(b'\r\n', b'\n')
            value = template.replace(b'__LOCAL_FORMAT_CONSTANT__', value.decode('utf-16le').encode())
        if sha256(value).hexdigest() != pin['sha256']:
            raise ValueError('Unexpected input bytes for ' + name)
        if dest.exists():
            if dest.read_bytes() != value:
                raise ValueError('Refusing to replace ' + name)
        else:
            pending[dest] = value
    for dest, value in pending.items():
        dest.parent.mkdir(parents=True, exist_ok=True)
        with dest.open('xb') as stream:
            stream.write(value)
    print(f'Checked {len(PINS)} resources, restored {len(pending)}.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path, help='Original mod-only ZIP or game folder with v1.0.1 installed')
    restore(parser.parse_args().source)
