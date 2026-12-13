using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranPayoutScript
{
    // Play the same chest sound. Leave the collection bit to the XP transaction
    // so an interrupted or rejected grant can be retried. Skip the Potch receipt.
    internal static readonly byte[] Experience = { 65, 116, 76, 3, 0, 0, 0, 253, 253, 253, 253, 253 };

    // Qlon uses the short grant form plus a literal "5,000 potch" message.
    internal static byte[] Original(OpenWorldPayoutChest site) => site.Village == "ve2"
        ? new byte[] { 9, 184, 4, 76, 0, 50, 65, 116, 11, 128, 28, 0, 0, 14, 2, 12, 70, 253, 253, 253, 253, 253 }
        : Potch(site, site.OriginalAmount);

    // EVENTGET 3 uses three little-endian base-100 digits, grants the amount
    // and builds the game's localized receipt directly from those digits.
    internal static byte[] Potch(OpenWorldPayoutChest site, int amount) =>
        new byte[] { 9, site.FlagIndex, site.FlagMask, 65, 116, 76, 3,
            (byte)(amount % 100), (byte)(amount / 100 % 100), (byte)(amount / 10000), 2, 12, 70, 253, 253, 253, 253, 253 };
}
