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

/// <summary>Projects native donor weapon identity without importing another role's sharpening or rune state.</summary>
internal static class S1DonorWeapons
{
    private static readonly Tables Data = LoadTables();

    internal static IReadOnlyList<WeaponChange> Rebuild(JsonObject root, ShuffleProfile profile, RebuildRecruitRolls? rolls)
    {
        if (profile.Game != BindingGame.SuikodenI) throw new InvalidDataException("An S1 shuffle profile is required for donor weapons.");
        if (root["player_base"] is not JsonArray bases || bases.Count != 78)
            throw new InvalidDataException("S1 weapon rebuilding needs the complete native character table.");
        var rows = new Dictionary<int, JsonObject>();
        foreach (JsonNode? node in bases)
        {
            if (node is not JsonObject row || !rows.TryAdd(Number(row, "chara_no", 0, 109), row))
                throw new InvalidDataException("S1 character table contains a missing or repeated role.");
        }
        var changes = new List<WeaponChange>();
        foreach (int role in profile.RoleIds)
        {
            if (BindingDocument.KeepsCanonical(profile, role)) continue;
            int donor = profile.Assignments[role];
            if (!rows.TryGetValue(role, out var row) || !Data.Characters.TryGetValue(donor, out int id))
                throw new InvalidDataException("S1 saved role or donor weapon identity is missing.");
            JsonObject weapon = row["buki_data"] as JsonObject ?? throw new InvalidDataException("S1 saved weapon data is missing.");
            int oldId = Number(weapon, "buki_id", 1, 79);
            int before = Number(weapon, "level", 0, 16);
            int level = rolls?.StartingWeapon(role, donor, before) ?? before;
            if (before != level) weapon["level"] = level;
            if (weapon["monsyo"] is not JsonArray runes || runes.Count != 6
                || runes.Any(value => value is not JsonValue item || !item.TryGetValue<int>(out int b) || b is < 0 or > 255))
                throw new InvalidDataException("S1 saved weapon rune data is incomplete.");
            string range = Data.Weapons[id];
            weapon["buki_id"] = id;
            changes.Add(new WeaponChange(role, donor, oldId, id, level, range,
                before == level ? "The replacement brings their own weapon and range. You keep the sharpening level and any attached runes."
                    : $"Starting weapon level changed from {before} to {level} for an unused recruit."));
        }
        return changes.AsReadOnly();
    }

    private static Tables LoadTables()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SaveBindingEditor.Core.Data.s1-donor-weapons.json")
            ?? throw new InvalidDataException("The original S1 donor weapon data is missing.");
        using JsonDocument document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("gameBuildSha256").GetString() != BindingDocument.SupportedBuild)
            throw new InvalidDataException("The S1 donor weapon data does not match the supported game build.");
        var weapons = new Dictionary<int, string>();
        foreach (JsonElement row in root.GetProperty("weapons").EnumerateArray())
        {
            int id = row.GetProperty("id").GetInt32();
            string range = row.GetProperty("range").GetString() ?? "";
            string nativeRange = row.GetProperty("nativeType").GetInt32() switch { 1 => "S", 2 => "L", 3 => "M", _ => "" };
            if (id is < 1 or > 79 || nativeRange.Length == 0 || nativeRange != range || !weapons.TryAdd(id, range))
                throw new InvalidDataException("Invalid S1 weapon identity or range metadata.");
        }
        var characters = new Dictionary<int, int>();
        foreach (JsonElement row in root.GetProperty("characters").EnumerateArray())
        {
            int id = row.GetProperty("id").GetInt32(), weapon = row.GetProperty("weaponId").GetInt32();
            if (id is < 0 or > 109 || !weapons.ContainsKey(weapon) || !characters.TryAdd(id, weapon))
                throw new InvalidDataException("Invalid S1 donor weapon mapping.");
        }
        if (weapons.Count != 79 || characters.Count != 78) throw new InvalidDataException("The S1 weapon table is incomplete.");
        return new Tables(characters, weapons);
    }
    private static int Number(JsonObject row, string field, int min, int max)
    {
        if (row[field] is not JsonValue value || !value.TryGetValue<int>(out int number) || number < min || number > max)
            throw new InvalidDataException("Invalid S1 saved weapon field: " + field);
        return number;
    }
    private sealed record Tables(IReadOnlyDictionary<int, int> Characters, IReadOnlyDictionary<int, string> Weapons);
}
