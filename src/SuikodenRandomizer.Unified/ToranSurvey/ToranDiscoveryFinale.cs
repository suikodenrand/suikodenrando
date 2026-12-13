extern alias GSD1;

using HarmonyLib;
using System;
using System.Linq;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryPassages
{
    static partial void PrepareFinale(ToranCampaign run, string village, int map, GSD1.EVENT_VL working)
    {
        if (ToranOpenParty.Enabled(run)) ToranDiscoveryFinale.Prepare(run, village, map, working);
    }
}

internal static class ToranDiscoveryFinale
{
    private const byte End = 253, Transfer = 3, CrossArea = 250;
    private static readonly byte[] Talk = { 5, 6 };
    private static readonly byte[] Never = { 7, 0, 0, 6 };
    private static readonly byte[] GardenScene = { 7, 25, 8, 8, 25, 16, 11, 18, 20, 12, 55, 55, 6, 6, 6, 6, 6 };
    private static ToranCampaign? _approach, _retry;
    private static int _gardenX;

    internal static void Prepare(ToranCampaign run, string village, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        if (events is null || events.Count != room.mapEventMax) return;
        bool cleared = GideDefeated();
        switch (village, map, events.Count)
        {
            case ("vad", 10, 2):
                Change(1, Transfer, CrossArea, 0, 0, 0, 101, 7, End);
                break;
            case ("vad", 1, 6):
                // Both bridge variants and the lower hall share the original dragon courtyard.
                Change(1, Transfer, CrossArea, 0, 9, 0, 39, 13, End);
                if (!run.FinaleOpened || !cleared) events[2].eventForm = new(Never);
                break;
            case ("vac", 0, 37):
                // A save can arrive from the late-story version of the Gregminster
                // field. Return it to the same city with its services and contact.
                events[0].eventForm = new(new byte[] { 6 });
                Change(0, Transfer, CrossArea, 0, 0, 0, 101, 107, End);
                break;
            case ("vac", 17, 7):
                Change(1, Transfer, CrossArea, 0, 9, 0, 39, 92, End);
                Change(0, Transfer, CrossArea, 0, 0, 0, 101, 7, End);
                // The stock scene forcibly calls Viktor and Flik out of formation. Ain
                // Gide can deliver his own final line and start his original battle alone.
                if (events[2] is { flag1: 3, image: 117, x: 23, y: 10 } gide)
                {
                    gide.eventForm = new(run.FinaleOpened ? Talk : Never);
                    Change(2, 11, 0, 18, 0, 117, 28, 0, 0, 11, 2, 12, 71, 0, End);
                    for (int i = 3; i <= 5; i++) events[i].eventForm = new(Never);
                }
                break;
            case ("vad", 9, 49) when !run.FinaleOpened || !cleared:
                // A pre-existing save on the upper floor can always walk back
                // down. None of the transformation or victory scenes may run yet.
                for (int i = 8; i < events.Count; i++) events[i].eventForm = new(Never);
                break;
            case ("vad", 9, 49) when run.FinaleOpened && cleared:
                // After Barbarossa's farewell and leap, the remainder of event 24
                // stages an escape with two fixed party slots. Enter the original
                // Stars epilogues and credits directly with the player's actual roster.
                var farewell = events[24].eventCom.ToArray();
                if (farewell.Length == 241 && farewell.AsSpan(99, 9).SequenceEqual(new byte[] { 65, 226, 10, 5, 65, 228, 43, 10, 20 }))
                    events[24].eventCom = new(farewell[..108].Concat(new byte[] { 9, 26, 8, 36, Transfer, 252, 9, 0, 0, 0, End }).ToArray());
                break;
        }
        void Change(int index, params byte[] script) => events[index].eventCom = new(script);
    }

    private static bool GideDefeated() => GSD1.OldSrcBase.game_work?.tmpEventFlagS is { Count: > 25 } flags && (flags[25] & 8) != 0;

    internal static void TalkOrApproach(ToranCampaign run, GSD1.Event_c driver)
    {
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (driver.eventComTMPindex != 0 || party is not { field_village_flag: 0 }) return;
        if (ToranFountainContact.IsContact(driver)) run.FountainMessage = null;
        else if (run.FinaleOpened && (party.area_no, party.vil_no, party.map_no, driver.eventNo) == (0, 0, 0, 1) &&
            ToranDiscoveryChest.BytesMatch(driver.eventComTMP, new byte[] { 65, 6, 3, 17, 23, 28, End, End, End, End, End }))
            driver.eventComTMP = new(new byte[] { 65, 6, Transfer, CrossArea, 11, 0, 17, 23, 28, End });
        else if (run.FinaleOpened && (party.area_no, party.vil_no, party.map_no, driver.eventNo) == (11, 8, 9, 8) &&
            ToranDiscoveryChest.BytesMatch(driver.eventWK?.eventForm, GardenScene))
        {
            _approach = run;
            int x = GSD1.OldSrcBase.global_work?.village_c?.player?.map_x ?? 19;
            _gardenX = Math.Clamp(x, 18, 20);
        }
    }

