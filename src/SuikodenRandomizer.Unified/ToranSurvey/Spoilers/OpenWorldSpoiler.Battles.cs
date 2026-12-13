using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class OpenWorldSpoiler
{
    private static readonly IReadOnlyDictionary<string, Bank> BattleBanks =
        Banks.ToDictionary(b => b.Id, StringComparer.Ordinal);

    private string Guardian()
    {
        const string home = "vb5g_map_01_battle_01";
        var chosen = ToranEncounterPlan.SelectBoss(_rules, Seed, home, _seals.Guarded);
        string bank = chosen?.Bank ?? home;
        return BattleBanks[bank].Actor(ToranEncounterPlan.BossActorCode(bank) - 1).Name;
    }

    private static IEnumerable<string> StatChanges(ushort[] before, ushort[] after) =>
        before.Zip(after, (a, b) => Change(Number(a), Number(b)));

    private static string MonsterKey(int index) => "M" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);

    private (ToranEncounterPlan.Strength Low, ToranEncounterPlan.Strength High) PreviewStrength(Monster actor,
        EncounterDifficulty? rules, bool training = false, int stars = 0)
    {
        var low = ToranEncounterPlan.WorldStrength(Seed, actor.Id, actor.Level, actor.Stats, stars, rules, 1, training);
        var high = rules?.Adaptive == true && !training
            ? ToranEncounterPlan.WorldStrength(Seed, actor.Id, actor.Level, actor.Stats, stars, rules, 99)
            : low;
        return (low, high);
    }

    private static string Range(int low, int high) => low == high ? Number(low) : Number(low) + "–" + Number(high);

    private void Battles()
    {
        // Multiple maps can refer to the same native monster definition. A scripted
        // appearance can also retain native stats while ordinary battles vary them.
        var uses = new Dictionary<(int Monster, bool Vary, bool Training, bool Boss), SortedSet<string>>();
        void Track(int index, bool vary, bool training, bool boss, string appearance)
        {
            if (!uses.TryGetValue((index, vary, training, boss), out var names))
                uses.Add((index, vary, training, boss), names = new(StringComparer.Ordinal));
            names.Add(appearance);
        }

        foreach (bool bosses in new[] { true, false })
        {
            Start(bosses ? "bosses" : "battles", bosses ? "Bosses" : "Encounters",
                bosses ? "Single compatible bosses can trade places. Scripted bosses can retain their identity and roll new stats."
                    : "Each line pairs an original species with its replacement. Search its M number for the stats and drops it inherits. Bank IDs match the game log.",
                "Area", "Original group", "Seed group", "Selection", "Source bank [row] → seed bank [row]");
            foreach (var bank in Banks)
            {
                for (int row = 0; row < bank.Rows.Length; row++)
                {
                    var group = bank.Formation(row);
                    if ((!group.Regular && ToranEncounterPlan.IsStatBoss(bank.Id)) != bosses) continue;
                    var original = ToranEncounterPlan.Layout(group.Codes);
                    bool training = _seals.Guarded && _rules.EnemyDifficulty is not null && group.Regular &&
                        ToranEncounterPlan.IsTraining(bank.Id, row);
                    var choice = group.Regular
                        ? _rules.ShuffleEnemies && group.Ordinary && !training
                            ? ToranEncounterPlan.Regular(Seed, bank.Id, bank.Actor(0).Id, group.Id, original.Shape) : null
                        : ToranEncounterPlan.SelectBoss(_rules, Seed, bank.Id, _seals.Guarded);
                    var target = choice.HasValue ? BattleBanks[choice.Value.Bank] : bank;
                    int selected = choice?.Row ?? row;
                    var lineup = target.Formation(selected);
                    var donor = ToranEncounterPlan.Layout(lineup.Codes);
                    bool vary = ToranEncounterPlan.VaryStats(_rules, group.Regular, bank.Id);
                    var before = new List<string>();
                    var after = new List<string>();
                    foreach (byte member in donor.Members)
                    {
                        int index = member - 1;
                        int slot = ToranEncounterPlan.SourceSlot(original, donor, index);
                        int basis = bank.Actors[slot];
                        string incoming = target.Actor(index).Name;
                        Track(basis, vary, training, _rules.BossDifficulty is not null && !group.Regular, incoming);
                        string count = " ×" + Number(lineup.Codes.Count(code => code == member));
                        before.Add(MonsterKey(basis) + " · " + Monsters[basis].Name + count);
                        after.Add(incoming + count);
                    }
                    string status = training ? "Training formation" : choice != null ? "Shuffled"
                        : group.Regular && group.Ordinary ? (_rules.ShuffleEnemies ? "No compatible group" : "Off")
                        : ToranEncounterPlan.IsCompatibleBoss(bank.Id, _seals.Guarded && _rules.ExpandedBossPool) ? "Off" : "Scripted";
                    if (vary) status += " · varied stats";
                    Row(choice != null || vary, BattleArea(bank.Id), string.Join("\n", before), string.Join("\n", after),
                        status, Change($"{bank.Id}[{row}]", $"{target.Id}[{selected}]"));
                }
            }
            End();
        }

        // Include support and transformation forms that are never starting combatants.
        foreach (var bank in Banks)
        {
            foreach (int index in bank.Actors)
            {
                if (bank.Rows.Any(r => Groups[r].Codes.Contains((byte)(Array.IndexOf(bank.Actors, index) + 1)))) continue;
                foreach (bool regular in bank.Rows.Select(r => Groups[r].Regular).Distinct())
                    Track(index, ToranEncounterPlan.VaryStats(_rules, regular, bank.Id), false,
                        _rules.BossDifficulty is not null && !regular, Monsters[index].Name + " (secondary form)");
            }
        }

        Start("foes", "Enemy stats", "Each M number identifies one native slot. Adaptive rows show the possible outcomes as the median living active party level moves from 1 to 99. The battle uses the party's level at entry.",
            "Slot and original", "Appears as", "Level", "HP", "STR", "DEX", "PROT", "SPD", "MAG", "LCK", "Native ID");
        foreach (var ((index, vary, training, boss), names) in uses.OrderBy(pair => pair.Key.Monster).ThenBy(pair => pair.Key.Vary))
        {
            var actor = Monsters[index];
            var low = new ToranEncounterPlan.Strength((byte)actor.Level, actor.Stats);
            var high = low;
            var difficulty = boss ? _rules.BossDifficulty : _rules.EnemyDifficulty;
            if (vary && _seals.Guarded)
                (low, high) = PreviewStrength(actor, difficulty, training);
            else if (vary)
            {
                var rolls = ToranEncounterPlan.StatRoll(Seed, actor.Id);
                low = high = new(low.Level, actor.Stats.Select((value, i) => ToranEncounterPlan.Stat(value, rolls[i])).ToArray());
            }
            string preview = training ? " (training)" : vary && _seals.Guarded && difficulty?.Adaptive == true ? " (adaptive)" : "";
            Row(low.Level != actor.Level || high.Level != actor.Level || !low.Stats.SequenceEqual(actor.Stats) || !high.Stats.SequenceEqual(actor.Stats),
                [MonsterKey(index) + " · " + actor.Name, string.Join(", ", names) + preview,
                Change(Number(actor.Level), Range(low.Level, high.Level)),
                .. actor.Stats.Select((stat, i) => Change(Number(stat), Range(low.Stats[i], high.Stats[i]))), actor.Id]);
        }
        End();

        Start("drops", "Drops", "Each populated drop slot has its own item and chance. The listed percentage is the game's stored rate for that slot.",
            "Slot and original", "Appears as", "Drop slot", "Original item", "Seed item", "Chance", "Native ID");
        var drops = new OpenWorldDropPlan(Seed, _seals.ReusableTalisman);
        for (int index = 0; index < Monsters.Length; index++)
        {
            var actor = Monsters[index];
            var pairs = (byte[])actor.Drops.Clone();
            drops.Apply(actor.Id, pairs, _rules.ShuffleEnemyDrops, _rules.ShuffleDropRarity);
            var names = uses.Where(pair => pair.Key.Monster == index).SelectMany(pair => pair.Value).Distinct(StringComparer.Ordinal);
            for (int i = 0; i < pairs.Length; i += 2)
            {
                if (actor.Drops[i] == 0) continue;
                Row(pairs[i] != actor.Drops[i] || pairs[i + 1] != actor.Drops[i + 1],
                    MonsterKey(index) + " · " + actor.Name, string.Join(", ", names), Number(1 + i / 2),
                    Item(actor.Drops[i]), Item(pairs[i]), Change(actor.Drops[i + 1] + "%", pairs[i + 1] + "%"), actor.Id);
            }
        }
        End();
    }
}
