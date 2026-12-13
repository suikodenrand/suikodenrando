using Microsoft.Win32;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace StarsOfDestiny.Launcher.Core;

public sealed class OpenWorldProfile
{
    public const string Marker = OpenWorldSaveSlots.DiscoveryMarker;
    private const string Loader = "BepInEx.Unity.IL2CPP.dll";
    private const string Host = "SuikodenRandomizer.dll";
    private const string Receipt = "ToranDiscovery.ready";
    private const string RuntimeHashes = "OpenWorldRuntime.sha256";
    private const string FixPlugin = "Suikoden_Fix.dll";
    internal static readonly string[] Payload = { Host, "SuikodenRandomizer.Core.dll", "SuikodenRandomizer.Shared.dll", "SuikodenRandomizer.Suikoden2.Core.dll" };
    private readonly bool _preconfigured;
    public bool IsCustom => _preconfigured;
    public bool IsLiberation { get; }
    public string GameFolder { get; }
    public string Root { get; }
    public string ConfigDirectory => Path.Combine(Root, "config");
    public string LogPath => Path.Combine(Root, "LogOutput.log");
    public string SpoilerDirectory => SuikodenRandomizer.AvatarPlugin.OpenWorldSpoiler.DirectoryPath(ConfigDirectory);

    public OpenWorldProfile(string gameFolder, string? existingProfile = null) : this(gameFolder, existingProfile, false) { }

