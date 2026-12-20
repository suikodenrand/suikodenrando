extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Recording;
using System;
using System.Linq;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryWorld
{
    private static readonly int[] SupportMembers = CaptureCatalog.Characters
        .Where(character => character.SourceRole == "Non-Combat").Select(character => character.Id).ToArray();

    // Gregminster's va1 street places the fountain at (94,38). Its southern
    // collision row ends at y=58. This is the middle of its walkable front edge.
    internal const byte FountainX = 101, FountainY = 59;

    internal static void SetStartingParty(ToranCampaign run, GSD1.GAME_WORK game, (int First, int Second) roles)
    {
        RecruitSupport(game);
        // The shared founding snapshot already marks the island encounter complete.
        // Only clear Clay Doll's bit on New Game. Loading must preserve a victory.
        if (ToranOpenParty.Enabled(run)) game.tmpEventFlagS[2] &= 0xfe;
        var party = game.party_data;
        // The native map initialization rebuilds the three residents and sprites
        // from these six canonical slots, just as it does when loading a save.
        for (int slot = 0; slot < party.chara_code.Count; slot++)
        {
            party.chara_code[slot] = (short)(slot switch { 0 => CombatCatalog.TirId, 1 => roles.First, 2 => roles.Second, _ => -1 });
            party.narabi[slot] = (sbyte)(slot < 3 ? slot : -1);
        }
        party.player_kazu = 3;
        foreach (int role in new[] { roles.First, roles.Second })
        {
            byte flag = game.member_flag[role];
            game.member_flag[role] = (byte)(((flag & 2) != 0 ? 0 : flag & ~4) | 9);
            ToranOpenParty.Register(run, role);
        }
    }

    internal static void RecruitSupport(GSD1.GAME_WORK game)
    {
        var flags = game.member_flag;
        if (flags is null || SupportMembers.Any(role => role >= flags.Count))
            throw new InvalidOperationException("Support recruitment flags are unavailable.");
        foreach (int role in SupportMembers)
        {
            byte flag = flags[role];
            // Match the native MEMADD transformation without creating party residents.
            flags[role] = (byte)(((flag & 2) != 0 ? 0 : flag & ~4) | 9);
        }
    }

    internal static void SetStart(GSD1.PARTY_DATA party, bool secured = false)
    {
        party.area_no = party.vil_no = party.map_no = 0;
        party.x = FountainX;
        party.y = FountainY;
        if (secured)
        {
            party.area_no = party.vil_no = 1;
            party.x = 19;
            party.y = 61;
        }
        party.field_village_flag = 0;
        party.party_ido_syudan = 0;
        SetFieldReturn(secured);
    }

    // Starting in town and returning on Black both bypass fieldMain. The
    // street's VILLAGEOUT FF command otherwise reuses the last field offset.
    internal static void SetFieldReturn(bool secured = false)
    {
        if (GSD1.OldSrcBase.global_work?.fmain_c is { } field)
        {
            field.map_offsetX = (ushort)(secured ? 65 : 58);
            field.map_offsetY = (ushort)(secured ? 32 : 40);
            field.field_apx = 0;
            field.auto_exe = byte.MaxValue;
        }
    }
}

[HarmonyPatch(typeof(GSD1.SaveDataManager), "CopySaveDataToGameWork")]
internal static class ToranDiscoverySupportLoad
{
    [HarmonyPostfix]
    internal static void Postfix(bool __result, GSD1.GAME_WORK __1)
    {
        if (!__result || ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run)) return;
        try
        {
            ToranDiscoveryWorld.RecruitSupport(__1 ?? throw new InvalidOperationException("Restored game state unavailable."));
            run.SyncSoulEater(__1);
        }
        catch (Exception error) { run.Runtime.Fail("Open World party restoration failed: " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Village_c), "InitPlayer")]
internal static class ToranDiscoveryFountainPatch
{
    [HarmonyPostfix]
    internal static void Postfix(int __0, int __1)
    {
        if (ToranCampaign.Current is not { } campaign) return;
        if (!campaign.AwaitingStart)
        {
            ToranIslandPassage.Arrived(campaign, __0, __1);
            return;
        }
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (party is { map_no: 0, field_village_flag: 0, party_ido_syudan: 0, player_kazu: 3 } &&
            (campaign.Liberation?.Data.Start == "toran"
                ? (party.area_no, party.vil_no, __0, __1) == (1, 1, 19, 61)
                : (party.area_no, party.vil_no, __0, __1) == (0, 0, ToranDiscoveryWorld.FountainX, ToranDiscoveryWorld.FountainY)))
            campaign.ConfirmStart();
        else
            campaign.Runtime.Fail($"Unexpected first Open World spawn at {party?.area_no}/{party?.vil_no}/{party?.map_no}, ({__0}, {__1}).");
    }
}

// The lake castle landmark contains multiple MAPINFO records at the same
// position. Select its original ruins while leaving the fishing boat and
// the ruins dungeon available independently of story-driven HQ upgrades.
[HarmonyPatch(typeof(GSD1.Fmain_c), "VillageEnterCheck")]
internal static class ToranDiscoveryCastleEntrancePatch
{
    [HarmonyPrefix]
    internal static bool Prefix(int __0, ref bool __result)
    {
        // The Elf Village and its burnt variant share one field landmark.
        // Always select the intact village for Open World, including older saves
        // that already contain the story flag for the burnt version.
        if (ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run) && __0 == 2 &&
            GSD1.OldSrcBase.game_work?.party_data?.area_no == 2)
        {
            __result = true;
            return false;
        }
        if (ToranCampaign.Current is null || GSD1.OldSrcBase.game_work?.party_data?.area_no is not (1 or 9) ||
            __0 is not (3 or 5 or 6 or 7 or 9 or 10 or 11 or 12)) return true;
        __result = __0 == 3;
        return false;
    }
}

