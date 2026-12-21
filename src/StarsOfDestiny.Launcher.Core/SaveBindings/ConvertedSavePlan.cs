using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SaveBindingEditor.Core;

public sealed record ConvertedFileChange(string Path, byte[]? OriginalBytes, byte[] EditedBytes);

/// <summary>Creates a separate native test slot and its complete, content-matched binding bundle.</summary>
public sealed class ConvertedSavePlan
{
    public StatRebuildPreview Preview { get; }
    public string OutputPath { get; }
    public string MainPath => Binding.MainPath;
    public string ConfigRoot => Binding.ConfigRoot;
    public IReadOnlyList<NewBindingFile> Files { get; }
    public IReadOnlyList<ConvertedFileChange> ReplacementChanges { get; private set; } = [];
    public IReadOnlyList<string> MissingOverridePaths { get; private set; } = [];
    public bool IsReplacement => _before.Values.Any(bytes => bytes is not null);
    internal VanillaBindingPlan Binding { get; }
    private readonly Dictionary<string, byte[]?> _before = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<NewBindingFile> _files;

    private ConvertedSavePlan(StatRebuildPreview preview, string configRoot, string output, byte[] nativeBytes)
    {
        Preview = preview; OutputPath = Path.GetFullPath(output);
        if (OutputPath.Equals(preview.Source.Path, StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a new unused save slot; the source checkpoint cannot be overwritten.");
        RequireGameSaveDestination(configRoot, OutputPath, preview.Source.Game);
        _ = NativeSaveSlots.ParseManualFile(OutputPath);
        BindingJson.PlainPath(OutputPath, false);
        NativeSaveDocument converted = NativeSaveDocument.Snapshot(OutputPath, nativeBytes);
        if (converted.Game != preview.Source.Game || converted.Json != preview.ConvertedJson)
            throw new InvalidDataException("The encoded copy differs from the reviewed donor-stat conversion.");
        Binding = VanillaBindingPlan.Build(converted, configRoot, preview.Profile.Seed, preview.Campaign);
        if (Binding.Save.SaveIdentity == preview.Source.SaveIdentity)
            throw new InvalidDataException("No identity-changing donor stats were rebuilt. Select another seed or an original vanilla snapshot.");
        _files = new[] { new NewBindingFile(OutputPath, (byte[])nativeBytes.Clone()) }.Concat(Binding.Files).ToList();
        Files = _files.AsReadOnly();
        foreach (var file in Files) _before.Add(file.Path, null);
        MissingOverridePaths = OverridePaths();
    }

    public static ConvertedSavePlan Create(StatRebuildPreview preview, string gameOrConfigFolder, string outputNativePath, bool replaceExistingDestination = false)
    {
        ArgumentNullException.ThrowIfNull(preview);
        preview.Source.EnsureUnchanged();
        string configRoot = VanillaBindingPlan.ResolveConfigRoot(gameOrConfigFolder);
        RequireGameSaveDestination(configRoot, outputNativePath, preview.Source.Game, SaveConversionScope.CheckSource(preview.Source, configRoot, preview.Preset));
        NativeSaveSlots.ValidateOutput(outputNativePath, NativeSaveSlots.Read(gameOrConfigFolder));
        // A binding identifies contents, not slot numbers. Give each export a
        // distinct checkpoint identity, including repeat exports of one seed.
        StatRebuildPreview candidate = preview;
        ConvertedSavePlan? plan = null;
        for (int attempt = 0; attempt < 10000; attempt++)
        {
            plan = Build(candidate, configRoot, outputNativePath, NativeSaveCodec.EncodeJson(candidate.ConvertedJson));
            if (!plan.Binding.Files.Select(file => file.Path).Concat(plan.Binding.ConflictingPaths)
                .Any(path => File.Exists(path) || Directory.Exists(path))) break;
            using var json = JsonDocument.Parse(candidate.ConvertedJson);
            string date = json.RootElement.GetProperty("date_time_now").GetString()!;
            DateTime next = DateTime.ParseExact(date, "yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture).AddSeconds(1);
            candidate = DonorStatConversion.PreviewAt(preview.Source, preview.Profile.Seed,
                next.ToString("yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture), preview.Algorithm, preview.Preset);
            plan = null;
        }
        if (plan is null) throw new IOException("No unused checkpoint binding identity is available for this export.");
        if (!Directory.Exists(Path.GetDirectoryName(plan.OutputPath))) throw new DirectoryNotFoundException("Choose an existing game save folder for the converted save.");
        plan.CaptureDestination(replaceExistingDestination);
        plan.EnsureAvailable(); return plan;
    }

    internal static ConvertedSavePlan Build(StatRebuildPreview preview, string configRoot, string output, byte[] encoded) => new(preview, configRoot, output, encoded);

    internal void EnsureAvailable()
    {
        Preview.Source.EnsureUnchanged();
        EnsureConfiguredDestination();
        foreach (var file in Files)
        {
            BindingJson.PlainPath(file.Path, false);
            if (Directory.Exists(file.Path)) throw new IOException("A destination file path is a directory: " + file.Path);
            byte[]? expected = _before[file.Path];
            if (expected is null)
            {
                if (File.Exists(file.Path)) throw new IOException("A previously empty destination now exists. Preview again: " + file.Path);
            }
            else if (!File.Exists(file.Path) || !BindingJson.Read(file.Path, NativeSaveCodec.MaximumFileBytes).SequenceEqual(expected))
                throw new IOException("A destination changed after preview. Preview again before replacing it: " + file.Path);
        }
        foreach (string path in Binding.ConflictingPaths.Concat(MissingOverridePaths))
        { BindingJson.PlainPath(path, false); if (File.Exists(path) || Directory.Exists(path)) throw new IOException("A conflicting binding or decoded override appeared: " + path); }
    }

    internal void EnsureConfiguredDestination()
    {
        var source = Preview.Source;
        RequireGameSaveDestination(ConfigRoot, OutputPath, source.Game, SaveConversionScope.CheckSource(source, ConfigRoot, Preview.Preset));
        // Never attach a freshly generated identity to an orphaned policy.
        SaveConversionScope.RequireSnapshot(ConfigRoot, source.Game, Binding.Save.SaveIdentity, Binding.Save.FixedRosterIdentity,
            permanentDeath: Preview.Preset?.PermanentDeath == true, exporting: Binding);
        NativeSaveSlots.ValidateOutput(OutputPath, NativeSaveSlots.Read(ConfigRoot));
    }

    private void CaptureDestination(bool allowReplacement)
    {
        string[] possible = [OutputPath, .. OverridePaths()];
        foreach (string path in possible)
        {
            BindingJson.PlainPath(path, false);
            if (Directory.Exists(path)) throw new IOException("A destination file path is occupied by a directory: " + path);
            if (!File.Exists(path)) continue;
            if (!allowReplacement) throw new IOException("This destination is occupied: " + path + Environment.NewLine
                + "Select another slot, or enable 'Replace occupied destination (back up first)'.");
            if (path.Equals(Preview.Source.Path, StringComparison.OrdinalIgnoreCase)) throw new IOException("A destination decoded file is the selected source. Choose a different slot.");
            byte[] original = BindingJson.Read(path, NativeSaveCodec.MaximumFileBytes);
            if (!path.Equals(OutputPath, StringComparison.OrdinalIgnoreCase))
                _files.Add(new NewBindingFile(path, Encoding.UTF8.GetBytes(Preview.ConvertedJson)));
            _before[path] = (byte[])original.Clone();
        }
        MissingOverridePaths = OverridePaths().Where(path => !_before.TryGetValue(path, out var bytes) || bytes is null).ToArray();
        ReplacementChanges = Files.Select(file => new ConvertedFileChange(file.Path, _before[file.Path] is byte[] bytes ? (byte[])bytes.Clone() : null, (byte[])file.Bytes.Clone())).ToArray();
    }

    internal static void RequireGameSaveDestination(string configRoot, string output, BindingGame game, string? sourceAccount = null)
    {
        BindingJson.PlainPath(output, false);
        var install = SaveConversionScope.Installation(configRoot);
        var folder = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(output))!);
        string name = game == BindingGame.SuikodenI ? "gsd1" : "gsd2";
        if (install is null || !folder.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || folder.Parent is not { } account || !account.Name.All(char.IsAsciiDigit)
            || account.Parent?.FullName.Equals(Path.Combine(install.FullName, "Save"), StringComparison.OrdinalIgnoreCase) != true)
            throw new IOException("Choose a slot in the selected profile's Save/<account>/" + name + " folder.");
        if (sourceAccount != null && sourceAccount != account.Name)
            throw new IOException("Choose the same Steam account as the source save.");
    }

    internal IReadOnlyList<string> OverridePaths()
    {
        // Suikoden Fix can load a decoded JSON override instead of the new native file.
        // Account for both its game-global overrides and legacy adjacent JSON exports.
        var config = new DirectoryInfo(ConfigRoot);
        if (config.Parent?.Name.Equals("config", StringComparison.OrdinalIgnoreCase) != true
            || config.Parent.Parent?.Name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) != true
            || config.Parent.Parent.Parent is not DirectoryInfo installation)
            throw new InvalidDataException("For a converted save, choose the game installation or its BepInEx/config/SuikodenRandomizer folder.");
        string root = installation.FullName;
        string game = Preview.Source.Game == BindingGame.SuikodenI ? "gsd1" : "gsd2";
        return [OutputPath + ".json", Path.Combine(root, "SuikodenFix", "Decrypted", game, Path.GetFileName(OutputPath) + ".json")];
    }
}
