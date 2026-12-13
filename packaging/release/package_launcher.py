#!/usr/bin/env python3
"""Package the self-contained Windows launcher; never install, launch or publish.

Build the launcher from the recorded source commit first. The package check
verifies the launcher runtime, notices and legacy component guard.
"""
from __future__ import annotations

import argparse
from hashlib import sha256
import json
from pathlib import Path, PurePosixPath
import re
import stat
import struct
import subprocess
import zlib
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
VERSION = "1.0.1"
SUPPORTED_HOST = "1.0.1"
ROOT = "StarsOfDestiny Launcher/"
SUPPORT = "StarsOfDestiny Launcher Package/"
APPS = {"StarsOfDestiny.Launcher": VERSION, "StarsOfDestiny.DialogueEditor": "1.0.1"}
LAUNCHER_EXE = "StarsOfDestiny.Launcher.exe"
BUNDLE_EXES = {name + ".exe" for name in APPS}
EXES = {name + ".exe" for name in APPS} | {"createdump.exe"}
JSON_FILES = {name + suffix for name in APPS
              for suffix in (".deps.json", ".runtimeconfig.json")}
NOTICES = {"dotnet10-Core-LICENSE.txt", "dotnet10-Core-THIRD-PARTY-NOTICES.txt",
           "dotnet10-WindowsDesktop-LICENSE.txt"}
MANAGED_DLLS = {"StarsOfDestiny.Launcher.Core.dll", "SuikodenRandomizer.Core.dll",
                "System.Private.CoreLib.dll", "System.Windows.Forms.dll"}
REQUIRED_DLLS = {name + ".dll" for name in APPS} | MANAGED_DLLS | {
    "coreclr.dll", "clrjit.dll", "hostfxr.dll", "hostpolicy.dll"}
FORBIDDEN_DLLS = {"gameassembly.dll", "unityplayer.dll", "gsd1.dll", "gsd2.dll",
                  "suikodenrandomizer.dll", "suikodenrandomizer.suikoden2.dll",
                  "suikodenrandomizer.s1battlepreview.dll", "starsofdestiny.ctbeditor.dll", "suikoden_fix.dll",
                  "winhttp.dll", "dobby.dll"}
ZIP_TIME = (2026, 11, 15, 0, 0, 0)
# Apphost bundle marker, preceded by the 64-bit manifest offset.
BUNDLE_SIGNATURE = bytes.fromhex("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae")

START_HERE = """STARS OF DESTINY LAUNCHER 1.0.1 - OPTIONAL WINDOWS DOWNLOAD
For Stars of Destiny randomizer plug-ins 1.0.1 | Steam | Windows x64

The launcher includes Music and Save bindings. The separate
StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe edits Suikoden I
Open World dialogue. Save changes before launching the game. Install the
randomizer plug-ins, Suikoden Fix and
the required BepInEx 6 Unity IL2CPP Windows x64 loader separately. This ZIP
does not install or replace them and cannot randomize the game by itself.
Each EXE bundles its own .NET 10 desktop runtime and language resources.
A separate .NET runtime, SDK or compiler is unnecessary.

MANUAL INSTALL / UPGRADE
1. Close the game, launcher and editors.
2. In Steam, open the game's Properties > Installed Files > Browse, or use
   Manage > Browse local files. Locate Suikoden I and II HD Remaster.exe.
3. Back up the entire existing StarsOfDestiny Launcher folder outside the
   game directory, including launcher-preferences.json if it exists.
   Keep a paired backup of Save and BepInEx/config before editing settings.
4. Extract this ZIP outside the game folder first. Copy the launcher EXE
   beside the game EXE and copy the editor and notices into StarsOfDestiny
   Launcher. Keep launcher-preferences.json and supporting tools in place.
5. Move old runtime DLLs and language DLLs to your backup only when their
   paths and hashes match the previous package manifest or verified ZIP.
   Keep unverified files. Point any custom shortcut to the new launcher EXE.
6. Open StarsOfDestiny.Launcher.exe from the game folder. Confirm the
   detected game folder and settings before applying or launching.

Simply copying these files does not change randomizer settings or saves.
Applying settings or launching through the launcher is a separate action.
Saved campaigns retain their own seed, mapping and joining policies.
Choose Shuffle or Nuzlocke for either game. Suikoden I also offers
Open World - Seven Seals. Each campaign has its own saves and settings.

To undo this launcher-only upgrade, close the game and launcher, preserve
any new preferences you want to keep, move the new launcher EXE out of the
game folder and restore your backed-up launcher files.

Changes: StarsOfDestiny Launcher Package/CHANGELOG.md
Project license and file checksums are in StarsOfDestiny Launcher Package.
Microsoft runtime licenses/notices remain inside StarsOfDestiny Launcher.
This package has not been installed or gameplay-tested by this recipe.
"""


