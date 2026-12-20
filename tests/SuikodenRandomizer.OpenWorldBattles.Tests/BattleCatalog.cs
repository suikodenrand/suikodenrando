namespace SuikodenRandomizer.AvatarPlugin;

// Link the production names without the unrelated recruitment runtime.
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
}
