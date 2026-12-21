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

/// <summary>Validates saved sharpening for donor-projected S2 weapon templates.</summary>
internal static class S2DonorWeapons
{
    private static readonly Tables Data = ReadTables();

    internal static bool IsNatural(int donor) => Data.Characters[donor].WeaponClass == 6;

    internal static IReadOnlyList<WeaponChange> Rebuild(JsonObject root, ShuffleProfile profile, RebuildRecruitRolls? rolls)
    {
        if (profile.Game != BindingGame.SuikodenII) throw new InvalidDataException("An S2 weapon profile is required.");
        JsonObject characters = root["chara_data"] as JsonObject ?? throw new InvalidDataException("Missing S2 character data.");
        JsonArray variables = characters["c_varia_dat"] as JsonArray ?? throw new InvalidDataException("Missing S2 character rows.");
        if (variables.Count < 84) throw new InvalidDataException("The S2 weapon state is incomplete.");
        var changes = new List<WeaponChange>();
        foreach (var pair in profile.Assignments.OrderBy(pair => pair.Key))
        {
            int role = pair.Key, donor = pair.Value;
            if (BindingDocument.KeepsCanonical(profile, role)) continue;
            if (role is < 1 or >= 80 || donor is < 1 or >= 80) throw new InvalidDataException("Unsupported S2 weapon-template owner.");
            JsonObject row = variables[role] as JsonObject ?? throw new InvalidDataException("Missing S2 weapon state for role " + role);
            int before = Number(row, "buki_lv", 0, 16);
            _ = Number(row, "buki_mon", 0, 255);
            var template = Data.Characters[donor];
            int after = template.WeaponClass == 6 ? 0 : Math.Max(1, rolls?.StartingWeapon(role, donor, before) ?? before);
            row["buki_lv"] = after;
            // The existing runtime publishes donor ARMS_DATA/ckd_info. These
            // saved canonical tables must not be permuted again in the copy.
            changes.Add(new WeaponChange(role, donor, role, donor, after, RangeName(template.RangeCode),
                "S2 IDs identify canonical/donor weapon-template owners; no weapon-ID field exists in saved character variables. "
                + "The runtime supplies donor weapon names and S/M/L range from ARMS_DATA. "
                + (before == after ? "Saved sharpening is kept." : template.WeaponClass == 6 ? "Natural-weapon donor uses native level 0."
                    : before == 0 && after == 1 ? "Armed donor requires at least sharpening level 1."
                    : $"Starting weapon level changed from {before} to {after} for an unused recruit.")
                + " Weapon-rune attachment and canonical static tables are kept."));
        }
        return changes.AsReadOnly();
    }

    internal static string RangeName(int code) => code switch
    {
        0 => "S",
        1 => "M",
        2 => "L",
        _ => throw new InvalidDataException("Unsupported native S2 weapon range.")
    };

    private static int Number(JsonObject row, string key, int min, int max)
    {
        int value = row[key]?.GetValue<int>() ?? throw new InvalidDataException("Missing S2 weapon field: " + key);
        if (value < min || value > max) throw new InvalidDataException("Invalid S2 weapon field: " + key);
        return value;
    }

    private static Tables ReadTables()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SaveBindingEditor.Core.Data.S2DonorWeapons.json")
            ?? throw new InvalidDataException("Original S2 weapon metadata is missing.");
        Tables tables = JsonSerializer.Deserialize<Tables>(stream) ?? throw new InvalidDataException("Original S2 weapon metadata is empty.");
        if (tables.Schema != 1 || tables.Build != BindingDocument.SupportedBuild || tables.Characters.Length != 84)
            throw new InvalidDataException("Original S2 weapon metadata does not match the supported game build.");
        for (int i = 0; i < tables.Characters.Length; i++)
        {
            Row row = tables.Characters[i];
            if (row.Id != i || row.WeaponClass is < 0 or > 15 || row.ArmsInfo.Length != 2 || row.NameKeys.Length != 3
                || row.ArmsInfo.Any(value => value is < 0 or > 255) || row.RangeCode != ((row.ArmsInfo[0] >> 4) & 3)
                || row.RangeCode is < 0 or > 2 || row.NameKeys.Any(value => value < 0))
                throw new InvalidDataException("Original S2 weapon metadata contains an invalid row.");
        }
        return tables;
    }
    private sealed class Tables
    {
        public Tables() { }
        public int Schema { get; set; }
        public string Build { get; set; } = "";
        public Row[] Characters { get; set; } = [];
    }
    private sealed class Row
    {
        public Row() { }
        public int Id { get; set; }
        public int WeaponClass { get; set; }
        public int[] ArmsInfo { get; set; } = [];
        public int[] NameKeys { get; set; } = [];
        public int RangeCode { get; set; }
    }
}
