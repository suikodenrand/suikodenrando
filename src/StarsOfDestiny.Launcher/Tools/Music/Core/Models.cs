using System;
using System.Collections.Generic;

namespace StarsOfDestiny.Music.Core;

public enum MusicGame { S1, S2 }
public enum MusicLoopMode { Original, Loop, Once }

public sealed class MusicCatalogEntry
{
    public MusicGame Game { get; set; }
    public string Bank { get; set; } = "";
    public string CueName { get; set; } = "";
    public int CueId { get; set; }
    public bool? OriginalLoop { get; set; }
}

public sealed class MusicSettings
{
    public bool Enabled { get; set; } = true;
    public double TargetLufs { get; set; } = -18;
    public double TruePeakDb { get; set; } = -1.5;
    public double LoudnessRange { get; set; } = 11;
}

public sealed class NormalizationReport
{
    public bool WasNormalized { get; set; }
    public double? InputLufs { get; set; }
    public double? OutputLufs { get; set; }
    public double? OutputTruePeakDb { get; set; }
    public double? DurationSeconds { get; set; }
}

public sealed class MusicAssignment
{
    public MusicGame Game { get; set; }
    public string Bank { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string SourceName { get; set; } = "";
    public MusicLoopMode LoopMode { get; set; } = MusicLoopMode.Original;
    public NormalizationReport Normalization { get; set; } = new();
}

public sealed class MusicManifest
{
    public int SchemaVersion { get; set; } = 1;
    public string Generation { get; set; } = "";
    public MusicSettings Settings { get; set; } = new();
    public List<MusicAssignment> Assignments { get; set; } = new();
}
