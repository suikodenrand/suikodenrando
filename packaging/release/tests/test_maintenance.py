"""Exercise the Windows setup engine's repair and removal against a small verified payload."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


HERE = Path(__file__).resolve().parents[1]
POWERSHELL = shutil.which('powershell.exe')
CECIL = os.environ.get('STARS_TEST_CECIL')
EXE = 'Suikoden I and II HD Remaster.exe'
PLUGIN = 'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.dll'
ANIMATIONS = 'BepInEx/plugins/ShuffleAnimations.dll'
BATTLE = 'BepInEx/plugins/SuikodenRandomizer.S1BattlePreview.dll'
PARKED_BATTLE = 'BepInEx/SuikodenRandomizer.S1BattlePreview.dll'
GAME_CONFIG = 'BepInEx/config/agilen.starsofdestiny.cfg'
LOADER_CONFIG = 'BepInEx/config/BepInEx.cfg'
BINDING = 'BepInEx/config/SuikodenRandomizer/avatar-shuffle/game.json'
PREFERENCES = 'StarsOfDestiny Launcher/launcher-preferences.json'
EDITOR = 'StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe'
LAUNCHER = 'StarsOfDestiny.Launcher.exe'
OLD_LAUNCHER = 'StarsOfDestiny Launcher/' + LAUNCHER
DIALOGUE = 'StarsOfDestiny/Suikoden I/Open World/Dialogue.json'


def write(root, name, data):
    path = root / name
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


def snapshot(root):
    return {p.relative_to(root).as_posix():p.read_bytes() for p in root.rglob('*') if p.is_file()}


@unittest.skipUnless(POWERSHELL, 'Windows PowerShell required for the shipped installer')
class SetupMaintenanceTests(unittest.TestCase):
    def setUp(self):
        parent = Path(tempfile.gettempdir()).resolve(strict=True)
        scratch = tempfile.TemporaryDirectory(dir=parent)
        root = Path(scratch.name).resolve(strict=True)
        self.assertEqual(root.parent,parent)
        self.addCleanup(scratch.cleanup)
        self.game = root/'Game [fixture]'
        self.stage = root/'Setup'
        self.stage.mkdir()
        write(self.game, EXE, b'game marker')
        write(self.game, 'GameAssembly.dll', b'game build')
        write(self.game, 'Save/Data1', b'native data')
        write(self.game, 'SuikodenFix/Save/Data1.json', b'save mirror')
        write(self.game, DIALOGUE, b'custom dialogue')
        self.protected = snapshot(self.game)
        self.files = {name: b'placeholder' for name in (
            'winhttp.dll','.doorstop_version','doorstop_config.ini','changelog.txt','dotnet/coreclr.dll',
            'BepInEx/core/BepInEx.Unity.IL2CPP.dll','BepInEx/core/BepInEx.Core.dll',
            PLUGIN,ANIMATIONS,EDITOR,'BepInEx/plugins/Suikoden_Fix.dll',LAUNCHER,
            *[f'StarsOfDestiny Launcher/{name}' for name in ('dotnet10-Core-LICENSE.txt',
              'dotnet10-Core-THIRD-PARTY-NOTICES.txt','dotnet10-WindowsDesktop-LICENSE.txt')],
            'StarsOfDestiny Setup/Install.ps1','StarsOfDestiny Setup/Restore.ps1','StarsOfDestiny Setup/Restore.cmd',
            *[f'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.{name}.dll'
              for name in ('Core','Suikoden2.Core','Shared')],
            *[f'BepInEx/config/{p.name}' for p in (HERE/'defaults').glob('*.cfg') if not p.name.endswith('battle-preview.cfg')])}
        self.files['doorstop_config.ini'] = (b'[General]\nenabled = true\n'
            b'target_assembly = BepInEx\\core\\BepInEx.Unity.IL2CPP.dll\n'
            b'[Il2Cpp]\ncoreclr_path = dotnet\\coreclr.dll\ncorlib_dir = dotnet\n')
        records = []
        for name,data in self.files.items():
            path = f'Game Files/{name}'
            write(self.stage,path,data)
            records.append({'path':path,'sha256':hashlib.sha256(data).hexdigest()})
        (self.stage/'payload-manifest.json').write_text(json.dumps({
            'schema':'stars-full-package-v1','packageVersion':'1.1.0',
            'gameAssemblySha256':hashlib.sha256(b'game build').hexdigest(),'files':records}), encoding='utf-8')
        for name in ('Install.ps1', 'Maintenance.ps1'):
            shutil.copyfile(HERE/name,self.stage/name)
        self.run_setup('Install')

    def run_setup(self, mode, *flags, expect=0):
        result = subprocess.run([POWERSHELL,'-NoProfile','-ExecutionPolicy','Bypass','-File',
            str(self.stage/'Install.ps1'),'-GamePath',str(self.game),'-NonInteractive','-Mode',mode,*flags],
            capture_output=True,text=True,timeout=60)
        self.assertEqual(result.returncode,expect,result.stdout+result.stderr)
        return result.stdout

    def set_user_data(self):
        for name in (GAME_CONFIG,LOADER_CONFIG,BINDING,PREFERENCES):
            write(self.game,name,b'user data')
        write(self.game,'BepInEx/interop/GSD1.dll',b'generated file')
        write(self.game,'BepInEx/LogOutput.log',b'log file')

    @unittest.skipUnless(CECIL, 'set STARS_TEST_CECIL to the supported BepInEx core/Mono.Cecil.dll')
    def test_declared_plugin_identity_distinguishes_dependency_and_renamed_duplicate(self):
        parser = self.stage/'Game Files/BepInEx/core/Mono.Cecil.dll'
        shutil.copyfile(CECIL, parser)
        compiler = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        fixture = HERE/'tests/fixtures/DependentPlugin.cs'
        for symbol, name in [('THIRD_PARTY', 'PKCoreFixture.dll'), ('DUPLICATE', 'UnrelatedName.dll')]:
            target = self.game/'BepInEx/plugins'/name
            result = subprocess.run([str(compiler), '/nologo', '/target:library', '/define:'+symbol,
                                     '/out:'+str(target), str(fixture)], capture_output=True, text=True, timeout=30)
            self.assertEqual(result.returncode, 0, result.stdout+result.stderr)
            before = snapshot(self.game)
            if symbol == 'THIRD_PARTY':
                self.run_setup('Repair', '-CheckOnly')
            else:
                log = self.run_setup('Repair', '-CheckOnly', expect=1)
                self.assertIn('duplicate or renamed', log)
                self.assertIn(name, log)
            self.assertEqual(snapshot(self.game), before)

    def test_bundled_animations_upgrade_repair_and_removal(self):
        self.assertEqual((self.game/ANIMATIONS).read_bytes(), self.files[ANIMATIONS])
        write(self.game, ANIMATIONS, b'0.4.0 fixture')
        write(self.game, 'StarsOfDestiny Setup/LOCAL-RC.txt', b'old marker')
        backups = self.game/'SRR-Backups'
        previous = set(backups.glob('FullPreview-*'))
        self.run_setup('Repair')
        self.assertEqual((self.game/ANIMATIONS).read_bytes(), self.files[ANIMATIONS])
        self.assertFalse((self.game/'StarsOfDestiny Setup/LOCAL-RC.txt').exists())
        repair, = set(backups.glob('FullPreview-*')) - previous
        self.run_setup('Install', '-RestoreTransaction', str(repair))
        self.assertEqual((self.game/ANIMATIONS).read_bytes(), b'0.4.0 fixture')
        self.assertEqual((self.game/'StarsOfDestiny Setup/LOCAL-RC.txt').read_bytes(), b'old marker')
        undo, = set(backups.glob('FullPreview-*')) - previous - {repair}
        journal = json.loads((undo/'transaction.json').read_bytes())
        marker, = (op for op in journal['operations'] if op['target'] == r'StarsOfDestiny Setup\LOCAL-RC.txt')
        self.assertIsNone(marker['originalHash'])
        self.run_setup('Install', '-RestoreTransaction', str(undo))
        self.assertEqual((self.game/ANIMATIONS).read_bytes(), self.files[ANIMATIONS])
        self.assertFalse((self.game/'StarsOfDestiny Setup/LOCAL-RC.txt').exists())
        (self.game/ANIMATIONS).unlink()
        self.run_setup('Repair')
        self.assertEqual((self.game/ANIMATIONS).read_bytes(), self.files[ANIMATIONS])
        self.run_setup('Uninstall')
        self.assertFalse((self.game/ANIMATIONS).exists())
        self.assertFalse((self.game/'winhttp.dll').exists())

    def test_missing_animation_entry_stops_setup_before_writing(self):
        manifest = self.stage/'payload-manifest.json'
        document = json.loads(manifest.read_text(encoding='utf8'))
        document['files'] = [r for r in document['files'] if r['path'] != 'Game Files/' + ANIMATIONS]
        manifest.write_text(json.dumps(document), encoding='utf8')
        before = snapshot(self.game)
        self.assertIn('ShuffleAnimations.dll', self.run_setup('Repair', expect=1))
        self.assertEqual(snapshot(self.game), before)

    def test_repair_restores_missing_and_damaged_files_with_existing_settings(self):
        self.set_user_data()
        (self.game/PLUGIN).unlink()
        self.assertFalse((self.game/BATTLE).exists())
        (self.game/EDITOR).unlink()
        write(self.game,'BepInEx/core/BepInEx.Core.dll',b'damaged')
        write(self.game,'doorstop_config.ini',b'[General]\nenabled = false\n')
        self.run_setup('Repair')
        for name in (PLUGIN,EDITOR,LAUNCHER,'doorstop_config.ini','BepInEx/core/BepInEx.Core.dll'):
            self.assertEqual((self.game/name).read_bytes(),self.files[name])
        self.assertEqual((self.game/DIALOGUE).read_bytes(), b'custom dialogue')
        self.assertEqual((self.game/GAME_CONFIG).read_bytes(),b'user data')
        self.assertEqual((self.game/BINDING).read_bytes(),b'user data')
        self.assertEqual((self.game/PREFERENCES).read_bytes(),b'user data')

    def test_setup_and_repair_omit_preview_and_preserve_existing_files(self):
        config = 'BepInEx/config/agilen.suikoden1.battle-preview.cfg'
        for name in (BATTLE, PARKED_BATTLE, config):
            self.assertFalse((self.game/name).exists())
            write(self.game,name,b'legacy file')
        self.run_setup('Repair')
        for name in (BATTLE, PARKED_BATTLE, config):
            self.assertEqual((self.game/name).read_bytes(), b'legacy file')

    def test_uninstall_preserves_settings_for_reinstall_by_default(self):
        self.set_user_data()
        receipt = snapshot(self.game/'SRR-Backups')
        before = snapshot(self.game)
        self.assertIn('Check complete',self.run_setup('Uninstall','-CheckOnly','-RemoveConfig'))
        self.assertEqual(snapshot(self.game),before)
        self.run_setup('Uninstall')
        for name in (GAME_CONFIG,BINDING,PREFERENCES,LOADER_CONFIG):
            self.assertEqual((self.game/name).read_bytes(),b'user data')
        for name in (PLUGIN,BATTLE,EDITOR,LAUNCHER,'winhttp.dll','dotnet','BepInEx/interop','StarsOfDestiny Setup'):
            self.assertFalse((self.game/name).exists(),name)
        self.assertEqual((self.game/DIALOGUE).read_bytes(), b'custom dialogue')
        self.assertEqual(snapshot(self.game/'SRR-Backups'),receipt)
        self.run_setup('Install')
        self.assertEqual((self.game/GAME_CONFIG).read_bytes(),b'user data')

    def test_upgrade_retires_only_receipted_legacy_files_and_can_restore_them(self):
        satellite = 'StarsOfDestiny Launcher/fr/System.Windows.Forms.resources.dll'
        altered = 'StarsOfDestiny Launcher/coreclr.dll'
        unlisted = 'StarsOfDestiny Launcher/Extra.dll'
        tool = 'StarsOfDestiny Launcher/tools/helper.dll'
        known = {OLD_LAUNCHER: b'old launcher', satellite: b'old French resources',
                 altered: b'old runtime', tool: b'separate tool'}
        (self.game / LAUNCHER).unlink()
        for name, data in {**known, altered: b'changed runtime', unlisted: b'user file',
                           PREFERENCES: b'user preferences'}.items():
            write(self.game, name, data)
        receipt = 'SRR-Backups/FullPreview-legacy/transaction.json'
        write(self.game, receipt, json.dumps({
            'schema': 'stars-of-destiny-full-install-v1', 'status': 'complete', 'gamePath': str(self.game),
            'operations': [{'target': name.replace('/', '\\'), 'newHash': hashlib.sha256(data).hexdigest()}
                           for name, data in known.items()],
        }).encode())
        before = snapshot(self.game)
        self.assertIn('Check complete', self.run_setup('Repair', '-CheckOnly'))
        self.assertEqual(before, snapshot(self.game))
        self.run_setup('Repair')
        self.assertEqual(self.files[LAUNCHER], (self.game / LAUNCHER).read_bytes())
        self.assertFalse((self.game / OLD_LAUNCHER).exists())
        self.assertFalse((self.game / satellite).parent.exists())
        for name in (altered, unlisted, tool, PREFERENCES, EXE, DIALOGUE):
            self.assertEqual(before[name], (self.game / name).read_bytes())
        transaction = next(path for path in (self.game / 'SRR-Backups').iterdir()
                           if (path / 'Original' / OLD_LAUNCHER).is_file())
        self.assertEqual(known[satellite], (transaction / 'Original' / satellite).read_bytes())
        self.run_setup('Install', '-RestoreTransaction', str(transaction))
        self.assertFalse((self.game / LAUNCHER).exists())
        for name in (OLD_LAUNCHER, satellite):
            self.assertEqual(known[name], (self.game / name).read_bytes())

    def test_uninstall_respects_matching_legacy_manual_manifest(self):
        (self.game / LAUNCHER).unlink()
        write(self.game, OLD_LAUNCHER, b'old launcher')
        write(self.game, EDITOR, b'unknown editor')
        write(self.game, 'StarsOfDestiny Manual/payload-manifest.json', json.dumps({
            'schema': 'stars-of-destiny-mod-only-manual-v1',
            'files': [{'path': OLD_LAUNCHER, 'sha256': hashlib.sha256(b'old launcher').hexdigest()}],
        }).encode())
        self.run_setup('Uninstall')
        self.assertFalse((self.game / OLD_LAUNCHER).exists())
        self.assertEqual(b'unknown editor', (self.game / EDITOR).read_bytes())

    def test_uninstall_can_delete_mod_configuration_after_game_update(self):
        self.set_user_data()
        write(self.game,'GameAssembly.dll',b'updated game')
        write(self.game,'changelog.txt',b'unrelated notes')
        write(self.game,PARKED_BATTLE,b'dormant preview')
        self.run_setup('Uninstall','-RemoveConfig')
        self.assertEqual({name:data for name,data in snapshot(self.game).items()
            if not name.startswith('SRR-Backups/')}, {**self.protected,
            'GameAssembly.dll':b'updated game','changelog.txt':b'unrelated notes'})

    def test_shared_loader_and_third_party_config_are_preserved(self):
        self.set_user_data()
        write(self.game,'BepInEx/plugins/ThirdParty.dll',b'other mod')
        write(self.game,'BepInEx/config/ThirdParty.cfg',b'other settings')
        self.assertIn('shared',self.run_setup('Uninstall','-RemoveConfig'))
        for name in (PLUGIN,BATTLE,GAME_CONFIG,BINDING,PREFERENCES):
            self.assertFalse((self.game/name).exists(),name)
        for name in ('winhttp.dll',LOADER_CONFIG,'BepInEx/plugins/ThirdParty.dll',
            'BepInEx/config/ThirdParty.cfg','BepInEx/interop/GSD1.dll'):
            self.assertTrue((self.game/name).exists(),name)


if __name__ == '__main__':
    unittest.main()
