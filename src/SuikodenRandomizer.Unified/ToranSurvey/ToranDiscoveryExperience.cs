extern alias GSD1;

using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class S1CampaignExperience
{
    [HarmonyPostfix]
    internal static void Postfix()
    {
        if (AvatarRuntime.Current is not { IsAdmitted: true } campaign || campaign.CampaignRules.ExperienceMultiplier == 1) return;
        // calc_exp rebuilds these one-based awards on each call, including the
        // native party split, Fortune effect, minimum XP and zero for fallen allies.
        if (GSD1.BattleBase.battle_work is not { player_kazu: >= 1 and <= 6 } battle ||
            GSD1.BattleBase.exit_work?.exp is not { } awards || awards.Count <= battle.player_kazu) return;
        for (int slot = 1; slot <= battle.player_kazu; slot++)
            awards[slot] = campaign.CampaignRules.ScaleBattleExperience(awards[slot]);
    }
}
