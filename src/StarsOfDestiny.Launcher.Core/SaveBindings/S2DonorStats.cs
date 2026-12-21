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

/// <summary>Replays native S2 donor growth from original level-one asset rows.</summary>
internal static class S2DonorStats
{
    private static readonly Tables Data = LoadTables();

    internal static IReadOnlyList<StatChange> Rebuild(JsonObject root, ShuffleProfile profile, RebuildRecruitRolls? rolls)
    {
        if (profile.Game != BindingGame.SuikodenII) throw new InvalidDataException("Suikoden II stat rebuilding needs an S2 shuffle.");
        JsonObject characters = root["chara_data"] as JsonObject ?? throw new InvalidDataException("Missing S2 character data.");
        JsonArray variables = characters["c_varia_dat"] as JsonArray ?? throw new InvalidDataException("Missing S2 saved character rows.");
        if (variables.Count < 84) throw new InvalidDataException("The S2 save has incomplete character rows.");
        var changes = new List<StatChange>();
        foreach (var pair in (rolls?.Assignments ?? profile.Assignments).OrderBy(p => p.Key))
        {
            int role = pair.Key, donor = pair.Value;
            if (role >= 80 || (role == 1 || donor == 1) && rolls?.RebuildHero(donor) != true) continue;
            if (role < 1 || donor < 1 || donor >= 80 || Data.Characters[donor].Id != donor)
                throw new InvalidDataException("The S2 profile contains an unsupported donor role.");
            JsonObject row = variables[role] as JsonObject ?? throw new InvalidDataException("Missing S2 saved character row " + role);
            int level = Integer(row, "level", 1, 99), experience = Integer(row, "exp", 0, ushort.MaxValue);
            int oldMaxHp = Integer(row, "max_hp", 1, ushort.MaxValue), oldHp = Integer(row, "now_hp", 0, oldMaxHp);
            int[] oldStats = Bytes(row, "para", 7), oldMp = Bytes(row, "mp", 4);
            foreach (int packed in oldMp)
                if ((packed >> 4) > (packed & 15)) throw new InvalidDataException("S2 saved MP exceeds its stored capacity.");
            var start = Data.Characters[rolls?.Source(donor, 0) ?? donor];
            var rates = Data.Characters[rolls?.Growth(donor) ?? donor].Growth;
            if (start.StartLevel != 1 || start.Stats.Length != 7 || rates.Length != 4 || start.MaxHp <= 0)
                throw new InvalidDataException("The original S2 donor data is incomplete.");
            int[] stats = Enumerable.Range(0, 7).Select(i =>
                Data.Characters[rolls?.Source(donor, i + 1) ?? donor].Stats[i]).ToArray();
            int maximumHp = start.MaxHp;
            var random = new StatRng(profile.Seed, profile.Game, role, donor);
            for (int nextLevel = 2; nextLevel <= level; nextLevel++)
            {
                int hpType = rates[3] & 15;
                int hpIndex = hpType * 3 + (nextLevel < 20 ? 0 : nextLevel < 60 ? 1 : 2);
                maximumHp = Math.Min(999, maximumHp + (Data.HpUp[hpIndex] + random.Next(512)) / 256);
                for (int stat = 0; stat < 7; stat++)
                {
                    int growth = stat % 2 == 0 ? rates[stat / 2] >> 4 : rates[stat / 2] & 15;
                    int index = GrowthIndex(nextLevel, growth);
                    stats[stat] = Math.Min(255, stats[stat] + (Data.StatUp[index] + random.Next(256)) / 256);
                }
            }
            int[] capacity = level == 1 ? new int[4] : Data.MpThresholds.Select(t => t.Count(threshold => threshold <= stats[1])).ToArray();
            int[] mp = new int[4];
            for (int rank = 0; rank < 4; rank++)
            {
                int spent = (oldMp[rank] & 15) - (oldMp[rank] >> 4);
                int remaining = Math.Clamp(capacity[rank] - spent, 0, capacity[rank]);
                mp[rank] = (remaining << 4) | capacity[rank];
            }
            int hp = oldHp == 0 ? 0 : Math.Clamp((int)(((long)oldHp * maximumHp + oldMaxHp / 2) / oldMaxHp), 1, maximumHp);
            row["max_hp"] = maximumHp; row["now_hp"] = hp;
            row["para"] = Array(stats); row["mp"] = Array(mp);
            // Fixed tables remain canonical. The existing mod selects the donor's
            // c_kotei_dat on replay; permuting them here would apply it twice.
            changes.Add(new StatChange(role, donor, level, experience, oldMaxHp, maximumHp, oldStats, stats,
                "POW / MAG / DEF / MDEF / AGI / SPD / LUK. Saved HP percentage and spent spell charges retained." + rolls?.Detail(donor)));
        }
        return changes.AsReadOnly();
    }

    internal static int GrowthIndex(int level, int growth) => growth switch
    {
        13 or 15 => 0, // Native GetParaSeicyoIndex returns its initialized zero index.
        14 when level >= 80 => 45,
        _ => growth * 3 + (level < (growth is 9 or 10 ? 15 : 20) ? 0 : level < 60 ? 1 : 2)
    };

    private static int Integer(JsonObject row, string field, int minimum, int maximum)
    {
        if (row[field] is not JsonValue value || !value.TryGetValue<int>(out int number) || number < minimum || number > maximum)
            throw new InvalidDataException("Invalid S2 saved " + field + ".");
        return number;
    }
    private static int[] Bytes(JsonObject row, string field, int length)
    {
        if (row[field] is not JsonArray values || values.Count != length) throw new InvalidDataException("Invalid S2 saved " + field + " array.");
        return values.Select(value => value is JsonValue entry && entry.TryGetValue<int>(out int number) && number is >= 0 and <= 255
            ? number : throw new InvalidDataException("Invalid S2 saved byte in " + field + ".")).ToArray();
    }
    private static JsonArray Array(IEnumerable<int> values)
    { var result = new JsonArray(); foreach (int value in values) result.Add(value); return result; }
    private static Tables LoadTables()
    {
        Assembly assembly = typeof(S2DonorStats).Assembly;
        string name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("Data.S2DonorStats.json", StringComparison.Ordinal));
        using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException("Original S2 donor data is missing.");
        Tables data = JsonSerializer.Deserialize<Tables>(stream) ?? throw new InvalidDataException("Original S2 donor data is empty.");
        if (data.Build != BindingDocument.SupportedBuild || data.HpUp.Length != 48 || data.StatUp.Length != 49
            || data.MpThresholds.Length != 4 || data.MpThresholds.Any(row => row.Length != 9) || data.Characters.Length != 85)
            throw new InvalidDataException("Original S2 donor data does not match the supported game build.");
        return data;
    }
    private sealed class Tables
    {
        public Tables() { }
        public string Build { get; set; } = "";
        public int[] HpUp { get; set; } = [];
        public int[] StatUp { get; set; } = [];
        public int[][] MpThresholds { get; set; } = [];
        public CharacterRow[] Characters { get; set; } = [];
    }
    private sealed class CharacterRow
    {
        public CharacterRow() { }
        public int Id { get; set; }
        public int StartLevel { get; set; }
        public int MaxHp { get; set; }
        public int[] Stats { get; set; } = [];
        public int[] Growth { get; set; } = [];
    }
}
