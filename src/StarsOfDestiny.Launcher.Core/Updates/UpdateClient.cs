using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace StarsOfDestiny.Launcher.Core.Updates;

public sealed class UpdateClient : IDisposable
{
    private readonly HttpClient http;
    private readonly string? publicKey;
    public bool TrustedBuild => !string.IsNullOrWhiteSpace(publicKey);

    public UpdateClient(string? publicKey) : this(publicKey, new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        CheckCertificateRevocationList = true
    })
    { }

    internal UpdateClient(string? publicKey, HttpMessageHandler handler)
    {
        this.publicKey = publicKey;
        http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("StarsOfDestiny-Launcher");
    }

    public void Dispose() => http.Dispose();

    public async Task<StableRelease> LatestAsync(CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var buffer = new MemoryStream();
        await ReadAsync(StableRelease.LatestApi, null, buffer, null, timeout.Token).ConfigureAwait(false);
        return StableRelease.Parse(buffer.ToArray());
    }

    private async Task<byte[]> MetadataAsync(StableRelease release, string name, CancellationToken cancel)
    {
        using var buffer = new MemoryStream();
        await ReadAsync(release.Url(name), release.Require(name), buffer, null, cancel).ConfigureAwait(false);
        return buffer.ToArray();
    }

    // Only completed, verified downloads are returned to the desktop app.
    public sealed class VerifiedDownload
    {
        private readonly ReleaseFile file;
        public string Path { get; }
        public UpdatePackage Package { get; }
        public Version Version { get; }

        internal VerifiedDownload(ReleaseFile file, string path, UpdatePackage package, Version version)
        {
            this.file = file;
            Path = path;
            Package = package;
            Version = version;
        }

        public void StartSetup(string gameFolder, Action<System.Diagnostics.ProcessStartInfo> start)
        {
            if (Package != UpdatePackage.Setup) throw new InvalidOperationException("ZIP updates are manual.");
            if (!System.IO.Path.IsPathFullyQualified(gameFolder) || gameFolder.IndexOfAny(['"', '\r', '\n']) >= 0)
                throw new ArgumentException("Select the installed game folder.", nameof(gameFolder));
            UpdateStorage.RequirePlain(Path);
            // Keep Windows write/delete sharing disabled through the launch request.
            using var stream = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != file.Size || !Matches(file, SHA256.HashData(stream)))
                throw new InvalidDataException("Setup changed after verification. Download the update again.");
            start(new System.Diagnostics.ProcessStartInfo(Path)
            {
                UseShellExecute = true,
                // NSIS requires /D to be the final, unquoted argument, including spaces.
                Arguments = "/D=" + System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(gameFolder)),
                WorkingDirectory = System.IO.Path.GetDirectoryName(Path)!
            });
        }
    }

    public async Task<VerifiedDownload> DownloadAsync(StableRelease release, UpdatePackage package,
        Version installed, string destination, IProgress<int>? progress, CancellationToken cancel)
    {
        if (!TrustedBuild || release.Version <= installed)
            throw new InvalidOperationException("A trusted publisher key and a newer release are required.");
        var file = release.Require(release.FileName(package));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var manifest = await MetadataAsync(release, StableRelease.Manifest, timeout.Token).ConfigureAwait(false);
        var signature = await MetadataAsync(release, StableRelease.Signature, timeout.Token).ConfigureAwait(false);
        release.Verify(manifest, signature, publicKey!, file);

        var folder = System.IO.Path.Combine(destination, Guid.NewGuid().ToString("N"));
        UpdateStorage.CreateFolder(folder);
        if (new DriveInfo(folder).AvailableFreeSpace < file.Size)
            throw new IOException("There is not enough disk space for the update.");
        string final = System.IO.Path.Combine(folder, file.Name);
        string partial = final + ".partial";
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous))
                await ReadAsync(release.Url(file.Name), file, output, progress, timeout.Token).ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            if (OperatingSystem.IsWindows())
                File.WriteAllText(partial + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            File.Move(partial, final);
            return new VerifiedDownload(file, final, package, release.Version);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    private static bool Matches(ReleaseFile file, byte[] hash) =>
        Convert.ToHexString(hash).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);

    private async Task ReadAsync(string url, ReleaseFile? file, Stream output, IProgress<int>? progress, CancellationToken token)
    {
        using var response = await RequestAsync(url, file != null, token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new HttpRequestException("GitHub is limiting requests. Try again later.");
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException($"GitHub returned HTTP {(int)response.StatusCode}. Try again later.");
        long limit = file?.Size ?? 1024 * 1024;
        if (response.Content.Headers.ContentLength is long expected && (expected > limit || file != null && expected != limit))
            throw new InvalidDataException("Unexpected download size.");

        await using Stream source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long total = 0;
        int last = -1;
        while (true)
        {
            int read = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read == 0) break;
            total += read;
            if (total > limit) throw new InvalidDataException("The download exceeds its expected size.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            int percent = (int)(100 * total / limit);
            if (last != percent) progress?.Report(last = percent);
        }
        if (file != null && (total != limit || !Matches(file, hash.GetHashAndReset())))
            throw new InvalidDataException("Download verification failed. The size or SHA-256 is incorrect.");
    }

    private async Task<HttpResponseMessage> RequestAsync(string url, bool asset, CancellationToken token)
    {
        var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!asset || response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect))
            return response;
        using (response)
        {
            var location = response.Headers.Location;
            if (location is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "", Fragment: "" }
                || location.Host != "release-assets.githubusercontent.com")
                throw new InvalidDataException("Unexpected download redirect.");
            return await http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        }
    }
}
