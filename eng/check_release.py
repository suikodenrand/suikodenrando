"""Offline v1.0.1 source gate. Artifact and archive checks are explicit."""
import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import sys
import subprocess
import tempfile
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from restore_inputs import ROOT, PINS, ANNOTATIONS

MEDIA = {'assets/project/' + Path(path).name: pin['sha256']
         for path, pin in PINS.items() if pin['origin'] == 'project'}
RECORD = 'releases/1.0.1/'
RELEASE = 'packaging/release/'
TAG = '5290703f6ddb9d6e492c3b77fa6d15f4f8ddf424'
BINARY = 'd93809ce672865152ca960cdf7387de328d2163d'
PACKAGE = '22772cb577a2a181b6f3308350fa23dd971c0c22'
GAME = 'e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a'
MANUAL = 'f3cbf77ccc965bdd0fb09184c81dd15fe0177504bc8da8bb350a34c84a574d7d'
DLLS = {'SuikodenRandomizer' + suffix + '.dll' for suffix in ('', '.Core', '.Suikoden2.Core', '.Shared')}
APPS = ('StarsOfDestiny.Launcher', 'StarsOfDestiny.DialogueEditor')


def require(ok, label):
    if not ok:
        raise ValueError(label)


def digest(data):
    return sha256(data).hexdigest()


