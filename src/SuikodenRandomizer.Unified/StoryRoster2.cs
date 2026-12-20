extern alias GSD2;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal sealed partial class Gsd2Runtime
{
    internal ToranRosterRecord? StoryRoster { get; private set; }
    private static ToranRosterRecord NewStoryLedger() =>
        new(Gsd2CharacterCatalog.ProtagonistId, Gsd2CharacterCatalog.IsNormalCombat, "gsd2-story-party-v1");
    private static string StoryRosterFolder(string identity) => Path.Combine(RulesFolder(identity), "story-rosters");
    internal void ResetStoryRoster() => StoryRoster = null;
    internal void StartStoryRoster() => StoryRoster = CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke &&
        Profile.Mode == "Shuffle" && !Profile.IncludesProtagonist ? NewStoryLedger() : null;
    internal void LoadStoryRoster(string identity)
    {
        StoryRoster = null;
        StoryRoster = ToranRosterRecord.Read(StoryRosterFolder(identity), identity, Profile.Fingerprint, NewStoryLedger())
            ?? throw new InvalidDataException("The permanent-loss record for this Suikoden II save is missing.");
    }
    internal void SaveStoryRoster(string identity) => StoryRoster?.Write(StoryRosterFolder(identity), identity, Profile.Fingerprint);
}

internal static class Gsd2StoryParty
{
    internal static Gsd2Runtime? Current => Gsd2Runtime.Current is { IsActive: true, StoryRoster: not null } run ? run : null;
    private static ToranRosterRecord? _shown;
    private static string[] _names = Array.Empty<string>();
    internal static string[] FallenNames()
    {
        if (Current is not { StoryRoster.Lost.Count: > 0 } run) return Array.Empty<string>();
        // A loaded ledger only grows. A different save supplies a fresh ledger.
        if (!ReferenceEquals(_shown, run.StoryRoster) || _names.Length != run.StoryRoster.Lost.Count)
        {
            _names = run.StoryRoster.Lost.OrderBy(role => role)
                .Select(role => Gsd2CharacterCatalog.GetName(run.MapDisplayId(role))).ToArray();
            _shown = run.StoryRoster;
        }
        return _names;
    }

    internal static bool CanRemove(int role) => Gsd2CharacterCatalog.IsNormalCombat(role) &&
        Current?.StoryRoster?.Lost.Contains(role) != true && GSD2.G2_SYS.G2_cha_flag(8, role) == 1 && !RequiredForJourney(role);

    // EventForm 16 checks canonical party membership before a scene starts.
    // Keep living companions on their journey. Fallen companions appear only
    // in their own scripted scenes and never need this removal protection.
    internal static bool RequiredForJourney(int role)
    {
        if (role is not (19 or 20 or 21 or 22 or 28) || Current is null ||
            GSD2.OldSrcBase.game_work?.event_flag is not { Count: 256 } flags) return false;
        return role switch
        {
            // Gengen and Tuta, from the flour assignment until the return to Viktor's camp.
            28 or 22 => (flags[162] & 0x06) == 0x02,
            // Both Kyaro arrivals still stage the performers after the pass
            // battle. Only then does flag 4/1 mean dismissal, not the prologue.
            19 or 20 or 21 => (flags[164] & 4) != 0 && ((flags[164] & 64) == 0 || (flags[4] & 1) == 0),
            _ => false
        };
    }

    internal static bool CanAdd(Gsd2Runtime run, int role) => Gsd2CharacterCatalog.IsNormalCombat(role) &&
        !run.StoryRoster!.Lost.Contains(role) && GSD2.G2_SYS.G2_cha_flag(4, role) == 1 && GSD2.G2_SYS.G2_cha_flag(9, role) != 1;

    internal static void CaptureCasualties()
    {
        if (Current is not { } run || GSD2.BattleManager.Instance?.battle_work is not { player_kazu: > 0 and <= 6 } battle ||
            battle.pm_data is not { } fighters || fighters.Count < battle.player_kazu ||
            GSD2.OldSrcBase.game_work?.party_data?.party_cha_no is not { Count: >= 6 } party) return;
        for (int index = 0; index < battle.player_kazu; index++)
        {
            if (fighters[index] is not { dead_flg: 1, party_player_no: < 6 } actor ||
                party[actor.party_player_no] != actor.chara_id || !Gsd2CharacterCatalog.IsNormalCombat(actor.chara_id)) continue;
            var record = run.StoryRoster!;
            record.Register(actor.chara_id);
            if (record.Lose(actor.chara_id))
                run.Trace(Gsd2CharacterCatalog.GetName(run.MapDisplayId(actor.chara_id)) + " fell in battle and joined the Fallen roster.");
        }
    }

