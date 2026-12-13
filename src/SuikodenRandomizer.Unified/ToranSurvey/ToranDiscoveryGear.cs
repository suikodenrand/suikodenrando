extern alias GSD1;

using UnityEngine.InputSystem;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryGear
{
    // A deliberate status request uses the same native, paged conversation
    // as Party Items receipts. Do not open a second window over a menu or flight.
    internal static void Update(ToranCampaign run)
    {
        if (Keyboard.current?.f8Key.wasPressedThisFrame != true || run.Dialogue.Count != 0 ||
            ToranDiscoveryAirship.IsFlying(run) || GSD1.WindowManager.Instance is not { } manager ||
            manager.menuWindow is { IsOpen: true } or { IsOpening: true } ||
            manager.hdMessageWindow is { IsOpen: true } or { IsOpening: true } ||
            manager.IsOpenCommonDialogWindow()) return;
        var chapter = GSD1.ChapterManager.GR1Instance?.activeChapter;
        if (chapter?.TryCast<GSD1.FieldChapter>() == null && chapter?.TryCast<GSD1.MapChapter>() == null) return;

        string gear = run.HasBoat ? "Travel by foot or boat." : "Travel on foot.";
        foreach (var key in run.Seals.TravelKeys)
            if (run.HasTravelKey(key.Key)) gear += "\n" + key.Key;
        if (run.ParkedAirship is { } berth)
        {
            var site = ToranAirshipBerths.Nearby(berth.Area, berth.X, berth.Y, 0);
            gear += site is { } named ? "\nAirship parked at " + named.Name + "."
                : $"\nAirship parked in {ToranFlightBorders.RegionName(berth.Area)} ({berth.X}, {berth.Y}).";
            gear += $"\n{ToranAirshipInput.Label} to board or land.";
        }
        if (run.BossDefeated) gear += "\nDefeated the " + run.RuinsGuardian + ".";
        run.Notify(gear);
    }
}
