using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using StarsOfDestiny.Launcher.Core;

internal static class PresetSharingChecks
{
    internal static void Run(string game, int number, PlayMode mode)
    {
        const string seed = "Þór-星-42";
        string file = number == 1 ? SettingsCatalog.S1File : SettingsCatalog.S2File;
        string other = number == 1 ? SettingsCatalog.S2File : SettingsCatalog.S1File;
        string id = $"s{number}.seed";
        string unites = $"s{number}.unites";
        var profile = new CampaignProfile(game, number, mode);
        profile.Initialize();
        File.WriteAllText(Path.Combine(profile.Config, file),
            "# private-comment\n[Shuffle]\nPrivatePath=private-value\n[Tracker]\nMode=blind\n");
        var workspace = SettingsWorkspace.LoadProfile(profile, () => false);
        workspace.Documents[other].Set("Shuffle", "Seed", "other-secret");
        workspace.Documents[SettingsCatalog.FixFile].Set("Visual", "CustomFontUI", "private-font");
        workspace.Set("fix.SaveSlots", "48");
        workspace.SetBoolean(unites, false);
        workspace.Set(id, seed);

        string full = workspace.ExportConfiguration();
        Check(full.Contains("private-font") && workspace.PresetContainsSeed(full),
            "The private settings copy lost the Fix extension or campaign seed.");
        if (mode == PlayMode.Shuffle)
            Check(full.Contains("private-value") && full.Contains("private-comment") && full.Contains("other-secret"),
                "The private Shuffle copy lost local configuration.");

        string safe = workspace.ExportPreset();
        string seeded = workspace.ExportPreset(includeSeed: true);
        foreach (var (json, includesSeed) in new[] { (safe, false), (seeded, true) })
        {
            using var preset = JsonDocument.Parse(json);
            var files = preset.RootElement.GetProperty("configFiles");
            Check(!files.TryGetProperty(other, out _) && !json.Contains("other-secret") && !json.Contains("private-")
                && !json.Contains("[Tracker]"), "Shared settings exposed local data.");
            foreach (var config in files.EnumerateObject())
                foreach (var entry in IniDocument.Parse(config.Value.GetString()!).Entries())
                    Check(SettingsCatalog.Find(config.Name, entry.Section, entry.Key) != null, "An unknown key was shared.");
            var ini = IniDocument.Parse(files.GetProperty(file).GetString()!);
            Check(ini.Get("Shuffle", "Seed", "<missing>") == (includesSeed ? seed : "<missing>")
                && workspace.PresetContainsSeed(json) == includesSeed, "Seed presence disagreed with export consent.");
        }
        Check(workspace.ExportConfiguration() == full, "Export changed pending settings.");
        workspace.Set(id, "local");
        foreach (string json in new[] { safe, seeded, full })
        {
            workspace.SetBoolean(unites, true);
            workspace.Set("fix.SaveSlots", "16");
            workspace.StagePreset(json);
            Check(workspace.Get(id) == "local" && !workspace.GetBoolean(unites) && workspace.Get("fix.SaveSlots") == "48",
                "Default import replaced the seed or lost game and Fix settings.");
        }
        workspace.StagePreset(seeded, useSeed: true);
        Check(workspace.Get(id) == seed, "Opt-in import changed a Unicode seed.");

        string Legacy(string text, bool includeOther = false)
        {
            var files = new Dictionary<string, string> { [file.ToUpperInvariant()] = text };
            if (includeOther) files.Add(other, "[Shuffle]\nSeed=foreign");
            return JsonSerializer.Serialize(new { schema = workspace.PresetSchema, configFiles = files });
        }

        bool shuffle = mode == PlayMode.Shuffle;
        string legacy = Legacy("[shuffle]\nseed=legacy", shuffle);
        Check(workspace.PresetContainsSeed(legacy), "Legacy seed alias went undetected.");
        workspace.StagePreset(legacy);
        Check(workspace.Get(id) == seed, "Legacy import silently replaced the seed.");
        workspace.StagePreset(legacy, useSeed: true);
        Check(workspace.Get(id) == "legacy", "Legacy seed opt-in was ignored.");
        if (shuffle)
        {
            string foreign = Legacy("[Battle]\nShuffledUnitesPreview=true", includeOther: true);
            Check(!workspace.PresetContainsSeed(foreign), "The other game's seed triggered a prompt.");
            workspace.StagePreset(foreign, useSeed: true);
            Check(workspace.Get(id) == "legacy" && workspace.Documents[other].Get("Shuffle", "Seed") == "other-secret",
                "Import applied the other game's seed.");
        }

        if (number == 1)
        {
            workspace.StagePreset(Legacy("[OpenWorld]\nVaryEnemyAttacks=true\n[Battle]\nShuffledUnitesPreview=false"));
            Check(!workspace.GetBoolean(unites), "A retired option prevented a partial import.");
        }

        var before = workspace.Documents.ToDictionary(pair => pair.Key, pair => pair.Value.Render());
        string WithFiles(object? configFiles) => JsonSerializer.Serialize(new { schema = workspace.PresetSchema, configFiles });
        foreach (string malformed in new[]
        {
            "", "[]", "{}", "null", "{\"private-value\":", "{\"schema\":42,\"configFiles\":{}}",
            WithFiles(null), WithFiles(1), WithFiles(Array.Empty<string>()),
            JsonSerializer.Serialize(new { schema = workspace.PresetSchema }),
            JsonSerializer.Serialize(new { schema = workspace.PresetSchema, game = "private-value", configFiles = new { } }),
            WithFiles(new Dictionary<string, object?> { [file] = null }),
            WithFiles(new Dictionary<string, object?> { [file] = "[Shuffle]\nSeed=private-value", [SettingsCatalog.FixFile] = false })
        })
        {
            Reject(malformed, false, "Save settings");
            try { workspace.PresetContainsSeed(malformed); }
            catch (InvalidDataException error) when (error.Message.Contains("Save settings") && !error.Message.Contains("private-value"))
            { continue; }
            throw new InvalidOperationException("The seed prompt accepted a malformed file.");
        }
        Reject(WithFiles(new { }), false, "no settings");
        Reject(Legacy("# private-value\n[Battle]"), false, "no settings");
        Reject(Legacy("[Battle]\nShuffledUnitesPreview=private-value\0"), true);
        if (number == 1) Reject(Legacy("[OpenWorld]\nVaryEnemyAttacks=true"), false, "no settings");
        if (shuffle)
        {
            Reject(Legacy("[Shuffle]\nMode=Shuffle\nCompanions="), false, "no settings");
            Reject(Legacy("[Custom]\nUnknown=private-value"), false, "no settings");
            Reject(WithFiles(new Dictionary<string, string> { [other] = "[Shuffle]\nSeed=private-value" }), true, "no settings");
            Reject(WithFiles(new Dictionary<string, string> { [SettingsCatalog.AtbFile] = "[Preview]\nEnabled=true" }), false, "no settings");
            Reject(Legacy("[Start]\nPoint=private-value"), false, "New game starts");
            var opposite = SettingsWorkspace.LoadProfile(new CampaignProfile(game, 3 - number, mode), () => false);
            Reject(opposite.ExportPreset(), false);
        }
        foreach (bool useSeed in new[] { false, true })
        {
            Reject(Legacy("[Shuffle]\nSeed=first\n[shuffle]\nseed=second"), useSeed);
            Reject(Legacy("[Shuffle]\nSeed=changed\n[Battle]\nShuffledUnitesPreview=invalid"), useSeed);
        }
        Reject(Legacy("[Battle]\nShuffledUnitesPreview=true\n[Shuffle]\nSeed=" + new string('a', 129)), true);

        void Reject(string json, bool useSeed, string? guidance = null)
        {
            try { workspace.StagePreset(json, useSeed); }
            catch (InvalidDataException error)
            {
                Check(!error.Message.Contains("private-value") && (guidance == null || error.Message.Contains(guidance)),
                    "The import error exposed private settings or omitted recovery instructions.");
                Check(before.All(pair => workspace.Documents[pair.Key].Render() == pair.Value),
                    "Rejected import changed pending settings.");
                return;
            }
            throw new InvalidOperationException("Invalid preset was accepted.");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
