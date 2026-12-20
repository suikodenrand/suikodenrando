using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

internal static class WipeChecks
{
    private const int Tir = CombatCatalog.TirId;

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    internal static ToranCampaign Start(int[] active, params int[] reserves)
    {
        var run = ToranCampaign.Current = new ToranCampaign();
        var game = OldSrcBase.game_work = new GAME_WORK();
        OldSrcBase.global_work = new();
        game.member_flag[Tir] = 9;
        foreach (int role in active.Concat(reserves).Where(role => role != Tir))
        {
            Check(ToranOpenParty.Register(run, role), "Duplicate fixture recruit.");
            game.member_flag[role] = 9;
        }
        foreach (int role in active.Where(role => role != Tir))
            Check(ToranOpenParty.TryExchange(run, role), "Fixture could not put a recruit into formation.");

        // Native battle rows are one-based. Their order can differ from the
        // physical resident slots, especially after a player edits formation.
        SetBattleRows(active);
        return run;
    }

    private static void SetBattleRows(params int[] active)
    {
        var battle = BattleBase.battle_work = new();
        battle.player_kazu = active.Length;
        battle.p_battle_data.Add(new());
        battle.pm_data.Add(new());
        foreach (int role in active)
        {
            battle.p_battle_data.Add(new() { player_data = OldSrcBase.global_work.player_manager.GetPlayerData((CHARACTER_ID)role) });
            battle.pm_data.Add(new() { hp = 0, dead_flg = 1 });
        }
    }

    // end_free destroys BATTLE_WORK before the queued game-over step runs.
    // Its own return code accounts for native formation-specific callbacks.
    private static void NativeCleanupReturned(int result)
    {
        BattleBase.battle_work = null!;
        CampaignWipeExit.Postfix(result);
    }

    private static bool NativeContinue()
    {
        int result = -17;
        bool dispatch = CampaignWipeContinue.Prefix(ref result);
        Check(dispatch ? result == -17 : result == 0, "Game-over dispatch returned the wrong result to the native scheduler.");
        return dispatch;
    }

    internal static void Run()
    {
        FullPartyWithOneReserve();
        LastFighter();
        LivingCombatants();
        CorruptBattleRows();
        OtherModes();
        CheckBattleReturn(0, 0);
        CheckBattleReturn(1, 0);
        CheckBattleReturn(1, 1);
        CheckNativeOutcomes();
        CheckNativeCallback();
        CheckStaleOrigins();
        Console.WriteLine("Nuzlocke wipe party and reserve checks passed.");
    }

