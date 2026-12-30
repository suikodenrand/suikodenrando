using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarsOfDestiny.Dialogue;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;

internal static class DialogueChecks
{
    internal static void Run(string directory)
    {
        var run = new ToranCampaign();
        var keys = OpenWorldDialogue.Entries.Select(e => e.Key).ToHashSet();
        var invitations = new HashSet<string>(StringComparer.Ordinal);
        foreach (int id in CombatCatalog.NormalCombatIds)
        {
            string key = $"recruit.{id}";
            Check(keys.Contains(key) && keys.Contains($"joined.{id}"), "Missing recruit text.");
            string invitation = OpenWorldDialogue.Entries.Single(e => e.Key == key).DefaultText;
            Check(invitations.Add(invitation), $"Duplicate default invitation for {CombatCatalog.GetName(id)}.");
            Check(OpenWorldDialogue.PreviewPages(key, invitation).SequenceEqual(new[] { invitation }) &&
                OpenWorldDialogue.NativeMessage(key, invitation) == invitation.Replace('\n', '\u2220'),
                $"The default invitation for {CombatCatalog.GetName(id)} wrapped or used a second window.");
        }
        foreach (var line in OpenWorldDialogue.Entries)
            Check(OpenWorldDialogue.Validate(line.Key, line.DefaultText) is null, line.Name);
        foreach (string key in new[] { "recruit.21", "joined.21", "choice.recruit", "choice.decline", "fountain.open" })
            foreach (string command in new[] { "\u260612", "\u2642\u3231", "\u2606", "\u2642", "\u039b" })
                Check(OpenWorldDialogue.Validate(key, "Hello" + command) != null, "Native event command allowed in " + key);
        Check(OpenWorldDialogue.Validate("arrows.chest", "Lucky \u2606") == null, "Direct UI notice treated as an event command.");
        int role = CombatCatalog.NormalCombatIds.First(id => run.Runtime.MapDisplayId(id) != id);
        int fighter = run.Runtime.MapDisplayId(role);
        var messages = new Dictionary<string, string>
        {
            [$"recruit.{fighter}"] = "Sæll!\r\nPláss fyrir mig?",
            [$"joined.{fighter}"] = "brought snacks!",
            ["choice.recruit"] = "You're in!",
            ["choice.decline"] = "Later.",
            ["seal.3.chest"] = "A shiny {seal}!",
            ["seal.3.keeper"] = "Here, a {seal}.",
            ["arrows.chest"] = "Ten of these?",
            ["fountain.progress"] = "You have {count}.\nGood.\nKeep going!",
            ["future.line"] = "Keep me."
        };
        string path = OpenWorldDialogue.PathFor(directory);
        string loader = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, "BepInEx")).FullName;
        var trace = new List<string>();
        OpenWorldDialogue.Save(path, messages);
        ToranDialogueText.LoadProfile(loader, trace.Add);
        Check(ToranDialogueText.RecruitSections(run, role).Single() == "Sæll!\u2220Pláss fyrir mig?" &&
            ToranDialogueText.RecruitJoined(run, role) == "brought snacks!" &&
            ToranDialogueText.RecruitAnswers() == "You're in!\u2220Later.", "The displayed fighter or choice labels were lost.");
        Check(ToranDialogueText.Pickup("3-Star Seal and 10 arrows") == "A shiny 3-Star Seal!\nTen of these?" &&
            ToranDialogueText.Seal(3, "keeper") == "Here, a 3-Star Seal." &&
            ToranDialogueText.Fountain("fountain.progress", 5) == "You have 5.\u2220Good.\u2228Keep going!",
            "A seal token, paired prize, or page separator was lost.");
        Check(OpenWorldDialogue.Load(path)["future.line"] == "Keep me.", "Dropped a newer key.");
        string before = File.ReadAllText(path);
        foreach (var (key, invalid) in new[] { ("choice.recruit", "One\nTwo"), ("recruit.1", "A\u2220B"),
            ("joined.1", "<b>bad</b>"), ("seal.3.keeper", "Missing name"), ("fountain.progress", "{invalid}"),
            ("recruit.21", "Hello\u260612!"), ("choice.decline", "\u2642") })
        {
            try { OpenWorldDialogue.Save(path, new Dictionary<string, string> { [key] = invalid }); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid override saved for " + key);
        }
        Check(before == File.ReadAllText(path), "Saving an invalid edit changed the previous dialogue.");
        OpenWorldDialogue.Save(path, new Dictionary<string, string>());
        ToranDialogueText.LoadProfile(loader, trace.Add);
        Check(ToranDialogueText.RecruitAnswers() == "Recruit.\u2220Not now.", "Clearing overrides left stale choices.");
        File.WriteAllText(path, "{");
        ToranDialogueText.LoadProfile(loader, trace.Add);
        Check(trace.Last().Contains("default dialogue") && ToranDialogueText.Pickup("10 arrows") == "Found 10 arrows.",
            "A malformed file interfered with the campaign.");
        Console.WriteLine("Dialogue profile, shuffled identity, custom receipts, native choices and recovery passed.");
    }

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }
}