def digest(data: bytes) -> str:
    return sha256(data).hexdigest()


def json_bytes(value) -> bytes:
    return (json.dumps(value, indent=2, sort_keys=True) + "\n").encode("utf-8")


def safe_name(name: str) -> str:
    if (not name or PurePosixPath(name).is_absolute() or "\\" in name or ":" in name
            or any(c in name for c in "\0\r\n")
            or any(p in {"", ".", ".."} or p.endswith((".", " "))
                   or re.fullmatch(r"(?i)(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\..*)?", p)
                   for p in name.split("/"))):
        raise ValueError("Unsafe package path: " + name)
    return name


def checked_path(path: Path) -> Path:
    absolute = path.absolute()
    for ancestor in (absolute, *absolute.parents):
        if ancestor.is_symlink() or ancestor.is_junction():
            raise ValueError("Linked input/output path: " + str(ancestor))
    return absolute.resolve()


def pe_machine(data: bytes) -> int:
    if len(data) < 64 or data[:2] != b"MZ":
        raise ValueError("Expected a Windows PE executable")
    offset = struct.unpack_from("<I", data, 0x3C)[0]
    if offset + 6 > len(data) or data[offset:offset + 4] != b"PE\0\0":
        raise ValueError("Invalid Windows PE header")
    return struct.unpack_from("<H", data, offset + 4)[0]


def default_guard() -> str:
    source = REPO / 'src/StarsOfDestiny.Launcher.Core/GameInstallation.cs'
    return re.search(r'ReviewedAtbHash\s*=\s*"([0-9A-Fa-f]{64})"', source.read_text(encoding="utf-8")).group(1)


def read_bundle(image: bytes, exe: str) -> dict[str, bytes | memoryview]:
    if pe_machine(image) != 0x8664:
        raise ValueError("Expected win-x64 bundle: " + exe)
    signature = image.find(BUNDLE_SIGNATURE, 8)
    header = struct.unpack_from("<Q", image, signature - 8)[0] if signature >= 8 else 0
    if not signature + len(BUNDLE_SIGNATURE) < header <= len(image) - 12:
        raise ValueError("Expected a .NET single-file bundle: " + exe)
    major, minor, count = struct.unpack_from("<III", image, header)
    if (major, minor) != (6, 0) or not 0 < count <= 10000:
        raise ValueError("Unsupported .NET bundle manifest: " + exe)

    def read_string(offset):
        length = 0
        for shift in range(0, 35, 7):
            if offset >= len(image):
                break
            byte = image[offset]
            offset += 1
            length |= (byte & 127) << shift
            if byte < 128 and length and length <= len(image) - offset:
                return image[offset:offset + length].decode("utf-8"), offset + length
            if byte < 128:
                break
        raise ValueError("Invalid .NET bundle manifest string: " + exe)

    _, cursor = read_string(header + 12)
    cursor += 40  # Config offsets, sizes, and bundle flags.
    files = {}
    seen = set()
    view = memoryview(image)
    for _ in range(count):
        if cursor + 25 >= len(image):
            raise ValueError("Incomplete .NET bundle manifest: " + exe)
        offset, size, compressed, file_type = struct.unpack_from("<QQQB", image, cursor)
        name, cursor = read_string(cursor + 25)
        safe_name(name)
        if (name.casefold() in seen or offset < signature + len(BUNDLE_SIGNATURE)
                or not 0 < size <= len(image) or not offset + (compressed or size) <= header
                or file_type > 5):
            raise ValueError("Invalid .NET bundle entry: " + name)
        seen.add(name.casefold())
        contents = view[offset:offset + (compressed or size)]
        if compressed:
            contents = zlib.decompress(contents, wbits=-15)
            if len(contents) != size:
                raise ValueError("Invalid compressed .NET bundle entry: " + name)
        files[name] = contents
    return files


