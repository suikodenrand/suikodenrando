"""Package revisions keep distinct distribution files without changing the runtime version."""
import argparse
import importlib.util
import json
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch
from zipfile import ZipFile


HERE = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('revision_release_build', HERE / 'build.py')
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class DistributionRevisionChecks(unittest.TestCase):
    def test_animation_plugin_is_required_and_checked_before_staging(self):
        with tempfile.TemporaryDirectory() as folder:
            args = SimpleNamespace(runtime_dir=Path(folder), dotnet='dotnet', runtime_source_commit='a' * 40)
            with self.assertRaises(FileNotFoundError):
                release.read_animations(args)
            (args.runtime_dir / 'ShuffleAnimations.dll').write_bytes(b'fixture')
            with patch.object(release, 'pe_file_version', return_value='0.4.0.0'):
                with self.assertRaisesRegex(ValueError, '0.4.2'):
                    release.read_animations(args)
            with patch.object(release, 'pe_file_version', return_value='0.4.2.0'), patch.object(release.subprocess, 'run') as check:
                check.return_value = SimpleNamespace(returncode=1, stdout=b'', stderr=b'wrong atlas')
                with self.assertRaisesRegex(ValueError, 'wrong atlas'):
                    release.read_animations(args)
                check.return_value.returncode = 0
                self.assertEqual(release.read_animations(args), b'fixture')
                self.assertEqual(check.call_args.kwargs['input'], b'fixture')
                self.assertEqual(check.call_args.args[0][-1], args.runtime_source_commit)

    def test_both_packages_ship_one_animation_dll_and_cover_it_in_update_receipts(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            desktop = {'StarsOfDestiny.Launcher.exe': b'launcher',
                       'StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe': b'editor'}
            args = SimpleNamespace(runtime_dir=root, dependencies=root, launcher_files=desktop,
                                   animation_data=b'embedded atlas fixture')
            for dll in release.RUNTIME_NAMES:
                (root / dll).write_bytes(dll.encode())
            with ZipFile(root / release.FIX, 'w') as archive:
                archive.writestr('Suikoden_Fix.dll', b'fix')
            launcher = SimpleNamespace(installed_publish=lambda files: files)
            for setup in (True, False):
                for receipts in (True, False):
                    args.update_receipts = receipts
                    with self.subTest(setup=setup, receipts=receipts), patch.dict('sys.modules', {'package_launcher': launcher}), \
                            patch.object(release, 'FIX_DLL_HASH', release.digest(b'fix')):
                        stage = release.Stage(root / f'{setup}-{receipts}')
                        release.common(stage, args, setup=setup)
                        stage.verify()
                        base = stage.directory / 'Game Files' if setup else stage.directory
                        target = base / 'BepInEx/plugins/ShuffleAnimations.dll'
                        self.assertEqual(list(stage.directory.rglob('ShuffleAnimations.dll')), [target])
                        self.assertEqual(target.read_bytes(), args.animation_data)
                        self.assertFalse(list(stage.directory.rglob('LOCAL-RC.txt')))
                        kind = 'Setup' if setup else 'Manual'
                        path = base / f'StarsOfDestiny {kind}/update-install.json'
                        self.assertEqual(path.exists(), receipts)
                        if receipts:
                            receipt = json.loads(path.read_bytes())
                            self.assertEqual(receipt['package'], kind)
                            self.assertEqual(len(receipt['hashes']), 7)
                            self.assertEqual(receipt['hashes']['BepInEx/plugins/ShuffleAnimations.dll'], release.sha(target))

    def test_default_and_revised_names_are_distinct(self):
        base = SimpleNamespace(package_revision=None)
        revised = SimpleNamespace(package_revision='r2')
        for suffix in ('Setup.exe', 'Mod-Only-Windows.zip'):
            with self.subTest(suffix=suffix):
                self.assertEqual('Stars-of-Destiny-1.1.1-' + suffix, release.artifact_name(base, suffix))
                self.assertEqual('Stars-of-Destiny-1.1.1-r2-' + suffix, release.artifact_name(revised, suffix))
                self.assertNotEqual(release.artifact_name(base, suffix), release.artifact_name(revised, suffix))

    def test_revisions_reject_unsafe_or_ambiguous_values(self):
        for value in ('', 'r0', 'r02', 'R2', '2', '-r2', 'r2/other', '../r2', 'r2\\other', 'r2.exe', 'r2\n'):
            with self.subTest(value=value), self.assertRaises(argparse.ArgumentTypeError):
                release.package_revision(value)
        self.assertEqual('r2', release.package_revision('r2'))
        self.assertEqual('r123', release.package_revision('r123'))

    def test_declared_source_commits_are_full_and_normalized(self):
        with self.assertRaises(argparse.ArgumentTypeError):
            release.source_commit('c45431e')
        args = SimpleNamespace(package_revision='r2', runtime_source_commit='A' * 40,
                               launcher_source_commit='B' * 40)
        metadata = release.distribution_metadata(args)
        self.assertEqual({'runtime': 'a' * 40, 'launcher': 'b' * 40}, metadata['binarySourceCommits'])
        self.assertEqual('1.1.1-r2', metadata['distributionVersion'])

    def test_manual_archive_records_revision_and_keeps_runtime_version(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            args = SimpleNamespace(output=base / 'packages', package_revision='r2',
                runtime_source_commit='a' * 40, launcher_source_commit='b' * 40)
            args.output.mkdir()

            def fixture_common(stage, unused_args, *, setup):
                self.assertFalse(setup)
                stage.add('BepInEx/plugins/fixture.dll', b'Fixture only; never loaded')

            with patch.object(release, 'common', fixture_common):
                result = release.manual(args)
            self.assertEqual('Stars-of-Destiny-1.1.1-r2-Mod-Only-Windows.zip', result['name'])
            self.assertFalse((args.output / 'Stars-of-Destiny-1.1.1-Mod-Only-Windows.zip').exists())
            with ZipFile(args.output / result['name']) as archive:
                notes = (release.REPO / f'docs/release-{release.VERSION}.md').read_bytes()
                self.assertEqual(notes, archive.read('StarsOfDestiny Manual/Release notes.md'))
                manifest = json.loads(archive.read('StarsOfDestiny Manual/payload-manifest.json'))
                self.assertEqual(manifest['shuffleAnimations'], '0.4.2')
                self.assertIs(manifest['freshDefaults']['shuffleAnimations'], True)
                self.assertIn(b'Shuffle Animations 0.4.2', archive.read('StarsOfDestiny Manual/Build information.txt'))
                for guide in sorted((release.HERE / 'docs/manual').glob('*.txt')):
                    with self.subTest(guide=guide.name):
                        prefix = '' if guide.name in ('START HERE.txt', 'REQUIREMENTS.txt') else 'StarsOfDestiny Manual/'
                        self.assertEqual(guide.read_bytes(), archive.read(prefix + guide.name))
                verification = json.loads(archive.read('StarsOfDestiny Manual/Verification.json'))
                for document in (manifest, verification):
                    self.assertEqual('1.1.1', document['packageVersion'])
                    self.assertEqual('r2', document['packageRevision'])
                    self.assertEqual('1.1.1-r2', document['distributionVersion'])
                    self.assertEqual({'runtime': 'a' * 40, 'launcher': 'b' * 40}, document['binarySourceCommits'])
                self.assertEqual('1.1.1', manifest['launcherVersion'])
            sidecar = args.output / (result['name'] + '.sha256')
            self.assertEqual(result['sha256'] + '  ' + result['name'] + '\n', sidecar.read_text(encoding='ascii'))

    def test_setup_stage_records_revision_and_includes_build_information(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            with ZipFile(base / release.LOADER, 'w') as archive:
                archive.writestr('BepInEx/core/fixture.dll', b'Fixture only; never loaded')
            args = SimpleNamespace(output=base / 'packages', dependencies=base, package_revision='r2',
                runtime_source_commit='a' * 40, launcher_source_commit='b' * 40)
            args.output.mkdir()

            def fixture_common(stage, unused_args, *, setup):
                self.assertTrue(setup)
                stage.add('Game Files/BepInEx/plugins/fixture.dll', b'Fixture only; never loaded')

            with patch.object(release, 'common', fixture_common), patch.object(release, 'source_licenses', return_value={}), \
                    patch.object(release, 'compile_setup', return_value=None):
                result = release.setup(args)
            manifest = json.loads((Path(result['stage']) / 'payload-manifest.json').read_text(encoding='utf-8'))
            self.assertEqual(manifest['shuffleAnimations'], '0.4.2')
            self.assertIs(manifest['freshDefaults']['shuffleAnimations'], True)
            self.assertIn(b'Shuffle Animations 0.4.2', (Path(result['stage']) / 'Game Files/StarsOfDestiny Setup/Build information.txt').read_bytes())
            self.assertEqual('1.1.1', manifest['packageVersion'])
            self.assertEqual('r2', manifest['packageRevision'])
            self.assertEqual('1.1.1-r2', manifest['distributionVersion'])
            self.assertEqual('1.1.1', manifest['launcherVersion'])
            notes = (release.REPO / f'docs/release-{release.VERSION}.md').read_bytes()
            self.assertEqual(notes, (Path(result['stage']) / 'Game Files/StarsOfDestiny Setup/Release notes.md').read_bytes())
            staged_paths = {entry['path'] for entry in manifest['files']}
            for guide in sorted((release.HERE / 'docs/setup').glob('*.txt')):
                with self.subTest(guide=guide.name):
                    relative = 'Game Files/StarsOfDestiny Setup/' + guide.name
                    self.assertIn(relative, staged_paths)
                    self.assertEqual(guide.read_bytes(), (Path(result['stage']) / relative).read_bytes())


if __name__ == '__main__':
    unittest.main()
