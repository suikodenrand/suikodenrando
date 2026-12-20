using System;
using System.IO;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Unified;

// Only an in-flight shop request has an inventory address.
internal readonly record struct OrbChoice(int Owner, int Slot, int Item, int Rune, string Name);

// A confirmed exchange updates the same immutable-snapshot binding as the
// campaign. Never read the old optional link files as equipment: those orbs
// are still in the player's pockets.
internal sealed class StoryRuneSelection
{
    private readonly Action<byte>? _store;

    internal StoryRuneSelection(int game, byte equipped = 0, Action<byte>? store = null)
    {
        if (game is not (1 or 2) || (equipped != 0 && !Supports(game, equipped)))
            throw new InvalidDataException("Invalid Rune Master equipment.");
        Game = game;
        Equipped = equipped;
        _store = store;
    }

    internal int Game { get; }
    internal byte Equipped { get; private set; }
    internal static bool Supports(int game, int rune) => game switch
    {
        1 => AvatarShuffleCampaignState.SupportsRune(rune),
        2 => Gsd2CharacterCatalog.SupportsRune(rune),
        _ => false
    };

    // The native shop owns inventory, fees, and cancellation. Commit only
    // against the same slot value that was shown when the player confirmed.
    internal bool TryChange(byte expected, byte replacement)
    {
        if (Equipped != expected || (replacement != 0 && !Supports(Game, replacement))) return false;
        _store?.Invoke(replacement);
        Equipped = replacement;
        return true;
    }

    internal byte BattleRune(bool storyAcquired) => storyAcquired ? Equipped : (byte)0;
}
