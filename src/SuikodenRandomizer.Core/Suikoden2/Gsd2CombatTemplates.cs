using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace SuikodenRandomizer.Core.Suikoden2;

/// <summary>Only the level-one difference between fighters applies at a protected new-game start.</summary>
public static class Gsd2CombatTemplates
{
    private const string Supported = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a";
    private static readonly Table Original = Read();

    public static int HpChange(int role, int actor) =>
        Original.Characters[actor].MaxHp - Original.Characters[role].MaxHp;

    public static int StatChange(int role, int actor, int stat) =>
        Original.Characters[actor].Stats[stat] - Original.Characters[role].Stats[stat];

    // Each byte packs remaining casts above capacity. Never grant back spent casts.
    public static byte UpdateCharges(byte packed, int rank, byte magic)
    {
        int capacity = 0;
        foreach (int threshold in Original.MpThresholds[rank])
            if (magic >= threshold) capacity++;
        int spent = Math.Max(0, (packed & 15) - (packed >> 4));
        return (byte)((Math.Max(0, capacity - spent) << 4) | capacity);
    }

    private static Table Read()
    {
        using var stream = typeof(Gsd2CombatTemplates).Assembly.GetManifestResourceStream("S2.Stats")
            ?? throw new InvalidDataException("Missing Suikoden II starting stats.");
        var data = new DataContractJsonSerializer(typeof(Table)).ReadObject(stream) as Table;
        if (data?.Build != Supported || data.Characters?.Length != 85 || data.MpThresholds?.Length != 4)
            throw new InvalidDataException("Unsupported Suikoden II starting stats.");
        for (int id = 1; id < 80; id++)
        {
            var row = data.Characters[id];
            if (row.Id != id || row.StartLevel != 1 || row.MaxHp < 1 || row.Stats?.Length != 7)
                throw new InvalidDataException("Incomplete Suikoden II combat template.");
        }
        foreach (var rank in data.MpThresholds)
            if (rank?.Length != 9) throw new InvalidDataException("Invalid MP thresholds.");
        return data;
    }

    [DataContract]
    private sealed class Table
    {
        [DataMember] public string Build { get; set; } = "";
        [DataMember] public Row[] Characters { get; set; } = Array.Empty<Row>();
        [DataMember] public int[][] MpThresholds { get; set; } = Array.Empty<int[]>();
    }

    [DataContract]
    private sealed class Row
    {
        [DataMember] public int Id { get; set; }
        [DataMember] public int StartLevel { get; set; }
        [DataMember] public int MaxHp { get; set; }
        [DataMember] public int[] Stats { get; set; } = Array.Empty<int>();
    }
}
