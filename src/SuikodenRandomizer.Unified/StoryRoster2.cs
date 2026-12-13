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
    internal static bool CanRemove(int role) => Gsd2CharacterCatalog.IsNormalCombat(role) && GSD2.G2_SYS.G2_cha_flag(8, role) == 1;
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
                run.Trace(Gsd2CharacterCatalog.GetName(run.MapDisplayId(actor.chara_id)) + " fell in battle and has left the roster.");
        }
    }

    internal static void RemoveFallen()
    {
        if (Current?.StoryRoster is not { Lost.Count: > 0 } record ||
            GSD2.OldSrcBase.game_work is not { } game || game.party_data?.party_cha_no is not { Count: >= 6 } roles) return;
        for (int slot = 0; slot < 6; slot++)
        {
            int role = roles[slot];
            if (!record.Lost.Contains(role)) continue;
            // The same native eligibility check used by Leona protects required story actors.
            // Keep the original follower and event identity until the script releases the slot.
            if (CanRemove(role)) GSD2.G2_SYS.G2_pamem_out(slot);
            else if (game.chara_data?.c_varia_dat is { } states && role < states.Count && states[role] is { } state)
                state.now_hp = 0;
        }
    }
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
    [HarmonyPrefix] private static void Prefix() => Gsd2StoryParty.CaptureCasualties();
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