    internal static void KeepFallenAtZero()
    {
        if (Current?.StoryRoster is not { Lost.Count: > 0 } record ||
            GSD2.OldSrcBase.game_work?.chara_data?.c_varia_dat is not { } states) return;
        // The existing v1 ledger is authoritative, including for old saves with
        // locked stand-ins. A KO alone never migrates a hero. Scripted heals
        // and inns can affect reserves even after the combat slot is released.
        foreach (int role in record.Lost)
            if (role < states.Count && states[role] is { now_hp: > 0 } state)
                state.now_hp = 0;
    }

    internal static void RemoveFallen()
    {
        if (Current?.StoryRoster is not { Lost.Count: > 0 } record ||
            GSD2.OldSrcBase.game_work?.party_data?.party_cha_no is not { Count: >= 6 } roles) return;
        KeepFallenAtZero();
        // Only the native combat slots. Never reuse, compact or evict Convoy.
        for (int slot = 0; slot < 6; slot++)
            if (record.Lost.Contains(roles[slot])) GSD2.G2_SYS.G2_pamem_out(slot);
    }
}


// A shuffled fighter can roll their own identity. Keep the original graphic
// available even when that fighter is absent on the first frame after load.
internal static partial class Gsd2Graphics
{
    static partial void IncludeStoryGraphs(HashSet<int> required)
    {
        if (Gsd2Runtime.Current?.StoryRoster != null)
            required.UnionWith(Gsd2StoryScene.Records.SelectMany(row => row.Actors).Where(role => Gsd2CharacterCatalog.IsNormalCombat(role)).Select(role => (int)role));
    }
}