    // Both courtyards have the same doorway. Only the inward transfer differs.
    internal static bool BlockEntrance(ToranCampaign run, GSD1.PARTY_DATA? party, int? eventNo = null)
    {
        if (party is not { field_village_flag: 0, map_no: 0 } || run.Liberation is not null || run.FinaleOpened ||
            (party.area_no, party.vil_no, eventNo) is not ((0, 9, null or 16) or (11, 8, null or 1))) return false;
        int left = 7 - run.SealCount;
        run.NotifyAtPassage(left == 0
            ? "The palace gate is sealed. Speak to the old man by the Gregminster fountain."
            : $"The palace gate is sealed. Find {left} more {(left == 1 ? "seal" : "seals")}.");
        return true;
    }

    internal static void CheckPassage(ToranCampaign run, int eventNo, ref byte allowed)
    {
        if (GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party) return;
        if (allowed != 0 && BlockEntrance(run, party, eventNo)) allowed = 0;
        if (party.area_no != 11) return;
        if (allowed != 0 && ((party.vil_no, party.map_no, eventNo) is (8, 1, 0) or (8, 8, 1 or 2) or (8, 9, 8)) &&
            (!run.FinaleOpened || !GideDefeated()))
        {
            allowed = 0;
            run.NotifyAtPassage(run.FinaleOpened ? "Ain Gide holds the bridge. Speak to him." : "The upper stair is guarded. Speak to the old man by the Gregminster fountain.");
        }
        else if (ReferenceEquals(_retry, run) && (party.vil_no, party.map_no, eventNo) == (8, 9, 8) &&
            GSD1.OldSrcBase.global_work?.village_c?.player is { } player)
        {
            if (player.map_y == 55 && player.map_x is >= 18 and <= 20) allowed = 0;
            else _retry = null;
        }
    }

    internal static void OnVictory(ToranCampaign run)
    {
        if (!run.FinaleOpened || GSD1.OldSrcBase.game_work is not { party_data: { area_no: 11, vil_no: 0, map_no: 17 }, battle_data: { } data } game ||
            game.tmpEventFlagS is not { Count: > 25 } flags || ToranDiscoveryBattles.OriginalGround(data)?.monster_data is not { Count: 1 } definitions ||
            definitions[0]?.id != "vac_map_28_battle_01_monster_data_00" || GSD1.BattleBase.battle_work is not { monster_kazu: 1 } work ||
            work.player_kazu is < 1 or > 6 || work.pm_kazu != work.player_kazu + 1 ||
            work.pm_data is not { } actors || actors.Count <= work.pm_kazu || actors[work.pm_kazu] is not { hp: 0 }) return;
        for (int i = 1; i <= work.player_kazu; i++)
        {
            if (actors[i] is not { hp: > 0, dead_flg: 0 }) continue;
            flags[25] |= 8; // Native "Ain Gide defeated", also admits Barbarossa's rooftop scene.
            return;
        }
    }

    internal static void Recover(ToranCampaign run, GSD1.PARTY_DATA party)
    {
        // The three heads are fought in a battle-only village. Its normal return
        // unconditionally places Tir at the post-victory scene (19,35).
        if (!run.FinaleOpened || (party.area_no, party.vil_no, party.map_no) != (11, 12, 0) ||
            GSD1.OldSrcBase.game_work?.tmpEventFlagS is not { Count: > 25 } flags) return;
        party.vil_no = 8;
        party.map_no = 9;
        party.x = ReferenceEquals(_approach, run) ? _gardenX : 19;
        party.y = 55;
        flags[25] &= 0xef; // Transformation began, but the battle was lost.
        _retry = run;
    }
}

// Suppressing the transfer alone leaves walkable ground behind it. PERAtariCheck
// receives the proposed tile for each step, including diagonal and sliding probes.
[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.PERAtariCheck))]
internal static class ToranDiscoveryPalaceBarrier
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Village_c __instance, GSD1.HUMAN __0, short __1, short __2, ref ushort __result)
    {
        if (__result != 0 || __2 is not (11 or 12) || __1 is < 36 or > 42 ||
            ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            __0 is null || __instance.player?.Pointer != __0.Pointer) return;

        // Allow a pre-patch save north of the gate to walk south. If it loads
        // on the threshold itself, prevent the next step into the palace.
        bool entering = __2 == 12 && __1 is >= 37 and <= 41 && __0.map_y >= 12;
        bool crossing = __2 == 11 && __0.map_y == 12 && __0.map_x is >= 37 and <= 41;
        if ((entering || crossing) && ToranDiscoveryFinale.BlockEntrance(run, __instance.fm_party_data))
            __result = 0x0d; // Native solid actor collision.
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryFinaleTalk
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run))
            ToranDiscoveryFinale.TalkOrApproach(run, __instance);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryFinaleStair
{
    [HarmonyPostfix]
    internal static void Postfix(int __0, int __1, ref byte __result)
    {
        if (__1 == 0 && ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run))
            ToranDiscoveryFinale.CheckPassage(run, __0, ref __result);
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class ToranDiscoveryFinaleVictory
{
    [HarmonyPostfix]
    internal static void Postfix()
    {
        if (ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run)) ToranDiscoveryFinale.OnVictory(run);
    }
}
