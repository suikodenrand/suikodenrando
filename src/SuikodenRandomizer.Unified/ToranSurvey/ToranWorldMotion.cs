using System;

namespace SuikodenRandomizer.AvatarPlugin;

// The ship commits one tile at a time. Interpolate the short step, including
// across a corner of the world, without ever interpolating through the mainland.
internal sealed class ToranWorldMotion
{
    internal int X { get; private set; }
    internal int Y { get; private set; }
    internal byte Heading { get; private set; }
    private int _dx, _dy;
    private double _start, _end;

    internal ToranWorldMotion(int x, int y, byte heading)
    {
        X = ToranFlightWorld.Wrap(x, ToranFlightWorld.Width);
        Y = ToranFlightWorld.Wrap(y, ToranFlightWorld.Height);
        Heading = heading <= 7 ? heading : (byte)2;
    }

    internal bool Moving(double now) => now < _end;

    internal void Advance(int direction, double now, bool fast)
    {
        if (Moving(now)) return;
        if ((uint)direction > 7)
        {
            _start = _end = 0;
            return;
        }
        Heading = (byte)direction;
        (_dx, _dy) = ToranFlightRoutes.Delta(direction);
        X = ToranFlightWorld.Wrap(X + _dx, ToranFlightWorld.Width);
        Y = ToranFlightWorld.Wrap(Y + _dy, ToranFlightWorld.Height);
        // Carry ordinary field-tick jitter but never accumulate missed movement
        // during a menu, loss of focus, a slow load or a stationary hover.
        _start = _end > 0 && now - _end < .04 ? _end : now;
        _end = _start + (_dx != 0 && _dy != 0 ? Math.Sqrt(2) : 1) / (fast ? 18 : 12);
    }

    internal (float X, float Y) Position(double now)
    {
        float remaining = Moving(now) ? (float)Math.Clamp((_end - now) / (_end - _start), 0, 1) : 0;
        return (X - _dx * remaining, Y - _dy * remaining);
    }
}
