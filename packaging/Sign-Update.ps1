#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BuildDirectory,
    [Parameter(Mandatory)][Security.Cryptography.RSA]$SigningKey,
    [switch]$IncludeStandalone
)

# Run explicitly on the release owner's signing machine after reviewing both packages.
# No secret, key file path or password is accepted in the release builder.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $BuildDirectory).ProviderPath
$packages = Join-Path $root 'packages'
$report = Get-Content -Raw -LiteralPath (Join-Path $root 'release-build.json') | ConvertFrom-Json
$check = Get-Content -Raw -LiteralPath (Join-Path $packages 'build-verification.json') | ConvertFrom-Json
$version = $report.version
if ($SigningKey.KeySize -lt 3072 -or $report.updatePublicKey -cne [Convert]::ToBase64String($SigningKey.ExportSubjectPublicKeyInfo())) {
    throw 'The signing key must match the update-enabled launcher build.'
}
if ($version -cnotmatch '^[1-9][0-9]*\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$' -or
    $check.packageVersion -cne $version -or $check.launcherVersion -cne $version -or
    $check.distributionVersion -cne $version -or $null -ne $check.packageRevision -or
    $report.packageMode -ne 'All' -or $report.supportedGame -cnotmatch '^[a-f0-9]{64}$') {
    throw 'Only an aligned stable release with final Setup and manual builds can be signed.'
}
function Get-ReviewedAsset([string]$Suffix, $Expected) {
    $name = "Stars-of-Destiny-$version-$Suffix"
    $path = Join-Path $packages $name
    $file = Get-Item -LiteralPath $path
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint -or $file.Length -le 0 -or $file.Length -gt 512MB) {
        throw "Invalid package file $name"
    }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($Expected.name -cne $name -or $Expected.sha256 -cne $hash -or $Expected.bytes -ne $file.Length) {
        throw "Package verification mismatch for $name"
    }
    [ordered]@{ name = $name; size = $file.Length; sha256 = $hash }
}

$files = @(
    Get-ReviewedAsset 'Setup.exe' $check.setup.installer
    Get-ReviewedAsset 'Mod-Only-Windows.zip' $check.manual
)
if ($IncludeStandalone) {
    $name = "Stars-of-Destiny-$version-Launcher-Windows.zip"
    $zip = Join-Path $packages $name
    $expected = (Get-Content -LiteralPath "$zip.sha256" -Raw).Trim()
    if ($expected -cnotmatch ('^([0-9a-f]{64})  ' + [regex]::Escape($name) + '$')) {
        throw 'Supply a reviewed standalone ZIP and checksum.'
    }
    $files += Get-ReviewedAsset 'Launcher-Windows.zip' @{ name=$name; sha256=$Matches[1]; bytes=(Get-Item -LiteralPath $zip).Length }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $entries = @($archive.Entries | Where-Object FullName -eq 'StarsOfDestiny.Launcher.exe')
        if ($entries.Count -ne 1) { throw 'Expected one standalone launcher.' }
        $stream = $entries[0].Open()
        try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($actual -ne (Get-FileHash -LiteralPath (Join-Path $root 'launcher/StarsOfDestiny.Launcher.exe')).Hash) {
            throw 'Standalone launcher differs from the release build.'
        }
    } finally { $archive.Dispose() }
}
$manifest = [ordered]@{
    schema = 'stars-update-v1'
    repository = 'suikodenrand/suikodenrando'
    version = $version
    game_sha256 = $report.supportedGame
    files = $files
}
$bytes = [Text.Encoding]::UTF8.GetBytes(($manifest | ConvertTo-Json -Depth 5))
$algorithm = [Security.Cryptography.HashAlgorithmName]::SHA256
$padding = [Security.Cryptography.RSASignaturePadding]::Pss
$signature = $SigningKey.SignData($bytes, $algorithm, $padding)
if (-not $SigningKey.VerifyData($bytes, $signature, $algorithm, $padding)) { throw 'Signature verification failed.' }
$path = Join-Path $packages 'update.json'
if ((Test-Path -LiteralPath $path) -or (Test-Path -LiteralPath "$path.sig")) {
    throw 'Existing update metadata found. Use a fresh release build.'
}
foreach ($target in @($path, "$path.sig")) {
    $content = if ($target -eq $path) { $bytes } else { $signature }
    $output = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $output.Write([byte[]]$content) }
    finally { $output.Dispose() }
}
Write-Output "Verified and signed $($files.Count) packages for v$version. No files were uploaded."
