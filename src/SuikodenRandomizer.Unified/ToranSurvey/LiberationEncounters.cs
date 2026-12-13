extern alias GSD1;

using System;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.Core;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

// Map IDs are event-table indices, not necessarily the corresponding artwork number.
// Always identify a fight by its original encounter slot, even if a donor was loaded.
internal static class LiberationEncounters
{
    private sealed record Slot(string Village, int Room, string? Bank, int Function = 0, int Duel = 0)
    {
        internal bool Here => GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0 } party
            && party.map_no == Room && GSD1.OldSrcBase.global_work?.village_c?.vil?.name == Village;

        internal bool ValidCommand()
        {
            var village = GSD1.OldSrcBase.global_work?.village_c;
            if (Duel == 0)
                return village?.mapVillage?.opd_ext_patch is { Count: > 0 } banks && banks[0]?.id == Bank;
            // EVENTSHOP dispatches through this village's own function table.
            var functions = village?.vil?.map_person?.function_index;
            return functions != null && functions.Count > Function && functions[Function] == (Duel == 2 ? 401 : 367);
        }
    }

    private static readonly System.Collections.Generic.Dictionary<string, Slot> Slots = new(StringComparer.Ordinal)
    {
        ["toran"] = new("vb5g", 1, "vb5g_map_01_battle_01"),
        ["gigantes"] = new("vc3", 29, "vc3_map_29_battle_01"),
        ["dragon"] = new("vc6", 13, "vc6_map_13_battle_01"),
        ["kwanda"] = new("vc6", 14, null, 3, 2),
        ["teo"] = new("vb7d", 1, null, 4, 3),
        ["neclord"] = new("ve3", 23, "ve3_map_20_battle_01"),
        ["herb"] = new("vf2", 9, "vf2_map_09_battle_01"),
        ["venus"] = new("vs1", 6, "vs1_map_06_battle_01"),
        ["sonya"] = new("vs1", 2, "vs1_map_02_battle_01"),
        ["gide"] = new("vac", 17, "vac_map_28_battle_01"),
        ["hydra"] = new("vad", 9, "vzv_map_00_battle_00")
    };

    private sealed class Attempt(ToranCampaign run, Session session, Ticket ticket, Slot slot)
    {
        internal readonly ToranCampaign Run = run;
        internal readonly Session Session = session;
        internal readonly Ticket Ticket = ticket;
        internal readonly Slot Slot = slot;
        internal string Id => Ticket.ObjectiveId;
        internal double Started = Time.realtimeSinceStartupAsDouble;
        internal IntPtr Driver, Owner;
        internal byte? TirMembership;
        internal bool Dispatched;
    }

    private static Attempt? _attempt;

    private static Attempt? Current => _attempt is { } a && ReferenceEquals(a.Run, ToranCampaign.Current)
        && ReferenceEquals(a.Session, a.Run.Liberation) && a.Session.Pending ? a : null;

    internal static bool CanStart(ToranCampaign run, string id) =>
        id is not ("toran" or "hydra") && Slots.TryGetValue(id, out var slot) && slot.Here
        && run.Liberation?.IsAvailable(id) == true;

    internal static bool Start(ToranCampaign run, string id, GSD1.Event_c driver)
    {
        if (!CanStart(run, id) || !Slots[id].ValidCommand()) return false;
        byte[] code = Slots[id].Duel == 0 ? new byte[] { 71, 0, 253 } : new byte[] { 67, 128, (byte)Slots[id].Function, 253 };
        var command = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(code);
        if (Begin(run, id) is not { } attempt) return false;
        attempt.Driver = driver.Pointer;
        attempt.Dispatched = true;
        driver.eventComTMP = command;
        return true;
    }

    private static Attempt? Begin(ToranCampaign run, string id)
    {
        if (run.Liberation is not { } story || story.BeginEncounter(id) is not { } ticket) return null;
        run.Runtime.Trace("LIBERATION encounter requested " + id);
        return _attempt = new Attempt(run, story, ticket, Slots[id]);
    }

    private static void End(Attempt a, Outcome outcome)
    {
        if (!ReferenceEquals(a, _attempt)) return;
        _attempt = null;
        var result = a.Session.FinishEncounter(a.Ticket, outcome);
        a.Run.Runtime.Trace($"LIBERATION encounter {a.Id}: {outcome} ({result.Status}).");
        if (result.Changed) a.Run.Notify(result.Message);
        else if (outcome == Outcome.Cancelled) a.Run.Notify("No encounter confirmed. Return to the site to try again.");
        else a.Run.Notify("Challenge unfinished. You can try again.");
    }

    internal static void Update(ToranCampaign run)
    {
        if (_attempt is not { } a) return;
        if (!ReferenceEquals(a.Run, run) || !ReferenceEquals(a.Session, run.Liberation) || !a.Session.Pending)
        {
            _attempt = null;
            return;
        }
        // Never time out a fight or a player reading Barbarossa's dialogue.
        if (a.Owner != IntPtr.Zero || (a.Dispatched && a.Id == "hydra")) return;
        if ((!a.Dispatched && !a.Slot.Here) ||
            Time.realtimeSinceStartupAsDouble - a.Started > (a.Dispatched ? 120 : 20))
            End(a, Outcome.Cancelled);
    }

    internal static void Form(ToranCampaign run, GSD1.Event_c driver, int index, int mode, ref byte eligible)
    {
        if (run.Liberation is not { } story || GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party)
            return;
        var room = (GSD1.OldSrcBase.global_work?.village_c?.vil?.name, party.map_no, index);

        // These scenes change story flags and resume with a fixed cast even after a defeat.
        // The room's exits, rewards and non-story events remain available.
        if (room is ("vc3", 29, 2) or ("vc6", 13, 2) or ("ve3", 23, 0 or 1 or 12 or 13)
            or ("vf2", 9, 0) or ("vs1", 6, 0 or 2) or ("vs1", 2, 0 or 1 or 8 or 9 or 10)
            || (room is ("vad", 9, >= 9 and <= 24) && !story.Won))
            eligible = 0;
        if (mode != 0) return;
        if (eligible != 0)
        {
            if (room is ("vb5", 19, 1) && !story.Has("seika"))
            {
                eligible = 0;
                run.NotifyAtPassage(story.CheckObjective("toran").Message);
            }
            else if ((room is ("vad", 1, 0) or ("vad", 8, 1 or 2) or ("vad", 9, 8)) && !story.Has("gide"))
            {
                eligible = 0;
                run.NotifyAtPassage("Ain Gide still holds the bridge.");
            }
            else if (room is ("vac", 17, 2) && !story.IsAvailable("gide")) eligible = 0;
            return;
        }
    }

    internal static void Command(ToranCampaign run, GSD1.Event_c driver)
    {
        if (driver.eventComTMPindex != 0 || run.Liberation == null) return;
        if (ToranLiberationField.Dispatch(run, driver)) return;

        // Toran already has an automatic chamber encounter and Ain Gide can also
        // be spoken to directly. Preserve the native panoramic garden transition.
        string? id = driver.eventNo switch
        {
            <= 2 when Slots["toran"].Here && driver.eventComTMP is { Count: 3 } code && code[0] == 71 && code[1] == 0 => "toran",
            2 when Slots["gide"].Here && driver.eventComTMP is { Count: 14 } talk && talk[11] == 71 && talk[12] == 0 => "gide",
            8 when Slots["hydra"].Here => "hydra",
            _ => null
        };
        if (id == null) return;
        if (Current is { Dispatched: true } existing && existing.Id == id && existing.Driver == driver.Pointer) return;
        if (Begin(run, id) is { } native)
        {
            native.Driver = driver.Pointer;
            native.Dispatched = true;
        }
        else driver.eventComTMP = new(id == "toran" ? new byte[] { 3, 250, 1, 4, 19, 52, 43, 253 } : new byte[] { 253 });
    }

    internal static void BindBattle()
    {
        if (Current is not { Dispatched: true, Slot.Duel: 0 } a || a.Owner != IntPtr.Zero ||
            GSD1.OldSrcBase.game_work?.battle_data is not { } battle) return;
        if (ToranDiscoveryBattles.OriginalGround(battle)?.id != a.Slot.Bank)
        {
            End(a, Outcome.Cancelled);
            return;
        }
        a.Owner = battle.Pointer;
    }

    internal static bool DefeatedAll()
    {
        var work = GSD1.BattleBase.battle_work;
        if (work is null || work.player_kazu is < 1 or > 6 || work.monster_kazu < 1 ||
            work.pm_kazu != work.player_kazu + work.monster_kazu ||
            work.pm_data is not { } actors || actors.Count <= work.pm_kazu ||
            work.flg_table is { Count: > 2 } flags && flags[2]) return false;
        for (int i = work.player_kazu + 1; i <= work.pm_kazu; i++)
            if (actors[i] is not { hp: 0 }) return false;
        for (int i = 1; i <= work.player_kazu; i++)
            if (actors[i] is { hp: > 0, dead_flg: 0 }) return true;
        return false;
    }

    internal static void Result(bool cleanup)
    {
        ToranTracker.CheckFinalBattle();
        if (Current is not { Dispatched: true, Slot.Duel: 0 } a || a.Owner == IntPtr.Zero ||
            GSD1.OldSrcBase.game_work?.battle_data is not { } battle || battle.Pointer != a.Owner) return;
        // Hydra can skip the usual experience screen. Confirm all enemies down and a
        // survivor while native combat rows still exist, before battle_end_free.
        if ((!cleanup || a.Id == "hydra") && ToranDiscoveryBattles.OriginalGround(battle)?.id == a.Slot.Bank && DefeatedAll())
            End(a, Outcome.Victory);
        else if (cleanup) End(a, Outcome.Defeat);
    }

    internal static void BindDuel(GSD1.G1_i_main_c duel, GSD1.Event_c driver)
    {
        if (Current is not { Dispatched: true, Slot.Duel: > 0 } a || driver.Pointer != a.Driver ||
            driver.g_ikki_no != a.Slot.Duel || a.Owner != IntPtr.Zero) return;
        a.Owner = duel.Pointer;
        if (GSD1.OldSrcBase.game_work?.member_flag is { Count: > CombatCatalog.TirId } members)
            a.TirMembership = members[CombatCatalog.TirId];
    }

    internal static void EndDuel(GSD1.G1_i_main_c duel, GSD1.Event_c driver)
    {
        if (Current is not { Dispatched: true, Slot.Duel: > 0 } a || a.Owner != duel.Pointer ||
            driver.Pointer != a.Driver || driver.g_ikki_no != a.Slot.Duel) return;
        // ikki_exit releases ikki_work. Read the verdict before it frees those rows.
        bool won = duel.ikki_work is { player_kachi_flg: 1, chara_tsuyosa: { Count: >= 2 } fighters }
            && fighters[0] is { hp: > 0 } && fighters[1] is { hp: <= 0 };
        // The stock Kwanda/Teo loss branch in ikki_ato marks Tir as dead.
        // Restore only that sentinel before single_combat02 checks it. The
        // Liberation duel has no follow-on story scene or permanent death.
        if (!won && a.TirMembership is { } original &&
            GSD1.OldSrcBase.game_work?.member_flag is { Count: > CombatCatalog.TirId } members &&
            members[CombatCatalog.TirId] == byte.MaxValue)
            members[CombatCatalog.TirId] = original;
        End(a, won ? Outcome.Victory : Outcome.Defeat);
    }
}
