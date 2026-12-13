extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranDiscoveryBoss
{
    private const string DragonId = "vb5g_map_01_battle_01_monster_data_00";
    private static readonly byte[] DeepDoor = { 86, 1, 3, 252, 6, 4, 10, 11, 253, 253, 253, 253, 253 };
    private static readonly byte[] EnterChamber = { 3, 250, 1, 48, 1, 25, 42, 253 };
    private static readonly byte[] ReturnToGate = { 3, 250, 1, 4, 19, 52, 43, 253 };
    private static readonly byte[] ReturnToDock = { 3, 250, 1, 4, 0, 16, 43, 253 };
    private static readonly byte[] DragonBattle = { 71, 0, 253 };
    private static readonly byte[] End = { 253 };
    private static readonly byte[] SouthExit = { 11, 24, 27, 12, 45, 46, 4, 2, 6 };
    private static readonly byte[] Never = { 7, 0, 0, 6 };
    private bool _battleRequested, _battleEnded, _recoveredWipe;

    internal void RestoreChamber(ToranCampaign campaign, GSD1.SaveDataManager.SaveData save)
    {
        // The native snapshot contains the party and location, but not the selected
        // ambient event. A solo Tir loading inside this room can leave and retry.
        _recoveredWipe = !campaign.BossDefeated && campaign.Options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke
            && save.party_data is { area_no: 1 or 9, vil_no: 48, map_no: 1, field_village_flag: 0, player_kazu: 1 } party
            && party.chara_code is { Count: > 0 } codes && codes[0] == CombatCatalog.TirId;
    }

    internal void OnRecoveredWipe()
    {
        EndOriginal();
        if (_battleRequested && GSD1.OldSrcBase.game_work?.party_data is { area_no: 1 or 9, vil_no: 48, map_no: 1 })
            _recoveredWipe = true;
    }

    internal void PrepareRecoveryExit(GSD1.Event_c driver)
    {
        if (!_recoveredWipe || GSD1.OldSrcBase.game_work?.party_data is not { area_no: 1 or 9, vil_no: 48, map_no: 1 }
            || driver.eventWK is not { flag1: 0, x: 0, y: 0 } entry) return;
        int scene = ChamberScene(entry, entry.eventCom);
        if (scene < 0) return;
        // map_init deep-copies these room events. Repurpose the first ambient scene as
        // a southbound exit and disable the other two before the native movement scan.
        entry.eventForm = new Il2CppStructArray<byte>(scene == 0 ? SouthExit : Never);
        entry.eventCom = new Il2CppStructArray<byte>(scene == 0 ? ReturnToGate : End);
    }

    internal void CheckDoor(ToranCampaign campaign, GSD1.Event_c driver, ref byte eligible)
    {
        if (eligible == 0 || GSD1.OldSrcBase.game_work?.party_data is not { area_no: 1 or 9, vil_no: 4 } party
            || driver.eventWK is not { flag1: 0 } entry) return;
        var message = ClosedDoor(campaign, party.map_no, entry.eventCom);
        if (message is null) return;
        // Reject the transfer during the normal movement scan, so the player can turn back.
        eligible = 0;
        campaign.NotifyAtPassage(message);
    }

    private static string? ClosedDoor(ToranCampaign campaign, int map, Il2CppStructArray<byte>? command)
    {
        if (map != 19 || !ToranDiscoveryChest.BytesMatch(command, DeepDoor)) return null;
        return campaign.BossDefeated ? $"The chamber is quiet. The {campaign.RuinsGuardian} has fallen." : null;
    }

    internal void InspectCommand(ToranCampaign campaign, GSD1.Event_c driver)
    {
        if (InspectOriginal(campaign, driver)) return;
        if (driver.eventComTMPindex != 0 || driver.eventWK is not { flag1: 0, x: 0, y: 0 } entry
            || GSD1.OldSrcBase.game_work?.party_data is not { area_no: 1 or 9 } party) return;

        var command = driver.eventComTMP;
        if (party.vil_no == 4 && ClosedDoor(campaign, party.map_no, command) is { } message)
        {
            campaign.NotifyAtPassage(message);
            Replace(driver, End);
        }
        else if (party.vil_no == 4 && party.map_no == 19 && driver.eventNo == 1
            && ToranDiscoveryChest.BytesMatch(command, DeepDoor))
        {
            _battleRequested = _battleEnded = _recoveredWipe = false;
            Replace(driver, EnterChamber);
        }
        else if (party.vil_no == 48 && party.map_no == 1 && (uint)driver.eventNo <= 2)
        {
            if (_recoveredWipe)
            {
                // A selected event may still hold the original command buffer even
                // after the working room's form and command have been replaced.
                if (driver.eventNo != 0 || !ToranDiscoveryChest.BytesMatch(entry.eventForm, SouthExit)
                    || !ToranDiscoveryChest.BytesMatch(command, ReturnToGate)) Replace(driver, End);
                return;
            }
            if (ChamberScene(entry, command) != driver.eventNo) return;
            // These three mutually story-conditioned ambient events would found the castle,
            // reorder the original party or recruit Luc. Only the authored battle is needed.
            if (campaign.BossDefeated) Replace(driver, ReturnToDock);
            else if (_battleEnded) Replace(driver, ReturnToGate);
            else if (_battleRequested) Replace(driver, End);
            else
            {
                _battleRequested = true;
                campaign.Runtime.Trace($"TORAN DISCOVERY entering the battle with the {campaign.RuinsGuardian}.");
                Replace(driver, DragonBattle);
            }
        }
    }

    private static int ChamberScene(GSD1.EVENT_WK entry, Il2CppStructArray<byte>? command)
    {
        var form = entry.eventForm;
        if (form is not { Count: 8 } || form[1] != 12 || form[3] != 6 || command is not { Count: > 0 }) return -1;
        return (form[0], form[2], command.Count, command[0]) switch
        {
            (8, 64, 60, 16) when command[53] == 71 => 0,
            (8, 128, 134, 9) => 1,
            (7, 128, 57, 10) => 2,
            _ => -1
        };
    }

    private static void Replace(GSD1.Event_c driver, byte[] code) =>
        driver.eventComTMP = new Il2CppStructArray<byte>(code);

    internal void OnExperience(ToranCampaign campaign)
    {
        OriginalVictory(campaign);
        // calc_exp is dispatched on the native reward path. Check the actual enemy
        // definition and combatants before accepting it. Retreat and defeat do not qualify.
        var game = GSD1.OldSrcBase.game_work;
        if (!_battleRequested || _battleEnded || _recoveredWipe || campaign.BossDefeated
            || game?.party_data is not { area_no: 1 or 9, vil_no: 48, map_no: 1 }
            || game.battle_data is not { } battle || ToranDiscoveryBattles.OriginalGround(battle)?.monster_data is not { Count: 1 } definitions
            || definitions[0]?.id != DragonId
            || GSD1.BattleBase.battle_work is not { monster_kazu: 1 } work
            || work.player_kazu is < 1 or > 6 || work.pm_kazu != work.player_kazu + 1
            || work.pm_data is not { } actors || actors.Count <= work.pm_kazu
            || actors[work.pm_kazu] is not { hp: 0 }) return;
        for (int i = 1; i <= work.player_kazu; i++)
        {
            if (actors[i] is not { hp: > 0, dead_flg: 0 }) continue;
            campaign.CompleteBoss();
            return;
        }
    }

    internal void OnBattleEnd()
    {
        EndOriginal();
        if (_battleRequested) _battleEnded = true;
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryBossGatePatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance, int __1)
    {
        if (__1 != 0 || ToranCampaign.Current is not { } campaign) return;
        try { campaign.Boss.CheckOriginalRetry(); campaign.Boss.PrepareRecoveryExit(__instance); }
        catch (Exception ex) { campaign.Runtime.Fail("Toran chamber recovery exit failed: " + ex.Message); }
    }

    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, int __1, ref byte __result)
    {
        if (__1 != 0 || __result == 0 || ToranCampaign.Current is not { } campaign) return;
        try { campaign.Boss.CheckOriginalGate(campaign, __instance, ref __result); campaign.Boss.CheckDoor(campaign, __instance, ref __result); }
        catch (Exception ex) { campaign.Runtime.Fail("Toran chamber gate failed: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryBossCommandPatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is not { } campaign) return;
        try { campaign.Boss.InspectCommand(campaign, __instance); }
        catch (Exception ex) { campaign.Runtime.Fail("Toran ruins event failed: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class ToranDiscoveryBossVictoryPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        if (ToranCampaign.Current is not { } campaign) return;
        try { campaign.Boss.OnExperience(campaign); }
        catch (Exception ex) { campaign.Runtime.Fail("Toran boss result failed: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class ToranDiscoveryBossBattleEndPatch
{
    [HarmonyPostfix]
    private static void Postfix() => ToranCampaign.Current?.Boss.OnBattleEnd();
}