def check_atb_pair(core: bytes | memoryview, reviewed_atb_sha256: str, dotnet: str):
    check = subprocess.run([dotnet, "run", "--file", str(HERE / "CheckLauncherPair.cs"), "--", reviewed_atb_sha256],
                           input=core, capture_output=True, timeout=120)
    if check.returncode:
        raise ValueError("Launcher/ATB pairing check failed: " + (check.stdout + check.stderr).decode(errors="replace"))


def read_publish(folder: Path, reviewed_atb_sha256: str, dotnet: str) -> dict[str, bytes]:
    required = BUNDLE_EXES | NOTICES
    files = {}
    for path in sorted(folder.iterdir()):
        if path.is_symlink() or path.is_junction() or not path.is_file():
            raise ValueError("Unexpected publish path: " + path.name)
        if path.suffix.lower() == ".pdb":
            continue
        if path.name not in required:
            raise ValueError("Unexpected publish file: " + path.name)
        files[path.name] = path.read_bytes()
    if missing := required - {name for name, data in files.items() if data}:
        raise ValueError("Incomplete desktop publish: " + ", ".join(sorted(missing)))
    runtime_versions = []
    for app, version in APPS.items():
        bundle = read_bundle(files[app + ".exe"], app + ".exe")
        needed = MANAGED_DLLS | {app + ".dll", app + ".deps.json", app + ".runtimeconfig.json"}
        if missing := needed - bundle.keys():
            raise ValueError("Incomplete .NET bundle: " + ", ".join(sorted(missing)))
        if forbidden := {name for name in bundle if PurePosixPath(name).name.casefold() in FORBIDDEN_DLLS}:
            raise ValueError("Unexpected game or plugin bundle entries: " + ", ".join(sorted(forbidden)))
        runtime_versions.append(check_application(bundle, app, version))
        if app + ".exe" == LAUNCHER_EXE:
            check_atb_pair(bundle["StarsOfDestiny.Launcher.Core.dll"], reviewed_atb_sha256, dotnet)
    if any(versions != runtime_versions[0] for versions in runtime_versions[1:]):
        raise ValueError("Launcher and dialogue editor must bundle the same .NET runtime versions")
    return files


def installed_publish(files: dict[str, bytes]) -> dict[str, bytes]:
    return {name if name == LAUNCHER_EXE else ROOT + name: data for name, data in files.items()}


def read_legacy_publish(folder: Path, reviewed_atb_sha256: str, dotnet: str) -> dict[str, bytes]:
    if not folder.is_dir():
        raise ValueError("Missing complete launcher publish folder")
    files = {}
    seen = set()
    for path in sorted(folder.rglob("*")):
        if path.is_symlink() or path.is_junction():
            raise ValueError("Linked publish file or directory: " + str(path))
        if not path.is_file():
            continue
        name = safe_name(path.relative_to(folder).as_posix())
        if name.casefold() in seen:
            raise ValueError("Case-colliding publish path: " + name)
        seen.add(name.casefold())
        suffix = path.suffix.lower()
        if suffix == ".pdb":
            continue
        if (suffix not in {".dll", ".exe", ".json", ".txt"}
                or (suffix == ".exe" and name not in EXES)
                or (suffix == ".json" and name not in JSON_FILES)
                or (suffix == ".txt" and name not in NOTICES)
                or path.name.casefold() in FORBIDDEN_DLLS):
            raise ValueError("Unexpected publish file (personal settings, scripts and archives are not allowed): " + name)
        files[name] = path.read_bytes()
    required = EXES | JSON_FILES | NOTICES | REQUIRED_DLLS
    if any(name not in files or not files[name] for name in required):
        raise ValueError("Incomplete launcher/runtime/notices: " + ", ".join(sorted(
            name for name in required if name not in files or not files[name])))
    for name in (*EXES, "coreclr.dll", "clrjit.dll", "hostfxr.dll", "hostpolicy.dll"):
        if pe_machine(files[name]) != 0x8664:
            raise ValueError("Expected win-x64 executable/native runtime: " + name)
    frameworks = [check_application(files, name, version) for name, version in APPS.items()]
    if any(included != frameworks[0] for included in frameworks[1:]):
        raise ValueError("Launcher and dialogue editor must use the same .NET runtime versions")
    check_atb_pair(files["StarsOfDestiny.Launcher.Core.dll"], reviewed_atb_sha256, dotnet)
    return files


