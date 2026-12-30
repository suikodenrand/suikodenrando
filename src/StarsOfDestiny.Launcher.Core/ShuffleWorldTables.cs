using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;
using Strength = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Strength;

namespace StarsOfDestiny.Launcher.Core;

internal static partial class ShuffleWorldTables
{
    internal static IEnumerable<ShuffleSection> Build(int game, string seed, OpenWorldOptions options,
        Func<int, int, string?>? itemName, Func<int, int, int?>? itemValue = null,
        ShuffleBattleData? battles = null, Func<int, string?>? name = null, ShuffleShopData? shops = null)
    {
        if (game == 1)
        {
            yield return Shops(seed, options);
            foreach (var section in Battles(seed, options)) yield return section;
        }
        else if (game == 2)
        {
            yield return SecondShops(seed, options, itemName, itemValue, shops, name);
            if (battles is not null)
            {
                foreach (var section in SecondBattleRows(seed, options, battles, name, itemName)) yield return section;
                yield break;
            }
            yield return SecondBosses(seed, options);
            yield return SecondEncounters(seed, options);
            yield return SecondDrops(seed, options, itemName);
        }
        else throw new ArgumentOutOfRangeException(nameof(game));
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string On(bool enabled) => enabled ? "on" : "off";
    private static string Change(string before, string after) => before == after ? before : before + " → " + after;
    private static string Item(int id) => $"{Items[id].Name} (#{id})";
    private static string MonsterLabel(int id) => $"M{id:D3} · {Monsters[id].Name}";
    private static string StatsLabel(OpenWorldOptions options, bool boss) => options.UsesProfileStats
        ? options.Difficulty.ToString() + (options.WiderStats ? " (wider ranges)" : "")
        : On(boss ? options.ShuffleBossStats : options.ShuffleEnemyStats);

    private static ShuffleSection Shops(string seed, OpenWorldOptions options)
    {
        var table = new ShuffleSection("shops", "Shops",
            $"Item stock {On(options.ShuffleItemShops)} · Equipment stock {On(options.ShuffleEquipmentShops)} · Prices {On(options.ShufflePrices)}. " +
            "Both prices are for the item on sale, in potch. Counters can differ between story visits.",
            "Town", "Counter", "Slot", "Original stock", "On sale", "Normal price", "Seed price");
        var plan = new OpenWorldShopPlan(seed, openWorld: false);
        foreach (var counter in OpenWorldShopPlan.OriginalShops())
        {
            var stock = plan.Stock(counter.Stock, counter.Index, options.ShuffleItemShops, options.ShuffleEquipmentShops);
            var type = OpenWorldShopPlan.IsRetailEquipment(counter.Stock[0]) ? "Equipment" : "Items";
            for (int i = 0; i < stock.Length; i++)
            {
                var id = stock[i];
                int price = Items[id].Price;
                int quote = options.ShufflePrices ? plan.PurchasePrice(id, price, counter.Index) : price;
                table.Row(id != counter.Stock[i] || quote != price, Village(counter.VillageId),
                    $"{type} · {counter.VillageId}/{counter.Counter}", Number(i + 1),
                    Item(counter.Stock[i]), Item(id), Number(price), Number(quote));
            }
        }
        return table;
    }

    private static IEnumerable<ShuffleSection> Battles(string seed, OpenWorldOptions options)
    {
        var bosses = new ShuffleSection("bosses", "Bosses",
            $"Boss shuffle {On(options.ShuffleBosses)} · Stats {StatsLabel(options, true)}. Scripted encounters can keep their original lineup.",
            "Area", "Original group", "Seed group", "Selection", "Original → seed formation");
        var battles = new ShuffleSection("battles", "Encounters",
            $"Enemy shuffle {On(options.ShuffleEnemies)} · Stats {StatsLabel(options, false)}. " +
            "M numbers identify original stat and drop slots. The game selects the formation at battle time.",
            bosses.Headers);
        var byId = Banks.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var appearances = new Dictionary<(int Slot, bool Boss, bool Vary, int Attack, Tier Tier), SortedSet<string>>();
        foreach (var bank in Banks)
        {
            for (int row = 0; row < bank.Rows.Length; row++)
            {
                var group = bank.Formation(row);
                var original = ToranEncounterPlan.Layout(group.Codes);
                var choice = group.Regular
                    ? options.ShuffleEnemies && group.Ordinary
                        ? ToranEncounterPlan.Regular(seed, bank.Id, bank.Actor(0).Id, group.Id, original.Shape, options.MixedFormations) : null
                    : ToranEncounterPlan.SelectBoss(options, seed, bank.Id, modern: false);
                var target = choice.HasValue ? byId[choice.Value.Bank] : bank;
                int selected = choice?.Row ?? row;
                var lineup = target.Formation(selected);
                var donor = ToranEncounterPlan.Layout(lineup.Codes);
                var difficulty = group.Regular ? options.EnemyDifficulty : options.BossDifficulty;
                int phases = !group.Regular && row == 0 ? ToranEncounterPlan.ScriptedBossForms(bank.Id) : 0;
                bool vary = ToranEncounterPlan.VaryStats(options, group.Regular, bank.Id) &&
                    (difficulty is null || group.Ordinary && lineup.Ordinary ||
                        phases > 0 && options.StoryProfiles && options.UsesProfileStats);
                var before = original.Members.Select(code => MonsterLabel(bank.Actors[code - 1]) + " ×" + Number(group.Codes.Count(c => c == code)));
                var after = new List<string>();
                bool variant = false;
                foreach (byte member in donor.Members)
                {
                    int index = member - 1;
                    int basis = bank.Actors[ToranEncounterPlan.SourceSlot(original, donor, index)];
                    var tier = FirstTier(options, seed, bank, row, target.Actor(index).Id);
                    variant |= tier != Tier.Ordinary;
                    var trait = ToranEncounterPlan.AbilityFor(options.VariantAbilities, tier, seed, false, bank.Id,
                        row, target.Actor(index).Id, original.Members.Min(id => bank.Actor(id - 1).Level),
                        !group.Regular, group.Codes.Count(id => id != 0) > 1);
                    string name = TraitName(target.Actor(index).Name, tier, trait);
                    var key = (basis, !group.Regular, vary, options.UsesProfileStats ? target.Actors[index] : basis, tier);
                    if (!appearances.TryGetValue(key, out var names)) appearances.Add(key, names = new(StringComparer.Ordinal));
                    names.Add(name);
                    string count = " ×" + Number(lineup.Codes.Count(code => code == member));
                    after.Add(name + count + (choice.HasValue ? $" (M{basis:D3})" : ""));
                }
                // Secondary definitions are not additional members of the opening party.
                for (int phase = 1; phase < phases; phase++)
                {
                    int id = bank.Actors[phase];
                    appearances.Add((id, true, vary, id, Tier.Ordinary),
                        new(StringComparer.Ordinal) { bank.Actor(phase).Name + " (scripted form)" });
                }
                var table = !group.Regular && ToranEncounterPlan.IsStatBoss(bank.Id) ? bosses : battles;
                string status = choice.HasValue ? "Shuffled"
                    : group.Regular && group.Ordinary ? options.ShuffleEnemies ? "No compatible group" : "Off"
                    : ToranEncounterPlan.IsCompatibleBoss(bank.Id, options.MoreBosses) ? "Off" : "Scripted";
                if (vary) status += options.UsesProfileStats ? " · " + StatsLabel(options, !group.Regular)
                    : difficulty?.Adaptive == true ? " · adaptive stats" : " · seeded stats";
                table.Row(choice.HasValue || vary || variant, BattleArea(bank.Id), string.Join("\n", before), string.Join("\n", after),
                    status, Change($"{bank.Id}[{row}]", $"{target.Id}[{selected}]"));
            }
        }
        yield return bosses;
        yield return battles;

        var stats = new ShuffleSection("foes", "Enemy stats",
            "Each row follows the original slot. Adaptive ranges use living party medians from 1 to 99. HP is shown before HD difficulty and external multipliers.",
            "Slot and original", "Appears as", "Level", "Base HP", "STR", "DEX", "PROT", "SPD", "MAG", "LCK", "Native ID");
        foreach (var ((id, boss, vary, attack, tier), names) in appearances.OrderBy(x => x.Key.Slot).ThenBy(x => x.Key.Boss).ThenBy(x => x.Key.Vary))
        {
            var actor = Monsters[id];
            var opponent = Monsters[attack];
            var values = Stats(seed, options, actor.Id, (byte)actor.Level, actor.Stats, opponent.Stats, boss, vary, tier,
                false, !boss && attack != id ? opponent.Id : null, (byte)opponent.Level);
            var label = string.Join(", ", names) + (vary && !options.UsesProfileStats &&
                (boss ? options.BossDifficulty : options.EnemyDifficulty)?.Adaptive == true ? " (adaptive)" : "");
            stats.Row(values.Any(v => v.Contains('→')), [MonsterLabel(id), label, .. values, actor.Id]);
        }
        yield return stats;

        var drops = new ShuffleSection("drops", "Drops",
            $"Item shuffle {On(options.ShuffleEnemyDrops)} · Chance shuffle {On(options.ShuffleDropRarity)}. " +
            "The game picks one of three slots, then checks its rate. The listed percentage applies when that slot is picked. " +
            (options.Variants(false) || options.Variants(true) ? "Veterans and elites improve slots rated 1–5% after any rarity shuffle." : ""),
            "Slot and original", "Appears as", "Drop slot", "Original item", "Seed item", "Chance", "Native ID");
        var plan = new OpenWorldDropPlan(seed);
        for (int id = 0; id < Monsters.Length; id++)
        {
            var actor = Monsters[id];
            byte[] rolled = (byte[])actor.Drops.Clone();
            plan.Apply(actor.Id, rolled, options.ShuffleEnemyDrops, options.ShuffleDropRarity);
            var uses = appearances.Where(x => x.Key.Slot == id).ToLookup(x => x.Key.Tier);
            foreach (var tier in uses.Select(x => x.Key).DefaultIfEmpty(Tier.Ordinary))
            {
                var names = uses[tier].SelectMany(x => x.Value).Distinct(StringComparer.Ordinal);
                string label = string.Join(", ", names.DefaultIfEmpty("Secondary form"));
                var pairs = (byte[])rolled.Clone();
                ToranEncounterPlan.FirstVariantDrops(seed, actor.Id, pairs, tier, true);
                for (int i = 0; i < pairs.Length; i += 2)
                {
                    if (pairs[i] == 0) continue;
                    int rate = pairs[i + 1];
                    drops.Row(pairs[i] != actor.Drops[i] || rate != actor.Drops[i + 1],
                        MonsterLabel(id), label, Number(i / 2 + 1), actor.Drops[i] == 0 ? "Empty" : Item(actor.Drops[i]), Item(pairs[i]),
                        Change(actor.Drops[i + 1] + "%", rate + "%"), actor.Id);
                }
            }
        }
        yield return drops;
    }

    // A single preview for both engines. Include the actual attacker even if
    // profiles leave the slot's HP, level and defenses completely unchanged.
    private static string[] Stats(string seed, OpenWorldOptions options, string id, byte level, ushort[] stats,
        ushort[] attacker, bool boss, bool vary, Tier tier, bool second, string? replacement = null, byte nativeLevel = 0)
    {
        var difficulty = boss ? options.BossDifficulty : options.EnemyDifficulty;
        Strength At(int median)
        {
            Strength strength = new(level, (ushort[])stats.Clone());
            if (vary && options.UsesProfileStats)
                strength = second
                    ? ToranEncounterPlan.SecondProfile(options, seed, id, level, stats[0], stats[1..], boss, median)
                    : ToranEncounterPlan.CampaignStrength(options, seed, id, level, stats, 0, difficulty, median, false, 0);
            else if (vary && difficulty is null)
            {
                var legacy = second ? Gsd2EncounterPlan.Stats(seed, id) : ToranEncounterPlan.StatRoll(seed, id);
                for (int i = 0; i < stats.Length; i++) strength.Stats[i] = ToranEncounterPlan.Stat(stats[i], legacy[i]);
            }
            else if (vary && difficulty is not null)
            {
                var rolls = ToranEncounterPlan.StoryRoll(seed, id, second);
                int? active = difficulty.Adaptive ? median : null;
                var range = difficulty.StatsFor(active);
                strength = new(ToranEncounterPlan.StoryLevel(difficulty, active, level, boss, rolls[0]), strength.Stats);
                for (int i = 0; i < stats.Length; i++)
                    strength.Stats[i] = ToranEncounterPlan.StoryStat(stats[i], range, rolls[i + 1], hp: i == 0);
            }
            if (replacement is not null && nativeLevel is >= 1 and <= 99 && ToranEncounterPlan.RegionalShuffle(options))
                strength = new(strength.Level, ToranEncounterPlan.SpeciesStats(options, seed, replacement, nativeLevel,
                    strength.Level, attacker[0], attacker[1..], second, boss, median));
            else if (options.UsesProfileStats)
            {
                strength.Stats[1] = attacker[1];
                strength.Stats[second ? 2 : 5] = attacker[second ? 2 : 5];
            }
            if (vary && !boss)
            {
                var boost = ToranEncounterPlan.EnemyBonuses(options, seed, replacement ?? id, boss, second);
                if (second)
                    strength.Stats[0] = boost.Apply(strength.Stats[0], strength.Stats.AsSpan(1), strength.Level);
                else if (boost != default)
                    for (int i = 0; i < strength.Stats.Length; i++)
                        strength.Stats[i] = boost.FirstStat(strength.Stats[i], i, strength.Level);
            }
            return TierStrength(options, strength, tier, boss, options.ScalesEndgameBosses && median > OpenWorldOptions.EndgameLevel, second);
        }
        static string Cell(int original, int low, int high) =>
            Change(Number(original), low == high ? Number(low) : $"{low}–{high}");
        var low = At(1);
        var high = At(99);
        return [Cell(level, low.Level, high.Level), .. stats.Select((v, i) => Cell(v, low.Stats[i], high.Stats[i]))];
    }

    private static string SecondItem(int kind, int number, Func<int, int, string?>? name)
    {
        string key = $"[{kind}/{number}]";
        string? label = name?.Invoke(kind, number);
        return string.IsNullOrWhiteSpace(label) ? key : $"{label} {key}";
    }

    private static ShuffleSection SecondShops(string seed, OpenWorldOptions options,
        Func<int, int, string?>? name, Func<int, int, int?>? value, ShuffleShopData? shops, Func<int, string?>? text)
    {
        // Stock toggles apply to the shop type. Each individual product still uses its own
        // category, including equipment sold by an item shop.
        var plan = new Gsd2ShopPlan(seed);
        string pricing = options.ShufflePrices
            ? "Eligible purchases use 65–145% of the normal quote."
            : "Purchase prices stay native.";
        string summary = $"Item shops {On(options.ShuffleItemShops)} · Equipment shops {On(options.ShuffleEquipmentShops)} · Prices {On(options.ShufflePrices)}. ";
        // G2_item_value converts units of ten potch to the amount used
        // by SDUriOpen and SDUriOk. Never report the raw OVIT field as a price.
        int? Quote(byte type, int item) => type <= 6 ? value?.Invoke(type << 4, item) * 10 : null;
        string Result(byte type, int item)
        {
            string label = SecondItem(type << 4, item, name);
            return Quote(type, item) is int price ? $"{label} · {price} base potch" : label;
        }
        if (shops is not null)
        {
            var shelves = new ShuffleSection("shops", "Shops", summary +
                "Lists are local to a map. The story determines which counter opens and when rare finds appear. " +
                "Rune counters keep their original stock and prices. Unconfirmed lists show possibilities only. " +
                "Prices are for the product on sale, in potch. " + pricing,
                "Town / map", "List", "Shelf", "Original product", "Shop", "Seed product", "Normal price", "Seed price");
            foreach (var shop in shops.Counters.OrderBy(s => s.Town, StringComparer.Ordinal))
            {
                string area = text?.Invoke(shop.NameId) is { } label ? $"{label} · {shop.Town}" : shop.Town;
                AddItems(shop.Regular, "Regular");
                AddItems(shop.Rare, "Possible rare find");
                void AddItems(ShuffleShopData.Product[] items, string shelf)
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        var (type, item) = items[i];
                        string original = SecondItem(type << 4, item, name);
                        string slot = $"{shelf} {i + 1}";
                        byte target = plan.Merchandise(type, item);
                        byte atItem = options.ShuffleItemShops ? target : item;
                        byte atEquipment = options.ShuffleEquipmentShops ? target : item;
                        if (shop.Vendors.Length == 0)
                        {
                            string conditional = atItem == atEquipment ? $"If a regular shop opens · {Result(type, atItem)}" :
                                $"If item shop · {Result(type, atItem)}\nIf equipment shop · {Result(type, atEquipment)}";
                            shelves.Row(false, area, Number(shop.Index), slot,
                                original, "Unconfirmed", conditional, "—", "—");
                        }
                        foreach (var vendor in shop.Vendors)
                        {
                            byte sold = vendor.Kind switch
                            {
                                ShuffleShopData.ShopKind.Item => atItem,
                                ShuffleShopData.ShopKind.Equipment => atEquipment,
                                _ => item
                            };
                            int? normal = Quote(type, sold);
                            int? price = vendor.Kind != ShuffleShopData.ShopKind.Rune && options.ShufflePrices && normal.HasValue
                                ? (int)plan.Price(vendor.Key, type, sold, (uint)normal.Value) : normal;
                            shelves.Row(sold != item || price != normal, area, Number(shop.Index), slot, original,
                                $"{vendor.Kind} · {vendor.Number}", SecondItem(type << 4, sold, name),
                                normal.HasValue ? Number(normal.Value) : "—", price.HasValue ? Number(price.Value) : "—");
                        }
                    }
                }
            }
            return shelves;
        }
        var table = new ShuffleSection("shops", "Shops", summary +
            "Town stock data is missing or unsupported. Look up eligible products by shop type. " + pricing,
            "Original product", "At an item shop", "At an equipment shop");
        foreach (var (type, item) in Gsd2ShopPlan.EligibleGoods())
        {
            byte target = plan.Merchandise(type, item);
            byte atItem = options.ShuffleItemShops ? target : item;
            byte atEquipment = options.ShuffleEquipmentShops ? target : item;
            table.Row(atItem != item || atEquipment != item, SecondItem(type << 4, item, name),
                Result(type, atItem), Result(type, atEquipment));
        }
        return table;
    }

    // Use the same difficulty checks whether the report has local battle data or only the formation list.
    private static bool ProfileChangesStats(OpenWorldOptions rules, bool boss) =>
        rules.Difficulty != SevenSealsDifficulty.Original || rules.WiderStats || (boss && rules.ScalesEndgameBosses);

    private static ShuffleSection SecondBosses(string seed, OpenWorldOptions options)
    {
        var table = new ShuffleSection("bosses", "Bosses",
            $"Boss shuffle {On(options.ShuffleBosses)} · Stats {StatsLabel(options, true)}. " +
            "Unverified local battle data. These are planned opponents. Actual stats and variants require a matching installation.",
            "Original encounter", "Seed encounter", "Stat changes", "Original → seed ID");
        string Label(string bank) => bank switch
        {
            "boss_dor" => "Bone Dragon",
            "boss_gol" => "Stone Golem",
            "boss_hap1" => "Harpy",
            Gsd2EncounterPlan.AdditionalBoss => "Golden Wolf",
            "boss_rat" => "Pest Rat",
            "boss_ryo" => "Double Head",
            "boss_gor" => "Gordeau and Matilda Knights",
            "boss_ki1" => "Mist Shade",
            "boss_nik" => "Abomination",
            "boss_las" => "Final battle",
            _ => bank
        };
        var pool = options.StoryProfiles ? Gsd2EncounterPlan.ExpandedBossBanks : Gsd2EncounterPlan.BossBanks;
        bool scale = options.UsesProfileStats ? ProfileChangesStats(options, true) : options.ShuffleBossStats;
        foreach (string bank in pool.Concat(["boss_gor", "boss_ki1", "boss_nik", "boss_las"]))
        {
            string selected = options.ShuffleBosses && Gsd2EncounterPlan.IsShuffleBoss(bank, options.MoreBosses)
                ? Gsd2EncounterPlan.Boss(seed, bank, options.MoreBosses).Bank : bank;
            bool vary = scale && (options.BossDifficulty is null
                ? Gsd2EncounterPlan.IsStatBoss(bank)
                : Gsd2EncounterPlan.StoryBossCallbacks(bank, options.StoryProfiles).Start != 0 &&
                    Gsd2EncounterPlan.StoryBossCallbacks(selected, options.StoryProfiles).Start != 0);
            table.Row(selected != bank || vary, Label(bank), Label(selected),
                vary ? options.UsesProfileStats ? StatsLabel(options, true) : options.BossDifficulty?.Adaptive == true ? "Adaptive" : "Seeded"
                    : scale ? "Scripted" : options.UsesProfileStats ? "Original" : "Off",
                Change(bank, selected));
        }
        return table;
    }

    private static ShuffleSection SecondEncounters(string seed, OpenWorldOptions options)
    {
        static string Formation(string bank, int row) => bank switch
        {
            "vb08_00" or "vb17_00" or "vb17_01" => $"North Swallow Pass · {bank}[{row}]",
            _ => $"{bank}[{row}]"
        };
        var table = new ShuffleSection("battles", "Encounters",
            $"Enemy shuffle {On(options.ShuffleEnemies)} · Stats {StatsLabel(options, false)}. " +
            "The game picks a row at battle time. Each row shows its planned replacement, using zero-based formation IDs. " +
            "Group sizes count enemies of each species. Individual enemies and final stats require native battle data.",
            "Original formation", "Seed formation", "Group sizes", "Selection", "Stats");
        bool vary = options.UsesProfileStats ? ProfileChangesStats(options, false) : options.ShuffleEnemyStats;
        foreach (var (bank, first, shapes) in Gsd2EncounterPlan.RegularBanks)
        {
            var rows = shapes.Split(' ');
            for (int i = 0; i < rows.Length; i++)
            {
                string shape = rows[i];
                if (shape == "-") continue;
                var target = options.ShuffleEnemies ? Gsd2EncounterPlan.Regular(seed, bank, first, i, shape, options.MixedFormations) : null;
                string original = Formation(bank, i);
                string result = target is { } donor ? Formation(donor.Bank, donor.Row) : original;
                string status = target.HasValue ? "Shuffled" : options.ShuffleEnemies ? "No compatible group" : "Off";
                string stats = options.UsesProfileStats ? StatsLabel(options, false) :
                    !options.ShuffleEnemyStats ? "Off" : options.EnemyDifficulty?.Adaptive == true ? "Adaptive" : "Seeded";
                string shapeAfter = target is { } picked ? Gsd2EncounterPlan.RegularBanks.Single(x => x.Bank == picked.Bank).Shapes.Split(' ')[picked.Row] : shape;
                string groups = string.Join(" + ", shape.ToCharArray());
                string replacement = string.Join(" + ", shapeAfter.ToCharArray());
                // Without the game files we only know multiplicities. Report
                // both possibilities if distinct levels could require a retry.
                if (options.MixedFormations && ToranEncounterPlan.RegionalShuffle(options) && shape != shapeAfter &&
                    shape.Length > 1 && !Gsd2EncounterPlan.KeepsLevels(new(shape, Enumerable.Range(1, shape.Length)
                        .Select(code => (byte)code).ToArray()), shapeAfter, code => code))
                {
                    var fallback = Gsd2EncounterPlan.Regular(seed, bank, first, i, shape);
                    result += " or " + (fallback is { } other ? Formation(other.Bank, other.Row) : "another compatible group");
                    status = "Depends on original levels. Load game data for the exact group.";
                    replacement += " or " + (fallback.HasValue ? groups : "a different grouping");
                }
                table.Row(result != original || vary, original, result,
                    Change(groups, replacement), status, stats);
            }
        }
        return table;
    }

    private static ShuffleSection SecondDrops(string seed, OpenWorldOptions options, Func<int, int, string?>? name)
    {
        var table = new ShuffleSection("drops", "Drops",
            $"Item shuffle {On(options.ShuffleEnemyDrops)} · Chance shuffle {On(options.ShuffleDropRarity)}. " +
            "These replacements apply to chance drops. Guaranteed rewards stay unchanged. " +
            "Exact rates and monster assignments need the native monster and drop slot. The use byte distinguishes stacks and unidentified goods.",
            "Original item", "Use byte", "Seed item", "Seed use byte");
        var plan = new Gsd2DropPlan(seed);
        foreach (var original in Gsd2DropPlan.EligibleDrops())
        {
            var result = options.ShuffleEnemyDrops ? plan.Replacement(original.Item, original.Usage) : original;
            table.Row(result != original, SecondItem(original.Usage & 0x70, original.Item, name), $"0x{original.Usage:X2}",
                SecondItem(result.Usage & 0x70, result.Item, name), $"0x{result.Usage:X2}");
        }
        return table;
    }
}
