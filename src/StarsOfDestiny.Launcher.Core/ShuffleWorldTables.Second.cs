using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;
using Actor = StarsOfDestiny.Launcher.Core.ShuffleBattleData.Actor;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

namespace StarsOfDestiny.Launcher.Core;

internal static partial class ShuffleWorldTables
{
    private static IEnumerable<ShuffleSection> SecondBattleRows(string seed, OpenWorldOptions rules, ShuffleBattleData data,
        Func<int, string?>? text, Func<int, int, string?>? itemName)
    {
        string Name(Actor actor) => text?.Invoke(actor.NameId) ?? actor.Id;
        static string Area(string bank, int row) =>
            (bank is "vb08_00" or "vb17_00" or "vb17_01" ? "North Swallow Pass · " : "") + $"{bank}[{row}]";
        var bosses = new ShuffleSection("bosses", "Bosses",
            $"Boss shuffle {On(rules.ShuffleBosses)} · Stats {StatsLabel(rules, true)}. " +
            "The original battle owns its story reward. Phase changes and summons can add enemies beyond the opening lineup.",
            "Original formation", "Original enemies", "Seed enemies", "Selection", "Seed formation");
        var encounters = new ShuffleSection("battles", "Encounters",
            $"Enemy shuffle {On(rules.ShuffleEnemies)} · Stats {StatsLabel(rules, false)}. " +
            "Read from the installed Windows game. The game picks a formation at battle time. Row numbers start at zero.",
            bosses.Headers);
        var pairs = new HashSet<(Actor Basis, Actor Opponent, bool Boss, bool Vary, bool Changed, Tier Tier, ToranEncounterPlan.Trait Trait)>();
        foreach (var bank in data.Banks.Values.OrderBy(b => b.Id, StringComparer.Ordinal))
        {
            bool regular = Gsd2EncounterPlan.IsRegularBank(bank.Id);
            bool boss = bank.Id.StartsWith("boss_", StringComparison.Ordinal);
            for (int row = 0; row < bank.Rows.Length; row++)
            {
                var original = bank.Rows[row];
                var local = ToranEncounterPlan.Layout(original.Codes);
                if (local.Members.Length == 0) continue;
                bool normal = regular && Gsd2EncounterPlan.MatchesRegularRow(bank.Id, row, local.Shape);
                Gsd2EncounterPlan.Formation? target = null;
                if (normal && rules.ShuffleEnemies)
                    target = rules.MixedFormations && ToranEncounterPlan.RegionalShuffle(rules)
                        ? Gsd2EncounterPlan.BalancedRegular(seed, bank.Id, bank.Monster(1).Id, row, local, code => bank.Monster(code).Level)
                        : Gsd2EncounterPlan.Regular(seed, bank.Id, bank.Monster(1).Id, row, local.Shape, rules.MixedFormations);
                else if (boss && rules.ShuffleBosses && Gsd2EncounterPlan.IsShuffleBoss(bank.Id, rules.MoreBosses))
                    target = Gsd2EncounterPlan.Boss(seed, bank.Id, rules.MoreBosses);

                var incoming = target.HasValue ? data.Banks[target.Value.Bank] : bank;
                int selected = target?.Row ?? row;
                var formation = incoming.Rows[selected];
                var donor = ToranEncounterPlan.Layout(formation.Codes);
                bool qualified = normal || boss &&
                    Gsd2EncounterPlan.StoryBossCallbacks(bank.Id, rules.StoryProfiles).Start != 0 &&
                    Gsd2EncounterPlan.StoryBossCallbacks(incoming.Id, rules.StoryProfiles).Start != 0;
                bool vary = rules.UsesProfileStats ? qualified && (boss && rules.ScalesEndgameBosses || rules.WiderStats || rules.Difficulty != SevenSealsDifficulty.Original)
                    : regular ? rules.ShuffleEnemyStats && normal
                    : rules.ShuffleBossStats && (rules.BossDifficulty is null ? Gsd2EncounterPlan.IsStatBoss(bank.Id) : qualified);
                var before = local.Members.Select(code => Name(bank.Monster(code)) + " ×" + Number(original.Codes.Count(c => c == code)));
                var after = new List<string>();
                bool variant = false;
                foreach (int code in donor.Members)
                {
                    var opponent = incoming.Monster(code);
                    var basis = bank.Monster(ToranEncounterPlan.SourceSlot(local, donor, code - 1) + 1);
                    var tier = qualified && rules.Variants(boss)
                        ? ToranEncounterPlan.Variant(seed, true, bank.Id, row, opponent.Id) : Tier.Ordinary;
                    variant |= tier != Tier.Ordinary;
                    var trait = ToranEncounterPlan.AbilityFor(rules.VariantAbilities, tier, seed, true, bank.Id, row,
                        opponent.Id, local.Members.Min(id => bank.Monster(id).Level), boss, original.Codes.Count(id => id != 0) > 1, opponent.NormalAttack);
                    pairs.Add((basis, opponent, boss, vary, target.HasValue, tier, trait));
                    after.Add(TraitName(Name(opponent), tier, trait) + " ×" + Number(formation.Codes.Count(c => c == code)) +
                        (target.HasValue ? " · " + basis.Id : ""));
                }
                string selection = target.HasValue ? "Shuffled" : !qualified ? "Scripted" :
                    normal && rules.ShuffleEnemies ? "No compatible group" : "Original lineup";
                if (vary) selection += rules.UsesProfileStats ? " · " + StatsLabel(rules, boss)
                    : (boss ? rules.BossDifficulty : rules.EnemyDifficulty)?.Adaptive == true ? " · adaptive stats" : " · seeded stats";
                (boss ? bosses : encounters).Row(target.HasValue || vary || variant, Area(bank.Id, row),
                    string.Join("\n", before), string.Join("\n", after), selection, Area(incoming.Id, selected));
            }
        }
        yield return bosses;
        yield return encounters;

        var stats = new ShuffleSection("foes", "Enemy stats",
            "Opening actors by local slot. Ranges use living party medians from 1 to 99. HP is shown before HD difficulty and external multipliers. " +
            "Physical moves have their own attack power. Magic uses spell power and MAG. Potch is per enemy before party and campaign bonuses.",
            "Original slot", "Seed opponent", "Level", "Base HP", "POW", "MAG", "DEF", "MDEF", "AGI", "SPD", "LCK", "Potch", "Original → seed ID");
        var drops = new ShuffleSection("drops", "Drops",
            $"Item shuffle {On(rules.ShuffleEnemyDrops)} · Chance shuffle {On(rules.ShuffleDropRarity)}. " +
            "Suikoden II uses stored weights. 255 is guaranteed. The use byte identifies the item category and charges. " +
            (rules.Variants(false) || rules.Variants(true) ? "Veterans and elites improve weights of 1–5 after any rarity shuffle." : ""),
            "Original slot", "Seed opponent", "Drop slot", "Original item", "Seed item", "Use byte", "Rate", "Original → seed ID");
        var plan = new Gsd2DropPlan(seed);
        foreach (var (basis, opponent, boss, vary, changed, tier, trait) in pairs.OrderBy(p => p.Basis.Id, StringComparer.Ordinal)
            .ThenBy(p => p.Opponent.Id, StringComparer.Ordinal).ThenBy(p => p.Tier).ThenBy(p => p.Vary))
        {
            string original = Name(basis);
            string label = TraitName(Name(opponent), tier, trait);
            string id = Change(basis.Id, opponent.Id);
            var values = Stats(seed, rules, basis.Id, basis.Level, [basis.Hp, .. basis.Stats],
                [opponent.Hp, .. opponent.Stats], boss, vary, tier, true, changed ? opponent.Id : null, opponent.Level);
            // Native get_monster_okane uses the active actor's flag after
            // the local slot's potch is copied to the battle definition.
            int originalCoins = basis.Potch * ((basis.Flags & 2) != 0 ? 10 : 1);
            int coins = ToranEncounterPlan.VariantPotch(basis.Potch, tier, ushort.MaxValue) *
                ((opponent.Flags & 2) != 0 ? 10 : 1);
            stats.Row(values.Any(x => x.Contains('→')) || coins != originalCoins,
                [original, label, .. values, Change(Number(originalCoins), Number(coins)), id]);
            if (boss && basis.Items.All(i => i == 0) && basis.Usage.All(u => u == 0) && basis.Rates.All(r => r == 0))
            {
                var orb = Gsd2EncounterPlan.BossOrb(seed, basis.Id, tier);
                if (orb.Item != 0)
                    drops.Row(true, original, label, "1", "Empty", SecondItem(orb.Usage, orb.Item, itemName),
                        "0x00 → 0x20", Change("0", Number(orb.Rate)), id);
            }
            for (int slot = 0; slot < basis.Items.Length; slot++)
            {
                byte item = basis.Items[slot], usage = basis.Usage[slot], rate = basis.Rates[slot];
                if (item == 0 || rate == 0) continue;
                // Legacy saves used the incoming monster's rarity stream.
                string key = rules.StoryProfiles ? basis.Id : opponent.Id;
                var result = plan.Roll(key, slot, item, usage, rate, rules.ShuffleEnemyDrops, rules.ShuffleDropRarity);
                result.Rate = ToranEncounterPlan.VariantRate(result.Rate, tier);
                drops.Row(result != (item, usage, rate), original, label, Number(slot + 1),
                    SecondItem(usage & 0x70, item, itemName), SecondItem(result.Usage & 0x70, result.Item, itemName),
                    Change($"0x{usage:X2}", $"0x{result.Usage:X2}"), Change(Number(rate), Number(result.Rate)), id);
            }
        }
        yield return stats;
        yield return drops;
    }
}
