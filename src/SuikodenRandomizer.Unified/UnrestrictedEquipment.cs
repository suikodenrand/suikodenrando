using System;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// Install these only for the selected game's explicitly opted-in Shuffle profile.
// The limited starting-equipment preference and Plugins Only retain their old behavior.
internal static class UnrestrictedEquipment
{
    internal static void Install(Harmony harmony, int game)
    {
        Type[] patches = game switch
        {
            1 => new[] { typeof(S1Wearability), typeof(S1ShieldSlots), typeof(S1OrbEligibility) },
            2 => new[] { typeof(S2ArmorSlots), typeof(S2Wearability), typeof(S2OrbEligibility), typeof(S2RuneAffinity) },
            _ => throw new ArgumentOutOfRangeException(nameof(game))
        };
        UnifiedPlugin.ApplyPatches(harmony, patches);
        if (game == 1) JoiningEquipmentPlan.Unrestricted = true;
        else Gsd2EquipmentRules.Unrestricted = true;
    }
}