// Reviewed HD MACHIDAT records. Match the room, command size, opcode, cast
// and offsets so another event in the same room never inherits the exception.
// Cast order can differ from positive EventForm 16 membership tests.
internal sealed record Gsd2StoryScene(string Map, int Room, int Size, int Stage, byte[] Actors,
    int Gate = -1, byte[]? Presence = null, bool Initial = false, int MarkerAt = -1, byte[]? Marker = null)
{
    // vk10:0:17. Use one native branch only when neither captain can ever
    // return. A living captain in reserve must still be brought to the hall.
    internal static readonly Gsd2StoryScene CaptainReturn = new("vk10", 0, 141, 11, [37], 12);
    private static readonly byte[] CaptainForm = [3, 113, 64, 4, 113, 128, 1, 10, 14, 2, 10, 20, 16, 1, 37, 255, 254];
    private static readonly byte[] CaptainJoin = [62, 0, 37, 112, 6, 1, 2, 37, 0, 88, 0, 70, 0, 0];
    private static readonly byte[] CaptainEnd = [9, 113, 128, 255, 254];

    internal static bool MatchesCaptainForm(IList<byte> form) => form.SequenceEqual(CaptainForm);

    private static bool NeedsCaptain(IList<byte> command)
    {
        if (Gsd2StoryParty.Current?.StoryRoster is not { } ledger ||
            !ledger.Lost.Contains(37) || !ledger.Lost.Contains(38) ||
            GSD2.OldSrcBase.game_work is not
            {
                event_flag: { Count: 256 } flags,
                party_data.party_cha_no: { Count: 8 } slots
            } ||
            (flags[113] & 0xc0) != 0x40 || (flags[148] & 128) != 0 || (flags[114] & 1) != 0 ||
            !slots.Take(6).Contains((byte)1) || slots.Any(id => id is 37 or 38) ||
            (slots[6] != 0 && slots[7] != 0 && slots[6] != 88 && slots[7] != 88)) return false;
        return command.Skip(88).Take(CaptainJoin.Length).SequenceEqual(CaptainJoin) &&
            command.Skip(132).Take(CaptainEnd.Length).SequenceEqual(CaptainEnd);
    }

    internal static byte[] CaptainCommands(IList<byte> command, bool fitcherPresent)
    {
        // A local copy for the running command line only. Keep the native
        // removal (no-op for an absent role), the formation menu and flags.
        // vh11:0:39 has the original one-escort party-in request for Fitcher.
        // If he already accompanies us, don't request a duplicate or invoke
        // the party-in overlay with an empty list.
        var local = command.ToList();
        local.RemoveRange(91, 11);
        if (!fitcherPresent) local.InsertRange(91, new byte[] { 112, 4, 1, 1, 88, 0, 70, 0, 0 });
        return local.ToArray();
    }

    internal static readonly Gsd2StoryScene[] Records =
    {
        // Flour assignment, village, item shop and hand-in.
        new("vb02", 0, 190, 8, [28, 22], 11),
        new("vb05", 0, 66, 8, [28, 22], 15),
        new("vb05", 1, 172, 6, [28, 22], 12),
        new("vb11", 0, 160, 32, [28, 22], 9),
        // Border, both pass dispatches, both north exits and Kyaro arrivals.
        new("vb08", 0, 510, 15, [20, 80, 19, 21], 14),
        new("vb08", 4, 129, 9, [80, 19, 20, 21], 12, [20, 80, 19, 21]),
        new("vb21", 4, 99, 5, [80, 19, 20, 21], 12, [20, 80, 19, 21]),
        new("vb08", 7, 139, 10, [80, 19, 20, 21], 12, [20, 80, 19, 21]),
        new("vb17", 7, 140, 10, [80, 19, 20, 21], 12, [20, 80, 19, 21]),
        new("va03", 0, 349, 9, [19, 20, 21]),
        new("va03", 0, 350, 9, [19, 20, 21]),
        // The fortress exit branches on Nanami. Retain that choice.
        // Both native branches require Flik and Viktor.
        new("vb02", 0, 254, 8, [18, 80, 3, 2], 20, [3, 2]),
        new("vb02", 0, 227, 5, [80, 2, 3], 20, [2, 3]),
        new("vb17", 0, 146, 8, [3, 2], 12, [2, 3]),
        // Tsai at the burning village and on reporting back to the fort.
        new("vb16", 0, 1230, 153, [80, 52], 15, [52]),
        new("vb14", 1, 326, 16, [52, 80, 123]),
        // Nanami's entrance at the reunion before the forced party join.
        new("vd17", 0, 664, 49, [18]),
        // Nanami and Pilika, from 174/8 through 175/64. ve07:1:28
        // delegates staging to an overlay. Keep its native choice and both
        // outcomes, matching the consecutive flag writes before the transfer.
        new("ve01", 1, 476, 29, [18, 124], 12),
        new("ve06", 0, 64, 8, [18, 124]),
        new("ve07", 1, 385, -1, [18, 124], 17, MarkerAt: 363, Marker: [9, 174, 64, 9, 175, 1]),
        new("ve07", 1, 36, 1, [18, 124], Initial: true),
        new("ve06", 0, 46, 0, [18, 124]),
        new("ve07", 0, 265, 24, [18, 124]),
        new("ve06", 0, 130, 8, [18]),
        new("ve01", 1, 723, 5, [2, 18, 124]),
        new("ve06", 0, 123, 8, [18, 2, 124]),
        // 175/64 through 175/128. The native branch still decides when
        // Nanami can speak and whether Pilika is present as an escort.
        new("ve07", 0, 55, 33, [18, 124], 14, [18]),
        new("ve07", 0, 77, 26, [18, 124]),
        new("ve07", 0, 486, 14, [18, 124]),
        new("ve07", 0, 213, 11, [2, 18, 124]),
        new("ve14", 0, 570, 12, [2, 18, 124]),
        // Flik and Teresa. The second gate belongs to Teresa, a guest.
        new("ve14", 5, 1065, 16, [124, 18, 2]),
        new("ve03", 4, 76, 11, [2, 101], 12),
        CaptainReturn,
        // Boat journey after the native choice of captain. These two vk22
        // scripts have the same length and stage offset but different casts.
        new("vk22", 0, 48, 8, [38]),
        new("vk22", 0, 48, 8, [37]),
        new("vh02", 0, 103, 8, [88, 38], 9, [38]),
        new("vh02", 0, 112, 8, [88, 37], 9, [37]),
        // Koyu's trip, from the original 125/32 prerequisite to 190/128.
        new("vg06", 0, 48, 9, [59], 12),
        new("vg06", 0, 134, 13, [59]),
        new("vg04", 1, 42, 5, [59]),
        new("vg05", 0, 314, 17, [59, 3]),
        new("vg07", 0, 42, 5, [59]),
        new("vg01", 0, 234, 11, [59, 3]),
        new("vg08", 1, 198, 19, [3, 59]),
        // Viktor, Sierra and Kahn. The post-battle arrival is an immediate
        // initialization command. Preserve both later branches into 202/1.
        new("vg15", 4, 223, 7, [3, 45, 36], 12),
        new("vg15", 4, 76, 1, [3, 45, 36], Initial: true),
        new("vg01", 0, 40, 8, [45], 14),
        new("vg09", 0, 129, 0, [3, 36]),
        new("vg09", 0, 89, 0, [3]),
        new("vg09", 1, 573, 85, [3, 36, 45]),
        new("vg09", 1, 1011, 172, [3, 36, 45]),
    };

    private bool Matches(IList<byte> command)
    {
        if (Stage < 0)
        {
            if (Marker == null || MarkerAt < 0 || MarkerAt + Marker.Length > Size) return false;
            for (int i = 0; i < Marker.Length; i++)
                if (command[MarkerAt + i] != Marker[i]) return false;
            return true;
        }
        if (Stage + 2 + Actors.Length > Size || command[Stage] != (Initial ? 63 : 33) ||
            command[Stage + 1] != Actors.Length) return false;
        for (int i = 0; i < Actors.Length; i++)
            if (command[Stage + i + 2] != Actors[i]) return false;
        return true;
    }

    internal static Gsd2StoryScene? Find(GSD2.EVENTCON events, IList<byte> command)
    {
        int size = command.Count;
        string? mapId = null;
        foreach (var row in Records)
        {
            if (row.Size != size || row.Room != events.mno || !row.Matches(command)) continue;
            // A Unity map can be a clone, and reading its object name can
            // throw during an event transition. Resolve only plausible casts.
            if (mapId == null)
            {
                try
                {
                    if (events.mcon is not { } map) return null;
                    mapId = GSD2.MachiLoader.GetMachiID(map.ano, map.vno);
                }
                catch (Exception)
                {
                    // An unavailable native table must leave the original event in control.
                    return null;
                }
                if (string.IsNullOrEmpty(mapId)) return null;
            }
            if (row.Map != mapId) continue;
            if (ReferenceEquals(row, CaptainReturn) && !NeedsCaptain(command)) continue;
            int actor = row.Actors[0];
            if (actor == 28 && !Gsd2StoryParty.RequiredForJourney(28)) continue;
            if (Array.IndexOf(row.Actors, (byte)19) >= 0 && !Gsd2StoryParty.RequiredForJourney(19)) continue;
            return row;
        }
        return null;
    }
}

