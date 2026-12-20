# Flik Field Preview 0.4.0

Private Windows x64 test add-on for BepInEx 6 IL2CPP. Keep the existing stars.private.flikrun plugin ID and FlikRunPreview.dll file name so a profile can replace the old preview. The main project does not distribute this tool. Do not commit or redistribute generated artwork, game data, interop or preview binaries.

## Build in the private workspace

With the pinned SDK and Node with pngjs available, run the following from the source root. Set $game to the local supported installation and create an empty ../flik4 directory first.

~~~powershell
$frames = Join-Path (Resolve-Path '../flik4') 'Flik.frames'
$project = 'tools/FlikRunPreview'
node "$project/prepare.cjs" '../../Hero-Lab/Flik-Field' $frames
Push-Location '../../Hero-Lab/Flik-Scenes'
try { node build.cjs } finally { Pop-Location }
$scenes = [IO.Path]::ChangeExtension($frames,'scenes')
dotnet build "$project/FlikRunPreview.csproj" -c Release -m:1 "-p:GamePath=$game" "-p:FlikFrames=$frames" "-p:FlikScenes=$scenes"
dotnet build "$project/Checks" -c Release -m:1
dotnet run --no-build --project "$project/Checks" -c Release -- "$project/bin/Release/net6.0/FlikRunPreview.dll" $frames '../p1/runtime'
~~~

The original field generator reads the private 0.2 S1 sheet, field study PNGs and manifest, and the catalogue's tables and scenes. Only complete preview sequences are considered. The allowlist excludes combat, duels, Unite, and other unreviewed banks. Each pattern uses its exact name, path, counts, ordered pieces, source sprite names, offsets, dimensions and flags. The generated map and pixel block must both match the SHA-256 pins in FieldMap.cs. Review artwork, layout and round-trip results before changing pins. The first 96 cells use the original 64-pixel dash layout. The remaining 292 have a transparent 16-pixel border to accommodate displaced component centers. No art is resampled. The generator retains native vertical offsets for ladders and scene changes.

The additional private scene generator uses the two user-supplied sheets, catalogue component exports and the unchanged original field resource. Run it from the indicated working directory. SceneMap.cs pins the additional layout and artwork in one resource. The 355-row assessment and per-layer map stay outside the package. 42 alternate movement sequences use the prior artwork with adjusted anchors. 207 use exact-size masked clothing and hair adaptations. 45 duel, 24 army and 37 other sequences stay native. In bank 58 the identity of the reclining figure in sequences 0 through 9 needs confirmation.

## Runtime scope

When OPDSprite changes a pattern, the renderer restores the previous draw if still owned, then checks the new native pattern before replacing its visible sprite. Original field multipart poses draw on one anchor and receive temporary transparent sprites on the other pieces. New shared scenes keep the native draw order and normal maps and replace only the selected individual sprites. Slot -1 leaves the renderer alone. Resizing in the additional resource is limited to single-layer alternate movement. A failed write rolls back the draw. No animation table, input, collision, event, roster, save or timer changes are needed. The P1 detached faster walk hook can still select the resident S2 dash for an actual shuffled Flik lead. This does not bypass P1's diagonal protection.

The preview is bank-based, so any matching scripted use can also show Flik. Contact masks preserve native silhouettes. Expect differences in hair, cape and clothing from full field sprites. Unsupported patterns retain their original graphics. Matching assets on screen, release of previous graphics, material and camera behavior, prop contact, ladder height and event timing still require native testing. The log shows pattern submissions, not proof of visible output.
