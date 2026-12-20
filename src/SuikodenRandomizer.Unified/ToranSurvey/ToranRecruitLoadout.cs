extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranRecruitLoadout
{
    private static IntPtr _itemTable;
    private static IReadOnlyDictionary<ushort, JoiningEquipmentCatalogEntry>? _gear;
    private static JoiningEquipmentCatalogEntry[] _retailGear = Array.Empty<JoiningEquipmentCatalogEntry>();

    // The caller owns the fresh-campaign base transaction. Never apply on restore
    // or on a subsequent party exchange: all fields written here are native save data.
    internal static void Apply(OpenWorldOptions options, string seed, int fighterId, GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target, bool reusableTalisman = false)
    {
        if (!options.LevelOneStart || !CombatCatalog.IsNormalCombat(fighterId)) return;
        ApplyTraits(options, seed, fighterId, donor, target, startWeaponAtOne: true);
        ApplyInventory(options, seed, fighterId, donor, target, reusableTalisman);
    }

    internal static void ApplyTraits(OpenWorldOptions options, string seed, int fighterId, GSD1.PLAYER_DATA donor,
        GSD1.PLAYER_BASE target, bool startWeaponAtOne)
    {
        if ((options.ShuffleRecruitWeaponLevels || startWeaponAtOne) && target.buki_data.level is >= 1 and <= 16)
            target.buki_data.level = options.ShuffleRecruitWeaponLevels
                ? ToranRecruitRolls.WeaponLevel(seed, fighterId) : (byte)1;

        if (options.ShuffleRecruitRunes)
            RollRune(seed, fighterId, donor, target);
    }

    internal static void ApplyInventory(OpenWorldOptions options, string seed, int fighterId, GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target, bool reusableTalisman = false)
    {
        if (!options.ShuffleRecruitEquipment && !options.ShuffleRecruitItems && !reusableTalisman) return;
        var bag = JoiningEquipmentNative.Capture(target);
        if (options.ShuffleRecruitEquipment)
            RollEquipment(seed, fighterId, bag, donor);
        if (options.ShuffleRecruitItems)
            ToranRecruitRolls.Supplies(seed, fighterId, bag, SupplyUses, reusableTalisman, options.ExpandedRecruitItems);
        if (reusableTalisman) ToranRecruitRolls.RemoveTalisman(bag, SupplyUses);
        target.item = JoiningEquipmentNative.NativeItems(bag);
        target.item_kazu = bag.Count;
    }

    internal static void RemoveTalisman(GSD1.PLAYER_BASE target)
    {
        var bag = JoiningEquipmentNative.Capture(target);
        ToranRecruitRolls.RemoveTalisman(bag, SupplyUses);
        target.item = JoiningEquipmentNative.NativeItems(bag);
        target.item_kazu = bag.Count;
    }

    private static void RollRune(string seed, int fighterId, GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target)
    {
        var rune = target.monsyo_data;
        // The rune shop checks both the fixed-slot flag and whether the current
        // body rune has a removable orb. Tir's Soul Eater uses its own story state.
        if (rune.monsyo_level != 0 || (rune.monsyo_id != 0 && GSD1.h_monsyo_c.GetMonsyoItemId(rune.monsyo_id) <= 0))
            return;
        var runes = GSD1.G_monsyo_c_data.monsyo_data_table;
        rune.monsyo_id = ToranRecruitRolls.Rune(seed, fighterId, rune.monsyo_id, id =>
            runes[id] is { } definition && (unchecked((short)definition.type) >= 0 || donor.monsyu_type.Contains(id)));
    }

    private static void RollEquipment(string seed, int fighterId, JoiningEquipmentInventory bag, GSD1.PLAYER_DATA donor)
    {
        var table = GSD1.G_item_c_data.item_data_table ?? throw new InvalidOperationException("Recruit equipment definitions are missing.");
        if (_gear is null || _itemTable != table.Pointer)
        {
            var gear = JoiningEquipmentNative.Catalog();
            _retailGear = ToranRecruitRolls.Retail(gear);
            _gear = gear;
            _itemTable = table.Pointer;
        }
        ToranRecruitRolls.Equipment(seed, fighterId, bag, donor.soubi_type, donor.sex, _gear, _retailGear);
    }

    private static byte SupplyUses(ushort id)
    {
        // Loose elemental pieces have no consumable charges. Their native
        // item definitions and inventory records use zero in this field.
        if (id is >= 57 and <= 61) return 0;
        var definition = GSD1.G_item_c_data.item_data_table[id]?.TryCast<GSD1.ITEM_DATA>() ??
            throw new InvalidOperationException("Missing recruit supply definition " + id + ".");
        return definition.times;
    }
}