[HarmonyPatch(typeof(GSD2.EVENTCON), nameof(GSD2.EVENTCON.EventFormTbl))]
internal static class Gsd2StoryPartyGate
{
    [HarmonyPrefix]
    internal static void Prefix(GSD2.EVENTCON __instance, ref GSD2.EVENT_WK __0)
    {
        if (Gsd2StoryParty.Current?.StoryRoster is not { Lost.Count: > 0 } ledger ||
            __0 is not { etyp: 1, eventCom: { } command, eventForm: { } form } ||
            Gsd2StoryScene.Find(__instance, command) is not { Gate: >= 0 } row) return;

        // Evaluate the original constraints on a detached argument, minus
        // the named actor's positive check only. No save or asset writes.
        if (ReferenceEquals(row, Gsd2StoryScene.CaptainReturn) && !Gsd2StoryScene.MatchesCaptainForm(form)) return;
        var checks = row.Presence ?? row.Actors;
        if (form.Count < row.Gate + checks.Length * 3 + 2) return;
        List<byte>? local = null;
        for (int i = checks.Length - 1; i >= 0; i--)
        {
            int at = row.Gate + i * 3;
            if (form[at] != 16 || form[at + 1] != 1 || form[at + 2] != checks[i]) return;
            if (!ledger.Lost.Contains(checks[i])) continue;
            if (Gsd2Graphics.SceneGraph(checks[i])?.field_data?.opd_data == null) return;
            local ??= form.ToList();
            local.RemoveRange(at, 3);
        }
        if (local != null)
            __0 = new GSD2.EVENT_WK { etyp = __0.etyp, eventCom = command, eventForm = local.ToArray() };
    }
}

