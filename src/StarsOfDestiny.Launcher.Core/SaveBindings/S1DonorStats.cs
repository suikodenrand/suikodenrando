using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SaveBindingEditor.Core;

/// <summary>Rebuilds role bases using original Default_c starts and the native g1_level_up math.</summary>
internal static class S1DonorStats
{
    private static readonly Tables Data = ReadTables();

    internal static IReadOnlyList<StatChange> Rebuild(JsonObject root, ShuffleProfile profile, RebuildRecruitRolls? rolls)
    {
        if (profile.Game != BindingGame.SuikodenI) throw new ArgumentException("An S1 profile is required.", nameof(profile));
        if (root["player_base"] is not JsonArray bases || bases.Count != 78)
            throw new InvalidDataException("S1 donor rebuilding requires the complete native character table.");
        var rows = new Dictionary<int, JsonObject>();
        foreach (JsonNode? node in bases)
        {
            if (node is not JsonObject row) throw new InvalidDataException("S1 character table contains a missing row.");
            int id = Number(row, "chara_no", 0, 109);
            if (!rows.TryAdd(id, row)) throw new InvalidDataException("S1 character table contains duplicate role IDs.");
        }
        var assignments = rolls?.Assignments ?? profile.Assignments;
        foreach (int id in assignments.Keys)
            if (!rows.ContainsKey(id) || !Data.Characters.ContainsKey(assignments[id]))
                throw new InvalidDataException("S1 save or donor initialization table is incomplete.");

        var changes = new List<StatChange>();
        foreach (var (role, donor) in assignments.OrderBy(pair => pair.Key))
        {
            if (rolls?.RebuildHero(donor) != true && BindingDocument.KeepsCanonical(profile, role)) continue;
            JsonObject row = rows[role];
            Start initial = Data.Characters[rolls?.Source(donor, 0) ?? donor];
            int[] growth = Data.Characters[rolls?.Growth(donor) ?? donor].Growth;
            int level = Number(row, "level", 1, 99), experience = Number(row, "exp", 0, 65535);
            int oldMaxHp = Number(row, "max_hp", 1, 65535), oldHp = Number(row, "hp", 0, oldMaxHp);
            int[] oldStats = Bytes(row, "noryoku", 6), oldPoints = Bytes(row, "magic_point", 5);
            _ = Bytes(row, "seicho_type", 7);
            int[] stats = Enumerable.Range(0, 6).Select(i =>
                Data.Characters[rolls?.Source(donor, i + 1) ?? donor].Stats[i]).ToArray();
            int maxHp = initial.MaxHp;
            var random = new StatRng(profile.Seed, profile.Game, role, donor);
            for (int nextLevel = 2; nextLevel <= level; nextLevel++)
            {
                for (int stat = 0; stat < 6; stat++)
                {
                    int index = GrowthIndex(nextLevel, growth[stat]);
                    int increase = (Data.StatGrowth[index] + random.Next(256)) / 256;
                    stats[stat] = Math.Min(255, stats[stat] + increase);
                }
                // The shipped routine uses growth[0] for HP, with ordinary 20/60
                // breakpoints even when that code has special stat breakpoints.
                int hpIndex = growth[0] * 3 + (nextLevel < 20 ? 0 : nextLevel < 60 ? 1 : 2);
                maxHp += (Data.HpGrowth[hpIndex] + random.Next(512)) / 256;
            }
            if (maxHp is < 1 or > 65535) throw new InvalidDataException("The rebuilt S1 HP is outside its native range.");
            int hp = oldHp == 0 ? 0 : Math.Clamp((int)(((long)oldHp * maxHp + oldMaxHp / 2) / oldMaxHp), 1, maxHp);
            int[] points = new int[5];
            for (int tier = 1; tier <= 4; tier++)
            {
                int oldCapacity = MagicCapacity(oldStats[4], tier);
                int newCapacity = MagicCapacity(stats[4], tier);
                int spent = Math.Max(0, oldCapacity - Math.Min(oldPoints[tier], oldCapacity));
                points[tier] = Math.Max(0, newCapacity - spent);
            }
            row["max_hp"] = maxHp;
            row["hp"] = hp;
            row["noryoku"] = Array(stats);
            row["seicho_type"] = Array(growth);
            row["magic_point"] = Array(points);
            changes.Add(new StatChange(role, donor, level, experience, oldMaxHp, maxHp, oldStats, stats,
                "STR / DEX / DEF / SPD / MAG / LUK. Saved HP percentage and spent rune charges retained." + rolls?.Detail(donor)));
        }
        return changes.AsReadOnly();
    }

