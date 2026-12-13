extern alias GSD1;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryWipe
{
    static partial void ReturnFromHydra(ToranCampaign run, GSD1.PARTY_DATA party) =>
        ToranDiscoveryFinale.Recover(run, party);
}
