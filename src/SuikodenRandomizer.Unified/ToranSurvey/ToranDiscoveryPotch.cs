extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.get_monster_okane))]
internal static class S1CampaignPotch
{
    [HarmonyPostfix]
    internal static void Postfix()
    {
        if (AvatarRuntime.Current is not { IsAdmitted: true } campaign || campaign.CampaignRules.PotchMultiplier == 1 ||
            GSD1.BattleBase.exit_work is not { monster_okane: > 0 } reward) return;
        // Native recalculates this total from zero for each victory, including
        // special encoded Potch amounts and the party's Prosperity rune bonuses.
        // The normal reward screen and wallet credit consume this same total.
        reward.monster_okane = (int)Math.Min(int.MaxValue, (long)reward.monster_okane * campaign.CampaignRules.PotchMultiplier);
    }
}
