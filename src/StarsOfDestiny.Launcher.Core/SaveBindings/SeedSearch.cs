using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace SaveBindingEditor.Core;

/// <summary>Finds a real supported seed; never constructs arbitrary mappings.</summary>
public static class SeedSearch
{
    public static Task<SearchResult> SearchAsync(ShuffleProfile original,
        IReadOnlyList<AssignmentConstraint> constraints, string prefix, long startIndex, int maximumAttempts,
        IProgress<SearchProgress>? progress, CancellationToken cancellationToken)
    {
        ShuffleProfiles.ValidateConstraints(original, constraints);
        if (prefix is null) throw new ArgumentNullException(nameof(prefix));
        string normalized = prefix.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length == 0 || normalized.Any(char.IsControl))
            throw new ArgumentException("Enter a search prefix without control characters.", nameof(prefix));
        if (startIndex < 0) throw new ArgumentOutOfRangeException(nameof(startIndex), "The next seed index cannot be negative.");
        if (maximumAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maximumAttempts), "Search at least one candidate.");
        if (startIndex > long.MaxValue - maximumAttempts)
            throw new ArgumentOutOfRangeException(nameof(maximumAttempts), "The candidate range exceeds the supported seed index.");
        // Validate the longest candidate before starting work. This uses the
        // actual game's normalization rules, including S2's backslash rule.
        _ = ShuffleProfiles.Create(original.Game, Candidate(normalized, startIndex + maximumAttempts - 1),
            original.IncludesProtagonist);
        var effective = ShuffleProfiles.EffectiveConstraints(original, constraints);
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(new SearchResult(null, 0, startIndex, true));
        return Task.Run(() => Search(original, effective, normalized, startIndex, maximumAttempts, progress, cancellationToken));
    }

    private static SearchResult Search(ShuffleProfile original, IReadOnlyList<AssignmentConstraint> constraints,
        string prefix, long startIndex, int maximumAttempts, IProgress<SearchProgress>? progress,
        CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        long lastReport = Stopwatch.GetTimestamp();
        long attempts = 0;
        long nextIndex = startIndex;
        progress?.Report(new(0, nextIndex, watch.Elapsed));
        while (attempts < maximumAttempts)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                progress?.Report(new(attempts, nextIndex, watch.Elapsed));
                return new(null, attempts, nextIndex, true);
            }
            var candidate = ShuffleProfiles.Create(original.Game, Candidate(prefix, nextIndex), original.IncludesProtagonist);
            attempts++;
            nextIndex++;
            if (ShuffleProfiles.Matches(candidate, constraints))
            {
                progress?.Report(new(attempts, nextIndex, watch.Elapsed));
                return new(candidate, attempts, nextIndex, false);
            }
            long now = Stopwatch.GetTimestamp();
            if (now - lastReport >= Stopwatch.Frequency / 5)
            {
                progress?.Report(new(attempts, nextIndex, watch.Elapsed));
                lastReport = now;
            }
        }
        progress?.Report(new(attempts, nextIndex, watch.Elapsed));
        return new(null, attempts, nextIndex, cancellationToken.IsCancellationRequested);
    }

    private static string Candidate(string prefix, long index) => prefix + "-" + index.ToString(CultureInfo.InvariantCulture);
}