[HarmonyPatch(typeof(GSD2.EVENTCON), nameof(GSD2.EVENTCON.ECInitPartySet))]
internal static class Gsd2StoryPartyInitialScene
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD2.EVENTCON __instance, sbyte __0) =>
        Gsd2StoryPartyScene.UseNative(__instance, __0, initial: true);
}

[HarmonyPatch(typeof(GSD2.EVENTCON), nameof(GSD2.EVENTCON.ECPartySetFuncCom))]
internal static class Gsd2StoryPartyScene
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD2.EVENTCON __instance, sbyte __0, sbyte __1, ref int __result)
    {
        if (__1 != 0 || UseNative(__instance, __0, initial: false)) return true;
        __result = 0;
        return false;
    }

    internal static bool UseNative(GSD2.EVENTCON events, int index, bool initial)
    {
        if (index < 0 || Gsd2StoryParty.Current?.StoryRoster is not { Lost.Count: > 0 } ledger ||
            events.coml is not { } lines || index >= lines.Count ||
            lines[index] is not { compos: 0, command: { } command } line ||
            Gsd2StoryScene.Find(events, command) is not { Stage: >= 0 } row ||
            row.Initial != initial || line.cmdIdx != row.Stage + 1 || events.ehuman is not { Count: >= 8 } people ||
            GSD2.OldSrcBase.game_work?.party_data?.party_cha_no is not { Count: >= 8 } party) return true;
        var slots = party.Take(8).ToArray();
        if (Array.IndexOf(slots, (byte)1, 0, 6) < 0) return true;
        var cast = new List<(int Role, int Slot, GSD2.PLAYER_FIELD? Field)>(7);
        bool projected = false;
        for (int i = 0; i < row.Actors.Length; i++)
        {
            byte role = row.Actors[i];
            int slot = Array.IndexOf(slots, role);
            if (slot >= 0) cast.Add((role, slot, null));
            else
            {
                if (!ledger.Lost.Contains(role) || Gsd2Graphics.SceneGraph(role)?.field_data is not { opd_data: not null } field)
                    return true;
                cast.Add((role, -1, field));
                projected = true;
            }
        }
        if (!projected) return true;

        if (ReferenceEquals(row, Gsd2StoryScene.CaptainReturn))
        {
            line.command = Gsd2StoryScene.CaptainCommands(command, slots[6] == 88 || slots[7] == 88);
            Gsd2StoryParty.Current?.Trace("Both captains fallen. Staging Amada only for the hall scene. Native escort and formation follow.");
        }

        // The scene has seven follower anchors. Retain native escorts first
        // when the combined cast exceeds that limit. No party data is swapped.
        for (int i = 0; i < 8 && cast.Count < 7; i++)
        {
            int slot = (i + 6) % 8;
            int role = slots[slot];
            if (role <= 1 || ledger.Lost.Contains(role) || cast.Any(actor => actor.Role == role) ||
                GSD2.G2_SYS.G2_chara_size(role) == 3) continue;
            cast.Add((role, slot, null));
        }

        // Mirror only ECPartySet's first step. A scene-only actor has no
        // resident slot. Supply the same four fields as ECPartySetFunc1
        // before EventHumanStaInit, never borrowing Riou's graph or identity.
        for (int anchor = 1; anchor < 8; anchor++) events.EventPartyHumanInit(anchor);
        events.pnin = cast.Count + 1;
        for (int i = 0; i < cast.Count; i++)
        {
            var actor = cast[i];
            var human = people[i + 1];
            if (actor.Field is not { } field)
            {
                events.ECPartySetFunc1(human, actor.Slot, i + 1);
                continue;
            }
            human.otyp = 1;
            human.disp = 0;
            human.fpno = (ushort)actor.Role;
            human.opd = field.opd_data;
            events.EventHumanStaInit(i + 1);
        }
        // ECInitPartySet (63) consumes count and IDs in one call. Animated
        // ECPartySet (33) rewinds to the opcode and resumes at native step 1.
        line.compos = initial ? 0 : 1;
        line.cmdIdx = initial ? row.Stage + 2 + row.Actors.Length : row.Stage;
        events.sstep = events.wscnt = events.wcscnt = 0;
        return false;
    }
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleCharaInit))]
internal static class Gsd2StoryPartyBattleEntry
{
    // A script can start combat immediately after a forced join, before the
    // next field update. BattleCharaInit caches both counts before PlayerInit
    // reads them. Remove the forced join before either count is computed.
    [HarmonyPrefix] internal static void Prefix() => Gsd2StoryParty.RemoveFallen();
}