def check_application(files: dict[str, bytes | memoryview], app: str, version: str) -> dict[str, str]:
    deps = json.loads(bytes(files[app + ".deps.json"]))
    own_key = app + "/" + version
    target = deps["runtimeTarget"]["name"]
    if (not target.endswith("/win-x64")
            or own_key not in deps["libraries"]
            or deps["libraries"][own_key].get("type") != "project"
            or own_key not in deps["targets"].get(target, {})
            or app + ".dll" not in deps["targets"][target][own_key].get("runtime", {})
            or any(k.startswith(app + "/") and k != own_key for k in deps["libraries"])):
        raise ValueError(f"Publish dependencies must identify {own_key} for win-x64")
    declared_assets = set()
    for library in deps["targets"][target].values():
        for asset_type in ("runtime", "native", "resources"):
            for name in library.get(asset_type, {}):
                safe_name(name)
                if not name.endswith("/_._"):
                    declared_assets.add(name)
    missing_assets = {name for name in declared_assets if name not in files or not files[name]}
    if missing_assets:
        raise ValueError("Publish is missing dependency-declared runtime assets: " + ", ".join(sorted(missing_assets)))
    options = json.loads(bytes(files[app + ".runtimeconfig.json"]))["runtimeOptions"]
    frameworks = {x["name"]: x["version"] for x in options.get("includedFrameworks", [])}
    if (options.get("tfm") != "net10.0" or options.get("framework") or options.get("frameworks")
            or any(not frameworks.get(n, "").startswith("10.")
                   for n in ("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"))):
        raise ValueError(f"{app} must include its private .NET 10 Core and Windows Desktop runtime")
    return frameworks


def check_source_commit(source_commit: str):
    def git(*args):
        result = subprocess.run(["git", *args], cwd=REPO, capture_output=True, text=True, timeout=30)
        if result.returncode:
            raise ValueError("Unable to verify the packaging source repository")
        return result.stdout.strip()
    if git("rev-parse", "HEAD").lower() != source_commit.lower():
        raise ValueError("--source-commit must match the current source repository HEAD")
    if git("status", "--porcelain=v1", "--untracked-files=all"):
        raise ValueError("Commit all source, packaging and documentation changes before packaging; the worktree must be clean")


def add(files: dict[str, bytes], name: str, data: bytes):
    safe_name(name)
    if name.casefold() in {n.casefold() for n in files}:
        raise ValueError("Duplicate package path: " + name)
    files[name] = data