    internal OpenWorldProfile(string gameFolder, string? existingProfile, bool liberation)
    {
        IsLiberation = liberation;
        if (liberation && existingProfile != null)
            throw new ArgumentException("Liberation uses its own campaign folder.");
        GameFolder = Path.GetFullPath(gameFolder);
        _preconfigured = existingProfile is not null;
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(existingProfile ??
            Path.Combine(GameFolder, "StarsOfDestiny", "Suikoden I", liberation ? "Liberation" : "Open World", "BepInEx")));
        string ordinary = Path.Combine(GameFolder, "BepInEx");
        if (Root.Equals(ordinary, StringComparison.OrdinalIgnoreCase) ||
            Root.StartsWith(ordinary + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(Root).Equals("BepInEx", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a dedicated Open World BepInEx profile outside the normal BepInEx folder.");
        string identity = Path.Combine(Root, CampaignProfile.Marker);
        if (_preconfigured && File.Exists(identity) && File.ReadAllText(identity).Trim() != "s1/OpenWorld")
            throw new InvalidDataException("Choose a Seven Seals profile. Archived campaigns require their matching older build.");
        if (_preconfigured && !File.Exists(Path.Combine(Root, Marker)))
            throw new FileNotFoundException("The selected Open World profile is missing its Toran Discovery marker.");
    }

    private static void RequireFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Open World requires " + path);
    }

    internal static bool HasType(string path, string ns, string name, string? property = null)
    {
        using var stream = File.OpenRead(path);
        using var reader = new PEReader(stream);
        if (!reader.HasMetadata) return false;
        var metadata = reader.GetMetadataReader();
        return metadata.TypeDefinitions.Any(handle =>
        {
            var type = metadata.GetTypeDefinition(handle);
            return metadata.StringComparer.Equals(type.Namespace, ns) && metadata.StringComparer.Equals(type.Name, name) &&
                (property is null || type.GetProperties().Any(p => metadata.StringComparer.Equals(metadata.GetPropertyDefinition(p).Name, property)));
        });
    }

    internal static Version CheckPayload(string folder)
    {
        foreach (string name in Payload) RequireFile(Path.Combine(folder, name));
        string host = Path.Combine(folder, Host);
        if (!HasType(host, "SuikodenRandomizer.AvatarPlugin", "ToranRecruitLoadout") ||
            !HasType(host, "SuikodenRandomizer.Unified", "SaveSeedMenu") ||
            !HasType(Path.Combine(folder, Payload[1]), "SuikodenRandomizer.Core.Discovery", nameof(OpenWorldOptions), nameof(OpenWorldOptions.PotchMultiplier)))
            throw new InvalidDataException("This runtime predates the combined Stars of Destiny build.");
        using var stream = File.OpenRead(host);
        using var reader = new PEReader(stream);
        var metadata = reader.GetMetadataReader();
        string? sourceRevision = ReadSourceRevision(metadata);
        var references = metadata.AssemblyReferences.Select(metadata.GetAssemblyReference)
            .ToDictionary(reference => metadata.GetString(reference.Name), reference => reference.Version, StringComparer.Ordinal);
        foreach (string name in Payload.Skip(1))
        {
            using var dependencyStream = File.OpenRead(Path.Combine(folder, name));
            using var dependencyReader = new PEReader(dependencyStream);
            var dependencyMetadata = dependencyReader.GetMetadataReader();
            if (!dependencyMetadata.IsAssembly)
                throw new InvalidDataException("The combined runtime requires a matching " + name);
            var dependency = dependencyMetadata.GetAssemblyDefinition();
            string assemblyName = dependencyMetadata.GetString(dependency.Name);
            if (assemblyName != Path.GetFileNameWithoutExtension(name) ||
                !references.TryGetValue(assemblyName, out var linked) || linked != dependency.Version)
                throw new InvalidDataException("The combined runtime requires a matching " + name);
            if (!string.Equals(sourceRevision, ReadSourceRevision(dependencyMetadata), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Mixed Stars of Destiny runtime in {folder}. Restore all four DLLs from one build. {name} has a different or missing source revision.");
        }
        return metadata.GetAssemblyDefinition().Version;
    }

    private static string? ReadSourceRevision(MetadataReader metadata)
    {
        foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var ctor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (ctor.Parent.Kind != HandleKind.TypeReference) continue;
            var type = metadata.GetTypeReference((TypeReferenceHandle)ctor.Parent);
            if (!metadata.StringComparer.Equals(type.Namespace, "System.Reflection") ||
                !metadata.StringComparer.Equals(type.Name, "AssemblyInformationalVersionAttribute")) continue;
            var value = metadata.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() != 1) throw new InvalidDataException("Invalid runtime informational version metadata.");
            if (value.ReadSerializedString() is not { } version) return null;
            int buildStart = version.IndexOf('+');
            if (buildStart < 0) return null;
            // The SDK appends the Git revision as the final build-metadata component.
            string revision = version[(Math.Max(buildStart, version.LastIndexOf('.')) + 1)..];
            return revision.Length is 40 or 64 && revision.All(Uri.IsHexDigit) ? revision : null;
        }
        return null;
    }

    internal static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static void CopyIfChanged(string source, string target, string? expectedHash = null)
    {
        var from = new FileInfo(source);
        var to = new FileInfo(target);
        if (to.Exists && to.Length == from.Length &&
            (expectedHash is null ? to.LastWriteTimeUtc == from.LastWriteTimeUtc : expectedHash == Hash(target))) return;
        Directory.CreateDirectory(to.DirectoryName!);
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            File.Copy(source, temporary);
            if (expectedHash is not null && Hash(temporary) != expectedHash) throw new IOException("Could not verify " + from.Name);
            File.Move(temporary, target, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private string SelectRuntime(string ordinary, string profilePlugins, bool useFix, bool requireBackupIsolation, bool unlockEquipment)
    {
        string hint = OpenWorldSelection.PortableHintPath(AppContext.BaseDirectory);
        string hintDirectory = Path.GetDirectoryName(hint)!;
        string bundle = Path.Combine(hintDirectory, "OpenWorldRuntime");
        string profileHint = _preconfigured && File.Exists(hint) ? File.ReadAllText(hint).Trim() : string.Empty;
        bool projectBundle = profileHint.Length > 0 &&
            string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileHint, hintDirectory)), Root,
                StringComparison.OrdinalIgnoreCase);
        string? best = null;
        Version? version = null;
        InvalidDataException? incompatible = null;
        bool selectedHasBackupIsolation = false;
        void Consider(string path, bool prepared = false)
        {
            if (!Directory.Exists(path)) return;
            try
            {
                var candidate = CheckPayload(path);
                if (unlockEquipment) ProfilePlugins.RequireEquipmentLockSupport(path);
                if (IsLiberation && (!HasType(Path.Combine(path, Host), "SuikodenRandomizer.AvatarPlugin", "ToranLiberationField")
                    || !HasType(Path.Combine(path, Payload[1]), "StarsOfDestiny.Liberation", "LiberationGenerator"))) return;
                bool hasBackupIsolation = useFix && HasType(Path.Combine(path, Host), "SuikodenRandomizer.Unified", "OpenWorldFixBackups");
                if (requireBackupIsolation && !hasBackupIsolation) return;
                if (version is not null && (candidate < version || candidate == version && (!hasBackupIsolation || selectedHasBackupIsolation))) return;
                if (prepared)
                {
                    string ready = Path.Combine(Root, Receipt);
                    if (!File.Exists(ready) || !string.Equals(File.ReadAllText(ready).Trim(), Hash(Path.Combine(path, Host)),
                        StringComparison.OrdinalIgnoreCase)) return;
                    string hashes = Path.Combine(Root, RuntimeHashes);
                    if (File.Exists(hashes) && !File.ReadAllLines(hashes).SequenceEqual(Payload.Select(name => Hash(Path.Combine(path, name))))) return;
                }
                version = candidate;
                selectedHasBackupIsolation = hasBackupIsolation;
                best = path;
            }
            catch (Exception e) when (e is BadImageFormatException or InvalidDataException or FileNotFoundException or DirectoryNotFoundException)
            {
                // The normal installation may contain a supported story-only release.
                // Try the other complete sources before reporting a missing combined build.
                incompatible ??= e as InvalidDataException;
            }
        }
        if (projectBundle || IsLiberation) Consider(bundle);
        string plugins = Path.Combine(ordinary, "plugins");
        string[] installed = Directory.Exists(plugins) ? Directory.GetFiles(plugins, Host, SearchOption.AllDirectories) : Array.Empty<string>();
        if (installed.Length == 1) Consider(Path.GetDirectoryName(installed[0])!);
        if (!projectBundle && !IsLiberation) Consider(bundle);
        Consider(profilePlugins, prepared: true);
        if (best is not null) return best;
        if (IsLiberation && !unlockEquipment)
            throw new InvalidDataException("Install the matching Liberation Campaign runtime before launching this mode.");
        throw incompatible ?? new InvalidDataException(requireBackupIsolation
            ? "Suikoden Fix save backups require the updated Open World runtime. Update Stars of Destiny or set BackupSave to 0."
            : "Install the combined Stars of Destiny runtime, or place its four DLLs in OpenWorldRuntime beside this launcher.");
    }

