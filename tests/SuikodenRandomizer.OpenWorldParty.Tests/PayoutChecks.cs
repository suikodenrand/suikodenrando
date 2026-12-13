using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

internal static class PayoutChecks
{
    internal static void Run()
    {
        var sites = OpenWorldPayoutChest.All;
        if (sites.Count != 8 || sites.Select(s => (s.FlagIndex, s.FlagMask)).Distinct().Count() != 8 ||
            sites.Any(s => s.IsExperience(null) || s.Reward(null) != s.OriginalAmount ||
                S1TreasureCatalog.TryGetChest(s.FlagIndex, s.FlagMask, out _)))
            throw new InvalidOperationException("Stock payout flags or amounts changed.");
        var pairs = new HashSet<string>();
        var experience = new List<int>();
        var money = new List<int>();
        string jackpot = "";
        for (int n = 0; n < 512; n++)
        {
            string seed = "roll-" + n;
            var xp = sites.Where(c => c.IsExperience(seed)).ToArray();
            if (xp.Length != 2) throw new InvalidOperationException("Expected two XP chests.");
            pairs.Add(string.Join(",", xp.Select(s => $"{s.FlagIndex}/{s.FlagMask}")));
            foreach (var site in sites)
            {
                int payout = site.Reward(seed);
                if (payout != site.Reward(seed) || payout < 1 || payout > (site.IsExperience(seed) ? 5000 : 99999))
                    throw new InvalidOperationException("Unstable or out-of-range payout.");
                (site.IsExperience(seed) ? experience : money).Add(payout);
                if (site == sites[0] && site.IsExperience(seed) && payout >= 3000) jackpot = seed;
            }
        }
        if (pairs.Count != 28 || experience.Min() > 5 || experience.Max() < 4500 ||
            money.Min() > 5 || money.Max() < 90000 || jackpot == "")
            throw new InvalidOperationException("A payout site, low prize or jackpot is unreachable.");

        var oldGame = OldSrcBase.game_work;
        var oldRun = ToranCampaign.Current;
        try { VerifyGrant(sites[0], jackpot); }
        finally
        {
            OldSrcBase.game_work = oldGame;
            ToranCampaign.Current = oldRun;
            BattleBase.FailGrowthFor = -1;
        }
        Console.WriteLine("Verified 512 seeds, all 28 XP pairs, duplicate claims, failed growth, retries and level caps.");
    }

    private static void VerifyGrant(OpenWorldPayoutChest site, string seed)
    {
        var run = ToranCampaign.Current = new();
        var game = OldSrcBase.game_work = new();
        var party = game.party_data;
        party.chara_code = [8, 1, 2, 3, 4, 6];
        party.narabi = [0, 3, 1, 2, 4, -1];
        party.player_kazu = 5;
        game.player_base[2].hp = 0;
        game.player_base[3].level = 98;
        game.player_base[4].level = 99;
        byte bank = site.FlagIndex, mask = site.FlagMask;
        game.tmpEventFlagS[bank] = 1;
        var driver = new Event_c
        {
            eventWK = new() { flag1 = 32, eventPut = [8, bank, mask, 6, 0, 6, 6, 6, 6] },
            eventComTMP = new(ToranPayoutScript.Experience)
        };
        bool Open()
        {
            driver.eventComTMPindex = 3;
            return ToranDiscoveryExperienceChest.Prefix(driver);
        }
        string[] Snapshot() => game.player_base.Select(AvatarNativeData.Fingerprint).ToArray();
        var before = Snapshot();
        run.Runtime.TreasureProfile = TreasureShuffleProfile.Create(seed);
        if (!Open()) throw new InvalidOperationException("Intercepted a disabled payout.");
        run.Runtime.TreasureActive = true;
        driver.eventComTMP[6] = 1;
        if (!Open()) throw new InvalidOperationException("Intercepted a foreign script.");
        driver.eventComTMP[6] = 0;
        BattleBase.FailGrowthFor = 1;
        if (Open() || !Snapshot().SequenceEqual(before) || game.tmpEventFlagS[bank] != 1)
            throw new InvalidOperationException("Failed XP grant changed a member or spent the chest.");
        BattleBase.FailGrowthFor = -1;
        int amount = site.Reward(seed);
        if (Open() || driver.eventComTMPindex != 7 || game.tmpEventFlagS[bank] != (1 | mask) ||
            !run.Notices.Last().Contains($"{amount:N0} XP"))
            throw new InvalidOperationException("Missing XP receipt or incorrect collection bit.");
        var after = Snapshot();
        foreach (int role in new[] { 8, 1, 3 })
        {
            var fighter = game.player_base[role];
            int growth = role == 3 ? 1 : (610 + amount) / 1000;
            if (fighter.level != (role == 3 ? 99 : 4 + growth) || fighter.exp != (role == 3 ? 0 : (610 + amount) % 1000) ||
                fighter.hp != 31 + 4 * growth || fighter.magic_point[1] != 2)
                throw new InvalidOperationException("Wrong fighter, growth count or spell charge change.");
        }
        if (new[] { 2, 4, 6 }.Any(id => before[id] != after[id]) || Open() || !Snapshot().SequenceEqual(after))
            throw new InvalidOperationException("Awarded XP twice or to a fallen, capped or inactive fighter.");
        game.tmpEventFlagS = new(game.tmpEventFlagS.ToArray());
        var reload = ToranCampaign.Current = new();
        reload.Runtime.TreasureActive = true;
        reload.Runtime.TreasureProfile = TreasureShuffleProfile.Create(seed);
        if (Open() || !Snapshot().SequenceEqual(after) || reload.Notices.Count != 0)
            throw new InvalidOperationException("Restoring the same flag admitted a second XP grant.");
    }
}
