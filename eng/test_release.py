import unittest
from collections import Counter
from tempfile import TemporaryDirectory
from pathlib import Path
from restore_inputs import PINS, checked, native_inputs, catalog, loop_flag, soundtrack
from check_release import ROOT, check


class ReleaseChecks(unittest.TestCase):
    def test_source(self):
        check(lambda name: (ROOT / name).read_bytes(), 'v1.0.1')

    def test_mutations(self):
        for path, old in [
            ('src/SuikodenRandomizer.Unified/UnifiedPlugin.cs', '1.0.1'),
            ('src/StarsOfDestiny.Launcher/StarsOfDestiny.Launcher.csproj', '1.0.1'),
            ('src/StarsOfDestiny.DialogueEditor/StarsOfDestiny.DialogueEditor.csproj', '1.0.1'),
            ('packaging/release/build.py', 'PACKAGE_REVISION = None'),
            ('packaging/release/StarsOfDestiny.Full.nsi', '1.0.1.0'),
            ('packaging/release/Install.ps1', '1.0.1'),
            ('packaging/release/dependencies.json', '616ec7eb'),
            ('releases/1.0.1/SHA256SUMS.txt', 'f1a8cc16'),
            ('releases/1.0.1/build-provenance.json', '22772cb5'),
            ('BUILDING.md', 'launcher **1.0.1**'),
            ('docs/release-1.0.1.md', '1.0.1'),
            ('eng/inputs.json', '10arrows.png'),
            ('eng/field_positions.json', 'gallery'),
            ('eng/game_resources.py', '1.25.4'),
            ('tools/s1_open_world/flight_relief.py', 'MEDIANCUT'),
            ('releases/1.0.1/payloads.json', 'StarsOfDestiny.DialogueEditor.exe'),
        ]:
            with self.subTest(path=path):
                data = (ROOT/path).read_bytes()
                self.assertIn(old.encode(), data)
                def mutated(name):
                    return data.replace(old.encode(), b'9.9.9') if name == path else (ROOT/name).read_bytes()
                with self.assertRaises(ValueError):
                    check(mutated)

    def test_independent_inputs(self):
        self.assertEqual(Counter(item['origin'] for item in PINS.values()),
                         dict(project=3, annotations=1, relief=1, donor=4, gallery=1, metadata=1, banks=1, tracker=1))
        for item in PINS.values():
            self.assertEqual(set(item), {'origin', 'sha256'})
            with self.assertRaises(ValueError):
                checked(b'wrong data', item['sha256'], 'mutation')
        with TemporaryDirectory() as tmp:
            game = Path(tmp)
            (game / 'GameAssembly.dll').write_bytes(b'unsupported')
            with self.assertRaises(ValueError):
                native_inputs(game)
            with self.assertRaises(ValueError):
                catalog(game)
            bank = game / 'invalid.awb'
            self.assertIsNone(loop_flag(bank))
            bank.write_bytes(bytes(16))
            with self.assertRaises(ValueError):
                loop_flag(bank)

    def test_offline_game_resource_checks(self):
        from game_resources import ENGLISH, S2, read_asset, split_title
        self.assertEqual(split_title('A (B (C))'), ('A', 'B (C)'))
        self.assertEqual(split_title('No context'), ('No context', ''))
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            for spec in (ENGLISH, S2):
                (root / (spec[0] + '.bundle')).write_bytes(b'wrong bundle')
                with self.assertRaisesRegex(ValueError, 'Unsupported game bundle'):
                    read_asset(root, spec)
            (root / 'GameAssembly.dll').write_bytes(b'wrong build')
            with self.assertRaises(ValueError):
                native_inputs(root)

    def test_included_assets(self):
        for path in ('10arrows.png', 'item_fanfare.wav', 'stars-emblem.ico',
                     'MusicSoundtrack.annotations.json', 'LICENSE'):
            with self.subTest(path=path), self.assertRaises(ValueError):
                check(lambda name: b'changed' if name == 'assets/project/' + path else (ROOT/name).read_bytes())

    def test_soundtrack(self):
        import json
        bank = dict(Game='S1', Bank='example')
        label = dict(bank, Title='Test')
        item = dict(bank, EffectiveTitle={'gallery': ['S1', 'example', 'Title']})
        result = soundtrack([label], [bank], [item])
        self.assertIn(b'\r\n', result)
        self.assertEqual(json.loads(result)[0]['EffectiveTitle'], 'Test')
        for invalid in ([], [item, item], [dict(item, Title='override')],
                        [dict(item, EffectiveTitle={'gallery': ['S1', 'missing', 'Title']})]):
            with self.assertRaises(ValueError):
                soundtrack([label], [bank], invalid)

    def test_tag(self):
        with self.assertRaises(ValueError):
            check(lambda name: (ROOT/name).read_bytes(), 'v0.14.6')


if __name__ == '__main__':
    unittest.main()
