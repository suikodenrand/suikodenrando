using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SaveBindingEditor.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace StarsOfDestiny.Launcher.Core;

// Import once, never move a Steam save or replace a file the player already has.
// A DataN number is not proof of a binding. Match the game's actual save identity.
internal static class LegacyCampaignImport
{
    private static readonly EnumerationOptions Tree = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };

    internal static void CopyWorldConfig(string from, string to)
    {
        CampaignProfile.Plain(from);
        foreach (string file in Directory.EnumerateFiles(from, "*", Tree))
        {
            string relative = Path.GetRelativePath(from, file);
            if (file.EndsWith(SettingsCatalog.AtbFile, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(file) is "s1-ctb-tuning.json" or "s1-ctb-last-party.json" ||
                relative.StartsWith("StarsOfDestiny.Launcher" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(file) is ".log" or ".tmp" or ".bak") continue;
            CampaignProfile.CopyNew(file, Path.Combine(to, relative));
        }
    }

    private static string StoryBindingFolder(int game, string config) =>
        Path.Combine(config, "SuikodenRandomizer", game == 1 ? "avatar-shuffle" : "gsd2-campaigns");

    internal static bool HasStoryRosters(CampaignProfile profile) =>
        Directory.Exists(Path.Combine(profile.GameFolder, "Save")) &&
        Directory.Exists(Path.Combine(StoryBindingFolder(profile.Game, Path.Combine(profile.GameFolder, "BepInEx", "config")), "story-rosters"));

    internal static void Import(CampaignProfile profile, string ordinary)
    {
        string saves = Path.Combine(profile.GameFolder, "Save");
        if (!Directory.Exists(saves)) return;
        CampaignProfile.Plain(saves);
        string game = profile.Game == 1 ? "gsd1" : "gsd2";
        string basis = StoryBindingFolder(profile.Game, ordinary);
        string prefix = profile.World is { IsCustom: true } && !File.Exists(Path.Combine(profile.Loader, OpenWorldSaveSlots.LauncherMarker))
            ? "ToranDiscovery_v2_" : "OpenWorld_v1_";
        foreach (var account in new DirectoryInfo(saves).EnumerateDirectories())
        {
            if (!account.Name.All(char.IsAsciiDigit) || (account.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            string target = Path.Combine(profile.Saves, account.Name);
            foreach (string sub in new[] { game, "share" })
            {
                string dest = Path.Combine(target, sub);
                CampaignProfile.Plain(dest);
                Directory.CreateDirectory(dest);
                string source = Path.Combine(account.FullName, sub);
                if (!Directory.Exists(source)) continue;
                CampaignProfile.Plain(source);
                if (profile.World != null)
                {
                    foreach (string file in Directory.EnumerateFiles(source, prefix + "*"))
                    {
                        string name = Path.GetFileName(file)[prefix.Length..];
                        if (Slot(name) || (sub == "share" && name.StartsWith("_sharetmpsave", StringComparison.Ordinal) &&
                            name["_sharetmpsave".Length..].All(char.IsAsciiDigit)))
                            CampaignProfile.CopyNew(file, Path.Combine(dest, name));
                    }
                }
                else if (sub == game && Directory.Exists(basis))
                {
                    CampaignProfile.Plain(basis);
                    foreach (string file in Directory.EnumerateFiles(source, "Data*").Where(f => Slot(Path.GetFileName(f))))
                        CopyBoundSlot(profile, file, basis, Path.Combine(dest, Path.GetFileName(file)));
                }
            }
        }
    }

    private static bool Slot(string name) => name.StartsWith("Data", StringComparison.Ordinal) && name.Length > 4 && name[4..].All(char.IsAsciiDigit);

    private static void CopyBoundSlot(CampaignProfile profile, string file, string basis, string dest)
    {
        if (File.Exists(dest)) return;
        NativeSaveDocument save;
        PlayMode? mode;
        try
        {
            save = NativeSaveDocument.Load(file);
            mode = Identify(save, basis);
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or JsonException or ArgumentException or
            System.Security.Cryptography.CryptographicException or KeyNotFoundException or InvalidOperationException or NotSupportedException)
        {
            // Leave unrecognized or incompletely bound snapshots exclusively in their original location.
            return;
        }
        if (mode != profile.Mode || (save.Game == BindingGame.SuikodenI) != (profile.Game == 1)) return;
        string to = Path.Combine(profile.Config, "SuikodenRandomizer", Path.GetFileName(basis));
        foreach (string id in new[] { save.SaveIdentity, save.FixedRosterIdentity }.OfType<string>().Distinct())
            foreach (string entry in Directory.EnumerateFiles(basis, id + ".*", Tree))
                CampaignProfile.CopyNew(entry, Path.Combine(to, Path.GetRelativePath(basis, entry)));
        save.EnsureUnchanged();
        CampaignProfile.CopyNew(file, dest);
    }

    private static PlayMode? Identify(NativeSaveDocument save, string basis)
    {
        string id = save.SaveIdentity;
        bool losses = File.Exists(Path.Combine(basis, "story-rosters", id + ".roster"));
        if (save.Game == BindingGame.SuikodenII)
        {
            string path = Path.Combine(basis, id + ".json");
            if (!File.Exists(path)) return null;
            using var data = JsonDocument.Parse(File.ReadAllText(path));
            return data.RootElement.GetProperty("Mode").GetString() switch
            {
                "FixedChosen" => PlayMode.FixedRoster,
                "FixedRandom" => PlayMode.RandomRoster,
                "Shuffle" => losses ? PlayMode.Nuzlocke : PlayMode.Shuffle,
                _ => null
            };
        }
        string fixedFile = Path.Combine(basis, "fixed-roster-save-bindings", save.FixedRosterIdentity + ".json");
        if (!File.Exists(fixedFile)) fixedFile = Path.Combine(basis, "fixed-roster-save-bindings", id + ".json");
        if (File.Exists(fixedFile))
        {
            using var data = JsonDocument.Parse(File.ReadAllText(fixedFile));
            var state = data.RootElement.GetProperty("State");
            string seed = state.GetProperty("Seed").GetString()!;
            return FixedRosterProfile.CreateRandom(seed).CompanionIds.SequenceEqual(state.GetProperty("Companions").EnumerateArray().Select(x => x.GetInt32()))
                ? PlayMode.RandomRoster : PlayMode.FixedRoster;
        }
        if (!File.Exists(Path.Combine(basis, "save-bindings", id + ".json"))) return null;
        return losses ? PlayMode.Nuzlocke : PlayMode.Shuffle;
    }
}
