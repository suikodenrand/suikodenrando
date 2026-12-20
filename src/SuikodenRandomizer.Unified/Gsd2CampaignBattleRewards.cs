extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.OpenWorld;

namespace SuikodenRandomizer.Suikoden2Plugin;

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.calc_exp))]
internal static class Gsd2CampaignExperience
{
    [HarmonyPostfix, HarmonyPriority(Priority.First)]
    internal static void Postfix(GSD2.BATTLE_WORK __0, GSD2.BattleManager __instance)
    {
        if (Gsd2Runtime.Current is not { IsAdmitted: true } run ||
            __0?.exit_work?.exp is not { } awards) return;
        var rules = run.CampaignRules;
        if (rules.StoryProfiles && (rules.GraduatedExperience || rules.Variants(false) || rules.Variants(true)) &&
            __instance.exp_table is { Count: >= 30 } table && __0.player_kazu is >= 1 and <= 6 &&
            awards.Count >= __0.player_kazu && __0.c_varia_dat is { } party && party.Count >= __0.player_kazu &&
            __0.dead_monster is > 0 && __0.dead_monster_data is { } defeated && defeated.Count >= __0.dead_monster &&
            __0.monster_data is { } monsters && __0.exit_work.nokori_player_kazu is >= 1 and <= 6)
        {
            int median = rules.GraduatedExperience ? Gsd2StoryEncounters.ExperiencePartyLevel ?? 0 : 0;
            for (int slot = 0; slot < __0.player_kazu; slot++)
            {
                int award = awards[slot];
                if (award <= 0 || party[slot] is not { level: >= 1 and <= 99 } fighter) continue;
                long total = 0, bonus = 0, adjusted = 0, adjustedBonus = 0;
                int highest = 0;
                // S2 indexes its monster table directly. Only enemies credited by
                // the engine count, including repeats and reinforcements.
                for (int i = 0; i < __0.dead_monster; i++)
                {
                    if (defeated[i] is not { } dead || dead.chara_id >= monsters.Count ||
                        monsters[dead.chara_id] is not { level: > 0 } enemy) { total = 0; break; }
                    int amount = table[ToranEncounterPlan.TableIndex(enemy.level, fighter.level)];
                    if (amount < 0) { total = 0; break; }
                    highest = Math.Max(highest, (int)enemy.level);
                    total += amount;
                    var tier = Gsd2StoryEncounters.RewardTier(dead.chara_id, enemy);
                    bonus += (long)amount * (int)tier;
                    if (Gsd2StoryEncounters.RegionalRewards && tier != ToranEncounterPlan.Tier.Ordinary)
                        amount = ToranEncounterPlan.ProtectedContribution(amount,
                            table[tier == ToranEncounterPlan.Tier.Elite ? 14 : 13], fighter.level - enemy.level, tier);
                    adjusted += amount;
                    adjustedBonus += (long)amount * (int)tier;
                }
                if (total is <= 0 or > int.MaxValue) continue;
                int limit = ToranEncounterPlan.Ceiling(highest, median, fighter.level);
                int ceiling = int.MaxValue;
                if (limit != int.MaxValue)
                {
                    // calc_exp divides by survivors, floors at five, then doubles once
                    // per Fortune. Leave unrecognized third-party calculations alone.
                    int basis = Math.Max(5, (int)total / __0.exit_work.nokori_player_kazu);
                    int fortune = award / basis;
                    if (award % basis == 0 && fortune is 1 or 2 or 4 or 8)
                    {
                        ceiling = limit * fortune;
                        award = Math.Min(award, ceiling);
                    }
                }
                awards[slot] = ToranEncounterPlan.ProtectedAward(award, __0.exit_work.nokori_player_kazu,
                    total, bonus, adjusted, adjustedBonus, ceiling, 8);
            }
        }
        if (rules.ExperienceMultiplier == 1) return;
        for (int i = 0; i < awards.Count; i++) awards[i] = rules.ScaleBattleExperience(awards[i]);
    }
}

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.get_monster_okane))]
internal static class Gsd2CampaignVictoryRewards
{
    internal sealed record DropTable(GSD2.MONSTER_DATA Monster, Il2CppReferenceArray<GSD2.PARTY_ITEM> Items, Il2CppStructArray<byte> Rates);
    private static string? _seed;
    private static Gsd2DropPlan? _plan;

