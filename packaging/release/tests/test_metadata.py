"""Check distributed metadata/defaults without building or installing a package."""
import configparser
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import struct
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET


HERE = Path(__file__).resolve().parents[1]
REPO = HERE.parents[1]
spec = importlib.util.spec_from_file_location('release_build', HERE / 'build.py')
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)
launcher_spec = importlib.util.spec_from_file_location('package_launcher', HERE / 'package_launcher.py')
launcher = importlib.util.module_from_spec(launcher_spec)
launcher_spec.loader.exec_module(launcher)


class DesktopPublishChecks(unittest.TestCase):
    def setUp(self):
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        self.folder = Path(root.name)
        for name in launcher.NOTICES | launcher.REQUIRED_DLLS | launcher.EXES:
            (self.folder / name).write_bytes(b'fixture')
        for app, version in launcher.APPS.items():
            project = ET.parse(REPO / 'src' / app / (app + '.csproj'))
            self.assertEqual(version, project.findtext('./PropertyGroup/Version'))
            key = app + '/' + version
            target = '.NETCoreApp,Version=v10.0/win-x64'
            (self.folder / (app + '.deps.json')).write_text(json.dumps({
                'runtimeTarget': {'name': target},
                'libraries': {key: {'type': 'project'}},
                'targets': {target: {key: {'runtime': {app + '.dll': {}}}}}
            }))
            (self.folder / (app + '.runtimeconfig.json')).write_text(json.dumps({'runtimeOptions': {
                'tfm': 'net10.0', 'includedFrameworks': [
                    {'name': name, 'version': '10.0.14'}
                    for name in ('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')]
            }}))

    def publish(self):
        with patch.object(launcher, 'pe_machine', return_value=0x8664), patch.object(launcher.subprocess, 'run') as pair:
            pair.return_value.returncode = 0
            return launcher.read_legacy_publish(self.folder, 'a' * 64, 'dotnet')

    def test_editor_is_mandatory_and_personal_dialogue_is_excluded(self):
        editor = 'StarsOfDestiny.DialogueEditor.exe'
        self.assertIn(editor, self.publish())
        (self.folder / 'Dialogue.json').write_bytes(b'private')
        with self.assertRaisesRegex(ValueError, 'Unexpected publish file'):
            self.publish()
        (self.folder / 'Dialogue.json').unlink()
        (self.folder / editor).unlink()
        with self.assertRaisesRegex(ValueError, 'StarsOfDestiny.DialogueEditor.exe'):
            self.publish()

    def test_editor_must_share_launcher_runtime(self):
        config = self.folder / 'StarsOfDestiny.DialogueEditor.runtimeconfig.json'
        config.write_text(config.read_text().replace('10.0.14', '10.0.13'))
        with self.assertRaisesRegex(ValueError, 'same .NET runtime versions'):
            self.publish()

    def test_editor_manifest_cannot_omit_the_editor(self):
        deps = self.folder / 'StarsOfDestiny.DialogueEditor.deps.json'
        deps.write_text(deps.read_text().replace('StarsOfDestiny.DialogueEditor.dll', 'Other.dll'))
        with self.assertRaisesRegex(ValueError, re.escape('StarsOfDestiny.DialogueEditor/' + release.LAUNCHER_VERSION)):
            self.publish()


class SingleFilePublishChecks(unittest.TestCase):
    def test_bundle_validation_and_installed_layout(self):
        with tempfile.TemporaryDirectory() as scratch:
            folder = Path(scratch)
            for app, version in launcher.APPS.items():
                (folder / (app + '.exe')).write_bytes(self.bundle(app, version))
            for name in launcher.NOTICES:
                (folder / name).write_bytes(b'notice')
            with patch.object(launcher, 'check_atb_pair') as pair:
                files = launcher.read_publish(folder, 'a' * 64, 'dotnet')
                self.assertEqual(pair.call_args.args[0], b'fixture')
                self.assertEqual(
                    {launcher.LAUNCHER_EXE, launcher.ROOT + 'StarsOfDestiny.DialogueEditor.exe'}
                    | {launcher.ROOT + name for name in launcher.NOTICES},
                    launcher.installed_publish(files).keys())
                (folder / 'coreclr.dll').write_bytes(b'loose runtime')
                with self.assertRaisesRegex(ValueError, 'Unexpected publish file'):
                    launcher.read_publish(folder, 'a' * 64, 'dotnet')
                (folder / 'coreclr.dll').unlink()
                editor = folder / 'StarsOfDestiny.DialogueEditor.exe'
                editor.write_bytes(self.bundle(editor.stem, launcher.APPS[editor.stem], omit_satellite=True))
                with self.assertRaisesRegex(ValueError, 'dependency-declared runtime assets'):
                    launcher.read_publish(folder, 'a' * 64, 'dotnet')
                editor.write_bytes(editor.read_bytes()[:1024])
                with self.assertRaisesRegex(ValueError, 'Expected a .NET single-file bundle'):
                    launcher.read_publish(folder, 'a' * 64, 'dotnet')

    @staticmethod
    def bundle(app, version, omit_satellite=False):
        key = app + '/' + version
        target = '.NETCoreApp,Version=v10.0/win-x64'
        satellite = 'fr/System.Windows.Forms.resources.dll'
        assets = {name: b'fixture' for name in launcher.MANAGED_DLLS | {app + '.dll'}}
        if not omit_satellite:
            assets[satellite] = b'French resources'
        assets[app + '.deps.json'] = json.dumps({
            'runtimeTarget': {'name': target},
            'libraries': {key: {'type': 'project'}},
            'targets': {target: {key: {'runtime': {app + '.dll': {}}, 'resources': {satellite: {}}}}},
        }).encode()
        assets[app + '.runtimeconfig.json'] = json.dumps({'runtimeOptions': {
            'tfm': 'net10.0', 'includedFrameworks': [
                {'name': name, 'version': '10.0.14'}
                for name in ('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')],
        }}).encode()
        image = bytearray(1024)
        image[:2] = b'MZ'
        struct.pack_into('<I', image, 0x3C, 128)
        struct.pack_into('<4sH', image, 128, b'PE\0\0', 0x8664)
        image[264:296] = launcher.BUNDLE_SIGNATURE
        entries = bytearray()
        for name, data in assets.items():
            entries.extend(struct.pack('<QQQBB', len(image), len(data), 0, 1, len(name)))
            entries.extend(name.encode())
            image.extend(data)
        struct.pack_into('<Q', image, 256, len(image))
        image.extend(struct.pack('<III', 6, 0, len(assets)))
        image.extend(b'\x07fixture' + bytes(40) + entries)
        return image


