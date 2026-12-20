extern alias GSD1;

using System;
using HarmonyLib;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryWipe
{
    static partial void ReturnFromHydra(ToranCampaign run, GSD1.PARTY_DATA party);
    private sealed record Origin(ToranOpenParty.PartySession Run, IntPtr Game, IntPtr Owner,
        byte Area, byte Village, byte Map, int X, int Y, byte FieldVillage, byte Transport,
        ushort FieldX, ushort FieldY, byte FieldTransport);

    private static Origin? _origin;
    private static Origin? _eligible;
    private static Origin? _queued;

    internal static void Capture()
    {
        _origin = _eligible = _queued = null;
        if (ToranOpenParty.Current is not { CanLoseFighters: true } run || !run.Runtime.IsActive) return;
        var game = GSD1.OldSrcBase.game_work;
        if (game?.battle_data is not { } owner || game.party_data is not { } party || party.field_village_flag > 1) return;
        // Story events own village battle outcomes, including their authored losses.
        // Only intercept ordinary overworld encounters with the hero in the active party.
        if (run.Discovery is null && (party.field_village_flag != 1 ||
            !System.Linq.Enumerable.Contains(ToranOpenParty.ActiveRoles(), SuikodenRandomizer.Core.CombatCatalog.TirId))) return;
        var field = GSD1.OldSrcBase.global_work?.fmain_c;
        if (party.field_village_flag == 1 && field is null) return;
        // Village battle_out_set has just recorded the leader's grid square in PARTY_DATA.
        // The overworld keeps its scroll tile separately, even while the map is unloaded.
        _origin = new(run, game.Pointer, owner.Pointer,
            party.area_no, party.vil_no, party.map_no, party.x, party.y, party.field_village_flag, party.party_ido_syudan,
            field?.map_offsetX ?? 0, field?.map_offsetY ?? 0, field?.field_apx ?? 0);
    }

    internal static void Finish()
    {
        var origin = _origin;
        _origin = _eligible = _queued = null;
        if (origin is null || GSD1.BattleBase.battle_work?.flg_table is not { Count: > 2 } flags || !flags[2] ||
            ToranOpenParty.Current is not { } run || !ReferenceEquals(run, origin.Run)) return;
        var game = GSD1.OldSrcBase.game_work;
        // Each field or village encounter allocates its own BATTLE_DATA before
        // BattleBase.battle. This owner survives both the battle scene and its fade.
        if (game?.Pointer == origin.Game && game.battle_data?.Pointer == origin.Owner && ToranOpenParty.CanRecoverWipe(run))
            _eligible = origin;
    }

    internal static void AfterCleanup(int result)
    {
        // end_free invokes the formation's authored exit callback before reading
        // its final Continue flag and freeing BATTLE_WORK. Only -1 queues Game Over.
        _queued = result == -1 ? _eligible : null;
        _eligible = null;
    }

    internal static bool Resume()
    {
        var origin = _queued;
        _queued = null;
        if (origin is null || !ReferenceEquals(origin.Run, ToranOpenParty.Current)) return false;
        var run = origin.Run;
        var game = GSD1.OldSrcBase.game_work;
        var manager = GSD1.ChapterManager.GR1Instance;
        if (game?.Pointer != origin.Game || game.battle_data?.Pointer != origin.Owner ||
            game.party_data is not { } party || manager is null) return false;
        var field = GSD1.OldSrcBase.global_work?.fmain_c;
        if ((origin.FieldVillage == 1 && field is null) || !ToranOpenParty.RestoreWipeParty(run)) return false;

        party.area_no = origin.Area;
        party.vil_no = origin.Village;
        party.map_no = origin.Map;
        party.x = origin.X;
        party.y = origin.Y;
        party.field_village_flag = origin.FieldVillage;
        party.party_ido_syudan = origin.Transport;
        if (origin.FieldVillage == 1 && field is not null)
        {
            field.map_offsetX = origin.FieldX;
            field.map_offsetY = origin.FieldY;
            field.field_apx = origin.FieldTransport;
        }
        // The normal-return branch of battle_end_free copies the previous map
        // step to next, marks step 3 (battle) as previous, and ends the chapter.
        game.nextgame_step_no = game.prevgame_step_no;
        game.prevgame_step_no = 3;
        manager.chapter_result = 0;
        try
        {
            if (run.Discovery is { } discovery)
            {
                discovery.Boss.OnRecoveredWipe();
                ToranWipeEvents.Recover(discovery);
                ReturnFromHydra(discovery, party);
            }
            run.Notify(party.player_kazu == 1 ? "Tir escaped alone with 1 HP." : "Tir escaped with 1 HP.");
        }
        catch (Exception error) { run.Runtime.Trace("Open World post-battle event recovery failed: " + error.Message); }
        return true;
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle))]
internal static class CampaignWipeStart
{
    [HarmonyPrefix]
    internal static void Prefix()
    {
        try
        {
            ToranOpenParty.RemoveFallen();
            ToranDiscoveryWipe.Capture();
        }
        catch (Exception error) { ToranOpenParty.Current?.Runtime.Trace("Open World could not capture the battle origin: " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class CampaignWipeExit
{
    [HarmonyPrefix]
    internal static void Prefix()
    {
        try { ToranDiscoveryWipe.Finish(); }
        catch (Exception error) { ToranOpenParty.Current?.Runtime.Trace("Open World battle recovery failed: " + error.Message); }
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    internal static void Postfix(int __result)
    {
        ToranDiscoveryWipe.AfterCleanup(__result);
        // Wait for the native writeback, reward and encounter callbacks to release
        // their battle rows. This also handles consecutive scripted encounters.
        ToranOpenParty.RemoveFallen();
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_game_over))]
internal static class CampaignWipeContinue
{
    [HarmonyPrefix]
    internal static bool Prefix(ref int __result)
    {
        try
        {
            if (!ToranDiscoveryWipe.Resume()) return true;
            __result = 0;
            return false;
        }
        catch (Exception error)
        {
            ToranOpenParty.Current?.Runtime.Trace("Open World could not restore the battle origin: " + error.Message);
            return true;
        }
    }
}
