# Launcher updates

## For players

Choose **Updates** in the launcher header to check the latest stable release. The launcher reads the public release page information from GitHub. No login is required. It sends no game path, seed, save, profile or settings. GitHub receives a normal web request including your network address. You can keep playing offline.

Update-enabled builds check once per day when you open the launcher. An available update highlights the button without blocking play. Clear **Check GitHub daily** to stop background checks. **Remind me later** hides the alert for one day. **Skip version** hides it for this release. A manual check always works independently of these options. Development builds start with automatic checks off and have separate preferences.

Read the notes for campaign compatibility. Apply pending changes and close the game and editors. Review the download type and size, then choose whether to keep the suggested local backup.

- **Windows Setup** offers a second confirmation after verification. The launcher closes before interactive setup opens. Choose the same game folder, select **Repair** and keep your configuration. On the finish page choose **Open Stars of Destiny Launcher** to verify installed files. Cancelling setup leaves the older version installed. Setup retains its own transaction backups in `SRR-Backups`.
- **Mod-only ZIP** opens the containing folder after verification. Close the launcher and follow `StarsOfDestiny Manual/MANUAL UPGRADE.txt`. Keep the separately installed BepInEx Unity IL2CPP x64 build 697 and your local configuration. The launcher never unpacks files over your installation.
- **Standalone launcher** is offered only when the installed plugins already match the new version. It supplies no game plugins or loader. Upgrade older plugins first using the appropriate distribution.
- **Unrecognized, mixed, missing or modified files** can block the guided path. Use **View on GitHub** to review the official release. A release without signed metadata or a launcher without an embedded publisher key offers the GitHub page only.

Backups are ZIP files under `%LOCALAPPDATA%\StarsOfDestiny\Launcher\OpenWorldProfiles\Updates\Backups`. They preserve relative paths for `Save` and `BepInEx/config` in the game and both games' standard campaign profiles, including Seven Seals. Restore each pair together with the game closed. Back up any external profile, music library, edited dialogue, separate plugin selections and other custom files yourself. Backups contain personal data. Do not upload them. A backup failure stops the handoff.

Verified packages remain under the sibling `Downloads` folder. You may remove old downloads after checking your installation. Keep backups as long as needed. No silent install, automatic ZIP extraction or unattended restart is performed.

## For release maintainers

The original 1.0.1 launcher cannot check for updates. The first update-enabled release needs a conventional installation. The next signed stable release can be offered inside that launcher. Keep the previous release records, source hashes and checksums intact. Use a new reviewed product version and new release records for shipping.

1. Keep the signing key under release-owner control outside the repository and build system. Use a persistent RSA key of 3072 or 4096 bits, with protected recovery material. The build receives **only** its Base64 DER SubjectPublicKeyInfo. Use the same trusted key across releases. Replacing the trust anchor requires a separately trusted installer. There is no online key enrollment.
2. Use the normal release process with PowerShell 7.4+ and add `-UpdatePublicKey $publicKey` to `packaging/Build-Release.ps1 -PackageMode All`. Use a fresh output folder. Keep all existing game, dependency, release and native checks. This embeds the key, enables automatic checks by default and adds an `update-install.json` receipt under each distribution's support folder. Record the receipts in the new release inventory. Local keyless builds preserve the old package layout.
3. Review the final installers, manual archive, source and recorded hashes. On the signing machine supply the reviewed build folder with `release-build.json`, `packages/build-verification.json` and the final Windows files. Check the public key in the built launcher against the release owner's key. A receipt detects accidental changes to the four runtime DLLs and both desktop applications. Starting with 1.1.0 it also covers the shared copy of `ShuffleAnimations.dll`, even if a profile has disabled it. The receipt is local data and cannot authorize a download.
4. Sign only those verified artifacts. The commands below assume the owner has loaded an RSA signing object from protected storage on the signing machine. The public string can be transferred separately to the build machine before building.

```powershell
$publicKey = [Convert]::ToBase64String($signingKey.ExportSubjectPublicKeyInfo())
./packaging/Sign-Update.ps1 -BuildDirectory $reviewedBuild -SigningKey $signingKey -IncludeStandalone
```

Include the independently reviewed `Stars-of-Destiny-X.Y.Z-Launcher-Windows.zip` and its `.sha256` file under `packages`, retain the build's `launcher` folder and add `-IncludeStandalone`. Review all ZIP contents separately. The signer checks the included launcher against the build.

5. Attach `update.json` and the binary `update.json.sig` exactly as generated alongside the matching Windows files and checksum records when authorized. Review a draft before making it the stable release. Use canonical `vX.Y.Z` tags. Do not reuse version numbers or repack files in place. GitHub must expose the expected exact-case download filenames and SHA-256 asset digests. A changed or incomplete asset fails verification.

The client uses [GitHub's latest release API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) with a ten-second deadline. It ignores private branches and tags without releases. It checks the tag numerically, excludes draft, legacy and prerelease formats, and takes only exact release asset URLs for this repository. The [asset service](https://docs.github.com/en/rest/releases/assets#get-a-release-asset) may redirect once to GitHub's HTTPS release CDN. The launcher displays release notes as plain, unsigned text. It verifies the original manifest bytes using [RSA-PSS with SHA-256](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.rsa.verifydata?view=net-10.0). The signed schema fixes the repository, version, supported game digest, selected filename, byte count and SHA-256. A release page or recorded preference cannot supply an executable path, arguments or trusted public key.

### Verification

```powershell
dotnet run --project tests/StarsOfDestiny.Updates.Tests -c Release
dotnet run --project tests/StarsOfDestiny.Updates.Tests -c Release -- --live
```

The first command uses synthetic payloads, a fake HTTP handler, temporary test keys and an intercepted setup start. The second contacts GitHub for metadata only. The prepared WinForms test project also checks the in-app offer using a simulated newer version. Set `STARS_UPDATE_PREVIEW` to an absolute PNG destination to save a rendering during that test. Run full quality with prepared inputs as described in [BUILDING.md](../BUILDING.md).

Before release, exercise an actual two-version upgrade in a disposable game copy. Test cancellation at each stage, shared and separate loader installations, unsupported game versions, existing campaigns, repair and recovery, loss of connectivity, and the finish-page restart. Verify the launcher opens the intended installation and current campaigns retain their settings. Never use production credentials or existing releases as test fixtures.
