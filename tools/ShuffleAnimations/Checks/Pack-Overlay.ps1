#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
$out = (Resolve-Path -LiteralPath $Directory).Path
$pre = (Resolve-Path -LiteralPath (Join-Path $out 'preview')).Path
$archive = Join-Path $out 'StarsOfDestiny-Shuffle-Animations-0.4.2-Local-win-x64.zip'
$verify = Join-Path $out 'verified'
foreach ($path in $archive,"$archive.sha256",$verify) {
    if (Test-Path -LiteralPath $path) { throw "Use a new output directory. Already present at $path" }
}
$files = @(
    'BepInEx/plugins/ShuffleAnimations.dll'
    'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Core.dll'
    'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.dll'
    'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Shared.dll'
    'BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Suikoden2.Core.dll'
    'LICENSE.txt'
    'SEEDS.txt'
    'StarsOfDestiny Launcher/dotnet10-Core-LICENSE.txt'
    'StarsOfDestiny Launcher/dotnet10-Core-THIRD-PARTY-NOTICES.txt'
    'StarsOfDestiny Launcher/dotnet10-WindowsDesktop-LICENSE.txt'
    'StarsOfDestiny.Launcher.exe'
    'TESTING.txt'
)
$all = $files + 'SHA256SUMS.txt'
$utf8 = [Text.UTF8Encoding]::new($false)
function Get-OverlayHashes([string] $root) {
    foreach ($rel in $files) {
        $file = Get-Item -LiteralPath (Join-Path $root $rel)
        if ($file.Length -le 0 -or $file.LinkType) { throw "Unexpected file $rel" }
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash.ToLowerInvariant()
        "$hash  $rel"
    }
}
$lines = @(Get-OverlayHashes $pre)
[IO.File]::WriteAllLines((Join-Path $pre 'SHA256SUMS.txt'), [string[]]$lines, $utf8)
$actual = @(Get-ChildItem -LiteralPath $pre -Recurse -File -Force | ForEach-Object {
    [IO.Path]::GetRelativePath($pre,$_.FullName).Replace('\','/')
})
if (Compare-Object $all $actual -CaseSensitive) { throw 'Unexpected preview inventory' }

$pending = "$archive.partial"
$writer = [IO.Compression.ZipFile]::Open($pending,'Create')
try {
    foreach ($rel in $all) {
        $member = $writer.CreateEntry($rel,[IO.Compression.CompressionLevel]::Optimal)
        $member.LastWriteTime = [DateTimeOffset]::new(2026,12,17,0,0,0,[TimeSpan]::Zero)
        $data = [IO.File]::OpenRead((Join-Path $pre $rel))
        try {
            $entry = $member.Open()
            try { $data.CopyTo($entry) } finally { $entry.Dispose() }
        }
        finally { $data.Dispose() }
    }
}
finally { $writer.Dispose() }
$reader = [IO.Compression.ZipFile]::OpenRead($pending)
try {
    if ($reader.Entries.Count -ne $all.Count -or (Compare-Object $all $reader.Entries.FullName -CaseSensitive)) {
        throw 'Unexpected archive inventory'
    }
    [void][IO.Directory]::CreateDirectory($verify)
    foreach ($rel in $all) {
        $target = Join-Path $verify $rel
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($reader.GetEntry($rel),$target,$false)
        if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath (Join-Path $pre $rel)).Hash) {
            throw "Verification failed for $rel"
        }
    }
}
finally { $reader.Dispose() }
if (Compare-Object (Get-Content -LiteralPath (Join-Path $verify 'SHA256SUMS.txt')) @(Get-OverlayHashes $verify) -SyncWindow 0) {
    throw 'Checksum manifest verification failed'
}
[IO.File]::Move($pending,$archive)
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$archive.sha256", "$hash  $([IO.Path]::GetFileName($archive))" + [Environment]::NewLine, $utf8)
Write-Output "$($all.Count) allowed files packed, extracted and verified. $((Get-Item -LiteralPath $archive).Length) bytes."
Write-Output "$hash  $archive"
