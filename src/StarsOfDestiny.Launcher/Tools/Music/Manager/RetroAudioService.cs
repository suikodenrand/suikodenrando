using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace StarsOfDestiny.Music.Manager;

internal sealed class RetroMetadata
{
    public string Format { get; set; } = "";
    public string Title { get; set; } = "";
    public string Game { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Comments { get; set; } = "";
    public int SubsongCount { get; set; } = 1;
    public int DefaultSubsong { get; set; } = 1;
    public List<RetroTrack> Tracks { get; set; } = new();
    public double? TagDurationSeconds { get; set; }
    public double? TagFadeSeconds { get; set; }
    public double RecommendedDurationSeconds { get; set; } = 120;
    public double RecommendedFadeSeconds { get; set; } = 5;
    public string SourceSha256 { get; set; } = "";
    public List<string> Warnings { get; set; } = new();
}

internal sealed class RetroTrack
{
    public int Index { get; set; } = 1;
    public int NativeSubsong { get; set; }
    public string Label { get; set; } = "";
    public double? TagDurationSeconds { get; set; }
    public double? TagFadeSeconds { get; set; }
    public double RecommendedDurationSeconds { get; set; } = 120;
    public double RecommendedFadeSeconds { get; set; } = 5;
}

internal sealed record RetroRenderPlan(RetroMetadata Metadata, RetroTrack SelectedTrack, double DurationSeconds, double FadeSeconds);

internal static class RetroAudioService
{
    private const int MaximumMetadataCharacters = 4 * 1024 * 1024;
    private static readonly string[] Extensions = { ".nsf", ".nsfe", ".spc", ".psf", ".minipsf", ".psf2", ".minipsf2" };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, MaxDepth = 24 };



    internal static bool Supports(string source) => !string.IsNullOrWhiteSpace(source) && Extensions.Contains(Path.GetExtension(source), StringComparer.OrdinalIgnoreCase);

    internal static async Task<RetroMetadata> ProbeAsync(string source, CancellationToken cancellationToken, string? gameFolder = null)
    {
        string input = ValidateSource(source);
        string extension = Path.GetExtension(input).ToLowerInvariant();
        string before = await HashAsync(input, cancellationToken).ConfigureAwait(false);
        string helper = extension is ".nsf" or ".nsfe" ? "NsfProbe32.exe" : extension == ".spc" ? "SpcDecoder32.exe" : "PsfProbe32.exe";
        var args = extension == ".spc" ? new[] { "probe", "--source", input } : new[] { "probe", input };
        string json = await RunAsync(MusicTools.Resolve(gameFolder, "retro"), helper, args, TimeSpan.FromSeconds(60), cancellationToken, null, 0).ConfigureAwait(false);
        RetroMetadata metadata;
        try { metadata = JsonSerializer.Deserialize<RetroMetadata>(json.TrimStart('\uFEFF'), JsonOptions) ?? throw new JsonException("Empty metadata."); }
        catch (JsonException error) { throw new InvalidDataException("The retro music reader returned invalid metadata.", error); }
        NormalizeMetadata(metadata, Path.GetFileNameWithoutExtension(input), extension);
        if (!string.Equals(before, await HashAsync(input, cancellationToken).ConfigureAwait(false), StringComparison.Ordinal))
            throw new IOException("The selected music file changed while its information was being read. Select it again.");
        metadata.SourceSha256 = before;
        return metadata;
    }

