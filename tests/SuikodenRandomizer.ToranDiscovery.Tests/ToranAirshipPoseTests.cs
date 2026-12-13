using System;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranAirshipPoseTests
{
    internal static void Run()
    {
        // Centers sampled from the installed HD mesh at the three reported Moravia
        // berths, two successful Teien berths and the lake's visible water surface.
        foreach (var (area, x, y, expected) in new[] {
            (7, 57, 75, -1.053f), (7, 63, 77, -1.053f), (7, 76, 73, -1.053f),
            (3, 106, 52, 36.795f), (3, 60, 24, 36.795f), (9, 62, 45, 40.13f),
            (7, 28, 43, -21.869f), (2, 123, 18, -134.26f), (2, 54, 48, 40.13f)
        })
        {
            if (!ToranAirshipHeights.TrySample(area, x * 16, y * 16, out float depth) || Math.Abs(depth - expected) > 0.3f)
                throw new InvalidOperationException($"Airship surface missed the rendered ground in chart {area} at {x},{y}.");
        }
        if (!ToranAirshipHeights.TrySample(0, 812, 679, out float capital) ||
            !ToranAirshipHeights.TrySample(11, 812, 679, out float alternate) || capital != alternate ||
            ToranAirshipHeights.TrySample(8, 0, 0, out _))
            throw new InvalidOperationException("Subtile surface sampling lost the alternate capital or accepted the unused chart.");

        if (ToranAirshipPose.Parked(0, 0, true, 65) != (64, 12)
            || ToranAirshipPose.Parked(5, -9, true, 48) != (73, 3)
            || ToranAirshipPose.Parked(-20, 31, false, 65) != (60, 55))
            throw new InvalidOperationException("The parked hull missed the native ship anchor for its graphics mode, frame width or camera offset.");

        int previous = ToranAirshipPose.Height(0);
        if (previous != 0 || ToranAirshipPose.Height(-0.1) != 0)
            throw new InvalidOperationException("Takeoff begins above the ground.");
        bool intermediate = false;
        for (int frame = 1; frame <= 60; frame++)
        {
            int height = ToranAirshipPose.Height(frame / 60d);
            if (height < previous || height > ToranAirshipPose.CruiseHeight)
                throw new InvalidOperationException("The airship descends or overshoots during takeoff.");
            intermediate |= height > 0 && height < ToranAirshipPose.CruiseHeight;
            previous = height;
        }
        if (!intermediate || previous != 40 || ToranAirshipPose.Height(30) != previous)
            throw new InvalidOperationException("Takeoff did not lift the hull smoothly to cruising height and hold it there.");

        const int cruise = ToranAirshipPose.CruiseHeight;
        foreach (int start in new[] { 0, 1, 17, cruise })
        {
            previous = start;
            for (int frame = 0; frame <= 48; frame++)
            {
                double elapsed = frame / 60d;
                int height = ToranAirshipPose.Height(elapsed, start, 0);
                if (height > previous || height < 0 || (frame == 0 && height != start))
                    throw new InvalidOperationException("Descent must begin at the current lift and lower the hull continuously.");
                previous = height;
            }
            if (previous != 0 || ToranAirshipPose.Height(5, start, 0) != 0)
                throw new InvalidOperationException("Descent must settle the hull at ground level.");
        }
        int firstQuarter = ToranAirshipPose.Height(.2, cruise, 0);
        int middle = ToranAirshipPose.Height(.4, cruise, 0);
        int lastQuarter = ToranAirshipPose.Height(.6, cruise, 0);
        if (cruise - firstQuarter >= firstQuarter - middle || lastQuarter >= middle - lastQuarter ||
            ToranAirshipPose.Height(0, middle, cruise) != middle || ToranAirshipPose.Height(1, middle, cruise) != cruise)
            throw new InvalidOperationException("Descent needs gentle endpoints and an aborted landing must ascend from its current height.");
    }
}