    private static void FullPartyWithOneReserve()
    {
        int[] team = [3, 4, Tir, 1, 2, 6];
        const int reserve = 10;
        var run = Start(team, reserve);
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        party.narabi = [5, 1, 0, 3, 4, 2];
        var before = ToranOpenParty.ActiveRoles();
        var tir = AvatarNativeData.FindBase(Tir);
        var bench = AvatarNativeData.FindBase(reserve);
        tir.hp = 0;
        tir.status = ushort.MaxValue;
        tir.level = 29;
        tir.exp = 388;
        tir.magic_point = [0, 3, 1, 0, 0];
        bench.hp = 3;
        int[] knockedOut = team.Where(role => role != Tir).ToArray();
        foreach (int id in knockedOut) AvatarNativeData.FindBase(id).hp = 0;

        BattleBase.battle_work.pm_data[2].dead_flg = 0;
        BattleBase.battle_work.pm_data[4].hp = 11;
        // Only one KO ran its ordinary callback. The defeat handler has to
        // find all the others before it tests the surviving roster.
        ToranOpenParty.Knockout(1);
        Check(ToranOpenParty.CanRecoverWipe(run), "One genuine reserve should allow recovery.");
        Check(knockedOut.All(ToranOpenParty.IsLost) && !ToranOpenParty.IsLost(Tir), "Wipe lost the wrong shuffled role or missed a casualty.");
        Check(ToranOpenParty.CanRecoverWipe(run) && ToranOpenParty.ActiveRoles().SequenceEqual(before) && tir.hp == 0,
            "Repeated defeat detection changed the formation or revived Tir while battle still owned it.");

        Check(ToranOpenParty.RestoreWipeParty(run), "The valid six-member formation could not be recovered.");
        Check(ToranOpenParty.ActiveRoles().SequenceEqual([Tir]) && party.player_kazu == 1 && tir.hp == 1 && tir.status == 0 &&
            party.chara_code.SequenceEqual(new short[] { Tir, -1, -1, -1, -1, -1 }) && game.player_data.Skip(1).All(actor => actor is null),
            "Native return retained a companion or failed to revive Tir at precisely 1 HP.");
        Check(tir.level == 29 && tir.exp == 388 && tir.max_hp == 100 && tir.magic_point.SequenceEqual(new byte[] { 0, 3, 1, 0, 0 }) &&
            bench.hp == 3 && ToranOpenParty.CanChoose(run, reserve), "Recovery changed earned progress, rune charges or reserve HP.");
        Check(knockedOut.All(role => !ToranOpenParty.CanChoose(run, role) && !ToranOpenParty.Register(run, role)),
            "A casualty could be re-enlisted after recovery.");
        const string identity = "wipe-with-reserve";
        ToranOpenParty.Save(run, identity);
        var resumed = ToranCampaign.Current = new ToranCampaign();
        ToranOpenParty.Restore(resumed, identity);
        Check(knockedOut.All(ToranOpenParty.IsLost) && ToranOpenParty.TryExchange(resumed, reserve) &&
            ToranOpenParty.ActiveRoles().SequenceEqual([Tir, reserve]) && bench.hp == 3,
            "The post-wipe save restored a dead recruit or lost the surviving reserve.");
    }

    private static void LastFighter()
    {
        foreach (int[] team in new int[][] { [Tir], [1, 2, Tir, 3, 4, 6] })
        {
            var run = Start(team);
            OldSrcBase.game_work.member_flag[35] = 9;
            Check(!ToranOpenParty.CanRecoverWipe(run),
                "A dead Tir with no survivors escaped Continue using an unrecruited native character flag.");
            Check(team.Where(id => id != Tir).All(ToranOpenParty.IsLost) && !ToranOpenParty.IsLost(Tir),
                "Terminal defeat missed casualties or applied permadeath to Tir.");
        }
        var noLivingReserve = Start([Tir, 2], 10);
        AvatarNativeData.FindBase(10).hp = 0;
        Check(!ToranOpenParty.CanRecoverWipe(noLivingReserve), "A bench entry with zero HP counted as a living reserve.");
        var alreadyLost = Start([Tir, 2], 10);
        var battle = BattleBase.battle_work;
        var previous = battle.p_battle_data[2].player_data;
        battle.p_battle_data[2].player_data = OldSrcBase.global_work.player_manager.GetPlayerData((CHARACTER_ID)10);
        ToranOpenParty.Knockout(2);
        battle.p_battle_data[2].player_data = previous;
        Check(!ToranOpenParty.CanRecoverWipe(alreadyLost), "An earlier casualty counted as a survivor.");
    }

