using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SaveBindingEditor.Core;

/// <summary>A read-only snapshot of a normal native save or decoded save export.</summary>
public sealed class NativeSaveDocument
{
    private readonly byte[] _sourceBytes;
    public string Path { get; }
    public BindingGame Game { get; }
    public string SaveIdentity { get; }
    public string? FixedRosterIdentity { get; }
    public byte[] SourceBytes => (byte[])_sourceBytes.Clone();
    public string Json { get; }
    public string PlayerName { get; }
    public string Summary { get; }

    private NativeSaveDocument(string path, byte[] sourceBytes)
    {
        Path = System.IO.Path.GetFullPath(path);
        _sourceBytes = (byte[])sourceBytes.Clone();
        Json = NativeSaveCodec.Decode(sourceBytes);
        using var document = JsonDocument.Parse(Json);
        JsonElement root = document.RootElement;
        RequireUniqueProperties(root);
        try
        {
            bool s1 = root.TryGetProperty("player_base", out _) && root.TryGetProperty("member_flag", out _);
            bool s2 = root.TryGetProperty("game_data", out _) && root.TryGetProperty("chara_data", out _);
            if (s1 == s2) throw new InvalidDataException("The selected JSON is not an identifiable Suikoden I or II native save.");
            Game = s1 ? BindingGame.SuikodenI : BindingGame.SuikodenII;
            if (s1)
            {
                SaveIdentity = ComputeS1Identity(root);
                FixedRosterIdentity = ComputeS1FixedIdentity(root, SaveIdentity);
                PlayerName = String(root, "playerName");
                JsonElement party = root.GetProperty("party_data");
                Summary = $"Suikoden I · {String(root, "date_time_now")} · Area {Byte(party, "area_no")}, village {Byte(party, "vil_no")}, map {Byte(party, "map_no")} · {Int(party, "mochi_kin"):N0} potch";
            }
            else
            {
                ValidateS2(root);
                // Native JSON is compact. Lexically remove export-only indentation while
                // preserving property order, number spelling, and every string escape.
                // Parsing and serializing with another JSON library changes S2 identity.
                if (!NativeSaveCodec.HasNativeHeader(sourceBytes)) Json = CompactJson(Json);
                SaveIdentity = Hash(Encoding.UTF8.GetBytes(Json));
                JsonElement game = root.GetProperty("game_data");
                PlayerName = String(game, "bozu_name");
                Summary = $"Suikoden II · {String(root, "date_time_now")} · Area {Int(game, "area_no")}, town {Int(game, "town_no")}, map {Int(game, "map_no")} · {Int(root.GetProperty("party_data"), "gold"):N0} potch";
            }
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException("The save is missing required native fields or contains invalid field values.", ex);
        }
    }

    public static NativeSaveDocument Load(string path) => new(path, BindingJson.Read(path, NativeSaveCodec.MaximumFileBytes));

    internal static NativeSaveDocument Snapshot(string destinationPath, byte[] bytes) => new(destinationPath, bytes);

    public void EnsureUnchanged()
    {
        byte[] current = BindingJson.Read(Path, NativeSaveCodec.MaximumFileBytes);
        if (!current.AsSpan().SequenceEqual(_sourceBytes))
            throw new IOException("The selected native save changed after it was opened. Reopen it before assigning a seed.");
    }

