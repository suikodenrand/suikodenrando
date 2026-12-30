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
        HeadquartersBoundary();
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
        CampaignRecordChecks.CheckStatus(runtime.CampaignRules, permanent: false);
        Require(runtime.Profile.IncludesTir && ToranOpenParty.Current is null, "Ordinary Shuffle did not honor Include Tir or enabled permanent losses.");
        OriginalSceneLookup();
        configured = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!runtime.Profile.IncludesTir && runtime.Profile.GetDonor(tir) == tir, "Permanent Death shuffled Tir.");
        CampaignRecordChecks.CheckStatus(runtime.CampaignRules, permanent: true);
        string lossFingerprint = runtime.Profile.Fingerprint;
        var roster = ToranOpenParty.Current!;
        var game = OldSrcBase.game_work;
        game.shiro_data.level = 1;
        game.playerCName = "Toran";
        game.member_flag[3] = 3;
        Require(ToranOpenParty.CanChoose(roster, 10) && !ToranOpenParty.CanChoose(roster, 3) && !ToranOpenParty.CanChoose(roster, 5),
            "A native reserve was lost or a suspended/unrecruited fighter appeared.");
        game.party_data.b_chara[0] = 2;
        Require(!ToranOpenParty.CanRemove(roster, tir) && !ToranOpenParty.TryExchange(roster, 10, 2),
            "The roster displaced a required story actor.");
        ToranOpenParty.Knockout(1);
        ToranOpenParty.Knockout(2);
        Require(!ToranOpenParty.IsLost(tir) && ToranOpenParty.IsLost(2) && ToranOpenParty.CanRecoverWipe(roster),
            "A native story KO or living reserve was missed.");
        Require(ToranOpenParty.ActiveRoles().Contains(2), "A fighter was detached while battle owned its rows.");
        CampaignWipeExit.Postfix(0);
        ToranOpenParty.RemoveFallen();
        Require(!ToranOpenParty.ActiveRoles().Contains(2) && AvatarNativeData.FindBase(2).hp == 0 &&
            !ToranOpenParty.CanChoose(roster, 2) && game.party_data.b_chara[0] == -1 &&
            ToranOpenParty.FallenNames().SequenceEqual([ToranOpenParty.Name(roster, 2)]) &&
            ToranOpenParty.TryExchange(roster, 10), "A locked casualty occupied a slot, disappeared from Fallen or blocked a reserve.");
        void ForcedRejoin(bool lost)
        {
            // Village script vb5a2:0:6 adds Gremio, moves and waits, then locks him.
            var party = game.party_data;
            byte oldMap = party.field_village_flag;
            party.field_village_flag = 0;
            var events = OldSrcBase.global_work.eventdat_c;
            events.eventDoingF = 1;
            int flags = game.member_flag[2];
            int slot = P_player_c.LoadPlayer(2);
            Require(slot >= 0 && P_player_c.AddPlayer(slot) >= 0, "Forced Gremio join failed.");
            bool Present() => party.narabi.Take(party.player_kazu).Contains((sbyte)slot) && party.chara_code[slot] == 2;
            var fighter = AvatarNativeData.FindBase(2);
            for (int tick = 0; tick < 3; tick++)
            {
                fighter.hp = 27;
                ToranOpenParty.RemoveFallen();
                Require(Present() != lost &&
                    fighter.hp == (lost ? 0 : 27), "A forced join displaced a living role or a script heal revived a casualty.");
            }
            party.b_chara[0] = 2;
            events.eventDoingF = 0;
            fighter.hp = 27;
            ToranOpenParty.RemoveFallen();
            Require(Present() != lost && fighter.hp == (lost ? 0 : 27) &&
                party.b_chara[0] == (lost ? -1 : 2) && game.member_flag[2] == flags, "Required story state changed at the end of an event.");
            party.b_chara[0] = -1;
            fighter.hp = 27;
            ToranOpenParty.RemoveFallen();
            if (lost)
                Require(fighter.hp == 0 && !ToranOpenParty.ActiveRoles().Contains(2) && ToranOpenParty.IsLost(2) &&
                    !ToranOpenParty.CanChoose(ToranOpenParty.Current!, 2) && !ToranOpenParty.TryExchange(ToranOpenParty.Current!, 2),
                    "A later story appearance made a casualty selectable again.");
            else
                Require(fighter.hp == 27 && Present() && P_player_c.DelPlayer(slot) >= 0,
                    "An ordinary Shuffle actor was affected by casualty cleanup.");
            party.field_village_flag = oldMap;
        }
        ForcedRejoin(true);
        runtime.SaveStory("one");
        configured = StoryRandomizerRules.Original;
        NewShuffle();
        runtime.LoadStory("ordinary-s1");
        Require(ToranOpenParty.Current is null && ToranOpenParty.FallenNames().Length == 0,
            "An ordinary save acquired the loss roster.");
        int nativeSlot = 12;
        game.party_data.field_village_flag = 0;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref nativeSlot) && nativeSlot == 12,
            "Gregminster changed an ordinary Shuffle load.");
        game.party_data.field_village_flag = 1;
        ForcedRejoin(false);
        runtime.Profile = AvatarShuffleProfile.Create(seed);
        Require(runtime.Profile.Fingerprint == lossFingerprint, "The fixed-Tir binding differs from legacy Nuzlocke.");
        CampaignRecordChecks.Check(1, "one", runtime.LoadStory, AvatarRuntime.CheckUnbound);
        runtime.LoadStory("one");
        CampaignRecordChecks.CheckStatus(runtime.CampaignRules, permanent: true);
        Require(ToranOpenParty.IsLost(2) && !ToranOpenParty.IsLost(10), "Reload with Permanent Death off lost the saved casualty ledger.");
        ForcedRejoin(true);
        runtime.SaveStory("legacy-resaved-s1");
        Require(StoryRandomizerRules.Load(AvatarRuntime.Folder, "legacy-resaved-s1", lossFingerprint, seed).PermanentLosses,
            "Saving a loaded Nuzlocke campaign used the current preference.");
        GregminsterBridge(runtime);
        FallenScenes(runtime);
        configured = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!ToranOpenParty.IsLost(2), "A new campaign inherited another run's casualties.");
        runtime.UseFixedRoster();
        runtime.StartStory();
        AvatarPlugin.StoryRules = StoryRandomizerRules.Original;
        Require(ToranOpenParty.Current is null, "A fixed party activated the incompatible roster.");
        AvatarRuntime.Current = null;

        FallenSevenSeals();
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

    private static void HeadquartersBoundary()
    {
        const int tir = CombatCatalog.TirId, viktor = 35;
        int[] active = [tir, 2, 6, 1, viktor];
        WipeChecks.Start(active, 10);
        ToranCampaign.Current = null;
        var runtime = AvatarRuntime.Current = new() { Profile = AvatarShuffleProfile.Create("story-roster") };
        AvatarPlugin.StoryRules = new(OpenWorldFeatures.None, true, 1, 1, false);
        runtime.StartStory();
        var game = OldSrcBase.game_work;
        var battle = BattleBase.battle_work;
        var run = ToranOpenParty.Current!;
        Require(game.shiro_data.level == 0 && run.IsNuzlocke && !run.CanLoseFighters, "An opening Shuffle battle can cause permanent losses.");
        game.party_data.field_village_flag = 1;
        game.party_data.b_chara[0] = viktor;
        CampaignWipeStart.Prefix();
        for (int i = 1; i <= active.Length; i++)
        {
            ToranOpenParty.Knockout(i);
            ToranOpenParty.Knockout(i);
            Require(CampaignPartyRevive.Prefix(i), "An opening KO blocked native revival.");
        }
        battle.flg_table[2] = true;
        CampaignWipeExit.Prefix();
        CampaignWipeExit.Postfix(-1);
        int result = -17;
        Require(CampaignWipeContinue.Prefix(ref result) && result == -17 && !ToranOpenParty.CanRecoverWipe(run) &&
            !ToranOpenParty.RestoreWipeParty(run) && run.Record.Lost.Count == 0 && ToranOpenParty.FallenNames().Length == 0 &&
            ToranOpenParty.ActiveRoles().SequenceEqual(active) && game.party_data.b_chara[0] == viktor,
            "A pre-HQ wipe removed a fighter, took over Continue or broke the formation.");
        runtime.SaveStory("before-hq");
        runtime.LoadStory("before-hq");
        run = ToranOpenParty.Current!;
        Require(!run.CanLoseFighters && run.Record.Lost.Count == 0, "An early reload switched on casualties.");

        // Toran Lake Castle, vb5:1:0. Entering the boss room does not create HQ.
        game.party_data.field_village_flag = 0;
        game.party_data.area_no = 1;
        game.party_data.vil_no = 4;
        game.party_data.map_no = 1;
        ToranOpenParty.Knockout(5);
        Require(!ToranOpenParty.IsLost(viktor), "Viktor was lost before recruitment opened.");
        game.shiro_data.level = 1;
        ToranOpenParty.Knockout(5);
        Require(!run.CanLoseFighters && run.Record.Lost.Count == 0, "The Dragon victory alone admitted a casualty before naming.");
        game.playerCName = "Custom";
        ToranOpenParty.RemoveFallen();
        Require(run.Record.Lost.Count == 0 && ToranOpenParty.ActiveRoles().SequenceEqual(active),
            "Establishing HQ retroactively converted an ordinary KO.");
        ToranOpenParty.Knockout(5);
        ToranOpenParty.Knockout(5);
        Require(run.Record.Lost.Count == 1 && ToranOpenParty.IsLost(viktor) && !CampaignPartyRevive.Prefix(5),
            "The first KO at HQ level one did not record Viktor exactly once.");
        CampaignWipeExit.Postfix(0);
        runtime.SaveStory("after-hq");
        runtime.LoadStory("after-hq");
        Require(ToranOpenParty.IsLost(viktor) && !ToranOpenParty.ActiveRoles().Contains(viktor),
            "A post-HQ casualty returned on reload.");
        for (byte level = 1; level <= 4; level++)
        {
            game.shiro_data.level = level;
            Require(ToranOpenParty.Current!.CanLoseFighters, "An HQ upgrade disabled Permanent Death.");
        }
        game.shiro_data.level = 0;
        runtime.LoadStory("before-hq");
        ToranOpenParty.Knockout(2);
        Require(!ToranOpenParty.Current!.CanLoseFighters && ToranOpenParty.FallenNames().Length == 0,
            "Loading an earlier save inherited the later campaign's HQ or losses.");
        game.shiro_data = null!;
        Require(!ToranOpenParty.Current!.CanLoseFighters, "Missing HQ data admitted a new casualty.");
        game.shiro_data = new() { level = 255 };
        Require(!ToranOpenParty.Current!.CanLoseFighters, "Invalid HQ data admitted a new casualty.");
        AvatarRuntime.Current = null;
        AvatarPlugin.StoryRules = StoryRandomizerRules.Original;
        Console.WriteLine("S1 Shuffle Permanent Death passed pre-HQ KOs, revival, wipe, recruitment, HQ upgrades and earlier/later saves.");
    }

    private static void FallenSevenSeals()
    {
        const int tir = CombatCatalog.TirId;
        var open = WipeChecks.Start([tir, 2, 6, 1, 3, 4], 10, 14);
        open.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke);
        Require(ToranOpenParty.Current!.CanLoseFighters && OldSrcBase.game_work.shiro_data.level == 0,
            "Seven Seals inherited the story recruitment gate.");
        ToranOpenParty.Knockout(2);
        ToranOpenParty.Knockout(3);
        CheckBattleRevival();
        CampaignWipeExit.Postfix(0);
        Require(ToranOpenParty.ActiveRoles().SequenceEqual([tir, 1, 3, 4]) &&
            ToranOpenParty.FallenNames().Length == 2 && ToranFallen.CurrentStory == null &&
            ToranOpenParty.TryExchange(open, 10) && ToranOpenParty.TryExchange(open, 14),
            "Seven Seals did not make room for six living fighters or activated Shuffle scene logic.");
        int slot = 42;
        OldSrcBase.game_work.party_data.field_village_flag = 0;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref slot) && slot == 42,
            "The Gregminster Shuffle preload guard affected Seven Seals.");
        OriginalSceneLookup();
        OldSrcBase.game_work.party_data.field_village_flag = 1;
        AvatarNativeData.FindBase(2).hp = 90;
        CampaignWipeStart.Prefix();
        Require(AvatarNativeData.FindBase(2).hp == 0 && !ToranOpenParty.TryExchange(open, 2, 14),
            "Seven Seals restored a fallen recruit after healing.");
        var picker = new Teventf4_c { func_work = new() { p_kazu = 2, pool = [2, 6] } };
        StoryFallenCandidates.Postfix(picker);
        Require(picker.func_work.p_kazu == 0, "A fallen Seven Seals fighter appeared in the native reserve pool.");
        ToranOpenParty.Save(open, "fallen-open");
        var restored = ToranCampaign.Current = new() { Options = open.Options };
        ToranOpenParty.Restore(restored, "fallen-open");
        Require(ToranOpenParty.ActiveRoles().Length == 6 && ToranOpenParty.FallenNames().Length == 2,
            "Seven Seals lost its party or fallen recruits after reload.");
        restored.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Roster);
        AvatarNativeData.FindBase(2).hp = 87;
        var revived = BattleBase.battle_work.pm_data[2];
        revived.hp = 87;
        revived.dead_flg = 0;
        CampaignPartyRevivalGuard.Postfix();
        Require(CampaignPartyRevive.Prefix(2) && revived.hp == 87 && revived.dead_flg == 0,
            "A normal campaign blocked an ordinary revival.");
        ToranOpenParty.RemoveFallen();
        picker.func_work.pool = [2, 6];
        picker.func_work.p_kazu = 2;
        StoryFallenCandidates.Postfix(picker);
        Require(AvatarNativeData.FindBase(2).hp == 87 && ToranOpenParty.FallenNames().Length == 0 &&
            picker.func_work.p_kazu == 2,
            "Ordinary Open World enforced a prior Permanent Death roster.");
    }

    private static void CheckBattleRevival()
    {
        var battle = BattleBase.battle_work;
        var party = ToranOpenParty.ActiveRoles();
        var lost = battle.pm_data[2];
        var second = battle.pm_data[3];
        var normal = battle.pm_data[4];
        var hero = battle.pm_data[1];
        var enemy = new BattlerState { hp = 93 };
        battle.pm_data.Add(enemy);
        lost.hp = 12;
        lost.dead_flg = 0;
        Require(!CampaignPartyRevive.Prefix(2) && lost is { hp: 0, dead_flg: 1, finished_flg: 1 },
            "A recorded casualty reached the native revival swap.");
        lost.hp = 12;
        second.hp = 25;
        second.dead_flg = 0;
        hero.hp = normal.hp = 42;
        hero.dead_flg = normal.dead_flg = 0;
        CampaignPartyRevivalGuard.Postfix();
        Require(CampaignPartyRevive.Prefix(1) && CampaignPartyRevive.Prefix(4) &&
            CampaignPartyRevive.Prefix(0) && CampaignPartyRevive.Prefix(7) &&
            hero.hp == 42 && normal.hp == 42 && enemy.hp == 93 &&
            lost.hp == 0 && second is { hp: 0, dead_flg: 1, finished_flg: 1 } &&
            ToranOpenParty.ActiveRoles().SequenceEqual(party),
            "Delayed healing restored a casualty, changed the formation or affected a non-casualty.");
    }

    private static void GregminsterBridge(AvatarRuntime runtime)
    {
        // Loaded story-roster campaign with Gremio's donor already lost.
        WipeChecks.Start([CombatCatalog.TirId, 6, 1], 2);
        ToranCampaign.Current = null;
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        party.field_village_flag = 0;
        int ted = P_player_c.LoadPlayer(108);
        Require(ted >= 0 && P_player_c.AddPlayer(ted) == 4 && ToranOpenParty.IsLost(2),
            "Missing Gregminster return party or recorded loss.");
        int[] active = [CombatCatalog.TirId, 6, 1, 108];

        // Replay the old load / map tick / delayed add boundary. Native AddPlayer
        // increments the count before dereferencing this now empty resident.
        int pending = P_player_c.LoadPlayer(2);
        Require(pending >= 0 && game.player_data[pending]?.chara_id == 2, "Failed to stage Gremio.");
        ToranOpenParty.RemoveFallen();
        Require(game.player_data[pending] == null && party.chara_code[pending] == -1,
            "The pre-fix path did not reproduce the stale slot.");

        void Cross()
        {
            var original = party.narabi.ToArray();
            var members = game.member_flag.ToArray();
            // va1_func00 schedules va1_func01 only for a nonnegative result.
            foreach (int role in new[] { 108, 6, 1, 2 })
            {
                if (party.chara_code.Contains((short)role)) continue;
                int slot = 0;
                if (StoryFallenGregminsterPreload.Prefix(role, ref slot)) slot = P_player_c.LoadPlayer(role);
                ToranOpenParty.RemoveFallen();
                Require(slot == -1, "A future AddPlayer would use a cleared slot.");
            }
            Require(ToranOpenParty.ActiveRoles().SequenceEqual(active) && party.narabi.SequenceEqual(original) &&
                game.member_flag.SequenceEqual(members) && !party.chara_code.Contains((short)2) &&
                ToranOpenParty.IsLost(2) && AvatarNativeData.FindBase(2).hp == 0,
                "Crossing changed the party, flags or permanent loss.");
        }
        Cross();
        Cross();
        runtime.SaveStory("bridge-s1");
        runtime.LoadStory("bridge-s1");
        Cross();

        int result = 17;
        AvatarNativeData.FindBase(1).hp = 0;
        Require(StoryFallenGregminsterPreload.Prefix(1, ref result) &&
            StoryFallenGregminsterPreload.Prefix(108, ref result), "A KO or living preload was lost.");
        party.vil_no = 9;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref result), "The palace was treated as town.");
        party.vil_no = 0;
        party.map_no = 3;
        Cross();
        // Reproduce the inn reload after losing Pahn in the Clay Doll fight.
        // The initializer belongs to va1, including all 18 town interiors/maps.
        var ledger = ToranOpenParty.Current!.Record;
        if (!ledger.Recruited.Contains(6)) ledger.Register(6);
        Require(ledger.Lose(6), "Missing second permanent casualty.");
        ToranOpenParty.RemoveFallen();
        active = [CombatCatalog.TirId, 1, 108];
        runtime.SaveStory("bridge-inn-s1");
        runtime.LoadStory("bridge-inn-s1");
        Cross();
        Require(ToranOpenParty.IsLost(6) && !party.chara_code.Contains((short)6),
            "Pahn reappeared when loading the Gregminster inn.");
        RocklandSplit(runtime);
        for (byte room = 0; room < 18; room++)
        {
            party.map_no = room;
            Cross();
        }
        runtime.LoadStory("bridge-s1");
        party.map_no = 0;
        party.area_no = 1;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref result), "A different area changed.");
        party.area_no = 0;
        party.field_village_flag = 1;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref result), "A field load changed.");
        party.field_village_flag = 0;
        game.tmpEventFlagS[3] = 128;
        Require(StoryFallenGregminsterPreload.Prefix(2, ref result) && result == 17,
            "An inactive town callback or unrelated load changed the native result.");
        Console.WriteLine("S1 Gregminster stale slot reproduced, guarded crossings, reload and scope checks passed.");
    }

    private static void OriginalSceneLookup()
    {
        AnimeSPRITE sprite = null!;
        Require(StoryFallenSceneSprite.Prefix(2, ref sprite, out var state) && state == null && sprite == null,
            "The story sprite hook affected a different mode.");
    }

    private static void RocklandSplit(AvatarRuntime runtime)
    {
        // va2:3:11, offsets 167 and 174. The next EVENTPTPUT places
        // Gremio, Cleo, Pahn and Ted explicitly in Grady's office.
        var scene = new Event_c
        {
            eventComTMPindex = 1,
            eventComTMP = new([59, 5, 8, 2, 1, 6, 108, 52, 4, 2, 1, 77, 38, 1, 1, 77, 38, 6, 1, 77, 38, 108, 1, 77, 38])
        };
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        var village = OldSrcBase.global_work.village_c;
        party.vil_no = 1;
        party.map_no = 3;
        var residents = game.player_data.ToArray();
        var codes = party.chara_code.ToArray();
        var order = party.narabi.ToArray();
        var flags = game.member_flag.ToArray();
        var actors = village.v_work.party_chara.ToArray();
        foreach (var member in residents)
            if (member != null) member.field_data = new() { opd_data = new(runtime.MapDisplayId(member.chara_id)) };
        Require(scene.h2DACreateEvent(2) == null && scene.h2DACreateEvent(6) == null,
            "The old Rockland lookup unexpectedly found the fallen actors.");
        StoryFallenSceneOrder.Prefix(scene, out var sorting);
        try { scene.seiretuPartyMember(); }
        finally { StoryFallenSceneOrder.Finalizer(sorting); }
        Require(scene.eventComTMPindex == 7 && scene.eventComTMP[7] == 52 &&
            village.v_work.party_chara.Take(5).SequenceEqual(new short[] { 8, 2, 1, 6, 108 }),
            "Rockland split misread the next command.");

        AnimeSPRITE? Lookup(int role, bool native)
        {
            AnimeSPRITE result = null!;
            bool useOriginal = StoryFallenSceneSprite.Prefix(role, ref result, out var lookup);
            try
            {
                Require(useOriginal == native && village.fm_party_data == party,
                    "The living sprite lookup saw an actor count instead of the actual party.");
                return useOriginal ? scene.h2DACreateEvent(role) : result;
            }
            finally { StoryFallenSceneSprite.Finalizer(lookup); }
        }

        void Place()
        {
            var view = village.fm_party_data;
            var seen = new System.Collections.Generic.HashSet<IntPtr>();
            for (int i = 0; i < scene.eventComTMP[8]; i++)
            {
                int role = scene.eventComTMP[9 + 4 * i];
                for (int layer = 0; layer < 3; layer++)
                {
                    var sprite = Lookup(role, role is 1 or 108);
                    Require(sprite is { anime_no: 1 } && sprite.opd_data.Donor == runtime.MapDisplayId(role) &&
                        seen.Add(sprite.Pointer) && view == village.fm_party_data, "Wrong or shared scene sprite.");
                }
            }
        }

        Require(runtime.MapDisplayId(2) == 31 && runtime.MapDisplayId(6) == 16, "Choice 8 seed changed.");
        Place();
        StoryFallenSceneActors.Prefix(out var draw);
        try
        {
            Require(draw != null && village.fm_party_data.player_kazu == 5, "No follower view.");
            Place();
            Require(village.fm_party_data.player_kazu == 5, "Nested lookup lost the follower count.");
        }
        finally { StoryFallenSceneActors.Finalizer(draw); }
        runtime.MissingProxy = 2;
        Require(Lookup(2, false)?.opd_data.Donor == 31, "Original donor fallback remapped the role twice.");
        runtime.MissingArtwork = 31;
        Require(Lookup(2, true) == null, "An unrelated sprite was substituted for missing artwork.");
        runtime.MissingProxy = runtime.MissingArtwork = -1;
        Require(village.fm_party_data == party && party.player_kazu == 3 && game.player_data.SequenceEqual(residents) &&
            party.chara_code.SequenceEqual(codes) && party.narabi.SequenceEqual(order) && game.member_flag.SequenceEqual(flags) &&
            ToranOpenParty.ActiveRoles().SequenceEqual([8, 1, 108]) && ToranOpenParty.IsLost(2) && ToranOpenParty.IsLost(6) &&
            AvatarNativeData.FindBase(2).hp == 0 && AvatarNativeData.FindBase(6).hp == 0,
            "Creating the scene altered deployment, flags or permanent losses.");
        for (int i = 0; i < actors.Length; i++) village.v_work.party_chara[i] = actors[i];
        party.vil_no = 0;
        Console.WriteLine("Rockland va2:3:11 field sprites passed explicit and follower placement with two saved losses.");
    }

    private static void FallenScenes(AvatarRuntime runtime)
    {
        const int tir = CombatCatalog.TirId;
        WipeChecks.Start([tir, 2, 6, 1, 3, 4], 10, 14);
        ToranCampaign.Current = null;
        var run = ToranOpenParty.Current!;
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        var village = OldSrcBase.global_work.village_c;
        party.field_village_flag = 0;
        OldSrcBase.global_work.eventdat_c.eventDoingF = 1;
        party.narabi = [0, 4, 1, 5, 2, 3];
        party.member = [2, 1, 6, 255, 255, 255];
        party.b_chara = [2, 1, 6, -1, -1, -1];
        party.narabi_log = [0, 4, 1, 5, 2, 3];
        AvatarNativeData.FindBase(3).hp = 0;
        ToranOpenParty.RemoveFallen();
        Require(ToranOpenParty.ActiveRoles().SequenceEqual([tir, 3, 4, 6, 1]) &&
            !ToranOpenParty.IsLost(3) && party.b_chara[1] == 1 && party.b_chara[2] == 6,
            "A legacy stand-in was retained, an ordinary KO was promoted or living order changed.");
        AvatarNativeData.FindBase(3).hp = 30;
        game.shiro_data.level = 2;
        game.playerCName = "Toran";
        ToranOpenParty.Knockout(3); // Battle order differs from formation order.
        CheckBattleRevival();
        CampaignWipeExit.Postfix(0);
        Require(ToranOpenParty.ActiveRoles().SequenceEqual([tir, 3, 4, 1]) &&
            ToranOpenParty.FallenNames().Length == 2 && party.b_chara[1] == 1 &&
            !party.b_chara.Contains((sbyte)6) && party.member[0] == 2 && party.member[2] == 6 &&
            party.narabi_log.SequenceEqual(new sbyte[] { 0, 4, 5, 3, -1, -1 }),
            "A second casualty broke native formation or chapter locks.");
        int staged = P_player_c.LoadPlayer(2);
        int other = P_player_c.LoadPlayer(10);
        CampaignWipeStart.Prefix();
        Require(staged >= 0 && other >= 0 && party.chara_code[staged] == -1 && game.player_data[staged] == null &&
            party.chara_code[other] == 10 && game.player_data[other]?.chara_id == 10,
            "A staged casualty remained or pre-battle cleanup removed a living staged character.");
        Require(ToranOpenParty.TryExchange(run, 10) && ToranOpenParty.TryExchange(run, 14),
            "Could not field six living characters after two losses.");
        int[] alive = [tir, 3, 4, 1, 10, 14];
        village.mapVillage.party_member_id = [108, 2, 1, 6];
        var tower = new Event_c { eventComTMP = new([31, 1, 31, 3, 31, 2, 31, 0, 10, 5]), eventComTMPindex = 1 };
        game.member_flag[2] = 2;
        Require(!StoryFallenJoin.Prefix(tower) && tower.eventComTMPindex == 2 && game.member_flag[2] == 11,
            "va4:10:10 did not keep the lost role's join flags.");
        tower.eventComTMPindex++;
        Require(!StoryFallenJoin.Prefix(tower) && tower.eventComTMPindex == 4 && tower.BaseLevelChecks == 2,
            "A second local PADD skipped the next instruction or missed HQ state.");
        tower.eventComTMPindex++;
        Require(StoryFallenJoin.Prefix(tower) && tower.eventComTMPindex == 5, "Cleo's living return was intercepted.");
        var morning = new Event_c { eventComTMP = new([31, 255, 2, 50, 0, 0, 3, 5, 51]), eventComTMPindex = 1 };
        Require(!StoryFallenJoin.Prefix(morning) && morning.eventComTMPindex == 3 &&
            ToranOpenParty.ActiveRoles().SequenceEqual(alive), "vb5a2:0:6 displaced a fighter or skipped the next movement.");
        AvatarNativeData.FindBase(6).hp = 50;
        StoryFallenDuel.Prefix(new() { g_ikki_no = 2 });
        StoryFallenDuel.Prefix(new() { g_ikki_no = 3 });
        Require(AvatarNativeData.FindBase(6).hp == 50, "A Tir duel changed another actor.");
        StoryFallenDuel.Prefix(new() { g_ikki_no = 1 });
        Require(AvatarNativeData.FindBase(6).hp == 0 && AvatarNativeData.FindBase(3).hp == 30,
            "A forced pre-duel heal survived or a living actor changed.");
        runtime.SaveStory("fallen-six");
        runtime.LoadStory("fallen-six");
        run = ToranOpenParty.Current!;
        ToranOpenParty.RemoveFallen();
        Require(ToranOpenParty.ActiveRoles().SequenceEqual(alive) && ToranOpenParty.FallenNames().Length == 2 &&
            !ToranOpenParty.TryExchange(run, 6, 4) && !ToranOpenParty.TryExchange(run, 2, 3),
            "A saved formation lost its living fighters or redeployed a casualty.");
        foreach (int role in new[] { 2, 6 })
        {
            int slot = 0;
            Require(!StoryFallenGregminsterPreload.Prefix(role, ref slot) && slot == -1 &&
                ToranOpenParty.ActiveRoles().SequenceEqual(alive), "A Gregminster preload disturbed six living fighters.");
        }
        var picker = new Teventf4_c { func_work = new() { p_kazu = 4, cursol = 3, page = 1, pool = [2, 35, 6, 17] } };
        StoryFallenCandidates.Postfix(picker);
        var page = picker.func_work;
        Require(page.pool.Take(page.p_kazu).SequenceEqual(new byte[] { 35, 17 }) && page.cursol == 1 && page.page == 0,
            "Mathiu's native add list changed order or included a fallen hero.");
        page.p_kazu = 2;
        page.pool = [2, 6];
        StoryFallenCandidates.Postfix(picker);
        Require(page.p_kazu == 0 && page.cursol == 0 && page.pool[0] == tir, "Empty native list points at an invalid preview.");

        // Five characters can leave without invalidating Gremio's scene. The
        // village actor list and native bytecode still include both role IDs.
        foreach (int role in alive.Skip(1).Reverse())
        {
            party.b_chara[1] = -1;
            Require(ToranOpenParty.TryExchange(run, -1, role), "Could not set up the solo scene.");
        }
        var order = new Event_c { eventComTMP = new([59, 2, 8, 2, 52, 255, 50, 64]), eventComTMPindex = 1 };
        StoryFallenSceneOrder.Prefix(order, out var stage);
        try
        {
            Require(stage != null && village.fm_party_data.player_kazu == 2 && party.player_kazu == 1,
                "A scene borrowed a combat slot or missed the scripted role.");
            order.seiretuPartyMember();
        }
        finally { StoryFallenSceneOrder.Finalizer(stage); }
        Require(order.eventComTMPindex == 4 && village.fm_party_data == party, "JUNBAN desynchronized the event or leaked its count.");
        StoryFallenSceneActors.Prefix(out var draw);
        try
        {
            Require(order.SetPartyHuman().SequenceEqual(new short[] { 2 }) && ToranOpenParty.ActiveRoles().SequenceEqual([tir]),
                "The native follower actor was absent or deployable.");
        }
        finally { StoryFallenSceneActors.Finalizer(draw); }
        Require(village.fm_party_data == party && party.player_kazu == 1, "The scene count escaped its actor constructor.");
        order.eventComTMPindex = 1;
        order.eventComTMP[3] = 1;
        StoryFallenSceneOrder.Prefix(order, out var ordinary);
        Require(ordinary == null, "A scene with no losses received a synthetic actor.");
        Console.WriteLine("S1 Fallen formation, legacy migration, actor staging, duel, castle and reload checks passed.");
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
