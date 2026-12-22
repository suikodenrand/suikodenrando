using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using HarmonyLib;
using StarsOfDestiny.Launcher.Core;
using StarsOfDestiny.ShuffleAnimations;
using SuikodenRandomizer.Unified;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine;

static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException($"Animation check failed at line {line}.");
}
if (args.Length is < 2 or > 3) throw new ArgumentException("Use Checks <staged-plugins> <payload> [new-seed-report.csv]");
var directory = Path.GetFullPath(args[0]);
var addOn = Path.Combine(directory, "ShuffleAnimations.dll");
var dll = Assembly.LoadFile(addOn);
Check(dll.GetName().Version == new Version(0, 4, 2, 0));
var resources = dll.GetManifestResourceNames();
Check(resources.Length == 152 && resources.Contains("HeroAtlas.index") &&
    resources.Contains("StoryAtlas.bin") && resources.Contains("StoryAtlas.index"));
Check(resources.Count(x => x.EndsWith(".lead", StringComparison.Ordinal)) == 149);
foreach (var name in resources)
{
    using var asset = dll.GetManifestResourceStream(name)!;
    using var expected = typeof(Plugin).Assembly.GetManifestResourceStream(name)!;
    var hash = SHA256.HashData(asset);
    Check(hash.SequenceEqual(SHA256.HashData(expected)) && hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(args[1], name)))));
}
Console.WriteLine("0.4.2.0 embedded indexes, event archive and 149 protagonist files match the prepared assets and linked renderer.");
ScreenAssignmentChecks.Run();
var catalog = new Catalog();
Check(!Gsd1ShuffleMovement.Active && !Gsd2NpcDirectionAdapters.Active);
var plugin = new Plugin();
plugin.Load();
Check(Gsd1ShuffleMovement.Active && Gsd2NpcDirectionAdapters.Active);
var hook = Harmony.hooks["Render"];
var draw = hook.CreateDelegate<Action<OPDSprite, int>>();
var restore = hook.DeclaringType!.GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<OPDSprite>>();
var first = AvatarRuntime.Current;
var second = Gsd2Runtime.Current;
var router = UnifiedPlugin.Router;
HeldChecks.Run(catalog, draw, restore, Native, plugin.Log);
if (Environment.GetEnvironmentVariable("SOD_ANIMATION_TRACE") == "1")
    Console.WriteLine(string.Join(Environment.NewLine, plugin.Log.lines.Where(x => x.StartsWith("AnimTrace ", StringComparison.Ordinal))));
if (Environment.GetEnvironmentVariable("SOD_QUICK") == "1") return;
var seeds = new Dictionary<Lead, string>();
var self = new[] { new Lead(1, 8), new Lead(2, 1) };
void Select(Lead lead)
{
    router.CurrentGame = lead.Game == 1 ? ActiveGame.Gsd1 : ActiveGame.Gsd2;
    if (lead.Game == 1) first.Lead = lead.Actor;
    else second.Lead = lead.Actor;
}
static OPD_DATA BankFor(int game, Movement motion) => (game, motion) switch
{
    (1, Movement.Walk) => Gsd1ShuffleMovement.Walk,
    (1, Movement.Dash) => Gsd1ShuffleMovement.Run,
    (2, Movement.Walk) => Gsd2Graphics.Walk,
    (2, Movement.Dash) => Gsd2Graphics.Run,
    _ => new OPD_DATA()
};
for (int i = 1; i <= 1600; i++)
{
    string seed = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
    int a = SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile.Create(seed, true).GetDonor(8);
    int b = SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile.Create(seed, true).GetDonor(1);
    foreach (var lead in new[] { new Lead(1, a), new Lead(2, b) })
    {
        seeds.TryAdd(lead, seed);
        Select(lead);
        bool assigned = ShuffleAnimationContext.TryGetLead(out int game, out int id, out var walk, out var dash);
        Check(assigned != self.Contains(lead) && assigned == catalog.Supports(lead));
        if (assigned)
        {
            Check(game == lead.Game && id == lead.Actor);
            Check(walk == BankFor(game, Movement.Walk).Pointer && dash == BankFor(game, Movement.Dash).Pointer);
        }
        else Check(game == 0 && id == -1 && walk == IntPtr.Zero && dash == IntPtr.Zero);
    }
}
Check(seeds.Keys.ToHashSet().SetEquals(catalog.Leads.Concat(self)));
Check(seeds[new Lead(1, 0)] == "18" && seeds[self[0]] == "23" && seeds[self[1]] == "51");
Check(seeds[new Lead(1, 17)] == "74" && seeds[new Lead(2, 2)] == "7");
Check(seeds[new Lead(2, 26)] == "178" && seeds[new Lead(2, 42)] == "93");
foreach (var (shared, tir, riou) in new[] { ("2313", 35, 3), ("8868", 17, 2) })
{
    Check(SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile.Create(shared, true).GetDonor(8) == tir);
    Check(SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile.Create(shared, true).GetDonor(1) == riou);
}
if (args.Length == 3)
    File.WriteAllLines(args[2], new[] { "ID,Seed" }.Concat(seeds.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal).Select(p => $"{p.Key},{p.Value}")));
