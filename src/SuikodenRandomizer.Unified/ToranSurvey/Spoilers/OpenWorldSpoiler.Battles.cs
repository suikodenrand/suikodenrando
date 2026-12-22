using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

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
        ToranEncounterPlan.Strength Roll(int median, int seals = 0) =>
            ToranEncounterPlan.CampaignStrength(_rules, Seed, actor.Id, actor.Level, actor.Stats, stars, rules, median, training, seals);
        var low = Roll(1);
        if (_rules.SevenSealsV8 && stars > 0)
            return (low, Roll(99, 6));
        if (_rules.ScalesEndgameBosses && ToranEncounterPlan.IsStatBoss(ToranEncounterPlan.MonsterBank(actor.Id)))
            return (low, Roll(99));
        if (_rules.UsesProfileStats || rules?.Adaptive != true || training) return (low, low);
        var high = Roll(99);
        // The early-level adjustment ends after median 4. Under custom
        // offsets, the lowest roll can occur at 5 rather than 1.
        if (_rules.SevenSealsV8 && stars == 0 && actor.Id.StartsWith("a_data_battle_00_", StringComparison.Ordinal))
        {
            // The opening blend can peak before the upper level endpoint.
            for (int median = 2; median < 99; median++)
            {
                var roll = Roll(median);
                low = new(Math.Min(low.Level, roll.Level), low.Stats.Zip(roll.Stats, Math.Min).ToArray());
                high = new(Math.Max(high.Level, roll.Level), high.Stats.Zip(roll.Stats, Math.Max).ToArray());
            }
        }
        else if (_rules.SevenSealsV7 && stars == 0)
            foreach (int median in new[] { 4, 5 })
            {
                var roll = Roll(median);
                if (roll.Level < low.Level) low = roll;
                if (roll.Level > high.Level) high = roll;
            }
        return (low, high);
    }

    private static string Range(int low, int high) => low == high ? Number(low) : Number(low) + "–" + Number(high);

    private void Battles()
    {
        // Multiple maps can refer to the same native monster definition. A scripted
        // appearance can also retain native stats while ordinary battles vary them.
        var uses = new Dictionary<(int Monster, bool Vary, bool Training, bool Boss, int AttackSource, Tier Tier), SortedSet<string>>();
        void Track(int index, bool vary, bool training, bool boss, string appearance, int? incoming = null, Tier tier = Tier.Ordinary)
        {
            // A single local slot can have several distinct shuffled attackers.
            int attackSource = _seals.Guarded && _rules.SevenSealsV9 ? incoming ?? index : index;
            var key = (index, vary, training, boss, attackSource, tier);
            if (!uses.TryGetValue(key, out var names))
                uses.Add(key, names = new(StringComparer.Ordinal));
            names.Add(appearance);
        }

        bool revised = _seals.Guarded && _rules.SevenSealsV7;
        string guards = revised ? " Palace guards use enemy settings. With enemy shuffling, their lineup varies by checkpoint. Their M numbers identify the original stat and reward slots." : "";
        foreach (bool bosses in new[] { true, false })
        {
            Start(bosses ? "bosses" : "battles", bosses ? "Bosses" : "Encounters",
                bosses ? "Single compatible bosses can trade places. Scripted bosses can retain their identity and roll new stats."
                    : "Each line pairs an original species with its replacement. Search its M number for the stats and drops it inherits. Bank IDs match the game log." + guards,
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
                            ? ToranEncounterPlan.Regular(Seed, bank.Id, bank.Actor(0).Id, group.Id, original.Shape, _rules.MixedFormations) : null
                        : ToranEncounterPlan.SelectBoss(_rules, Seed, bank.Id, _seals.Guarded);
                    var target = choice.HasValue ? BattleBanks[choice.Value.Bank] : bank;
                    int selected = choice?.Row ?? row;
                    var lineup = target.Formation(selected);
                    var donor = ToranEncounterPlan.Layout(lineup.Codes);
                    bool palace = revised && row == 0 && ToranEncounterPlan.PalaceGuardBank(bank.Id);
                    bool checkpoint = palace && _rules.ShuffleEnemies;
                    bool vary = ToranEncounterPlan.VaryStats(_rules, group.Regular || palace, bank.Id);
                    var before = original.Members.Select(code => MonsterKey(bank.Actors[code - 1]) + " · " + bank.Actor(code - 1).Name +
                        " ×" + Number(group.Codes.Count(c => c == code)));
                    var after = new List<string>();
                    bool variant = false;
                    if (checkpoint && _rules.Variants(false))
                    {
                        // The patrol stream uses event flags. Show every reachable
                        // actor/slot combination and leave the live checkpoint open.
                        var combinations = new SortedSet<(int Slot, int Incoming)>();
                        for (int flags = 0; flags < 4096; flags++)
                        {
                            var patrol = ToranEncounterPlan.Layout(ToranEncounterPlan.PalacePatrol(Seed, bank.Id, flags));
                            foreach (byte code in patrol.Members)
                                combinations.Add((ToranEncounterPlan.SourceSlot(original, patrol, code - 1), code - 1));
                        }
                        foreach (var (slot, index) in combinations)
                        {
                            var form = FirstTier(_rules, Seed, bank, row, bank.Actor(index).Id, true);
                            string name = TierName(bank.Actor(index).Name, form);
                            Track(bank.Actors[slot], vary, false, false, name + " (checkpoint)", bank.Actors[index], form);
                            after.Add(name + " · " + MonsterKey(bank.Actors[slot]));
                        }
                    }
                    foreach (byte member in donor.Members)
                    {
                        if (checkpoint && _rules.Variants(false)) break;
                        int index = member - 1;
                        int slot = ToranEncounterPlan.SourceSlot(original, donor, index);
                        int basis = bank.Actors[slot];
                        var tier = FirstTier(_rules, Seed, bank, row, target.Actor(index).Id, palace);
                        variant |= tier != Tier.Ordinary;
                        var trait = ToranEncounterPlan.AbilityFor(_rules.VariantAbilities && !palace, tier, Seed, false, bank.Id,
                            row, target.Actor(index).Id, original.Members.Min(id => bank.Actor(id - 1).Level),
                            !group.Regular, group.Codes.Count(id => id != 0) > 1);
                        string incoming = TraitName(target.Actor(index).Name, tier, trait);
                        Track(basis, vary, training, _rules.BossDifficulty is not null && !group.Regular && !palace,
                            checkpoint ? "Palace guards by checkpoint" : incoming,
                            target.Actors[index], tier);
                        string count = " ×" + Number(lineup.Codes.Count(code => code == member));
                        after.Add(incoming + count + (original.Shape != donor.Shape ? " · " + MonsterKey(basis) : ""));
                    }
                    string status = checkpoint ? "Seeded by checkpoint" : training ? "Training formation" : choice != null ? "Shuffled"
                        : group.Regular && group.Ordinary ? (_rules.ShuffleEnemies ? "No compatible group" : "Off")
                        : ToranEncounterPlan.IsCompatibleBoss(bank.Id, _seals.Guarded && _rules.ExpandedBossPool) ? "Off" : "Scripted";
                    if (vary) status += bosses && _rules.ScalesEndgameBosses ? " · scales above party level 60" : " · varied stats";
                    Row(choice != null || vary || checkpoint || variant, BattleArea(bank.Id), string.Join("\n", before),
                        checkpoint ? "Palace formation · " + Number(lineup.Codes.Count(code => code != 0)) + " fighters" +
                            (_rules.Variants(false) ? "\nPossible opponents\n" + string.Join("\n", after) : "") : string.Join("\n", after),
                        status, Change($"{bank.Id}[{row}]", $"{target.Id}[{selected}]"));
                }
            }
            End();
        }

        // Include support and transformation forms that are never starting combatants.
        foreach (var bank in Banks)
        {
            bool palace = revised && ToranEncounterPlan.PalaceGuardBank(bank.Id);
            foreach (int index in bank.Actors)
            {
                if (bank.Rows.Any(r => Groups[r].Codes.Contains((byte)(Array.IndexOf(bank.Actors, index) + 1)))) continue;
                foreach (bool regular in bank.Rows.Select(r => Groups[r].Regular).Distinct())
                    Track(index, ToranEncounterPlan.VaryStats(_rules, regular || palace, bank.Id), false,
                        _rules.BossDifficulty is not null && !regular && !palace, Monsters[index].Name + " (secondary form)");
            }
        }

        string stats = _seals.Guarded && _rules.ScalesEndgameBosses
            ? " Boss ranges show the starting value and the maximum at party median 99. Scaling starts at median 61. Base HP is shown before HD difficulty and Suikoden Fix's Enemy HP multiplier."
            : _seals.Guarded && _rules.UsesProfileStats
            ? " The encounter supplies the level and base stats. Base HP is shown before HD difficulty and Suikoden Fix's Enemy HP multiplier."
            : _seals.Guarded
            ? " At 100%, stats are normalized for level. Base HP comes before HD difficulty and Suikoden Fix's Enemy HP multiplier."
            : "";
        if (_seals.Guarded && _rules.SevenSealsV9) stats += " STR and MAG always come from the enemy you face. A slot can show multiple attackers.";
        string intro = _rules.UsesProfileStats ? "Each M number identifies one native slot." :
            "Each M number identifies one native slot. Adaptive rows show the possible outcomes as the median living active party level moves from 1 to 99. The battle uses the party's level at entry.";
        Start("foes", "Enemy stats", intro + stats,
            "Slot and original", "Appears as", "Level", _seals.Guarded ? "Base HP" : "HP", "STR", "DEX", "PROT", "SPD", "MAG", "LCK", "Native ID");
        foreach (var ((index, vary, training, boss, attackSource, tier), names) in uses.OrderBy(pair => pair.Key.Monster).ThenBy(pair => pair.Key.Vary))
        {
            var actor = Monsters[index];
            var statsForSlot = actor.Stats;
            if (attackSource != index)
            {
                statsForSlot = (ushort[])actor.Stats.Clone();
                for (int i = 1; i < statsForSlot.Length; i++)
                    if (ToranEncounterPlan.IsAttackAttribute(i - 1)) statsForSlot[i] = Monsters[attackSource].Stats[i];
            }
            var low = new ToranEncounterPlan.Strength((byte)actor.Level, statsForSlot);
            var high = low;
            var difficulty = boss ? _rules.BossDifficulty : _rules.EnemyDifficulty;
            if (vary && _seals.Guarded)
                (low, high) = PreviewStrength(actor with { Stats = statsForSlot }, difficulty, training);
            else if (vary)
            {
                var rolls = ToranEncounterPlan.StatRoll(Seed, actor.Id);
                low = high = new(low.Level, actor.Stats.Select((value, i) => ToranEncounterPlan.Stat(value, rolls[i])).ToArray());
            }
            low = TierStrength(_rules, low, tier, boss, false);
            high = TierStrength(_rules, high, tier, boss, true);
            string preview = training ? " (training)" : vary && _seals.Guarded && !_rules.UsesProfileStats && difficulty?.Adaptive == true ? " (adaptive)" : "";

            Row(low.Level != actor.Level || high.Level != actor.Level || !low.Stats.SequenceEqual(actor.Stats) || !high.Stats.SequenceEqual(actor.Stats),
                [MonsterKey(index) + " · " + actor.Name, string.Join(", ", names) + preview,
                Change(Number(actor.Level), Range(low.Level, high.Level)),
                .. actor.Stats.Select((stat, i) => Change(Number(stat), Range(low.Stats[i], high.Stats[i]))), actor.Id]);
        }
        End();

        Start("drops", "Drops", "The game picks one of three slots, then checks its rate. The listed percentage applies when that slot is picked. " +
            (_rules.Variants(false) || _rules.Variants(true) ? "Veterans and elites improve slots rated 1–5% after any rarity shuffle." : ""),
            "Slot and original", "Appears as", "Drop slot", "Original item", "Seed item", "Chance", "Native ID");
        var drops = new OpenWorldDropPlan(Seed, _seals.ReusableTalisman);
        for (int index = 0; index < Monsters.Length; index++)
        {
            var actor = Monsters[index];
            var rolled = (byte[])actor.Drops.Clone();
            drops.Apply(actor.Id, rolled, _rules.ShuffleEnemyDrops, _rules.ShuffleDropRarity);
            var appearances = uses.Where(pair => pair.Key.Monster == index).ToLookup(pair => pair.Key.Tier);
            foreach (var tier in appearances.Select(x => x.Key).DefaultIfEmpty(Tier.Ordinary))
            {
                var names = appearances[tier].SelectMany(pair => pair.Value).Distinct(StringComparer.Ordinal);
                var pairs = (byte[])rolled.Clone();
                ToranEncounterPlan.FirstVariantDrops(Seed, actor.Id, pairs, tier, true);
                for (int i = 0; i < pairs.Length; i += 2)
                {
                    if (pairs[i] == 0) continue;
                    byte rate = pairs[i + 1];
                    Row(pairs[i] != actor.Drops[i] || rate != actor.Drops[i + 1],
                        MonsterKey(index) + " · " + actor.Name, string.Join(", ", names), Number(1 + i / 2),
                        actor.Drops[i] == 0 ? "Empty" : Item(actor.Drops[i]), Item(pairs[i]), Change(actor.Drops[i + 1] + "%", rate + "%"), actor.Id);
                }
            }
        }
        End();
    }
}
