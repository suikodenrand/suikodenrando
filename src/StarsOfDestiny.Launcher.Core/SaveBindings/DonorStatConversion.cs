using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using StarsOfDestiny.Launcher.Core;

namespace SaveBindingEditor.Core;

public sealed record StatChange(int RoleId, int DonorId, int Level, int Experience, int OldMaxHp, int NewMaxHp,
    IReadOnlyList<int> OldStats, IReadOnlyList<int> NewStats, string Detail);
public sealed record WeaponChange(int RoleId, int DonorId, int OldWeaponId, int NewWeaponId, int WeaponLevel,
    string Range, string Detail);

public sealed class StatRebuildPreview
{
    public NativeSaveDocument Source { get; }
    public ShuffleProfile Profile { get; }
    public IReadOnlyList<StatChange> Changes { get; }
    public IReadOnlyList<WeaponChange> Weapons { get; }
    public string Algorithm { get; }
    public ShuffleSpoilerInput? Campaign { get; }
    internal RebuildPreset? Preset { get; }
    public IReadOnlyList<string> Notes { get; }
    internal string ConvertedJson { get; }

    internal StatRebuildPreview(NativeSaveDocument source, ShuffleProfile profile, string json, IReadOnlyList<StatChange> changes,
        IReadOnlyList<WeaponChange> weapons, string algorithm, RebuildPreset? preset, ShuffleSpoilerInput? campaign)
    {
        Preset = preset;
        Campaign = campaign;
        Source = source; Profile = profile; ConvertedJson = json; Changes = changes; Weapons = weapons; Algorithm = algorithm;
        Notes = new[]
        {
            "Levels, XP, saved items, armor and attached runes stay with each story role. Starting gear and rune rolls cannot replace saved gear.",
            "Rebuilt stats use the new seed. Previous growth rolls and stat-stone bonuses may be lost.",
            algorithm == DonorStatConversion.LegacyAlgorithm ? "Legacy backups keep original weapons and sharpening."
                : "Earned sharpening stays with each role. Only unused level-one recruits get starting weapon rolls. Natural weapons in Suikoden II use level 0.",
            preset?.ShuffleHeroStats == true ? "The seed sets protagonist stats, including both sides of a swap. This overrides replacement base stats."
                : preset?.UseHeroBaseStats == true && profile.IncludesProtagonist ? "When the protagonist swaps, both fighters use their own base stats and growth at the saved levels."
                : profile.IncludesProtagonist ? "The hero and the fighter taking the hero’s place keep their saved stats and gear. The game applies their weapon templates and growth rates on load."
                : "The protagonist keeps the original role.",
            campaign?.ShuffleChests == true ? "Only unopened chests use the new seed." : "Chests keep their original rewards."
        };
    }
}

