using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranDiscoveryPlan
{
    // First ten visit bits are retained for save compatibility. No visit gates travel.
    internal const int AllChecks = (1 << 10) - 1;
    private const string LegacyVersion = "s1-toran-discovery-v2";
    private readonly int _legacyCore;
    private ToranDiscoveryPlan(int legacyCore) => _legacyCore = legacyCore;

    internal static ToranDiscoveryPlan Create(string seed)
    {
        // Only v2 records tie a parked airship to its original construction check.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(LegacyVersion + "\n" + seed));
        return new(5 + hash[1] % 3);
    }

    internal static bool Has(int mask, int check) => (uint)check < 10 && (mask & (1 << check)) != 0;
    internal bool HasLegacyCore(int mask) => Has(mask, _legacyCore);

    // Legacy runs credit native chest bits. New runs require the corresponding
    // guardian victory and record the travel mode even when saved on the ground.
    // A wrapped flight appends the chest layout and the global position.
    private const string ProgressiveVersion = "s1-seven-seals-v7";
    private const string FreeVersion = "s1-seven-seals-free-v7";
    private const string LiberationVersion = "s1-toran-liberation-v1";
    private const string WorldFlightVersion = "s1-toran-discovery-v6";
    private const string Version = "s1-toran-discovery-v5";
    private const string OriginalSealVersion = "s1-toran-discovery-v4";
    private const string TravelVersion = "s1-toran-discovery-v3";

    private static void Validate(int mask, bool flying, ToranAirshipBerth? berth, (int X, int Y)? flightPosition)
    {
        if ((mask & ~AllChecks) != 0 || (flying && berth is null)
            || (berth is { } b && !CanRestoreParking(b)))
            throw new InvalidDataException("Discovery progress is inconsistent with this seed.");
        if (flightPosition is { } p && (!flying || (uint)p.X >= ToranFlightWorld.Width || (uint)p.Y >= ToranFlightWorld.Height))
            throw new InvalidDataException("Invalid saved airship world position.");
    }

    // Existing v2 saves can have a ship on any of the original named clearings.
    // Town saves and airborne saves are both read before a field has loaded.
    private static bool CanRestoreParking(ToranAirshipBerth berth) =>
        ToranLandingTerrain.IsOpenAt(berth.Area, berth.X, berth.Y) || ToranAirshipBerths.IsBerth(berth);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint)
        => Load(folder, identity, fingerprint, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint, out int sealProgress)
        => Load(folder, identity, fingerprint, out sealProgress, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint, out int sealProgress, out bool originalChests)
        => Load(folder, identity, fingerprint, out sealProgress, out originalChests, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition)
        => Load(folder, identity, fingerprint, out sealProgress, out originalChests, out flightPosition, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation)
    {
        return Load(folder, identity, fingerprint, out sealProgress, out originalChests, out flightPosition, out liberation, out _);
    }

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation, out SealTravel travel)
    {
        return Load(folder, identity, fingerprint, out sealProgress, out originalChests, out flightPosition, out liberation, out travel, out _);
    }

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation, out SealTravel travel,
        out bool islandFieldEntry) => Load(folder, identity, fingerprint, out sealProgress, out originalChests, out flightPosition,
            out liberation, out travel, out islandFieldEntry, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation, out SealTravel travel,
        out bool islandFieldEntry, out bool sonyaDefeated) => Load(folder, identity, fingerprint, out sealProgress,
            out originalChests, out flightPosition, out liberation, out travel, out islandFieldEntry, out sonyaDefeated, out _);

    internal readonly record struct FortressProgress(bool Layout, bool Defeated);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation, out SealTravel travel,
        out bool islandFieldEntry, out bool sonyaDefeated, out EscapeTalismanState? talisman) =>
        Load(folder, identity, fingerprint, out sealProgress, out originalChests, out flightPosition, out liberation, out travel,
            out islandFieldEntry, out sonyaDefeated, out talisman, out _);

    internal (int Mask, bool Won, bool Flying, ToranAirshipBerth? Berth)? Load(string folder, string identity, string fingerprint,
        out int sealProgress, out bool originalChests, out (int X, int Y)? flightPosition, out bool liberation, out SealTravel travel,
        out bool islandFieldEntry, out bool sonyaDefeated, out EscapeTalismanState? talisman, out FortressProgress fortress)
    {
        fortress = default;
        talisman = null;
        sonyaDefeated = false;
        islandFieldEntry = false;
        travel = SealTravel.Legacy;
        liberation = false;
        sealProgress = 0;
        originalChests = false;
        flightPosition = null;
        string[] fields;
        try { fields = File.ReadAllLines(Path.Combine(folder, identity + ".txt")); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if (fields.Length > 0 && fields[^1] is "fortress-v1:open" or "fortress-v1:won" or "fortress-won")
        {
            fortress = new(fields[^1] != "fortress-won", fields[^1] != "fortress-v1:open");
            Array.Resize(ref fields, fields.Length - 1);
        }
        if (fields.Length > 0 && (fields[^1].StartsWith("talisman-v1:", StringComparison.Ordinal) || fields[^1].StartsWith("talisman-v2:", StringComparison.Ordinal)))
        {
            talisman = EscapeTalismanState.Parse(fields[^1]);
            Array.Resize(ref fields, fields.Length - 1);
        }
        if (fields.Length is 8 or 9 or 10 && fields[^1] == "sonya-defeated")
        {
            sonyaDefeated = true;
            Array.Resize(ref fields, fields.Length - 1);
        }
        if (fields.Length == 8 && fields[7] == "island-field")
        {
            islandFieldEntry = true;
            Array.Resize(ref fields, 7);
        }
        if (fields.Length < 6 || fields[0] switch
        {
            LiberationVersion or ProgressiveVersion or FreeVersion => fields.Length is not (7 or 9),
            WorldFlightVersion => fields.Length != 9,
            Version or OriginalSealVersion => fields.Length != 7,
            TravelVersion or LegacyVersion => fields.Length != 6,
            _ => true
        } ||
            fields[1] != fingerprint ||
            !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int mask) ||
            fields[3] is not ("exploring" or "won") || fields[4] is not ("landed" or "flying"))
            throw new InvalidDataException("The discovery record does not match this save.");
        liberation = fields[0] == LiberationVersion;
        travel = fields[0] switch { ProgressiveVersion => SealTravel.Progressive, FreeVersion => SealTravel.Free, _ => SealTravel.Legacy };
        originalChests = travel == SealTravel.Legacy && !liberation && fields[0] != Version;
        if (fields.Length == 9)
        {
            originalChests = fields[7] switch
            {
                "original" => true,
                "current" => false,
                _ => throw new InvalidDataException("Invalid saved liberation seal layout.")
            };
            string[] point = fields[8].Split(',');
            if (point.Length != 2 || !int.TryParse(point[0], NumberStyles.None, CultureInfo.InvariantCulture, out int wx)
                || !int.TryParse(point[1], NumberStyles.None, CultureInfo.InvariantCulture, out int wy))
                throw new InvalidDataException("Invalid saved airship world position.");
            flightPosition = (wx, wy);
        }
        if (talisman != null && (travel == SealTravel.Legacy || liberation || talisman.Entrance is { Valid: false }))
            throw new InvalidDataException("Invalid Escape Talisman rules.");
        if (sonyaDefeated && (travel == SealTravel.Legacy || liberation)) throw new InvalidDataException("Invalid Seven Seals boss completion.");
        if (fortress != default && (travel == SealTravel.Legacy || liberation)) throw new InvalidDataException("Invalid Pirates' Fortress progress.");
        if (travel != SealTravel.Legacy && originalChests)
            throw new InvalidDataException("Invalid Seven Seals chest layout.");
        if (liberation && (fields[6] != "0" || originalChests))
            throw new InvalidDataException("Liberation campaigns cannot contain Seven Seals progress.");
        if (fields[0] is ProgressiveVersion or FreeVersion or WorldFlightVersion or Version or OriginalSealVersion && (!int.TryParse(fields[6], NumberStyles.None, CultureInfo.InvariantCulture, out sealProgress)
            || !LiberationSealPlan.Valid(sealProgress))) throw new InvalidDataException("Invalid saved liberation seals.");
        bool won = fields[3] == "won";
        bool flying = fields[4] == "flying";
        ToranAirshipBerth? berth = null;
        if (fields[5] != "unbuilt")
        {
            string[] coordinates = fields[5].Split(',');
            if (coordinates.Length != 3 || !byte.TryParse(coordinates[0], NumberStyles.None, CultureInfo.InvariantCulture, out byte area)
                || !ushort.TryParse(coordinates[1], NumberStyles.None, CultureInfo.InvariantCulture, out ushort x)
                || !ushort.TryParse(coordinates[2], NumberStyles.None, CultureInfo.InvariantCulture, out ushort y))
                throw new InvalidDataException("Invalid airship parking location.");
            berth = new(area, x, y);
        }
        Validate(mask, flying, berth, flightPosition);
        if (islandFieldEntry && (liberation || flying))
            throw new InvalidDataException("Invalid island field provenance.");
        if (fields[0] == LegacyVersion ? berth.HasValue && !HasLegacyCore(mask) : !berth.HasValue)
            throw new InvalidDataException("Invalid airship ownership in the discovery record.");
        // Loading never rewrites the original file. An unbuilt legacy ship is waiting at the capital.
        return (mask, won, flying, berth ?? ToranAirshipBerths.Gregminster);
    }

    internal void Store(string folder, string identity, string fingerprint, int mask, bool won, bool flying = false,
        ToranAirshipBerth? berth = null, int sealProgress = 0, bool? originalChests = null, (int X, int Y)? flightPosition = null,
        bool liberation = false, SealTravel travel = SealTravel.Legacy, bool islandFieldEntry = false, bool sonyaDefeated = false,
        EscapeTalismanState? talisman = null, FortressProgress fortress = default)
    {
        if (islandFieldEntry && (liberation || flying))
            throw new InvalidDataException("Invalid island field provenance.");
        if (talisman != null && (travel == SealTravel.Legacy || liberation || talisman.Entrance is { Valid: false }))
            throw new InvalidDataException("Invalid Escape Talisman rules.");
        if (sonyaDefeated && (travel == SealTravel.Legacy || liberation)) throw new InvalidDataException("Invalid Seven Seals boss completion.");
        if (fortress != default && (travel == SealTravel.Legacy || liberation)) throw new InvalidDataException("Invalid Pirates' Fortress progress.");
        if (travel != SealTravel.Legacy && (liberation || originalChests == true || !Enum.IsDefined(travel)))
            throw new InvalidDataException("Invalid Seven Seals travel rules.");
        if (liberation && (sealProgress != 0 || originalChests == true))
            throw new InvalidDataException("Liberation campaigns cannot contain Seven Seals progress.");
        if (!LiberationSealPlan.Valid(sealProgress)) throw new InvalidDataException("Invalid liberation seal progress.");
        berth ??= ToranAirshipBerths.Gregminster;
        Validate(mask, flying, berth, flightPosition);
        if (Load(folder, identity, fingerprint, out int savedSeals, out bool previousLayout, out var savedPosition, out bool oldMode, out var oldTravel, out bool oldIsland, out bool oldSonya, out var oldTalisman, out var oldFortress) is { } previous)
        {
            if (oldFortress != fortress || oldTalisman != talisman || oldSonya != sonyaDefeated || oldIsland != islandFieldEntry || oldTravel != travel || oldMode != liberation || previous != (mask, won, flying, berth) || savedSeals != sealProgress || savedPosition != flightPosition ||
                (originalChests.HasValue && originalChests != previousLayout)) throw new InvalidDataException("This save already has different discovery progress.");
            return;
        }
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, identity + ".txt");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.WriteLine(travel == SealTravel.Progressive ? ProgressiveVersion : travel == SealTravel.Free ? FreeVersion :
                    liberation ? LiberationVersion : flightPosition.HasValue ? WorldFlightVersion : originalChests == true ? OriginalSealVersion : Version);
                writer.WriteLine(fingerprint);
                writer.WriteLine(mask.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine(won ? "won" : "exploring");
                writer.WriteLine(flying ? "flying" : "landed");
                var b = berth.Value;
                writer.WriteLine(FormattableString.Invariant($"{b.Area},{b.X},{b.Y}"));
                writer.WriteLine(sealProgress.ToString(CultureInfo.InvariantCulture));
                if (flightPosition is { } p)
                {
                    writer.WriteLine(originalChests == true ? "original" : "current");
                    writer.WriteLine(FormattableString.Invariant($"{p.X},{p.Y}"));
                }
                if (islandFieldEntry) writer.WriteLine("island-field");
                if (sonyaDefeated) writer.WriteLine("sonya-defeated");
                if (talisman != null) writer.WriteLine(talisman.ToString());
                if (fortress.Layout) writer.WriteLine(fortress.Defeated ? "fortress-v1:won" : "fortress-v1:open");
                else if (fortress.Defeated) writer.WriteLine("fortress-won");
                writer.Flush();
                stream.Flush(true);
            }
            try { File.Move(temp, path); }
            catch (IOException) when (Load(folder, identity, fingerprint, out int existing, out bool oldLayout, out var oldPosition, out bool raceMode, out var raceTravel, out bool raceIsland, out bool raceSonya, out var raceTalisman, out var raceFortress) == (mask, won, flying, berth)
                && raceFortress == fortress && raceTalisman == talisman && raceSonya == sonyaDefeated && raceIsland == islandFieldEntry && raceTravel == travel && raceMode == liberation && existing == sealProgress && oldLayout == (originalChests == true) && oldPosition == flightPosition)
            { }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
