using System.Runtime.Loader;
using System.Security.Cryptography;
using StarsOfDestiny.FlikPreview;
using StarsOfDestiny.Launcher.Core;

if (args.Length != 3) throw new ArgumentException("Supply the plugin, frame file and private P1 runtime directory.");
string plugin = Path.GetFullPath(args[0]);
string name = Path.GetFileName(plugin);
byte[] hash = SHA256.HashData(File.ReadAllBytes(plugin));
var dll = AssemblyLoadContext.Default.LoadFromAssemblyPath(plugin);
Check(dll.GetManifestResourceNames().Order().SequenceEqual(["Flik.frames", "Flik.map", "Flik.scenes"]));
byte[] Verify(string resource, string file)
{
    using var stream = dll.GetManifestResourceStream(resource)!;
    byte[] buffer = File.ReadAllBytes(file);
    using var actual = new MemoryStream();
    stream.CopyTo(actual);
    Check(buffer.SequenceEqual(actual.ToArray()));
    return buffer;
}

var data = Verify("Flik.frames", args[1]);
var layout = Verify("Flik.map", args[1] + ".csv");
var map = new FieldMap(data, layout);
var scenes = Verify("Flik.scenes", Path.ChangeExtension(args[1], "scenes"));
var story = new SceneMap(scenes);
var carry = story.Find("vg07_04", "person", 16, 34, 0)!;
Check(carry.Slots.Length == 2 && carry.Slots[0] == -1 && carry.Slots[1] >= 0);
Check(story.Find("vg07_04", "battle", 16, 34, 0) is null);
Check(story.Find("vg07_04", "person", 16, 35, 0) is null);
scenes[^1] ^= 1;
try { _ = new SceneMap(scenes); throw new Exception("Corrupt art accepted."); }
catch (InvalidDataException) { }
Console.WriteLine("Scene resource integrity and carry controls passed.");
foreach (var buffer in new[] { data, layout })
{
    buffer[0] ^= 1;
    try { _ = new FieldMap(data, layout); throw new Exception("Corrupt resource accepted."); }
    catch (InvalidDataException) { }
    buffer[0] ^= 1;
}
int index = 0, composites = 0;
foreach (string line in File.ReadLines(args[1] + ".csv"))
{
    var row = line.Split(',');
    int pattern = int.Parse(row[1]), rows = int.Parse(row[3]), count = int.Parse(row[10]);
    var rule = map.Find(row[2], row[9], rows, count, pattern)!;
    Check(rule.Slot == index && rule.Game == int.Parse(row[0]));
    Check(rule.Parts[rule.Anchor].Name == row[4] && rule.Parts[rule.Anchor].Flags == uint.Parse(row[5]));
    if (rule.Parts.Length > 1) composites++;
    Check(map.Find(row[2], "battle", rows, count, pattern) is null);
    Check(map.Find("fri", row[9], rows, count, pattern) is null);
    Check(map.Find(row[2], row[9], rows + 1, count, pattern) is null);
    Check(map.Find(row[2], row[9], rows, count + 1, pattern) is null);
    Check(map.Find(row[2], row[9], rows, count, -1) is null);
    Check(map.Find(row[2], row[9], rows, count, count) is null);
    int visible = 0;
    for (int p = 0; p < FieldMap.Side(index) * FieldMap.Side(index); p++)
        if (data[FieldMap.Offset(index) + 4 * p + 3] > 0) visible++;
    Check(visible == int.Parse(row[8]));
    index++;
}
Check(index == 388 && composites == 117);
Check(map.Find("shu_04", "person", 15, 57, 12) is null);
Check(map.Find("vc07_etc_10", "machi", 19, 24, 12) is null);
Console.WriteLine("388 cells, 117 composite patterns, resource integrity, omissions and negative controls OK.");

string root = Directory.CreateTempSubdirectory("Flik-").FullName;
try
{
    foreach (string rel in new[] { "Suikoden I and II HD Remaster.exe", "BepInEx/core/BepInEx.Unity.IL2CPP.dll", "winhttp.dll", "dotnet/coreclr.dll" })
    {
        string path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "fixture");
    }
    string folder = Path.Combine(root, "BepInEx", "plugins");
    string host = Directory.CreateDirectory(Path.Combine(folder, "SuikodenRandomizer")).FullName;
    foreach (string file in Directory.GetFiles(args[2], "SuikodenRandomizer*.dll"))
        File.Copy(file, Path.Combine(host, Path.GetFileName(file)));
    File.Copy(plugin, Path.Combine(folder, name));
    foreach (int game in new[] { 1, 2 })
    {
        var vanilla = new CampaignProfile(root, game, PlayMode.Vanilla);
        Check(!new ProfilePlugins(vanilla).Enabled(name));
        foreach (var mode in new[] { PlayMode.PluginsOnly, PlayMode.Shuffle, PlayMode.OpenWorld })
        {
            if (game == 2 && mode == PlayMode.OpenWorld) continue;
            var profile = new CampaignProfile(root, game, mode);
            string target = Path.Combine(profile.Loader, "plugins", name);
            string save = Path.Combine(profile.Saves, "fixture.keep");
            Directory.CreateDirectory(profile.Saves);
            File.WriteAllText(save, "untouched");
            foreach (bool enabled in new[] { true, false, true })
            {
                var choices = new ProfilePlugins(profile);
                Check(choices.Choices.Any(x => x.Key == name && x.Installed));
                choices.Set(name, enabled);
                profile.Prepare(choices);
                Check(File.ReadAllText(save) == "untouched");
                Check(new ProfilePlugins(profile).Enabled(name) == enabled && File.Exists(target) == enabled);
                if (enabled) Check(SHA256.HashData(File.ReadAllBytes(target)).SequenceEqual(hash));
            }
            Console.WriteLine($"{profile.Id} discovery, enable, disable, re-enable and save sentinel OK");
        }
    }
}
finally
{
    Directory.Delete(root, true);
}
static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException("Check failed at line " + line);
}