    private static void LivingCombatants()
    {
        var solo = Start([Tir], 2);
        Check(ToranOpenParty.CanRecoverWipe(solo), "Solo Tir lost the run while a living reserve remained.");
        ToranOpenParty.RestoreWipeParty(solo);
        Check(ToranOpenParty.ActiveRoles().SequenceEqual([Tir]) && AvatarNativeData.FindBase(Tir).hp == 1 &&
            ToranOpenParty.CanChoose(solo, 2), "A solo recovery consumed or automatically summoned the reserve.");

        var livingTir = Start([Tir, 2]);
        BattleBase.battle_work.pm_data[1].hp = 7;
        BattleBase.battle_work.pm_data[1].dead_flg = 0;
        Check(ToranOpenParty.CanRecoverWipe(livingTir), "A native defeat with Tir alive incorrectly sent the player to Continue.");
        ToranOpenParty.RestoreWipeParty(livingTir);
        Check(ToranOpenParty.ActiveRoles().SequenceEqual([Tir]) && AvatarNativeData.FindBase(Tir).hp == 1,
            "A surviving Tir did not return alone at 1 HP.");

        var livingAlly = Start([Tir, 2]);
        AvatarNativeData.FindBase(2).hp = 0;
        BattleBase.battle_work.pm_data[2].hp = 9;
        BattleBase.battle_work.pm_data[2].dead_flg = 0;
        Check(ToranOpenParty.CanRecoverWipe(livingAlly), "The only living recruited combatant could not save the run.");
        ToranOpenParty.RestoreWipeParty(livingAlly);
        Check(ToranOpenParty.ActiveRoles().SequenceEqual([Tir]) && !ToranOpenParty.IsLost(2) &&
            ToranOpenParty.TryExchange(livingAlly, 2), "A surviving incapacitated combatant failed to return to reserve.");

        // Some authored battles do not instantiate Tir as a combatant.
        foreach (bool alive in new[] { false, true })
        {
            var absentTir = Start([2]);
            AvatarNativeData.FindBase(Tir).hp = alive ? (ushort)7 : (ushort)0;
            Check(ToranOpenParty.CanRecoverWipe(absentTir) == alive && ToranOpenParty.IsLost(2),
                "An encounter without Tir ignored his canonical saved HP when his final recruit fell.");
        }
        var survivingReserve = Start([2], 10);
        AvatarNativeData.FindBase(Tir).hp = 0;
        Check(ToranOpenParty.CanRecoverWipe(survivingReserve), "An encounter without Tir ignored its living reserve.");
    }

    private static void CorruptBattleRows()
    {
        foreach (bool duplicate in new[] { false, true })
        {
            var run = Start([2, 3, Tir], 10);
            var work = BattleBase.battle_work;
            if (duplicate) work.p_battle_data[3].player_data = work.p_battle_data[1].player_data;
            else work.pm_data.RemoveAt(3);
            Check(!ToranOpenParty.CanRecoverWipe(run) && !ToranOpenParty.IsLost(2) && !ToranOpenParty.IsLost(3),
                "An incomplete or duplicate final battle row applied partial casualties.");
        }
    }

    private static void OtherModes()
    {
        foreach (var mode in new[] { OpenWorldRecruitmentMode.FieldExchange, OpenWorldRecruitmentMode.Roster })
        {
            var run = Start([Tir, 1], 2);
            run.Options = new(recruitmentMode: mode);
            Check(!ToranOpenParty.CanRecoverWipe(run) && !ToranOpenParty.IsLost(1), "A non-Nuzlocke campaign processed the wipe.");
        }
        var ordinary = Start([Tir, 1], 2);
        ordinary.Runtime.Profile = AvatarShuffleProfile.Create("ordinary");
        Check(!ToranOpenParty.CanRecoverWipe(ordinary), "An ordinary character shuffle was admitted for wipe recovery.");
        var inactive = Start([Tir, 1], 2);
        inactive.Runtime.IsActive = false;
        Check(!ToranOpenParty.CanRecoverWipe(inactive) && !ToranOpenParty.IsLost(1),
            "An inactive runtime admitted a battle from a different campaign.");
    }