def check(read, tag=None, *, exact=False):
    text = lambda path: read(path).decode('utf-8-sig').replace('\r\n', '\n')
    info = json.loads(read(RECORD + 'build-provenance.json'))
    v = info['version']
    require(RECORD == f'releases/{v}/' and (tag is None or tag == 'v' + v), 'release tag/version')
    require(info['binarySourceCommit'] == BINARY and info['packageSourceCommit'] == PACKAGE
            and info['publicationBaseCommit'] == '1b83ff071ab726fe745d7b2b344d577bca3ca5d1', 'historical provenance')
    expected = {f'Stars-of-Destiny-{v}-Setup.exe': (96666274, 'f1a8cc16c633d9f5c5a94692ef3e445763a394b9164e622aecaf0b7495f2af23'),
                f'Stars-of-Destiny-{v}-Mod-Only-Windows.zip': (101583876, MANUAL)}
    require(len(info['assets']) == 2 and {a['name']: (a['bytes'], a['sha256']) for a in info['assets']} == expected,
            'published names, sizes or hashes')
    require(sorted(text(RECORD + 'SHA256SUMS.txt').splitlines()) ==
            sorted(f'{h}  {name}' for name, (_, h) in expected.items()), 'published digest record')
    for name in (*APPS, 'StarsOfDestiny.Launcher.Core', 'SuikodenRandomizer.Unified'):
        doc = ET.fromstring(read(f'src/{name}/{name}.csproj'))
        require([e.text for e in doc.iter('Version')] == [v], name + ' version')
        for key, version in [('AssemblyVersion', v+'.0'), ('FileVersion', v+'.0'), ('InformationalVersion', v)]:
            require(all(x.text == version for x in doc.iter(key)), name + ' ' + key)
        if name in APPS:
            require(doc.findtext('.//PublishSingleFile') == 'true' and doc.findtext('.//AssemblyName') == name,
                    name + ' single-file identity')
    require(json.loads(read('global.json'))['sdk']['version'] == '10.0.403', 'SDK')
    require(json.loads(read(RELEASE+'licenses/manual/source-manifest.json'))['packageVersion'] == v, 'notice version')
    require(digest(text(RELEASE+'dependencies.json').encode()) ==
            '40213d96ef7d3e570f2b1312ccae968c575b7fbb20ae429a78723e2d1a0cd402', 'upstream pins')
    require(digest(text('eng/inputs.json').encode()) ==
            '35e65289787c667f9a2647d4779145032d5790ef4c4121e02370cb6f6b9692d9', 'resource inventory')
    require(digest(text('eng/field_positions.json').encode()) ==
            '55f8661f9c098f42d8eef24a8e84e2da98b0c54e54cb9ae0172f4b9b71106425', 'game field positions')
    require(digest(text('eng/game_resources.py').encode()) ==
            '1e7cc541f71ec2125467449f1040cff8e53a72f241cd114ae5f124c255c72132', 'game resource builder')
    require(digest(text('tools/s1_open_world/flight_relief.py').encode()) ==
            'a8ff7421be38b748eae8f783fde77899f97689541e1bf273b5fdd16aa6ec413a', 'survey renderer')
    for path, pin in MEDIA.items():
        require(digest(read(path)) == pin, 'project asset ' + path)
    require(digest(text('assets/project/MusicSoundtrack.annotations.json').encode()) == ANNOTATIONS,
            'soundtrack annotations')
    require(read('assets/project/LICENSE') == read('LICENSE'), 'project asset license')
    for path, strings in {
        'src/SuikodenRandomizer.Unified/UnifiedPlugin.cs': [f'const string Version = "{v}"'],
        'src/SuikodenRandomizer.Plugin/Runtime/BuildCompatibility.cs': [GAME],
        RELEASE+'build.py': [f"VERSION = '{v}'", f"LAUNCHER_VERSION = '{v}'", 'PACKAGE_REVISION = None',
                             'SETUP_REVISION = None', GAME, 'single-file-game-root', *DLLS],
        RELEASE+'package_launcher.py': [f'VERSION = "{v}"', f'SUPPORTED_HOST = "{v}"',
                                        f'"StarsOfDestiny.DialogueEditor": "{v}"'],
        RELEASE+'StarsOfDestiny.Full.nsi': [f'!define DISTRIBUTION_VERSION "{v}"', f'VIProductVersion "{v}.0"',
                                            f'"ProductVersion" "{v}"', f'"FileVersion" "{v}.0"'],
        RELEASE+'Install.ps1': [f"manifest.packageVersion -ne '{v}'"],
        'packaging/Build-Release.ps1': [f"'-p:Version={v}'", '10.0.403', '10.0.14', GAME, *DLLS, *APPS],
        'BUILDING.md': [f'# Building Stars of Destiny {v}', f'launcher **{v}**', f'dialogue editor **{v}**',
                        '10.0.14', '6.0.0-be.697+5362580', '1.5.2b', GAME],
        'CHANGELOG.md': ['## '+v+'\n'],
        RECORD+'SOURCE.md': [TAG, BINARY, PACKAGE, 'v'+v],
        RECORD+'RELEASE-NOTES.md': [BINARY, PACKAGE],
        'eng/restore_inputs.py': [GAME, 'abb6489ca1ef1728f9de74f64a64d9c109f5ddd5ba9046226ea964b15b62f964'],
        'tools/poptracker/build.py': ['VERSION = "1.4.1"'],
    }.items():
        for item in strings:
            require(item in text(path), f'{path} missing {item}')
    notes = text(f'docs/release-{v}.md').strip()
    require(notes.startswith('# Stars of Destiny HD Remaster '+v+'\n')
            and text(RECORD+'RELEASE-NOTES.md').startswith(notes), 'release notes')
    for mode in ('manual', 'setup'):
        doc = text(RELEASE+f'docs/{mode}/Build information.txt')
        require(all(x in doc for x in ('Combined randomizer '+v, 'Launcher '+v, '10.0.14', '1.5.2b', '697')), mode)
    inventory = json.loads(read(RECORD+'payloads.json'))
    require(len(inventory['setup-stage']) == 758 and len(inventory['manual-stage']) == 29, 'payload count')
    for stage, names in inventory.items():
        base = 'Game Files/' if stage == 'setup-stage' else ''
        required = {'StarsOfDestiny.Launcher.exe', 'StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe'}
        required.update('BepInEx/plugins/SuikodenRandomizer/' + dll for dll in DLLS)
        require(all(base + name in names for name in required), 'shipping inventory')
        require(not any('CtbEditor' in n or 'BattlePreview' in n for n in names), 'legacy components')
    # This is a release snapshot. Compare the full set of reviewed production inputs.
    for path, pin in json.loads(read(RECORD+'source-files.json')).items():
        data = read(path)
        if path not in MEDIA and not path.startswith((RELEASE+'licenses/', RELEASE+'defaults/')):
            data = data.replace(b'\r\n', b'\n')
        require(data and (not exact or digest(data) == pin), 'source missing or changed: ' + path)
    return v, expected