Console.WriteLine($"1,600 paired seeds. Full planner coverage including self-rolls and ID zero. Viktor seeds {seeds[new Lead(1, 35)]} and {seeds[new Lead(2, 3)]}.");
first.Lead = 17; second.Lead = 2;
bool Bound() => ShuffleAnimationContext.TryGetLead(out _, out _, out _, out _);
router.CurrentGame = ActiveGame.None; Check(!Bound());
router.CurrentGame = ActiveGame.Gsd1;
first.Profile = (true, true); Check(!Bound());
first.Profile = (false, false); Check(!Bound());
first.Profile = (false, true); first.IsFixedRoster = true; Check(!Bound()); first.IsFixedRoster = false;
first.IsActive = false; Check(!Bound()); first.IsActive = true;
first.HasProxy = false; Check(!Bound()); first.HasProxy = true;
Gsd1ShuffleMovement.Ready = false;
Check(ShuffleAnimationContext.TryGetLead(out _, out _, out var absent, out _) && absent == IntPtr.Zero);
Gsd1ShuffleMovement.Ready = true;
router.CurrentGame = ActiveGame.Gsd2;
second.Profile = ("Fixed", true); Check(!Bound());
second.Profile = ("Shuffle", false); Check(!Bound());
second.Profile = ("Shuffle", true); second.IsActive = false; Check(!Bound()); second.IsActive = true;
Gsd2Graphics.HasWalkView = false; Check(!Bound()); Gsd2Graphics.HasWalkView = true;
Gsd2Graphics.IsReady = false; Check(!Bound()); Gsd2Graphics.IsReady = true;
Gsd2NpcDirectionAdapters.Eight = false;
Check(ShuffleAnimationContext.TryGetLead(out _, out _, out absent, out _) && absent == IntPtr.Zero);
Gsd2NpcDirectionAdapters.Eight = true;

static OPDSprite Native(Lead lead, Pose pose, bool other = false)
{
    var sig = pose.Key.Bank;
    var bank = other ? new OPD_DATA() : BankFor(lead.Game, pose.Key.Motion);
    bank.path = sig.Path;
    bank.id = sig.Id;
    bank.anime_kazu = sig.Rows;
    bank.pattern_kazu = sig.Count;
    bank.pattern_table = new List<OPD_DATA.PatternTable>(new OPD_DATA.PatternTable[sig.Count]);
    var row = bank.pattern_table[pose.Key.Number] = new() { center_x = pose.CenterX, center_y = pose.CenterY };
    var actor = new OPDSprite { data = bank, xFlip = (pose.Source & 1) != 0, yFlip = (pose.Source & 2) != 0 };
    foreach (var layer in pose.Layers)
    {
        var p = layer.Expected;
        row.obj_table.Add(new Part
        {
            sprite_name = p.Name,
            flag = p.Flags,
            offset_x = p.X,
            offset_y = p.Y,
            size_x = p.Width,
            size_y = p.Height
        });
        int i = actor.objList.Count;
        actor.objList.Add(new GRSpriteRenderer
        {
            sprite = new Sprite(),
            normal = (i + pose.Source) % 2 == 0 ? new Sprite() : null,
            localPosition = new Vector3(i * 3 - 9, 12 - i, i * 0.25f),
            _halfX = 11.5f + i,
            _halfY = 22 + i
        });
    }
    return actor;
}
static (Sprite Sprite, Sprite Normal, float HalfX, float HalfY, Vector3 Position) Snapshot(GRSpriteRenderer s) =>
    (s.sprite, s.normal, s._halfX, s._halfY, s.localPosition);
