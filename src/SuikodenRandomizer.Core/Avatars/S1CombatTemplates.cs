using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace SuikodenRandomizer.Core.Avatars;

/// <summary>Pristine level-one values. A loaded fighter's weapon ID may already be projected.</summary>
public static class S1CombatTemplates
{
    private const string Build = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a";
    private static readonly Dictionary<int, Row> Weapons = Read("S1.Weapons", true);
    private static readonly Dictionary<int, Row> Starts = Read("S1.Stats", false);

    public static byte WeaponId(int donor) => Weapons[donor].Weapon;
    public static byte MaximumHp(int donor) => Starts[donor].Hp;
    public static byte Stat(int donor, int index) => checked((byte)Starts[donor].Stats[index]);

    private static Dictionary<int, Row> Read(string resource, bool weapons)
    {
        using var stream = typeof(S1CombatTemplates).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException("Missing " + resource);
        var table = new DataContractJsonSerializer(typeof(Table)).ReadObject(stream) as Table;
        if (table?.Build != Build || table.Schema != 1 || table.Rows?.Length != 78)
            throw new InvalidDataException("Unsupported Suikoden I combat data.");
        var result = new Dictionary<int, Row>();
        foreach (var row in table.Rows)
        {
            if (weapons ? row.Weapon is < 1 or > 79 : row.Level != 1 || row.Hp == 0 || row.Stats?.Length != 6)
                throw new InvalidDataException("Incomplete " + resource);
            result.Add(row.Id, row);
        }
        return result;
    }

    [DataContract]
    private sealed class Table
    {
        [DataMember(Name = "gameBuildSha256")] public string Build { get; set; } = "";
        [DataMember(Name = "schema")] public int Schema { get; set; }
        [DataMember(Name = "characters")] public Row[] Rows { get; set; } = Array.Empty<Row>();
    }

    [DataContract]
    private sealed class Row
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "weaponId")] public byte Weapon { get; set; }
        [DataMember(Name = "maxHp")] public byte Hp { get; set; }
        [DataMember(Name = "level")] public int Level { get; set; }
        [DataMember(Name = "stats")] public int[] Stats { get; set; } = Array.Empty<int>();
    }
}
