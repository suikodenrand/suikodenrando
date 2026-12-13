using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace StarsOfDestiny.Launcher.Core.Updates;

public enum UpdatePackage { Setup, Manual, Launcher }

public sealed record ReleaseFile(string Name, long Size, string Sha256);

public sealed class StableRelease
{
    public const string Repository = "suikodenrand/suikodenrando";
    public const string ReleasePage = "https://github.com/" + Repository + "/releases";
    public const string LatestApi = "https://api.github.com/repos/" + Repository + "/releases/latest";
    public const string SupportedGame = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a";
    public const string Manifest = "update.json";
    public const string Signature = "update.json.sig";
    private const long MaxPackage = 512L * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 16
    };

    private sealed record Asset(string Name, long Size, string State, string BrowserDownloadUrl, string? Digest = null);
    private sealed record Listing(string TagName, bool Draft, bool Prerelease, Asset[] Assets, string? Body = null);
    private sealed record SignedListing(string Schema, string Repository, string Version, string GameSha256,
        ReleaseFile[] Files);

    private readonly Dictionary<string, ReleaseFile> files = new(StringComparer.Ordinal);
    public Version Version { get; }
    public string Notes { get; }
    public string Page => ReleasePage + "/tag/v" + Version;
    public bool HasManifest => files.ContainsKey(Manifest) && files.ContainsKey(Signature);

    private StableRelease(Version version, string notes)
    {
        Version = version;
        Notes = notes;
    }

    public string FileName(UpdatePackage package) => $"Stars-of-Destiny-{Version}-" + (package switch
    {
        UpdatePackage.Setup => "Setup.exe",
        UpdatePackage.Manual => "Mod-Only-Windows.zip",
        UpdatePackage.Launcher => "Launcher-Windows.zip",
        _ => throw new ArgumentOutOfRangeException(nameof(package))
    });

    public ReleaseFile? Find(UpdatePackage package) => files.GetValueOrDefault(FileName(package));
    internal ReleaseFile Require(string name) => files.TryGetValue(name, out var file) ? file :
        throw new InvalidDataException("This release is missing a verified " + name + ".");
    internal string Url(string name) => $"{ReleasePage}/download/v{Version}/{name}";

    public static StableRelease Parse(byte[] data)
    {
        var listing = JsonSerializer.Deserialize<Listing>(data, Json);
        if (listing is null || listing.Draft || listing.Prerelease ||
            !listing.TagName.StartsWith('v') || !Version.TryParse(listing.TagName[1..], out var version) ||
            version.Major < 1 || version.Build < 0 || version.Revision >= 0 || listing.TagName != "v" + version)
            throw new InvalidDataException("GitHub did not return a stable vMAJOR.MINOR.PATCH release.");
        var notes = listing.Body ?? "";
        var result = new StableRelease(version, new string(notes.Take(12000).Where(c =>
            c is '\r' or '\n' or '\t' || (!char.IsControl(c) && char.GetUnicodeCategory(c) !=
                System.Globalization.UnicodeCategory.Format)).ToArray()));
        var allowed = Enum.GetValues<UpdatePackage>().Select(result.FileName).Append(Manifest).Append(Signature)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var asset in listing.Assets)
        {
            if (asset is null) throw new InvalidDataException("Invalid release asset.");
            if (!allowed.Contains(asset.Name)) continue;
            var max = asset.Name switch { Manifest => 32768, Signature => 1024, _ => MaxPackage };
            if (asset.State != "uploaded" || asset.Size <= 0 || asset.Size > max ||
                asset.BrowserDownloadUrl != result.Url(asset.Name) ||
                asset.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !digest[7..].All(Uri.IsHexDigit) ||
                !result.files.TryAdd(asset.Name, new(asset.Name, asset.Size, digest[7..].ToLowerInvariant())))
                throw new InvalidDataException("The release contains an incomplete or invalid download. Check again later.");
        }
        return result;
    }

    // Verify the original bytes before parsing. Never accept a key from the feed or user preferences.
    internal void Verify(byte[] manifest, byte[] signature, string publicKey, ReleaseFile selected)
    {
        using var rsa = RSA.Create();
        byte[] key = Convert.FromBase64String(publicKey);
        rsa.ImportSubjectPublicKeyInfo(key, out int consumed);
        if (consumed != key.Length || rsa.KeySize < 3072 ||
            !rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException("The update signature could not be verified. No package was downloaded.");
        var signed = JsonSerializer.Deserialize<SignedListing>(manifest, Json);
        if (signed is null || signed.Schema != "stars-update-v1" || signed.Repository != Repository ||
            signed.Version != Version.ToString() || signed.GameSha256 != SupportedGame ||
            signed.Files.Any(f => f is null) || signed.Files.Count(f => f.Name == selected.Name) != 1 ||
            !signed.Files.Contains(selected))
            throw new InvalidDataException("The signed release does not match this game, version or download.");
    }
}