    internal static void WriteReceipt(string path, string value)
    {
        if (File.Exists(path) && File.ReadAllText(path) == value) return;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            File.WriteAllText(temporary, value);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string? FindSuikodenFix(string root)
    {
        string plugins = Path.Combine(root, "plugins");
        string[] files = Directory.Exists(plugins) ? Directory.GetFiles(plugins, FixPlugin, SearchOption.AllDirectories) : Array.Empty<string>();
        if (files.Length > 1)
            throw new InvalidDataException("Multiple Suikoden Fix plug-ins were found. Keep one active copy per profile.");
        return files.FirstOrDefault();
    }

    private bool FixBackupsEnabled()
    {
        string config = Path.Combine(ConfigDirectory, SettingsCatalog.FixFile);
        return File.Exists(config) && int.TryParse(IniDocument.Parse(File.ReadAllText(config)).Get("Advanced", "BackupSave"), out int count) && count > 0;
    }

    public void Prepare() => PrepareForLauncher(null);

    internal void PrepareForLauncher(ProfilePlugins? choices)
    {
        if (GameInstallation.IsGameRunning(GameFolder)) throw new InvalidOperationException("Close Suikoden before preparing Open World.");
        RequireFile(Path.Combine(GameFolder, GameInstallation.GameExeName));
        RequireFile(Path.Combine(GameFolder, "winhttp.dll"));
        RequireFile(Path.Combine(GameFolder, "dotnet", "coreclr.dll"));
        string plugins = Path.Combine(Root, "plugins", "SuikodenRandomizer");
        string ready = Path.Combine(Root, Receipt);
        string normal = Path.Combine(GameFolder, "BepInEx");
        RequireFile(Path.Combine(_preconfigured ? Root : normal, "core", Loader));
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())));
        using var gate = new Mutex(false, "StarsOfDestiny.OpenWorld." + key);
        try { if (!gate.WaitOne(TimeSpan.FromSeconds(15))) throw new IOException("Another launcher is preparing Open World."); }
        catch (AbandonedMutexException) { /* Retry the interrupted copy using the same verified source set. */ }
        try
        {
            if (GameInstallation.IsGameRunning(GameFolder)) throw new InvalidOperationException("Close Suikoden before preparing Open World.");
            string? fixSource = FindSuikodenFix(normal);
            string? fixTarget = FindSuikodenFix(Root);
            string fixReceipt = Path.Combine(Root, "OpenWorldSuikodenFix.sha256");
            // Only remove our unmodified copy when Fix was removed from the game.
            bool removeFix = fixSource is null && fixTarget is not null && File.Exists(fixReceipt) && File.ReadAllText(fixReceipt) == Hash(fixTarget);
            bool useFix = choices?.UseFix ?? (fixSource is not null || fixTarget is not null && !removeFix);
            string payload = SelectRuntime(normal, plugins, useFix, useFix && FixBackupsEnabled(),
                ProfilePlugins.EquipmentUnlockPreference(ConfigDirectory) == true);
            if (choices != null) ProfilePlugins.RequireSaveSupport(payload);
            var expected = Payload.Select(name => Hash(Path.Combine(payload, name))).ToArray();
            // Generated interop and Unity libraries can be shared by copying them.
            // A fresh BepInEx installation generates its own caches on its first boot.
            if (!_preconfigured)
            {
                foreach (string name in new[] { "core", "interop", "unity-libs" })
                {
                    string directory = Path.Combine(normal, name);
                    if (!Directory.Exists(directory)) continue;
                    foreach (string source in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                        CopyIfChanged(source, Path.Combine(Root, name, Path.GetRelativePath(directory, source)));
                }
            }
            string[] targets = Payload.Select(name => Path.Combine(plugins, name)).ToArray();
            if (targets.Where((path, i) => !File.Exists(path) || Hash(path) != expected[i]).Any())
            {
                // The direct playtest entry also checks this receipt. Keep the profile
                // unlaunchable until all four DLLs belong to the same verified source.
                File.Delete(ready);
                for (int i = 0; i < Payload.Length; i++) CopyIfChanged(Path.Combine(payload, Payload[i]), targets[i], expected[i]);
                CheckPayload(plugins);
            }
            if (choices != null) choices.Sync();
            else if (fixSource is not null)
            {
                string expectedFix = Hash(fixSource);
                CopyIfChanged(fixSource, fixTarget ?? Path.Combine(Root, "plugins", FixPlugin), expectedFix);
                WriteReceipt(fixReceipt, expectedFix);
            }
            else
            {
                if (removeFix) File.Delete(fixTarget!);
                File.Delete(fixReceipt);
            }
            if (!File.Exists(Path.Combine(Root, Marker)))
            {
                WriteReceipt(Path.Combine(Root, OpenWorldSaveSlots.LauncherMarker), "Stars of Destiny Open World save profile v1");
                WriteReceipt(Path.Combine(Root, Marker), "Toran Discovery private save profile v2");
            }
            WriteReceipt(Path.Combine(Root, RuntimeHashes), string.Join(Environment.NewLine, expected));
            WriteReceipt(ready, expected[0]);
        }
        finally { gate.ReleaseMutex(); }
    }

    public ProcessStartInfo SteamLaunchInfo(string steamExe)
    {
        RequireFile(steamExe);
        var launch = new ProcessStartInfo(steamExe) { UseShellExecute = false, WorkingDirectory = GameFolder };
        foreach (string argument in new[] { "-applaunch", "1932640", "--doorstop-target-assembly", Path.Combine(Root, "core", Loader) })
            launch.ArgumentList.Add(argument);
        return launch;
    }

    public void Launch()
    {
        var profile = new CampaignProfile(GameFolder, 1, IsLiberation ? PlayMode.Liberation : PlayMode.OpenWorld, IsCustom ? Root : null);
        profile.Launch(new ProfilePlugins(profile));
    }
}