    // Fix's LootMultiplier also reads these tables. Give it the shuffled table first
    // and restore the original references after all native and managed reward readers.
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    internal static void Prefix(GSD2.BATTLE_WORK __0, out List<DropTable>? __state)
    {
        __state = null;
        if (Gsd2Runtime.Current is not { IsAdmitted: true } run || __0?.monster_data is not { } monsters) return;
        var rules = run.CampaignRules;
        bool variants = rules.Variants(false) || rules.Variants(true);
        if (!rules.ShuffleEnemyDrops && !rules.ShuffleDropRarity && !variants) return;
        try
        {
            if (_plan is null || _seed != run.CampaignSeed)
            {
                _plan = new Gsd2DropPlan(run.CampaignSeed);
                _seed = run.CampaignSeed;
            }
            var seen = new HashSet<IntPtr>();
            for (int i = 0; i < monsters.Count; i++)
            {
                var monster = monsters[i];
                if (monster?.item_data is not { } items || monster.item_prob is not { } rates ||
                    items.Count != rates.Count || !seen.Add(monster.Pointer)) continue;
                var tier = variants ? Gsd2StoryEncounters.RewardTier(i, monster) : ToranEncounterPlan.Tier.Ordinary;
                string key = Gsd2StoryEncounters.RewardKey(i, monster);
                var orb = tier != ToranEncounterPlan.Tier.Ordinary && Gsd2StoryEncounters.EmptyBossRewardAllowed &&
                    items.Count == 3 && rates[0] == 0 && rates[1] == 0 && rates[2] == 0 &&
                    items[0] is { item_no: 0, use_cnt: 0 } && items[1] is { item_no: 0, use_cnt: 0 } &&
                    items[2] is { item_no: 0, use_cnt: 0 }
                    ? Gsd2EncounterPlan.BossOrb(run.CampaignSeed, key, tier) : default;
                Il2CppReferenceArray<GSD2.PARTY_ITEM>? newItems = null;
                Il2CppStructArray<byte>? newRates = null;
                for (int j = 0; j < items.Count; j++)
                {
                    if (items[j] is not { } source) continue;
                    var result = _plan.Roll(key, j, source.item_no, source.use_cnt, rates[j], rules.ShuffleEnemyDrops, rules.ShuffleDropRarity);
                    if (j == 0 && orb.Item != 0) result = orb;
                    else if (result.Item != 0) result.Rate = ToranEncounterPlan.VariantRate(result.Rate, tier);
                    if (result.Item != source.item_no || result.Usage != source.use_cnt)
                    {
                        newItems ??= new Il2CppReferenceArray<GSD2.PARTY_ITEM>(items.ToArray());
                        newItems[j] = new GSD2.PARTY_ITEM { item_no = result.Item, use_cnt = result.Usage };
                    }
                    if (result.Rate != rates[j])
                    {
                        newRates ??= new Il2CppStructArray<byte>(rates.ToArray());
                        newRates[j] = result.Rate;
                    }
                }
                if (newItems is null && newRates is null) continue;
                (__state ??= new()).Add(new(monster, items, rates));
                if (newItems is not null) monster.item_data = newItems;
                if (newRates is not null) monster.item_prob = newRates;
            }
        }
        catch (Exception error)
        {
            Finalizer(__state);
            __state = null;
            run.Trace("Using original battle drops: " + error.Message);
        }
    }

    [HarmonyPostfix]
    internal static void Postfix(GSD2.BATTLE_WORK __0)
    {
        if (Gsd2Runtime.Current is not { IsAdmitted: true } run || run.CampaignRules.PotchMultiplier == 1 ||
            __0?.exit_work is not { monster_okane: > 0 } reward) return;
        reward.monster_okane = (int)Math.Min(int.MaxValue, (long)reward.monster_okane * run.CampaignRules.PotchMultiplier);
    }

    [HarmonyFinalizer]
    internal static void Finalizer(List<DropTable>? __state)
    {
        if (__state is null) return;
        foreach (var state in __state)
        {
            state.Monster.item_data = state.Items;
            state.Monster.item_prob = state.Rates;
        }
    }
}
