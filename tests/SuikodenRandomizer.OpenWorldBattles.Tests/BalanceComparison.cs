using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static partial class Program
{
    private sealed record NativeEnemy(string Id, int Level, ushort[] Stats, int Potch);
    private sealed record Sample(string Bank, int Row, NativeEnemy[] Enemies, string Group, int Party);

    private sealed class Distribution
    {
        private readonly int[] _levels = new int[100];
        private readonly int[] _statCaps = new int[7];
        private long _hp, _potch, _experience;
        private int _samples, _levelTotal, _higherLevel, _maxExperienceBand, _formations;

        internal void Add(ToranEncounterPlan.Strength roll, Sample encounter, NativeEnemy enemy)
        {
            _samples++;
            _levels[roll.Level]++;
            _levelTotal += roll.Level;
            _hp += roll.Stats[0];
            _potch += enemy.Potch;
            if (roll.Level >= encounter.Party + 10) _higherLevel++;
            if (roll.Level >= encounter.Party + 15) _maxExperienceBand++;
            for (int i = 0; i < roll.Stats.Length; i++)
                if (roll.Stats[i] == (i == 0 ? 30000 : 999)) _statCaps[i]++;
        }

        internal void AddExperience(int nativeSum)
        {
            _experience += 2 * Math.Max(5, nativeSum / 3);
            _formations++;
        }

        internal string Summary()
        {
            int Quantile(double fraction)
            {
                int cutoff = Math.Max(1, (int)Math.Ceiling(_samples * fraction));
                for (int level = 1; level <= 99; level++)
                {
                    cutoff -= _levels[level];
                    if (cutoff <= 0) return level;
                }
                throw new InvalidOperationException("Empty distribution.");
            }
            string xp = _formations == 0 ? "—" : ((double)_experience / _formations).ToString("F1", CultureInfo.InvariantCulture);
            return FormattableString.Invariant(
                $"{_samples}\t{Quantile(0)}–{Quantile(1)}\t{Quantile(.1)}/{Quantile(.5)}/{Quantile(.9)}\t{(double)_levelTotal / _samples:F1}\t{Percent(_levels.Skip(80).Sum())}\t{Percent(_levels[99])}\t{(double)_hp / _samples:F0}\t{string.Join('/', _statCaps.Select(Percent))}\t{Percent(_higherLevel)}\t{Percent(_maxExperienceBand)}\t{(double)_potch / _samples:F1}\t{xp}");
        }

        private string Percent(int count) => (100.0 * count / _samples).ToString("F2", CultureInfo.InvariantCulture);
    }

    private static void CompareBalance(string corpus, string? xpTablePath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(corpus));
        int[]? xpTable = xpTablePath is null ? null : File.ReadAllText(xpTablePath).Trim().Split(',')
            .Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        Check(xpTable is null || xpTable is { Length: 30 } && xpTable.All(value => value >= 0),
            "The native XP table should contain 30 values for deltas −14 through +15.");
        var native = document.RootElement;
        NativeEnemy ReadEnemy(string address)
        {
            var data = native.GetProperty(address);
            return new(data.GetProperty("id").GetString()!, data.GetProperty("level").GetInt32(),
                [data.GetProperty("hp").GetUInt16(), .. data.GetProperty("noryoku").EnumerateArray().Select(field => field.GetUInt16())],
                data.GetProperty("mochi_kin").GetInt32());
        }
        var samples = new List<Sample>();
        var guardActors = new Dictionary<string, NativeEnemy>(StringComparer.Ordinal);
        foreach (var entry in native.EnumerateObject().Where(entry => entry.Value.TryGetProperty("monster_data", out _)))
        {
            var bank = entry.Value;
            string id = bank.GetProperty("id").GetString()!;
            var actors = bank.GetProperty("monster_data").EnumerateArray().Select(field => ReadEnemy(field.GetString()!)).ToArray();
            if (ToranEncounterPlan.IsShuffleBoss(id)) guardActors.Add(id, actors[0]);
            int row = 0;
            foreach (var field in bank.GetProperty("monster_party").EnumerateArray())
            {
                var formation = native.GetProperty(field.GetString()!);
                int index = row++;
                bool regular = formation.GetProperty("party_flg").GetInt32() == 100;
                if (!regular && !ToranEncounterPlan.IsStatBoss(id)) continue;
                var participants = formation.GetProperty("monster_code").EnumerateArray().Select(code => code.GetInt32())
                    .Where(code => code != 0).Select(code => actors[code - 1]).ToArray();
                if (participants.Length == 0) continue;
                var (group, party) = id switch
                {
                    "a_data_battle_00" when ToranEncounterPlan.IsTraining(id, index) => ("Solo Furball", 1),
                    "a_data_battle_00" => ("Gregminster field", 4),
                    "va7_map_00_battle_00" or "va8_map_00_battle_00" => ("Mt. Seifu and Tigerwolf", 10),
                    "vzv_map_00_battle_00" => ("Final boss", 65),
                    _ when regular => ("Other ordinary", 25),
                    _ => ("Native bosses", 35)
                };
                samples.Add(new(id, index, participants, group, party));
            }
        }

        static EncounterDifficulty EnableAdaptive(EncounterDifficulty rules) =>
            new(true, rules.Level, rules.Stat, rules.AdaptiveLevel, rules.AdaptiveStat);
        // Reproduce the historical r48 comparison even as fresh campaign defaults change.
        var r48Enemies = new EncounterDifficulty(false, new(1, 99), new(65, 255), new(-8, 8), new(-20, 35));
        var r48Bosses = new EncounterDifficulty(false, new(16, 99), new(65, 255), new(-3, 12), new(-10, 50));
        var adaptiveEnemy = EnableAdaptive(r48Enemies);
        var adaptiveBoss = EnableAdaptive(r48Bosses);
        var summaries = new Dictionary<(string Group, string Mode), Distribution>();
        var banks = new Dictionary<(string Bank, string Mode), Distribution>();
        int total = 1000;
        int r45Training = 0, newTraining = 0, routes = 0;
        var allGuardHp = new long[3];
        var hardestGuardHp = new int[3];
        var lossLevels = new long[3];
        for (int i = 0; i < total; i++)
        {
            string seed = i.ToString(CultureInfo.InvariantCulture);
            foreach (var encounter in samples)
            {
                bool boss = encounter.Group is "Final boss" or "Native bosses";
                var standard = boss ? r48Bosses : r48Enemies;
                var adaptive = boss ? adaptiveBoss : adaptiveEnemy;
                bool training = ToranEncounterPlan.IsTraining(encounter.Bank, encounter.Row);
                int beforeXp = 0, balancedXp = 0, adaptiveXp = 0;
                foreach (var actor in encounter.Enemies)
                {
                    var before = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats);
                    var balanced = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, difficulty: standard, training: training);
                    var adjusted = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, difficulty: adaptive, partyLevel: encounter.Party, training: training);
                    Add(encounter, "r45", actor, before);
                    Add(encounter, "balanced", actor, balanced);
                    Add(encounter, "adaptive", actor, adjusted);
                    beforeXp += Experience(before.Level, encounter.Party);
                    balancedXp += Experience(balanced.Level, encounter.Party);
                    adaptiveXp += Experience(adjusted.Level, encounter.Party);
                    if (training)
                    {
                        if (before.Level <= 4) r45Training++;
                        if (balanced.Level <= 4) newTraining++;
                    }
                }
                AddExperience(encounter, beforeXp, balancedXp, adaptiveXp);
            }

            var sealPlan = new LiberationSealPlan(seed, false, SealTravel.Progressive);
            var seals = sealPlan.Chests.Select(row => row.Stars)
                .Concat(Enumerable.Range(0, LiberationSealPlan.ContactCount).Select(keeper => sealPlan.Contact(keeper).Stars).Where(stars => stars > 0));
            if (seals.Order().SequenceEqual(Enumerable.Range(1, 7)) &&
                sealPlan.TravelKeys[SealJourney.Pass].AreaName is "Mt. Seifu" or "Mt. Tigerwolf" &&
                sealPlan.TravelKeys[SealJourney.Boat].AreaName == "Great Forest" && sealPlan.TravelKeys[SealJourney.Flight].AreaName == "Toran Lake Castle")
                routes++;
            for (int stars = 1; stars <= 7; stars++)
            {
                var actor = guardActors[ToranEncounterPlan.Guardian(seed, stars).Bank];
                var guardian = new Sample("", 0, [actor], "Seal guardians", 42);
                var before = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, stars);
                var balanced = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, stars, r48Bosses);
                var adjusted = ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, stars, adaptiveBoss, guardian.Party);
                Add(guardian, "r45", actor, before);
                Add(guardian, "balanced", actor, balanced);
                Add(guardian, "adaptive", actor, adjusted);
                AddExperience(guardian, Experience(before.Level, guardian.Party), Experience(balanced.Level, guardian.Party), Experience(adjusted.Level, guardian.Party));
                foreach (var (roll, index) in new[] { before, balanced, adjusted }.Select((roll, index) => (roll, index)))
                {
                    allGuardHp[index] += roll.Stats[0];
                    hardestGuardHp[index] = Math.Max(hardestGuardHp[index], roll.Stats[0]);
                }
                if (stars != 1) continue;
                // A mixed-level roster (10, 21, 34) loses its strongest fighter. The two remaining levels have median 15.
                lossLevels[0] += ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, stars, adaptiveBoss, 21).Level;
                lossLevels[1] += ToranEncounterPlan.WorldStrength(seed, actor.Id, actor.Level, actor.Stats, stars, adaptiveBoss, 15).Level;
                lossLevels[2] += balanced.Level;
            }
        }
        const string columns = "mode\tactors\tmin–max\tP10/P50/P90\tmean level\tLv80+ %\tLv99 %\tmean HP\tcaps % HP/STR/DEX/PROT/SPD/MAG/LCK\tLv ≥ party+10 %\tNative XP upper band %\tbase Potch per actor\tmean XP per fighter per formation";
        Console.WriteLine("group\t" + columns);
        foreach (var (key, distribution) in summaries.OrderBy(pair => pair.Key.Group, StringComparer.Ordinal).ThenBy(pair => pair.Key.Mode, StringComparer.Ordinal))
            Console.WriteLine($"{key.Group}\t{key.Mode}\t{distribution.Summary()}");
        Console.WriteLine($"Training at Lv4 or below r45 {r45Training}/{total}; balanced/adaptive {newTraining}/{total}. Valid seven-seal and travel-key allocations {routes}/{total}.");
        Console.WriteLine($"Mean total HP across seven guardians (r45/balanced/adaptive) {string.Join('/', allGuardHp.Select(hp => hp / total))}; max single guardian HP {string.Join('/', hardestGuardHp)}.");
        Console.WriteLine(FormattableString.Invariant($"Nuzlocke first guardian average levels, adaptive before/after simulated strongest-fighter loss {lossLevels[0] / (double)total:F1}/{lossLevels[1] / (double)total:F1}; balanced both {lossLevels[2] / (double)total:F1}."));
        Console.WriteLine("\nbank\t" + columns);
        foreach (var (key, distribution) in banks.OrderBy(pair => pair.Key.Bank, StringComparer.Ordinal).ThenBy(pair => pair.Key.Mode, StringComparer.Ordinal))
            Console.WriteLine($"{key.Bank}\t{key.Mode}\t{distribution.Summary()}");
        Check(routes == total && newTraining == total, "Comparison lost the training row or expected key/seal layout.");

        int Experience(int enemy, int party) => xpTable?[Math.Clamp(enemy - party, -14, 15) + 14] ?? 0;

        void AddExperience(Sample encounter, int before, int balanced, int adaptive)
        {
            if (xpTable is null) return;
            summaries[(encounter.Group, "r45")].AddExperience(before);
            summaries[(encounter.Group, "balanced")].AddExperience(balanced);
            summaries[(encounter.Group, "adaptive")].AddExperience(adaptive);
            if (encounter.Bank.Length == 0) return;
            banks[(encounter.Bank, "r45")].AddExperience(before);
            banks[(encounter.Bank, "balanced")].AddExperience(balanced);
            banks[(encounter.Bank, "adaptive")].AddExperience(adaptive);
        }

        void Add(Sample encounter, string mode, NativeEnemy enemy, ToranEncounterPlan.Strength strength)
        {
            var key = (encounter.Group, mode);
            if (!summaries.TryGetValue(key, out var distribution)) summaries.Add(key, distribution = new());
            distribution.Add(strength, encounter, enemy);
            if (encounter.Bank.Length == 0) return;
            var bank = (encounter.Bank, mode);
            if (!banks.TryGetValue(bank, out var local)) banks.Add(bank, local = new());
            local.Add(strength, encounter, enemy);
        }
    }
}
