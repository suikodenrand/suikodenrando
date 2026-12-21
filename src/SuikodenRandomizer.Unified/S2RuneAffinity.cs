extern alias GSD2;

using HarmonyLib;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// This step scales only the spell's base power. MAG, target defenses, immunities
// and other modifiers are still handled by the native caller.
[HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.CalcMagicDamageAtrbHosei))]
internal static class S2RuneAffinity
{
    [HarmonyPostfix]
    internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __1, ref int __result)
    {
        if (!Gsd2EquipmentRules.Unrestricted || __result != 0 || __1 <= 0 || __0 is < 1 or > 8 ||
            !Gsd2CharacterCatalog.IsStoryRole(__instance.chara_id)) return;

        // A small spell can also round down to zero at a nonzero affinity.
        // Ask the game for the caster's current grade, including shuffled donors.
        if (__instance.PlayerGetMagicAisyo(__0) == 0) __result = __1;
    }
}
