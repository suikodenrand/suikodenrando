extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.OpenWorld;

namespace SuikodenRandomizer.Suikoden2Plugin;

[HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.calc_exp))]
internal static class Gsd2CampaignExperience
{
    [HarmonyPostfix]
    internal static void Postfix(GSD2.BATTLE_WORK __0)
    {
        if (Gsd2Runtime.Current is not { IsAdmitted: true } run || run.CampaignRules.ExperienceMultiplier == 1 ||
            __0?.exit_work?.exp is not { } awards) return;
        for (int i = 0; i < awards.Count; i++) awards[i] = run.CampaignRules.ScaleBattleExperience(awards[i]);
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
        if (!rules.ShuffleEnemyDrops && !rules.ShuffleDropRarity) return;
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
                Il2CppReferenceArray<GSD2.PARTY_ITEM>? newItems = null;
                Il2CppStructArray<byte>? newRates = null;
                for (int j = 0; j < items.Count; j++)
                {
                    if (items[j] is not { } source) continue;
                    var result = _plan.Roll(monster.id, j, source.item_no, source.use_cnt, rates[j], rules.ShuffleEnemyDrops, rules.ShuffleDropRarity);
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
