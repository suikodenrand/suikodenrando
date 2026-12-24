# Read-only evidence. Run in a fresh PowerShell 7 process on Windows.
# Build the production-linked NPC adapter harness first. No game is opened.
# The script reads the export metadata, checks against Takes and exercises
# the actual linked C# assembly with controlled native doubles in memory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Atlas,
    [string]$TestBin = "$PSScriptRoot/../../../tests/SuikodenRandomizer.Suikoden2.NpcAdapters.Tests/bin/Release/net10.0"
)
$ErrorActionPreference = 'Stop'
$hero = (Resolve-Path -LiteralPath $Atlas).Path
$catalogPath = (Resolve-Path -LiteralPath "$PSScriptRoot/../../../src/SuikodenRandomizer.Core/Suikoden2/Gsd2CharacterCatalog.cs").Path
$TestBin = (Resolve-Path -LiteralPath $TestBin).Path
$native = [Reflection.Assembly]::LoadFrom("$TestBin/FakeNative.dll")
$assembly = [Reflection.Assembly]::LoadFrom("$TestBin/SuikodenRandomizer.Suikoden2.NpcAdapters.Tests.dll")
$type = $assembly.GetType('SuikodenRandomizer.Suikoden2Plugin.Gsd2NpcDirectionAdapters', $true)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$enable = $type.GetMethod('EnableAtlasTiming',$flags)
$getWalk = $type.GetMethod('PlayerWalk',$flags)
$getDash = $type.GetMethod('Dash',$flags)
$enable.Invoke($null,@())
$json = [System.Text.Json.JsonSerializerOptions]::new()
$json.IncludeFields = $true
$format = $native.GetType('OPD_DATA',$true)
Push-Location -LiteralPath $hero
try {
    $sample = @'
const assert=require("node:assert/strict"), fs=require("node:fs");
const {Source}=require("./src/cel.cjs"), {read}=require("./src/atlas.cjs");
const src=new Source(), editions=read("editions");
const roles=src.q.cast.filter(a=>a.game===2&&a.pool==="shuffle");
const catalog=fs.readFileSync(process.argv[2],"utf8");
const expected=[...catalog.matchAll(/new Gsd2Character\((\d+), "[^"]*", 1\)/g)]
    .map(t=>Number(t[1])).filter(id=>id>=2&&id<=79);
assert.deepEqual(roles.map(r=>r.id).sort((a,b)=>a-b),expected);
const result=[];
let page0=0, walk=0, dash=0, hold=0, checked=0;
for(const a of roles){
    const o=src.d.ops[a.field],takes=JSON.parse(fs.readFileSync(editions[a.tag].folder+"/Takes.json"));
    assert.equal(takes.actor,a.tag);assert.equal(takes.field,a.field);
    for(const bank of [964,965]){
        const k=src.byId.get(bank),group=takes.groups[k];
        assert.equal(group.bank,bank);
        const actual=Object.keys(group.patterns).map(Number);
        const target=Array.from({length:bank===964?16:48},(_,j)=>bank===964?j+12:j);
        assert.deepEqual(actual,target);
        for(const p of actual){
            const pose=group.patterns[p];
            const page=takes.pages[pose.page];
            assert(page&&pose.crop[2]>0&&pose.crop[3]>0);
            if(bank===965||p>=16){assert.equal(pose.page,0);page0++}
            if(bank===965)dash++;else walk++;
        }
        if(bank===964){
            const native=o.sequences.slice(0,4).flatMap(row=>row.timer_table.slice(0,3).map(t=>t.pattern_no));
            assert.deepEqual(group.holds,native);hold+=native.length;
        }
    }
    for(const [key,g] of Object.entries(takes.groups))for(const [p,rec] of Object.entries(g.patterns)){
        const parts=src.d.ops[key].patterns[p].obj_table;
        assert(parts[rec.slot]&&[0,2].includes(parts[rec.slot].flag));
        assert(!rec.keep.includes(rec.slot));
        for(const [slot,v] of Object.entries(rec.tweaks||{})){
            if(v!==false)assert(rec.keep.includes(Number(slot)));
        }
        checked++;
    }
    const record={id:o.code,name:o.name,path:o.kind,anime_kazu:o.n,pattern_kazu:o.p,
        anime_table:o.sequences,pattern_table:o.patterns.map(x=>({...x,isOverriteBlendMode:!!x.isOverriteBlendMode}))};
    result.push({actor:a.id,record:JSON.stringify(record)});
}
const orig={};
for(const id of [964,965])orig["m"+id]=src.d.ops[src.byId.get(id)].sequences.map(v=>v.timer_table.map(t=>[t.pattern_no,t.timer]));
console.log(JSON.stringify({entries:result,...orig,page0,walk,dash,hold,checked}));
'@ | node - $catalogPath | ConvertFrom-Json -Depth 10
    if ($LASTEXITCODE -ne 0 -or $sample.entries.Count -ne 74) { throw 'Export or assignment coverage failed.' }
} finally {
    Pop-Location
}
$actors = $rows = $read = $replacement = $card = $intro = $parts = $maximum = 0
$pointers = [Collections.Generic.HashSet[long]]::new()
$codes = [Collections.Generic.HashSet[string]]::new()
foreach ($item in $sample.entries) {
    $actor = $item.actor
    $source = [System.Text.Json.JsonSerializer]::Deserialize([string]$item.record,$format,$json)
    $source.atlas = [NativeObject]::new()
    $walk = $getWalk.Invoke($null,@($source))
    if (!$walk) { throw "Rejected donor $actor" }
    $dash = $getDash.Invoke($null,@($walk,$null))
    $width = if ($actor -in 26,42) { 4 } else { 3 }
    if ($walk.pattern_kazu -ne (8*$width+4) -or $dash.pattern_kazu -ne 48) { throw "Unexpected bank size for actor $actor" }
    # Shiro's native 1,2,3,0 cycle differs from Gadget's 0,1,2,3.
    $phases = if ($actor -eq 26) { @(1,0,1,2) } else { @(0,1,2,1) }
    $actors++
    if (!$codes.Add($source.id)) { throw "Duplicate bank ID for actor $actor" }
    foreach ($bank in @($walk,$dash)) {
        if ($bank.anime_kazu -ne 19 -or !$pointers.Add($bank.Pointer.ToInt64()) -or
            $bank.Pointer -eq $source.Pointer -or $bank.id -ne $source.id -or $bank.path -ne 'person') {
            throw "Invalid detached identity $actor $($bank.name)"
        }
        $running = $bank.Pointer -eq $dash.Pointer
        for ($i=0; $i -lt 19; $i++) {
            $rows++
            $list = $bank.anime_table[$i].timer_table
            $count = if ($running) { $sample.m965[$i].Count } else { $sample.m964[$i].Count }
            if ($list.Count -ne $count) { throw "Unexpected timeline $actor $i" }
            for ($j=0; $j -lt $list.Count; $j++) {
                $entry = $list[$j]
                $raw = $entry.pattern_no
                $ticks = $entry.timer
                if ($raw -lt 0 -or $raw -ge $bank.pattern_kazu) { throw "Bounds $actor $i $j" }
                $m = $bank.pattern_table[$raw]
                $parts += $m.obj_table.Count
                $maximum = [Math]::Max([int]$maximum,[int]$m.obj_table.Count)
                if ($m.obj_table.Count -lt 1 -or $m.obj_table.Count -gt 3) { throw "Parts $actor $i $j" }
                $read++
                $key = $raw
                if (!$running) {
                    if ($i -lt 8) {
                        $original = $source.anime_table[$i%4].timer_table[($j+2*[int]($i -ge 4))%4]
                        if ($raw -ne $original.pattern_no -or $ticks -ne $original.timer) { throw "Cardinal $actor $i $j" }
                        $card++
                        continue
                    }
                    if ($i -eq 8 -and $j -eq 0) {
                        if ($raw -ne $source.anime_table[0].timer_table[1].pattern_no -or $ticks -ne 8) { throw "Script hold $actor" }
                        $intro++
                        continue
                    }
                    if ($i -le 10) { $key = 12+$raw-4*$width }
                    else {
                        $q = $raw-4*$width-4
                        if ($q -lt 0) { throw "Diagonal $actor $i $j" }
                        $key = 16+3*[Math]::Floor($q/$width)+$phases[$q%$width]
                    }
                }
                $ref = if ($running) { $sample.m965[$i][$j] } else { $sample.m964[$i][$j] }
                if ($key -ne $ref[0] -or $ticks -ne $ref[1]) {
                    throw "Wrong key $actor $i $j got $key $ticks vs $($ref[0]) $($ref[1])"
                }
                $replacement++
            }
        }
    }
}
if ($replacement+$card+$intro -ne $read) { throw "Timed steps lost" }
[PSCustomObject]@{
    result = 'PASS'
    test = 'Native S2 metadata and the linked adapter with simulated Unity objects'
    actors = $actors
    donorCodes = $codes.Count
    detachedBanks = $pointers.Count
    rows = $rows
    timedKeys = $read
    atlasMatches = $replacement
    cardinalBeats = $card
    scriptIntros = $intro
    sourceParts = $parts
    maxDonorParts = $maximum
    checkedPackAnchors = $sample.checked
    walkGesturesAndDiagonals = $sample.walk
    dashPoses = $sample.dash
    movementCells = $sample.page0
    fieldHolds = $sample.hold
    linkedAssemblySha256 = (Get-FileHash -LiteralPath $assembly.Location -Algorithm SHA256).Hash
} | ConvertTo-Json
