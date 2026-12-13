using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
namespace SaveBindingEditor.Core;

public enum BindingGame { SuikodenI, SuikodenII }
public sealed record Character(int Id, string Name, int SlotCost)
{
    public override string ToString() => $"{Name} ({Id})";
}
public sealed record AssignmentConstraint(int RoleId, int DonorId);
public sealed record ShuffleProfile(BindingGame Game, string Seed, bool IncludesProtagonist,
    string Fingerprint, IReadOnlyList<int> RoleIds, IReadOnlyDictionary<int, int> Assignments,
    object NativeProfile);
public sealed record SearchProgress(long Attempts, long NextIndex, TimeSpan Elapsed);
public sealed record SearchResult(ShuffleProfile? Profile, long Attempts, long NextIndex, bool Cancelled);
public sealed record BindingSummary(string Path, BindingGame? Game, string Seed, string Identity,
    DateTime LastWriteTimeUtc, string Status);
public sealed record FileEdit(string Path, byte[] OriginalBytes, byte[] EditedBytes);
public sealed record EditPlan(BindingDocument Document, ShuffleProfile Profile,
    IReadOnlyList<FileEdit> Files, IReadOnlyList<string> Notes, int ChangedAssignments);
public sealed record ApplyResult(string BackupManifestPath, int FilesChanged);
