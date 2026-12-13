namespace SuikodenRandomizer.AvatarPlugin;

// Order is the native spell slot order. A seal's star value is not a level.
internal static class SealSoulEater
{
    internal static readonly (int Seals, string Spell)[] Spells =
    {
        (0, "Finger of Death"),
        (2, "Black Shadow"),
        (4, "Hell"),
        (6, "Final Judgment")
    };

    internal static byte Rank(int seals)
    {
        byte rank = 1;
        while (rank < Spells.Length && seals >= Spells[rank].Seals) rank++;
        return rank;
    }

    // The game stores charges separately from the story's spell count. Only
    // newly available levels get a first cast. Resting uses previous = 0.
    internal static byte Charges(byte current, int slot, int previous, int rank) =>
        current == 0 && slot >= 1 && slot <= 4 && slot > previous && slot <= rank ? (byte)1 : current;
}
