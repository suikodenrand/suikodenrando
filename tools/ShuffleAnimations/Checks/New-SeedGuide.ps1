#requires -Version 7.0
# Use the private overlay's own managed planners. No installation or saves.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Preview,
    [Parameter(Mandatory)] [string]$Cast,
    [Parameter(Mandatory)] [string]$Examples,
    [Parameter(Mandatory)] [string]$Output
)
$ErrorActionPreference = 'Stop'
$runtime = (Resolve-Path -LiteralPath (Join-Path $Preview 'BepInEx/plugins/SuikodenRandomizer')).Path
foreach ($dll in 'SuikodenRandomizer.Core.dll','SuikodenRandomizer.Suikoden2.Core.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $runtime $dll))
}
$roster = @(Import-Csv -LiteralPath $Cast | Where-Object { $_.Eligibility -in 'lead', 'shuffle' })
$seedById = @{}
foreach ($row in Import-Csv -LiteralPath $Examples) { $seedById.Add($row.ID, $row.Seed) }
if ($roster.Count -ne 151 -or $seedById.Count -ne $roster.Count) { throw 'Incomplete example set' }

$shared = @{}
foreach ($pair in ($roster | Group-Object Name | Where-Object Count -eq 2)) {
    $ids = @($pair.Group.'Character ID' | Sort-Object)
    if ($ids[0] -notlike 'S1-*' -or $ids[1] -notlike 'S2-*') { throw "Ambiguous name $($pair.Name)" }
    $shared.Add([int]$ids[0].Substring(3), [pscustomobject]@{
        Name = $pair.Name; Other = [int]$ids[1].Substring(3); Seed = $null
    })
}
if ($shared.Count -ne 16) { throw 'Unexpected shared roster' }
$found = 0
for ($n = 1; $n -le 100000 -and $found -lt $shared.Count; $n++) {
    $seed = $n.ToString([CultureInfo]::InvariantCulture)
    $id = [SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile]::Create($seed, $true).GetDonor(8)
    $pair = $shared[[int]$id]
    if ($null -eq $pair -or $pair.Seed) { continue }
    $other = [SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile]::Create($seed, $true).GetDonor(1)
    if ($other -eq $pair.Other) { $pair.Seed = $seed; $found++ }
}
if ($found -ne 16 -or $shared[35].Seed -ne '2313' -or $shared[17].Seed -ne '8868') { throw 'Paired seed check failed' }

$actorNames = @{}
foreach ($row in $roster) { $actorNames[$row.'Character ID'] = $row.Name }
function Format-StoryCast([int]$Game, [string]$Seed, [bool]$IncludeHero, [int[]]$Roles) {
    $profile = if ($Game -eq 1) {
        [SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile]::Create($Seed, $IncludeHero)
    } else {
        [SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile]::Create($Seed, $IncludeHero)
    }
    $names = foreach ($role in $Roles) {
        $source = 'S{0}-{1:d3}' -f $Game, $role
        $dest = 'S{0}-{1:d3}' -f $Game, [int]$profile.GetDonor($role)
        if (!$actorNames.ContainsKey($dest) -or !$actorNames.ContainsKey($source)) {
            throw "No story actor for $source -> $dest"
        }
        if ($source -eq $dest) { "$($actorNames[$source]) stays" }
        else { "$($actorNames[$source]) -> $($actorNames[$dest])" }
    }
    return $names -join '  /  '
}
$nanami = Format-StoryCast 2 '1' $false @(1,18)
if ($nanami -ne 'Riou stays  /  Nanami -> Flik') { throw "Unexpected companion mapping $nanami" }
$lines = @(
    'SHUFFLE ANIMATIONS 0.4  /  PRIVATE SEED GUIDE'
    ''
    'STORY SCENES'
    ''
    'Start a new Shuffle campaign with Permanent Death off. Use the numbered'
    'seed as written. Leave opening scenes enabled and use a spare save slot.'
    'These are planner results. Each scene still needs an in-game check.'
    'The name on the left is the original role. The right is the new sprite.'
    ''
    'Seed 1 with Include Tir or Include Riou OFF'
    ('  I   ' + (Format-StoryCast 1 '1' $false @(8,1,2)))
    ('      ' + (Format-StoryCast 1 '1' $false @(6,35)))
    ('  II  ' + $nanami)
    ('      ' + (Format-StoryCast 2 '1' $false @(2,3,25)))
    'Look for the same replacement from normal walking into a story pose.'
    'In II, check Nanami in a childhood scene and when supporting Riou.'
    ''
    'Seed 2313 with Include Tir or Include Riou ON'
    ('  I   ' + (Format-StoryCast 1 '2313' $true @(8,1,2)))
    ('      ' + (Format-StoryCast 1 '2313' $true @(33,63)))
    ('  II  ' + (Format-StoryCast 2 '2313' $true @(1,18,25)))
    'Check both bodies during a carry, then look at the following walk.'
    ''
    'Seed 8868 with Include Tir or Include Riou ON'
    ('  I   ' + (Format-StoryCast 1 '8868' $true @(8,1,2)))
    ('  II  ' + (Format-StoryCast 2 '8868' $true @(1,18,2)))
    'Compare arm contact, the cape and each foot against seed 2313.'
    ''
    'Additional Suikoden II carry checks with Include Riou ON'
    ('  2      ' + (Format-StoryCast 2 '2' $true @(1,18)))
    ('  446    ' + (Format-StoryCast 2 '446' $true @(1,18)))
    ('  6765   ' + (Format-StoryCast 2 '6765' $true @(1,18)))
    'Compare a changed rider, the original pair and a direct exchange.'
    ''
    'LEAD MOVEMENT'
    ''
    'Use a new Shuffle game. Turn Permanent Death off, include Tir or Riou'
    'in character shuffle, then enter the seed exactly. Use a spare save slot.'
    'Loading an existing campaign keeps its earlier character assignment.'
    ''
    'SAME CHARACTER IN BOTH GAMES'
    ''
    'Try Viktor (2313) to compare hands and boots. Try Flik (8868) for the cape.'
    'Each game uses its own artwork.'
    ''
    'Character                 Seed'
    '------------------------  -----'
    foreach ($pair in ($shared.Values | Sort-Object Name)) { '{0,-24}  {1}' -f $pair.Name,$pair.Seed }
    foreach ($game in 1,2) {
        ''
        if ($game -eq 1) { 'SUIKODEN I  /  TIR' } else { 'SUIKODEN II  /  RIOU' }
        ''
        'Character                 Seed    Actor ID'
        '------------------------  ------  --------'
        foreach ($row in ($roster | Where-Object { $_.'Character ID' -like "S$game-*" } | Sort-Object Name)) {
            $tag = $row.'Character ID'
            $seed = $seedById[$tag]
            if ($seed -notmatch '^[1-9][0-9]*$') { throw "Missing seed $tag" }
            $actual = if ($game -eq 1) {
                [SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile]::Create($seed, $true).GetDonor(8)
            } else {
                [SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile]::Create($seed, $true).GetDonor(1)
            }
            if ($actual -ne [int]$tag.Substring(3)) { throw "Wrong donor for $tag on $seed" }
            $suffix = if ($row.Eligibility -eq 'lead') { '  (original hero)' } else { '' }
            '{0,-24}  {1,-6}  {2}{3}' -f $row.Name,$seed,$tag,$suffix
        }
    }
)
[IO.File]::WriteAllLines([IO.Path]::GetFullPath($Output), [string[]]$lines, [Text.UTF8Encoding]::new($false))
Write-Output "Matched $($seedById.Count) individual roles and $found cross-game seeds against the packaged planners."
