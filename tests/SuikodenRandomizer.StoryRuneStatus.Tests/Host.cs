using System.Collections.Generic;

namespace SuikodenRandomizer.Core
{
    internal static class CombatCatalog { internal const int TirId = 8; }
}

namespace SuikodenRandomizer.Core.Suikoden2
{
    internal static class Gsd2CharacterCatalog { internal const int ProtagonistId = 1; }
}

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ViktorCheckpointData { internal const byte SoulEaterRune = 1; }
}

namespace SuikodenRandomizer.Unified
{
    internal sealed record StoryRuneSelection(byte Equipped);

    internal static class StoryRuneSlots
    {
        internal static int Game;
        internal static StoryRuneSelection? Current;
        internal static StoryRuneSelection? Field(int game) => Game == game ? Current : null;
    }

    internal static class OrbInventory
    {
        internal static bool Acquired;
        internal static bool HasStoryRune(int game) => StoryRuneSlots.Game == game && Acquired;
        internal static string RuneName(int game, int value) => (game, value) switch
        {
            (1, 1) => "Soul Eater",
            (1, 2) or (2, 1) => "Fire Rune",
            (1, 3) or (2, 3) => "Water Rune",
            (1, 5) or (2, 9) => "Lightning Rune",
            (2, 13) => "Bright Shield",
            _ => ""
        };
    }

    internal static class UnifiedPlugin
    {
        internal static class HostLog
        {
            internal static List<string> Warnings { get; } = [];
            internal static void LogWarning(string warning) => Warnings.Add(warning);
        }
    }
}
