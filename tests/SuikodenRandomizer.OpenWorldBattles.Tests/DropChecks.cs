using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

internal static class DropChecks
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    // Enumerate the full roll space. S1 selects a slot first, S2 compares
    // a single ordinary draw to three cumulative byte thresholds. This
    // excludes forced drops, special result branches and Fix multipliers.
    private static void CheckVariantOdds()
    {
        foreach (bool second in new[] { false, true })
            foreach (bool drops in new[] { false, true })
                foreach (bool rarity in new[] { false, true })
                {
                    long[] hits = new long[3];
                    int eligible = 0;
                    int width = second ? 254 : 300;
                    for (int n = 0; n < 256; n++)
                    {
                        string seed = "drops-" + n;
                        var one = new OpenWorldDropPlan(seed);
                        var two = new Gsd2DropPlan(seed);
                        byte[] first = [2, 15, 25, 5, 72, 2];
                        one.Apply("source", first, drops, rarity);
                        byte[] rates = [first[1], first[3], first[5]];
                        if (second)
                        {
                            var forced = two.Roll("source", 0, 97, 0x20, 255, drops, rarity);
                            Check(forced == (97, 0x20, 255), "S2 guaranteed reward was randomized.");
                            rates = [two.Roll("source", 0, 2, 2, 15, drops, rarity).Rate,
                                two.Roll("source", 1, 3, 0x10, 5, drops, rarity).Rate,
                                two.Roll("source", 2, 8, 0x20, 2, drops, rarity).Rate];
                        }
                        eligible += rates.Count(x => x is > 0 and <= 5);
                        foreach (var tier in Enum.GetValues<ToranEncounterPlan.Tier>())
                        {
                            byte[] adjusted = rates.Select(x => ToranEncounterPlan.VariantRate(x, tier)).ToArray();
                            Check(!second || adjusted.Sum(x => (int)x) <= byte.MaxValue, "Cumulative S2 drop thresholds overflowed.");
                            int[] won = new int[3];
                            for (int roll = 0; roll < width; roll++)
                            {
                                if (second)
                                {
                                    int threshold = 0;
                                    for (int slot = 0; slot < 3; slot++)
                                    {
                                        threshold += adjusted[slot];
                                        if (roll < threshold) { won[slot]++; break; }
                                    }
                                }
                                else if (roll / 3 < adjusted[roll % 3]) won[roll % 3]++;
                            }
                            for (int i = 0; i < 3; i++)
                            {
                                Check(won[i] == adjusted[i], "Another slot absorbed a variant drop.");
                                if (rates[i] is > 0 and <= 5) hits[(int)tier] += won[i];
                                else Check(won[i] == rates[i], "A common item changed rate.");
                            }
                        }
                    }
                    Check(eligible > 0 && hits[0] < hits[1] && hits[1] < hits[2], "Rare drops did not improve by tier.");
                    Console.WriteLine($"Drop grid S{(second ? 2 : 1)} items={drops} rarity={rarity} rare slots={eligible} " +
                        $"ordinary/veteran/elite hits={string.Join("/", hits)} per {256 * width} modeled draws per tier.");
                }
    }

    private static void CheckBossBonuses()
    {
        const string boss = "va4_map_03_battle_01_monster_data_00";
        var first = new HashSet<byte>();
        var second = new HashSet<byte>();
        for (int n = 0; n < 256; n++)
        {
            string seed = $"bonus-{n}";
            byte[] Normal() => [25, 15, 0, 0, 0, 0];
            byte[] normal = Normal(), veteran = Normal(), elite = Normal();
            ToranEncounterPlan.FirstVariantDrops(seed, boss, normal, Tier.Ordinary, true);
            ToranEncounterPlan.FirstVariantDrops(seed, boss, veteran, Tier.Veteran, true);
            ToranEncounterPlan.FirstVariantDrops(seed, boss, elite, Tier.Elite, true);
            Check(normal.SequenceEqual(Normal()) && veteran[2] is 66 or 135 or 153 or 164 &&
                veteran.SequenceEqual(new byte[] { 25, 15, veteran[2], 6, 0, 0 }) &&
                elite.SequenceEqual(new byte[] { 25, 15, veteran[2], 12, 0, 0 }),
                "S1 bonus replaced an occupied slot or changed identity by tier.");
            first.Add(veteran[2]);
            foreach (var (id, canAdd) in new[] { (boss, false), ("ordinary", true) })
            {
                byte[] protectedRow = Normal();
                ToranEncounterPlan.FirstVariantDrops(seed, id, protectedRow, Tier.Elite, canAdd);
                Check(protectedRow.SequenceEqual(Normal()), "S1 bonus leaked to an ineligible battle.");
            }
            byte[] rare = [25, 5, 0, 0, 0, 0], forced = [25, 100, 0, 0, 0, 0];
            ToranEncounterPlan.FirstVariantDrops(seed, boss, rare, Tier.Elite, true);
            ToranEncounterPlan.FirstVariantDrops(seed, boss, forced, Tier.Elite, true);
            Check(rare.SequenceEqual(new byte[] { 25, 10, 0, 0, 0, 0 }) && forced.SequenceEqual(new byte[] { 25, 100, 0, 0, 0, 0 }),
                "S1 bonus doubled a rare slot or modified a protected table.");
            var orb = Gsd2EncounterPlan.BossOrb(seed, "boss_gol_00", Tier.Veteran);
            Check(orb.Item is 2 or 4 or 6 or 8 or 10 && orb.Usage == 0x20 && orb.Rate == 5 &&
                Gsd2EncounterPlan.BossOrb(seed, "boss_gol_00", Tier.Elite) == (orb.Item, 0x20, 10) &&
                Gsd2EncounterPlan.BossOrb(seed, "boss_gol_00", Tier.Ordinary) == default &&
                Gsd2EncounterPlan.BossOrb(seed, "boss_rat_00", Tier.Elite) == default &&
                Gsd2EncounterPlan.BossOrb(seed, "boss_ryo_00", Tier.Elite) == default,
                "S2 eligibility, orb category or tier chance drifted.");
            second.Add(orb.Item);
        }
        Check(first.Count == 4 && second.Count == 5, "A bonus orb was unreachable.");
    }

    internal static void Run(AvatarRuntime run)
    {
        CheckVariantOdds();
        CheckBossBonuses();
        byte[] original = { 25, 10, 72, 15, 0, 0 };
        var plan = new OpenWorldDropPlan(run.CampaignSeed);
        byte[] forced = [25, 100, 72, 255, 0, 0];
        plan.Apply("forced-reward", forced, true, true);
        Check(forced.SequenceEqual(new byte[] { 25, 100, 72, 255, 0, 0 }), "Forced S1 rewards entered the drop pool.");
        byte[] Roll(bool items, bool rarity)
        {
            var copy = (byte[])original.Clone();
            plan.Apply("golden-hydra", copy, items, rarity);
            return copy;
        }
        var identities = Roll(true, false);
        var rates = Roll(false, true);
        var both = Roll(true, true);
        Check(identities[0] != 25 && identities[2] != 72 && identities[0] != identities[2] &&
            identities[1] == 10 && identities[3] == 15 && identities[4] == 0 &&
            rates[0] == 25 && rates[2] == 72 && rates[5] == 0 && rates[1] > 0 && rates[3] > 0 &&
            both.SequenceEqual(Roll(true, true)) && both.SequenceEqual(new byte[] { identities[0], rates[1], identities[2], rates[3], 0, 0 }),
            "Item and rarity switches interfered with each other, broke repeatability or filled an empty slot.");
        var outputs = new HashSet<byte>();
        var tiers = new HashSet<byte>();
        for (int seed = 0; seed < 256; seed++)
        {
            byte[] data = (byte[])original.Clone();
            new OpenWorldDropPlan(seed.ToString()).Apply("test", data, true, true);
            outputs.Add(data[0]);
            tiers.Add(data[1]);
        }
        Check(outputs.Count > 50 && tiers.Count > 8, "Distinct seeds failed to vary drops and rarity.");

        var owner = OldSrcBase.game_work.battle_data;
        OldSrcBase.game_work.war_no = 0;
        var actor = new MONSTER_DATA_SO { id = "golden-hydra", item = new(original), hp = 600, mochi_kin = 800 };
        var boss = new MONSTER_PARTY_DATA_SO
        {
            id = "boss",
            monster_kazu = 1,
            party_flg = unchecked((int)0xc0000000),
            monster_code = new byte[] { 1, 0, 0, 0, 0, 0 }
        };
        var ground = owner.battle_ground = new() { id = "boss", monster_data = new[] { actor }, monster_party = new[] { boss } };
        run.CampaignRules = new(OpenWorldFeatures.EnemyDrops | OpenWorldFeatures.DropRarity);
        Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[0].item.ToArray().SequenceEqual(both) &&
            actor.item.ToArray().SequenceEqual(original) && owner.battle_ground.monster_data[0].hp == 600 &&
            owner.battle_ground.monster_party[0] == boss, "A drop-only option missed a boss or mutated shared encounter resources.");
        ToranDiscoveryBattles.Release();
        Check(owner.battle_ground == ground && actor.item.ToArray().SequenceEqual(original), "Drop changes escaped battle teardown.");

        for (int multiplier = 1; multiplier <= 4; multiplier++)
        {
            run.CampaignRules = new(OpenWorldFeatures.None, potchMultiplier: multiplier);
            foreach (int award in new[] { 0, 401, 20_000, 160_000, int.MaxValue })
            {
                BattleBase.exit_work = new() { monster_okane = award };
                S1CampaignPotch.Postfix();
                Check(BattleBase.exit_work.monster_okane == Math.Min((long)award * multiplier, int.MaxValue),
                    "Native victory Potch was lost, overflowed or used an incorrect multiplier.");
            }
        }
        BattleBase.exit_work = null;
        S1CampaignPotch.Postfix();
        AvatarRuntime.Current = null;
        BattleBase.exit_work = new() { monster_okane = 18 };
        S1CampaignPotch.Postfix();
        Check(BattleBase.exit_work.monster_okane == 18, "An unbound campaign's battle rewards changed.");
        AvatarRuntime.Current = run;
    }
}
