#nullable enable
using System;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// Optional renderers get a snapshot, never the mutable roster or a seed.
// Pointers identify player-only movement views for this draw, not saved IDs.
public static class ShuffleAnimationContext
{
    // The add-on calls this once after its resources and render hook are ready.
    // Without the add-on both engines retain the normal P1 movement path.
    public static void ActivateAtlas()
    {
        Gsd1ShuffleMovement.EnableAtlas();
        Gsd2NpcDirectionAdapters.EnableAtlasTiming();
    }

    // Name entry and loading can precede player creation. DifficultyInit
    // and the save-load prefixes already admit an immutable permutation.
    // Read it directly on each draw so switching saves cannot retain a
    // previous donor. IDs here are always canonical, never projected.
    public static string? ScreenSession(out int game) => Session(out game, screen: true);

    public static int ScreenActor(int game, int role)
    {
        if (ScreenSession(out int active) is null || game != active) return -1;
        if (game == 1 && role is >= 0 and <= 107 && AvatarRuntime.Current?.State.Profile is { } one)
            return role == CombatCatalog.TirId || one.IsRole(role) ? one.GetDonor(role) : -1;
        if (game == 2 && role is >= 1 and <= 79 && Gsd2Runtime.Current?.Profile is { } two)
            return role == 1 || two.IsRole(role) ? two.GetDonor(role) : -1;
        return -1;
    }

    // A story role can shuffle even when the protagonist is locked. Use the
    // saved mapping as the lifetime of a cast, never the launcher's seed.
    public static string? StorySession(out int game) => Session(out game, screen: false);

    private static string? Session(out int game, bool screen)
    {
        game = 0;
        switch (UnifiedPlugin.Router.CurrentGame)
        {
            case ActiveGame.Gsd1 when AvatarRuntime.Current is { } one
                && (screen ? one.IsAdmitted && !one.ScreenPreviewDismissed : one.IsActive)
                && one is { IsFixedRoster: false, Survey: null, Discovery: null }
                && one.State.Profile is
                {
                    IsOpenWorld: false,
                    ProfileId: AvatarShuffleProfile.CurrentProfileId or AvatarShuffleProfile.IncludeTirProfileId
                }:
                game = 1;
                return one.State.Profile.Fingerprint;
            case ActiveGame.Gsd2 when Gsd2Runtime.Current is { } two
                && (screen ? two.IsAdmitted : two.IsActive) && two.Profile is { Mode: "Shuffle" }:
                game = 2;
                return two.Profile.Fingerprint;
            default:
                return null;
        }
    }

    public static int StoryActor(int game, int role)
    {
        if (StorySession(out int active) is null || active != game) return -1;
        // A walking view can disappear temporarily on a map transition.
        // The saved assignment remains stable for the whole scene.
        if (game == 1 && role == CombatCatalog.TirId && AvatarRuntime.Current is { } first)
            return first.State.Profile is { IncludesTir: true } ? first.MapDisplayId(role) : role;
        if (game == 1 && role is >= 0 and <= 107 && role != CombatCatalog.TirId &&
            AvatarRuntime.Current is { } one && one.IsRole(role))
            return one.MapDisplayId(role);
        // The two-person carry also needs the rider before a movement
        // view has been requested for the current map.
        if (game == 2 && role == 1 && Gsd2Runtime.Current is { } hero)
            return hero.Profile.IncludesProtagonist ? hero.MapDisplayId(1) : 1;
        if (game == 2 && role is >= 2 and <= 79 &&
            Gsd2Runtime.Current is { } two && two.IsRole(role))
            return two.MapDisplayId(role);
        return -1;
    }

    public static bool TryGetLead(out int game, out int actor, out IntPtr walk, out IntPtr dash)
    {
        game = 0;
        actor = -1;
        walk = dash = IntPtr.Zero;
        switch (UnifiedPlugin.Router.CurrentGame)
        {
            case ActiveGame.Gsd1:
                var first = AvatarRuntime.Current;
                if (first is not { IsActive: true, IsFixedRoster: false } ||
                    first.State.Profile is not { IsOpenWorld: false, IncludesTir: true }) return false;
                int tir = first.MapDisplayId(CombatCatalog.TirId);
                if (tir == CombatCatalog.TirId || tir < 0 || first.ProxyFor(CombatCatalog.TirId) is null) return false;
                Gsd1ShuffleMovement.TryGetViews(first, out walk, out dash);
                game = 1; actor = tir;
                return true;
            case ActiveGame.Gsd2:
                var second = Gsd2Runtime.Current;
                if (second is not { IsActive: true, Profile: { Mode: "Shuffle", IncludesProtagonist: true } }) return false;
                int riou = second.MapDisplayId(1);
                var bank = Gsd2Graphics.ProjectedHeroWalk();
                if (riou <= 1 || bank is null) return false;
                if (Gsd2NpcDirectionAdapters.EightWay(bank))
                {
                    walk = bank.Pointer;
                    dash = Gsd2NpcDirectionAdapters.Dash(bank)?.Pointer ?? IntPtr.Zero;
                }
                game = 2; actor = riou;
                return true;
            default: return false;
        }
    }
}