    internal static async Task RenderAsync(RetroRenderPlan plan, string source, string outputWav, string ownedWorkDir, string pluginFolder,
        CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!double.IsFinite(plan.DurationSeconds) || plan.DurationSeconds < 1 || plan.DurationSeconds > 1800 ||
            !double.IsFinite(plan.FadeSeconds) || plan.FadeSeconds < 0 || plan.FadeSeconds > 60)
            throw new ArgumentOutOfRangeException(nameof(plan), "Choose a render length from 1 to 1800 seconds and a fade from 0 to 60 seconds.");
        if (plan.Metadata == null || plan.SelectedTrack == null || !plan.Metadata.Tracks.Any(track =>
            track.Index == plan.SelectedTrack.Index && track.NativeSubsong == plan.SelectedTrack.NativeSubsong))
            throw new InvalidDataException("Choose a track from the selected music file.");
        string input = ValidateSource(source);
        string output = Path.GetFullPath(outputWav);
        string work = Path.GetFullPath(ownedWorkDir);
        if (File.Exists(output) || Directory.Exists(output)) throw new IOException("The temporary audio destination already exists; it was preserved.");
        if (Directory.Exists(work) || File.Exists(work)) throw new IOException("The retro decoder requires a new private work directory.");
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase)) throw new IOException("The source music cannot be used as the render destination.");
        string before = await HashAsync(input, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(plan.Metadata.SourceSha256) && !string.Equals(before, plan.Metadata.SourceSha256, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The music file changed after it was selected. Select it again before importing.");
        string folder = Path.GetFullPath(pluginFolder);
        string extension = Path.GetExtension(input).ToLowerInvariant();
        bool spc = extension == ".spc";
        bool nsf = extension is ".nsf" or ".nsfe";
        string decoderName = spc ? "SNESAPU.DLL" : nsf ? "in_NotSoFatso.dll" : "in_psf.dll";
        string decoder = Path.Combine(folder, decoderName);
        if (!File.Exists(decoder)) throw new FileNotFoundException($"The bundled console decoder {decoderName} is missing. Reinstall Music Manager from the full ZIP.", decoder);
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? throw new IOException("The render destination has no folder."));
        var args = new List<string> { "render", "--decoder", decoder, "--source", input, "--output", output,
            "--duration-seconds", plan.DurationSeconds.ToString("R", CultureInfo.InvariantCulture),
            "--fade-seconds", plan.FadeSeconds.ToString("R", CultureInfo.InvariantCulture) };
        if (spc)
        {
            if (plan.SelectedTrack.Index != 1 || plan.SelectedTrack.NativeSubsong != 0) throw new InvalidDataException("SPC files contain one snapshot track.");
            Directory.CreateDirectory(work);
        }
        else
        {
            args.AddRange(new[] { "--kind", nsf ? "nsf" : "psf", "--native-track", plan.SelectedTrack.NativeSubsong.ToString(CultureInfo.InvariantCulture), "--work-directory", work });
        }
        progress?.Report($"Rendering {plan.Metadata.Format}: {plan.SelectedTrack.Label}…");
        double total = plan.DurationSeconds + plan.FadeSeconds;
        await RunAsync(Path.GetDirectoryName(folder)!, spc ? "SpcDecoder32.exe" : "WinampRenderer32.exe", args,
            TimeSpan.FromSeconds(Math.Min(900, 60 + total * 4)), cancellationToken, progress, total).ConfigureAwait(false);
        ValidateWave(output, total);
        if (!string.Equals(before, await HashAsync(input, cancellationToken).ConfigureAwait(false), StringComparison.Ordinal))
            throw new IOException("The source music changed while rendering. The import was not completed.");
        progress?.Report("Retro music rendered. Preparing loudness normalization…");
    }

    private static string ValidateSource(string source)
    {
        if (!Supports(source)) throw new InvalidDataException("Choose an NSF, NSFE, SPC, PSF, miniPSF, PSF2 or miniPSF2 file.");
        string full = Path.GetFullPath(source);
        if (!File.Exists(full)) throw new FileNotFoundException("The selected retro music file was not found.", full);
        return full;
    }

    private static bool ValidBody(double value) => double.IsFinite(value) && value >= 1 && value <= 1800;
    private static bool ValidFade(double value) => double.IsFinite(value) && value >= 0 && value <= 60;
    private static void NormalizeMetadata(RetroMetadata data, string fallbackTitle, string extension)
    {
        data.Format = data.Format?.ToUpperInvariant() ?? "";
        if (data.Format == "PSF1") data.Format = "PSF";
        if (data.Format is not ("NSF" or "NSFE" or "SPC" or "PSF" or "PSF2"))
            data.Format = extension == ".spc" ? "SPC" : extension is ".nsf" or ".nsfe" ? extension.TrimStart('.').ToUpperInvariant() : extension.EndsWith('2') ? "PSF2" : "PSF";
        data.Title = string.IsNullOrWhiteSpace(data.Title) ? fallbackTitle : data.Title;
        data.Game ??= ""; data.Artist ??= ""; data.Comments ??= ""; data.Warnings ??= new();
        if (data.TagDurationSeconds.HasValue && !ValidBody(data.TagDurationSeconds.Value)) data.TagDurationSeconds = null;
        if (data.TagFadeSeconds.HasValue && !ValidFade(data.TagFadeSeconds.Value)) data.TagFadeSeconds = null;
        if (!ValidBody(data.RecommendedDurationSeconds)) data.RecommendedDurationSeconds = data.TagDurationSeconds ?? 120;
        if (!ValidFade(data.RecommendedFadeSeconds)) data.RecommendedFadeSeconds = data.TagFadeSeconds ?? 5;
        data.Tracks ??= new();
        if (data.Tracks.Count == 0) data.Tracks.Add(new RetroTrack
        {
            Label = data.Title,
            TagDurationSeconds = data.TagDurationSeconds,
            TagFadeSeconds = data.TagFadeSeconds,
            RecommendedDurationSeconds = data.RecommendedDurationSeconds,
            RecommendedFadeSeconds = data.RecommendedFadeSeconds
        });
        if (data.Tracks.Count > 4096 || data.Tracks.Any(track => track == null || track.Index < 1 || track.NativeSubsong < 0 || track.NativeSubsong > 254) || data.Tracks.Select(track => track.Index).Distinct().Count() != data.Tracks.Count)
            throw new InvalidDataException("The retro music reader returned an invalid track list.");
        foreach (var track in data.Tracks)
        {
            track.Label = string.IsNullOrWhiteSpace(track.Label) ? $"Track {track.Index}" : track.Label;
            if (track.TagDurationSeconds.HasValue && !ValidBody(track.TagDurationSeconds.Value)) track.TagDurationSeconds = null;
            if (track.TagFadeSeconds.HasValue && !ValidFade(track.TagFadeSeconds.Value)) track.TagFadeSeconds = null;
            if (!ValidBody(track.RecommendedDurationSeconds)) track.RecommendedDurationSeconds = track.TagDurationSeconds ?? data.RecommendedDurationSeconds;
            if (!ValidFade(track.RecommendedFadeSeconds)) track.RecommendedFadeSeconds = track.TagFadeSeconds ?? data.RecommendedFadeSeconds;
        }
        data.SubsongCount = data.Tracks.Count;
        if (!data.Tracks.Any(track => track.Index == data.DefaultSubsong)) data.DefaultSubsong = data.Tracks[0].Index;
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false)).ToLowerInvariant();
    }

    private static async Task<string> RunAsync(string toolFolder, string helperName, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancellationToken,
        IProgress<string>? progress, double duration)
    {
        string helper = Path.Combine(toolFolder, helperName);
        if (!File.Exists(helper)) throw new FileNotFoundException($"The retro music helper {helperName} is missing. Install the complete Music Manager build.", helper);
        var start = new ProcessStartInfo(helper)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = Path.GetDirectoryName(helper)!
        };
        foreach (string arg in arguments) start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        cancellationToken.ThrowIfCancellationRequested();
        if (!process.Start()) throw new IOException("The retro music decoder could not start.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        Task<string> stdout = ReadOutputAsync(process.StandardOutput, MaximumMetadataCharacters, null, 0);
        Task<string> stderr = ReadOutputAsync(process.StandardError, 128 * 1024, progress, duration);
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            string output = await stdout.ConfigureAwait(false);
            string error = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidDataException("Retro music could not be decoded: " + ErrorText(error));
            return output;
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await SettleAsync(stdout, stderr).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("The retro music decoder took too long. Try a shorter render length.");
        }
        catch
        {
            Kill(process);
            await SettleAsync(stdout, stderr).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader, int limit, IProgress<string>? progress, double duration)
    {
        var text = new StringBuilder();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is string line)
        {
            if (text.Length + line.Length + 1 > limit) throw new InvalidDataException("The retro music helper returned too much diagnostic output.");
            text.AppendLine(line);
            if (duration > 0 && line.StartsWith("rendered-seconds=", StringComparison.Ordinal) &&
                double.TryParse(line.AsSpan(17), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                progress?.Report($"Rendering console music: {seconds:0.0} / {duration:0.0} seconds…");
        }
        return text.ToString();
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { try { process.Kill(); } catch { } }
    }
    private static async Task SettleAsync(Task<string> stdout, Task<string> stderr)
    {
        try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); } catch { }
    }
    private static string ErrorText(string error)
    {
        if (string.IsNullOrWhiteSpace(error)) return "The decoder exited without an error message. Check the selected plugin and companion library files.";
        try
        {
            using var document = JsonDocument.Parse(error);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var message) &&
                message.ValueKind == JsonValueKind.String && message.GetString() is string detail &&
                !string.IsNullOrWhiteSpace(detail))
                error = detail;
        }
        catch (JsonException)
        {
            // Some decoders write plain text to stderr.
        }
        error = error.Trim();
        return error.Length > 3000 ? error[^3000..] : error;
    }

    private static void ValidateWave(string output, double maximumDuration)
    {
        using var stream = File.OpenRead(output);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (stream.Length < 44 || reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("The retro decoder did not produce a complete WAV file.");
        reader.ReadUInt32();
        if (reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("The retro decoder output is not WAV audio.");
        int rate = 0, align = 0;
        bool data = false;
        for (int count = 0; count < 64 && stream.Position + 8 <= stream.Length; count++)
        {
            uint id = reader.ReadUInt32(), length = reader.ReadUInt32();
            long end = stream.Position + length;
            if (end > stream.Length) throw new InvalidDataException("The retro decoder output was truncated.");
            if (id == 0x20746d66)
            {
                if (length < 16 || reader.ReadUInt16() != 1) throw new InvalidDataException("The retro decoder did not produce ordinary PCM audio.");
                int channels = reader.ReadUInt16(); rate = reader.ReadInt32(); reader.ReadInt32(); align = reader.ReadUInt16(); int bits = reader.ReadUInt16();
                if (channels < 1 || channels > 8 || rate < 8000 || rate > 192000 || bits != 16 || align != channels * 2) throw new InvalidDataException("The retro decoder returned an unsupported audio format.");
            }
            else if (id == 0x61746164)
            {
                if (rate == 0 || align == 0 || length == 0 || length % align != 0 || length / (double)align / rate > maximumDuration + 1)
                    throw new InvalidDataException("The retro decoder returned an invalid or unexpectedly long recording.");
                data = true;
            }
            stream.Position = end + (length & 1);
        }
        if (!data) throw new InvalidDataException("The retro decoder produced no audio samples.");
    }
}
