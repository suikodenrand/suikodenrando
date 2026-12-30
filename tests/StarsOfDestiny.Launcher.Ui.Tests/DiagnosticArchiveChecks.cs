using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using StarsOfDestiny.Diagnostics;
using StarsOfDestiny.Launcher.Reporting;

internal static partial class Program
{
    private static void CheckDiagnosticArchives()
    {
        const string seed = "84936172";
        const string trace = "2026-01-23T14:52:03.456Z System.InvalidOperationException: GSD2 role=47 donor=82\n" +
            @"  at Battle.Party.Load(Int32 slot) in D:\Users\ZipFixture\Personal Folder\Party.cs:line 341" + "\n" +
            "Steam App 1932640 version=1.1.0.14\nusername=ArchiveUser computerName=HostFixture\n" +
            "SteamID=76561198123456789 email=contact@fixture.invalid 192.0.2.134 [2001:db8::8]:443\n" +
            "Authorization: Bearer FixtureBearer\nhttps://fixture.invalid/PrivateEndpoint?token=UrlFixture\n" +
            "NEW GAME seed=" + seed + "; mapping=abcd\n";
        string[] secrets =
        {
            "ZipFixture", "Personal Folder", "ArchiveUser", "HostFixture", "76561198123456789", "fixture.invalid",
            "192.0.2.134", "2001:db8::8", "FixtureBearer", "PrivateEndpoint", "UrlFixture", "HeaderFixture",
            "SettingFixture", "KeyFixture", "EventFixture", "BinaryFixture", "LockedFixture", "LegacyFixture", "ExcludedFixture"
        };
        Dictionary<string, string> Inspect(string path, bool hidden, params string[] logs)
        {
            using var archive = ZipFile.OpenRead(path);
            var entries = new Dictionary<string, string>();
            foreach (var entry in archive.Entries)
            {
                using var reader = new StreamReader(entry.Open(), new UTF8Encoding(false, true), false);
                entries.Add(entry.FullName, reader.ReadToEnd());
            }
            string all = Path.GetFileName(path) + "\n" + string.Join("\n", entries.Select(e => e.Key + "\n" + e.Value));
            foreach (string secret in secrets)
                Check(!all.Contains(secret, StringComparison.OrdinalIgnoreCase), $"ZIP leaked synthetic value {secret}.");
            Check(!hidden || !all.Contains(seed), "Excluded seed appeared in ZIP content or filenames.");
            Check(!Path.GetFileName(path).Contains(seed), "Campaign seed appeared in the archive filename.");
            Check(Path.GetFileName(path).Contains("Sanitized") && entries["Privacy.txt"].Contains("Older ZIPs") &&
                entries["Privacy.txt"].Contains(hidden ? "filtering is on" : "filtering is off") &&
                entries["Report.txt"].Length > 0, "Missing privacy guidance or report.");
            Check(logs.All(entries.ContainsKey) && entries.Keys.All(k =>
                k is "Privacy.txt" or "Report.txt" || logs.Contains(k)),
                "Unexpected archive entry or missing diagnostic log.");
            return entries;
        }

        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string reports = BugReport.DirectoryFor(root);
            string profile = Directory.CreateDirectory(Path.Combine(root, "ZipFixture")).FullName;
            string game = Directory.CreateDirectory(Path.Combine(root, "ArchiveUser")).FullName;
            string folder = Directory.CreateDirectory(Path.Combine(profile, RunEvidence.DirectoryName)).FullName;
            foreach (int title in new[] { 1, 2 })
            {
                foreach (bool permanentLosses in new[] { false, true })
                {
                    var campaign = new RunEvidence { Game = title };
                    campaign.IdentifyCampaign("Shuffle", seed);
                    Check(BugReport.Mode(campaign) == "Shuffle (rules unknown)" && campaign.Seed == seed,
                        "An incomplete admission guessed the campaign rules or lost the seed for filtering.");
                    campaign.CaptureSettings(permanentLosses, "XP=2");
                    string expectedMode = permanentLosses ? "Shuffle with Permanent Death" : "Shuffle";
                    string archive = BugReport.Export(reports, new ReportRun(folder, campaign));
                    var entries = Inspect(archive, true);
                    Check(entries["Report.txt"].Contains(" | " + expectedMode + Environment.NewLine) &&
                        Path.GetFileName(archive).Contains("-" + expectedMode.Replace(' ', '-') + "-"),
                        $"Suikoden {title} report lost the {expectedMode} label.");
                }
            }
            foreach (string mode in new[] { "Seven Seals", "Fixed roster", "FixedChosen", "FixedRandom" })
            {
                var campaign = new RunEvidence { Game = mode is "FixedChosen" or "FixedRandom" ? 2 : 1 };
                campaign.IdentifyCampaign(mode, seed);
                campaign.CaptureSettings(true, "XP=2");
                Check(BugReport.Mode(campaign) == mode, $"Permanent losses changed the {mode} label.");
            }
            Check(BugReport.Mode(new RunEvidence { Mode = "Shuffle " + seed }) == "Unknown",
                "Unrecognized campaign labels must stay out of reports and filenames.");

            var data = new RunEvidence
            {
                Game = 2,
                Mode = "Shuffle",
                Seed = seed,
                Room = "12/3/45",
                Action = "Battle",
                Build = "1.1.0 / " + Guid.NewGuid().ToString("N") + " HeaderFixture@fixture.invalid",
                Settings = "XP=2, hero=True, password=SettingFixture",
                ExceptionName = "InvalidOperationException",
                Occurrences = 7
            };
            var run = new ReportRun(folder, data);
            string prefix = Path.Combine(folder, data.Id);
            File.WriteAllText(prefix + ".BepInEx.private", trace + "Campaign identifier " + seed);
            File.WriteAllText(prefix + ".Shuffler.private", "PARTY weaponId=93\r\nseed=" + seed, new UTF8Encoding(true));
            File.WriteAllText(prefix + RunSnapshot.WindowsSuffix, "<Event><System><Computer>EventFixture</Computer></System></Event>");
            File.WriteAllText(prefix + ".ErrorLog.private", "MDMP\0BinaryFixture");
            File.WriteAllText(prefix + ".ErrorLog.1.private", "LockedFixture");
            File.WriteAllText(prefix + ".ErrorLog.2.private", "BinaryFixture\nValid first lines\nInvalid\0tail");
            File.WriteAllText(prefix + ".ErrorLog.3.private", "BinaryFixture\n-----BEGIN PRIVATE KEY-----\nDo not share");
            File.WriteAllText(prefix + ".ErrorLog.4.private", "BinaryFixture\n" + new string('x', 65537));
            File.WriteAllText(prefix + ".Unity.private", "ExcludedFixture");
            data.UnityLogPath = Path.Combine(profile, "different.log");
            File.WriteAllText(Path.Combine(profile, "LogOutput.2.log"), trace);
            File.WriteAllText(Path.Combine(game, "ErrorLog.log"), "GSD1 hit=19\nseed=" + seed + "\napiKey=KeyFixture");
            File.WriteAllBytes(Path.Combine(game, "LogOutput.log"), [0xff, 0x80, 0xee]);
            foreach (string extension in new[] { ".sav", ".dmp", ".cfg", ".log", ".json" })
                File.WriteAllText(Path.Combine(profile, "ExcludedFixture" + extension), "ExcludedFixture");

            string legacy = Path.Combine(reports,
                $"StarsOfDestiny-{data.Start.ToLocalTime():yyyyMMdd-HHmmss}-Suikoden-II-Shuffle-{data.Id[..8]}.zip");
            using (var old = ZipFile.Open(legacy, ZipArchiveMode.Create)) old.CreateEntry("LegacyFixture.txt");
            var originals = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
            using (File.Open(prefix + ".ErrorLog.1.private", FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var included = Inspect(BugReport.Export(reports, run, excludeSeed: false), false, "LogOutput.log", "avatar-shuffle.log");
                Check(included["Report.txt"].Contains(seed) && included["LogOutput.log"].Contains(seed),
                    "Opting in lost the campaign seed.");
                string path = BugReport.Export(reports, run);
                var saved = Inspect(path, true, "LogOutput.log", "avatar-shuffle.log");
                foreach (string useful in new[] { "1.1.0", "12/3/45", "XP=2", "hero=True", "InvalidOperationException" })
                    Check(saved["Report.txt"].Contains(useful), $"Report lost {useful}.");
                Check(saved["avatar-shuffle.log"].StartsWith("PARTY weaponId=93\r\n"), "Shuffler diagnostics lost.");
                string[] expected =
                {
                    "2026-01-23T14:52:03.456Z", "System.InvalidOperationException", "GSD2", "role=47 donor=82",
                    "at Battle.Party.Load(Int32 slot)", "line 341", "1932640", "1.1.0.14"
                };
                foreach (string useful in expected)
                    Check(saved["LogOutput.log"].Contains(useful), $"Saved log lost {useful}.");
                if (Environment.GetEnvironmentVariable("STARS_REPORT_PREVIEW") is { Length: > 0 } output)
                    File.Copy(path, Path.Combine(output, "synthetic-privacy-example.zip"), true);
            }

            var fallback = new RunEvidence { Game = 1, Build = "1.1.0.14" };
            var latest = Inspect(BugReport.ExportLatest(reports, fallback, profile, game),
                true, "Profile/LogOutput.2.log", "Game/ErrorLog.log");
            Check(latest["Report.txt"].Contains("1.1.0.14") && latest["Profile/LogOutput.2.log"].Contains("Battle.Party.Load") &&
                latest["Game/ErrorLog.log"].Contains("GSD1 hit=19"), "Fallback logs lost their debugging details.");
            var visible = Inspect(BugReport.ExportLatest(reports, fallback, profile, game, excludeSeed: false),
                false, "Profile/LogOutput.2.log", "Game/ErrorLog.log");
            Check(visible["Game/ErrorLog.log"].Contains(seed), "Fallback seed choice ignored.");

            // A summary filtering failure must never return a previous ZIP or publish a partial report.
            string[] before = Directory.GetFiles(reports);
            fallback.Settings = "HeaderFixture\0bad";
            try
            {
                BugReport.ExportLatest(reports, fallback, profile, game);
                throw new Exception("Invalid summary was accepted or a stale archive was returned.");
            }
            catch (InvalidDataException) { }
            Check(before.Order().SequenceEqual(Directory.GetFiles(reports).Order()), "An unsafe archive was created.");
            foreach (var (file, bytes) in originals)
                Check(File.ReadAllBytes(file).SequenceEqual(bytes), "A source file or legacy archive changed.");
            Check(!Directory.EnumerateFiles(reports, "*.partial").Any(), "Incomplete ZIP left behind.");
        }
        finally { Directory.Delete(root, true); }
    }
}
