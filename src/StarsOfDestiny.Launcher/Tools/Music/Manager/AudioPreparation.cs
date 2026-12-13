using System;
using System.Threading;
using System.Threading.Tasks;
using StarsOfDestiny.Music.Core;
using StarsOfDestiny.Music.Import;

namespace StarsOfDestiny.Music.Manager;

internal interface IAudioPreparation
{
    Task<NormalizationReport> PrepareAsync(string ffmpeg, string source, string destination,
        MusicSettings settings, bool normalize, CancellationToken cancellationToken, IProgress<string>? progress);
}

internal sealed class FfmpegAudioPreparation : IAudioPreparation
{
    public Task<NormalizationReport> PrepareAsync(string ffmpeg, string source, string destination,
        MusicSettings settings, bool normalize, CancellationToken cancellationToken, IProgress<string>? progress)
        => new FfmpegNormalizer(ffmpeg).PrepareAsync(source, destination, settings, normalize, cancellationToken, progress);
}