def package(launcher_dir: Path, atb_dll: Path | None, output: Path, source_commit: str, dotnet: str = "dotnet"):
    if re.fullmatch(r"[0-9a-fA-F]{40}", source_commit) is None:
        raise ValueError("--source-commit requires a full 40-character Git commit SHA")
    check_source_commit(source_commit)
    launcher_dir, output = map(checked_path, (launcher_dir, output))
    if output.exists():
        raise ValueError("Choose a fresh output directory: " + str(output))
    if any((p / "Suikoden I and II HD Remaster.exe").exists() for p in (output, *output.parents)):
        raise ValueError("Output must not be inside a game installation")
    atb_hash = default_guard()
    if atb_dll is not None:
        atb_dll = checked_path(atb_dll)
        if not atb_dll.is_file() or atb_dll.name != "SuikodenRandomizer.S1BattlePreview.dll":
            raise ValueError("--atb-dll must identify the reviewed SuikodenRandomizer.S1BattlePreview.dll")
        atb_hash = digest(atb_dll.read_bytes())
    publish = read_publish(launcher_dir, atb_hash, dotnet)
    notes = REPO / "docs/release-1.0.1.md"
    license_file = REPO / "LICENSE"
    if not notes.is_file() or not notes.read_text(encoding="utf-8").strip():
        raise ValueError("Missing docs/release-1.0.1.md release notes")
    if not license_file.is_file() or not license_file.read_bytes():
        raise ValueError("Missing project MIT LICENSE")
    files = installed_publish(publish)
    add(files, "LAUNCHER - START HERE.txt", START_HERE.encode("utf-8"))
    add(files, SUPPORT + "CHANGELOG.md", notes.read_bytes())
    add(files, SUPPORT + "Stars-of-Destiny-MIT-LICENSE.txt", license_file.read_bytes())
    add(files, SUPPORT + "Third-party notices.txt", (
        "MICROSOFT .NET 10 RUNTIME\n\n"
        "This optional launcher includes its self-contained Microsoft .NET runtime.\n"
        "Keep all three runtime license/notice files inside StarsOfDestiny Launcher:\n"
        + "".join("  " + n + "\n" for n in sorted(NOTICES))
        + "\nProject code is MIT licensed; dependencies retain their original terms.\n"
        "The game, BepInEx, randomizer host and Suikoden Fix\n"
        "are not included in this launcher-only ZIP.\n").encode("utf-8"))
    records = [{"path": name, "sha256": digest(data), "bytes": len(data)} for name, data in sorted(files.items())]
    manifest = {
        "schema": "stars-of-destiny-optional-launcher-v1", "launcherVersion": VERSION,
        "supportedRandomizerHostVersion": SUPPORTED_HOST, "distribution": "optional-launcher-windows-x64",
        "sourceCommit": source_commit.lower(),
        "sourceUrl": "https://github.com/suikodenrand/suikodenrando/tree/" + source_commit.lower(),
        "recipeSha256": digest(Path(__file__).read_bytes()), "selfContainedRuntime": True,
        "launcherLayout": "single-file-game-root",
        "gameAndLoaderAndPluginsIncluded": False, "files": records,
    }
    add(files, SUPPORT + "payload-manifest.json", json_bytes(manifest))
    all_names = sorted([*files, SUPPORT + "FILES.txt", SUPPORT + "SHA256SUMS.txt"])
    add(files, SUPPORT + "FILES.txt", ("Paths relative to the game folder. See LAUNCHER - START HERE.txt for upgrade instructions.\n"
                                       + "\n".join(all_names) + "\n").encode("utf-8"))
    add(files, SUPPORT + "SHA256SUMS.txt", "".join(
        f"{digest(data)}  {name}\n" for name, data in sorted(files.items())).encode("utf-8"))
    output.mkdir(parents=True)
    archive_path = output / f"Stars-of-Destiny-Launcher-{VERSION}-Windows.zip"
    with ZipFile(archive_path, "x", ZIP_DEFLATED, compresslevel=6) as archive:
        for name, data in sorted(files.items()):
            entry = ZipInfo(name, ZIP_TIME)
            entry.compress_type = ZIP_DEFLATED
            entry.create_system = 3
            entry.external_attr = (stat.S_IFREG | 0o644) << 16
            archive.writestr(entry, data, compresslevel=6)
    with ZipFile(archive_path) as archive:
        if archive.testzip() is not None or set(archive.namelist()) != set(files) or len(archive.infolist()) != len(files):
            raise ValueError("Final ZIP CRC/member verification failed")
        for name, data in files.items():
            if archive.read(name) != data:
                raise ValueError("Final ZIP byte verification failed: " + name)
    result = {
        "name": archive_path.name, "sha256": digest(archive_path.read_bytes()),
        "bytes": archive_path.stat().st_size, "files": len(files), "status": "passed",
        "launcherVersion": VERSION, "supportedRandomizerHostVersion": SUPPORTED_HOST,
        "sourceCommit": source_commit.lower(),
        "checks": ["Complete self-contained win-x64 launcher 1.0.1", "Private runtime license notices preserved",
                   "No personal preferences, scripts, nested archives, links or unexpected executable files",
                   "Every ZIP member and CRC checked against original input bytes"],
        "claim": "Packaging checks only; no install, launch, native gameplay or publication performed.",
    }
    archive_path.with_name(archive_path.name + ".sha256").write_text(
        result["sha256"] + "  " + archive_path.name + "\n", encoding="ascii")
    (output / "launcher-package-verification.json").write_bytes(json_bytes(result))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--launcher-dir", type=Path, required=True)
    parser.add_argument("--atb-dll", type=Path, help="Verify a custom legacy pairing only")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--source-commit", required=True)
    parser.add_argument("--dotnet", default="dotnet", help="Path to the .NET 10 SDK host for metadata verification")
    args = parser.parse_args()
    print(json.dumps(package(args.launcher_dir, args.atb_dll, args.output, args.source_commit, args.dotnet), indent=2))


if __name__ == "__main__":
    main()
