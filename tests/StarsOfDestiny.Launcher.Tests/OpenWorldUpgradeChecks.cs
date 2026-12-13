using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.IO;
using System.Linq;
using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;

internal static class OpenWorldUpgradeChecks
{
    internal static void Run(string game, OpenWorldProfile managed, Action<bool, string> check, Action<Action> reject)
    {
        string normal = Path.Combine(game, "BepInEx", "plugins");
        string app = Path.Combine(game, "launcher");
        string bundle = Directory.CreateDirectory(Path.Combine(app, "OpenWorldRuntime")).FullName;
        string root = Path.Combine(game, "local-playtest", "BepInEx");
        Directory.CreateDirectory(Path.Combine(root, "core"));
        File.WriteAllText(Path.Combine(root, OpenWorldProfile.Marker), "historical project profile");
        File.Copy(Path.Combine(game, "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll"), Path.Combine(root, "core", "BepInEx.Unity.IL2CPP.dll"));
        Directory.CreateDirectory(Path.Combine(root, "config"));
        string binding = Path.Combine(root, "config", "existing-run.roster");
        File.WriteAllText(binding, "existing save binding");
        var project = new OpenWorldProfile(game, root);

        const string host = "SuikodenRandomizer.dll";
        const string shared = "SuikodenRandomizer.Shared.dll";
        string Destination(OpenWorldProfile profile, string name) => Path.Combine(profile.Root, "plugins", "SuikodenRandomizer", name);
        foreach (string file in Directory.EnumerateFiles(normal, "*.dll")) File.Copy(file, Path.Combine(bundle, Path.GetFileName(file)));
        // A PE may carry an overlay. It distinguishes two otherwise compatible revisions of the same assembly version.
        using (var overlay = File.Open(Path.Combine(bundle, host), FileMode.Append)) overlay.WriteByte(42);
        File.WriteAllText(Path.Combine(app, "OpenWorld.profile"), Path.GetRelativePath(app, project.Root));
        var previous = AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY");
        try
        {
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", app);
            managed.Prepare();
            check(File.ReadAllBytes(Destination(managed, host)).SequenceEqual(File.ReadAllBytes(Path.Combine(normal, host))),
                "A portable bundle overrode the regular installation's same-version native runtime.");
            project.Prepare();
            check(File.ReadAllBytes(Destination(project, host)).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, host))) &&
                File.ReadAllText(binding) == "existing save binding" && !File.Exists(Path.Combine(root, OpenWorldSaveSlots.LauncherMarker)),
                "The paired project build, historical save namespace or current bindings were lost.");
            string bundledCore = Path.Combine(bundle, "SuikodenRandomizer.Core.dll");
            byte[] matchingCore = File.ReadAllBytes(bundledCore);
            string version = typeof(OpenWorldOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion ?? throw new InvalidOperationException("The test Core is missing its informational version.");
            string revision = version.Split('+').Last().Split('.').Last();
            check(revision.Length is 40 or 64 && revision.All(Uri.IsHexDigit), "The test Core needs a Git revision.");
            string emptyRoot = Path.Combine(game, "new-playtest", "BepInEx");
            Directory.CreateDirectory(Path.Combine(emptyRoot, "core"));
            File.WriteAllText(Path.Combine(emptyRoot, OpenWorldProfile.Marker), "new playtest profile");
            File.Copy(Path.Combine(root, "core", "BepInEx.Unity.IL2CPP.dll"), Path.Combine(emptyRoot, "core", "BepInEx.Unity.IL2CPP.dll"));
            var emptyProfile = new OpenWorldProfile(game, emptyRoot);
            try
            {
                // Keep the genuine Core API and assembly version. Only change the SDK's source revision.
                File.WriteAllBytes(bundledCore, ChangeRevision(matchingCore, revision, revision[0] == '0' ? '1' : '0'));
                RejectRevisionMismatch();
                project.Prepare();
                check(File.ReadAllBytes(Destination(project, host)).SequenceEqual(File.ReadAllBytes(Path.Combine(normal, host))),
                    "A same-version bundle from mixed source revisions took precedence over the complete installation.");

                File.WriteAllBytes(bundledCore, ChangeRevision(matchingCore, revision, 'g'));
                RejectRevisionMismatch();
            }
            finally { File.WriteAllBytes(bundledCore, matchingCore); }

            void RejectRevisionMismatch()
            {
                string installedCore = Path.Combine(normal, Path.GetFileName(bundledCore));
                File.Copy(bundledCore, installedCore, true);
                try { emptyProfile.Prepare(); }
                catch (InvalidDataException error) when (error.Message.Contains("Mixed Stars of Destiny runtime") &&
                    error.Message.Contains("SuikodenRandomizer.Core.dll"))
                {
                    check(!File.Exists(Destination(emptyProfile, host)), "A mixed payload copied files into the new profile.");
                    return;
                }
                finally { File.WriteAllBytes(installedCore, matchingCore); }
                throw new InvalidOperationException("The launcher accepted a Core with an incompatible source revision stamp.");
            }

            string fixFolder = Directory.CreateDirectory(Path.Combine(normal, "SuikodenFix")).FullName;
            string fix = Path.Combine(fixFolder, "Suikoden_Fix.dll");
            File.WriteAllText(fix, "first version");
            string installedHost = Path.Combine(normal, host);
            string bundledHost = Path.Combine(bundle, host);
            byte[] previousHost = File.ReadAllBytes(installedHost);
            byte[] currentBundle = File.ReadAllBytes(bundledHost);
            byte[] legacyHost = (byte[])previousHost.Clone();
            // Rename the fixture type in its metadata string heap without changing the assembly version.
            int marker = legacyHost.AsSpan().IndexOf("OpenWorldFixBackups\0"u8);
            check(marker >= 0, "The launcher test host is missing the backup isolation marker.");
            legacyHost[marker] = (byte)'X';
            File.WriteAllBytes(installedHost, legacyHost);
            File.WriteAllBytes(bundledHost, legacyHost);
            File.WriteAllBytes(Destination(managed, host), legacyHost);
            Directory.CreateDirectory(managed.ConfigDirectory);
            string fixConfig = Path.Combine(managed.ConfigDirectory, SettingsCatalog.FixFile);
            File.WriteAllText(fixConfig, "[Advanced]\nBackupSave = 2\n");
            reject(managed.Prepare);
            File.WriteAllText(fixConfig, "[Advanced]\nBackupSave = 0\n");
            managed.Prepare();
            check(File.ReadAllBytes(Destination(managed, host)).SequenceEqual(legacyHost), "Fix with backups off unnecessarily rejected a working legacy host.");
            File.WriteAllBytes(bundledHost, currentBundle);
            managed.Prepare();
            check(File.ReadAllBytes(Destination(managed, host)).SequenceEqual(currentBundle), "An old equal-version installation masked a capable portable runtime.");
            File.WriteAllText(fixConfig, "[Advanced]\nBackupSave = 2\n");
            managed.Prepare();
            File.WriteAllBytes(installedHost, previousHost);
            File.WriteAllText(Path.Combine(fixFolder, "Unrelated.dll"), "other plug-in");
            File.WriteAllText(Path.Combine(fixFolder, "SuikodenRandomizer.S1BattlePreview.dll"), "optional battle plug-in");
            foreach (var profile in new[] { managed, project })
            {
                profile.Prepare();
                string plugins = Path.Combine(profile.Root, "plugins");
                check(File.ReadAllText(Path.Combine(plugins, "Suikoden_Fix.dll")) == "first version" &&
                    !Directory.EnumerateFiles(plugins, "Unrelated.dll", SearchOption.AllDirectories).Any() &&
                    !Directory.EnumerateFiles(plugins, "SuikodenRandomizer.S1BattlePreview.dll", SearchOption.AllDirectories).Any(),
                    "The profile must load the installed Fix without importing other plug-ins or an optional battle engine.");
            }
            string projectFix = Path.Combine(project.Root, "plugins", "Suikoden_Fix.dll");
            File.WriteAllText(fix, "other version");
            project.Prepare();
            check(File.ReadAllText(projectFix) == "other version", "An updated Fix was not refreshed in the profile.");
            File.Delete(fix);
            project.Prepare();
            check(!File.Exists(projectFix), "An uninstalled Fix remained active in the prepared profile.");
            byte[] higherVersion = (byte[])previousHost.Clone();
            using (var stream = new MemoryStream(higherVersion))
            using (var pe = new PEReader(stream))
            {
                var metadata = pe.GetMetadataReader();
                // The Assembly row begins with HashAlgId (4 bytes), then major version (2).
                int offset = pe.PEHeaders.MetadataStartOffset + metadata.GetTableMetadataOffset(TableIndex.Assembly) + 4;
                BinaryPrimitives.WriteUInt16LittleEndian(higherVersion.AsSpan(offset), checked((ushort)(metadata.GetAssemblyDefinition().Version.Major + 1)));
            }
            File.WriteAllBytes(installedHost, higherVersion);
            project.Prepare();
            check(File.ReadAllBytes(Destination(project, host)).SequenceEqual(higherVersion), "An older bundled revision downgraded a newer local installation.");
            File.WriteAllBytes(installedHost, previousHost);
            project.Prepare();
            check(File.ReadAllBytes(Destination(project, host)).SequenceEqual(higherVersion), "Reopening the launcher regressed the verified newer private profile.");
            File.WriteAllText(Destination(project, shared), "interrupted copy");
            project.Prepare();
            check(File.ReadAllBytes(Destination(project, shared)).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, shared))),
                "An explicit profile could not recover an interrupted dependency copy.");

            File.Copy(Path.Combine(bundle, "SuikodenRandomizer.Core.dll"), Path.Combine(bundle, shared), true);
            project.Prepare();
            check(File.ReadAllBytes(Destination(project, host)).SequenceEqual(File.ReadAllBytes(Path.Combine(normal, host))),
                "A mixed bundle took precedence over a complete common installation.");
            File.Delete(Path.Combine(normal, host));
            project.Prepare(); // Both external candidates are unusable; the four installed hashes still match.
            using (var overlay = File.Open(Destination(project, shared), FileMode.Append)) overlay.WriteByte(77);
            reject(project.Prepare);
        }
        finally { AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", previous); }
    }

    private static byte[] ChangeRevision(byte[] assembly, string revision, char first)
    {
        var image = (byte[])assembly.Clone();
        byte[] original = Encoding.ASCII.GetBytes(revision);
        var remaining = image.AsSpan();
        int index = remaining.IndexOf(original);
        if (index < 0) throw new InvalidOperationException("Missing fixture revision in PE metadata.");
        do
        {
            remaining[index] = checked((byte)first);
            remaining = remaining[(index + original.Length)..];
            index = remaining.IndexOf(original);
        } while (index >= 0);
        return image;
    }
}
