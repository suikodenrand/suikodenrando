using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Library;

namespace StarsOfDestiny.Music.Manager;

internal sealed class AudioWorkFolder : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "StarsOfDestinyMusic");
    public string DirectoryPath { get; }

    public AudioWorkFolder()
    {
        DirectoryPath = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        MusicPaths.AssertPlain(DirectoryPath);
        Directory.CreateDirectory(DirectoryPath);
    }

    public string FilePath(string fileName) => MusicPaths.Resolve(DirectoryPath, fileName);

    public void Dispose()
    {
        try
        {
            string fullPath = Path.GetFullPath(DirectoryPath);
            if (!string.Equals(Path.GetDirectoryName(fullPath), Path.GetFullPath(_root), StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(Path.GetFileName(fullPath), "N", out _)) return;
            MusicPaths.AssertPlain(fullPath);
            RemovePlainFolder(fullPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void RemovePlainFolder(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (string child in Directory.GetFileSystemEntries(path))
        {
            FileAttributes attributes = File.GetAttributes(child);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A temporary audio path became a link.");
            if ((attributes & FileAttributes.Directory) != 0) RemovePlainFolder(child);
            else File.Delete(child);
        }
        Directory.Delete(path);
    }
}

internal sealed class AudioJobs
{
    public const int PreviewSeconds = 60;

    private readonly IAudioPreparation _preparation;
    private readonly string _ffmpeg;
    private readonly string? _gameFolder;

    public AudioJobs(IAudioPreparation preparation, string ffmpeg, string? gameFolder = null)
    {
        _preparation = preparation;
        _ffmpeg = ffmpeg;
        _gameFolder = gameFolder;
    }

    public async Task<(PlaylistTrack Track, string AudioPath)> PrepareAsync(ImportRequest request, AudioWorkFolder work,
        MusicSettings settings, bool normalize, CancellationToken cancellation, IProgress<string>? progress)
    {
        string source = request.Source;
        if (!File.Exists(source)) throw new FileNotFoundException($"The queued source is missing: {request.SourceName}.", source);
        if (_preparation is FfmpegAudioPreparation) AssertExecutable(_ffmpeg, "FFmpeg");
        if (request.RetroPlan != null)
        {
            string rendered = work.FilePath("console.wav");
            await RetroAudioService.RenderAsync(request.RetroPlan, source, rendered, work.FilePath("decoder"),
                Path.Combine(MusicTools.Resolve(_gameFolder, "retro"), "decoders"), cancellation, progress).ConfigureAwait(false);
            source = rendered;
        }
        string output = work.FilePath("track.ogg");
        var report = await _preparation.PrepareAsync(_ffmpeg, source, output, settings, normalize, cancellation, progress)
            .ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        return (new PlaylistTrack
        {
            Sha256 = MusicPaths.Sha256(output),
            SourceName = request.SourceName,
            Normalization = report,
        }, output);
    }

    public async Task<string> PreviewOriginalAsync(MusicLibrary library, MusicCatalogEntry entry, AudioWorkFolder work,
        CancellationToken cancellation)
    {
        string sound = Path.Combine(library.GameDirectory, "Suikoden I and II HD Remaster_Data", "StreamingAssets", "Sound");
        string bank = MusicPaths.Resolve(sound, $"{(entry.Game == MusicGame.S1 ? "BGM1" : "BGM2")}/{entry.Bank}.awb");
        if (!File.Exists(bank)) throw new FileNotFoundException($"The original audio bank for {entry.Bank} is missing from this game installation.");
        string decoder = MusicTools.Resolve(library.GameDirectory, Path.Combine("preview", "vgmstream-cli.exe"));
        AssertExecutable(decoder, "Original music decoder");
        string decoded = work.FilePath("original.wav");
        await RunAsync(decoder, new[] { "-i", "-w", "-L", "-o", decoded, bank }, work.DirectoryPath, cancellation).ConfigureAwait(false);
        return await PreviewAudioAsync(decoded, work, cancellation).ConfigureAwait(false);
    }

    public async Task<string> PreviewAudioAsync(string source, AudioWorkFolder work, CancellationToken cancellation)
    {
        AssertExecutable(_ffmpeg, "FFmpeg");
        string output = work.FilePath("preview.wav");
        await RunAsync(_ffmpeg, new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-protocol_whitelist", "file,pipe",
            "-i", source, "-map", "0:a:0", "-t", PreviewSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-af", "volume=0.30", "-ac", "2", "-ar", "48000", "-c:a", "pcm_s16le", output },
            work.DirectoryPath, cancellation).ConfigureAwait(false);
        if (!File.Exists(output) || new FileInfo(output).Length < 80) throw new IOException("No preview audio was decoded.");
        return output;
    }

    private static void AssertExecutable(string file, string label)
    {
        if (!Path.IsPathFullyQualified(file) || !File.Exists(file))
            throw new FileNotFoundException($"{label} is missing. Check the Music Manager files or the FFmpeg path in Setup.");
    }

    private static async Task RunAsync(string exe, IEnumerable<string> arguments, string directory, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        deadline.Token.ThrowIfCancellationRequested();
        using Process process = Process.Start(start) ?? throw new IOException("The music preview tool could not start.");
        using var stop = deadline.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        Task<string> stdout = ReadTailAsync(process.StandardOutput);
        Task<string> stderr = ReadTailAsync(process.StandardError);
        try
        {
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).WaitAsync(deadline.Token).ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new IOException("Could not decode preview audio. " + (stderr.Result + " " + stdout.Result).Trim());
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new TimeoutException("The preview decoder took too long to respond.");
        }
    }

    private static async Task<string> ReadTailAsync(StreamReader reader)
    {
        const int limit = 600;
        var buffer = new char[limit];
        string tail = "";
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            tail += new string(buffer, 0, count);
            if (tail.Length > limit) tail = tail[^limit..];
        }
        return tail;
    }
}