class PackageMetadataChecks(unittest.TestCase):
    def test_runtime_and_setup_versions_agree(self):
        project = ET.parse(REPO / 'src/SuikodenRandomizer.Unified/SuikodenRandomizer.Unified.csproj')
        self.assertEqual(release.VERSION, project.findtext('./PropertyGroup/Version'))
        plugin = (REPO / 'src/SuikodenRandomizer.Unified/UnifiedPlugin.cs').read_text(encoding='utf-8')
        self.assertEqual(release.VERSION, re.search(r'const string Version = "([^"]+)"', plugin).group(1))
        installer = (HERE / 'Install.ps1').read_text(encoding='utf-8')
        self.assertIn(f"$manifest.packageVersion -ne '{release.VERSION}'", installer)
        nsis = (HERE / 'StarsOfDestiny.Full.nsi').read_text(encoding='utf-8')
        self.assertIn(f'VIProductVersion "{release.VERSION}.0"', nsis)
        self.assertIn(f'"ProductVersion" "{release.VERSION}"', nsis)
        orchestrator = (REPO / 'packaging/Build-Release.ps1').read_text(encoding='utf-8')
        self.assertIn(f"'-p:Version={release.VERSION}'", orchestrator)

    def test_release_docs_match_the_build_and_installer(self):
        version = release.VERSION
        self.assertEqual({version}, set(launcher.APPS.values()))
        nsis = (HERE / 'StarsOfDestiny.Full.nsi').read_text(encoding='utf-8')
        self.assertIn(f'"FileVersion" "{version}.0"', nsis)
        self.assertIn(f'!define DISTRIBUTION_VERSION "{version}"', nsis)
        builder = (HERE.parent / 'Build-Release.ps1').read_text(encoding='utf-8')
        self.assertIn(f"version='{version}'", builder)
        for guide in sorted((HERE / 'docs').glob('*/*.txt')):
            with self.subTest(guide=guide.relative_to(HERE)):
                self.assertIn(version, guide.read_text(encoding='utf-8').splitlines()[0])

    def test_launcher_version_agrees_with_package(self):
        project = ET.parse(REPO / 'src/StarsOfDestiny.Launcher/StarsOfDestiny.Launcher.csproj')
        self.assertEqual(release.LAUNCHER_VERSION, project.findtext('./PropertyGroup/Version'))

    def test_new_inventory_defaults_and_independent_weapon_policies(self):
        for game, name, weapon in [
            ('s1', 'agilen.suikoden.recruitment_randomizer.cfg', 'TirVariance'),
            ('s2', 'agilen.suikoden2.recruitment_randomizer.cfg', 'RiouVariance'),
        ]:
            with self.subTest(game=game):
                cfg = configparser.ConfigParser(interpolation=None)
                cfg.read(HERE / 'defaults' / name, encoding='utf-8')
                self.assertEqual('MatchRole', cfg['Shuffle']['JoiningEquipment'])
                self.assertEqual(weapon, cfg['Shuffle']['JoiningWeaponLevel'])
                self.assertEqual(cfg['Shuffle']['JoiningEquipment'], release.FRESH_DEFAULTS[f'{game}JoiningEquipment'])
                self.assertEqual(cfg['Shuffle']['JoiningWeaponLevel'], release.FRESH_DEFAULTS[f'{game}JoiningWeaponLevel'])
                self.assertEqual('Shuffle', cfg['Shuffle']['Mode'])

    def test_release_omits_battle_preview_and_editor(self):
        setup = (HERE / 'StarsOfDestiny.Full.nsi').read_text(encoding='utf-8')
        self.assertNotRegex(setup, r'(?i)SEC_ATB|IncludeAtb|/ATB=|CTB tuning|Battle preview')
        project = (REPO / 'src/StarsOfDestiny.Launcher/StarsOfDestiny.Launcher.csproj').read_text(encoding='utf-8')
        self.assertNotRegex(project, r'CtbEditor|CtbTuning')
        self.assertIn('starsofdestiny.ctbeditor.dll', launcher.FORBIDDEN_DLLS)
        self.assertIn('suikodenrandomizer.s1battlepreview.dll', launcher.FORBIDDEN_DLLS)

    def test_experimental_components_stay_disabled_by_default(self):
        atb = configparser.ConfigParser(interpolation=None)
        atb.read(HERE / 'defaults/agilen.suikoden1.battle-preview.cfg', encoding='utf-8')
        self.assertFalse(atb.getboolean('Preview', 'Enabled'))
        self.assertFalse(atb.getboolean('CTB', 'Enabled'))
        self.assertFalse(release.FRESH_DEFAULTS['s1Ctb'])
        self.assertFalse(release.FRESH_DEFAULTS['s1Atb'])
        self.assertFalse(release.FRESH_DEFAULTS['s1AtbInstalled'])
        s1 = configparser.ConfigParser(interpolation=None)
        s1.read(HERE / 'defaults/agilen.suikoden.recruitment_randomizer.cfg', encoding='utf-8')
        for key in ('WarehouseMenu', 'SharedBattleItems', 'OptimizeEquipment', 'MatchViktorStarterLevels'):
            self.assertTrue(s1.getboolean('QualityOfLife', key))
            self.assertTrue(release.FRESH_DEFAULTS['s1' + key])
        self.assertEqual('PartyAndWarehouse', s1['Inventory']['OptimizeSources'])
        self.assertFalse(s1.getboolean('Treasure', 'Enabled'))
        self.assertFalse(s1.getboolean('Treasure', 'ShuffleChests'))
        self.assertFalse(release.FRESH_DEFAULTS['s1Treasure'])

    def test_manual_notice_manifest_matches_exact_distributed_bytes(self):
        base = HERE / 'licenses/manual'
        manifest = json.loads((base / 'source-manifest.json').read_text(encoding='utf-8'))
        self.assertEqual(release.VERSION, manifest['packageVersion'])
        self.assertEqual({p.name for p in base.iterdir() if p.name != 'source-manifest.json'},
                         {entry['file'] for entry in manifest['files']})
        self.assertEqual({launcher.ROOT + name for name in launcher.NOTICES},
                         set(manifest['launcherRuntimeNotices']))
        for entry in manifest['files']:
            with self.subTest(file=entry['file']):
                content = (base / entry['file']).read_bytes()
                self.assertEqual(entry['sha256'], hashlib.sha256(content).hexdigest())
                self.assertEqual(entry['bytes'], len(content))

    def test_player_guides_explain_inventory_scope_and_legacy_saves(self):
        for kind in ('setup', 'manual'):
            with self.subTest(package=kind):
                path = HERE / 'docs' / kind / 'Features and defaults.txt'
                text = ' '.join(path.read_text(encoding='utf-8').split())
                self.assertIn(f'STARS OF DESTINY {release.VERSION}', text)
                self.assertIn("Original role's starting inventory (default)", text)
                self.assertIn("Replacement's starting inventory", text)
                self.assertIn('Medicine', text)
                self.assertIn('comparable gear they can wear', text)
                self.assertIn("Older saves from before this option keep using the replacement's items", text)
                self.assertIn('the first time a fighter joins', text)
                self.assertIn("Used items don't come back", text)

    def test_player_guides_cover_rune_slots_and_weapon_settings(self):
        for kind in ('setup', 'manual'):
            with self.subTest(package=kind):
                path = HERE / 'docs' / kind / 'Features and defaults.txt'
                text = ' '.join(path.read_text(encoding='utf-8').split())
                self.assertIn("protagonist's extra slot", text)
                self.assertIn('Water Rune alongside Soul Eater', text)
                self.assertIn('wait until Riou has Bright Shield', text)
                self.assertIn('Randomization > Starting weapon levels', text)
                self.assertIn('Characters > Joining weapon level', text)
                self.assertIn('level from 1 to 16', text)
                self.assertNotRegex(text, r'(?i)not included.{0,220}extra rune slots')

    def test_maintainer_guide_keeps_playtest_limits(self):
        text = ' '.join((HERE / 'README.md').read_text(encoding='utf-8').split())
        self.assertIn('Meg replacing Viktor at first join', text)
        self.assertIn('reload was not observed', text)
        self.assertIn('Managed tests cover saved-policy persistence', text)


if __name__ == '__main__':
    unittest.main()