    private static string ComputeS1Identity(JsonElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write("SRR-save-identity-v1");
            writer.Write(String(root, "playerName"));
            writer.Write(String(root, "playerCName"));
            writer.Write(String(root, "date_time_now"));
            writer.Write(root.GetProperty("playTime").GetUInt32());
            WriteBytes(writer, root, "member_flag");
            WriteBytes(writer, root, "storyFlagS");
            WriteBytes(writer, root, "tmpEventFlagS");
            JsonElement party = root.GetProperty("party_data");
            writer.Write(Byte(party, "vil_no")); writer.Write(Byte(party, "map_no")); writer.Write(Byte(party, "area_no"));
            writer.Write(Int(party, "x")); writer.Write(Int(party, "y")); writer.Write(Int(party, "mochi_kin"));
            writer.Write(Byte(party, "player_kazu"));
            WriteInt16Array(writer, party.GetProperty("chara_code"));
            WriteSByteArray(writer, party.GetProperty("narabi"));
            WriteSByteArray(writer, party.GetProperty("b_chara"));
            JsonElement bases = root.GetProperty("player_base");
            writer.Write(bases.GetArrayLength());
            foreach (JsonElement item in bases.EnumerateArray())
            {
                writer.Write(item.ValueKind != JsonValueKind.Null);
                if (item.ValueKind == JsonValueKind.Null) continue;
                writer.Write(Int(item, "chara_no")); writer.Write(Byte(item, "level")); writer.Write(UInt16(item, "exp"));
                writer.Write(UInt16(item, "hp")); writer.Write(UInt16(item, "max_hp"));
            }
        }
        return Hash(stream.ToArray());
    }

    private static string ComputeS1FixedIdentity(JsonElement root, string identity)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write("srr-fixed-roster-save-v1"); writer.Write(identity);
            JsonElement bases = root.GetProperty("player_base");
            writer.Write(bases.GetArrayLength());
            foreach (JsonElement item in bases.EnumerateArray()) WriteS1Base(writer, item);
        }
        return Hash(stream.ToArray());
    }

    private static void WriteS1Base(BinaryWriter writer, JsonElement value)
    {
        writer.Write(value.ValueKind != JsonValueKind.Null);
        if (value.ValueKind == JsonValueKind.Null) return;
        writer.Write(Int(value, "chara_no")); writer.Write(UInt16(value, "max_hp")); writer.Write(UInt16(value, "hp"));
        writer.Write(UInt16(value, "exp")); writer.Write(UInt16(value, "status"));
        writer.Write(Byte(value, "level")); writer.Write(Byte(value, "item_kazu"));
        WriteBytes(writer, value, "magic_point"); WriteBytes(writer, value, "noryoku"); WriteBytes(writer, value, "seicho_type");
        JsonElement items = value.GetProperty("item");
        writer.Write(items.ValueKind == JsonValueKind.Null ? -1 : items.GetArrayLength());
        if (items.ValueKind != JsonValueKind.Null)
            foreach (JsonElement item in items.EnumerateArray())
            {
                writer.Write(item.ValueKind != JsonValueKind.Null);
                if (item.ValueKind == JsonValueKind.Null) continue;
                writer.Write(UInt16(item, "item_id")); writer.Write(Byte(item, "soubi")); writer.Write(Byte(item, "data"));
            }
        JsonElement weapon = value.GetProperty("buki_data");
        writer.Write(weapon.ValueKind != JsonValueKind.Null);
        if (weapon.ValueKind != JsonValueKind.Null)
        {
            writer.Write(Byte(weapon, "buki_id")); writer.Write(Byte(weapon, "level")); WriteBytes(writer, weapon, "monsyo");
        }
        JsonElement rune = value.GetProperty("monsyo_data");
        writer.Write(rune.ValueKind != JsonValueKind.Null);
        if (rune.ValueKind != JsonValueKind.Null)
        {
            writer.Write(Byte(rune, "monsyo_id")); writer.Write(Byte(rune, "monsyo_level")); writer.Write(UInt16(rune, "monsyo_exp"));
        }
    }

    private static void ValidateS2(JsonElement root)
    {
        JsonElement data = root.GetProperty("chara_data");
        foreach (string field in new[] { "ckd_info", "c_kotei_dat", "c_varia_dat" })
            if (data.GetProperty(field).GetArrayLength() < 84)
                throw new InvalidDataException("The Suikoden II save has incomplete native character tables.");
        _ = root.GetProperty("party_data").GetProperty("party_cha_no").GetArrayLength();
        _ = root.GetProperty("event_flag").GetArrayLength();
        _ = root.GetProperty("game_data").GetProperty("bozu_name").GetString();
    }

    private static void WriteBytes(BinaryWriter writer, JsonElement parent, string property)
    {
        JsonElement values = parent.GetProperty(property);
        writer.Write(values.ValueKind == JsonValueKind.Null ? -1 : values.GetArrayLength());
        if (values.ValueKind != JsonValueKind.Null)
            foreach (JsonElement item in values.EnumerateArray()) writer.Write(item.GetByte());
    }

    private static void WriteInt16Array(BinaryWriter writer, JsonElement values)
    {
        writer.Write(values.GetArrayLength());
        foreach (JsonElement item in values.EnumerateArray()) writer.Write(item.GetInt16());
    }

    private static void WriteSByteArray(BinaryWriter writer, JsonElement values)
    {
        writer.Write(values.GetArrayLength());
        foreach (JsonElement item in values.EnumerateArray()) writer.Write(item.GetSByte());
    }

    private static string CompactJson(string text)
    {
        var output = new StringBuilder(text.Length);
        bool quoted = false, escaped = false;
        foreach (char c in text)
        {
            if (quoted)
            {
                output.Append(c);
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') quoted = false;
            }
            else if (c == '"') { output.Append(c); quoted = true; }
            else if (c is not (' ' or '\t' or '\r' or '\n')) output.Append(c);
        }
        return output.ToString();
    }

    private static void RequireUniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("The save contains a duplicate JSON property.");
                RequireUniqueProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) RequireUniqueProperties(item);
    }

    private static string String(JsonElement parent, string key) => parent.GetProperty(key).GetString() ?? "";
    private static byte Byte(JsonElement parent, string key) => parent.GetProperty(key).GetByte();
    private static ushort UInt16(JsonElement parent, string key) => parent.GetProperty(key).GetUInt16();
    private static int Int(JsonElement parent, string key) => parent.GetProperty(key).GetInt32();
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
