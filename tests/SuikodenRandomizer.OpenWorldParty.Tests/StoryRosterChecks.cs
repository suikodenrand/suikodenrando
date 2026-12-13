using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Scenes;

internal static class StoryRosterChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        const int tir = CombatCatalog.TirId;
        WipeChecks.Start([tir, 2], 10);
        ToranCampaign.Current = null;
        var runtime = AvatarRuntime.Current = new();
        const string seed = "story-roster";
        StoryRandomizerRules configured = StoryRandomizerRules.Original;
        void NewShuffle()
        {
            AvatarPlugin.StoryRules = configured;
            runtime.Profile = AvatarShuffleProfile.Create(seed, configured.IncludeHeroInNewShuffle(requested: true));
            runtime.StartStory();
        }
        NewShuffle();
        runtime.SaveStory("ordinary-s1");
        Require(runtime.Profile.IncludesTir && ToranOpenParty.Current is null, "Ordinary Shuffle did not honor Include Tir or enabled permanent losses.");
        configured = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!runtime.Profile.IncludesTir && runtime.Profile.GetDonor(tir) == tir, "Permanent Death shuffled Tir.");
        string lossFingerprint = runtime.Profile.Fingerprint;
        var roster = ToranOpenParty.Current!;
        var game = OldSrcBase.game_work;
        game.member_flag[3] = 3;
        Require(ToranOpenParty.CanChoose(roster, 10) && !ToranOpenParty.CanChoose(roster, 3) && !ToranOpenParty.CanChoose(roster, 5),
            "A native reserve was lost or a suspended/unrecruited fighter appeared.");
        game.party_data.member[0] = 2;
        Require(!ToranOpenParty.CanRemove(roster, tir) && !ToranOpenParty.TryExchange(roster, 10, 2),
            "The roster displaced a required story actor.");
        ToranOpenParty.Knockout(1);
        ToranOpenParty.Knockout(2);
        Require(!ToranOpenParty.IsLost(tir) && ToranOpenParty.IsLost(2) && ToranOpenParty.CanRecoverWipe(roster),
            "A native story KO or living reserve was missed.");
        ToranOpenParty.RemoveFallen();
        Require(ToranOpenParty.ActiveRoles().Contains(2) && AvatarNativeData.FindBase(2).hp == 0 &&
            !ToranOpenParty.CanChoose(roster, 2), "A required fallen story actor was removed or healed.");
        game.party_data.member[0] = 255;
        ToranOpenParty.RemoveFallen();
        Require(!ToranOpenParty.ActiveRoles().Contains(2) && ToranOpenParty.TryExchange(roster, 10),
            "An unlocked casualty occupied a slot or the native reserve could not join.");
        runtime.SaveStory("one");
        configured = StoryRandomizerRules.Original;
        NewShuffle();
        runtime.LoadStory("ordinary-s1");
        Require(ToranOpenParty.Current is null, "An ordinary save acquired the loss roster.");
        runtime.Profile = AvatarShuffleProfile.Create(seed);
        Require(runtime.Profile.Fingerprint == lossFingerprint, "The fixed-Tir binding differs from legacy Nuzlocke.");
        runtime.LoadStory("one");
        Require(ToranOpenParty.IsLost(2) && !ToranOpenParty.IsLost(10), "Reload with Permanent Death off lost the saved casualty ledger.");
        runtime.SaveStory("legacy-resaved-s1");
        Require(StoryRandomizerRules.Load(AvatarRuntime.Folder, "legacy-resaved-s1", lossFingerprint, seed).PermanentLosses,
            "Saving a loaded Nuzlocke campaign used the current preference.");
        configured = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!ToranOpenParty.IsLost(2), "A new campaign inherited another run's casualties.");
        runtime.UseFixedRoster();
        runtime.StartStory();
        AvatarPlugin.StoryRules = StoryRandomizerRules.Original;
        Require(ToranOpenParty.Current is null, "A fixed party activated the incompatible roster.");
        AvatarRuntime.Current = null;

        var open = WipeChecks.Start([tir], 2, 3, 47, 52);
        open.Options = new(recruitmentMode: OpenWorldRecruitmentMode.FieldExchange);
        var map = OldSrcBase.game_work.party_data;
        map.field_village_flag = 0; map.area_no = 0; map.vil_no = 25; map.map_no = 7;
        ToranOpenParty.NoteRecruitRoom(open, 2);
        var session = ToranOpenParty.Current!;
        Require(ToranOpenParty.CanSelectHere(session, 2) && !ToranOpenParty.CanSelectHere(session, 3),
            "Field Exchange offered a reserve met in a different room.");
        map.map_no++;
        Require(!ToranOpenParty.CanSelectHere(session, 2), "Field Exchange leaked across room boundaries.");
        map.map_no--;
        ToranOpenParty.Save(open, "meeting");
        var other = ToranCampaign.Current = new() { Options = open.Options };
        ToranOpenParty.Restore(other, "meeting");
        Require(ToranOpenParty.CanSelectHere(ToranOpenParty.Current!, 2), "Reload forgot an original recruitment room.");
        map.area_no = 1; map.vil_no = 2; map.map_no = 2;
        Require(ToranOpenParty.CanSelectHere(ToranOpenParty.Current!, 47), "Revisiting Lorelai's original room lost the exchange.");
        map.area_no = 4; map.vil_no = 1; map.map_no = 1;
        Require(ToranOpenParty.CanSelectHere(ToranOpenParty.Current!, 52), "Morgan's native event room was confused with its physical map number.");
        map.field_village_flag = 1;
        Require(!ToranOpenParty.CanSelectHere(ToranOpenParty.Current!, 47), "Field Exchange unlocked on the overworld.");
        AlternateEntrances();
        UnlocatedReserveRecovery();
    }

    private static void AlternateEntrances()
    {
        const int valeria = 36, lotte = 56;
        var run = WipeChecks.Start([CombatCatalog.TirId], valeria, lotte);
        run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.FieldExchange);
        var map = OldSrcBase.game_work.party_data;
        map.field_village_flag = 0;
        map.area_no = 3; map.vil_no = 2; map.map_no = 4;
        ToranOpenParty.NoteRecruitRoom(run, valeria);
        var session = ToranOpenParty.Current!;
        map.area_no = 10;
        Require(ToranOpenParty.CanSelectHere(session, valeria) && ToranOpenParty.CanSelectHere(session, lotte),
            "Returning through Rikon's other entrance lost a field recruit but kept the native one.");
        ToranOpenParty.NoteRecruitRoom(run, valeria);
        ToranOpenParty.Save(run, "rikon");
        var path = Path.Combine(ToranCampaign.BindingDirectory, "rikon.roster");
        var lines = File.ReadAllLines(path);
        Require(lines[4] == "36/3/2/4", "Changing entrances rewrote or duplicated the original meeting.");
        foreach (string entries in new[] { "36/10/2/4", "36/3/2/4,36/10/2/4" })
        {
            lines[4] = entries;
            File.WriteAllLines(path, lines);
            var saved = File.ReadAllBytes(path);
            ToranOpenParty.Restore(run, "rikon");
            session = ToranOpenParty.Current!;
            map.area_no = 3;
            Require(ToranOpenParty.CanSelectHere(session, valeria), "Loading a legacy alternate entrance lost the recruit.");
            map.map_no = 3;
            Require(!ToranOpenParty.CanSelectHere(session, valeria), "An alias unlocked the wrong floor.");
            map.map_no = 4;
            ToranOpenParty.Save(run, "rikon");
            Require(saved.SequenceEqual(File.ReadAllBytes(path)), "An existing roster was migrated on disk.");
        }
        var record = session.Record;
        record.NoteRoom(valeria, 0, 8, 0);
        Require(record.MetHere(valeria, 0, 7, 0) && record.MetHere(valeria, 11, 6, 0) &&
            record.MetHere(valeria, 11, 7, 0) && !record.MetHere(valeria, 11, 5, 0) &&
            !record.MetHere(lotte, 11, 7, 0), "Mt. Tigerwolf entrances lost or shared the wrong meeting.");
        record.NoteRoom(valeria, 9, 3, 1);
        Require(record.MetHere(valeria, 1, 42, 1) && record.MetHere(valeria, 9, 42, 1) &&
            !record.MetHere(valeria, 1, 3, 1), "Pirates' Fortress aliases matched the wrong village.");
    }

    private static void UnlocatedReserveRecovery()
    {
        var game = OldSrcBase.game_work = new();
        var run = ToranCampaign.Current = new() { Options = new(recruitmentMode: OpenWorldRecruitmentMode.FieldExchange) };
        var original = RecruitmentSceneRegistry.Entries.Select(site => site.SourceId).ToHashSet();
        var profile = Enumerable.Range(0, 100).Select(i => AvatarShuffleProfile.CreateOpenWorld("legacy-reserve-" + i, true))
            .First(p => original.Contains(p.GetOpenWorldStartingRoles().First) && !original.Contains(p.GetOpenWorldStartingRoles().Second));
        run.Runtime.Profile = profile;
        var (first, second) = profile.GetOpenWorldStartingRoles();
        int[] rest = CombatCatalog.NormalCombatIds.Where(id => id != first && id != second && id != CombatCatalog.TirId).ToArray();
        int[] unknown = rest.Where(id => !original.Contains(id)).Take(4).ToArray();
        int known = rest.First(original.Contains);
        foreach (int role in new[] { first, second, known }.Concat(unknown.Take(3)))
        {
            game.member_flag[role] = 9;
            ToranOpenParty.Register(run, role);
        }
        Require(ToranOpenParty.TryExchange(run, second) && ToranOpenParty.TryExchange(run, -1, second),
            "Could not dismiss a shuffled starter from the field party.");
        ToranOpenParty.Current!.Record.Lose(unknown[2]);
        ToranOpenParty.Save(run, "legacy");
        Require(File.ReadAllLines(Path.Combine(ToranCampaign.BindingDirectory, "legacy.roster")).Length == 4,
            "The migration fixture did not produce a pre-meeting-room roster.");
        var resumed = ToranCampaign.Current = new() { Options = run.Options };
        resumed.Runtime.Profile = profile; ToranOpenParty.Restore(resumed, "legacy");
        var party = ToranOpenParty.Current!;
        var map = game.party_data;
        var field = OldSrcBase.global_work.fmain_c;
        game.member_flag[unknown[3]] = 9;
        map.field_village_flag = 0; map.area_no = 0; map.vil_no = 3; map.map_no = 6;
        ToranOpenParty.NoteRecruitRoom(resumed, unknown[1]);
        map.field_village_flag = 1;
        map.area_no = 4; field.map_offsetX = 22; field.map_offsetY = 79;
        Require(!ToranOpenParty.CanSelectHere(party, first) && ToranOpenParty.CanSelectHere(party, second) &&
            ToranOpenParty.CanSelectHere(party, unknown[0]), "The field roster failed to distinguish an original-room starter from unlocated reserves.");
        Require(!ToranOpenParty.CanSelectHere(party, known) && !ToranOpenParty.CanSelectHere(party, unknown[1]) &&
            !ToranOpenParty.CanSelectHere(party, unknown[2]) && !ToranOpenParty.CanSelectHere(party, unknown[3]) &&
            !ToranOpenParty.CanSelectHere(party, CombatCatalog.TirId), "Recovery admitted a known-room, fallen, or unearned role.");
        field.field_apx = 1;
        Require(!ToranOpenParty.CanSelectHere(party, second), "Field Exchange opened aboard a ship.");
        field.field_apx = 0;
        ToranPartyMenu.Close();
        var list = WindowManager.Instance.menuWindow.menuCommon.windowList;
        list.SetData(new(["Items", "Rune", "Equip", "Formation", "Status", "Options", "Quit"]));
        OldSrcBase.sys_work.PadTrig = OldSrcBase.sys_work.PadRTrig = 0;
        G_cmd_c.command_work.step = 3;
        Require(ToranPartyMenu.Run() && list.VisibleCells.Any(cell => cell.leftText.text == "Party"),
            "The on-foot Party menu omitted an unlocated reserve.");
        Require(ToranOpenParty.TryExchange(party, unknown[0]) && ToranOpenParty.TryExchange(party, second),
            "The two unlocated reserves could not rejoin the actual field party.");
        Require(ToranPartyMenu.Run() && list.VisibleCells.All(cell => cell.leftText.text != "Party"),
            "A Field Exchange command remained when every available unlocated recruit was active.");
    }
}
