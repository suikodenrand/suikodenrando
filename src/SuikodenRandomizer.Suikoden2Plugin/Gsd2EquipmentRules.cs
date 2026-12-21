namespace SuikodenRandomizer.Suikoden2Plugin;

internal static class Gsd2EquipmentRules
{
    // Installed once for the active Shuffle profile. Never written into the
    // native character tables, seed or per-save randomizer binding.
    internal static bool Unrestricted { get; set; }

    // McDohl's Soul Eater, Riou's Bright Shield and Jowy's Black Sword.
    // Identify the rune itself so shuffled and imported rows stay protected.
    internal static bool IsStoryRune(int id) => id is 11 or 13 or 14;
}