int total = 0, retained = 0, moved = 0, hidden = 0, alternates = 0, failures = 0;
long uploaded = 0;
var failing = new HashSet<(int, int, Change)>();
var isolated = new HashSet<(int, Movement)>();
var seenMove = new HashSet<Lead>();
var stale = new List<Sprite>();
foreach (var lead in catalog.Leads)
{
    Select(lead);
    var lib = catalog.Load(lead);
    var directions = new Dictionary<Movement, int>();
    var active = new HashSet<Sprite>();
    int count = 0;
    foreach (var head in lib.Entries)
    {
        for (Pose? pose = head; pose != null; pose = pose.Alternate)
        {
            int n = pose.Key.Number;
            var actor = Native(lead, pose);
            var targets = actor.objList;
            var snapshot = targets.Select(Snapshot).ToArray();
            void Original() => Check(targets.Select(Snapshot).SequenceEqual(snapshot));
            draw(actor, n);
            if (count == 0) Check(stale.All(s => s.Destroyed && s.tex.Destroyed));
            for (int i = 0; i < targets.Count; i++)
            {
                var now = Snapshot(targets[i]);
                var before = snapshot[i];
                var layer = pose.Layers[i];
                if (layer.Change is Change.Shift or Change.Keep)
                {
                    var x = before.Position.x + (actor.xFlip ? -layer.Dx : layer.Dx);
                    var y = before.Position.y + (actor.yFlip ? layer.Dy : -layer.Dy);
                    Check(now == (before.Sprite, before.Normal, before.HalfX, before.HalfY, new Vector3(x, y, before.Position.z)));
                    if (layer.Change == Change.Shift) moved++;
                    retained++;
                    continue;
                }
                Check(now.Sprite != before.Sprite && now.Sprite && now.Sprite.tex && now.Position == before.Position);
                Check(before.Normal ? now.Normal != before.Normal && now.Normal.tex.pixels.Single() == new Color32(128, 128, 255, 255)
                    : now.Normal is null);
                var tex = now.Sprite.tex;
                Check(now.HalfX * 2 == tex.W && now.HalfY * 2 == tex.H && tex.filterMode == FilterMode.Point && tex.wrapMode == TextureWrapMode.Clamp);
                if (layer.Change == Change.Hide)
                {
                    Check(tex.W == 1 && tex.H == 1 && tex.pixels.Single().a == 0);
                    hidden++;
                    continue;
                }
                Check(layer.Change == Change.Replace && i == pose.Anchor && tex.W == pose.Image.Width && tex.H == pose.Image.Height);
                Check(MemoryMarshal.AsBytes(tex.pixels.AsSpan()).SequenceEqual(pose.Image.Pixels.AsSpan(pose.Image.Offset, tex.W * tex.H * 4)));
                if (active.Add(now.Sprite)) uploaded += tex.W * tex.H;
            }
            if (pose != head) alternates++;
            restore(actor);
            Original();
            if (isolated.Add((lead.Game, pose.Key.Motion)))
            {
                var bank = actor.data;
                string path = bank.path;
                bank.path = "battle"; draw(actor, n); Original(); bank.path = path;
                bank.pattern_table[n].center_x++; draw(actor, n); Original(); bank.pattern_table[n].center_x--;
                var last = bank.pattern_table[n].obj_table[^1];
                last.offset_x++; draw(actor, n); Original(); last.offset_x--;
                var sprite = targets[^1].sprite;
                targets[^1].sprite = null; draw(actor, n); targets[^1].sprite = sprite; Original();
                draw(actor, -1); Original(); draw(actor, bank.pattern_kazu); Original();
                if (pose.Key.Motion != Movement.None)
                {
                    var npc = Native(lead, pose, true);
                    var natives = npc.objList.Select(Snapshot).ToArray();
                    draw(npc, n); Check(npc.objList.Select(Snapshot).SequenceEqual(natives));
                }
                draw(actor, n);
                var changed = targets[pose.Anchor].sprite;
                restore(actor); Original();
                draw(actor, n); Check(targets[pose.Anchor].sprite == changed);
                restore(actor); Original();
            }
            int lastChange = Array.FindLastIndex(pose.Layers, l => l.Change != Change.Keep);
            var kind = pose.Layers[lastChange].Change;
            if (failing.Add((lead.Game, pose.Group, kind)))
            {
                var part = targets[lastChange];
                if (kind == Change.Shift) part.ThrowTransform = true;
                else part.ThrowSprite = true;
                draw(actor, n); Original();
                Check(!part.ThrowTransform && !part.ThrowSprite);
                targets[pose.Anchor].Fail = true;
                draw(actor, n); Original();
                Check(!targets[pose.Anchor].Fail);
                if (targets.Count > 1)
                {
                    var end = targets[^1]; targets[^1] = targets[0]; draw(actor, n); targets[^1] = end; Original();
                }
                draw(actor, n); Check(targets[pose.Anchor].sprite != snapshot[pose.Anchor].Sprite);
                restore(actor); Original();
                failures += 2;
            }
            if (pose.Layers.Any(l => l.Change == Change.Shift) && seenMove.Add(lead))
            {
                int slot = Array.FindIndex(pose.Layers, l => l.Change == Change.Shift);
                var transform = targets[slot];
                transform.ThrowTransform = true;
                draw(actor, n); Original(); Check(!transform.ThrowTransform);
                failures++;
                draw(actor, n);
                var pos = transform.localPosition;
                transform.localPosition = new Vector3(pos.x, pos.y, 31);
                restore(actor);
                Check(transform.localPosition == new Vector3(snapshot[slot].Position.x, snapshot[slot].Position.y, 31));
            }
            directions[pose.Key.Motion] = directions.GetValueOrDefault(pose.Key.Motion) + 1;
            count++;
        }
    }
    Check(count == (lead.Game == 1 ? 216 : lead.Actor is 26 or 42 ? 1958 : 1954));
    Check(directions[Movement.Dash] == 48 && directions[Movement.Walk] >= 12);
    total += count;
    stale = active.ToList();
    lib.Release();
}
Console.WriteLine($"{total} draws and restores, {uploaded} pixels, {retained} retained layers, {moved} shifts, {hidden} hides and {alternates} alternate layouts.");
// The independent raster verifier counts 34,758 blanked native pieces.
// This includes 3,542 explicit omissions and 31,216 pieces superseded
// by a single composed actor, all of which must be restored.
Check(total == 160804 && retained == 137244 && moved == 3920 && hidden == 34758 && uploaded == 88479188);
Check(isolated.Count == 6 && seenMove.Count > 0 && alternates == 1332);
Console.WriteLine($"{failures} write failures recovered. All leads, actor switches, battle exclusions, pointer lookalikes, geometry and rollback passed.");

