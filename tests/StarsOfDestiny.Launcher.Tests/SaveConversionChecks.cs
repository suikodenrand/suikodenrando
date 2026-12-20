using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

internal static class SaveConversionChecks
{
    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (Exception e) when (e is InvalidDataException or IOException) { return; }
        throw new InvalidOperationException("Unsafe save conversion accepted.");
    }

    internal static void Run(string game)
    {
        static string Slot(string root, string account, string name)
        {
            string folder = Path.Combine(root, "Save", account, "gsd1");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, name);
        }
        var shuffle = new CampaignProfile(game, 1, PlayMode.Shuffle);
        shuffle.Initialize();
        string marker = Path.Combine(shuffle.Loader, CampaignProfile.Marker);
        string source = Slot(game, "123", "Data1");
        string target = Slot(shuffle.Root, "123", "Data2");
        string backups = Path.Combine(game, "backups");
        File.WriteAllText(source, SyntheticSave());
        var save = NativeSaveDocument.Load(source);
        var preview = DonorStatConversion.Preview(save, "audit-test");
        ConvertedSavePlan Plan(string destination, bool replace = false) =>
            ConvertedSavePlan.Create(preview, shuffle.Root, destination, replace);
        void Apply(ConvertedSavePlan plan) => ConvertedSaveTransactions.Apply(plan, backups, () => false);

        Reject(() => Plan(Slot(game, "123", "Data2")));
        Reject(() => Plan(Slot(shuffle.Root, "456", "Data2")));
        Reject(() => Plan(Slot(shuffle.Root, "other", "Data2")));
        var occupied = Slot(shuffle.Root, "456", "Data3");
        File.WriteAllText(occupied, "original");
        Reject(() => Plan(occupied, true));
        var pending = Plan(target);
        foreach (var mode in new[] { "s1/OpenWorld", "s1/FixedRoster", "s1/RandomRoster", "s1/Nuzlocke", "s2/Shuffle" })
        {
            File.WriteAllText(marker, mode);
            Reject(() => Plan(target));
            Reject(() => Apply(pending));
            Reject(() => VanillaBindingPlan.Create(save, shuffle.Root, "test"));
        }
        File.WriteAllText(marker, shuffle.Id);
        var world = new CampaignProfile(game, 1, PlayMode.OpenWorld);
        world.Initialize();
        var worldSlot = Slot(world.Root, "123", "Data1");
        File.Copy(source, worldSlot);
        Reject(() => DonorStatConversion.Preview(NativeSaveDocument.Load(worldSlot), "test"));
        Reject(() => ConvertedSavePlan.Create(preview, world.Root, Slot(world.Root, "123", "Data2")));

        string extra = Slot(shuffle.Root, "123", "Data17");
        var fix = Path.Combine(game, "BepInEx", "plugins", "Suikoden_Fix.dll");
        File.WriteAllText(Path.Combine(shuffle.Config, "d3xMachina.suikoden_fix.cfg"), "[Misc]\nSaveSlots = 99\n");
        Reject(() => Plan(extra));
        File.WriteAllText(fix, "plugin");
        var extraPlan = Plan(extra);
        var plugins = new ProfilePlugins(shuffle);
        plugins.Set("Suikoden_Fix.dll", false);
        plugins.Save();
        Reject(() => Plan(extra));
        Reject(() => Apply(extraPlan));
        plugins.Set("Suikoden_Fix.dll", true);
        plugins.Save();
        File.Delete(fix);
        Reject(() => Apply(extraPlan));
        if (File.Exists(target) || File.Exists(extra) || File.ReadAllText(occupied) != "original")
            throw new InvalidOperationException("Rejected conversion touched a destination.");

        Apply(pending);
        if (!File.Exists(target) || !File.Exists(pending.MainPath)) throw new InvalidOperationException("Shuffle import failed.");
        save.EnsureUnchanged();
    }

    internal static void CheckLegacyNuzlockeImport(string game)
    {
        const string seed = "legacy-import";
        foreach (int number in new[] { 1, 2 })
        {
            bool s1 = number == 1;
            string sub = s1 ? "gsd1" : "gsd2";
            string folder = Directory.CreateDirectory(Path.Combine(game, "Save", "123", sub)).FullName;
            string source = Path.Combine(folder, "Data1");
            File.WriteAllText(source, s1 ? SyntheticSave() : SyntheticS2Save());
            var native = NativeSaveDocument.Load(source);
            string identity = native.SaveIdentity;
            string fingerprint = s1 ? AvatarShuffleProfile.Create(seed).Fingerprint : Gsd2AvatarProfile.Create(seed, false).Fingerprint;
            string campaignDirectory = s1 ? "avatar-shuffle" : "gsd2-campaigns";
            string basis = Path.Combine(game, "BepInEx", "config", "SuikodenRandomizer", campaignDirectory);
            string main = s1 ? Path.Combine("save-bindings", identity + ".json") : identity + ".json";
            string ledger = Path.Combine("story-rosters", identity + ".roster");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(basis, main))!);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(basis, ledger))!);
            File.WriteAllText(Path.Combine(basis, main), """{"Mode":"Shuffle"}""");
            string format = s1 ? "open-world-party-v1" : "gsd2-story-party-v1";
            File.WriteAllText(Path.Combine(basis, ledger), $"{format}\n{fingerprint}\n{(s1 ? "2,8" : "1,2")}\n2\n");
            new StoryRandomizerRules(OpenWorldFeatures.None, true, 1, 1, false).Store(basis, identity, fingerprint, seed);

            var shuffle = new CampaignProfile(game, number, PlayMode.Shuffle);
            var legacy = new CampaignProfile(game, number, PlayMode.Nuzlocke);
            shuffle.Initialize();
            if (!legacy.HasLegacyNuzlocke || Directory.Exists(legacy.Root) || File.Exists(Path.Combine(shuffle.Saves, "123", sub, "Data1")))
                throw new InvalidOperationException("Legacy saves were missed or mixed into Shuffle.");

            var settings = SettingsWorkspace.LoadProfile(legacy, () => false);
            string prefix = s1 ? "s1" : "s2";
            string target = Path.Combine(legacy.Saves, "123", sub, "Data1");
            string imported = Path.Combine(legacy.Config, "SuikodenRandomizer", campaignDirectory);
            if (!File.ReadAllBytes(target).SequenceEqual(native.SourceBytes) ||
                !File.ReadAllBytes(Path.Combine(imported, main)).SequenceEqual(File.ReadAllBytes(Path.Combine(basis, main))) ||
                !File.ReadAllBytes(Path.Combine(imported, ledger)).SequenceEqual(File.ReadAllBytes(Path.Combine(basis, ledger))) ||
                !StoryRandomizerRules.Load(imported, identity, fingerprint, seed).PermanentLosses ||
                !settings.GetBoolean(prefix + ".story.PermanentRosterLosses") || settings.GetBoolean(prefix + ".includeHero") ||
                legacy.LaunchInfo("steam.exe").ArgumentList.Last() != Path.Combine(legacy.Loader, "core", "BepInEx.Unity.IL2CPP.dll"))
                throw new InvalidOperationException("The legacy profile did not keep the save and bindings together.");
            legacy.Initialize();
            native.EnsureUnchanged();
        }
    }

    internal static string SyntheticS2Save() => JsonSerializer.Serialize(new
    {
        date_time_now = "2026/01/01 1:00:00",
        game_data = new { bozu_name = "Fixture", area_no = 0, town_no = 0, map_no = 0 },
        party_data = new { party_cha_no = new[] { 1, 2 }, gold = 0 },
        chara_data = new { ckd_info = new int[84], c_kotei_dat = new int[84], c_varia_dat = new int[84] },
        event_flag = Array.Empty<int>()
    });

    internal static string SyntheticSave() => JsonSerializer.Serialize(new
    {
        playerName = "Test",
        playerCName = "Fixture",
        date_time_now = "2026/01/01 1:00:00",
        playTime = 10,
        member_flag = new int[110],
        storyFlagS = new int[1],
        tmpEventFlagS = new int[1],
        party_data = new
        {
            vil_no = 0,
            map_no = 0,
            area_no = 0,
            x = 0,
            y = 0,
            mochi_kin = 0,
            player_kazu = 1,
            chara_code = new[] { 8 },
            narabi = new[] { 0 },
            b_chara = new[] { 8 }
        },
        player_base = CombatCatalog.NormalCombatIds.Concat(new[] { CombatCatalog.TirId, CombatCatalog.TedId, CombatCatalog.OdessaId })
            .Select(id => new
            {
                chara_no = id,
                level = 1,
                exp = 0,
                hp = 10,
                max_hp = 10,
                status = 0,
                item_kazu = 0,
                magic_point = new int[5],
                noryoku = new int[6],
                seicho_type = new int[7],
                item = Array.Empty<int>(),
                buki_data = new { buki_id = 1, level = 1, monsyo = new int[6] },
                monsyo_data = (object?)null
            })
    });
}