// Seek Valley (vf2) has a normal, unconditional village trigger, but all
// four of its field tiles are mountains. Let the native movement and village
// scan handle the last step from the south. Never change the landing mask.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.cell_chk))]
internal static class ToranDiscoverySeekValley
{
    private const int LandmarkX = 14, LandmarkY = 62;

    [HarmonyPostfix]
    internal static void Postfix(GSD1.Fmain_c __instance, int __0, int __1, ref bool __result)
    {
        // cell_chk also probes sideways moves when the requested direction
        // is blocked. Only accept a northward probe for northward input.
        if (__result || __0 is not (0 or 6 or 7) || __1 is not (0 or 6 or 7) ||
            __instance.map_offsetY != LandmarkY + 1 || __instance.field_apx != 0 ||
            GSD1.OldSrcBase.game_work?.party_data is not { area_no: 5, field_village_flag: 1, party_ido_syudan: 0 }) return;

        int x = __instance.map_offsetX + GSD1.Fmain_c.xhos8[__0];
        if (x < LandmarkX - 5 || x > LandmarkX - 4 ||
            ToranCampaign.Current is not { Liberation: null, Runtime.IsActive: true } run ||
            !ToranOpenParty.Enabled(run) || !run.HasAirship || ToranDiscoveryAirship.IsFlying(run)) return;

        // Leave collision intact if this chart cannot actually take us inside.
        __result = __instance.f_work?.map_info is { Count: > 1 } sites &&
            sites[1] is { villageZX: LandmarkX, villageZY: LandmarkY, mapEMapNo: 0, mapFZX: 19, mapFZY: 10 };
    }

    // VILLAGEOUT FE subtracts (5,1). Return to (9,63), a walkable tile
    // outside the trigger and next to the landing at (10,63), even on reload.
    internal static byte[] SouthExit() => [3, 254, LandmarkX, LandmarkY + 2, 253];
}

// The two charts overlap at the west gate of Great Forest. On the eastern
// chart fieldMain selects MAPINFO 2/8. It has no village asset (index -1)
// and its sound 1041 is the Dwarves theme. Redirect before the map chapter
// resolves either the asset or the music, leaving the native table intact.
[HarmonyPatch(typeof(GSD1.Fmain_c), "fieldClose")]
internal static class ToranDiscoveryForestEntrance
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Fmain_c __instance)
    {
        if (ToranCampaign.Current is { } current && GSD1.OldSrcBase.game_work?.party_data is { } arrival)
            ToranIslandPassage.RecordFieldArrival(current, arrival);
        if (ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            GSD1.OldSrcBase.game_work?.party_data is not { area_no: 2, vil_no: 8, map_no: 0, x: 24, y: 38 } party ||
            !ToranFlightRoutes.TryProject(2, __instance.map_offsetX, __instance.map_offsetY, 1, out int x, out int y) ||
            x is not (81 or 82) || y is not (82 or 83)) return;

        // MAPINFO 1/5 is vb6 room 0, sound 1036. The normal exit uses the
        // field offsets, so preserve the exact approach tile on that chart.
        party.area_no = 1;
        party.vil_no = 5;
        party.x = 33;
        party.y = 43;
        __instance.map_offsetX = (ushort)x;
        __instance.map_offsetY = (ushort)y;
        run.Runtime.Trace($"TORAN DISCOVERY Great Forest west gate 2/8 redirected to 1/5 (vb6/0) at field {x},{y}.");
    }
}

// Story transfers also enter HQ directly, without consulting a field entrance.
// SetEventMap receives the cursor immediately after VILLAGEOUT and returns 3 for
// a cross-village load. Its FD form normally indexes the HQ layout by level - 1.
[HarmonyPatch(typeof(GSD1.Event_c), "SetEventMap")]
internal static class ToranDiscoveryCastleTransferPatch
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance, ref int __result)
    {
        if (ToranCampaign.Current is { } run) ToranIslandPassage.RecordShuttle(run, __instance);
        if (ToranCampaign.Current is null || GSD1.OldSrcBase.global_work?.village_c?.fm_party_data is not { } party ||
            AtHeadquarters(party.area_no, party.vil_no) || __instance.eventComTMP is not { } code) return true;

        int cursor = __instance.eventComTMPindex;
        if ((uint)cursor >= (uint)code.Count) return true;
        int available = code.Count - cursor;
        int width = code[cursor] switch
        {
            0xFD when available >= 5 => 5, // Native command selects an HQ variant using its current level.
            0xFC when available >= 5 && AtHeadquarters(party.area_no, code[cursor + 1]) => 5,
            0xFA when available >= 6 && AtHeadquarters(code[cursor + 1], code[cursor + 2]) => 6,
            _ => 0
        };
        if (width == 0) return true;
        party.area_no = 1;
        party.vil_no = 4;
        party.map_no = 0;
        party.x = 16;
        party.y = 43;
        __instance.eventComTMPindex = cursor + width;
        __result = 3;
        return false;
    }

    [HarmonyPostfix]
    internal static void Postfix(int __result)
    {
        if (__result != 3 && ToranCampaign.Current is { } run) run.PendingIslandBerth = null;
    }

    private static bool AtHeadquarters(byte area, byte village) => area is 1 or 9 &&
        village is (>= 16 and <= 30) or (>= 32 and <= 34) or 38 or (>= 44 and <= 47);
}
