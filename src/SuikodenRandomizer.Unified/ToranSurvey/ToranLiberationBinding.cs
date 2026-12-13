using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

// Each revision has its own record. Writing a new record before SystemSave
// can publish its payload leaves the old pair valid if the native write fails.
internal static class ToranLiberationBinding
{
    private const string Version = "s1-liberation-save-v1";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(value)));

    private static (string Path, string Slot, string Revision) Resolve(string directory, string path, string json, string identity)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(identity))
            throw new InvalidDataException("No native Liberation save snapshot.");
        string slot = Path.GetFileName(path.Replace('\\', '/')).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(slot)) throw new InvalidDataException("Missing native Liberation save slot.");
        string revision = Hash(json) + ":" + identity;
        return (Path.Combine(directory, "liberation-v1", Hash(slot + "\n" + revision) + ".bin"), slot, revision);
    }

    internal static void Store(string directory, string path, string json, string identity, Session session)
    {
        var pair = Resolve(directory, path, json, identity);
        var snapshot = session.Save(pair.Slot, pair.Revision);
        using var output = new MemoryStream();
        using (var writer = new BinaryWriter(output, Utf8, true))
        {
            writer.Write(Version);
            writer.Write(Session.Mode);
            writer.Write(session.Data.RulesVersion);
            writer.Write(session.CampaignId);
            writer.Write(session.Data.Seed);
            writer.Write(session.Data.Start);
            writer.Write(session.Data.Flight);
            writer.Write(session.Data.Fingerprint);
            writer.Write(snapshot.Length);
            writer.Write(snapshot);
        }
        byte[] data = output.ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(pair.Path)!);
        string temporary = pair.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(true);
            }
            try { File.Move(temporary, pair.Path); }
            catch (IOException) when (File.Exists(pair.Path))
            {
                if (!data.AsSpan().SequenceEqual(Read(pair.Path)))
                    throw new InvalidDataException("This snapshot has different Liberation progress. Wait a second and save again.");
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static byte[] Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > 8192) throw new InvalidDataException("Invalid Liberation ledger size.");
        using var reader = new BinaryReader(file, Utf8);
        return reader.ReadBytes((int)file.Length);
    }

    internal static Session Load(string directory, string path, string json, string identity, string seed)
    {
        var pair = Resolve(directory, path, json, identity);
        byte[] bytes;
        try { bytes = Read(pair.Path); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidDataException("Restore the matching Liberation ledger and native save from backup.", ex);
        }
        using var input = new MemoryStream(bytes, false);
        using var reader = new BinaryReader(input, Utf8);
        if (reader.ReadString() != Version || reader.ReadString() != Session.Mode)
            throw new InvalidDataException("This save uses different Liberation campaign rules.");
        string rules = reader.ReadString();
        string campaign = reader.ReadString();
        if (reader.ReadString() != seed.Trim(' ')) throw new InvalidDataException("Liberation save seed mismatch.");
        if (rules != LiberationGenerator.RulesVersion && rules != LiberationGenerator.LegacyVersion)
            throw new InvalidDataException("Unsupported Liberation campaign rules.");
        var data = LiberationGenerator.FromVersion(rules, seed, reader.ReadString(), reader.ReadString());
        if (reader.ReadString() != data.Fingerprint) throw new InvalidDataException("Liberation placement fingerprint mismatch.");
        int length = reader.ReadInt32();
        if (length <= 0 || length != input.Length - input.Position) throw new InvalidDataException("Invalid Liberation ledger length.");
        var run = new Session(data, campaign);
        run.Restore(reader.ReadBytes(length), pair.Slot, pair.Revision);
        return run;
    }
}
