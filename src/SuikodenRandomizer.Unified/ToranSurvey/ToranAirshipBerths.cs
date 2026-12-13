using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

// Positions use Fmain_c's field tile offsets. Named sites identify landmarks,
// the Teien construction site and parking locations from older Discovery saves.
internal readonly record struct ToranAirshipBerth(byte Area, ushort X, ushort Y);
internal readonly record struct ToranLandingSite(ToranAirshipBerth Berth, string Name, int X, int Y);

internal static class ToranAirshipBerths
{
    internal static readonly ToranAirshipBerth Gregminster = new(0, 58, 41);
    internal static readonly ToranAirshipBerth Shipyard = new(3, 106, 52);
    private static readonly (ToranAirshipBerth Berth, string Name)[] Sites =
    {
        (Shipyard, "Teien shipyard"),
        (new(0, 92, 42), "Rockland"), (new(0, 58, 71), "Lenankamp"), (new(0, 48, 101), "Kwaba"),
        (new(0, 113, 44), "Mt. Seifu"), (new(0, 31, 46), "Mt. Tigerwolf"), (new(0, 18, 28), "Mt. Tigerwolf"),
        (new(1, 84, 11), "Seika"), (new(1, 68, 32), "Kaku"), (new(1, 19, 61), "Garan"),
        (new(1, 84, 82), "Great Forest"), (new(1, 81, 4), "Kwaba"),
        (new(2, 126, 37), "Village of the Dwarves"), (new(2, 57, 35), "Great Forest"),
        (new(3, 64, 41), "Antei"), (new(3, 107, 74), "Rikon"), (new(3, 129, 53), "Garan"),
        (new(4, 60, 31), "Warriors' Village"), (new(4, 22, 29), "Qlon"),
        (new(5, 64, 38), "Dragon Knights' Fortress"), (new(6, 68, 85), "Kirov"),
        (new(7, 79, 90), "Northern Checkpoint"),

        (new(0, 58, 40), "Gregminster"), (new(0, 15, 6), "Sarady"),
        (new(1, 58, 60), "Kouan"),
        (new(2, 96, 50), "Dwarf Trail"), (new(2, 114, 49), "Dwarf Trail"),
        (new(2, 122, 26), "Dwarves' Vault"), (new(2, 62, 58), "Village of the Elves"),
        (new(2, 85, 79), "Pannu Yakuta"),
        (new(3, 65, 82), "Soniere"), (new(3, 34, 51), "Scarleticia"),
        (new(3, 74, 23), "Northern Checkpoint"), (new(3, 32, 67), "Lorimar"),
        (new(3, 17, 24), "Dragons' Den"), (new(4, 66, 17), "Lorimar"),
        (new(4, 39, 70), "Neclord's Castle"), (new(5, 79, 43), "Dragons' Den"),
        (new(6, 62, 46), "Kalekka"), (new(6, 63, 51), "Kalekka"),
        (new(6, 61, 23), "Secret Factory"), (new(7, 74, 67), "Moravia"),
        (new(10, 48, 77), "Liukan's Hermitage")
    };

    internal static ReadOnlySpan<(ToranAirshipBerth Berth, string Name)> Landmarks => Sites;
    private static readonly ToranLandingSite[][] ByChart = ProjectSites();

    private static ToranLandingSite[][] ProjectSites()
    {
        // Z (11) is the alternate Gregminster chart. Draw each landmark once
        // when two charts refer to the same world tile.
        var charts = new ToranLandingSite[12][];
        for (int area = 0; area < charts.Length; area++)
        {
            var sites = new List<ToranLandingSite>();
            foreach (var (berth, name) in Sites)
            {
                if (!ToranFlightRoutes.TryProject(berth.Area, berth.X, berth.Y, area, out int x, out int y)) continue;
                var site = new ToranLandingSite(berth, name, x, y);
                int sameTile = sites.FindIndex(existing => existing.X == x && existing.Y == y);
                if (sameTile < 0) sites.Add(site);
                else if (berth.Area == area) sites[sameTile] = site;
            }
            charts[area] = sites.ToArray();
        }
        return charts;
    }

    internal static ReadOnlySpan<ToranLandingSite> Projected(int area) =>
        (uint)area < ByChart.Length ? ByChart[area] : ReadOnlySpan<ToranLandingSite>.Empty;

    internal static bool IsBerth(ToranAirshipBerth berth) => Nearby(berth.Area, berth.X, berth.Y, 0) is not null;
    internal static (ToranAirshipBerth Berth, string Name)? Nearby(int area, int x, int y, int distance)
    {
        foreach (var site in Sites)
        {
            if (site.Berth.Area == area && Math.Abs(site.Berth.X - x) <= distance &&
                Math.Abs(site.Berth.Y - y) <= distance) return site;
        }
        return null;
    }
}