// Leave old sprites live, then swap to another save without a callback from
// the old handler. The new selection must relinquish every old draw first.
foreach (var (game, firstId, secondId) in new[] { (1, 35, 0), (2, 3, 26) })
{
    var one = new Lead(game, firstId);
    var two = new Lead(game, secondId);
    var firstPose = catalog.Load(one).Entries.First(p => p.Key.Motion == Movement.Dash);
    var secondPose = catalog.Load(two).Entries.First(p => p.Key.Motion == Movement.Walk);
    Select(one);
    var old = Native(one, firstPose);
    var nativeFirst = old.objList.Select(Snapshot).ToArray();
    draw(old, firstPose.Key.Number);
    var stamp = old.objList[firstPose.Anchor].sprite;
    Check(stamp != nativeFirst[firstPose.Anchor].Sprite);
    Select(two);
    var fresh = Native(two, secondPose);
    var nativeSecond = fresh.objList.Select(Snapshot).ToArray();
    draw(fresh, secondPose.Key.Number);
    Check(old.objList.Select(Snapshot).SequenceEqual(nativeFirst) && stamp.Destroyed && stamp.tex.Destroyed);
    Check(fresh.objList[secondPose.Anchor].sprite != nativeSecond[secondPose.Anchor].Sprite);
    Select(self[game - 1]);
    draw(old, firstPose.Key.Number);
    Check(fresh.objList.Select(Snapshot).SequenceEqual(nativeSecond));
    Check(old.objList.Select(Snapshot).SequenceEqual(nativeFirst));
    Select(one);
    draw(old, firstPose.Key.Number);
    var external = old.objList[firstPose.Anchor].sprite = new Sprite();
    restore(old);
    Check(old.objList[firstPose.Anchor].sprite == external);
}

