using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Core.Treasure;
using static SuikodenRandomizer.AvatarPlugin.SpoilerCatalog;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class OpenWorldSpoiler
{
    private static string Item(int id) => Items[id].Name + " (#" + Number(id) + ")";
    internal static string ChestRoom(int bank, byte mask) =>
        ChestSites.Single(c => c.Bank == bank && c.Mask == mask).Room;

    private static string ChestLocation(int bank, byte mask)
    {
        if (!S1TreasureCatalog.TryGetChest(bank, mask, out var chest)) throw new InvalidOperationException("Unknown progression chest.");
        return $"{chest.AreaName} · {ChestRoom(bank, mask)}";
    }

    private bool IsStarter(int role) => role == _starters.First || role == _starters.Second;

    private static string Facing(int direction) => direction switch
    {
        0 => "down",
        1 => "up",
        2 => "left",
        3 => "right",
        _ => throw new InvalidOperationException("Unknown facing direction.")
    };

    private void LiberationProgression(StarsOfDestiny.Liberation.CampaignData story)
    {
        Start("progression", "Liberation Campaign", "Keys are permanent. Each shuffled key accompanies the ordinary reward. Defeat the Golden Hydra to win.",
            "Key item", "Location", "Chest", "Event table / event");
        var steps = story.Objectives.ToDictionary(x => x.Id);
        foreach (string key in story.StartingKeys) Row(true, story.KeyNames[key], "Toran secured", "Starting key", "Granted");
        foreach (var chest in story.Chests)
        {
            if (!story.Placements.TryGetValue(chest.ObjectiveId, out var key)) continue;
            var step = steps[chest.ObjectiveId];
            Row(true, story.KeyNames[key], step.Where, step.Title, $"{chest.AssetName} {chest.MapIndex} / {chest.EventIndex}");
        }
        End();
        Start("route", "One possible route", "Parallel objectives may be completed in another order. Optional objectives are included.",
            "Step", "Location", "Objective", "Reward or requirement");
        var simulation = new StarsOfDestiny.Liberation.Session(story, "spoiler");
        int order = 0;
        while (!simulation.Won)
        {
            var step = simulation.Available().OrderBy(x => x.Id == "hydra").First();
            string reward = step.Id == "paintings" ? "3, 2, 4, 1" : step.Optional ? "Optional" : step.Kind;
            if (step.Kind == "Chest")
            {
                var c = story.Chests.Single(x => x.ObjectiveId == step.Id);
                var ticket = simulation.BeginChest(c.AssetName, c.MapIndex, c.EventIndex, c.ItemId, c.CommandSha256);
                reward = simulation.FinishChest(ticket, StarsOfDestiny.Liberation.Outcome.Success).Message;
            }
            else if (step.IsEncounter)
                simulation.FinishEncounter(simulation.BeginEncounter(step.Id), StarsOfDestiny.Liberation.Outcome.Victory);
            else simulation.Complete(step.Id, StarsOfDestiny.Liberation.Outcome.Success, 3, 2, 4, 1);
            if (!simulation.Has(step.Id)) throw new InvalidOperationException("Cannot resolve " + step.Title);
            if (_pannu && step.Id == "dragon")
                Row(true, Number(++order), "Pannu Yakuta", "Capture the gate or defeat the garrison", "Army battle");
            Row(true, Number(++order), step.Where, step.Title, reward);
        }
        End();
    }

    private void Progression()
    {
        string layout = _seals.OriginalChests ? "This save keeps its original seal chests. " : "";
        string route = _seals.Travel == SealTravel.Progressive
            ? "Start on foot. The airship is only needed if your route takes you to a remote region."
            : "The boat and airship are available immediately.";
        string health = _seals.Guarded ? " Guardian HP is shown before HD difficulty and Suikoden Fix's Enemy HP multiplier." : "";
        Start("progression", "Progression", layout + "Collect all seven seals and speak to the old man at the Gregminster fountain to open the palace. " + route + " For Magician's Island, speak to Futch by Black in the east courtyard of Gregminster Castle. Talk to him in the island clearing to return." + health,
            "Reward", "Location", "How to collect");
        foreach (var (item, chest) in _seals.TravelKeys)
            Row(true, item, ChestLocation(chest.FlagIndex, chest.FlagMask), SealJourney.Purpose(item)!);
        if (_seals.EscapeTalismanChest is { } talisman)
            Row(true, LiberationSealPlan.EscapeTalisman, ChestLocation(talisman.FlagIndex, talisman.FlagMask),
                SealJourney.Purpose(LiberationSealPlan.EscapeTalisman)!);
        var seals = new SortedDictionary<int, (string Place, string Action)>();
        foreach (var (bank, mask, stars) in _seals.Chests)
        {
            seals.Add(stars, (ChestLocation(bank, mask), "Open the chest."));
        }
        var target = _seals.CourierChest;
        foreach (var keeper in ToranWorldSites.PlanKeepers(Seed, _seals, ToranWorldSites.PlanRecruits(Seed, _seals.FortressLayout)))
        {
            var (stars, favor) = _seals.Contact(keeper.Id);
            string action = favor switch
            {
                1 => $"Open the seal chest at {ChestLocation(target.FlagIndex, target.FlagMask)}, then talk to the courier's keeper.",
                2 => $"Defeat {Guardian()} beneath Toran Lake Castle, then talk to the keeper.",
                _ => "Talk to the keeper."
            };
            seals.Add(stars, (Spot(keeper.Village, keeper.Map, keeper.X, keeper.Y) + ", facing " + Facing(keeper.Facing), action));
        }
        string challenge = FormattableString.Invariant($"Walk north into the alcove at ({ToranWorldSites.FortressChallengeX}, {ToranWorldSites.FortressChallengeY}).");
        string fortress = LiberationSealPlan.FortressName + " / Interior";
        if (_seals.FortressSeal > 0) seals.Add(_seals.FortressSeal, (fortress, challenge));
        else if (_seals.Guarded)
            Row(true, "Optional boss", fortress, challenge + " " + GuardianDescription(ToranEncounterPlan.FortressStyle(Seed, 0), optionalFortress: true));
        foreach (var (stars, entry) in seals)
        {
            string action = entry.Action;
            if (_seals.Guarded) action += " " + GuardianDescription(stars);
            Row(true, LiberationSealPlan.Name(stars), entry.Place, action);
        }
        if (_treasure != null)
        {
            var extra = LiberationSealPlan.ExtraChest(_treasure.Seed);
            Row(true, "10 arrows", ChestLocation(extra.FlagIndex, extra.FlagMask), "Open the chest to collect this keepsake in Party Items.");
        }
        End();

        string GuardianDescription(int style, bool optionalFortress = false)
        {
            var guardian = optionalFortress
                ? ToranEncounterPlan.FortressGuardian(Seed, 0, _rules.ExpandedBossPool)
                : ToranEncounterPlan.Guardian(Seed, style, _rules.ExpandedBossPool);
            var actor = BattleBanks[guardian.Bank].Actor(ToranEncounterPlan.BossActorCode(guardian.Bank) - 1);
            var (low, high) = PreviewStrength(actor, _rules.BossDifficulty, stars: style);
            string adaptive = _rules.BossDifficulty?.Adaptive == true ? ", adaptive" : "";
            if (_rules.SevenSealsV8) adaptive += ", scales with seals collected";
            return $"Defeat the {guardian.Color} {actor.Name} (Lv. {Range(low.Level, high.Level)}, {Range(low.Stats[0], high.Stats[0])} base HP{adaptive}).";
        }
    }

    // Only the identity checks remapped by ToranDiscoveryRecruit and
    // ToranCastleRecruitRequirements can turn into these cycles. Work in
    // canonical roles, converting the required displayed identities once.
    private Dictionary<int, string> LocalConflicts(IReadOnlyDictionary<int, ToranWorldSites.RecruitSite> sites)
    {
        var warnings = new Dictionary<int, string>();
        if (!_seals.Guarded || _rules.RecruitmentMode == OpenWorldRecruitmentMode.FieldExchange) return warnings;
        var roles = _profile.RoleIds.ToDictionary(_profile.GetDonor);
        var requires = new Dictionary<int, int[]>
        {
            [51] = [roles[4]], // Rubi needs Kirkis. Early field offers bypass this check.
            [69] = [roles[70]], // Meese needs Maas on the roster.
            [71] = [roles[70], roles[69], roles[72], roles[5]], // Mace needs the four smiths in the party.
            [72] = [roles[70], roles[69], roles[5]], // Moose needs the three smiths in the party.
            [74] = [roles[21]] // Kreutz needs Humphrey in the party.
        };
        // Starters and early field invitations can satisfy the prerequisite
        // without its local scene. Prune every offer unlocked by those grants.
        var pending = requires.Keys.Where(role => sites[role].Late && !IsStarter(role)).ToHashSet();
        while (pending.RemoveWhere(role => !requires[role].Any(pending.Contains)) > 0) { }
        foreach (int role in pending)
        {
            int needed = requires[role].First(pending.Contains);
            string reason = requires[role].Contains(role)
                ? "The local quest requires this fighter " + (role == 69 ? "on the roster." : "in the active party.")
                : $"A local recruitment cycle blocks the route through {FighterAt(needed)}.";
            warnings[role] = reason + " Use the field invitation after seven seals.";
        }
        return warnings;
    }

    private void Recruits()
    {
        var sites = ToranWorldSites.PlanRecruits(Seed, _seals.FortressLayout).ToDictionary(site => site.Role);
        var conflicts = LocalConflicts(sites);
        string late = _story is null ? "seven seals" : "the final march";
        Start("recruits", "Recruits", $"The seed sets each field meeting's location and facing direction. Talk to the fighter to recruit them or come back later. After {late}, remaining local fighters also offer to join at their alternate locations. These offers never revive permanent losses.",
            "Original role", "Fighter in this seed", "Meeting point", "Availability");
        foreach (int role in _profile.RoleIds)
        {
            int donor = _profile.GetDonor(role);
            var site = sites[role];
            string field = Spot(site.Village, site.Map, site.X, site.Y) + ", facing " + Facing(site.Facing);
            if (conflicts.TryGetValue(role, out string? warning))
            {
                Row(true, CombatCatalog.Format(role), CombatCatalog.Format(donor),
                    $"Only after all seven seals · {field}", warning);
                continue;
            }
            string location = site.Late ? Meeting(role) + $"\nAt {late}, also at " + field : field;
            if (_seals.Guarded && !_seals.FortressLayout)
                foreach (var pirate in ToranWorldSites.FortressRecruits)
                    if (pirate.Role == role)
                        location = Spot(pirate.Village, pirate.Map, pirate.X, pirate.Y) + "\n" +
                            (site.Late ? $"At {late}, also at " : "Also at ") + field;
            Row(donor != role || IsStarter(role), CombatCatalog.Format(role), CombatCatalog.Format(donor),
                IsStarter(role) ? "Starting party" : location, IsStarter(role) ? "Already recruited" :
                    site.Late ? "Local encounter or alternate invitation" : "Field invitation");
        }
        End();
        if (!_rules.LevelOneStart) return;
        var fighters = Fighters.ToDictionary(f => f.Id);
        var profiles = OpenWorldRecruitStats.Assign(Seed, _rules.ShuffleRecruitStats);
        var independent = _rules.ShuffleRecruitStats && _rules.IndependentRecruitStats
            ? RecruitVariation.Independent(Seed, 1, CombatCatalog.NormalCombatIds) : null;
        var growth = _rules.ShuffleRecruitGrowth ? RecruitVariation.Growth(Seed, 1, CombatCatalog.NormalCombatIds) : null;
        Start("starter-stats", "Recruit stats", "Level-one stats before equipment. Growth shows whose natural level-up rates the fighter uses.",
            "Fighter", "Stats from", "Growth from", "HP", "STR", "DEX", "PROT", "SPD", "MAG", "LCK");
        foreach (var fighter in Fighters)
        {
            int id = fighter.Id;
            var source = fighters[profiles[id]];
            var columns = independent?[id];
            var values = columns is null ? source.Stats : columns.Select((who, index) => fighters[who].Stats[index]).ToArray();
            int rates = growth?[id] ?? id;
            Row(rates != id || (columns?.Any(who => who != id) ?? source.Id != id),
                [Name(id), columns is null ? Name(source.Id) : AttributeSources(1, columns, Name),
                Name(rates), .. StatChanges(fighter.Stats, values)]);
        }
        End();

        Start("kits", "Starting kits", "Values read from original to rolled. The shuffle leaves locked slots alone. The “Unlock character equipment and runes” option can allow compatible menu swaps. Supplies show the number of uses.",
            "Fighter", "Weapon level", "Rune", "Equipped gear", "Carried items");
        foreach (var fighter in Fighters)
        {
            var original = StartingBag(fighter);
            var kit = original.Clone();
            if (_rules.ShuffleRecruitEquipment)
                ToranRecruitRolls.Equipment(Seed, fighter.Id, kit, fighter.EquipmentMask, fighter.Sex, Armor, Retail);
            if (_rules.ShuffleRecruitItems)
                ToranRecruitRolls.Supplies(Seed, fighter.Id, kit, id => Items[id].Uses, _seals.ReusableTalisman, _rules.ExpandedRecruitItems);
            if (_seals.ReusableTalisman) ToranRecruitRolls.RemoveTalisman(kit, id => Items[id].Uses);
            byte rune = fighter.Rune;
            if (_rules.ShuffleRecruitRunes && !fighter.FixedRune)
                rune = ToranRecruitRolls.Rune(Seed, fighter.Id, rune, id => id != 13 || fighter.CanClone);
            int level = _rules.ShuffleRecruitWeaponLevels ? ToranRecruitRolls.WeaponLevel(Seed, fighter.Id) : 1;
            Row(level != 1 || rune != fighter.Rune || !original.Same(kit), Name(fighter.Id), Change("1", Number(level)),
                Change(Runes[fighter.Rune], Runes[rune]) + (fighter.FixedRune ? " (locked)" : ""),
                PocketChanges(original, kit, true), PocketChanges(original, kit, false));
        }
        End();
    }

    internal static string AttributeSources(int game, int[] sources, Func<int, string> name)
    {
        string[] labels = game == 1 ? ["HP", "STR", "DEX", "PROT", "SPD", "MAG", "LCK"] :
            ["HP", "POW", "MAG", "DEF", "MDEF", "AGI", "SPD", "LUK"];
        return string.Join("\n", labels.Select((label, i) => label + " · " + name(sources[i])));
    }

    internal static string PocketChanges(JoiningEquipmentInventory before, JoiningEquipmentInventory after, bool equipment)
    {
        var slots = new List<string>();
        for (int i = 0; i < after.Count; i++)
        {
            var slot = after.Items[i];
            if ((slot.Equipped != 0) != equipment) continue;
            string original = i < before.Count ? Describe(before.Items[i]) : "Empty";
            slots.Add(Change(original, Describe(slot)) + ((slot.Equipped & 128) != 0 ? " (locked)" : ""));
        }
        return slots.Count == 0 ? "None" : string.Join("\n", slots);

        static string Describe(JoiningEquipmentItem item) =>
            Item(item.Id) + (item.Equipped == 0 && item.Data > 0 ? $" ×{item.Data}" : "");
    }

    private void Chests()
    {
        Start("chests", "Chests", (_story is null ? "Party Items replace spare Medicine. " : "Shuffled keys are listed under Liberation Campaign. ") +
            "Alternate rooms can share a collection flag. Open World replaces the Blinking Mirror, Flowing Water Cane and unused headquarters items with supplies, gear, orbs and rune pieces. Chest shuffle also rolls six Potch payouts and two XP payouts. With shuffle off, special items have fixed replacements and all eight payouts keep their original Potch amounts.",
            "Area", "Room and tile", "Collection flag", "Original reward", "Seed reward", "Destination");
        var plan = _story is null ? _seals.Rewards(_treasure) : OpenWorldChestPlan.Liberation(_treasure);
        foreach (var chest in S1TreasureCatalog.Chests)
        {
            var item = plan.InventoryItem(chest);
            string reward = item.HasValue ? Item(item.Value) : plan.PartyItems(chest)!;
            Row(item != chest.OriginalItemId, chest.AreaName, ChestRoom(chest.FlagIndex, chest.FlagMask),
                $"{chest.FlagIndex} / 0x{chest.FlagMask:X2}", Item(chest.OriginalItemId), reward, item.HasValue ? "Inventory" : "Party Items");
        }
        Row(true, Village("vc3"), "vc3 · map 32 (23, 16)", "16 / 0x20", Item(OpenWorldChestPlan.VaultItem), Item(plan.VaultReward), "Inventory");
        foreach (var chest in OpenWorldPayoutChest.All)
        {
            bool xp = chest.IsExperience(_treasure?.Seed);
            int payout = chest.Reward(_treasure?.Seed);
            string room = $"{chest.Village} · map {chest.Map} ({chest.X}, {chest.Y})";
            if (chest.Village == "va2") room += chest.Y == 14 ? " / vz2 · map 9 (34, 15)" : " / vz2 · map 9 (34, 19)";
            Row(xp || payout != chest.OriginalAmount, Village(chest.Village), room,
                $"{chest.FlagIndex} / 0x{chest.FlagMask:X2}", Number(chest.OriginalAmount) + " Potch",
                Number(payout) + (xp ? " XP" : " Potch"), xp ? "Each living active fighter" : "Party funds");
        }
        End();
    }

    private void Shops()
    {
        string layouts = _seals.Guarded
            ? " Counters marked alternate belong to other story layouts. Use normal counters to plan your route."
            : " Counter IDs distinguish alternate town layouts.";
        Start("shops", "Shops", "Prices are in Potch. The normal price belongs to the item on sale after stock shuffling." + layouts,
            "Town", "Counter", "Slot", "Original stock", "On sale", "Normal price", "Seed price");
        var plan = new OpenWorldShopPlan(Seed, variety: _seals.Guarded, reusableTalisman: _seals.ReusableTalisman,
            normalGearPool: _rules.SevenSealsV7 && _seals.Guarded);
        foreach (var shelf in OpenWorldShopPlan.OriginalShops())
        {
            var stock = plan.Stock(shelf.Stock, shelf.Index, _rules.ShuffleItemShops, _rules.ShuffleEquipmentShops);
            string type = OpenWorldShopPlan.IsRetailEquipment(shelf.Stock[0]) ? "Equipment" : "Items";
            string layout = _seals.Guarded && OpenWorldShopPlan.Alternate(shelf) ? " (alternate)" : "";
            for (int i = 0; i < stock.Length; i++)
            {
                byte id = stock[i];
                int price = Items[id].Price;
                int quote = _rules.ShufflePrices ? plan.PurchasePrice(id, price, shelf.Index) : price;
                Row(id != shelf.Stock[i] || quote != price, Village(shelf.VillageId),
                    $"{type} · {shelf.VillageId}/{shelf.Counter}{layout}", Number(i + 1), Item(shelf.Stock[i]), Item(id), Number(price), Number(quote));
            }
        }
        End();
    }
}
