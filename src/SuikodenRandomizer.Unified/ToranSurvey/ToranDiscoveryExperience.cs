extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class S1CampaignExperience
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.First)] // Apply campaign rules before a separate Fix multiplier.
    internal static void Postfix()
    {
        if (AvatarRuntime.Current is not { IsAdmitted: true } campaign) return;
        // calc_exp rebuilds these one-based awards on each call, including the
        // native party split, Fortune effect, minimum XP and zero for fallen allies.
        if (GSD1.BattleBase.battle_work is not { player_kazu: >= 1 and <= 6 } battle ||
            GSD1.BattleBase.exit_work?.exp is not { } awards || awards.Count <= battle.player_kazu) return;
        // Only v7/v8 saves use the custom split.
        if (campaign.CampaignRules is { SevenSealsV7: true, SevenSealsV9: false } &&
            campaign.Discovery is { Liberation: null, Seals.Guarded: true })
        {
            Span<int> shares = stackalloc int[6];
            if (TryShare(battle, shares))
            {
                for (int slot = 1; slot <= battle.player_kazu; slot++)
                    awards[slot] = campaign.CampaignRules.ScaleBattleExperience(shares[slot - 1]);
                return;
            }
            campaign.Trace("Unrecognized Seven Seals reward data. Keeping native battle XP.");
        }
        var rules = campaign.CampaignRules;
        Span<int> ceilings = stackalloc int[6];
        bool capped = false;
        if (rules.GraduatedExperience && (rules.StoryProfiles || rules.SevenSealsV10 &&
            campaign.Discovery is { Liberation: null, Seals.Guarded: true }) &&
            ToranDiscoveryBattles.ExperiencePartyLevel(campaign) is int median && median is >= 1 and < 30)
        {
            capped = TryCeilings(battle, median, ceilings);
            if (capped)
            {
                // Native has already doubled Fortune awards. Doubling the ceiling
                // gives the same result as applying Fortune after the base cap.
                for (int slot = 1; slot <= battle.player_kazu; slot++)
                    awards[slot] = Math.Min(awards[slot], ceilings[slot - 1]);
            }
        }
        if ((rules.Variants(false) || rules.Variants(true)) && GSD1.BattleBase.g1_exp_table is { Count: >= 30 } table &&
            battle.p_battle_data is { } players && players.Count > battle.player_kazu)
        {
            Span<int> levels = stackalloc int[6];
            Span<ToranEncounterPlan.Tier> tiers = stackalloc ToranEncounterPlan.Tier[6];
            if (TryDefeatedLevels(battle, levels, out int count, tiers))
            {
                for (int slot = 1; slot <= battle.player_kazu; slot++)
                {
                    if (awards[slot] <= 0 || players[slot]?.player_data?.player_base is not { level: >= 1 and <= 99 } fighter)
                        continue;
                    long total = 0, bonus = 0, adjusted = 0, adjustedBonus = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int amount = table[ToranEncounterPlan.TableIndex(levels[i], fighter.level)];
                        if (amount < 0) { total = 0; break; }
                        total += amount;
                        var tier = tiers[i];
                        bonus += (long)amount * (int)tier;
                        if (ToranDiscoveryBattles.RegionalRewards && tier != ToranEncounterPlan.Tier.Ordinary)
                            amount = ToranEncounterPlan.ProtectedContribution(amount,
                                table[tier == ToranEncounterPlan.Tier.Elite ? 14 : 13], fighter.level - levels[i], tier);
                        adjusted += amount;
                        adjustedBonus += (long)amount * (int)tier;
                    }
                    awards[slot] = ToranEncounterPlan.ProtectedAward(awards[slot], battle.player_kazu, total, bonus,
                        adjusted, adjustedBonus, capped ? ceilings[slot - 1] : int.MaxValue, 2);
                }
            }
        }
        if (rules.ExperienceMultiplier == 1) return;
        for (int slot = 1; slot <= battle.player_kazu; slot++)
            awards[slot] = campaign.CampaignRules.ScaleBattleExperience(awards[slot]);
    }

    private static bool TryCeilings(GSD1.BATTLE_WORK battle, int median, Span<int> ceilings)
    {
        Span<int> defeated = stackalloc int[6];
        if (!TryDefeatedLevels(battle, defeated, out int total)) return false;
        int highest = 0;
        foreach (int level in defeated[..total]) highest = Math.Max(highest, level);
        if (highest <= median) return false;

        // One ceiling for the whole fight. A swarm must not grant it six times.
        int count = battle.player_kazu;
        if (battle.p_battle_data is not { } players || players.Count <= count) return false;
        for (int i = 1; i <= count; i++)
        {
            if (players[i]?.player_data?.player_base is not { level: >= 1 and <= 99 } fighter) return false;
            ceilings[i - 1] = ToranEncounterPlan.Ceiling(highest, median, fighter.level)
                * (fighter.monsyo_data?.monsyo_id == 22 ? 2 : 1);
        }
        return true;
    }

    // Form one pool per victory, independent of party size. A fallen veteran
    // still sets the reference level. A reserve cannot improve their own share.
    internal static int SharedPool(int highest, ReadOnlySpan<int> defeated)
    {
        if (defeated.IsEmpty) return 0;
        int pool = 240;
        foreach (int level in defeated)
            pool += 198 + 12 * Math.Clamp(level - highest, -13, 4);
        return pool;
    }

    private static bool TryShare(GSD1.BATTLE_WORK battle, Span<int> shares)
    {
        shares.Clear();
        int count = battle.player_kazu;
        if (battle.flg_table is { Count: > 2 } flags && flags[2]) return true;
        if (battle.pm_data is not { } states || states.Count <= count ||
            battle.p_battle_data is not { } players || players.Count <= count) return false;
        int highest = 0;
        bool survivor = false;
        for (int i = 1; i <= count; i++)
        {
            if (states[i] is not { } actor || players[i]?.player_data?.player_base is not { level: >= 1 and <= 99 } fighter)
                return false;
            highest = Math.Max(highest, (int)fighter.level);
            if (actor.dead_flg != 0 || actor.hp == 0) continue;
            survivor = true;
            shares[i - 1] = fighter.monsyo_data?.monsyo_id == 22 ? 2 : 1; // Fortune
        }
        if (!survivor) return true;
        Span<int> defeated = stackalloc int[6];
        if (!TryDefeatedLevels(battle, defeated, out int total)) return false;
        int share = SharedPool(highest, defeated[..total]) / 6;
        for (int i = 0; i < count; i++) shares[i] *= share;
        return true;
    }

    private static bool TryDefeatedLevels(GSD1.BATTLE_WORK battle, Span<int> defeated, out int total,
        Span<ToranEncounterPlan.Tier> tiers = default)
    {
        total = 0;
        int count = battle.player_kazu;
        if (battle.monster_kazu is < 1 or > 6 || battle.monster_data_table is not { } monsters ||
            battle.b_chara is not { } actors || actors.Count <= count + battle.monster_kazu ||
            GSD1.BattleBase.monster_yattuke_flg is not { } credit || credit.Count < battle.monster_kazu)
            return false;
        // calc_exp uses zero-based kill credit and one-based actor IDs.
        for (int i = 0; i < battle.monster_kazu; i++)
        {
            if (!credit[i]) continue;
            if (actors[count + 1 + i] is not { } actor) return false;
            int id = actor.chara_id;
            if (id == 0) continue;
            if (id > monsters.Count || monsters[id - 1] is not { level: > 0 } enemy) return false;
            if (!tiers.IsEmpty) tiers[total] = ToranDiscoveryBattles.TierFor(id);
            defeated[total++] = enemy.level;
        }
        return true;
    }
}
