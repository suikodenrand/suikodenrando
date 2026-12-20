"""Exercise the standalone release layout with disposable, inert fixtures."""
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile


HERE = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('package_launcher', HERE / 'package_launcher.py')
launcher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(launcher)
COMMIT = 'a' * 40
LICENSE = 'StarsOfDestiny Manual/Licenses/Stars-of-Destiny-MIT-LICENSE.txt'


class StandaloneChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        self.output = self.root / 'standalone'
        self.manual = self.root / 'mod-only.zip'
        (self.root / 'docs').mkdir()
        (self.root / 'docs' / f'release-{launcher.VERSION}.md').write_text('Fixture release')
        (self.root / 'LICENSE').write_bytes(b'project MIT license')
        self.publish = {name: name.encode() for name in launcher.NOTICES | launcher.BUNDLE_EXES}
        self.shared = launcher.installed_publish(self.publish)
        self.shared[LICENSE] = b'project MIT license'

    def write_manual(self, commit=COMMIT):
        with ZipFile(self.manual, 'w') as archive:
            for name, data in self.shared.items():
                archive.writestr(name, data)
            archive.writestr('StarsOfDestiny Manual/payload-manifest.json', json.dumps({
                'packageVersion': launcher.VERSION, 'launcherVersion': launcher.VERSION,
                'binarySourceCommits': {'launcher': commit},
            }))

    def package(self):
        with (patch.object(launcher, 'REPO', self.root),
              patch.object(launcher, 'default_guard', return_value='f' * 64),
              patch.object(launcher, 'check_source_commit') as check,
              patch.object(launcher, 'read_publish', return_value=self.publish)):
            result = launcher.package(self.root / 'launcher', None, self.output, COMMIT, manual_zip=self.manual)
            check.assert_called_once_with(COMMIT)
            return result

    def test_standalone_matches_mod_only_and_signing_contract(self):
        self.write_manual()
        result = self.package()
        self.assertEqual('Stars-of-Destiny-1.1.0-Launcher-Windows.zip', result['name'])
        path = self.output / result['name']
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        self.assertEqual(digest, result['sha256'])
        self.assertEqual(f'{digest}  {path.name}\n', (self.output / (path.name + '.sha256')).read_text())
        with ZipFile(path) as archive:
            names = {launcher.LAUNCHER_EXE, LICENSE, 'LAUNCHER - START HERE.txt', 'LAUNCHER-PROVENANCE.txt'}
            names.update('StarsOfDestiny Launcher/' + name for name in launcher.NOTICES)
            self.assertEqual(names, set(archive.namelist()))
            self.assertEqual(7, len(archive.namelist()))
            for name in names.intersection(self.shared):
                self.assertEqual(self.shared[name], archive.read(name))
            provenance = archive.read('LAUNCHER-PROVENANCE.txt').decode()
            self.assertIn(COMMIT, provenance)
            self.assertIn(hashlib.sha256(self.manual.read_bytes()).hexdigest(), provenance)
            self.assertIn('LAUNCHER-PROVENANCE.txt', archive.read('LAUNCHER - START HERE.txt').decode())
        with self.assertRaisesRegex(ValueError, 'fresh output'):
            self.package()

    def test_mixed_launcher_or_provenance_rejected_before_writing(self):
        self.write_manual('b' * 40)
        with self.assertRaisesRegex(ValueError, 'source commit'):
            self.package()
        self.shared[launcher.LAUNCHER_EXE] = b'wrong launcher'
        self.write_manual()
        with self.assertRaisesRegex(ValueError, 'differs from standalone'):
            self.package()
        self.assertFalse(self.output.exists())

    def test_dirty_or_wrong_source_rejected(self):
        def git(output):
            return subprocess.CompletedProcess([], 0, output)

        with patch.object(launcher.subprocess, 'run', return_value=git('b' * 40)):
            with self.assertRaisesRegex(ValueError, 'HEAD'):
                launcher.check_source_commit(COMMIT)
        with patch.object(launcher.subprocess, 'run', side_effect=[git(COMMIT), git(' M README.md')]):
            with self.assertRaisesRegex(ValueError, 'clean'):
                launcher.check_source_commit(COMMIT)
