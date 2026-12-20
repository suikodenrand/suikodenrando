extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Scenes;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranOpenParty
{
    internal sealed class PartySession(AvatarRuntime runtime, ToranRosterRecord record, ToranCampaign? discovery)
    {
        internal AvatarRuntime Runtime { get; } = runtime;
        internal ToranRosterRecord Record { get; } = record;
        internal ToranCampaign? Discovery { get; } = discovery;
        internal Dictionary<int, int> FallenBaseIndices { get; } = new();
        internal bool IsNuzlocke => Discovery is null || Discovery.Options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke;
        // The first optional story recruits use BASECHK 1. Read the loaded
        // game's HQ level so returning to an earlier save restores protection.
        // Existing Fallen records and Tir's role are independent of new KOs.
        internal bool CanLoseFighters => IsNuzlocke &&
            (Discovery != null || GSD1.OldSrcBase.game_work is { shiro_data.level: >= 1 and <= 4 } game &&
                !string.IsNullOrWhiteSpace(game.playerCName));
        internal void Notify(string message)
        {
            if (Discovery is { } run) run.Notify(message);
            else Runtime.Trace(message);
        }
    }

    private static readonly ConditionalWeakTable<ToranCampaign, PartySession> Records = new();
    private static readonly ILookup<int, RecruitmentSceneDefinition> OriginalRooms = RecruitmentSceneRegistry.Entries.ToLookup(site => site.SourceId);
    private static PartySession Session(ToranCampaign campaign) => Records.GetValue(campaign,
        run => new PartySession(run.Runtime, new ToranRosterRecord(), run));
    internal static PartySession? Current => ToranCampaign.Current is { } run
        ? Enabled(run) ? Session(run) : null
        : AvatarRuntime.Current is { IsActive: true } runtime ? runtime.StoryRoster : null;

    internal static bool Enabled(ToranCampaign campaign) => campaign.Runtime.Profile.ProfileId is
        AvatarShuffleProfile.OpenWorldOriginalProfileId or AvatarShuffleProfile.OpenWorldProfileId;

    internal static void Restore(ToranCampaign campaign, string identity)
    {
        if (!Enabled(campaign)) return;
        var ledger = ToranRosterRecord.Read(ToranCampaign.BindingDirectory, identity, campaign.Runtime.Profile.Fingerprint);
        if (ledger is null) throw new InvalidDataException("The recruit record for this Open World save is missing.");
        Records.Remove(campaign);
        Records.Add(campaign, new(campaign.Runtime, ledger, campaign));
    }

    internal static void Save(ToranCampaign campaign, string identity)
    {
        if (Enabled(campaign)) Session(campaign).Record.Write(ToranCampaign.BindingDirectory, identity, campaign.Runtime.Profile.Fingerprint);
    }

    internal static bool IsLost(int role) => Current?.Record.Lost.Contains(role) == true;
    internal static string[] FallenNames() => Current is { IsNuzlocke: true, Runtime.IsActive: true } run
        ? run.Record.Lost.Select(role => Name(run, role)).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
        : Array.Empty<string>();
    internal static bool IsRecruited(ToranCampaign campaign, int role) => Enabled(campaign) && Session(campaign).Record.Recruited.Contains(role);
    internal static bool Register(ToranCampaign campaign, int role) => Enabled(campaign) && Session(campaign).Record.Register(role);

    internal static void MatchRecruitLevel(ToranCampaign campaign, int role)
    {
        // Shuffling installs the donor's growth on the canonical role at New
        // Game. Advance that persistent record even if no party slot is free.
        try
        {
            int target = AvatarNativeData.FindBase(CombatCatalog.TirId).level;
            if (target is <= 1 or > 99) return;
            var fighter = AvatarNativeData.FindBase(role);
            if (fighter.level < 1 || fighter.level >= target) return;

            var result = AvatarShuffleTransaction.Execute<GSD1.PLAYER_BASE>([role],
                _ => AvatarNativeData.CloneBase(fighter),
                (_, _) =>
                {
                    fighter.exp = 0;
                    for (int level = fighter.level; level < target; level++)
                        GSD1.BattleBase.g1_level_up(fighter);
                    fighter.hp = fighter.max_hp;
                    GSD1.G_monsyo_h.calc_magic_point(fighter);
                },
                (_, _, after) => after.chara_no == role && after.level == target && after.exp == 0 &&
                    after.hp == after.max_hp && after.hp > 0,
                (_, before) => AvatarNativeData.CopyBase(before, fighter),
                (left, right) => AvatarNativeData.Fingerprint(left) == AvatarNativeData.Fingerprint(right),
                () => AvatarNativeData.FindBase(role).Pointer == fighter.Pointer);
            if (!result.Committed)
                campaign.Runtime.Trace($"Recruit {role} kept their starting level after growth failed at {result.FailureStage}: {result.Failure}");
        }
        catch (AvatarShuffleRollbackException error)
        {
            campaign.Runtime.Fail("Could not restore the recruit's original stats after a failed level-up: " + error.Message);
        }
        catch (Exception error)
        {
            campaign.Runtime.Trace($"Recruit {role} could not match Tir's level: {error}");
        }
    }

    internal static void NoteRecruitRoom(ToranCampaign campaign, int role)
    {
        if (Enabled(campaign) && campaign.Options.RecruitmentMode == OpenWorldRecruitmentMode.FieldExchange &&
            GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0 } map)
            Session(campaign).Record.NoteRoom(role, map.area_no, map.vil_no, map.map_no);
    }

    internal static bool CanSelectHere(PartySession session, int role)
    {
        if (!CanChoose(session, role)) return false;
        if (session.Discovery?.Options.RecruitmentMode != OpenWorldRecruitmentMode.FieldExchange) return true;
        if (role == CombatCatalog.TirId) return false;
        var map = GSD1.OldSrcBase.game_work?.party_data;
        if (map is { field_village_flag: 0 })
            return session.Record.MetHere(role, map.area_no, map.vil_no, map.map_no) ||
                OriginalRooms[role].Any(site => site.MatchesMap(map.area_no, map.vil_no, map.map_no));

        // Starters and legacy recruits can predate the first observed meeting.
        // A member with any known room must still be exchanged at their meeting.
        return map is { field_village_flag: 1 } && GSD1.OldSrcBase.global_work?.fmain_c is { field_apx: 0 } &&
            !OriginalRooms.Contains(role) && !session.Record.HasMeetingRoom(role);
    }

    internal static bool CanChoose(ToranCampaign campaign, int role) => Enabled(campaign) && CanChoose(Session(campaign), role);
    internal static bool CanChoose(PartySession party, int role)
    {
        if (!CombatCatalog.IsNormalCombat(role) && role != CombatCatalog.TirId || party.Record.Lost.Contains(role)) return false;
        var flags = GSD1.OldSrcBase.game_work?.member_flag;
        if (flags is null || (uint)role >= flags.Count) return false;
        // Story reserves use the native recruited-and-available state. A script can suspend
        // a recruit or permanently remove them without changing their original recruitment.
        return party.Discovery is null ? (flags[role] & 7) == 1
            : party.Record.Recruited.Contains(role) && (flags[role] & 0x0b) != 0;
    }

    internal static bool CanRemove(PartySession party, int role) => role != CombatCatalog.TirId &&
        (party.Discovery != null || CombatCatalog.IsNormalCombat(role) && party.Runtime.MapDisplayId(role) != CombatCatalog.TirId &&
            GSD1.OldSrcBase.game_work?.party_data?.b_chara is { Count: >= 6 } locked && !locked.Contains((sbyte)role));

    internal static string Name(ToranCampaign campaign, int role) => Name(Session(campaign), role);
    internal static string Name(PartySession party, int role) => CombatCatalog.GetName(party.Runtime.MapDisplayId(role));
    internal static int[] ActiveRoles()
    {
        var party = GSD1.OldSrcBase.game_work.party_data;
        return (Current?.Runtime.ActiveResidentSlots() ?? Array.Empty<int>()).Select(slot => (int)party.chara_code[slot]).ToArray();
    }

    internal static bool TryExchange(ToranCampaign campaign, int incomingRole, int outgoingRole = -1) =>
        Enabled(campaign) && TryExchange(Session(campaign), incomingRole, outgoingRole);

    // incoming=-1 removes the chosen member without adding a replacement.
    internal static bool TryExchange(PartySession campaign, int incomingRole, int outgoingRole = -1)
    {
        if (!campaign.Runtime.IsActive || (incomingRole < 0 && outgoingRole < 0)
            || (outgoingRole >= 0 && !CanRemove(campaign, outgoingRole)) || (incomingRole >= 0 && !CanChoose(campaign, incomingRole))) return false;
        var game = GSD1.OldSrcBase.game_work;
        var party = game.party_data;
        var codes = party.chara_code;
        var order = party.narabi;
        var residents = game.player_data;
        var active = campaign.Runtime.ActiveResidentSlots();
        int departing = -1;
        foreach (int slot in active)
        {
            if (codes[slot] == incomingRole) return false;
            if (codes[slot] == outgoingRole) departing = slot;
        }
        if (outgoingRole >= 0 && departing < 0) return false;
        var originalCodes = codes.ToArray();
        int staged = incomingRole >= 0 ? Array.IndexOf(originalCodes, (short)incomingRole) : -1;
        if (incomingRole >= 0 && departing < 0 && (active.Count >= AvatarPartyLayout.ResidentCapacity ||
            (staged < 0 && Array.IndexOf(originalCodes, (short)-1) < 0))) return false;
        var originalOrder = order.ToArray();
        var originalResidents = residents.ToArray();
        byte originalCount = party.player_kazu;
        try
        {
            // A script can stage an inactive fighter outside narabi's active prefix.
            // Reuse that resident to avoid binding the same canonical role twice.
            if (incomingRole >= 0 && (GSD1.OldSrcBase.global_work?.player_manager?.GetPlayerData((GSD1.CHARACTER_ID)incomingRole) is not { } data ||
                data.chara_id != incomingRole || AvatarNativeData.FindBase(incomingRole).chara_no != incomingRole ||
                (staged >= 0 && residents[staged]?.chara_id != incomingRole))) return false;
            if (departing >= 0 && GSD1.P_player_c.DelPlayer(departing) != originalCount - 1)
                throw new InvalidOperationException("The game could not remove the selected fighter.");
            int incomingSlot = -1;
            if (incomingRole >= 0)
            {
                int slot = incomingSlot = staged >= 0 ? staged : GSD1.P_player_c.LoadPlayer(incomingRole);
                if ((uint)slot >= codes.Count || codes[slot] != incomingRole ||
                    GSD1.P_player_c.AddPlayer(slot) != active.Count + (departing < 0 ? 1 : 0))
                    throw new InvalidOperationException("The game could not load the selected fighter.");
            }
            if (campaign.Discovery != null)
            {
                // DelPlayer compacts only the active prefix and AddPlayer appends.
                // Keep a swap in the chosen formation position and clear the old
                // tail without discarding preloaded, inactive residents.
                int next = 0;
                for (int n = 0; n < originalCount; n++)
                {
                    int resident = originalOrder[n] == departing ? incomingSlot : originalOrder[n];
                    if (resident >= 0) order[next++] = (sbyte)resident;
                }
                if (departing < 0 && incomingSlot >= 0) order[next++] = (sbyte)incomingSlot;
                if (next != party.player_kazu) throw new InvalidOperationException("The updated formation is incomplete.");
                while (next < order.Count) order[next++] = -1;
            }
            // Village follower order has its own resident-ID table. Rebuild it with
            // the same native routine used after a castle recruitment transaction.
            SyncVillage();
            if (!campaign.Runtime.EnsureProxy("Open World party exchange", false, force: true))
                throw new InvalidOperationException("Native fighter data is still loading.");
            return true;
        }
        catch (Exception error)
        {
            party.player_kazu = originalCount;
            for (int i = 0; i < originalCodes.Length; i++) codes[i] = originalCodes[i];
            for (int i = 0; i < originalOrder.Length; i++) order[i] = originalOrder[i];
            for (int i = 0; i < originalResidents.Length; i++) residents[i] = originalResidents[i];
            SyncVillage();
            campaign.Runtime.Trace("Open World party change rolled back: " + error.Message);
            return false;
        }
    }

    internal static void SyncVillage()
    {
        var global = GSD1.OldSrcBase.global_work;
        if (GSD1.OldSrcBase.game_work.party_data.field_village_flag == 0 &&
            global?.village_c?.v_work is { party_chara.Count: >= 6 } village)
            global.teventf4_c?.partyMemberSeiriSeiton(village);
    }

    internal static void Knockout(int index)
    {
        if (Current is not { CanLoseFighters: true } run || !IsCurrentNuzlocke(run)) return;
        var battle = GSD1.BattleBase.battle_work;
        if (battle is null || index < 1 || index > battle.player_kazu || battle.pm_data is not { } states ||
            battle.p_battle_data is not { } players || index >= states.Count || index >= players.Count ||
            states[index] is not { dead_flg: 1 } || players[index].player_data is not { } fighter || !CombatCatalog.IsNormalCombat(fighter.chara_id)) return;
        if (run.Discovery is null)
        {
            if (run.Runtime.MapDisplayId(fighter.chara_id) == CombatCatalog.TirId) return;
            run.Record.Register(fighter.chara_id);
        }
        if (!run.Record.Lose(fighter.chara_id)) return;
        run.Notify(Name(run, fighter.chara_id) + " has joined the Fallen.");
    }

    private static bool IsCurrentNuzlocke(PartySession run) =>
        ReferenceEquals(Current, run) && run.Runtime.IsActive && run.IsNuzlocke;

    // magic22 clears dead_flg before calling the formation exchange. Apply
    // the same dead/finished flags as dead_player without invoking it again
    // (it also handles automatic item use). Never detach a live battle row.
    internal static bool GuardRevival(int? target = null)
    {
        if (Current is not { IsNuzlocke: true, Runtime.IsActive: true, Record.Lost.Count: > 0 } run ||
            GSD1.BattleBase.battle_work is not { player_kazu: >= 1 and <= AvatarPartyLayout.ResidentCapacity } battle ||
            battle.pm_data is not { } states || states.Count <= battle.player_kazu ||
            battle.p_battle_data is not { } players || players.Count <= battle.player_kazu ||
            target is < 1 || target > battle.player_kazu) return false;

        int last = target ?? battle.player_kazu;
        bool blocked = false;
        for (int i = target ?? 1; i <= last; i++)
        {
            if (states[i] is not { } state || players[i]?.player_data is not { } fighter ||
                !run.Record.Lost.Contains(fighter.chara_id)) continue;
            blocked = true;
            if (state.dead_flg == 1 && state.hp == 0) continue;
            state.hp = 0;
            state.dead_flg = 1;
            state.finished_flg = 1;
        }
        return blocked;
    }

    // Called only for an adjudicated native defeat, while the one-based battle
    // rows still distinguish a KO from a living but incapacitated fighter.
    internal static bool CanRecoverWipe(ToranCampaign run) => Enabled(run) && CanRecoverWipe(Session(run));
    internal static bool CanRecoverWipe(PartySession run)
    {
        const int capacity = AvatarPartyLayout.ResidentCapacity;
        var battle = GSD1.BattleBase.battle_work;
        if (!IsCurrentNuzlocke(run) || !run.CanLoseFighters || battle is null || battle.player_kazu is < 1 or > capacity ||
            battle.pm_data is not { } states || states.Count <= battle.player_kazu ||
            battle.p_battle_data is not { } players || players.Count <= battle.player_kazu) return false;
        var participants = new Dictionary<int, bool>();
        for (int i = 1; i <= battle.player_kazu; i++)
        {
            if (states[i] is not { } state || players[i]?.player_data is not { } fighter ||
                (uint)fighter.chara_id > CombatCatalog.OdessaId || participants.ContainsKey(fighter.chara_id)) return false;
            participants.Add(fighter.chara_id, state.dead_flg != 0 || state.hp == 0);
        }

        var roster = run.Record;
        foreach (var member in participants)
            if (member.Value && (run.Discovery != null || run.Runtime.MapDisplayId(member.Key) != CombatCatalog.TirId))
            {
                if (run.Discovery is null) roster.Register(member.Key);
                roster.Lose(member.Key);
            }
        // A scripted formation can leave Tir out. His saved HP then remains
        // authoritative even if he was already down when the encounter began.
        if (!participants.TryGetValue(CombatCatalog.TirId, out bool tirFell))
            tirFell = AvatarNativeData.FindBase(CombatCatalog.TirId).hp == 0;
        if (!tirFell) return true;

        if (participants.Any(member => !member.Value && CanChoose(run, member.Key))) return true;
        return GSD1.OldSrcBase.game_work?.player_base is { } reserves &&
            reserves.Any(fighter => fighter is { hp: > 0 } && fighter.chara_no != CombatCatalog.TirId &&
                !participants.ContainsKey(fighter.chara_no) &&
                CanChoose(run, fighter.chara_no));
    }

    // Battle has written HP, MP and equipment back to the persistent records.
    // Rebuild only the resident formation and the two fields needed to revive Tir.
    internal static bool RestoreWipeParty(ToranCampaign run) => Enabled(run) && RestoreWipeParty(Session(run));
    internal static bool RestoreWipeParty(PartySession run)
    {
        const int tir = CombatCatalog.TirId;
        const int capacity = AvatarPartyLayout.ResidentCapacity;
        var game = GSD1.OldSrcBase.game_work;
        if (!IsCurrentNuzlocke(run) || !run.CanLoseFighters || game?.party_data is not { } party ||
            party.chara_code is not { } codes || codes.Count != capacity ||
            party.narabi is not { } order || order.Count < capacity ||
            game.player_data is not { } residents || residents.Count < capacity) return false;
        var oldCodes = codes.ToArray();
        var oldOrder = order.ToArray();
        var oldResidents = residents.ToArray();
        int slot = Array.IndexOf(oldCodes, (short)tir);
        var actor = slot >= 0 ? oldResidents[slot] : null;
        if (actor?.chara_id != tir)
            actor = GSD1.OldSrcBase.global_work?.player_manager?.GetPlayerData((GSD1.CHARACTER_ID)tir);
        if (actor?.chara_id != tir) return false;
        var hero = AvatarNativeData.FindBase(tir);
        var oldBase = actor.player_base;
        var oldHp = hero.hp;
        var oldStatus = hero.status;
        var oldCount = party.player_kazu;
        try
        {
            for (int i = 0; i < capacity; i++)
            {
                codes[i] = (short)(i == 0 ? tir : -1);
                order[i] = (sbyte)(i == 0 ? 0 : -1);
                residents[i] = i == 0 ? actor : null;
            }
            actor.player_base = hero;
            party.player_kazu = 1;
            if (run.Discovery is null)
            {
                // Living chapter locks survive a wipe. Fallen roles only appear in scenes.
                foreach (int previous in oldOrder.Take(oldCount))
                {
                    if ((uint)previous >= capacity || oldCodes[previous] == tir ||
                        run.Record.Lost.Contains(oldCodes[previous]) || CanRemove(run, oldCodes[previous])) continue;
                    int next = party.player_kazu++;
                    codes[next] = oldCodes[previous];
                    order[next] = (sbyte)next;
                    residents[next] = oldResidents[previous];
                }
            }
            hero.hp = 1;
            hero.status = 0;
            SyncVillage();
            return true;
        }
        catch (Exception error)
        {
            for (int i = 0; i < capacity; i++)
            {
                codes[i] = oldCodes[i];
                order[i] = oldOrder[i];
                residents[i] = oldResidents[i];
            }
            actor.player_base = oldBase;
            party.player_kazu = oldCount;
            hero.hp = oldHp;
            hero.status = oldStatus;
            run.Runtime.Trace("Open World wipe recovery rolled back: " + error.Message);
            return false;
        }
    }

    internal static void RemoveFallen()
    {
        if (Current is not { } run || !IsCurrentNuzlocke(run) || run.Record.Lost.Count == 0) return;
        ToranFallen.Reconcile(run);
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.dead_player))]
internal static class CampaignPartyKnockout
{
    [HarmonyPostfix] private static void Postfix(int __0) => ToranOpenParty.Knockout(__0);
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.dead_chara))]
internal static class CampaignPartyCharacterKnockout
{
    [HarmonyPostfix] private static void Postfix(int __0) => ToranOpenParty.Knockout(__0);
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.SingleRevive_IrekaeFunc))]
internal static class CampaignPartyRevive
{
    [HarmonyPrefix] internal static bool Prefix(int __0) => !ToranOpenParty.GuardRevival(__0);
}

// The battle driver advances pending actions and HP effects independently of
// SingleRevive. Enforce recorded losses after each step, including delayed heals.
[HarmonyPatch(typeof(GSD1.BattleChapter), nameof(GSD1.BattleChapter.Update))]
internal static class CampaignPartyRevivalGuard
{
    [HarmonyPostfix] internal static void Postfix() => ToranOpenParty.GuardRevival();
}

// Apply casualty removals once native battle callbacks have released their player
// references. This also reconciles a restored native snapshot on its first map.
[HarmonyPatch(typeof(GSD1.MapChapter), nameof(GSD1.MapChapter.Update))]
internal static class CampaignPartyMapReturn
{
    [HarmonyPrefix] private static void Prefix() => ToranOpenParty.RemoveFallen();
}

[HarmonyPatch(typeof(GSD1.FieldChapter), nameof(GSD1.FieldChapter.Update))]
internal static class CampaignPartyFieldReturn
{
    [HarmonyPrefix] private static void Prefix() => ToranOpenParty.RemoveFallen();
}
