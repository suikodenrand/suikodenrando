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
        foreach (int number in new[] { 1, 2 }) CheckProjectedSlots(Path.Combine(game, "slots" + number), number);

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

    private static void CheckProjectedSlots(string game, int number)
    {
        const string plugin = "Suikoden_Fix.dll";
        string plugins = Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins")).FullName;
        File.WriteAllText(Path.Combine(plugins, plugin), "fixture");
        var shuffle = new CampaignProfile(game, number, PlayMode.Shuffle);
        var isolated = shuffle.PermanentDeathProfile();
        var workspace = SettingsWorkspace.LoadProfile(shuffle, () => false);
        workspace.SetBoolean($"s{number}.story.PermanentRosterLosses", true);
        isolated.Initialize();
        string current = Path.Combine(shuffle.Config, SettingsCatalog.FixFile);
        string stale = Path.Combine(isolated.Config, SettingsCatalog.FixFile);
        const string expanded = "[Misc]\nSaveSlots = 99\n";
        File.WriteAllText(stale, expanded);
        var original = RebuildFixture.Write(shuffle);
        var preview = DonorStatConversion.Preview(original, "slots", new ShufflePresets(workspace).ForRebuild());
        for (int slot = 1; slot <= 16; slot++) File.WriteAllText(RebuildFixture.Slot(isolated, slot), "occupied");
        string extra = RebuildFixture.Slot(isolated, 17);
        string backups = Path.Combine(game, "backups");
        ConvertedSavePlan Plan() => ConvertedSavePlan.Create(preview, isolated.Root, extra);
        void Expect(int count)
        {
            var layout = NativeSaveSlots.Read(isolated.Root);
            int actual = layout.ManualSlots;
            if (actual != count) throw new InvalidOperationException($"S{number} Permanent Death expected {count} slots, got {actual}.");
            int? suggestion = NativeSaveSlots.FindUnsavedSlot(layout, Path.GetDirectoryName(extra)!, Path.Combine(isolated.Root, "decoded"));
            if (suggestion != (count == 16 ? (int?)null : 17)) throw new InvalidOperationException("Incorrect empty slot suggestion.");
        }

        // SaveForPlay leaves the destination CFG alone when there is no source file.
        Expect(99);
        var staged = new ProfilePlugins(shuffle);
        SaveSlotLayout Pending(bool preset = false) => NativeSaveSlots.ReadForRebuild(isolated.Root, workspace, staged, preset);
        if (Pending().ManualSlots != 99 || Pending(true).ManualSlots != 16)
            throw new InvalidOperationException("Staging a preset missed the first Fix configuration.");
        staged.Set(plugin, false);
        Reject(() => NativeSaveSlots.ValidateOutput(extra, Pending()));
        staged.Set(plugin, true);
        workspace.Set("fix.SaveSlots", "20");
        if (Pending().ManualSlots != 20) throw new InvalidOperationException("The editor ignored a pending slot reduction.");
        workspace.Set("fix.SaveSlots", "-1");
        Reject(() => NativeSaveSlots.ValidateOutput(extra, Pending()));
        var pending = Plan();
        foreach (string cfg in new[] { "[Misc]\nSaveSlots=16", "[Misc]\nSaveSlots=-1", "[Misc]\n", "" })
        {
            File.WriteAllText(current, cfg);
            Expect(16);
            Reject(() => Plan());
            Reject(() => ConvertedSaveTransactions.Apply(pending, backups, () => false));
        }
        File.WriteAllText(current, expanded);
        var selection = new ProfilePlugins(shuffle);
        selection.Set(plugin, false);
        selection.Save();
        Expect(16);
        Reject(() => Plan());
        Reject(() => ConvertedSaveTransactions.Apply(pending, backups, () => false));
        selection.Set(plugin, true);
        selection.Save();
        var oldSelection = new ProfilePlugins(isolated);
        oldSelection.Set(plugin, false);
        oldSelection.Save();
        Expect(99);
        _ = Plan();

        foreach (string value in new[] { "-2", "0", "15", "100", "2147483648", "bad", "", "16\nSaveSlots=99" })
        {
            File.WriteAllText(current, "[Misc]\nSaveSlots=" + value);
            try { NativeSaveSlots.Read(isolated.Root); }
            catch (InvalidDataException error) when (error.Message.Contains("SaveSlots") && error.Message.Contains("99")) { continue; }
            throw new InvalidOperationException("Accepted invalid SaveSlots value " + value);
        }
        if (pending.Files.Any(file => File.Exists(file.Path)) || Directory.Exists(backups) || File.ReadAllText(stale) != expanded)
            throw new InvalidOperationException("Slot checks changed the destination or created backups.");
        original.EnsureUnchanged();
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
