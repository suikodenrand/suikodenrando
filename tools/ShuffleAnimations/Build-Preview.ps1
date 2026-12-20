#requires -Version 7.0
# Packages only this private test overlay. The game path is an interop
# reference directory. No installation, game startup or signing commands.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$GamePath,
    [Parameter(Mandatory)] [string]$Atlas,
    [Parameter(Mandatory)] [string]$ArrowMedia,
    [Parameter(Mandatory)] [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GamePath).Path
$hero = (Resolve-Path -LiteralPath $Atlas).Path
$media = (Resolve-Path -LiteralPath $ArrowMedia).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path -LiteralPath $out) -or $out.StartsWith($game + '\',[StringComparison]::OrdinalIgnoreCase) -or
    $out.StartsWith($hero + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Use a fresh output folder outside the game and atlas.' }
if ((Get-FileHash -LiteralPath "$game/GameAssembly.dll").Hash -ne 'e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a') {
    throw 'This build needs the matching game version.'
}
$pre = Join-Path $out 'preview'
$plugins = Join-Path $pre 'BepInEx/plugins'
$runtime = Join-Path $plugins 'SuikodenRandomizer'
$notices = Join-Path $pre 'StarsOfDestiny Launcher'
$art = Join-Path $out 'payload'
$pwsh = (Get-Process -Id $PID).Path
[void][IO.Directory]::CreateDirectory($runtime)
[void][IO.Directory]::CreateDirectory($notices)
function Invoke-PreviewCheck([string]$Name, [string]$Program, [string[]]$Arguments) {
    Write-Host "Running $Name"
    & $Program @Arguments *> "$out/$Name.log"
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath "$out/$Name.log" -Tail 20
        throw "Failed at $Name. Review $out/$Name.log."
    }
}
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $tracker = (Resolve-Path -LiteralPath 'artifacts/inputs/StarsOfDestiny-PopTracker.zip').Path
    $private = @('-c','Release','-m:1','-p:StarsPrivatePlaytest=true')
    $assets = "-p:PreviewArt=$art"
    Invoke-PreviewCheck inputs python @('-B','eng/check_inputs.py')
    Invoke-PreviewCheck prepare node @("$PSScriptRoot/prepare.cjs",$hero,$art)
    Invoke-PreviewCheck packed node @("$PSScriptRoot/Checks/verify-packed.cjs",$hero,$art)
    Invoke-PreviewCheck story node @("$PSScriptRoot/prepare-story.cjs",$hero,$art)
    Invoke-PreviewCheck story-qa node @("$PSScriptRoot/Checks/verify-story.cjs",$hero,$art)
    Invoke-PreviewCheck holds node @("$PSScriptRoot/Checks/compare-holds.cjs",$hero,$art)
    Invoke-PreviewCheck runtime dotnet (@('build','src/SuikodenRandomizer.Unified/SuikodenRandomizer.Unified.csproj') + $private +
        @("-p:GamePath=$game","-p:PublicArrowMediaDirectory=$media",'-p:Version=1.1.0'))
    foreach ($name in 'SuikodenRandomizer','SuikodenRandomizer.Core','SuikodenRandomizer.Shared','SuikodenRandomizer.Suikoden2.Core') {
        Copy-Item -LiteralPath "src/SuikodenRandomizer.Unified/bin/Release/public-arrow-pickup/$name.dll" -Destination $runtime
    }
    Invoke-PreviewCheck plugin dotnet (@('build',"$PSScriptRoot/ShuffleAnimations.csproj") + $private + @("-p:GamePath=$game",$assets))
    Copy-Item -LiteralPath "$PSScriptRoot/bin/Release/net6.0/ShuffleAnimations.dll" -Destination $plugins
    Invoke-PreviewCheck launcher dotnet (@('publish','src/StarsOfDestiny.Launcher/StarsOfDestiny.Launcher.csproj') + $private +
        @('-r','win-x64','--self-contained','true','-p:RuntimeFrameworkVersion=10.0.14',"-p:PopTrackerPackPath=$tracker",'-o',"$out/launcher"))
    Copy-Item -LiteralPath "$out/launcher/StarsOfDestiny.Launcher.exe" -Destination $pre
    Copy-Item -Path "$out/launcher/dotnet10-*.txt" -Destination $notices
    Copy-Item -LiteralPath 'LICENSE' -Destination "$pre/LICENSE.txt"
    Copy-Item -LiteralPath "$PSScriptRoot/TESTING.txt" -Destination $pre

    Invoke-PreviewCheck checks-build dotnet (@('build',"$PSScriptRoot/Checks/Checks.csproj") + $private + @($assets))
    $checks = "$PSScriptRoot/Checks/bin/Release/net10.0/Checks.dll"
    Invoke-PreviewCheck staged dotnet @($checks,$plugins,$art,"$out/examples.csv")
    Invoke-PreviewCheck seeds $pwsh @('-NoProfile','-File',"$PSScriptRoot/Checks/New-SeedGuide.ps1",
        '-Preview',$pre,'-Cast',"$hero/Index/Cast.csv",'-Examples',"$out/examples.csv",'-Output',"$pre/SEEDS.txt")
    foreach ($suite in 'SuikodenRandomizer.Gsd1ShuffleMovement.Tests','SuikodenRandomizer.Suikoden2.NpcAdapters.Tests',
        'SuikodenRandomizer.Unified.Metadata.Tests','Suikoden2.NativeContracts') {
        Invoke-PreviewCheck "$suite-build" dotnet @('build',"tests/$suite",'-c','Release','-m:1')
    }
    Invoke-PreviewCheck s1 dotnet @('tests/SuikodenRandomizer.Gsd1ShuffleMovement.Tests/bin/Release/net10.0/SuikodenRandomizer.Gsd1ShuffleMovement.Tests.dll','--atlas',$hero)
    Invoke-PreviewCheck s2 $pwsh @('-NoProfile','-File',"$PSScriptRoot/Checks/Verify-S2Movement.ps1",'-Atlas',$hero)
    Invoke-PreviewCheck interop dotnet @('build','tests/SuikodenRandomizer.Suikoden2.NpcSprites.Tests/InteropCompile/InteropCompile.csproj',
        '-c','Release','-m:1',"-p:BepInExPath=$game/BepInEx",'-p:StarsPrivatePlaytest=true')
    Invoke-PreviewCheck package $pwsh @('-NoProfile','-File',"$PSScriptRoot/Checks/Pack-Overlay.ps1",'-Directory',$out)
    $verified = Join-Path $out 'verified/BepInEx/plugins'
    $combined = Join-Path $verified 'SuikodenRandomizer/SuikodenRandomizer.dll'
    Invoke-PreviewCheck extracted dotnet @($checks,$verified,$art)
    Invoke-PreviewCheck metadata dotnet @('tests/SuikodenRandomizer.Unified.Metadata.Tests/bin/Release/net10.0/SuikodenRandomizer.Unified.Metadata.Tests.dll',
        $combined,"$out/verified-meta.json",$media)
    Invoke-PreviewCheck native dotnet @('tests/Suikoden2.NativeContracts/bin/Release/net10.0/Suikoden2.NativeContracts.dll',
        "$game/BepInEx/interop/GSD2.dll",$combined,'--unified')
    Get-Content -LiteralPath "$out/package.log"
}
finally { Pop-Location }