public static class DonorStatConversion
{
    internal const string LegacyAlgorithm = "donor-stats-v1";
    internal const string CurrentAlgorithm = "donor-stats-v2";
    public static StatRebuildPreview Preview(NativeSaveDocument source, string seed, RebuildPreset? preset = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.EnsureUnchanged();
        SaveConversionScope.CheckSource(source, preset);
        JsonObject root = ReadRoot(source.Json);
        DateTime date = ReadDate(root);
        if (date >= DateTime.MaxValue.AddSeconds(-1))
            throw new InvalidDataException("The native checkpoint timestamp cannot be safely advanced for a converted copy.");
        return PreviewAt(source, seed, date.AddSeconds(1).ToString("yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture), preset: preset);
    }

    /// <summary>Regenerates a conversion at its allocated, persistent checkpoint timestamp.</summary>
    internal static StatRebuildPreview PreviewAt(NativeSaveDocument source, string seed, string checkpointTimestamp,
        string algorithm = CurrentAlgorithm, RebuildPreset? preset = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (algorithm is not (LegacyAlgorithm or CurrentAlgorithm)) throw new InvalidDataException("Unsupported save conversion algorithm.");
        source.EnsureUnchanged();
        JsonObject root = ReadRoot(source.Json);
        DateTime original = ReadDate(root);
        if (!DateTime.TryParseExact(checkpointTimestamp, "yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime checkpoint) || checkpoint <= original)
            throw new InvalidDataException("The converted checkpoint timestamp must be a valid native timestamp later than the source checkpoint.");
        if (preset != null && algorithm != CurrentAlgorithm)
            throw new InvalidDataException("A legacy conversion cannot contain preset settings.");
        var campaign = preset?.Resolve(source.Game, seed);
        ShuffleProfile profile = campaign?.Profile ?? ShuffleProfiles.Create(source.Game, seed, false);
        var rolls = campaign == null ? null : new RebuildRecruitRolls(campaign, source);
        IReadOnlyList<StatChange> changes = source.Game == BindingGame.SuikodenI
            ? S1DonorStats.Rebuild(root, profile, rolls) : S2DonorStats.Rebuild(root, profile, rolls);
        IReadOnlyList<WeaponChange> weapons = algorithm == LegacyAlgorithm ? [] : source.Game == BindingGame.SuikodenI
            ? S1DonorWeapons.Rebuild(root, profile, rolls) : S2DonorWeapons.Rebuild(root, profile, rolls);
        // S1's runtime identity omits six base stats and growth bytes. A distinct,
        // valid checkpoint timestamp prevents a capped-HP conversion sharing the
        // source's binding identity even when all identity-covered stats match.
        root["date_time_now"] = checkpoint.ToString("yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture);
        string json = root.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return new StatRebuildPreview(source, profile, json, changes, weapons, algorithm, preset, campaign);
    }

    /// <summary>Rebuilds the complete reviewed JSON using the timestamp carried by an encoded copy.</summary>
    internal static StatRebuildPreview RebuildEncoded(NativeSaveDocument source, string seed, byte[] encoded,
        string? algorithm = null, RebuildPreset? preset = null)
    {
        if (!NativeSaveCodec.HasNativeHeader(encoded))
            throw new InvalidDataException("A converted native save must use the game's GR_DATA encoding.");
        string json = NativeSaveCodec.Decode(encoded);
        JsonObject root = ReadRoot(json);
        string timestamp = root["date_time_now"]?.GetValue<string>() ?? throw new InvalidDataException("Missing converted checkpoint timestamp.");
        foreach (string candidate in algorithm is null ? new[] { CurrentAlgorithm, LegacyAlgorithm } : new[] { algorithm })
        {
            StatRebuildPreview preview = PreviewAt(source, seed, timestamp, candidate, preset);
            if (preview.ConvertedJson == json) return preview;
        }
        throw new InvalidDataException("The encoded copy differs from the reviewed donor conversion.");
    }

    private static JsonObject ReadRoot(string json) => JsonNode.Parse(json) as JsonObject
        ?? throw new InvalidDataException("Expected a native save object.");

    private static DateTime ReadDate(JsonObject root)
    {
        string date = root["date_time_now"]?.GetValue<string>() ?? throw new InvalidDataException("Missing native checkpoint timestamp.");
        if (!DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime result))
            throw new InvalidDataException("The native checkpoint timestamp is invalid.");
        return result;
    }
}

/// <summary>Private deterministic uniform growth-roll stream, separate from global native battle RNG.</summary>
internal sealed class StatRng
{
    private readonly byte[] _key;
    private byte[] _block = [];
    private int _offset;
    private ulong _counter;
    internal StatRng(string seed, BindingGame game, int role, int donor)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        { writer.Write("sod-import-donor-growth-v1"); writer.Write((int)game); writer.Write(seed); writer.Write(role); writer.Write(donor); }
        _key = SHA256.HashData(stream.ToArray());
    }
    internal int Next(int maxExclusive)
    {
        if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
        uint bound = (uint)maxExclusive;
        uint threshold = unchecked(0u - bound) % bound;
        uint value;
        do { value = NextUInt32(); } while (value < threshold);
        return (int)(value % bound);
    }
    private uint NextUInt32()
    {
        if (_offset == _block.Length)
        {
            byte[] input = new byte[_key.Length + 8]; _key.CopyTo(input, 0);
            BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(_key.Length), _counter++);
            _block = SHA256.HashData(input); _offset = 0;
        }
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(_block.AsSpan(_offset, 4)); _offset += 4; return value;
    }
}
