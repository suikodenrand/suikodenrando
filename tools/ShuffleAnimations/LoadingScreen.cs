namespace StarsOfDestiny.ShuffleAnimations;

// Both UILoadingAnim implementations feed their selected OPD directly to
// OPDSprite. Resolve the original role on each draw, even if the save is
// admitted while a loop is already playing. Don't reroll the runner.
internal static class LoadingScreen
{
    internal static bool TryResolve(Bank bank, int pattern, out ScreenPose pose)
    {
        pose = default;
        if (pattern < 0 || pattern >= bank.Count) return false;
        pose = bank switch
        {
            // I PlayTitle / PlayMapStartAnime. Leave the shadow and text
            // in slots 0 and 2. loading_01 is Ted, a fixed guest.
            ("opd_res", "loading_00", 1, 12) => new(1, 8, 122, pattern, 1),
            ("opd_res", "loading_02", 1, 12) => new(1, 2, 124, pattern, 1),

            // I PlayGameStart chooses one of six acts. The other four
            // have no shuffled performer. Keep Sarah's basin in slot 0.
            ("opd_res", "boot_00", 6, 40) when pattern is >= 4 and <= 11 => new(1, 61, 117, pattern),
            ("opd_res", "boot_00", 6, 40) when pattern is >= 16 and <= 19 => new(1, 54, 117, pattern, 1),

            // II Play picks Riou, Jowy (boot_01, a fixed guest), or Nanami.
            // The independent loading text and shadow use boot_04.
            ("system", "boot_00", 8, 24) => new(2, 1, 1776, pattern),
            ("system", "boot_05", 4, 24) => new(2, 18, 1781, pattern),
            _ => default
        };
        return pose.Game != 0;
    }
}
