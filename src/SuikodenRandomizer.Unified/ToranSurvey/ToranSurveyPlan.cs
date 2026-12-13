using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranSurveyPlan
{
    internal const string Version = "s1-toran-survey-v1";
    internal const int Garan = 0, Kaku = 1, Sansuke = 2, Trail = 3, Medicine = 4, Circlet = 5;
    internal const int AllChecks = (1 << 6) - 1;
    private static readonly string[] CheckIds = { "garan.kai", "kaku.sergei", "forest.sansuke" };
    internal int ForestRecruit { get; }
    internal int MountainRecruit { get; }

    private ToranSurveyPlan(int forest, int mountain)
    {
        ForestRecruit = forest;
        MountainRecruit = mountain;
    }

    internal static ToranSurveyPlan Create(string seed)
    {
        // Same canonical JSON and SHA-256 ranking as tools/s1_open_world/prototype.py.
        // The host supplies the already validated NFC seed from the saved avatar profile.
        string escaped = seed.Replace("\\", "\\\\").Replace("\"", "\\\"");
        byte[]? lowest = null;
        ToranSurveyPlan? selected = null;
        for (int forest = Garan; forest <= Kaku; forest++)
        {
            for (int mountain = Garan; mountain <= Sansuke; mountain++)
            {
                if (forest == mountain) continue;
                string f = "[\"" + CheckIds[forest] + "\",\"forest\"]";
                string m = "[\"" + CheckIds[mountain] + "\",\"mountains\"]";
                string pair = string.CompareOrdinal(CheckIds[forest], CheckIds[mountain]) < 0 ? f + "," + m : m + "," + f;
                byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("[\"" + Version + "\",\"" + escaped + "\",[" + pair + "]]"));
                if (lowest is not null && hash.AsSpan().SequenceCompareTo(lowest) >= 0) continue;
                lowest = hash;
                selected = new ToranSurveyPlan(forest, mountain);
            }
        }
        return selected ?? throw new InvalidOperationException("No viable survey layout.");
    }

    internal static bool Has(int mask, int check) => (mask & (1 << check)) != 0;
    internal bool ForestOpen(int mask) => Has(mask, ForestRecruit);
    internal bool MountainsOpen(int mask) => Has(mask, MountainRecruit);
    internal static bool ForestSurveyed(int mask) => Has(mask, Sansuke) || Has(mask, Trail);
    internal static bool MountainsSurveyed(int mask) => Has(mask, Medicine) || Has(mask, Circlet);
    internal static bool CanReport(int mask, bool atHq) => atHq && ForestSurveyed(mask) && MountainsSurveyed(mask);

    internal bool Admits(int check, int mask) => check switch
    {
        Sansuke or Trail => ForestOpen(mask),
        Medicine or Circlet => MountainsOpen(mask),
        _ => check is Garan or Kaku
    };

    internal static (int Mask, bool Reported)? Load(string folder, string identity, string fingerprint)
    {
        string path = Path.Combine(folder, identity + ".txt");
        string[] fields;
        try { fields = File.ReadAllLines(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if (fields.Length != 4 || fields[0] != Version || fields[1] != fingerprint
            || !int.TryParse(fields[2], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int mask) || mask < 0 || mask > AllChecks
            || fields[3] is not ("open" or "reported") || (fields[3] == "reported" && !CanReport(mask, true)))
            throw new InvalidDataException("The Toran Survey binding does not match this campaign.");
        return (mask, fields[3] == "reported");
    }

    internal static void Store(string folder, string identity, string fingerprint, int mask, bool reported)
    {
        Directory.CreateDirectory(folder);
        if (Load(folder, identity, fingerprint) is { } prior)
        {
            if (prior != (mask, reported)) throw new InvalidDataException("Conflicting Toran Survey snapshot.");
            return;
        }
        string path = Path.Combine(folder, identity + ".txt");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.WriteLine(Version);
                writer.WriteLine(fingerprint);
                writer.WriteLine(mask.ToString(System.Globalization.CultureInfo.InvariantCulture));
                writer.WriteLine(reported ? "reported" : "open");
                writer.Flush();
                stream.Flush(true);
            }
            try { File.Move(temp, path); }
            catch (IOException) when (Load(folder, identity, fingerprint) == (mask, reported)) { }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
