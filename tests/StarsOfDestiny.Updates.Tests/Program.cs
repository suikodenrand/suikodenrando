using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StarsOfDestiny.Launcher.Core.Updates;

if (args is ["--live"])
{
    using var live = new UpdateClient(null);
    var result = await live.LatestAsync(default);
    Console.WriteLine($"GitHub stable {result.Version} / signed metadata present: {result.HasManifest}");
    foreach (var kind in Enum.GetValues<UpdatePackage>()) Console.WriteLine(result.Find(kind));
    return;
}

int count = 0;
void Check(bool value, string name)
{
    if (!value) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    count++;
}
async Task Reject<T>(Func<Task> action, string name) where T : Exception
{
    try { await action(); }
    catch (T) { Check(true, name); return; }
    throw new InvalidOperationException("Expected " + typeof(T) + " for " + name);
}
static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

var current = new Version(1, 0, 9);
var next = new Version(1, 0, 10);
var time = DateTimeOffset.UtcNow;
var scratch = Directory.CreateTempSubdirectory("sod-update-tests-").FullName;
try
{
    var path = Path.Combine(scratch, "preferences.json");
    var prefs = UpdatePreferences.Load(path, true);
    Check(prefs.Due(time) && !UpdatePreferences.Load(path, false).Due(time), "automatic only by default in release builds");
    prefs = prefs.Checked(next, time);
    Check(!prefs.Due(time.AddHours(23)) && prefs.Due(time.AddHours(24)), "24-hour throttle");
    Check(prefs.Notify(current, time) && !prefs.Notify(next, time), "numeric version comparison, no equal-version prompt");
    prefs = prefs with { Skipped = next };
    prefs.Save(path);
    Check(UpdatePreferences.Load(path, true) == prefs && !prefs.Notify(current, time), "skip survives restart");
    Check(prefs.Checked(new Version(1, 1, 0), time).Notify(current, time), "skip applies to one release");
    prefs = prefs with { Skipped = null, RemindAfter = time.AddDays(1) };
    Check(!prefs.Notify(current, time) && prefs.Notify(current, time.AddDays(1)), "snooze expires");
    File.WriteAllText(path, "broken");
    Check(!UpdatePreferences.Load(path, true).Automatic, "damaged preferences default to offline");

    const string name = "Stars-of-Destiny-1.0.10-Setup.exe";
    const string manual = "Stars-of-Destiny-1.0.10-Mod-Only-Windows.zip";
    const string tag = "v1.0.10";
    const string prefix = StableRelease.ReleasePage + "/download/" + tag + "/";
    using var rsa = RSA.Create(3072);
    string key = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
    byte[] data = Bytes("inert setup test fixture");
    byte[] zip = Bytes("inert manual ZIP fixture");
    byte[] Manifest(string version = "1.0.10", string? hash = null, string game = StableRelease.SupportedGame) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "stars-update-v1",
            repository = StableRelease.Repository,
            version,
            game_sha256 = game,
            files = new[] { new { name, size = data.Length, sha256 = hash ?? Sha(data) },
                new { name = manual, size = zip.Length, sha256 = Sha(zip) } }
        });
    byte[] Sign(byte[] payload) => rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    var manifest = Manifest();
    var signature = Sign(manifest);
    var assets = new Dictionary<string, byte[]>
    {
        [StableRelease.Manifest] = manifest,
        [StableRelease.Signature] = signature,
        [name] = data,
        [manual] = zip
    };
    object Asset(string file, byte[] content) => new
    {
        name = file,
        state = "uploaded",
        size = content.Length,
        browser_download_url = prefix + file,
        digest = "sha256:" + Sha(content)
    };
    string Listing(string tagName = tag, bool draft = false, bool prerelease = false, bool duplicate = false) =>
        JsonSerializer.Serialize(new
        {
            tag_name = tagName,
            draft,
            prerelease,
            body = "Full notes",
            assets = assets.Select(x => Asset(x.Key, x.Value)).Concat(duplicate ? new[] { Asset(name, data) } : Array.Empty<object>())
        });
    StableRelease Parse(string json) => StableRelease.Parse(Bytes(json));
    foreach (string invalid in new[] { "v1.2", "v01.1.1", "1.0.10", "v1.0.1-rc.1", "v1.0.1.2", "package-v0.14.6-r4", "v1.0.10/other" })
        await Reject<InvalidDataException>(() => Task.FromResult(Parse(Listing(invalid))), "reject tag " + invalid);
    foreach (string invalid in new[] { Listing(draft: true), Listing(prerelease: true), Listing(duplicate: true),
        Listing().Replace("https://github.com", "https://example.org"), Listing().Replace("sha256:", "sha512:"),
        Listing().Replace("uploaded", "pending") })
        await Reject<InvalidDataException>(() => Task.FromResult(Parse(invalid)), "reject unsafe release or asset");
    await Reject<JsonException>(() => Task.FromResult(Parse("{\"draft\":true," + Listing()[1..])), "duplicate fields");
    foreach (byte[] bad in new[] { Manifest("1.0.11"), Manifest(hash: new string('a', 64)), Manifest(game: "unsupported") })
        await Reject<InvalidDataException>(() =>
        {
            Parse(Listing()).Verify(bad, Sign(bad), key, new(name, data.Length, Sha(data)));
            return Task.CompletedTask;
        }, "reject signed version, asset or game mismatch");
    await Reject<InvalidDataException>(() =>
    {
        Parse(Listing()).Verify(manifest, new byte[signature.Length], key, new(name, data.Length, Sha(data)));
        return Task.CompletedTask;
    }, "bad signature");

    static HttpResponseMessage Ok(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
    var handler = new Handler();
    using var client = new UpdateClient(key, handler);
    handler.Respond = url => url == StableRelease.LatestApi ? Ok(Bytes(Listing())) :
        Ok(assets[url[prefix.Length..]]);
    var release = await client.LatestAsync(default);
    if (OperatingSystem.IsWindows())
    {
        string sign = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../SignFixture.ps1"));
        using var tool = Process.Start(new ProcessStartInfo("pwsh")
        {
            UseShellExecute = false,
            ArgumentList = { "-NoProfile", "-File", sign, scratch }
        })!;
        await tool.WaitForExitAsync();
        Check(tool.ExitCode == 0, "publisher refuses changed packages and signs reviewed ones");
        var signed = File.ReadAllBytes(Path.Combine(scratch, "packages", StableRelease.Manifest));
        var sig = File.ReadAllBytes(Path.Combine(scratch, "packages", StableRelease.Signature));
        var pin = File.ReadAllText(Path.Combine(scratch, "public.txt"));
        release.Verify(signed, sig, pin, release.Find(UpdatePackage.Setup)!);
        release.Verify(signed, sig, pin, release.Find(UpdatePackage.Manual)!);
        Check(true, "launcher accepts both entries signed by the release tool");
    }
    Check(release.Find(UpdatePackage.Setup)?.Name == name && release.HasManifest && release.Notes == "Full notes", "read stable release");
    Task<UpdateClient.VerifiedDownload> Download(UpdatePackage kind = UpdatePackage.Setup) =>
        client.DownloadAsync(release, kind, current, scratch, null, default);
    await Reject<InvalidOperationException>(() => client.DownloadAsync(release, UpdatePackage.Setup, next, scratch, null, default), "no downgrade or reinstall");
    using var untrusted = new UpdateClient(null, new Handler());
    await Reject<InvalidOperationException>(() => untrusted.DownloadAsync(release, UpdatePackage.Setup, current, scratch, null, default), "no unpinned download");
    var download = await Download();
    Check(File.ReadAllBytes(download.Path).SequenceEqual(data) && handler.Requests.Count == 4, "signature and hashes before promotion");
    if (OperatingSystem.IsWindows()) Check(File.ReadAllText(download.Path + ":Zone.Identifier").Contains("ZoneId=3"), "Windows internet origin mark");
    int starts = 0;
    string selectedFolder = Path.GetFullPath(Path.Combine(scratch, "Second copy of the game"));
    await Reject<ArgumentException>(() => { download.StartSetup("relative", _ => starts++); return Task.CompletedTask; }, "no relative installation target");
    download.StartSetup(selectedFolder, info =>
    {
        Check(info.FileName == download.Path && info.UseShellExecute && info.Arguments == "/D=" + selectedFolder,
            "interactive setup keeps the verified game folder with spaces and uses no silent flags");
        starts++;
    });
    var manualDownload = await Download(UpdatePackage.Manual);
    await Reject<InvalidOperationException>(() => { manualDownload.StartSetup(selectedFolder, _ => starts++); return Task.CompletedTask; }, "ZIP cannot be launched");
    File.WriteAllBytes(download.Path, new byte[data.Length]);
    await Reject<InvalidDataException>(() => { download.StartSetup(selectedFolder, _ => starts++); return Task.CompletedTask; }, "recheck just before handoff");
    Check(starts == 1, "no unintended process request");
    var valid = handler.Respond;
    var invalidSignature = new byte[signature.Length];
    assets[StableRelease.Signature] = invalidSignature;
    var invalidListing = Parse(Listing());
    int before = handler.Requests.Count;
    await Reject<InvalidDataException>(() => client.DownloadAsync(invalidListing, UpdatePackage.Setup, current, scratch, null, default),
        "reject fraudulent signature even when GitHub digests match");
    Check(handler.Requests.Count == before + 2 && handler.Requests[^1].EndsWith(StableRelease.Signature, StringComparison.Ordinal),
        "reject before requesting executable bytes");
    assets[StableRelease.Signature] = signature;
    handler.Respond = url => url == prefix + name ? Ok(new byte[data.Length]) : valid(url);
    await Reject<InvalidDataException>(() => Download(), "changed payload");
    handler.Respond = url => url == prefix + name ? Ok(new byte[data.Length - 1]) : valid(url);
    await Reject<InvalidDataException>(() => Download(), "truncated payload");
    handler.Respond = url => url == prefix + name ? throw new OperationCanceledException() : valid(url);
    await Reject<OperationCanceledException>(() => Download(), "cancel asset transfer after signature verification");
    Check(!Directory.EnumerateFiles(scratch, "*.partial", SearchOption.AllDirectories).Any(), "incomplete downloads removed");
    handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://example.org/redirect") } };
    await Reject<InvalidDataException>(() => Download(), "reject external redirects");
    handler.Respond = url => url == prefix + name ? new HttpResponseMessage(HttpStatusCode.Found)
    {
        Headers = { Location = new Uri("https://release-assets.githubusercontent.com/asset") }
    } : url.EndsWith("/asset", StringComparison.Ordinal) ? Ok(data) : valid(url);
    Check(File.Exists((await Download()).Path), "GitHub release CDN redirect");
    handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
    await Reject<HttpRequestException>(() => client.LatestAsync(default), "rate limited");
    handler.Respond = _ => Ok(new byte[1024 * 1024 + 1]);
    await Reject<InvalidDataException>(() => client.LatestAsync(default), "metadata size bound");
    await Reject<OperationCanceledException>(() => client.LatestAsync(new CancellationToken(true)), "cancelled request");

    var gameRoot = Path.Combine(scratch, "game");
    string exe = Path.Combine(gameRoot, "StarsOfDestiny.Launcher.exe");
    void Put(string relative, string text)
    {
        string full = Path.Combine(gameRoot, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
    UpdatePackage? Detect(Version host) => UpdateTarget.Inspect(gameRoot, exe, current, next, _ => host).Package;
    Put("Save/account/save", "save");
    Put("BepInEx/config/randomizer.cfg", "config");
    Put("StarsOfDestiny/Suikoden I/Open World/Save/s1", "world");
    Put("StarsOfDestiny/Suikoden I/Open World/BepInEx/config/s1.cfg", "world-binding");
    Put("StarsOfDestiny/Suikoden II/Shuffle/Save/s2", "shuffle");
    Put("unrelated.txt", "unrelated");
    string archive = await UpdateStorage.BackupAsync(gameRoot, scratch, default);
    using (var reader = ZipFile.OpenRead(archive))
        Check(reader.Entries.Count == 5 && reader.GetEntry("Save/account/save") != null &&
            reader.GetEntry("BepInEx/config/randomizer.cfg") != null &&
            reader.GetEntry("StarsOfDestiny/Suikoden I/Open World/BepInEx/config/s1.cfg") != null, "paired campaign backup with standard profiles");
    await Reject<IOException>(() => UpdateStorage.BackupAsync(gameRoot, Path.Combine(gameRoot, "Save"), default), "backup outside game");
    await Reject<OperationCanceledException>(() => UpdateStorage.BackupAsync(gameRoot, scratch, new CancellationToken(true)), "backup cancellation");
    Check(Detect(current) == null, "unknown installation");
    Put("StarsOfDestiny Setup/Install.ps1", "fixture");
    Check(Detect(current) == UpdatePackage.Setup && Detect(next) == null && Detect(new Version(0, 14, 6)) == null, "setup, mixed and legacy versions");
    await Reject<InvalidDataException>(() => { UpdateTarget.ValidateReceipt(gameRoot, UpdatePackage.Setup, current); return Task.CompletedTask; }, "missing receipt");
    string[] required = { "StarsOfDestiny.Launcher.exe", "StarsOfDestiny Launcher/StarsOfDestiny.DialogueEditor.exe",
        "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.dll", "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Core.dll",
        "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Shared.dll", "BepInEx/plugins/SuikodenRandomizer/SuikodenRandomizer.Suikoden2.Core.dll" };
    foreach (string item in required) Put(item, item);
    Put("StarsOfDestiny Setup/update-install.json", JsonSerializer.Serialize(new
    {
        schema = "stars-install-v1",
        package = "Setup",
        version = current.ToString(),
        hashes = required.ToDictionary(item => item, item => Sha(Bytes(item)))
    }));
    UpdateTarget.ValidateReceipt(gameRoot, UpdatePackage.Setup, current);
    Check(true, "six matching installed files");
    Put(required[2], "modified");
    await Reject<InvalidDataException>(() => { UpdateTarget.ValidateReceipt(gameRoot, UpdatePackage.Setup, current); return Task.CompletedTask; }, "changed runtime stops setup");
    Put(required[2], required[2]);
    const string animation = "BepInEx/plugins/ShuffleAnimations.dll";
    var bundled = new Version(1, 1, 0);
    foreach (var kind in new[] { UpdatePackage.Setup, UpdatePackage.Manual })
    {
        var hashes = required.ToDictionary(item => item, item => Sha(Bytes(item)));
        void Receipt() => Put($"StarsOfDestiny {kind}/update-install.json", JsonSerializer.Serialize(new
        {
            schema = "stars-install-v1",
            package = kind.ToString(),
            version = bundled.ToString(),
            hashes
        }));
        Task Verify() { UpdateTarget.ValidateReceipt(gameRoot, kind, bundled); return Task.CompletedTask; }
        Put(animation, animation);
        Receipt();
        await Reject<InvalidDataException>(Verify, $"{kind} receipt missing animations");
        hashes.Add(animation, Sha(Bytes(animation)));
        Receipt();
        await Verify();
        Put(animation, "wrong plugin");
        await Reject<InvalidDataException>(Verify, $"{kind} wrong animations");
        File.Delete(Path.Combine(gameRoot, animation));
        await Reject<InvalidDataException>(Verify, $"{kind} missing animations");
        Put(animation, animation);
        await Verify();
    }
    UpdateTarget.ValidateReceipt(gameRoot, UpdatePackage.Launcher, bundled);
    Put("GameAssembly.dll", "unsupported fixture");
    await Reject<InvalidDataException>(() => { UpdateTarget.ValidateGame(gameRoot); return Task.CompletedTask; }, "unsupported game");
    Put("StarsOfDestiny Manual/payload-manifest.json", "{}");
    Check(Detect(current) == null, "ambiguous install");
    File.Delete(Path.Combine(gameRoot, "StarsOfDestiny Setup/Install.ps1"));
    Check(Detect(current) == UpdatePackage.Manual, "manual ZIP only");
    File.Delete(Path.Combine(gameRoot, "StarsOfDestiny Manual/payload-manifest.json"));
    Put("LAUNCHER-PROVENANCE.txt", "fixture");
    Check(Detect(current) == null && Detect(next) == UpdatePackage.Launcher, "standalone requires matching target runtime");
    Console.WriteLine($"{count} update checks passed. No installer executed.");
}
finally { Directory.Delete(scratch, true); }

internal sealed class Handler : HttpMessageHandler
{
    internal List<string> Requests { get; } = new();
    internal Func<string, HttpResponseMessage> Respond { get; set; } = _ => throw new InvalidOperationException("Unexpected HTTP");
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string url = request.RequestUri!.AbsoluteUri;
        Requests.Add(url);
        return Task.FromResult(Respond(url));
    }
}
