using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;
using Difficulty = SuikodenRandomizer.Core.Discovery.SevenSealsDifficulty;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

internal static partial class Program
{
    private static VIL_BATTLE_SO FirstBank(Bank bank)
    {
        var definitions = bank.Actors.Select(index =>
        {
            var source = Monsters[index];
            var actor = Actor(source.Id, (byte)source.Level, source.Stats[0], 80);
            actor.noryoku = new(source.Stats[1..]);
            actor.item = new(source.Drops);
            return actor;
        }).ToArray();
        var parties = bank.Rows.Select(index =>
        {
            var form = Groups[index];
            var party = Party(form.Id, form.Regular ? 100 : 0, form.Codes);
            if (!form.Ordinary) party.data.function_index[0] = 1;
            return party;
        }).ToArray();
        return new() { id = bank.Id, monster_data = definitions, monster_party = parties };
    }

    private static void CheckFirstShuffleBalance()
    {
        var directory = Directory.CreateTempSubdirectory("s1-power-");
        try
        {
            const string seed = "179", tigerwolf = "va8_map_00_battle_00", field = "a_data_battle_00";
            foreach (Difficulty profile in new[] { Difficulty.Original, Difficulty.Hard, Difficulty.Expert })
            {
                var rules = Profile(profile, CampaignExtras.MixedFormations | CampaignExtras.WiderStats |
                    CampaignExtras.EnemyVariants | CampaignExtras.VariantAbilities, features: OpenWorldFeatures.Enemies);
                string identity = "existing-" + profile;
                rules.Store(directory.FullName, identity, "original", seed);
                var path = StoryRandomizerRules.BindingPath(directory.FullName, identity);
                var bytes = File.ReadAllBytes(path);
                var saved = StoryRandomizerRules.Load(directory.FullName, identity, "original", seed).Options;
                bool hard = profile == Difficulty.Hard, expert = profile == Difficulty.Expert;
                Replay(saved, tigerwolf, 1, "Killer Ivy", 9, expert ? 74 : hard ? 69 : 53, expert ? 39 : hard ? 36 : 31);
                Replay(saved, tigerwolf, 2, "Siren", 7, expert ? 69 : hard ? 68 : 57, expert ? 45 : hard ? 41 : 35, Tier.Elite);
                Replay(saved, tigerwolf, 4, "Siren", 9, expert ? 87 : hard ? 85 : 73, expert ? 58 : hard ? 53 : 45);
                int str = expert ? 43 : hard ? 40 : 31, mag = expert ? 12 : hard ? 11 : 9;
                Replay(Profile(profile).Options, field, 0, "Furball", 5, str, mag);
                Replay(saved, field, 0, "Furball", 5, str, mag, failedLoad: true);
                Replay(Profile(profile, permanent: true).Options, field, 0, "Furball", 5, 31, 9);
                Replay(Profile(profile).Options, field, 0, "Furball", 5, 31, 9, fixedRoster: true);
                Check(File.ReadAllBytes(path).SequenceEqual(bytes), "S1 difficulty rewrote a stored binding.");
            }
            CheckFirstBonuses();
            Console.WriteLine("PASS S1 Shuffle. Existing rules, both difficulty bonuses, local and visiting species, rank order, retries, missing donor and roster controls.");
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            AvatarRuntime.Current = null;
            directory.Delete(true);
        }

        static void Replay(OpenWorldOptions rules, string bank, int row, string name, int level, int str, int mag,
            Tier tier = Tier.Ordinary, bool failedLoad = false, bool fixedRoster = false)
        {
            const string seed = "179";
            var game = OldSrcBase.game_work = new() { war_no = row };
            ToranCampaign.Current = null;
            AvatarRuntime.Current = new() { CampaignRules = rules, CampaignSeed = seed, IsFixedRoster = fixedRoster };
            var original = game.battle_data.battle_ground = FirstBank(Banks.Single(b => b.Id == bank));
            for (int retry = 0; retry < 2; retry++)
            {
                var bankData = original;
                AsyncOperationHandle<VIL_BATTLE_SO>? lease = null;
                if (rules.ShuffleEnemies)
                {
                    Check(!ToranDiscoveryBattles.Ready(), "Expected a visiting formation.");
                    lease = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                    if (!failedLoad)
                        lease.Result = bankData = FirstBank(Banks.Single(b => "gsd1-classic-battle-" + b.Id == Addressables.LastKey));
                    lease.IsDone = true;
                    lease.Status = failedLoad ? AsyncOperationStatus.Failed : AsyncOperationStatus.Succeeded;
                }
                Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.Ready(), "S1 power preparation failed.");
                var active = game.battle_data.battle_ground;
                int code = active.monster_party[row].monster_code.ToArray().First(c => c > 0 &&
                    Monsters.Any(m => m.Id == active.monster_data[c - 1].id && m.Name == name));
                var actor = active.monster_data[code - 1];
                var source = bankData.monster_data[code - 1];
                var native = Monsters.Single(m => m.Id == source.id);
                Check(actor.id == native.Id && actor.level == level && actor.noryoku[0] == str && actor.noryoku[4] == mag &&
                    ToranDiscoveryBattles.TierFor(code) == tier && actor.mochi_kin == ToranEncounterPlan.FirstVariantPotch(80, tier),
                    $"{rules.Difficulty} {name} L{level} STR {actor.noryoku[0]} MAG {actor.noryoku[4]} rank {ToranDiscoveryBattles.TierFor(code)}");
                var rolled = bankData == original
                    ? ToranEncounterPlan.CampaignStrength(rules, seed, native.Id, level, native.Stats, 0, rules.EnemyDifficulty, null, false, 0).Stats
                    : ToranEncounterPlan.SpeciesStats(rules, seed, native.Id, native.Level, level, native.Stats[0], native.Stats[1..], false, false, null);
                int factor = fixedRoster || rules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke ? 100 :
                    rules.Difficulty == Difficulty.Expert ? 120 : rules.Difficulty == Difficulty.Hard ? 110 : 100;
                foreach (int i in new[] { 0, 2, 3, 4, 6 })
                {
                    var raised = (ushort)((rolled[i] * factor + 50) / 100);
                    Check((i == 0 ? actor.hp : actor.noryoku[i - 1]) == ToranEncounterPlan.VariantStat(raised, tier, i == 0, i == 0 ? 30000 : 999),
                        "S1 HP or non-attack stat skipped, doubled or applied after rank.");
                }
                ToranDiscoveryBattles.Release();
                Check(game.battle_data.battle_ground == original && (lease is null || lease.Released) &&
                    source.hp == native.Stats[0] && source.noryoku.ToArray().SequenceEqual(native.Stats[1..]), "S1 donor mutated or retained.");
            }
        }
    }

    private static void CheckFirstBonuses()
    {
        var hard = Profile(Difficulty.Hard).Options;
        var expert = Profile(Difficulty.Expert).Options;
        var max = new ToranEncounterPlan.EnemyBoost(40, 35, 20);
        Check(max.FirstStat(0, 1, 3) == 0 && max.FirstStat(0, 5, 3) == 0 && max.FirstStat(0, 3, 3) == 0 &&
            max.FirstStat(29, 1, 3) == 33 && max.FirstStat(95, 1, 9) == 95 && max.FirstStat(999, 5, 99) == 999 &&
            max.FirstStat(29999, 0, 90) == 30000 && max.FirstStat(999, 4, 90) == 999, "S1 early ceiling, zeros or upper limits.");
        const string actor = "g_data_battle_00_monster_data_02";
        Check(ToranEncounterPlan.EnemyBonuses(expert, "179", actor, true, false) == default &&
            ToranEncounterPlan.EnemyBonuses(Profile(Difficulty.Custom).Options, "179", actor, false, false) == default &&
            ToranEncounterPlan.EnemyBonuses(Profile(Difficulty.Original).Options, "179", actor, false, false) == default &&
            ToranEncounterPlan.EnemyBonuses(Profile(Difficulty.Expert, permanent: true).Options, "179", actor, false, false) == default,
            "Excluded S1 encounter received regular bonuses.");
        for (int seed = 0; seed < 100; seed++)
        {
            string key = "balance-" + seed;
            var h = ToranEncounterPlan.EnemyBonuses(hard, key, actor, false, false);
            var e = ToranEncounterPlan.EnemyBonuses(expert, key, actor, false, false);
            Check(h.Physical is >= 20 and <= 30 && h.Magic is >= 15 and <= 25 && h.Other == 10 &&
                e.Physical == h.Physical + 10 && e.Magic == h.Magic + 10 && e.Other == 20, "S1 attack bonus ranges.");
            for (int level = 1; level <= 99; level++)
            {
                ushort str = (ushort)(9 * level + 4);
                ushort mag = (ushort)(5 * level + 1);
                Check(h.FirstStat(str, 1, level) >= str && e.FirstStat(str, 1, level) >= h.FirstStat(str, 1, level) &&
                    e.FirstStat(mag, 5, level) >= h.FirstStat(mag, 5, level) && h.FirstStat(mag, 5, level) >= mag &&
                    (level >= 20 || e.FirstStat(str, 1, level) <= 9 * level + 6 + 6 * Math.Max(0, level - 10)),
                    "S1 Expert fell below Hard or exceeded the early limit.");
            }
        }
    }
}
