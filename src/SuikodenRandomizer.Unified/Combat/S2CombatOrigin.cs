extern alias GSD2;

using System;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Gsd2StoryEncounters
{
    // Lookup only. Never force an addressable to load, choose a formation, or roll a tier.
    internal static (GSD2.BATTLE_DATA Local, GSD2.BATTLE_DATA? Native, int? DonorRow, IntPtr Chapter)
        CombatOrigin(GSD2.BATTLE_DATA active)
    {
        if (Current is not { } state) return (active, active, null, IntPtr.Zero);
        if (state.Applied is not null && state.Donor is { } donor && active.id == donor.Bank &&
            state.Load is { IsDone: true, Status: AsyncOperationStatus.Succeeded, Result: { } original } &&
            original.id == donor.Bank)
            return (state.Original, original, donor.Row, state.Chapter.Pointer);
        return (state.Original, state.Original, null, state.Chapter.Pointer);
    }
}
