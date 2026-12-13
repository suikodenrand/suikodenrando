import unittest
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
            ('releases/1.0.1/payloads.json', 'StarsOfDestiny.DialogueEditor.exe'),
        ]:
            with self.subTest(path=path):
                data = (ROOT/path).read_bytes()
                self.assertIn(old.encode(), data)
                def mutated(name):
                    return data.replace(old.encode(), b'9.9.9') if name == path else (ROOT/name).read_bytes()
                with self.assertRaises(ValueError):
                    check(mutated)

    def test_tag(self):
        with self.assertRaises(ValueError):
            check(lambda name: (ROOT/name).read_bytes(), 'v0.14.6')


if __name__ == '__main__':
    unittest.main()
