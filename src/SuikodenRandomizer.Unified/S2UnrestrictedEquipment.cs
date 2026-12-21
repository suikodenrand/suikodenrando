extern alias GSD2;

using HarmonyLib;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// G2_CharaEquip_seigen and G2_bogu_seigen take 1-based places. G2_eqp_chk
// takes 0-based places and also handles story flags and absent members.
[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_CharaEquip_seigen))]
internal static class S2ArmorSlots
{
    internal static GSD2.C_VARIA_DAT? Wearer(int role)
    {
        var roster = GSD2.OldSrcBase.game_work?.chara_data;
        return Gsd2CharacterCatalog.IsStoryRole(role) && roster?.c_varia_dat is { } actors && role < actors.Count &&
            roster.c_kotei_dat is { } definitions && role < definitions.Count &&
            definitions[role] != null ? actors[role] : null;
    }

    [HarmonyPostfix]
    internal static void Postfix(int __0, int __1, ref int __result)
    {
        if (__result == -1 && __1 is >= 1 and <= 6 && Wearer(__0) != null) __result = 0;
    }
}

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_bogu_seigen))]
internal static class S2Wearability
{
    [HarmonyPostfix]
    internal static void Postfix(GSD2.OVIT_DATA? __0, GSD2.UNI_DATA __1, int __2, int __3, ref int __result)
    {
        if (__result != -1 || __3 is < 1 or > 6 || __1?.bogu_data?.info is not { Count: >= 2 } flags ||
            S2ArmorSlots.Wearer(__2) is not { } actor) return;
        int mask = flags[1];
        if (__3 <= 3)
        {
            if ((mask & (1 << (__3 - 1))) != 0) __result = 0;
            return;
        }
        if ((mask & 8) == 0 || actor.item_eqp is not { Count: 3 } items) return;
        // Keep the game's two boots/two gloves limit. Skip the destination so
        // replacing one of a pair is legal. Shared supply IDs are not armor.
        int restriction = mask & 0x30;
        if (restriction != 0)
        {
            // Optimize and item movement pass null to request the active item table.
            if ((__0 ?? GSD2.OldSrcBase.game_work?.ovit_data)?.bogu_data is not { } catalog) return;
            int occupied = 0;
            for (int i = 0; i < 3; i++)
            {
                if (i == __3 - 4) continue;
                if (items[i] is not { } item) return;
                if (item.item_no == 0 || (item.use_cnt & 0x70) != 0x10) continue;
                if (item.item_no >= catalog.Count || catalog[item.item_no]?.info is not { Count: >= 2 } other) return;
                if ((other[1] & restriction) != 0 && ++occupied == 2) return;
            }
        }
        __result = 0;
    }
}

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_embl_seigen))]
internal static class S2OrbEligibility
{
    [HarmonyPrefix]
    internal static void Prefix(GSD2.UNI_DATA? __0, int __1, int __2, int __3, out S2EquipmentMenuLocks.State __state)
    {
        __state = __3 == 10 && Gsd2EquipmentRules.IsWeaponRune(__2) &&
            __0?.embl_data?.info is { Count: >= 2 } info && (info[1] & 4) != 0
            ? S2EquipmentMenuLocks.OpenWeapon(__1) : default;
    }

    [HarmonyFinalizer]
    internal static void Restore(S2EquipmentMenuLocks.State __state) => S2EquipmentMenuLocks.Restore(__state);

    // Keep the character table intact. S2RuneAffinity handles zero grades in battle.
    // The Rune Sage asks once for each slot and again for the actual orb.
    [HarmonyPostfix]
    internal static void Postfix(GSD2.UNI_DATA? __0, int __1, int __2, int __3, ref int __result)
    {
        // Do not veto successful native operations such as a scripted grant.
        if (__result != -1 || __3 is < 7 or > 9 || Gsd2EquipmentRules.IsStoryRune(__2) ||
            S2ArmorSlots.Wearer(__1)?.mon_eqp is not { Count: 3 } worn ||
            Gsd2EquipmentRules.IsStoryRune(worn[__3 - 7]) ||
            GSD2.G2_SYS.G2_eqp_chk(__1, __3 - 1) != 0) return;
        if (__2 > 0)
        {
            // Keep weapon-only orbs outside the three body slots. Preserve the
            // protected protagonist view regardless of Harmony postfix order.
            // Name keys 2586 and 2607 denote unused rows in the supported game.
            if (__0?.embl_data is not { info: { Count: > 0 } flags } orb || (flags[0] & 0x70) == 0 ||
                orb.name is 2586 or 2607 ||
                GSD2.OldSrcBase.game_work?.ovit_data?.embl_data is not { } catalog ||
                __2 >= catalog.Count || catalog[__2]?.name != orb.name ||
                !S2RuneMaster.AllowsExchange(__1, __2, __3)) return;
            for (int i = 0; i < 3; i++)
                if (worn[i] == __2) return;
        }
        __result = 0;
    }
}
