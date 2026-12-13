using System;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranFlightBorderTests
{
    internal static void Run()
    {
        foreach (int area in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11 })
        {
            var map = new ToranFlightBorders(area);
            var nextTile = new int[4];
            foreach (var side in map.Sides)
            {
                if (side.Start != nextTile[side.Direction] || side.End < side.Start)
                    throw new InvalidOperationException("Missing or overlapping chart border.");
                for (int i = side.Start; i <= side.End; i++)
                {
                    var (x, y) = ToranFlightBorders.EdgeTile(side.Direction, i);
                    int destination = ToranFlightRoutes.TryCross(area, x, y, side.Direction, out var next) ? next.Area : -1;
                    if (destination != side.Destination)
                        throw new InvalidOperationException("Minimap border points to the wrong region.");
                }
                nextTile[side.Direction] = side.End + 1;
            }
            if (nextTile is not [130, 103, 130, 103])
                throw new InvalidOperationException("Flight border missing part of a map edge.");
        }

        var forest = new ToranFlightBorders(2);
        if (forest.ApproachHint(37, 5, 0) != "North border  ·  Seika and Kaku"
            || forest.ApproachHint(84, 0, 0) != "North border  ·  Seika and Kaku"
            || forest.ApproachHint(85, 0, 0) != "North world edge  ·  Exit west"
            || forest.ApproachHint(84, 0, 7) != "North world edge  ·  Exit north"
            || forest.ApproachHint(0, 2, 1) != "West border  ·  Seika and Kaku"
            || forest.ApproachHint(129, 102, 5) != "Southeast world edge  ·  Exit north"
            || forest.ApproachHint(57, 35, 6) is not null)
            throw new InvalidOperationException("Flight border approach or escape bearing is wrong near the Great Forest.");
        Console.WriteLine("Flight borders: every map side, Great Forest exit guidance and diagonal approaches passed.");
    }
}
