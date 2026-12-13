using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StarsOfDestiny.Music.Core;

namespace StarsOfDestiny.Music.Import;

/// <summary>
/// Prepares local audio for the music library. The editable default of -18 LUFS is
/// a starting target; it is not a measurement of the game's original soundtrack.
/// Requires a separately installed FFmpeg with loudnorm and libvorbis.
/// </summary>
public sealed class FfmpegNormalizer
{
    private const int LogLimit = 65536;
    private const double LoudnessTolerance = 1.0;
    private const double PeakTolerance = 0.10;
    // Vorbis encoding may create intersample overshoots. Leave room, then measure
    // the actual encoded file and refuse any file that still misses the ceiling.
    private const double EncodingPeakHeadroom = 0.5;
    private static readonly TimeSpan PassTimeout = TimeSpan.FromMinutes(30);
    private const string AllowedDemuxers = "wav,mp3,flac,ogg,aac,aiff,ape,wv,mov,matroska,webm,asf,caf,ac3,eac3,au";
    private readonly string executablePath;

    public FfmpegNormalizer(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new ArgumentException("Choose the installed FFmpeg executable.", nameof(executablePath));
        this.executablePath = Path.GetFullPath(executablePath);
        if (!File.Exists(this.executablePath))
            throw new FileNotFoundException("FFmpeg was not found at the selected path.", this.executablePath);
        if (OperatingSystem.IsWindows() && !string.Equals(Path.GetExtension(this.executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select ffmpeg.exe, not a shell script or shortcut.", nameof(executablePath));
    }

    /// <summary>Finds an existing installation; never downloads or installs FFmpeg.</summary>
    public static string? FindExecutable()
    {
        string name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        IEnumerable<string> candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tools", name),
            Path.Combine(AppContext.BaseDirectory, name)
        };
        candidates = candidates.Concat((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => Path.Combine(path.Trim().Trim('"'), name)));
        foreach (string candidate in candidates)
        {
            try { if (File.Exists(candidate)) return Path.GetFullPath(candidate); }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException) { }
        }

        // WinGet links are not always refreshed in an already running desktop app.
        // Check the installed package's actual bin directory as a local fallback.
        if (OperatingSystem.IsWindows())
        {
            string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            try
            {
                if (Directory.Exists(packages))
                    foreach (string package in Directory.EnumerateDirectories(packages, "*FFmpeg*", SearchOption.TopDirectoryOnly))
                    {
                        string direct = Path.Combine(package, "bin", name);
                        if (File.Exists(direct)) return direct;
                        foreach (string version in Directory.EnumerateDirectories(package, "*", SearchOption.TopDirectoryOnly))
                        {
                            string candidate = Path.Combine(version, "bin", name);
                            if (File.Exists(candidate)) return candidate;
                        }
                    }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>
    /// Converts a local, regular audio file into 48 kHz stereo Vorbis. When enabled,
    /// normalization uses a measured first pass and validates the final encoded output.
    /// The caller's destination is replaced only after all checks succeed.
    /// </summary>
    public async Task<NormalizationReport> PrepareAsync(string sourcePath, string destinationOgg,
        MusicSettings settings, bool normalize, CancellationToken cancellationToken,
        IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        // The GUI may keep editing its settings object during an asynchronous
        // operation. Every pass and final acceptance use one immutable snapshot.
        settings = new MusicSettings { Enabled = settings.Enabled, TargetLufs = settings.TargetLufs, TruePeakDb = settings.TruePeakDb, LoudnessRange = settings.LoudnessRange };
        ValidateSettings(settings);
        string source = LocalPath(sourcePath, nameof(sourcePath));
        string destination = LocalPath(destinationOgg, nameof(destinationOgg));
        if (string.Equals(source, destination, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("The prepared output must be a different file from the source.", nameof(destinationOgg));
        if (!string.Equals(Path.GetExtension(destination), ".ogg", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The prepared output must have an .ogg extension.", nameof(destinationOgg));
        if (!File.Exists(source)) throw new FileNotFoundException("The source audio file was not found.", source);
        AssertNoReparsePoints(source);
        string directory = Path.GetDirectoryName(destination)!;
        AssertNoReparsePoints(directory);
        Directory.CreateDirectory(directory);
        AssertNoReparsePoints(directory);
        if (File.Exists(destination)) AssertNoReparsePoints(destination);
        // Deny writing or deleting the source while its three reads are in progress.
        using FileStream sourceLock = new(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (sourceLock.Length == 0) throw new InvalidDataException("The source audio file is empty.");
        string stage = Path.Combine(directory, "." + Path.GetFileNameWithoutExtension(destination) + "." + Guid.NewGuid().ToString("N") + ".preparing.ogg");
        try
        {
            progress?.Report("Measuring source loudness…");
            Measurement input = await MeasureAsync(source, settings, cancellationToken).ConfigureAwait(false);
            EnsureFinite(input, "The source is silent, too short, or cannot be measured reliably. Choose an audible audio file.");
            double peakTarget = Math.Max(-9.0, settings.TruePeakDb - EncodingPeakHeadroom);
            string filters = AudioFormat;
            if (normalize)
            {
                filters += ",loudnorm=I=" + Number(settings.TargetLufs) + ":TP=" + Number(peakTarget) + ":LRA=" + Number(settings.LoudnessRange)
                    + ":measured_I=" + Number(input.Integrated) + ":measured_TP=" + Number(input.TruePeak)
                    + ":measured_LRA=" + Number(input.Range) + ":measured_thresh=" + Number(input.Threshold)
                    + ":offset=" + Number(input.Offset) + ":linear=true:print_format=json";
            }
            progress?.Report(normalize ? "Normalizing and encoding 48 kHz stereo Vorbis…" : "Encoding 48 kHz stereo Vorbis…");
            List<string> encode = InputArguments(source);
            encode.AddRange(new[] { "-af", filters, "-map_metadata", "-1", "-map_chapters", "-1", "-c:a", "libvorbis", "-q:a", "5", "-ar", "48000", "-ac", "2", "-f", "ogg", "-n", stage });
            await RunAsync(encode, cancellationToken).ConfigureAwait(false);
            progress?.Report("Checking encoded loudness and true peak…");
            Measurement output = await MeasureAsync(stage, settings, cancellationToken).ConfigureAwait(false);
            EnsureFinite(output, "The encoded output could not be measured reliably.");
            if (normalize && Math.Abs(output.Integrated - settings.TargetLufs) > LoudnessTolerance)
                throw new InvalidDataException($"Encoded output measured {Number(output.Integrated)} LUFS, outside the ±{LoudnessTolerance:0.0} LU tolerance of {Number(settings.TargetLufs)} LUFS. Try a different target or source.");
            if (normalize && output.TruePeak > settings.TruePeakDb + PeakTolerance)
                throw new InvalidDataException($"Encoded output true peak {Number(output.TruePeak)} dBTP exceeds the {Number(settings.TruePeakDb)} dBTP ceiling. Try a lower peak setting.");
            cancellationToken.ThrowIfCancellationRequested();
            AssertNoReparsePoints(directory);
            if (File.Exists(destination)) AssertNoReparsePoints(destination);
            File.Move(stage, destination, overwrite: true);
            progress?.Report($"Prepared: {Number(input.Integrated)} → {Number(output.Integrated)} LUFS; {Number(output.TruePeak)} dBTP.");
            return new NormalizationReport
            {
                WasNormalized = normalize,
                InputLufs = input.Integrated,
                OutputLufs = output.Integrated,
                OutputTruePeakDb = output.TruePeak,
                DurationSeconds = output.DurationSeconds
            };
        }
        finally
        {
            // Only the uniquely named file created by this invocation is removed.
            if (File.Exists(stage)) File.Delete(stage);
        }
    }

    private const string AudioFormat = "aresample=48000,aformat=channel_layouts=stereo";

    private async Task<Measurement> MeasureAsync(string source, MusicSettings settings, CancellationToken cancellationToken)
    {
        List<string> args = InputArguments(source);
        args.AddRange(new[] { "-af", AudioFormat + ",loudnorm=I=" + Number(settings.TargetLufs) + ":TP=" + Number(Math.Max(-9.0, settings.TruePeakDb - EncodingPeakHeadroom)) + ":LRA=" + Number(settings.LoudnessRange) + ":print_format=json", "-f", "null", "-" });
        ProcessResult result = await RunAsync(args, cancellationToken).ConfigureAwait(false);
        int start = result.Error.LastIndexOf('{');
        int end = result.Error.LastIndexOf('}');
        if (start < 0 || end <= start) throw new InvalidDataException("FFmpeg did not return loudness measurements. Check that this FFmpeg build supports loudnorm.");
        try
        {
            using JsonDocument json = JsonDocument.Parse(result.Error.Substring(start, end - start + 1));
            JsonElement root = json.RootElement;
            return new Measurement(ReadNumber(root, "input_i"), ReadNumber(root, "input_tp"), ReadNumber(root, "input_lra"),
                ReadNumber(root, "input_thresh"), ReadNumber(root, "target_offset"), ReadDuration(result.Output));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or FormatException)
        {
            throw new InvalidDataException("FFmpeg returned invalid loudness measurements.", exception);
        }
    }

    private static List<string> InputArguments(string source) => new()
    {
        "-hide_banner", "-nostdin", "-nostats", "-loglevel", "info", "-progress", "pipe:1",
        "-protocol_whitelist", "file", "-format_whitelist", AllowedDemuxers,
        "-i", source, "-map", "0:a:0", "-vn", "-sn", "-dn"
    };

    private async Task<ProcessResult> RunAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using Process process = new();
        process.StartInfo = new ProcessStartInfo(executablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        if (!process.Start()) throw new IOException("FFmpeg could not be started.");
        using CancellationTokenSource timeout = new(PassTimeout);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using CancellationTokenRegistration registration = stop.Token.Register(() => Kill(process));
        Task<string> error = ReadTailAsync(process.StandardError);
        Task<string> output = ReadTailAsync(process.StandardOutput);
        try
        {
            await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            string[] logs = await Task.WhenAll(error, output).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new TimeoutException("FFmpeg exceeded the 30 minute limit for one processing pass.");
            if (process.ExitCode != 0)
                throw new InvalidDataException("FFmpeg could not process this local audio file. " + Diagnostic(logs[0]));
            return new ProcessResult(logs[0], logs[1]);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Kill(process);
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { }
            if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
            throw new TimeoutException("FFmpeg exceeded the 30 minute limit for one processing pass.");
        }
        finally { Kill(process); }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
    }

    private static async Task<string> ReadTailAsync(StreamReader stream)
    {
        char[] buffer = new char[4096];
        StringBuilder tail = new();
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            tail.Append(buffer, 0, count);
            if (tail.Length > LogLimit) tail.Remove(0, tail.Length - LogLimit);
        }
        return tail.ToString();
    }

    private static string Diagnostic(string log)
    {
        string[] lines = log.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        string result = string.Join(" ", lines.TakeLast(5));
        return result.Length <= 1800 ? result : result.Substring(result.Length - 1800);
    }

    private static double ReadNumber(JsonElement root, string key)
    {
        string text = root.GetProperty(key).GetString() ?? "";
        if (text is "-inf" or "inf" or "+inf" or "nan") return double.NaN;
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static double ReadDuration(string progress)
    {
        double duration = 0;
        foreach (string line in progress.Split('\n'))
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && double.TryParse(line.AsSpan(12).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double microseconds))
                duration = Math.Max(duration, microseconds / 1_000_000);
        return duration;
    }

    private static void EnsureFinite(Measurement measurement, string message)
    {
        if (!double.IsFinite(measurement.Integrated) || !double.IsFinite(measurement.TruePeak) ||
            !double.IsFinite(measurement.Range) || !double.IsFinite(measurement.Threshold) ||
            !double.IsFinite(measurement.Offset) || !double.IsFinite(measurement.DurationSeconds) || measurement.DurationSeconds <= 0)
            throw new InvalidDataException(message);
    }

    private static void ValidateSettings(MusicSettings settings)
    {
        if (!double.IsFinite(settings.TargetLufs) || settings.TargetLufs is < -70 or > -5)
            throw new ArgumentOutOfRangeException(nameof(settings), "Target loudness must be between -70 and -5 LUFS.");
        if (!double.IsFinite(settings.TruePeakDb) || settings.TruePeakDb is < -9 or > 0)
            throw new ArgumentOutOfRangeException(nameof(settings), "True peak must be between -9 and 0 dBTP.");
        if (!double.IsFinite(settings.LoudnessRange) || settings.LoudnessRange is < 1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(settings), "Loudness range must be between 1 and 50 LU.");
    }

    private static string LocalPath(string path, string argument)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a local file path.", argument);
        // Reject URI inputs, UNC paths, named pipes and Windows device paths.
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || path.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("Only local regular files are supported; URLs and network paths are refused.", argument);
        string full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            if (full.AsSpan(2).Contains(':')) throw new ArgumentException("Alternate data streams are not supported.", argument);
            string root = Path.GetPathRoot(full)!;
            if (new DriveInfo(root).DriveType == DriveType.Network)
                throw new ArgumentException("Choose an audio file on a local drive.", argument);
        }
        return full;
    }

    private static void AssertNoReparsePoints(string path)
    {
        string? current = path;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                // GetAttributes also sees a broken link, which File.Exists and
                // Directory.Exists deliberately report as absent.
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Audio preparation does not follow symbolic links or reparse points: " + current);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            current = Path.GetDirectoryName(current);
        }
    }

    private static string Number(double number) => number.ToString("0.########", CultureInfo.InvariantCulture);
    private sealed record Measurement(double Integrated, double TruePeak, double Range, double Threshold, double Offset, double DurationSeconds);
    private sealed record ProcessResult(string Error, string Output);
}
