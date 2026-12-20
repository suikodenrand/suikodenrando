using System.Globalization;

namespace StarsOfDestiny.FlikPreview;

internal static class RunMap
{
    internal static int Game(string? id, string? path, int rows, int patterns) =>
        path != "person" || patterns != 48 ? 0 : (id, rows) switch
        {
            ("shu_field_01", 8) => 1,
            ("shu_01", 19) => 2,
            _ => 0
        };

    internal static int Identify(int game, int pattern, string? name, uint flags)
    {
        if (game is not (1 or 2) || (uint)pattern >= 48) return -1;
        int row = pattern / 6;
        bool flip = row == 3 || (game == 1 && row is 5 or 7);
        if (flags != (flip ? 2 : 0)) return -1;
        int number = pattern - (flip ? 6 : 0);
        if (game == 1 && row >= 6) number -= 18;
        string suffix = number.ToString("00", CultureInfo.InvariantCulture);
        string expected = game == 1 ? "person_shu_01_00_" + suffix : "person_shu_01_" + suffix + "_00";
        return name == expected ? (game - 1) * 48 + pattern : -1;
    }
}
