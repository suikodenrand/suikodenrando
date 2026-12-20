using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.OpenWorld;

namespace SuikodenRandomizer.AvatarPlugin;

// These functions operate on detached inventories, so previews and native
// New Game initialization consume exactly the same per-fighter rolls.
internal static class ToranRecruitRolls
{
    // Item table indices in the supported S1 game. The five supply records are
    // Medicine, Antitoxin, Needle, Mega Medicine and Escape Talisman.
    private static readonly ushort[] SupplyIds = { 25, 26, 71, 72, 73 };
    // The optional pool also includes the five ordinary elemental Rune Pieces.
    // These are loose inventory goods, never embedded weapon or story runes.
    private static readonly ushort[] ExpandedSupplyIds = { 25, 26, 71, 72, 73, 57, 58, 59, 60, 61 };

    internal static byte WeaponLevel(string seed, int fighterId) =>
        (byte)(1 + new OpenWorldRecruitRoll(seed, fighterId, "weapon").Next(16));

    internal static byte Rune(string seed, int fighterId, byte original, Func<byte, bool> compatible)
    {
        var candidates = new List<byte>();
        // 8-12 use character-specific attack animations.
        for (byte id = 2; id <= 31; id++)
            if (id is < 8 or > 12 && compatible(id)) candidates.Add(id);
        if (candidates.Count == 0) return original;
        return candidates[new OpenWorldRecruitRoll(seed, fighterId, "rune").Next(candidates.Count)];
    }

    internal static JoiningEquipmentCatalogEntry[] Retail(IReadOnlyDictionary<ushort, JoiningEquipmentCatalogEntry> gear) =>
        gear.Values.Where(row => row.IsArmor && OpenWorldShopPlan.IsRetailEquipment(row.Id))
            .OrderBy(row => row.Id).ToArray();

    internal static void Equipment(string seed, int fighterId, JoiningEquipmentInventory bag, byte allowedMask, byte sex,
        IReadOnlyDictionary<ushort, JoiningEquipmentCatalogEntry> gear, JoiningEquipmentCatalogEntry[] retail)
    {
        var roll = new OpenWorldRecruitRoll(seed, fighterId, "equipment");
        for (int pocket = 0; pocket < bag.Count; pocket++)
        {
            var item = bag.Items[pocket];
            if ((item.Equipped & 0x80) != 0 || !gear.TryGetValue(item.Id, out var old) || !old.IsArmor) continue;
            var candidates = retail.Where(row => (row.Type & 0xe0) == (old.Type & 0xe0) && row.Category == old.Category &&
                row.Compatible(allowedMask, sex)).ToArray();
            if (candidates.Length == 0) continue;
            item.Id = candidates[roll.Next(candidates.Length)].Id;
            item.Data = 0;
        }
    }

    internal static void RemoveTalisman(JoiningEquipmentInventory bag, Func<ushort, byte> uses)
    {
        for (int pocket = 0; pocket < bag.Count; pocket++)
        {
            var item = bag.Items[pocket];
            if (item.Id != 73) continue;
            item.Id = 72;
            item.Data = uses(72);
        }
    }

    // MatchRole bags are assembled at join time. A preview can report the first
    // draw without assuming the role has an eligible pocket.
    internal static ushort FirstSupply(string seed, int fighterId, bool expanded) =>
        DrawSupply(new OpenWorldRecruitRoll(seed, fighterId, expanded ? "items-expanded" : "items"), expanded);

    private static ushort DrawSupply(OpenWorldRecruitRoll roll, bool expanded)
    {
        var pool = expanded ? ExpandedSupplyIds : SupplyIds;
        return pool[roll.Next(pool.Length)];
    }

    internal static void Supplies(string seed, int fighterId, JoiningEquipmentInventory bag, Func<ushort, byte> uses,
        bool reusableTalisman = false, bool expanded = false)
    {
        var roll = new OpenWorldRecruitRoll(seed, fighterId, expanded ? "items-expanded" : "items");
        bool hasSupplies = false;
        for (int pocket = 0; pocket < bag.Count; pocket++)
        {
            var item = bag.Items[pocket];
            if (item.Equipped != 0 || Array.IndexOf(SupplyIds, item.Id) < 0) continue;
            GiveSupply(item);
            hasSupplies = true;
        }
        // Most native recruits carry just their armor. Add one usable stack when
        // space permits, using the same nine-pocket bound as G_item_c.add_item.
        if (!hasSupplies && bag.Count < 9)
        {
            GiveSupply(bag.Items[bag.Count]);
            bag.Count++;
        }

        void GiveSupply(JoiningEquipmentItem item)
        {
            ushort id = DrawSupply(roll, expanded);
            if (reusableTalisman && id == 73) id = 72;
            item.Id = id;
            item.Equipped = 0;
            item.Data = uses(id);
        }
    }
}