    internal static int GrowthIndex(int level, int code)
    {
        if (level is < 1 or > 99 || code is < 0 or > 15) throw new ArgumentOutOfRangeException(nameof(level));
        int early = code is 9 or 10 ? 15 : code == 14 ? 60 : 20;
        int late = code == 14 ? 80 : 60;
        return code * 3 + (level < early ? 0 : level < late ? 1 : 2);
    }

    internal static int MagicCapacity(int magic, int tier)
    {
        if (magic is < 0 or > 255 || tier is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(magic));
        int charges = 0;
        while (charges < 9 && magic > Data.MagicThresholds[(tier - 1) * 9 + charges]) charges++;
        return charges;
    }

    private static Tables ReadTables()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SaveBindingEditor.Core.Data.s1-donor-stats.json")
            ?? throw new InvalidDataException("The S1 donor initialization data is missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("gameBuildSha256").GetString() != BindingDocument.SupportedBuild)
            throw new InvalidDataException("The S1 donor initialization table does not match the supported build.");
        var rows = new Dictionary<int, Start>();
        foreach (JsonElement row in root.GetProperty("characters").EnumerateArray())
        {
            int id = row.GetProperty("id").GetInt32(), hp = row.GetProperty("maxHp").GetInt32();
            int[] stats = row.GetProperty("stats").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            int[] growth = row.GetProperty("growth").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (row.GetProperty("level").GetInt32() != 1 || hp is < 1 or > 65535 || stats.Length != 6 || growth.Length != 7
                || stats.Any(x => x is < 0 or > 255) || growth.Any(x => x is < 0 or > 15) || !rows.TryAdd(id, new Start(hp, stats, growth)))
                throw new InvalidDataException("The S1 donor initialization table contains invalid rows.");
        }
        int[] Read(string key, int count)
        {
            int[] values = root.GetProperty(key).EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (values.Length != count || values.Any(x => x < 0)) throw new InvalidDataException("Invalid S1 growth or magic table.");
            return values;
        }
        if (rows.Count != 78) throw new InvalidDataException("The S1 donor initialization table is incomplete.");
        return new Tables(rows, Read("hpGrowth", 48), Read("statGrowth", 48), Read("magicThresholds", 36));
    }

    private static int Number(JsonObject row, string key, int min, int max)
    {
        int value = row[key]?.GetValue<int>() ?? throw new InvalidDataException("Missing S1 field: " + key);
        if (value < min || value > max) throw new InvalidDataException("Out-of-range S1 field: " + key);
        return value;
    }
    private static int[] Bytes(JsonObject row, string key, int length)
    {
        if (row[key] is not JsonArray array || array.Count != length) throw new InvalidDataException("Invalid S1 byte array: " + key);
        int[] values = array.Select(x => x?.GetValue<int>() ?? throw new InvalidDataException("Missing S1 byte.")).ToArray();
        if (values.Any(x => x is < 0 or > 255)) throw new InvalidDataException("Out-of-range S1 byte array: " + key);
        return values;
    }
    private static JsonArray Array(IEnumerable<int> values) => new(values.Select(x => JsonValue.Create(x)).ToArray<JsonNode?>());
    private sealed record Start(int MaxHp, int[] Stats, int[] Growth);
    private sealed record Tables(IReadOnlyDictionary<int, Start> Characters, int[] HpGrowth, int[] StatGrowth, int[] MagicThresholds);
}
