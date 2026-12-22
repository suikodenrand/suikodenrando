using System;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed class Gsd2Runtime
    {
        public static Gsd2Runtime? Current;
        public bool IsAdmitted;
        public long ExecutionEpoch { get; set; }
        public int MapDisplayId(int role) => role == 21 ? 53 : role;
        public int Warnings { get; private set; }
        public (string Mode, int Game) Profile = ("Shuffle", 2);
        public bool ShuffleStoryChests;
        public string CampaignSeed = "nanami";
        public OpenWorldOptions CampaignRules = new(OpenWorldFeatures.None, experienceMultiplier: 1);
        public void Trace(string message)
        {
            if (message.StartsWith("S2 combat log stopped", StringComparison.Ordinal)) Warnings++;
        }
    }
}

internal static class Gsd2RewardChecks
{
    internal static void Run()
    {
        var run = Gsd2Runtime.Current = new Gsd2Runtime();
        var originals = new[] { new PARTY_ITEM { item_no = 2, use_cnt = 2 }, new PARTY_ITEM { item_no = 14, use_cnt = 4 }, new PARTY_ITEM() };
        var monster = new MONSTER_DATA { id = "va09_00_02", item_data = originals, item_prob = new(new byte[] { 15, 255, 0 }) };
        var oldItems = monster.item_data;
        var oldRates = monster.item_prob;
        var work = new BATTLE_WORK { exit_work = new() { exp = new[] { 0, 50, int.MaxValue }, monster_okane = 70 }, monster_data = new[] { monster, monster } };
        foreach (bool admitted in new[] { false, true })
        {
            run.IsAdmitted = admitted;
            run.CampaignRules = new(OpenWorldFeatures.EnemyDrops | OpenWorldFeatures.DropRarity, experienceMultiplier: 3, potchMultiplier: 2);
            Gsd2CampaignVictoryRewards.Prefix(work, out var scope);
            if (admitted && (scope?.Count != 1 || monster.item_data[0] == originals[0] ||
                (monster.item_data[0].item_no, monster.item_data[0].use_cnt) == (originals[0].item_no, originals[0].use_cnt))) throw new Exception("Missing S2 item shuffle.");
            if (!admitted && (scope is not null || monster.item_data != oldItems || monster.item_prob != oldRates)) throw new Exception("Unbound S2 battle was changed.");
            if (monster.item_prob[1] != 255 || monster.item_data[1] != originals[1] || monster.item_data[2] != originals[2]) throw new Exception("Guaranteed or empty S2 reward changed.");
            Gsd2CampaignExperience.Postfix(work, new BattleManager());
            Gsd2CampaignVictoryRewards.Postfix(work);
            Gsd2CampaignVictoryRewards.Finalizer(scope);
            if (monster.item_data != oldItems || monster.item_prob != oldRates || work.exit_work.exp![1] != (admitted ? 150 : 50) ||
                work.exit_work.exp[2] != int.MaxValue || work.exit_work.monster_okane != (admitted ? 140 : 70)) throw new Exception("S2 XP, Potch or native table restoration failed.");
        }
        Gsd2Runtime.Current = null;
    }
}
