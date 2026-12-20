using System;
using System.IO;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Serialization;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Plugin
{
    internal static class BuildCompatibility
    {
        internal static string GameAssemblySha256 => new('c', 64);
    }
}

internal static class StoryRuneChecks
{
    private static void Require(bool result, string reason)
    {
        if (!result) throw new InvalidOperationException(reason);
    }

    internal static void Run(string root)
    {
        const string seed = "story-runes";
        string identity = new('a', 64), build = new('c', 64);
        var legacy = Directory.CreateDirectory(Path.Combine(root, "story-runes"));
        foreach (var game in new[] { 1, 2 })
            File.WriteAllText(Path.Combine(legacy.FullName, game + "-" + identity + ".json"),
                JsonSerializer.Serialize(new { Version = 1, Game = game, Snapshot = identity, Owner = 0, Slot = 2, Item = 3, Rune = 3 }));
        bool discovery = ToranPrivateSlots.DiscoveryPlayer;
        try
        {
            foreach (bool seals in new[] { false, true })
                foreach (bool includeTir in new[] { true, false })
                {
                    ToranPrivateSlots.DiscoveryPlayer = seals;
                    var one = new AvatarRuntime
                    {
                        Profile = seals ? AvatarShuffleProfile.CreateOpenWorld(seed, includeTir)
                        : AvatarShuffleProfile.Create(seed, includeTir)
                    };
                    one.StartStory();
                    string Save() => AvatarShuffleBindingJson.Serialize(one.Profile, one.State, identity, build);
                    var empty = Save();
                    Require(!empty.Contains("equippedRune"), "An empty slot changed the previous binding format.");
                    one.SaveStory(identity);
                    void Load(string json)
                    {
                        one.State = AvatarShuffleBindingJson.Deserialize(json, identity, build);
                        one.LoadStory(identity);
                    }
                    Load(empty);
                    var slot = one.StoryRunes;
                    Require(slot.Equipped == 0 && !slot.TryChange(0, 1) && !slot.TryChange(0, 255), "Invalid S1 equipment.");
                    Require(slot.TryChange(0, 3) && !slot.TryChange(0, 27) && slot.BattleRune(false) == 0,
                        "Stale S1 action or story gate bypassed.");
                    var water = Save();
                    string snapshotId = new((char)('a' + (seals ? 2 : 0) + (includeTir ? 1 : 0)), 64);
                    AvatarBindingStore.Write(one.Profile, one.State, snapshotId);
                    AvatarBindingStore.Write(one.Profile, one.State, snapshotId);
                    Require(slot.TryChange(3, 31) && slot.BattleRune(true) == 31, "Replacement failed.");
                    bool refused = false;
                    try { AvatarBindingStore.Write(one.Profile, one.State, snapshotId); }
                    catch (InvalidDataException) { refused = true; }
                    Require(refused && AvatarBindingStore.Read(snapshotId)?.EquippedRune == 3,
                        "Conflict overwrote an earlier snapshot's equipped rune.");
                    var thunder = Save();
                    Load(water);
                    Require(one.StoryRunes.BattleRune(true) == 3, "Water lost on load.");
                    Load(thunder);
                    Require(one.StoryRunes.BattleRune(true) == 31 && one.StoryRunes.TryChange(31, 0) &&
                        !one.StoryRunes.TryChange(31, 0) && Save() == empty, "S1 removal duplicated a rune or rewrote the campaign.");
                    for (byte id = 2; id <= 31; id++)
                    {
                        Require(one.StoryRunes.TryChange(0, id), "Equip S1 orb " + id);
                        Load(Save());
                        Require(one.StoryRunes.Equipped == id && one.StoryRunes.TryChange(id, 0) && Save() == empty,
                            "Extra rune lost across load " + id);
                    }
                    foreach (string bad in new[] { "1", "32", "-1", "259", "3, \"equippedRune\": 4" })
                    {
                        try { Load(water.Replace("\"equippedRune\": 3", "\"equippedRune\": " + bad)); }
                        catch (Exception error) when (error is InvalidDataException or JsonException) { continue; }
                        throw new InvalidOperationException("Accepted damaged rune ID " + bad);
                    }
                    one.StartStory();
                    Require(one.StoryRunes.Equipped == 0, "New game inherited equipment.");
                }
        }
        finally { ToranPrivateSlots.DiscoveryPlayer = discovery; }

        var two = new Gsd2Runtime { Profile = Gsd2AvatarProfile.Create(seed, true) };
        two.StartStory();
        two.SaveStory(identity);
        two.LoadStory(identity);
        Require(two.StoryRunes.Equipped == 0, "S2 legacy link granted an orb.");
        foreach (byte id in new byte[] { 11, 13, 14, 17, 255 })
            Require(!two.StoryRunes.TryChange(0, id), "Allowed protected S2 rune.");
        Require(two.StoryRunes.TryChange(0, 16) && two.EquippedRune == 16, "S2 equipment missing from save source.");
        two.LoadStory(identity);
        Require(two.StoryRunes.BattleRune(true) == 16 && two.StoryRunes.BattleRune(false) == 0 &&
            two.StoryRunes.TryChange(16, 0) && two.EquippedRune == 0, "S2 removal lost story gate.");
        two.StartStory();
        Require(two.StoryRunes.Equipped == 0 && legacy.GetFiles().Length == 2, "Mutated old preferences.");
        Console.WriteLine("Rune Master slot passed both Shuffle games, S1 story roles and Seven Seals.");
    }
}
