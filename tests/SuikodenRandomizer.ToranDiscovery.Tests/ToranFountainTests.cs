using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarsOfDestiny.Dialogue;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranFountainTests
{
    private const string Original = "Original dialogue";
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Event_c Contact()
    {
        var row = new EVENT_WK { flag1 = 3, image = 132, x = 101, y = 61, eventCom = new([11, 0, 4, 0, 0, 2, 12, 253, 253, 253, 253, 253]) };
        return new Event_c { eventNo = 27, eventWK = row, eventComTMP = row.eventCom };
    }
    private static string Lookup(string category = "message", int id = ToranFountainContact.MessageId, string original = Original)
    {
        ToranDiscoveryFountainText.Postfix(category, id, ref original);
        return original;
    }
    private static string NativeMessage(Event_c driver)
    {
        ToranDiscoveryFountainMessage.Prefix(driver, out var previous);
        try { return Lookup(); }
        finally { ToranDiscoveryFountainMessage.Finalizer(previous); }
    }

    internal static void Run(ToranCampaign ready, ToranCampaign collecting)
    {
        var previousRun = ToranCampaign.Current;
        var village = OldSrcBase.global_work.village_c.vil;
        string previousAsset = village.name;
        village.name = "va1";
        try
        {
            ToranCampaign.Current = collecting;
            var driver = Contact();
            ToranDiscoveryFinale.TalkOrApproach(collecting, driver);
            Check(!ToranFountainContact.IsContact(new Event_c()) && NativeMessage(driver) == Original,
                "Starting the stock window substituted a string before the message instruction.");
            driver.eventComTMPindex = 3;
            string count = NativeMessage(driver);
            driver.backLogMessageId = ToranFountainContact.MessageId;
            Check(!ToranDiscoveryDialogueHistory.Prefix(driver), "The seal count logged the old man's stock line.");
            Check(count.Contains("6 of 7.") && count.Contains('∨') && !collecting.FinaleOpened && collecting.Dialogue.Count == 0,
                "The original stock window failed to display the seal count.");

            ToranCampaign.Current = ready;
            Check(Lookup() == Original && !ready.FinaleOpened, "A lookup outside an event opened the finale.");
            ToranDiscoveryFountainMessage.Prefix(driver, out var prior);
            try
            {
                Check(Lookup("name") == Original && Lookup(id: ToranFountainContact.MessageId + 1) == Original &&
                    Lookup(original: "") == "" && !ready.FinaleOpened, "A missing or unrelated lookup triggered the signal.");
                var neighbor = Contact(); neighbor.eventNo = 28; neighbor.eventComTMPindex = 3;
                Check(NativeMessage(neighbor) == Original && !ready.FinaleOpened,
                    "A nested NPC message inherited the fountain override.");
                string opened = Lookup();
                Check(opened.StartsWith("Seven seals.") && opened.Contains("The palace gate is open,") && ready.FinaleOpened && Lookup() == opened,
                    "The original lookup did not open the finale exactly once.");
            }
            finally { ToranDiscoveryFountainMessage.Finalizer(prior); }
            Check(Lookup() == Original && NativeMessage(driver).StartsWith("Seven seals."),
                "Exiting a lookup leaked text or a second lookup changed the same conversation.");

            driver.eventComTMPindex = 0;
            ToranDiscoveryFinale.TalkOrApproach(ready, driver);
            driver.eventComTMPindex = 3;
            string next = NativeMessage(driver);
            Check(next.StartsWith("The palace gate is open.") && ready.Dialogue.Count == 0 &&
                new[] { count, next }.SelectMany(message => message.Split('∨')).All(page => page.Split('∠').Length <= 2),
                "A fresh conversation repeated the signal, created a duplicate dialogue, or overflowed a page.");
            village.name = "vb1";
            Check(NativeMessage(driver) == Original, "A different village with matching coordinates got the fountain reply.");
            village.name = "va1";
            driver.eventWK.x--;
            Check(NativeMessage(driver) == Original, "A different actor inherited the old man's message.");
            driver = Contact(); driver.eventComTMP[4] = 1; driver.eventComTMPindex = 3;
            Check(NativeMessage(driver) == Original, "A different native message instruction was overridden.");
            ToranCampaign.Current = new ToranCampaign { OpenWorld = false };
            driver = Contact(); driver.eventComTMPindex = 3;
            driver.backLogMessageId = ToranFountainContact.MessageId;
            Check(ToranDiscoveryDialogueHistory.Prefix(driver), "The old man's story history is missing outside Open World.");
            Check(NativeMessage(driver) == Original, "A story campaign changed the original fountain dialogue.");
            CheckLongSignal();
        }
        finally { village.name = previousAsset; ToranCampaign.Current = previousRun; }
    }

    private static void CheckLongSignal()
    {
        var run = ToranCampaign.Current = new ToranCampaign(sealProgress: LiberationSealPlan.AllSeals) { OpenWorld = true };
        var directory = Directory.CreateTempSubdirectory("fountain-pages-");
        string loader = Path.Combine(directory.FullName, "BepInEx");
        string path = Path.Combine(directory.FullName, OpenWorldDialogue.FileName);
        try
        {
            string story = string.Join("\n\n", Enumerable.Range(0, 90).Select(i => $"Keeper {i} says hello.\nRemember the palace!"));
            OpenWorldDialogue.Save(path, new Dictionary<string, string> { ["fountain.open"] = story });
            ToranDialogueText.LoadProfile(loader, _ => { });
            var driver = Contact();
            ToranDiscoveryFinale.TalkOrApproach(run, driver);
            var received = new List<string>();
            for (int position = 0; position < driver.eventComTMP.Count - 5; position += 8)
            {
                driver.eventComTMPindex = position + 3;
                string line = NativeMessage(driver);
                driver.backLogMessageId = ToranFountainContact.MessageId;
                Check(!ToranDiscoveryDialogueHistory.Prefix(driver), "A seal speech continuation logged a stock line.");
                Check(line != Original && line.Length <= 400 && NativeMessage(driver) == line && run.FinaleOpened,
                    "A fountain continuation changed the signal or lost the current section.");
                received.Add(line);
            }
            Check(received.Count > 1 && string.Join("\u2228", received) == OpenWorldDialogue.NativeMessage("fountain.open", story)
                && driver.eventWK.eventCom.Count == 12, "Long fountain text was cut short or changed the original actor.");
            driver = Contact();
            ToranDiscoveryFinale.TalkOrApproach(run, driver);
            driver.eventComTMPindex = 3;
            Check(NativeMessage(driver).StartsWith("The palace gate is open."), "The signal repeated on the return visit.");
        }
        finally
        {
            File.Delete(path);
            ToranDialogueText.LoadProfile(loader, _ => { });
            directory.Delete();
        }
    }
}
