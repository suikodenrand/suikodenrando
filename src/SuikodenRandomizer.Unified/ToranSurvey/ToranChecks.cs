extern alias GSD1;

using HarmonyLib;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranChecks
{
    private sealed record Site(byte Area, byte Village, byte Map, int X, int Y, int Role, int FlagByte, byte Mask, int Item);
    private static readonly Site[] Sites =
    {
        new(1, 3, 0, 54, 12, 91, 0, 0, 0),
        new(1, 1, 5, 14, 19, 92, 0, 0, 0),
        new(1, 5, 8, 20, 16, 95, 0, 0, 0),
        new(1, 5, 2, 18, 19, -1, 174, 16, 71),
        new(0, 6, 1, 56, 14, -1, 170, 2, 25),
        new(0, 7, 0, 32, 16, -1, 171, 2, 42)
    };

    internal static int Identify(GSD1.PARTY_DATA p, GSD1.EVENT_WK entry)
    {
        if (entry.flag1 is not (3 or 32)) return -1;
        for (int i = 0; i < Sites.Length; i++)
        {
            var site = Sites[i];
            if (p.area_no != site.Area || p.vil_no != site.Village || p.map_no != site.Map
                || entry.x != site.X || entry.y != site.Y) continue;
            var put = entry.eventPut;
            if (put is not { Count: >= 3 }) return -1;
            if (site.Role >= 0)
                return entry.flag1 == 3 && put[0] == 17 && put[1] == site.Role && put[2] == 6 ? i : -1;
            return entry.flag1 == 32 && put[0] == 8 && put[1] == site.FlagByte && put[2] == site.Mask ? i : -1;
        }
        return -1;
    }

    internal static int BeforeGrant(GSD1.Event_c driver, bool recruit)
    {
        var g = GSD1.OldSrcBase.game_work;
        if (g?.party_data is not { } party || driver.eventWK is not { } entry) return -1;
        int i = Identify(party, entry);
        if (i < 0) return -1;
        var s = Sites[i];
        var command = driver.eventComTMP;
        int operand = driver.eventComTMPindex;
        if (command is null || operand < 1 || operand >= command.Count) return -1;
        if (recruit)
        {
            if (s.Role < 0 || (g.member_flag[s.Role] & 3) != 0 || command[operand - 1] != 0x45 || command[operand] != s.Role) return -1;
            return (i, operand) is (0, 31 or 33) or (1, 61) or (2, 70) ? i : -1;
        }
        return s.Role < 0 && operand == 6 && command[5] == 0x49 && command[6] == s.Item ? i : -1;
    }

    internal static void AfterGrant(ToranSurveyCampaign survey, GSD1.Event_c driver, int i)
    {
        if (i < 0) return;
        var game = GSD1.OldSrcBase.game_work;
        var s = Sites[i];
        if (s.Role >= 0)
        {
            if ((game.member_flag[s.Role] & 3) != 0) survey.Credit(i);
        }
        else if (driver.eventKettei == 1) survey.Credit(i);
        else if (driver.eventKettei == 0)
        {
            // Vanilla marks the chest before the item-grant opcode. Leave it available
            // for a return visit after the player frees space.
            game.tmpEventFlagS[s.FlagByte] &= (byte)~s.Mask;
            survey.Message = "Inventory full. Make room and revisit this chest.";
        }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), "eventMemberIn")]
internal static class ToranMemberGrantPatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance, out int __state)
        => __state = ToranSurveyCampaign.Current is null ? -1 : ToranChecks.BeforeGrant(__instance, true);

    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, int __state)
    {
        if (__state >= 0 && ToranSurveyCampaign.Current is { } survey) ToranChecks.AfterGrant(survey, __instance, __state);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), "eventItem")]
internal static class ToranItemGrantPatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance, out int __state)
        => __state = ToranSurveyCampaign.Current is null ? -1 : ToranChecks.BeforeGrant(__instance, false);

    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, int __state)
    {
        if (__state >= 0 && ToranSurveyCampaign.Current is { } survey) ToranChecks.AfterGrant(survey, __instance, __state);
    }
}
