using System;
using System.IO;
using StarsOfDestiny.Launcher.Reporting;

internal static partial class Program
{
    private static void CheckDiagnosticSanitizer()
    {
        const string seed = "Sól 8295";
        var filter = new DiagnosticSanitizer(true, seed, "Fixture Alice", "DESKTOP-Fixture");
        var withSeed = new DiagnosticSanitizer(false, seed, "Fixture Alice", "DESKTOP-Fixture");
        void Redacted(string input, params string[] values)
        {
            foreach (var policy in new[] { filter, withSeed })
            {
                string output = policy.Text(input);
                foreach (string value in values)
                    Check(!output.Contains(value, StringComparison.OrdinalIgnoreCase), "Sensitive fixture survived: " + output);
            }
        }

        Redacted("Welcome FIXTURE ALICE on desktop-FIXTURE", "fixture alice", "desktop-fixture");
        Redacted(@"DOMAIN\OtherUser, user name = OldUser accountId=93850237", "DOMAIN", "OtherUser", "OldUser", "93850237");
        Redacted("""{"username":"Old Name","MachineName":"Other-PC","SteamId":"159753"}""", "Old Name", "Other-PC", "159753");
        Redacted("STEAM_0:1:586491 [U:1:78693516] 76561198999999999 S-1-5-21-8486-300-1001",
            "586491", "78693516", "76561198999999999", "8486");
        Redacted(@"C:\Users\Other User\OneDrive\Hidden\file.txt", "Other", "Hidden");
        Redacted(@"C:\Users\Smith, Alice Jane\Folder (2026)\Sensitive.txt", "Smith", "Alice Jane", "Sensitive");
        Redacted(@"userdata\49103850\1932640\remote", "49103850");
        Redacted("SteamID32 93468273", "93468273");
        Redacted(@"\\OfficeShare\Private Folder\Sensitive.txt", "OfficeShare", "Sensitive");
        Redacted(@"D:/Steam/userdata/4832619/1932640/remote", "4832619");
        Redacted("""{"path":"C:\\Users\\Another\\AppData\\Hidden"}""", "Another", "Hidden");
        Redacted("/home/UnixPerson/.config/game", "UnixPerson");
        Redacted("contact first.last+detail@domain.invalid from 192.0.2.125:1500", "first.last", "domain.invalid", "192.0.2.125");
        Redacted("endpoints [2001:db8::1]:80 fe80::3ff:fe21:3456%8 ::ffff:192.0.2.42 and ::1",
            "2001:db8", "fe80:", "3456", "ffff", "192.0.2.42", "::1");
        Redacted("authorization: Bearer SecretValue", "SecretValue");
        Redacted("--password WinSecret --auth-token AuthSecret -username OldAlias", "WinSecret", "AuthSecret", "OldAlias");
        Redacted("<Password>XmlSecret</Password><Computer>WinFixture</Computer>", "XmlSecret", "WinFixture");
        Redacted("Cookie: id=Fish; sid=SecretValue", "Fish", "SecretValue");
        Redacted("user=Frank password='space and quote' token=TokenValue api_key=TestKey clientSecret=SecretValue",
            "Frank", "space", "quote", "TokenValue", "TestKey", "SecretValue");
        Redacted("""{"access_token":"KeyToken","refreshToken":"KeyRefresh","password":"KeyPassword"}""",
            "KeyToken", "KeyRefresh", "KeyPassword");
        Redacted("Bearer abc.DEF-123 Basic YWJjOjEyMzQ= ghp_1234567890abc", "DEF", "YWJj", "1234567890");
        Redacted("https://agent:password@private.invalid/a/b?key=one#two", "agent", "private.invalid", "one", "two");
        Redacted(@"https:\/\/HostOne.invalid\/webhook\/SecretValue", "HostOne", "SecretValue");
        Redacted("steam://connect/privatehost/123 ftp://secret.invalid/user", "privatehost", "secret.invalid");
        Redacted("https%3A%2F%2Fexample.invalid%2Fhidden", "example.invalid", "hidden");

        const string useful = "2026-10-11T12:34:56.123Z [GSD1] Steam App 1932640 message=1102000164 " +
            "XP=2, potch=3, hero=True role=47 donor=82 MP=1/2/3/4 room=12/3/45 weaponId=93 " +
            "BepInEx 6.0.0.0 version=1.1.0.14 build 1.1.0 v2.3.4.5 NullReferenceException";
        Check(filter.Text(useful) == useful, "Lost version, game ID, setting or timestamp: " + filter.Text(useful));
        const string plugin = "[Info : BepInEx] Loading [Example 1.1.0.14]";
        Check(filter.Text(plugin) == plugin, "Lost a BepInEx plugin version.");
        const string chest = "LIBERATION chest=abc key=key.earring";
        Check(filter.Text(chest) == chest, "Lost a Liberation key ID.");
        string frame = filter.Text(@"   at Test.Game.Load(Int32 id) in D:\Source Code\Some Name\Test.cs:line 341");
        Check(frame.StartsWith("   at Test.Game.Load(Int32 id)") && frame.EndsWith(":line 341") && !frame.Contains("Some Name"),
            "Lost .NET frame or leaked path: " + frame);
        foreach (string path in new[] { @"C:\\Users\\First Middle Last\\Game.cs", "file:///C:/Users/First Middle Last/Game.cs" })
            Check(filter.Text("at Game.Run() in " + path + ":line 42") == "at Game.Run() in [path]:line 42",
                "Escaped path or local URI leaked part of a name or lost a line number.");
        string unity = filter.Text("  at Test.Game.Run () (at /Users/Håkon/Work/Test.cs:132)");
        Check(unity.Contains("Test.Game.Run") && unity.EndsWith(":132)") && !unity.Contains("Håkon"), "Unity frame: " + unity);

        foreach (string input in new[] { "value " + seed, "seed=" + seed + "; mapping=88", "Seed: " + seed + " | test" })
            Check(!filter.Text(input).Contains(seed) && withSeed.Text(input).Contains(seed), "Seed choice ignored: " + input);
        foreach (string input in new[] { "NEW GAME seed=Other Secret; mapping=abc", "TORAN DISCOVERY armed seed=Other Secret checks=6",
            """{"campaignSeed":"Other Secret","difficulty":"Hard"}""", "Shuffle | Seed: Other Secret 76 combat roles." })
            Check(!filter.Text(input).Contains("Secret"), "Unknown seed survived: " + filter.Text(input));
        Check(filter.Text("seed=Hidden Value; XP=3, hero=True").EndsWith("XP=3, hero=True"), "Settings after a seed lost.");
        const string complex = "Hidden; x=SecretTail";
        var complexSeed = new DiagnosticSanitizer(true, complex, "", "");
        Check(!filter.Text($"seed=\"{complex}\"; mapping=abc").Contains("SecretTail") &&
            !complexSeed.Text($"seed={complex}; mapping=abc").Contains("SecretTail"), "Seed separator exposed private text.");
        var yearSeed = new DiagnosticSanitizer(true, "2026", "", "");
        Check(yearSeed.Text("2026-12-20 name=2026 id=120267") == "2026-12-20 name=[seed] id=120267",
            "Numeric seed corrupted a timestamp or game ID.");
        var shortSeed = new DiagnosticSanitizer(true, "1", "", "");
        Check(shortSeed.Text("GSD1 seed=1; version=1.1.0 game=1932640") == "GSD1 seed=[seed]; version=1.1.0 game=1932640",
            "Short seed corrupted version or game ID.");
        foreach (string bad in new[] { "line\0bad", "-----BEGIN RSA PRIVATE KEY-----", new string('a', 65537) })
        {
            try { filter.Text(bad); throw new Exception("Unsafe text accepted."); }
            catch (InvalidDataException) { }
        }
    }
}
