namespace StarsOfDestiny.ShuffleAnimations;

// Both name editors draw through OPDSprite._ChangePattern before the field
// player exists. Match their exact banks and let the native timers select the
// turn, confirmation pose and effects. No input or field hooks are needed.
internal static class NamingScreen
{
    internal static bool TryResolve(Bank bank, int pattern, out ScreenPose pose)
    {
        pose = default;
        if ((uint)pattern >= (uint)bank.Count) return false;

        switch (bank)
        {
            case ("opd_res", "boot_01", 2, 10): // d_name_c.player_put
                pose = new ScreenPose(1, 8, 118, pattern);
                return true;
            case ("system", "boot_06", 9, 30): // BootProgram.BootNameMain
                // On P24 the tonfa precedes Riou. Keep that layer and the
                // flash after him. The matching atlas pose owns the other
                // layer decisions, including the two-part stance at P14–16.
                pose = new ScreenPose(2, 1, 1782, pattern, pattern == 24 ? 1 : 0);
                return true;
            default:
                return false;
        }
    }
}
