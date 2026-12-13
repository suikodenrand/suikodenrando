using System;
using System.Globalization;
using System.IO;

namespace SuikodenRandomizer.Core.Discovery;

// Keep the actual entry point, including the side of a mountain or trail.
// No destination is inferred from the current floor after loading a save.
public sealed record EscapeTalismanState
{
    public EscapeTalismanState(EscapeEntrance? entrance = null, bool widePlacement = false)
    {
        Entrance = entrance;
        WidePlacement = widePlacement;
    }
    // v2 binds the wider talisman and Progressive travel-key pools together.
    public bool WidePlacement { get; }
    public EscapeEntrance? Entrance { get; }

    public EscapeEntrance? Target(bool collected, EscapeRegion current) =>
        collected && current != EscapeRegion.None && Entrance?.Region == current && Entrance.Valid ? Entrance : null;
    public override string ToString() => Entrance is { } e
        ? Prefix + FormattableString.Invariant($"{e.Region},{e.Area},{e.Village},{e.Map},{e.X},{e.Y}")
        : Prefix + "none";
    private string Prefix => WidePlacement ? "talisman-v2:" : "talisman-v1:";

    public static EscapeTalismanState Parse(string value)
    {
        bool wide = value.StartsWith("talisman-v2:", StringComparison.Ordinal);
        string prefix = wide ? "talisman-v2:" : "talisman-v1:";
        if (value == prefix + "none") return new(widePlacement: wide);
        if (!value.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("Invalid talisman record.");
        string[] fields = value.Substring(prefix.Length).Split(',');
        if (fields.Length != 6 || !byte.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte area) ||
            !byte.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out byte village) ||
            !byte.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out byte map) ||
            !byte.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out byte x) ||
            !byte.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out byte y) ||
            !Enum.TryParse(fields[0], false, out EscapeRegion region) || !Enum.IsDefined(typeof(EscapeRegion), region) ||
            region == EscapeRegion.None || !EscapeEntrance.Matches(region, area, village, map) || x >= 254 || y >= 254)
            throw new InvalidDataException("Invalid saved talisman entrance.");
        return new(new EscapeEntrance(region, area, village, map, x, y), wide);
    }
}

public enum EscapeRegion
{
    None, Island, Seifu, Tigerwolf, Forest, Toran, DwarfTrail, Vault,
    Pannu, Soniere, Scarleticia, Qlon, Neclord, DragonsDen, SeekValley,
    Kalekka, Moravia, Shasarazade, Lepant, Pirates, SecretFactory
}

public sealed record EscapeEntrance
{
    public EscapeEntrance(EscapeRegion region, byte area, byte village, byte map, byte x, byte y)
    {
        Region = region;
        Area = area;
        Village = village;
        Map = map;
        X = x;
        Y = y;
    }
    public EscapeRegion Region { get; }
    public byte Area { get; }
    public byte Village { get; }
    public byte Map { get; }
    public byte X { get; }
    public byte Y { get; }
    public static EscapeRegion RegionOf(string asset, int map) => asset switch
    {
        "va4" when map is >= 0 and <= 13 => EscapeRegion.Island,
        "va7" when map is >= 0 and <= 13 => EscapeRegion.Seifu,
        "va8" when map is >= 0 and <= 10 => EscapeRegion.Tigerwolf,
        "vb6" when map is >= 1 and <= 6 => EscapeRegion.Forest,
        "vb5" when map is >= 0 and <= 19 => EscapeRegion.Toran,
        "vb5g" when map is 0 or 1 => EscapeRegion.Toran,
        "vc1" when map is >= 0 and <= 10 => EscapeRegion.DwarfTrail,
        "vc3" when map is >= 0 and <= 34 => EscapeRegion.Vault,
        "vc6" when map is >= 0 and <= 17 => EscapeRegion.Pannu,
        "vd5" when map is >= 0 and <= 7 => EscapeRegion.Soniere,
        "vd6" when map is >= 0 and <= 4 => EscapeRegion.Scarleticia,
        "ve2" when map is >= 3 and <= 23 => EscapeRegion.Qlon,
        "ve3" when map is >= 0 and <= 27 => EscapeRegion.Neclord,
        "ve6" when map == 0 => EscapeRegion.Neclord,
        "vf1" when map is >= 0 and <= 10 => EscapeRegion.DragonsDen,
        "vf2" when map is >= 0 and <= 11 => EscapeRegion.SeekValley,
        "vg2" when map is >= 0 and <= 5 => EscapeRegion.Kalekka,
        "vh1" when map is >= 0 and <= 15 => EscapeRegion.Moravia,
        "vs1" or "vs2" when map is >= 0 and <= 7 => EscapeRegion.Shasarazade,
        "vb3" when map is 11 or 12 or 13 or 14 or 15 or 17 or 20 or 29 or 30 => EscapeRegion.Lepant,
        "vb8" when map is >= 0 and <= 1 => EscapeRegion.Pirates,
        "vg3" when map is >= 0 and <= 1 => EscapeRegion.SecretFactory,
        _ => EscapeRegion.None
    };

    public bool Valid => Matches(Region, Area, Village, Map) && X < 254 && Y < 254;

    // Native MAPINFO aliases, including overlapping charts and alternate entrances.
    // Do not reinterpret a stale/corrupt saved point as a special VILLAGEOUT opcode.
    internal static bool Matches(EscapeRegion region, byte area, byte village, byte map)
    {
        string? asset = (area, village) switch
        {
            (0, 3) => "va4",
            (0, 6) or (11, 5) => "va7",
            (0, 7 or 8) or (11, 6 or 7) => "va8",
            (1, 5) or (2, 6) => "vb6",
            (1 or 9, 4) => "vb5",
            (1 or 9, 48) => "vb5g",
            (2, 0 or 7) => "vc1",
            (2, 2) => "vc3",
            (2, 5) => "vc6",
            (3, 3) => "vd5",
            (3, 4) => "vd6",
            (4, 1) => "ve2",
            (4, 2) => "ve3",
            (4, 5) => "ve6",
            (3, 8) or (5, 0) => "vf1",
            (5, 1) => "vf2",
            (6, 1 or 3) => "vg2",
            (7, 0) => "vh1",
            (9, 0) => "vs2",
            (9, 49) => "vs1",
            (1, 2) => "vb3",
            (1, 42) or (9, 3 or 42) => "vb8",
            (6, 2) => "vg3",
            _ => null
        };
        return asset != null && region != EscapeRegion.None && RegionOf(asset, map) == region;
    }

    public static EscapeEntrance? Observe(EscapeEntrance? previous, EscapeRegion region, byte area, byte village,
        byte map, int x, int y, bool allowNew)
    {
        if (region == EscapeRegion.None) return null;
        if (previous?.Region == region) return previous;
        return allowNew && Matches(region, area, village, map) && x is >= 0 and < 254 && y is >= 0 and < 254
            ? new EscapeEntrance(region, area, village, map, (byte)x, (byte)y) : null;
    }

    public byte[] Transfer(byte area, byte village) => Area == area && Village == village
        ? new byte[] { 3, Map, X, Y, 253 }
        : new byte[] { 3, 250, Area, Village, Map, X, Y, 253 };
}