StoryChecks.Run(catalog, draw, restore, Native);
ScreenChecks.Run(catalog, draw, restore, Native);

string root = Directory.CreateTempSubdirectory("LeadTest-").FullName;
try
{
    foreach (string rel in new[] { "Suikoden I and II HD Remaster.exe", "BepInEx/core/BepInEx.Unity.IL2CPP.dll", "winhttp.dll", "dotnet/coreclr.dll" })
    {
        string path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "fixture");
    }
    var folder = Path.Combine(root, "BepInEx", "plugins");
    var host = Directory.CreateDirectory(Path.Combine(folder, "SuikodenRandomizer")).FullName;
    Check(Directory.GetFiles(Path.Combine(directory, "SuikodenRandomizer"), "*.dll").Length == 4);
    foreach (var file in Directory.GetFiles(Path.Combine(directory, "SuikodenRandomizer"), "*.dll"))
        File.Copy(file, Path.Combine(host, Path.GetFileName(file)));
    const string custom = "ShuffleAnimations.dll", flik = "FlikRunPreview.dll";
    File.Copy(addOn, Path.Combine(folder, custom));
    foreach (int game in new[] { 1, 2 })
    {
        var bundled = new ProfilePlugins(new CampaignProfile(root, game, PlayMode.Shuffle));
        var choice = bundled.Choices.Single(item => item.Key == custom);
        Check(bundled.Enabled(custom) && choice.Installed && choice.Name == "Shuffle Animations");
        Check(!choice.Description.Contains("Flik", StringComparison.Ordinal) && bundled.Choices.All(item => item.Key != flik));
    }
    File.WriteAllText(Path.Combine(folder, flik), "old preview");
    foreach (int game in new[] { 1, 2 })
    {
        var profile = new CampaignProfile(root, game, PlayMode.Shuffle);
        Directory.CreateDirectory(profile.Saves);
        var marker = Path.Combine(profile.Saves, "keep.save");
        File.WriteAllText(marker, "unchanged");
        var selection = new ProfilePlugins(profile);
        Check(selection.Enabled(flik) && selection.Enabled(custom));
        var description = selection.Choices.Single(item => item.Key == custom).Description;
        Check(description.Contains("priority", StringComparison.Ordinal) && description.Contains("story scenes", StringComparison.Ordinal));
        var staged = Path.Combine(profile.Loader, "plugins");
        foreach (var (on, legacy) in new[] { (true, true), (false, true), (true, true), (false, false), (true, false) })
        {
            var choices = new ProfilePlugins(profile);
            choices.Set(flik, legacy);
            choices.Set(custom, on);
            profile.Prepare(choices);
            Check(File.Exists(Path.Combine(staged, flik)) == (legacy && !on));
            Check(File.Exists(Path.Combine(staged, custom)) == on);
            if (on) Check(File.ReadAllBytes(Path.Combine(staged, custom)).SequenceEqual(File.ReadAllBytes(addOn)));
            Check(File.ReadAllText(marker) == "unchanged" && File.ReadAllText(Path.Combine(folder, flik)) == "old preview");
            var saved = new ProfilePlugins(profile);
            Check(saved.Enabled(flik) == legacy && saved.Enabled(custom) == on && !saved.IsDirty);
        }
        var plain = new ProfilePlugins(new CampaignProfile(root, game, PlayMode.PluginsOnly));
        Check(plain.Choices.All(p => p.Key != custom) && plain.Choices.Any(p => p.Key == flik));
    }
    Console.WriteLine("Both Shuffle profiles defaulted to the bundled plugin and staged the right DLLs through five changes. Preserved preferences, source preview and save marker.");
}
finally { Directory.Delete(root, true); }
