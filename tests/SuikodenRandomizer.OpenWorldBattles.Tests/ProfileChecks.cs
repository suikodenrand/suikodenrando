using System;
using System.Globalization;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static partial class Program
{
    private static void CheckProfiles()
    {
        static OpenWorldOptions Rules(SevenSealsDifficulty profile, bool current = true) =>
            new(OpenWorldOptions.DefaultFeatures, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses,
                sevenSealsV9: true, sevenSealsV10: current, difficulty: profile);
        var original = Rules(SevenSealsDifficulty.Original);
        var hard = Rules(SevenSealsDifficulty.Hard);
        var expert = Rules(SevenSealsDifficulty.Expert);
        var custom = Rules(SevenSealsDifficulty.Custom);
        var v9 = Rules(SevenSealsDifficulty.Custom, false);
        Check(!ToranEncounterPlan.VaryStats(original, true, "a_data_battle_00") &&
            !ToranEncounterPlan.VaryStats(original, false, "vac_map_28_battle_01") &&
            !ToranEncounterPlan.VaryStats(expert, false, "ve1_map_00_battle_01"),
            "Original varied a local slot or Expert changed a scripted loss.");

        static bool Same(ToranEncounterPlan.Strength a, ToranEncounterPlan.Strength b) =>
            a.Level == b.Level && a.Stats.SequenceEqual(b.Stats);
        foreach (var (bank, lv, boss, training) in new[]
        {
            ("a_data_battle_00", 5, false, true), ("vb6_map_01_battle_00", 20, false, false),
            ("vad_map_00_battle_00", 56, false, false), ("vac_map_28_battle_01", 60, true, false),
            ("vzv_map_00_battle_00", 75, true, false)
        })
        {
            ushort[] stats = [1000, 345, 100, 0, 100, 211, 100];
            for (int n = 0; n < 128; n++)
            {
                string seed = n.ToString(CultureInfo.InvariantCulture);
                ToranEncounterPlan.Strength Roll(OpenWorldOptions rules, int party) =>
                    ToranEncounterPlan.CampaignStrength(rules, seed, bank + "_monster_data_00", lv, stats,
                        0, boss ? rules.BossDifficulty : rules.EnemyDifficulty, party, training, 0);
                var basis = Roll(original, 1);
                Check(basis.Level == lv && basis.Stats.SequenceEqual(stats) && Same(Roll(v9, 18), Roll(custom, 18)),
                    "Native level or Custom's v9 slider behavior changed.");
                foreach (var profile in new[] { hard, expert })
                {
                    var result = Roll(profile, 1);
                    int low = profile == hard ? boss ? 108 : 105 : boss ? 120 : 115;
                    Check(result.Level == lv && Same(result, Roll(profile, 99)) && result.Stats[1] == 345 &&
                        result.Stats[3] == 0 && result.Stats[5] == 211 && result.Stats[0] >= low * 10 &&
                        result.Stats[0] <= (low + 10) * 10 && new[] { 2, 4, 6 }.All(i =>
                            result.Stats[i] >= low && result.Stats[i] <= low + 10),
                        "Profile altered attacks, XP level, seed stability or stat limits for " + bank);
                }
            }
        }

        // Reference HP from the original-level + v9 guardian comparison, seed 0, forward route.
        (int party, int native, ushort[] stats, int level, int hp, int hardHp, int expertHp)[] stops =
        [
            (11, 12, [300, 40, 21, 2, 17, 25, 20], 13, 863, 967, 1070),
            (19, 40, [6000, 250, 60, 35, 40, 150, 65], 20, 2356, 2639, 2921),
            (27, 30, [3700, 175, 50, 35, 65, 130, 40], 29, 4283, 4668, 5182),
            (36, 65, [15000, 470, 80, 40, 80, 350, 100], 40, 7910, 8543, 9492),
            (45, 58, [6000, 480, 125, 110, 160, 390, 120], 49, 9261, 10094, 11206),
            (50, 60, [8000, 500, 80, 120, 130, 410, 90], 52, 12808, 14729, 16266),
            (53, 35, [3900, 260, 60, 25, 80, 120, 55], 56, 15935, 18007, 19919)
        ];
        for (int held = 0; held < stops.Length; held++)
        {
            var t = stops[held];
            int stars = held + 1;
            string id = ToranEncounterPlan.BossActorId(ToranEncounterPlan.Guardian("0", stars, true).Bank);
            ToranEncounterPlan.Strength Guardian(OpenWorldOptions rules) =>
                ToranEncounterPlan.CampaignStrength(rules, "0", id, t.native, t.stats, stars,
                    rules.BossDifficulty, t.party, false, held);
            Check(Same(Guardian(v9), Guardian(original)), "Original lost the v9 guardian baseline.");
            foreach (var (rules, expected) in new[] { (original, t.hp), (hard, t.hardHp), (expert, t.expertHp) })
            {
                var actual = Guardian(rules);
                Check(actual.Level == t.level && actual.Stats[0] == expected && actual.Stats[1] == t.stats[1] &&
                    actual.Stats[5] == t.stats[5], "Guardian diverged from the matched trial at seal " + stars);
            }
        }
        Console.WriteLine("v10 profiles passed native levels, trait bands, Custom v9 rolls and all 21 guardian references.");
        CheckEndgameLevels();
        CheckEndgameHp();
    }

    private static void CheckEndgameHp()
    {
        const string boss = "vac_map_28_battle_01_monster_data_00";
        const string field = "a_data_battle_00_monster_data_01";
        ushort[] sample = [30000, 500, 80, 120, 130, 410, 90];
        foreach (var profile in Enum.GetValues<SevenSealsDifficulty>())
        {
            OpenWorldOptions Rules(bool latest) => new(OpenWorldOptions.DefaultFeatures, OpenWorldRecruitmentMode.Roster,
                1, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses,
                sevenSealsV11: true, difficulty: profile, sevenSealsV12: latest);
            var old = Rules(false);
            var current = Rules(true);
            int ceiling = profile switch { SevenSealsDifficulty.Hard => 35400, SevenSealsDifficulty.Expert => 39000, _ => 30000 };
            int highest = 0;
            for (int i = 0; i < 256; i++)
            {
                string seed = i.ToString(CultureInfo.InvariantCulture);
                Compare(field, 99, 0);
                Compare(boss, null, 0);
                Compare(boss, 60, 0);
                Compare(boss, 61, 0);
                Compare(boss, 99, 0);
                Compare(boss, 60, 7);
                Compare(boss, 99, 7);

                void Compare(string id, int? median, int stars)
                {
                    ToranEncounterPlan.Strength Roll(OpenWorldOptions rules) => ToranEncounterPlan.CampaignStrength(
                        rules, seed, id, 60, sample, stars, id == field ? rules.EnemyDifficulty : rules.BossDifficulty,
                        median, false, 6);
                    var prior = Roll(old);
                    var result = Roll(current);
                    Check(result.Level == prior.Level && result.Stats.Skip(1).SequenceEqual(prior.Stats.Skip(1)) &&
                        prior.Stats[0] <= 30000 && result.Stats[0] <= ceiling, "HP change affected the level, traits or legacy ceiling.");
                    if (id == field || median is null or <= 60 || profile is SevenSealsDifficulty.Original or SevenSealsDifficulty.Custom)
                        Check(result.Stats[0] == prior.Stats[0], "Endgame HP bonus escaped its profile, encounter or level gate.");
                    else
                    {
                        int min = profile == SevenSealsDifficulty.Hard ? 32400 : 36000;
                        Check(result.Stats[0] >= min && result.Stats[0] % 300 == 0, "Incorrect profile multiplier on capped boss HP.");
                        highest = Math.Max(highest, result.Stats[0]);
                    }
                }
            }
            if (profile is SevenSealsDifficulty.Hard or SevenSealsDifficulty.Expert)
                Check(highest == ceiling && highest * 1.2 < ushort.MaxValue, "Profile ceiling unreachable or outside native HP range.");
        }
        Console.WriteLine("v12 endgame HP passed for bosses and guardians through 35,400 and 39,000, with v11, Custom and ordinary fights preserved.");
    }

    private static void CheckEndgameLevels()
    {
        static OpenWorldOptions Rules(SevenSealsDifficulty profile, bool current) =>
            new(OpenWorldOptions.DefaultFeatures, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.ExpandedBosses,
                sevenSealsV10: true, difficulty: profile, sevenSealsV11: current);
        foreach (var profile in Enum.GetValues<SevenSealsDifficulty>())
        {
            var old = Rules(profile, false);
            var current = Rules(profile, true);
            for (int n = 0; n < 16; n++)
            {
                string seed = n.ToString(CultureInfo.InvariantCulture);
                Sweep("a_data_battle_00_monster_data_01", 4, false, 0);
                Sweep("vad_map_11_battle_01_monster_data_00", 56, false, 0);
                Sweep("va4_map_03_battle_01_monster_data_00", 12, true, 0);
                Sweep("vac_map_28_battle_01_monster_data_00", 60, true, 0);
                Sweep("vs1_map_02_battle_01_monster_data_00", 65, true, 0);
                Sweep("vzv_map_00_battle_00_monster_data_00", 75, true, 0);
                for (int stars = 1; stars <= 7; stars++)
                    Sweep(ToranEncounterPlan.BossActorId(ToranEncounterPlan.Guardian(seed, stars, true).Bank), 40, true, stars);

                void Sweep(string actor, int nativeLevel, bool boss, int stars)
                {
                    ushort[] native = [6000, 250, 60, 0, 40, 150, 65];
                    ToranEncounterPlan.Strength Roll(OpenWorldOptions run, int? median) =>
                        ToranEncounterPlan.CampaignStrength(run, seed, actor, nativeLevel, native, stars,
                            boss ? run.BossDifficulty : run.EnemyDifficulty, median, false, n % 7);
                    var previous = Roll(current, 60);
                    foreach (int? median in new int?[] { null, 1, 30, 59, 60 }.Concat(Enumerable.Range(61, 39).Cast<int?>()))
                    {
                        var actual = Roll(current, median);
                        if (median is null or <= 60 || !boss || profile == SevenSealsDifficulty.Custom)
                        {
                            var reference = Roll(old, median);
                            Check(actual.Level == reference.Level && actual.Stats.SequenceEqual(reference.Stats),
                                $"Endgame scaling changed {profile} at {median} for {actor}.");
                            continue;
                        }
                        int min = stars == 0 ? Math.Min(99, median.Value + Math.Max(0, nativeLevel - 60)) : median.Value;
                        int max = stars == 0 ? min : Math.Min(99, min + 4);
                        Check(actual.Level >= min && actual.Level <= max && actual.Level >= previous.Level &&
                            actual.Stats[0] <= 30000 && actual.Stats[1] == 250 && actual.Stats[3] == 0 &&
                            actual.Stats[5] == 150 && actual.Stats.Zip(previous.Stats).All(pair => pair.First >= pair.Second),
                            $"Endgame level, growth or attack error on {profile} at {median} for {actor}.");
                        previous = actual;
                    }
                }
            }
        }
        Console.WriteLine("v11 level sweeps passed for all profiles, guardians, bosses, palace patrols and ordinary enemies through 99.");
    }
}
