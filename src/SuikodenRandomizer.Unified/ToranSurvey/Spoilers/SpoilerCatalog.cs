using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Scenes;

namespace SuikodenRandomizer.AvatarPlugin;

// Original inputs only. None of the shuffled results are stored in this index.
internal static partial class SpoilerCatalog
{
    internal sealed record Good(string Name, int Price = 0, ushort Type = 0, byte Mask = 0, byte Uses = 0);
    internal sealed record ChestSite(int Bank, byte Mask, string Room);
    internal sealed record Pocket(ushort Id, byte Slot, byte Data);
    internal sealed record Fighter(int Id, ushort[] Stats, byte Rune, bool FixedRune, bool CanClone,
        byte EquipmentMask, byte Sex, Pocket[] Pockets);
    internal sealed record Monster(string Id, string Name, int Level, ushort[] Stats, byte[] Drops);
    internal sealed record Group(string Id, bool Regular, bool Ordinary, byte[] Codes);
    internal sealed record Bank(string Id, int[] Actors, int[] Rows)
    {
        internal Monster Actor(int index) => Monsters[Actors[index]];
        internal Group Formation(int row) => Groups[Rows[row]];
    }

    internal static readonly IReadOnlyDictionary<ushort, JoiningEquipmentCatalogEntry> Armor;
    internal static readonly JoiningEquipmentCatalogEntry[] Retail;

    static SpoilerCatalog()
    {
        Armor = Items.Select((g, i) => new JoiningEquipmentCatalogEntry((ushort)i, g.Price, g.Type, g.Mask, 0,
                g.Mask == 0 ? null : new byte[8]))
            .Where(g => g.IsArmor).ToDictionary(g => g.Id);
        Retail = ToranRecruitRolls.Retail(Armor);
    }

    internal static string Spot(string village, int map, int x, int y) =>
        $"{Village(village)} · {village} · map {map} ({x}, {y})";

    internal static string Meeting(int role)
    {
        var scene = RecruitmentSceneRegistry.Entries.FirstOrDefault(e => e.SourceId == role);
        if (scene != null) return Spot(scene.AssetName, scene.EventTableIndex, scene.X, scene.Y);
        // Paired offers, shop counters and recruitment conversations outside the scene registry.
        return role switch
        {
            11 => Spot("vb8", 1, 23, 20),
            20 => Spot("vd2", 1, 23, 14),
            22 => Spot("vg3", 1, 14, 10),
            40 => Spot("vg3", 0, 30, 30),
            62 => Spot("vb1", 4, 10, 20),
            67 => Spot("vd2", 2, 23, 18),
            69 => Spot("vc2", 5, 29, 23),
            70 => Spot("vb6", 10, 23, 9),
            72 => Spot("ve1", 4, 13, 24),
            _ => "Original story encounter"
        };
    }

    internal static string BattleArea(string bank) => bank[0] switch
    {
        'a' or 'z' => "Gregminster region",
        'b' => "Seika and Kaku region",
        'c' => "Great Forest region",
        'd' => "Teien and Scarleticia region",
        'e' => "Warriors' Village region",
        'f' => "Dragon Knights region",
        'g' => "Kirov and Kalekka region",
        'h' => "Moravia region",
        _ => Village(bank.Split('_')[0])
    };

    internal static JoiningEquipmentInventory StartingBag(Fighter fighter)
    {
        var slots = new JoiningEquipmentItem[9];
        for (int i = 0; i < slots.Length; i++)
        {
            var pocket = i < fighter.Pockets.Length ? fighter.Pockets[i] : null;
            slots[i] = pocket is null ? new() : new() { Id = pocket.Id, Equipped = pocket.Slot, Data = pocket.Data };
        }
        return new() { Count = checked((byte)fighter.Pockets.Length), Items = slots };
    }
}