def built(folder, v, expected):
    sys.path.insert(0, str(ROOT/RELEASE))
    import build
    import package_launcher as launcher
    d = folder/'packages'
    receipt = json.loads((d/'build-verification.json').read_bytes())
    for row in (receipt, receipt['manual'], receipt['setup']):
        require(row['packageRevision'] is None and row['distributionVersion'] == v, 'revision')
    for name in expected:
        path = d/name
        row = receipt['manual'] if name.endswith('.zip') else receipt['setup']['installer']
        require(row['name'] == name and row['bytes'] == path.stat().st_size and build.sha(path) == row['sha256'], name)
        require((d/(name+'.sha256')).read_text().split() == [row['sha256'], name], 'output checksums')
    manual = d/'manual-stage'
    setup = d/'setup-stage'
    with ZipFile(next(d.glob('*.zip'))) as archive:
        names = {f.relative_to(manual).as_posix() for f in manual.rglob('*') if f.is_file()}
        require(len(archive.namelist()) == len(names) == 29 and set(archive.namelist()) == names, 'manual inventory')
        for name in names:
            require(archive.read(name) == (manual/name).read_bytes(), name)
    inventories = json.loads((ROOT/RECORD/'payloads.json').read_bytes())
    for stage, manifest, prefix in [(manual, 'StarsOfDestiny Manual/payload-manifest.json',''),
                                     (setup, 'payload-manifest.json','Game Files/')]:
        names = sorted(f.relative_to(stage).as_posix() for f in stage.rglob('*') if f.is_file())
        require(names == inventories[stage.name], 'unexpected shipping files in ' + stage.name)
        doc = json.loads((stage/manifest).read_bytes())
        require(doc['packageVersion'] == doc['distributionVersion'] == doc['launcherVersion'] == v
                and doc['packageRevision'] is None and doc['launcherLayout'] == 'single-file-game-root', manifest)
        require(doc['binarySourceCommits'] == receipt['binarySourceCommits'], 'binary provenance')
        require(doc['freshDefaults'] == build.FRESH_DEFAULTS, 'configuration defaults')
        payload = stage/prefix
        actual = {f.relative_to(payload).as_posix() for f in payload.rglob('*') if f.is_file()}
        require(not any('battle-preview' in n.lower() or 'S1BattlePreview' in n or 'CtbEditor' in n for n in actual),
                'unexpected battle preview')
        require({n for n in actual if n.startswith('BepInEx/plugins/')} ==
                {'BepInEx/plugins/SuikodenRandomizer/'+n for n in DLLS} | {'BepInEx/plugins/Suikoden_Fix.dll'}, 'plugins')
        require(('winhttp.dll' in actual) == bool(prefix) and ('BepInEx/core/BepInEx.Core.dll' in actual) == bool(prefix),
                'manual/setup separation')
        if prefix:
            require(len(actual) == len(doc['files']) == 755 and doc['gameAssemblySha256'] == GAME, 'setup inventory')
        else:
            require(doc['bepInExFilesIncluded'] is False and doc['supportedGameAssemblySha256'] == GAME, 'manual loader')
        for row in doc['files']:
            f = stage/row['path']
            require(f.resolve().is_relative_to(stage.resolve()) and f.stat().st_size == row['bytes']
                    and build.sha(f) == row['sha256'], str(f))
        for name in DLLS:
            dll = payload/'BepInEx/plugins/SuikodenRandomizer'/name
            require(dll.read_bytes() == (folder/'runtime'/name).read_bytes()
                    and build.pe_file_version(dll.read_bytes()) == v+'.0', name)
        for app in APPS:
            exe = app+'.exe'
            raw = (payload/('' if app == APPS[0] else 'StarsOfDestiny Launcher')/exe).read_bytes()
            require(raw == (folder/'launcher'/exe).read_bytes(), exe)
            bundle = launcher.read_bundle(raw, exe)
            require(set(launcher.check_application(bundle, app, v).values()) == {'10.0.14'}, app+' runtime')
            if stage == manual:
                with tempfile.TemporaryDirectory() as tmp:
                    for assembly in (app, 'StarsOfDestiny.Launcher.Core'):
                        (Path(tmp)/(assembly+'.dll')).write_bytes(bundle[assembly+'.dll'])
                    subprocess.run(['pwsh', '-NoProfile', '-File', str(ROOT/'eng/Check-Product.ps1'),
                                    tmp, v, '-Embedded'], check=True)
            if app == APPS[0]:
                tracker = ROOT/'artifacts/inputs/StarsOfDestiny-PopTracker.zip'
                require(tracker.read_bytes() in bytes(bundle[app+'.dll']), 'missing tracker')
    subprocess.run(['pwsh', '-NoProfile', '-File', str(ROOT/'eng/Check-Product.ps1'), str(folder), v], check=True)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--tag', default=os.environ.get('GITHUB_REF_NAME') if os.getenv('GITHUB_REF_TYPE') == 'tag' else None)
    cli.add_argument('--inputs', action='store_true')
    cli.add_argument('--built', type=Path)
    cli.add_argument('--originals', type=Path)
    cli.add_argument('--source-zip', type=Path)
    args = cli.parse_args()
    v, expected = check(lambda path: (ROOT/path).read_bytes(), args.tag, exact=bool(args.built or args.source_zip))
    if args.inputs or args.built:
        for path, pin in PINS.items():
            require(digest((ROOT/path).read_bytes()) == pin['sha256'], path)
    if args.originals:
        for name, (size, pin) in expected.items():
            f = args.originals/name
            require(f.stat().st_size == size and digest(f.read_bytes()) == pin, name)
    if args.built:
        built(args.built, v, expected)
    if args.source_zip:
        with ZipFile(args.source_zip) as z:
            require(len(set(z.namelist())) == len(z.namelist()), 'duplicate source entries')
            expected_paths = set(json.loads((ROOT/RECORD/'source-files.json').read_bytes())) | {RECORD+'source-files.json'}
            require({n for n in z.namelist() if not n.endswith('/')} == expected_paths, 'source archive inventory')
            for name in z.namelist():
                if name.endswith('/'):
                    continue
                path = (ROOT/name).resolve()
                require(path.is_relative_to(ROOT) and path.is_file(), 'unexpected source path ' + name)
                require(z.read(name).replace(b'\r\n', b'\n') == path.read_bytes().replace(b'\r\n', b'\n'),
                        'source mismatch ' + name)
                if name in MEDIA:
                    require(digest(z.read(name)) == MEDIA[name], 'unapproved media bytes ' + name)
                    continue
                require(not name.lower().endswith(('.dll', '.exe', '.pdb', '.zip', '.pem', '.log', '.dat',
                                                   '.wav', '.ico', '.bundle')),
                        'unexpected source asset ' + name)
            check(z.read, 'v'+v, exact=True)
            require(not set(PINS).intersection(z.namelist()), 'local inputs in source')
        print('Corresponding source archive verified locally. Remote publication is unverified.')
    else:
        print('Local source only. The original v1.0.1 tag lacks this implementation.')
    print('Release checks passed for', v)


if __name__ == '__main__':
    main()
