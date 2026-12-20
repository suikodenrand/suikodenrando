#requires -Version 7.0
# Local scene viewer presets, produced with the DLLs in the verified overlay.
# No campaign, profile, game path or user settings required.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Preview,
    [Parameter(Mandatory)] [string]$Atlas
)
$ErrorActionPreference='Stop'
$runtime=(Resolve-Path -LiteralPath "$Preview/BepInEx/plugins/SuikodenRandomizer").Path
foreach ($file in 'SuikodenRandomizer.Core.dll','SuikodenRandomizer.Suikoden2.Core.dll'){
    [void][Reflection.Assembly]::LoadFrom("$runtime/$file")
}
$cast=Import-Csv -LiteralPath "$Atlas/Index/Cast.csv"
$all=[ordered]@{}
$examples=[ordered]@{}
foreach ($game in 1,2) {
    $rows=@($cast | Where-Object { $_.'Character ID' -like "S$game-*" -and $_.Eligibility -in 'lead','shuffle','large' })
    $hero=if ($game -eq 1) { 8 } else { 1 }
    $profiles=[ordered]@{}
    $seeds=if ($game -eq 1) { '1','2313','8868' } else { '1','2313','8868','2','446','6765' }
    $roles=@{}
    foreach ($r in $rows){$roles.Add([int]$r.'Character ID'.Substring(3),$r)}
    $expected=if ($game -eq 1) { 76 } else { 79 }
    if ($roles.Count -ne $expected) { throw "Unknown roster in Suikoden $game" }
    foreach ($seed in $seeds) {
        $include=$seed -ne '1'
        $plan=if ($game -eq 1) {
            [SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile]::Create($seed,$include)
        } else {
            [SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile]::Create($seed,$include)
        }
        $map=[ordered]@{}
        $seen=[Collections.Generic.HashSet[int]]::new()
        foreach ($role in $roles.Keys | Sort-Object) {
            $actor=if ($role -eq $hero -and !$include) { $role } else { [int]$plan.GetDonor($role) }
            if (!$roles.ContainsKey($actor) -or !$seen.Add($actor) -or $roles[$actor].Slots -ne $roles[$role].Slots) {
                throw "Inconsistent assignment in game $game, seed $seed, role $role"
            }
            $map["$role"]=$actor
        }
        $profiles[$seed]=[ordered]@{include=$include;map=$map}
        Write-Output "S$game seed $seed has $($seen.Count) unique assignments"
    }
    $all["$game"]=$profiles
    # Seed 1 is already the locked-protagonist example. Try the remaining
    # numeric seeds with the protagonist included, keeping every partner
    # from the same plan. Local reference only, no game files or settings.
    $idx=[int[]]@($roles.Keys | Sort-Object)
    $last=$idx[-1]
    $candidates=[ordered]@{}
    $tested=@{}
    foreach($role in $idx){$tested[$role]=[Collections.Generic.HashSet[int]]::new()}
    # The extra seeds put the exact manual example pairs on the same
    # stage. Validate against the active planners to detect future drift.
    $spot=if($game -eq 1){
        @{4613=@(63,0,33,35);7051=@(63,17,33,35);9066=@(17,35,45,2)}
    }else{
        @{649=@(64,79,65,26);776=@(18,26,1,47);818=@(18,47,1,26);4852=@(64,26,65,79);
          7452=@(18,26,1,2);8640=@(18,2,1,26);23471=@(18,26,1,1)}
    }
    foreach($n in @((2..1600)+@($spot.Keys | Where-Object {$_ -gt 1600} | Sort-Object))){
        $seed=$n.ToString([Globalization.CultureInfo]::InvariantCulture)
        $plan=if($game -eq 1){
            [SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile]::Create($seed,$true)
        }else{
            [SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile]::Create($seed,$true)
        }
        $actors=[int[]]::new($last+1)
        [Array]::Fill[int]($actors,-1)
        $seen=[Collections.Generic.HashSet[int]]::new()
        foreach($role in $idx){
            $actor=[int]$plan.GetDonor($role)
            if(!$roles.ContainsKey($actor) -or !$seen.Add($actor) -or $roles[$role].Slots -ne $roles[$actor].Slots){
                throw "Unexpected assignment in game $game seed $n for $role"
            }
            if($profiles.Contains($seed) -and [int]$profiles[$seed].map["$role"] -ne $actor){throw "Seed $n data mismatch"}
            [void]$tested[$role].Add($actor)
            $actors[$role]=$actor
        }
        if($spot.ContainsKey($n)){
            $ids=$spot[$n]
            if($actors[$ids[0]] -ne $ids[1] -or $actors[$ids[2]] -ne $ids[3]){throw "Changed story example $n in game $game"}
        }
        $candidates[$seed]=$actors
    }
    foreach($role in $idx){
        foreach($actor in $idx){
            if($roles[$role].Slots -eq $roles[$actor].Slots -and !$tested[$role].Contains($actor)){
                throw "No example in game $game for role $role to actor $actor"
            }
        }
    }
    $examples["$game"]=$candidates
    Write-Output "S$game checked $($candidates.Count) full casts, all compatible pairs found."
}
$js="window.STORY_SEEDS="+($all | ConvertTo-Json -Depth 7 -Compress)+";"
$js+="`nwindow.STORY_MATCHES="+($examples | ConvertTo-Json -Depth 6 -Compress)+";`n"
[IO.File]::WriteAllText("$Atlas/Story/seeds.js",$js,[Text.UTF8Encoding]::new($false))
