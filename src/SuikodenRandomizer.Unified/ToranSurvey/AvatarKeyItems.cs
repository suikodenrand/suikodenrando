extern alias GSD1;

using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class AvatarKeyItems
{
    private static readonly ConditionalWeakTable<TreasureShuffleProfile, TreasureChest> Extras = new();

    // Story campaigns keep their native chest receipt. The saved chest bit adds
    // the keepsake to Party Items without a separate timed notification.
    private static TreasureChest? Extra => AvatarRuntime.Current is { TreasureActive: true, TreasureProfile: { } profile }
        ? Extras.GetValue(profile, p => LiberationSealPlan.ExtraChest(p.Seed)) : null;
    internal static bool Collected(TreasureChest chest) => GSD1.OldSrcBase.game_work?.tmpEventFlagS is { } flags &&
        chest.FlagIndex < flags.Count && (flags[chest.FlagIndex] & chest.FlagMask) != 0;
    internal static bool ClassicAvailable => ToranCampaign.Current?.Liberation is null && Extra is { } chest && Collected(chest);

    internal static IEnumerable<string> Names(ToranCampaign? run)
    {
        if (run?.Liberation is { } story)
        {
            foreach (var key in story.Keys) yield return story.Data.KeyNames[key];
            yield break;
        }
        if (run is not null)
        {
            foreach (var key in run.Seals.TravelKeys)
                if (Collected(key.Value)) yield return key.Key;
            if (run.Seals.EscapeTalismanChest is { } talisman && Collected(talisman))
                yield return LiberationSealPlan.EscapeTalisman;
            int mask = run.SealMask;
            for (int stars = 1; stars <= 7; stars++)
                if (LiberationSealPlan.Has(mask, stars)) yield return LiberationSealPlan.Name(stars);
        }
        if (ClassicAvailable) yield return "10 arrows";
    }

    internal static bool HasExtra(TreasureChest chest) => ReferenceEquals(Extra, chest);
}
