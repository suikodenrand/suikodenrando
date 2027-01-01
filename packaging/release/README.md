# Release packaging

Stars of Destiny 1.1.1 bundles the combined runtime, matching single-file launcher and Shuffle Animations 0.4.2. Setup includes Repair and Uninstall. The Mod-Only ZIP requires BepInEx separately. Build with the approved pickup media and prepared animation atlas as documented in BUILDING.md.

`build.py` assembles packages from already-built project binaries. It never
installs into or launches the game. Start with the repository's
[BUILDING.md](../../BUILDING.md) and `packaging/Build-Release.ps1`.

## Update signing and release checks

Keyless builds are for local testing only. They omit installation receipts and
default to manual update checks. The Python command below exercises packaging
locally. Use the [release owner's signing procedure](../../docs/launcher-updates.md#for-release-maintainers)
for distribution.

Build the reviewed source with PowerShell 7.4 or later and
`packaging/Build-Release.ps1 -PackageMode All`. Pass the exact source commit
to `-SourceCommit`, the verified tracker pack to `-PopTrackerPackPath`, the
approved pickup media and the permanent publisher's public key via
`-UpdatePublicKey`. Only the owner controls the signing key. Compare the
embedded public key to the approved one. Check each `update-install.json`
against the installed launcher, editor, four runtime DLLs and top-level
`BepInEx/plugins/ShuffleAnimations.dll`. Each receipt covers seven files.

Review the matching standalone launcher ZIP and checksum alongside Setup
and the mod-only ZIP. On the owner's signing machine use
`packaging/Sign-Update.ps1` with `-IncludeStandalone` for all three assets.
Verify the resulting `update.json` and `update.json.sig`. Complete a signed
two-version upgrade in a disposable installation before publication.
Never ship a local test build or temporary signing material.

## Local assembly

Use the original 0.14.6 plugins-only download for r2. For the published r2 through r4 payloads, follow the [historical build instructions](../../BUILDING.md#reproduce-historical-public-downloads) from their source tags. This checkout stages the current launcher in the game root and the standalone dialogue editor in `StarsOfDestiny Launcher`.

Requirements are Python 3.12 or later, the .NET SDK pinned in global.json, the four combined runtime DLLs, Shuffle Animations 0.4.2, the
two self-contained `win-x64` desktop EXEs, and the .NET runtime notices.
NSIS 3.11 is additionally required to compile the full setup.

```powershell
python packaging/release/build.py --mode setup `
  --runtime-dir artifacts/1.1.1/runtime `
  --launcher-dir artifacts/1.1.1/launcher `
  --dependencies artifacts/dependencies `
  --download-dependencies `
  --output artifacts/1.1.1/packages `
  --makensis C:/Tools/NSIS/makensis.exe
```

Use `--mode setup` for the full installer, `--mode manual` for the manual ZIP,
or `--mode all` for both. With setup enabled, `--stage-only` verifies the
staging tree without compiling NSIS. Choose a fresh output directory.

For automated fixture testing, pass `/S /MODE=repair` or `/S /MODE=uninstall`.
Uninstall keeps configuration by default. Pass `/KEEPCONFIG=0` to remove it.
Use `/CHECKONLY=1` to preview the operation. End the command with `/D=` and
the absolute fixture game path without quotes, following NSIS syntax.
Silent setup leaves Start Menu shortcuts alone.

`--runtime-dir` must contain the five required file names (other
files in that directory are not copied):

- `SuikodenRandomizer.dll`
- `SuikodenRandomizer.Core.dll`
- `SuikodenRandomizer.Suikoden2.Core.dll`
- `SuikodenRandomizer.Shared.dll`
- `ShuffleAnimations.dll`

Both packages use the same animation bytes. The assembler checks the plugin identity,
version, all 152 embedded resources and the declared runtime source commit when supplied.
The standalone launcher archive continues to contain only the desktop tools and notices.

For a custom rebuild, pass the same reviewed ATB SHA-256 to the launcher's
`ReviewedAtbSha256` MSBuild property and this script's
`--reviewed-atb-sha256` argument. Both packagers inspect the published launcher
assembly and require its compiled hash to match the ATB bytes. Use `--dotnet`
to select the SDK executable. Omitting the hash uses the original reviewed
release hash for the combined package.
Do not disable that check to accept a different DLL.

## Dependency cache

`dependencies.json` lists the exact filenames, official URLs and SHA-256
hashes. Supply these archives in `--dependencies`, or explicitly opt into
downloading missing archives with `--download-dependencies`. Mismatched
existing or downloaded files fail; they are not silently accepted.

The manual package needs only the pinned Suikoden Fix archive. It includes
the project plugins, defaults, bundled desktop EXEs and their notices.
Users install BepInEx separately.
No BepInEx core, root `dotnet`, `winhttp.dll` or Doorstop files are bundled.

The full setup additionally needs the BepInEx archive and three matching
upstream source archives. The recipe reconstructs and hash-checks all 478
source files against `licenses/setup/source-manifest.json`, and places the
extracted sources alongside their notices in the installed support folder.
Source ZIPs are never nested inside the distributed packages.

The `.NET 10` runtime notices must be present in the launcher publish folder;
the project's publish target supplies them. The loader's `.NET 6` runtime
and its notices belong to the upstream BepInEx distribution, not the launcher.

## Outputs and verification

Native S1 testing checked Meg replacing Viktor at first join and a subsequent
save; reload was not observed in that test. Broader S1/S2 join and rejoin
coverage remains limited. Managed tests cover saved-policy persistence.
The Suikoden II first-join check for `RiouVariance` still needs a playthrough.

When reviewing the guides, check the launcher's labels against the config
values. `TirVariance` and `RiouVariance` use the hero's weapon level ±3.
`MatchRole` under joining weapons maps to **Match original character** and
`Level1` to **Level 1**. **Starting weapon levels** overrides those choices
for eligible weapons. The Unite tables have 32 Suikoden I and 50 Suikoden II
recipes. Alternate groups can share the same attack name.

Fresh per-game configs use `Shuffle/JoiningEquipment=MatchRole`; both package
manifests record that default. This is the original role's full starting
inventory, with comparable wearable gear where needed. Legacy saved campaigns
retain Donor behavior without an inventory retrofit. Weapon-level policies
remain separate, and optional ATB stays disabled. Run the static metadata
checks with `python -m unittest discover -s packaging/release/tests -v`.

- `Stars-of-Destiny-1.1.1-Mod-Only-Windows.zip` is an ordinary Deflate ZIP
  with game-folder-relative paths. It has no setup executable or product
  install/restore scripts.
- Full setup includes BepInEx and uses recoverable transactions for install and
  repair. During upgrades, setup backs up loose legacy launcher files whose
  hashes match a previous package record.
- SHA-256 sidecars and `build-verification.json` record the local outputs.
  The manual ZIP also contains a file list and internal checksum list.

Input paths and bytes are verified; links, archive traversal, nested
archives, duplicate names, game assemblies, logs and personalized launcher
settings are rejected. NSIS receives a hash-verified short temporary copy
because its compiler has legacy source-path length limits.

These checks do not imply a native gameplay test, an automatic install test
or acceptance by Nexus/antivirus vendors. Rebuilt assemblies and archives
can differ from published assets because source paths, compiler metadata and
ZIP timestamps affect hashes. Preserve the SHA-256 sidecars for the exact
assets being reviewed.

The repository's MIT license applies to project-owned code. Files under
`licenses/` and downloaded components retain their original terms.