    private static void CheckBattleReturn(byte overworld, byte transport)
    {
        var run = Start([Tir, 2], 10);
        var game = OldSrcBase.game_work;
        var party = game.party_data;
        var field = OldSrcBase.global_work.fmain_c;
        var flags = BattleBase.battle_work.flg_table;
        var tir = AvatarNativeData.FindBase(Tir);
        run.ParkedAirship = (7, 68, 51);
        party.area_no = 3;
        party.vil_no = 24;
        party.map_no = 7;
        party.x = 36;
        party.y = 19;
        party.field_village_flag = overworld;
        party.party_ido_syudan = transport;
        field.map_offsetX = 108;
        field.map_offsetY = 83;
        field.field_apx = transport;
        CampaignWipeStart.Prefix();

        // The renderer's field scroll and the party's room/position occupy
        // different native records. Make an accidental spawn reset observable.
        party.area_no = party.vil_no = party.map_no = 0;
        party.x = party.y = 2;
        party.field_village_flag = (byte)(1 - overworld);
        party.party_ido_syudan = (byte)(1 - transport);
        field.map_offsetX = field.map_offsetY = 9;
        field.field_apx = (byte)(1 - transport);
        ChapterManager.GR1Instance.activeChapter = new();
        ChapterManager.GR1Instance.chapter_result = 9;
        int previous = game.prevgame_step_no = overworld + 1;
        game.nextgame_step_no = 99;
        flags[1] = flags[2] = flags[3] = true;
        tir.hp = 0;

        CampaignWipeExit.Prefix();
        Check(flags[2] && tir.hp == 0 && party.x == 2 && party.player_kazu == 2 && run.Boss.RecoveredWipes == 0,
            "Recovery changed the native defeat flag, position, or party before end_free callbacks finished.");
        NativeCleanupReturned(-1);
        Check(!NativeContinue() && flags[2] && flags[1] && flags[3] && run.Boss.RecoveredWipes == 1 &&
            ToranOpenParty.ActiveRoles().SequenceEqual([Tir]) && tir.hp == 1 && ToranOpenParty.IsLost(2),
            "Recoverable defeat failed the native exit, casualties or solo 1 HP formation.");
        Check(game.prevgame_step_no == 3 && game.nextgame_step_no == previous && ChapterManager.GR1Instance.chapter_result == 0,
            "Recoverable defeat did not restore the native previous chapter result and step.");
        Check(party.area_no == 3 && party.vil_no == 24 && party.map_no == 7 && party.x == 36 && party.y == 19 &&
            party.field_village_flag == overworld && party.party_ido_syudan == transport,
            "Recovery lost the room, square, or means of travel used to enter the fight.");
        Check(overworld == 1 ? field.map_offsetX == 108 && field.map_offsetY == 83 && field.field_apx == transport
                : field.map_offsetX == 9 && field.map_offsetY == 9 && field.field_apx == 1 - transport,
            "The village/overworld return wrote incorrect overworld scroll or transport state.");
        Check(run.ParkedAirship == (7, 68, 51), "The parked airship moved on a battle return.");

        int notices = run.Notices.Count;
        party.x = 47;
        tir.hp = 5;
        Check(NativeContinue() && party.x == 47 && tir.hp == 5 && run.Notices.Count == notices && run.Boss.RecoveredWipes == 1,
            "A duplicate game-over callback replayed the previous defeat.");

        // A second battle after recovery should capture a new room or square.
        game.battle_data = new();
        SetBattleRows(Tir);
        CampaignWipeStart.Prefix();
        party.x = 0;
        BattleBase.battle_work.flg_table[2] = true;
        CampaignWipeExit.Prefix();
        NativeCleanupReturned(-1);
        Check(!NativeContinue() && party.x == 47 && tir.hp == 1 && run.Boss.RecoveredWipes == 2,
            "The following fight reused the previous encounter origin.");

        // The sole reserve joins Tir in the next battle and both are knocked out.
        Check(ToranOpenParty.TryExchange(run, 10), "Could not bring the last reserve into the next fight.");
        game.battle_data = new();
        SetBattleRows(Tir, 10);
        CampaignWipeStart.Prefix();
        BattleBase.battle_work.flg_table[2] = true;
        tir.hp = 0;
        CampaignWipeExit.Prefix();
        NativeCleanupReturned(-1);
        Check(NativeContinue() && tir.hp == 0 && ToranOpenParty.IsLost(10) && run.Boss.RecoveredWipes == 2,
            "A previous recovery bypassed Continue on the subsequent terminal defeat.");
    }

