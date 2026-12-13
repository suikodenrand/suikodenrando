using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;

internal static class DropChecks
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    internal static void Run(AvatarRuntime run)
    {
        byte[] original = { 25, 10, 72, 15, 0, 0 };
        var plan = new OpenWorldDropPlan(run.CampaignSeed);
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
