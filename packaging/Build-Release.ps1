#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$Dotnet = 'dotnet',
    [string]$Python = 'python',
    [string]$OutputDirectory,
    [ValidateSet('Binaries', 'Manual', 'Setup', 'All')][string]$PackageMode = 'Binaries',
    [string]$MakeNsis,
    [string]$DependenciesDirectory,
    [string]$PopTrackerPackPath,
    [string]$PublicArrowMediaDirectory,
    [string]$SourceCommit,
    [Alias('LocalShuffleAnimationArt')][string]$ShuffleAnimationArt,
    [string]$UpdatePublicKey,
    [switch]$DownloadDependencies,
    [switch]$StageOnly
)
$ErrorActionPreference = 'Stop'
function Get-Sha256([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try {
        ([BitConverter]::ToString($algorithm.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
    } finally {
        $algorithm.Dispose()
        $stream.Dispose()
    }
}
$repo = Split-Path -Parent $PSScriptRoot
$callerLocation = $ExecutionContext.SessionState.Path
$game = $callerLocation.GetUnresolvedProviderPathFromPSPath($GamePath)
if (-not $OutputDirectory) {
    $buildFolder = 'artifacts/1.1.0'
    $OutputDirectory = Join-Path $repo $buildFolder
}
$output = $callerLocation.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($output -eq $game -or $output.StartsWith($game.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Build output must be outside the game installation.'
}
if (-not $DependenciesDirectory) { $DependenciesDirectory = Join-Path $output 'dependencies' }
$DependenciesDirectory = $callerLocation.GetUnresolvedProviderPathFromPSPath($DependenciesDirectory)
if ($MakeNsis) { $MakeNsis = $callerLocation.GetUnresolvedProviderPathFromPSPath($MakeNsis) }
$tracker = @()
if ($UpdatePublicKey) {
    # Base64 DER SubjectPublicKeyInfo only. Never embed a signing key.
    $rsa = [Security.Cryptography.RSA]::Create()
    try {
        $keyBytes = [Convert]::FromBase64String($UpdatePublicKey)
        $consumed = 0
        $rsa.ImportSubjectPublicKeyInfo($keyBytes, [ref]$consumed)
        if ($consumed -ne $keyBytes.Length -or $rsa.KeySize -lt 3072 -or
            [Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo()) -cne $UpdatePublicKey) {
            throw 'Supply a base64 RSA public key of at least 3072 bits.'
        }
    } finally { $rsa.Dispose() }
    $tracker += "-p:UpdatePublicKey=$UpdatePublicKey"
}
if ($PopTrackerPackPath) {
    $pack = (Resolve-Path -LiteralPath $PopTrackerPackPath).ProviderPath
    $tracker += "-p:PopTrackerPackPath=$pack"
}
if ($PackageMode -in @('Setup', 'All') -and -not $StageOnly -and -not $MakeNsis) {
    throw 'Building the setup needs -MakeNsis, or -StageOnly for staging qualification.'
}
$expectedGame = 'e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a'
$assembly = Join-Path $game 'GameAssembly.dll'
if (-not (Test-Path -LiteralPath $assembly -PathType Leaf) -or (Get-Sha256 $assembly) -ne $expectedGame) {
    throw 'The supported game build is required; see BUILDING.md.'
}
foreach ($name in @('GSD1.dll', 'GSD2.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $game "BepInEx/interop/$name") -PathType Leaf)) {
        throw "First run BepInEx to generate local interop references: $name is missing."
    }
}
function Invoke-Dotnet([string[]]$Arguments) {
    & $Dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet command failed with exit code $LASTEXITCODE." }
}
if ($PackageMode -ne 'Binaries' -and -not $ShuffleAnimationArt) {
    $ShuffleAnimationArt = Join-Path $repo 'artifacts/inputs/ShuffleAnimations'
}
if ($ShuffleAnimationArt) {
    if (-not (Test-Path -LiteralPath $ShuffleAnimationArt -PathType Container)) {
        throw 'Setup and Mod-Only require the prepared Shuffle Animations 0.4.2 atlas. See -ShuffleAnimationArt in BUILDING.md.'
    }
    $atlas = (Resolve-Path -LiteralPath $ShuffleAnimationArt).ProviderPath
}
$media = @()
$runtimeBin = 'src/SuikodenRandomizer.Unified/bin/Release'
if ($PublicArrowMediaDirectory) {
    $approved = (Resolve-Path -LiteralPath $PublicArrowMediaDirectory).ProviderPath
    $pins = @{
        '10arrows.png' = 'aecc1dc232bcf5e8814e58a862436cff0bbb533d5f1e750058e0a0134283959c'
        'item_fanfare.wav' = 'def64b05c21cff6d78ab0c19bcc76f983ad312b1214a0d9af390c4c7d54bfc9d'
    }
    foreach ($name in $pins.Keys) {
        $path = Join-Path $approved $name
        if ((Get-Sha256 $path) -ne $pins[$name]) { throw "Public pickup resource checksum mismatch: $name" }
    }
    $media = @("-p:PublicArrowMediaDirectory=$approved")
    $runtimeBin += '/public-arrow-pickup'
} elseif ($PackageMode -ne 'Binaries') {
    throw 'Supply -PublicArrowMediaDirectory containing both approved pickup resources.'
}
$runtime = Join-Path $output 'runtime'
$launcher = Join-Path $output 'launcher'
$editor = Join-Path $output 'editor'
foreach ($publish in @($launcher, $editor)) {
    if ((Test-Path -LiteralPath $publish) -and (Get-ChildItem -LiteralPath $publish -Force | Select-Object -First 1)) {
        throw "Choose a fresh build output directory. Stale publish files may be present in $publish."
    }
}
New-Item -ItemType Directory -Path $runtime,$launcher -Force | Out-Null
Push-Location $repo
try {
    if ((& $Dotnet --version).Trim() -ne '10.0.403') { throw 'Use the .NET SDK version pinned in global.json: 10.0.403.' }
    $common = @('-c', 'Release', '--disable-build-servers', '-m:1', '-p:BuildInParallel=false', '-p:RestoreDisableParallel=true', '-p:NuGetAudit=false')
    Invoke-Dotnet (@('build', 'src/SuikodenRandomizer.Unified/SuikodenRandomizer.Unified.csproj',
        '-p:Version=1.1.0', "-p:GamePath=$game") + $media + $common)
    foreach ($name in @('SuikodenRandomizer.dll', 'SuikodenRandomizer.Core.dll', 'SuikodenRandomizer.Suikoden2.Core.dll', 'SuikodenRandomizer.Shared.dll')) {
        Copy-Item -LiteralPath (Join-Path $repo "$runtimeBin/$name") -Destination (Join-Path $runtime $name)
    }
    if ($ShuffleAnimationArt) {
        Invoke-Dotnet (@('build', 'tools/ShuffleAnimations/ShuffleAnimations.csproj',
            "-p:GamePath=$game", "-p:PreviewArt=$atlas") + $common)
        $compiled = Join-Path $repo 'tools/ShuffleAnimations/bin/Release/net6.0/ShuffleAnimations.dll'
        Copy-Item -LiteralPath $compiled -Destination (Join-Path $runtime 'ShuffleAnimations.dll')
    }
    Invoke-Dotnet (@('publish', 'src/StarsOfDestiny.Launcher/StarsOfDestiny.Launcher.csproj',
        '-r', 'win-x64', '--self-contained', 'true', '-o', $launcher,
        '-p:RuntimeFrameworkVersion=10.0.14') + $tracker + $common)
    Invoke-Dotnet (@('publish', 'src/StarsOfDestiny.DialogueEditor/StarsOfDestiny.DialogueEditor.csproj',
        '-r', 'win-x64', '--self-contained', 'true', '-o', $editor,
        '-p:RuntimeFrameworkVersion=10.0.14') + $common)
    $editorExe = 'StarsOfDestiny.DialogueEditor.exe'
    Copy-Item -LiteralPath (Join-Path $editor $editorExe) -Destination (Join-Path $launcher $editorExe)
    foreach ($name in @('dotnet10-Core-LICENSE.txt', 'dotnet10-Core-THIRD-PARTY-NOTICES.txt', 'dotnet10-WindowsDesktop-LICENSE.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $launcher $name) -PathType Leaf)) { throw "Missing published runtime notice: $name" }
    }
    if ($PackageMode -ne 'Binaries') {
        $mode = $PackageMode.ToLowerInvariant()
        $arguments = @((Join-Path $PSScriptRoot 'release/build.py'), '--mode', $mode,
            '--runtime-dir', $runtime, '--launcher-dir', $launcher,
            '--dotnet', $Dotnet, '--dependencies', $DependenciesDirectory,
            '--output', (Join-Path $output 'packages'))
        if ($MakeNsis) { $arguments += @('--makensis', $MakeNsis) }
        if ($SourceCommit) { $arguments += @('--runtime-source-commit', $SourceCommit, '--launcher-source-commit', $SourceCommit) }
        if ($DownloadDependencies) { $arguments += '--download-dependencies' }
        if ($StageOnly) { $arguments += '--stage-only' }
        if ($UpdatePublicKey) { $arguments += '--update-receipts' }
        & $Python @arguments
        if ($LASTEXITCODE -ne 0) { throw "Release packaging failed with exit code $LASTEXITCODE." }
    }
    $report = [ordered]@{version='1.1.0'; packageMode=$PackageMode; runtime=$runtime;
        launcher=$launcher; sourceCommit=$SourceCommit; gameModified=$false; published=$false}
    if ($ShuffleAnimationArt) {
        $report['shuffleAnimations'] = '0.4.2'
        $report['shuffleAnimationsSha256'] = Get-Sha256 (Join-Path $runtime 'ShuffleAnimations.dll')
    }
    if ($UpdatePublicKey) {
        $report.updatePublicKey = $UpdatePublicKey
        $report.supportedGame = $expectedGame
    }
    [IO.File]::WriteAllText((Join-Path $output 'release-build.json'), ($report | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Write-Output "Built Stars of Destiny 1.1.0 in $output"
} finally { Pop-Location }