[HarmonyPatch]
internal static class Gsd2StoryPartyCasualties
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.CharaKillFunc));
        yield return AccessTools.Method(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.CalcDeadChara));
    }
    [HarmonyPostfix] private static void Postfix() => Gsd2StoryParty.CaptureCasualties();
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.SetDeadCharaHpOne))]
internal static class Gsd2StoryPartyBattleExit
{
    [HarmonyPrefix] internal static void Prefix() => Gsd2StoryParty.CaptureCasualties();
    [HarmonyPostfix] internal static void Postfix() => Gsd2StoryParty.KeepFallenAtZero();
}

[HarmonyPatch(typeof(GSD2.BattleChapter), nameof(GSD2.BattleChapter.Update))]
internal static class Gsd2StoryPartyRevivalGuard
{
    [HarmonyPostfix]
    internal static void Postfix(GSD2.BattleChapter __instance)
    {
        // A resurrection spell can clear a KO inside the same battle. Do not
        // interfere with unrecorded KOs, reactions, enemy actors or other battles.
        if (Gsd2StoryParty.Current?.StoryRoster is not { Lost.Count: > 0 } record ||
            __instance.manager?.battle_work is not { player_kazu: > 0 and <= 6 } work ||
            work.pm_data is not { } fighters || fighters.Count < work.player_kazu ||
            GSD2.OldSrcBase.game_work?.party_data?.party_cha_no is not { Count: >= 6 } slots) return;
        for (int i = 0; i < work.player_kazu; i++)
        {
            if (fighters[i] is not { party_player_no: < 6, hp: > 0 } actor ||
                slots[actor.party_player_no] != actor.chara_id || !record.Lost.Contains(actor.chara_id)) continue;
            actor.hp = actor.disp_hp = 0;
            actor.dead_flg = actor.disp_dead_flg = 1;
        }
    }
}

[HarmonyPatch(typeof(GSD2.BattleChapter), nameof(GSD2.BattleChapter.OnDestroy))]
internal static class Gsd2StoryPartyBattleComplete
{
    // Leave slot indices intact until the battle and its rewards have finished.
    [HarmonyPostfix] internal static void Postfix() => Gsd2StoryParty.RemoveFallen();
}

[HarmonyPatch(typeof(GSD2.MapChapter), nameof(GSD2.MapChapter.Update))]
internal static class Gsd2StoryPartyMap
{
    [HarmonyPrefix] private static void Prefix() => Gsd2StoryParty.RemoveFallen();
}

// Mask unavailable fighters only while a native party service assembles its reserve
// list. Recruitment and scenario flag queries elsewhere must receive the real result.
[HarmonyPatch]
internal static class Gsd2StoryPartyService
{
    [ThreadStatic] internal static int Depth;
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in new[] { typeof(GSD2.EventOverlayClass.Overlay_partychg), typeof(GSD2.EventOverlayClass.Overlay_partychg1) })
            foreach (string method in new[] { "PCireruTblSet", "PCpartyAllTblSet" }) yield return AccessTools.Method(type, method);
    }
    [HarmonyPrefix]
    private static void Prefix(out bool __state)
    {
        __state = Gsd2StoryParty.Current?.StoryRoster?.Lost.Count > 0;
        if (__state) Depth++;
    }
    [HarmonyFinalizer] private static void Finalizer(bool __state) { if (__state) Depth--; }
}

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_cha_flag))]
internal static class Gsd2StoryPartyServiceFilter
{
    [HarmonyPostfix]
    private static void Postfix(int __0, int __1, ref int __result)
    {
        if (Gsd2StoryPartyService.Depth > 0 && __0 == 4 && Gsd2StoryParty.Current?.StoryRoster?.Lost.Contains(__1) == true)
            __result = 0;
    }
}