    private static void CheckNativeOutcomes()
    {
        // Victory, retreat and scripted nonterminal losses all use the native
        // end_free path with its game-over byte clear.
        var ordinary = Start([Tir, 2], 10);
        var party = OldSrcBase.game_work.party_data;
        var flags = BattleBase.battle_work.flg_table;
        CampaignWipeStart.Prefix();
        party.x = 86;
        CampaignWipeExit.Prefix();
        NativeCleanupReturned(0);
        Check(party.x == 86 && !ToranOpenParty.IsLost(2) && ToranOpenParty.ActiveRoles().Length == 2 &&
            AvatarNativeData.FindBase(Tir).hp == 31 && ordinary.Boss.RecoveredWipes == 0,
            "A nonterminal battle exit was changed into a Nuzlocke recovery.");
        flags[2] = true;
        Check(NativeContinue() && flags[2] && !ToranOpenParty.IsLost(2), "A later native callback reused an ordinary battle's origin.");

        var last = Start([Tir, 2]);
        const string identity = "before-terminal-wipe";
        ToranOpenParty.Save(last, identity);
        party = OldSrcBase.game_work.party_data;
        flags = BattleBase.battle_work.flg_table;
        CampaignWipeStart.Prefix();
        flags[2] = true;
        AvatarNativeData.FindBase(Tir).hp = 0;
        party.x = 63;
        CampaignWipeExit.Prefix();
        NativeCleanupReturned(-1);
        Check(NativeContinue() && flags[2] && AvatarNativeData.FindBase(Tir).hp == 0 && party.x == 63 && ToranOpenParty.IsLost(2) &&
            last.Boss.RecoveredWipes == 0, "The last recruit's defeat bypassed Continue or restored an obsolete square.");
        var loaded = ToranCampaign.Current = new ToranCampaign();
        ToranOpenParty.Restore(loaded, identity);
        Check(!ToranOpenParty.IsLost(2) && ToranOpenParty.CanChoose(loaded, 2),
            "Loading the save from Continue carried unsaved deaths into the prior roster snapshot.");
    }

    private static void CheckNativeCallback()
    {
        var run = Start([Tir, 2], 10);
        var party = OldSrcBase.game_work.party_data;
        var flags = BattleBase.battle_work.flg_table;
        var tir = AvatarNativeData.FindBase(Tir);
        party.x = 28;
        CampaignWipeStart.Prefix();
        Check(NativeContinue(), "An unauthenticated game-over callback used a pre-battle origin.");
        // Direct game_over can invalidate the entry. Model a real, fresh fight
        // before exercising an overlay that redirects defeat to a scripted exit.
        CampaignWipeStart.Prefix();
        flags[2] = true;
        tir.hp = 0;
        CampaignWipeExit.Prefix();
        Check(flags[2] && tir.hp == 0 && party.player_kazu == 2, "Native overlay could not observe the original defeat.");
        flags[2] = false;
        party.x = 58;
        NativeCleanupReturned(0);
        Check(NativeContinue() && party.x == 58 && tir.hp == 0 && run.Boss.RecoveredWipes == 0 &&
            ToranOpenParty.IsLost(2) && ToranOpenParty.ActiveRoles().SequenceEqual([Tir]),
            "A redirected defeat armed a later recovery or left a recorded casualty in combat.");
    }

    private static void CheckStaleOrigins()
    {
        Action[] replaceOwner =
        [
            () => ToranCampaign.Current = new(),
            () => OldSrcBase.game_work = new(),
            () => OldSrcBase.game_work.battle_data = new()
        ];
        foreach (var replace in replaceOwner)
        {
            var run = Start([Tir, 2], 10);
            CampaignWipeStart.Prefix();
            replace();
            var flags = BattleBase.battle_work.flg_table;
            flags[2] = true;
            OldSrcBase.game_work.party_data.x = 74;
            CampaignWipeExit.Prefix();
            NativeCleanupReturned(-1);
            Check(NativeContinue() && flags[2] && OldSrcBase.game_work.party_data.x == 74 && run.Boss.RecoveredWipes == 0 && !ToranOpenParty.IsLost(2),
                "A defeat origin leaked across a campaign, native game, or battle owner replacement.");

            run = Start([Tir, 2], 10);
            CampaignWipeStart.Prefix();
            BattleBase.battle_work.flg_table[2] = true;
            CampaignWipeExit.Prefix();
            NativeCleanupReturned(-1);
            replace();
            OldSrcBase.game_work.party_data.x = 75;
            Check(NativeContinue() && OldSrcBase.game_work.party_data.x == 75 && run.Boss.RecoveredWipes == 0,
                "An armed game-over callback revived Tir in another campaign, game, or encounter.");
        }
    }
}
