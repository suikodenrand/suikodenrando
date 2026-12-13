#Requires -Version 7.4
param([string]$Folder)
$ErrorActionPreference = 'Stop'
$sign = Join-Path $PSScriptRoot '../../packaging/Sign-Update.ps1'
$packages = Join-Path $Folder 'packages'
$null = New-Item -ItemType Directory -Path $packages
$version = '1.0.10'
function New-TestFile([string]$Name, [string]$Content) {
    $path = Join-Path $packages $Name
    [IO.File]::WriteAllText($path, $Content)
    @{ name = $Name; bytes = (Get-Item -LiteralPath $path).Length; sha256 = (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() }
}
$rsa = [Security.Cryptography.RSA]::Create(3072)
try {
    $key = [Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo())
    $report = @{ version=$version; supportedGame='e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a'
        updatePublicKey=$key; packageMode='All' }
    $report | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Folder 'release-build.json')
    $setup = New-TestFile "Stars-of-Destiny-$version-Setup.exe" 'inert setup test fixture'
    $manual = New-TestFile "Stars-of-Destiny-$version-Mod-Only-Windows.zip" 'inert manual ZIP fixture'
    @{ packageVersion=$version; launcherVersion=$version; distributionVersion=$version; packageRevision=$null
        setup=@{ installer=$setup }; manual=$manual } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $packages 'build-verification.json')
    $path = Join-Path $packages $setup.name
    [IO.File]::AppendAllText($path, 'changed')
    $rejected = $false
    try { & $sign -BuildDirectory $Folder -SigningKey $rsa }
    catch { if ($_.Exception.Message -notlike 'Package verification mismatch*') { throw }; $rejected=$true }
    if (-not $rejected) { throw 'Signed a modified package.' }
    [IO.File]::WriteAllText($path, 'inert setup test fixture')
    & $sign -BuildDirectory $Folder -SigningKey $rsa
    [IO.File]::WriteAllText((Join-Path $Folder 'public.txt'), $key)
} finally { $rsa.Dispose() }
