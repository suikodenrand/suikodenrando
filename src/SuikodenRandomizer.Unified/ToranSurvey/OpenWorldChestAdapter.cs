using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class AvatarTreasureItemPatch
{
    static partial void FindWorldRewards(ref OpenWorldChestPlan? rewards)
    {
        if (ToranCampaign.Current is not { } run) return;
        var treasure = run.Runtime.TreasureActive ? run.Runtime.TreasureProfile : null;
        rewards = run.Liberation is null
            ? run.Seals.Rewards(treasure, ToranOpenParty.Enabled(run))
            : OpenWorldChestPlan.Liberation(treasure);
    }
}
