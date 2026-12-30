using System;
using System.IO;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Unified;

internal static class CampaignRecordChecks
{
    internal static void CheckProfiles(string root)
    {
        string loader = Directory.CreateDirectory(Path.Combine(root, "profile")).FullName;
        string path = Path.Combine(loader, "StarsOfDestiny.profile");
        if (CampaignProfileMarker.Read(loader) != null) throw new InvalidOperationException("A markerless install acquired a profile.");
        foreach (string id in new[]
        {
            "s1/Shuffle", "s2/Shuffle", "s1/PermanentDeath", "s2/PermanentDeath", "s1/Nuzlocke", "s2/Nuzlocke",
            "s1/PluginsOnly", "s2/PluginsOnly", "s1/FixedRoster", "s2/FixedRoster", "s1/RandomRoster", "s2/RandomRoster",
            "s1/OpenWorld", "s1/Liberation"
        })
        {
            File.WriteAllText(path, id);
            if (CampaignProfileMarker.Read(loader) != id) throw new InvalidOperationException("Lost profile " + id);
        }
        foreach (string id in new[]
        {
            "", " ", "s1/", "s2/Vanilla", "s3/Shuffle", "s2/OpenWorld", "s2/Liberation", "s1/Unknown",
            "s1/PermanentDeath\r\n", "s2/PermanentDeath ", "s1/nuzlocke", " s2/Nuzlocke", "s1/Shuffle\0", "s1/Shuffle" + new string('x', 4096)
        })
        {
            File.WriteAllText(path, id);
            Reject(() => CampaignProfileMarker.Read(loader), "a damaged profile marker");
        }
        File.WriteAllText(path, "s1/Shuffle");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { CampaignProfileMarker.Read(loader); throw new InvalidOperationException("A locked marker was ignored."); }
            catch (IOException) { }
        }

        File.Delete(path);
        Directory.Delete(loader);

        foreach (var mode in Enum.GetValues<OpenWorldRecruitmentMode>())
        {
            string status = CampaignStatus.SevenSeals("test", new OpenWorldOptions(recruitmentMode: mode));
            string compact = status.Split('\n')[0];
            if (!compact.Contains("Seven Seals") || compact.Contains("Permanent Death") != (mode == OpenWorldRecruitmentMode.Nuzlocke) ||
                status.Contains("Field exchange") != (mode == OpenWorldRecruitmentMode.FieldExchange))
                throw new InvalidOperationException("Incorrect Seven Seals status for " + mode);
        }
    }

    internal static void CheckStatus(OpenWorldOptions rules, bool permanent)
    {
        string status = CampaignStatus.Summary("Shuffle", "test", rules);
        if (status != (permanent ? "Shuffle | Permanent Death | Seed: test" : "Shuffle | Seed: test"))
            throw new InvalidOperationException("Incorrect Shuffle status. " + status);
    }

    internal static void Check(int game, string identity, Action<string> load, Action<string> unbound)
    {
        string root = ToranCampaign.BindingDirectory;
        string rules = StoryRandomizerRules.BindingPath(root, identity);
        string roster = Path.Combine(root, "story-rosters", identity + ".roster");
        byte[] saved = File.ReadAllBytes(rules);
        byte[] losses = File.ReadAllBytes(roster);
        Reject(() => unbound(identity), "rules without a campaign");
        File.Delete(rules);
        try
        {
            Reject(() => load(identity), "missing rules with a surviving loss record");
            Reject(() => unbound(identity), "a loss record without a campaign");
            string[] record = System.Text.Encoding.UTF8.GetString(saved).Split('\n');
            var values = record[4].Split('|');
            values[1] = "0";
            record[4] = string.Join('|', values);
            File.WriteAllText(rules, string.Join('\n', record));
            Reject(() => load(identity), "ordinary rules with a loss record");
        }
        finally { File.WriteAllBytes(rules, saved); }
        if (!File.ReadAllBytes(roster).AsSpan().SequenceEqual(losses))
            throw new InvalidOperationException("Loading damaged rules changed the loss record.");
        unbound("absent");
        foreach (string name in new[] { "story-rules-v1", "story-rosters" })
        {
            string directory = Path.Combine(root, name);
            Directory.Move(directory, directory + ".saved");
            try
            {
                File.WriteAllText(directory, "blocked");
                Reject(() => load("absent"), "an obstructed " + name + " folder");
                Reject(() => unbound("absent"), "an obstructed " + name + " folder without a campaign");
            }
            finally
            {
                File.Delete(directory);
                Directory.Move(directory + ".saved", directory);
            }
        }
        try
        {
            foreach (var mode in new[] { "PermanentDeath", "Nuzlocke" })
            {
                File.WriteAllText(Path.Combine(root, "StarsOfDestiny.profile"), $"s{game}/{mode}");
                ProfileSaveDirectory.Profile = CampaignProfileMarker.Read(root);
                Reject(() => load("absent"), mode + " without saved rules");
                Reject(() => unbound("absent"), "an unbound " + mode + " save");
                load(identity);
            }
            File.WriteAllText(Path.Combine(root, "StarsOfDestiny.profile"), $"s{game}/Shuffle");
            ProfileSaveDirectory.Profile = CampaignProfileMarker.Read(root);
            unbound("absent");
        }
        finally
        {
            ProfileSaveDirectory.Profile = null;
            File.Delete(Path.Combine(root, "StarsOfDestiny.profile"));
        }
    }

    private static void Reject(Action action, string problem)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted " + problem + ".");
    }
}
