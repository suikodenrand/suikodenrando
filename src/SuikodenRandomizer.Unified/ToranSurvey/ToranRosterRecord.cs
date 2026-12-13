using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.AvatarPlugin;

// Stores canonical roles, so the fighter, equipment and death record stay paired
// even when that role uses a different donor for its name, appearance and stats.
internal sealed class ToranRosterRecord
{
    private readonly int _leader;
    private readonly Func<int, bool> _eligible;
    private readonly string _format;
    private readonly HashSet<int> _recruited;

    internal ToranRosterRecord() : this(CombatCatalog.TirId, CombatCatalog.IsNormalCombat, "open-world-party-v1") { }

    internal ToranRosterRecord(int leader, Func<int, bool> eligible, string format)
    {
        _leader = leader;
        _eligible = eligible;
        _format = format;
        _recruited = new() { leader };
    }

    private readonly HashSet<int> _lost = new();
    private readonly HashSet<(int Role, byte Area, byte Village, byte Map)> _rooms = new();
    // Preserve the original entrance in .roster, including saves with both
    // entrances recorded. Only the in-memory Field Exchange lookup folds them.
    private readonly HashSet<(int Role, (byte Area, byte Village) Asset, byte Map)> _meetings = new();

    // Entries in the HD area-village table that load the same village asset.
    // The map is the event table index within that asset, not a world-map slot.
    private static (byte, byte) VillageAsset(byte area, byte village) => (area, village) switch
    {
        (1, 7) or (11, 4) => (0, 5), // va6
        (11, 5) => (0, 6), // va7
        (0, 8) or (11, 6 or 7) => (0, 7), // va8
        (9, 1 or 4 or 6 or >= 16 and <= 30 or >= 32 and <= 34 or 38 or >= 40 and <= 48) => (1, village),
        (9, 3) => (1, 42), // vb8
        (3, 6) => (1, 3), // vb4
        (2, 6) => (1, 5), // vb6
        (2, 7) => (2, 0), // vc1
        (9, 5) => (3, 1), // vd2
        (10, 2) => (3, 2), // vd3
        (10, 1) => (10, 0), // vd4
        (7, 1) => (3, 5), // vd7
        (4, 3) => (3, 7), // ve4
        (11, 12) => (4, 4), // ve5
        (5, 0) => (3, 8), // vf1
        (9, 2) => (6, 0), // vg1
        (6, 3) => (6, 1), // vg2
        _ => (area, village)
    };

    internal bool MetHere(int role, byte area, byte village, byte map) => _meetings.Contains((role, VillageAsset(area, village), map));
    internal bool HasMeetingRoom(int role) => _rooms.Any(room => room.Role == role);
    internal void NoteRoom(int role, byte area, byte village, byte map)
    {
        if (_recruited.Contains(role) && role != _leader && !MetHere(role, area, village, map))
            RememberRoom(role, area, village, map);
    }

    private bool RememberRoom(int role, byte area, byte village, byte map)
    {
        if (!_rooms.Add((role, area, village, map))) return false;
        _meetings.Add((role, VillageAsset(area, village), map));
        return true;
    }
    internal IReadOnlyCollection<int> Recruited => _recruited;
    internal IReadOnlyCollection<int> Lost => _lost;

    internal bool Register(int role) => role != _leader && _eligible(role) && !_lost.Contains(role) && _recruited.Add(role);
    internal bool Lose(int role)
    {
        if (role == _leader || !_eligible(role) || !_recruited.Contains(role)) return false;
        return _lost.Add(role);
    }

    private static string Serialize(IEnumerable<int> roles) =>
        string.Join(",", roles.OrderBy(role => role).Select(role => role.ToString(CultureInfo.InvariantCulture)));

    private int[] Parse(string line)
    {
        if (line.Length == 0) return Array.Empty<int>();
        var roles = new HashSet<int>();
        foreach (string token in line.Split(','))
        {
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int role) ||
                (role != _leader && !_eligible(role)) || !roles.Add(role))
                throw new InvalidDataException("Invalid roster member.");
        }
        return roles.ToArray();
    }

    internal static ToranRosterRecord? Read(string directory, string identity, string fingerprint)
        => Read(directory, identity, fingerprint, new ToranRosterRecord());

    internal static ToranRosterRecord? Read(string directory, string identity, string fingerprint, ToranRosterRecord result)
    {
        string path = Path.Combine(directory, identity + ".roster");
        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if (lines.Length is not (4 or 5) || lines[0] != result._format || lines[1] != fingerprint)
            throw new InvalidDataException("Roster does not match this save.");
        var recruits = result.Parse(lines[2]);
        var lost = result.Parse(lines[3]);
        if (!recruits.Contains(result._leader) || lost.Except(recruits).Any() || lost.Contains(result._leader))
            throw new InvalidDataException("Invalid surviving party.");
        result._recruited.UnionWith(recruits);
        result._lost.UnionWith(lost);
        if (lines.Length == 5 && lines[4].Length != 0)
            foreach (string entry in lines[4].Split(','))
            {
                string[] fields = entry.Split('/');
                if (fields.Length != 4 || !byte.TryParse(fields[0], out byte role) || !result._recruited.Contains(role) ||
                    role == result._leader || !byte.TryParse(fields[1], out byte area) || !byte.TryParse(fields[2], out byte village) ||
                    !byte.TryParse(fields[3], out byte room) || !result.RememberRoom(role, area, village, room))
                    throw new InvalidDataException("Invalid recruitment room in this save.");
            }
        return result;
    }

    internal void Write(string directory, string identity, string fingerprint)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, identity + ".roster");
        if (File.Exists(path))
        {
            CheckExisting();
            return;
        }
        void CheckExisting()
        {
            var other = Read(directory, identity, fingerprint, new(_leader, _eligible, _format));
            if (other is null || !_recruited.SetEquals(other.Recruited) || !_lost.SetEquals(other.Lost) || !_rooms.SetEquals(other._rooms))
                throw new InvalidDataException("This save already has a different roster.");
        }
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.WriteLine(_format);
                writer.WriteLine(fingerprint);
                writer.WriteLine(Serialize(_recruited));
                writer.WriteLine(Serialize(_lost));
                if (_rooms.Count != 0) writer.WriteLine(string.Join(",", _rooms.OrderBy(row => row).Select(row =>
                    FormattableString.Invariant($"{row.Role}/{row.Area}/{row.Village}/{row.Map}"))));
                writer.Flush();
                stream.Flush(true);
            }
            try { File.Move(temp, path); }
            catch (IOException) when (File.Exists(path))
            {
                CheckExisting();
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
