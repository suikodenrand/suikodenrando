#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;

public static partial class LiberationSmoke
{
    private static void Require(bool result, string label)
    {
        if (!result) throw new Exception("FAILED: " + label);
    }
    private static void Reject<T>(Action action, string label) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Unexpected success: " + label);
    }

    private static Ticket Begin(Session session, Chest chest)
    {
        return session.BeginChest(chest.AssetName, chest.MapIndex, chest.EventIndex, chest.ItemId, chest.CommandSha256);
    }

    private static void Pickup(Session session, string id)
    {
        var data = session.Data;
        Chest c = data.Chests.Single(x => x.ObjectiveId == id);
        var (area, village) = c.AssetName switch
        {
            "va4" => (0, 3),
            "va7" => (0, 6),
            "va8" => (0, 7),
            "vb3" => (1, 2),
            "vb5" => (1, 4),
            "vb6" => (1, 5),
            "vc1" => (2, 0),
            "vc3" => (2, 2),
            "vc6" => (2, 5),
            "vg2" => (6, 1),
            "vg3" => (6, 2),
            "vd2" => (3, 1),
            "vd7" => (3, 5),
            "vd4" => (10, 0),
            "vf3" => (5, 2),
            "vs1" => (9, 49),
            "vd5" => (3, 3),
            "vd6" => (3, 4),
            "vf1" => (3, 8),
            "vf2" => (5, 1),
            "ve2" => (4, 1),
            "ve3" => (4, 2),
            "vh1" => (7, 0),
            _ => throw new Exception("No native entrance for " + c.AssetName)
        };
        string blocked = ToranLiberationRoutes.Denied(session, area, village, c.MapIndex);
        Require(blocked == null, "Route to " + id + " blocked: " + blocked);
        Require(!session.Complete(id, Outcome.Success).Changed, "no direct chest grant");
        Require(session.InspectChest(c.AssetName, c.MapIndex, c.EventIndex, c.ItemId + 1, c.CommandSha256).Status == Status.Incompatible, "item mismatch");
        Require(session.InspectChest(c.AssetName, c.MapIndex, c.EventIndex, c.ItemId, "wrong").Status == Status.Incompatible, "hash mismatch");
        var abandoned = Begin(session, c);
        Require(abandoned != null && !session.FinishChest(abandoned, Outcome.InventoryFull).Changed, "retry when full");
        var t = Begin(session, c);
        Require(t != null && !session.FinishChest(abandoned, Outcome.Success).Changed && session.Pending, "stale chest result");
        Require(!session.FinishEncounter(t, Outcome.Victory).Changed && session.Pending, "wrong callback type");
        Reject<InvalidOperationException>(() => session.Save("1", "A"), "pending snapshot");
        var result = session.FinishChest(t, Outcome.Success);
        Require(result.Changed && result.AwardedKey == data.Placements[id] && session.Has(result.AwardedKey), "assigned key");
        Require(Begin(session, c) == null && !session.FinishChest(t, Outcome.Success).Changed, "one-time award");
    }

    private static void Fight(Session session, string id)
    {
        Require(!session.Complete(id, Outcome.Success).Changed && !session.Complete(id, Outcome.Victory).Changed, "no manual victory");
        var t = session.BeginEncounter(id);
        Require(t != null && session.BeginEncounter(id) == null, "one active battle");
        Require(!session.FinishEncounter(t, Outcome.Escape).Changed, "escape");
        var retry = session.BeginEncounter(id);
        Require(!session.FinishEncounter(t, Outcome.Victory).Changed && session.Pending, "stale battle result");
        Require(!session.FinishEncounter(retry, Outcome.Defeat).Changed && !session.Has(id), "defeat");
        var final = session.BeginEncounter(id);
        Require(session.FinishEncounter(final, Outcome.Victory).Changed, "victory " + id);
        Require(!session.FinishEncounter(final, Outcome.Victory).Changed, "duplicate victory");
    }

    private static void SaveTests(Session run, byte[] first)
    {
        var won = run.Save("1", "final");
        var bad = (byte[])won.Clone(); bad[bad.Length - 1] ^= 1;
        Reject<InvalidDataException>(() => run.Restore(bad, "1", "final"), "checksum");
        Reject<InvalidDataException>(() => run.Restore(won, "2", "final"), "slot");
        Reject<InvalidDataException>(() => run.Restore(won, "1", "earlier"), "revision");
        Reject<InvalidDataException>(() => run.Restore(won.Take(32).ToArray(), "1", "final"), "truncation");
        var other = new Session(run.Data, "another-campaign");
        Reject<InvalidDataException>(() => other.Restore(won, "1", "final"), "campaign");
        var d = run.Data;
        foreach (CampaignData changed in new[] {
            LiberationGenerator.Create(d.Seed + "-other", d.Start, d.Flight),
            LiberationGenerator.Create(d.Seed, d.Start, d.Flight == "start" ? "earned" : "start"),
            LiberationGenerator.Create(d.Seed, d.Start == "toran" ? "gregminster" : "toran", d.Flight) })
        {
            var mismatch = new Session(changed, run.CampaignId);
            Reject<InvalidDataException>(() => mismatch.Restore(won, "1", "final"), "seed or settings");
        }
        // Even a well-checksummed duplicate action must fail legal replay.
        var edit = (byte[])won.Clone(); edit[38] = edit[40]; edit[39] = edit[41];
        using (var sha = SHA256.Create())
            sha.ComputeHash(edit, 0, edit.Length - 32).CopyTo(edit, edit.Length - 32);
        Reject<InvalidDataException>(() => run.Restore(edit, "1", "final"), "replayed action");
        Require(run.Won && run.Save("1", "final").SequenceEqual(won), "failed load leaves state intact");
        run.Restore(first, "1", "first");
        Require(!run.Won && run.History.Length == 0 && run.Keys.Length == d.StartingKeys.Length, "rewind");
        var pick = d.Chests.FirstOrDefault(c => run.IsAvailable(c.ObjectiveId));
        var pending = pick == null ? null : Begin(run, pick);
        run.Restore(won, "1", "final");
        Require(run.Won && !run.Pending && !run.FinishChest(pending, Outcome.Success).Changed, "load invalidates ticket");
    }

    private static void Walk(string seed, string start, string flight, bool reverse)
    {
        var data = LiberationGenerator.Create(seed, start, flight);
        var run = new Session(data, "testing");
        var first = run.Save("1", "first");
        var objects = data.Chests;
        Require(data.InspectSources(objects).Allowed, "source checks");
        var selected = objects.First(c => data.Placements.ContainsKey(c.ObjectiveId));
        Require(!data.InspectSources(objects.Where(c => c != selected)).Allowed, "missing source");
        Require(!data.InspectSources(objects.Concat(new[] { selected })).Allowed, "repeated source");
        var ordinary = objects.First(c => !data.Placements.ContainsKey(c.ObjectiveId));
        Require(!run.CheckPermanentClosure(new[] { selected.ObjectiveId }).Allowed, "refuse a lost key");
        Require(!run.CheckPermanentClosure(new[] { "unknown" }).Allowed, "refuse unknown loss");
        Require(run.CheckPermanentClosure(new[] { ordinary.ObjectiveId }).Allowed, "ordinary chest closure");
        Require(run.InspectChest(ordinary.AssetName, ordinary.MapIndex, ordinary.EventIndex, ordinary.ItemId, ordinary.CommandSha256).Status == Status.Native, "native passthrough");
        Require(!run.CheckGate("missing").Allowed && run.CheckGate("streets").Allowed, "known gates");
        Require(!run.CheckGate("march").Allowed && run.BeginEncounter("hydra") == null, "early finale blocked");
        Require(run.AirshipAvailable == (flight == "start"), "initial flight");
        Require(!run.Complete("invalid", Outcome.Success).Changed, "unknown event");
        for (int round = 0; !run.Won; round++)
        {
            Require(round < data.Objectives.Length, "termination");
            var available = run.Available();
            Require(available.Length > 0, "reachable progression");
            // Two distinct exploration orders per setting. Pick up every shuffled key before the ending.
            var n = (reverse ? available.Reverse() : available.AsEnumerable()).OrderBy(o => o.Id == "hydra").First();
            string id = n.Id;
            Require(run.CheckGate("march").Allowed == (run.Has("sonya") && run.Has("alliance")), "march gate");
            Require(run.CheckGate("tower").Allowed == (run.Has("checkpoint") && (run.Has("kirinji") || run.Has("alliance"))), "alternate route");
            Require(run.AirshipAvailable == (flight == "start" || run.Has("alliance")), "flight entitlement");
            if (n.Kind == "Chest")
            {
                Require(!run.CheckPermanentClosure(new[] { id }).Allowed, "key cannot disappear");
                Pickup(run, id);
                Require(run.CheckPermanentClosure(new[] { id }).Allowed, "allow after claim");
            }
            else if (n.IsEncounter) Fight(run, id);
            else if (id == "paintings")
            {
                Require(!run.Complete(id, Outcome.Success, 1, 2, 3, 4).Changed, "wrong paintings");
                Require(run.Complete(id, Outcome.Success, 3, 2, 4, 1).Changed, "correct paintings");
            }
            else
            {
                Require(!run.Complete(id, Outcome.Cancelled).Changed, "no cancelled interaction");
                Require(run.Complete(id, Outcome.Success).Changed, "interaction " + id);
            }
            Require(run.Has(id) && run.History.Length == round + 1, "exactly one commit");
            if (round % 7 == 0)
            {
                string revision = "checkpoint-" + round;
                byte[] checkpoint = run.Save("1", revision);
                run = new Session(data, "testing");
                run.Restore(checkpoint, "1", revision);
                Require(run.Has(id) && run.History.Length == round + 1, "checkpoint round trip");
            }
        }
        Require(data.Objectives.Where(n => !n.Optional).All(n => run.Has(n.Id)), "all required objectives");
        Require(run.Keys.Length == data.KeyNames.Count && run.Available().Length == 0, "all keys and terminal state");
        SaveTests(run, first);
    }

    private static void InvalidLayouts()
    {
        var d = LiberationGenerator.Create("invalid-layout-tests");
        var keys = d.KeyNames.ToDictionary(p => p.Key, p => p.Value);
        var placements = d.Placements.ToDictionary(p => p.Key, p => p.Value);
        Action rebuild = () => new CampaignData(d.Objectives, d.Gates, d.Chests, keys, d.StartingObjectives,
            d.StartingKeys, placements, d.Seed, d.Start, d.Flight, d.Fingerprint);
        string earring = placements.Single(p => p.Value == "key.earring").Key;
        string second = placements.Keys.First(k => k != earring);
        placements[earring] = placements[second];
        Reject<ArgumentException>(rebuild, "duplicate key source");
        // Keep every key unique but put the earring behind Kwaba, which needs that very key.
        const string roof = "chest_kouan_roof";
        if (placements.TryGetValue(roof, out string swap)) placements[earring] = swap;
        else placements.Remove(earring);
        placements[roof] = "key.earring";
        Reject<ArgumentException>(rebuild, "self-locked layout");
    }

    private static void CheckField()
    {
        var sites = ToranLiberationSites.All;
        var scenes = new SceneTests();
        var data = LiberationGenerator.Create("AGILEN");
        Require(data.Chests.Length == 116 && data.Placements.Count == 11, "expanded key pool");
        Require(data.Chests.Any(c => c.AssetName == "vc3" && c.MapIndex == 15 && c.EventIndex == 23), "Vault lift chest");
        Require(data.Fingerprint == LiberationGenerator.Create("AGILEN").Fingerprint, "repeatable placements");
        Require(data.KeyNames.Keys.All(key => LiberationItems.Purpose(key).Length > 0), "party item descriptions");
        Require(sites.Length < 256, "marker byte");
        foreach (var step in data.Objectives.Where(x => x.Kind != "Chest" && x.Id is not ("toran" or "hydra" or "gide" or "march" or "kasim")))
            Require(sites.Any(s => s.Id == step.Id && s.Type != ToranLiberationSites.Kind.Travel), "world interaction for " + step.Id);
        foreach (var spot in sites)
        {
            var form = spot.Condition();
            Require(spot.Actor ? form.SequenceEqual(new byte[] { 5, 6 }) && spot.Index < spot.Size :
                form.Length == 8 && form[6] == 3 && form[7] == 6 && spot.Contains(form[1], form[4]), "native interaction " + spot.Id);
            Require(spot.Actor || !sites.Any(s => s != spot && !s.Actor && s.Asset == spot.Asset && s.Room == spot.Room &&
                spot.Left <= s.Right && s.Left <= spot.Right && spot.Top <= s.Bottom && s.Top <= spot.Bottom), "overlap " + spot.Id);
        }
        var quick = LiberationGenerator.Create("Freight", "toran");
        var run = new Session(quick, "cargo");
        Require(quick.Placements.Count == 9 && quick.Chests.Count(c => c.AssetName != "vb5") == 107 && !quick.Chests.Any(c => c.AssetName == "vb5" && quick.Placements.ContainsKey(c.ObjectiveId)), "no skipped castle keys");
        Require(!run.CheckGate("cargo").Allowed && ToranLiberationRoutes.FieldDenied(run, 6) != null, "no free charter");
        LiberationConversations.Interact(run, "plans");
        Require(run.Has("plans") && !run.Has("engine") && run.CheckGate("cargo").Allowed &&
            ToranLiberationRoutes.Denied(run, 6, 0, 0) == null && ToranLiberationRoutes.FieldDenied(run, 6) == null &&
            ToranLiberationRoutes.Denied(run, 9, 2, 0) == null && ToranLiberationRoutes.Denied(run, 10, 0, 0) != null &&
            ToranLiberationRoutes.FieldDenied(run, 10) != null, "Kage opens freight only");
        var coverage = new HashSet<string>();
        bool earlyTeo = false, earlyNeclord = false, engineFirst = false;
        var routes = sites.Where(s => s.Type == ToranLiberationSites.Kind.Travel).ToHashSet();
        for (int i = 0; i < 512; i++)
        {
            var d = LiberationGenerator.Create("field-" + i, i % 2 == 0 ? "gregminster" : "toran", (i & 2) == 0 ? "earned" : "start");
            coverage.UnionWith(d.Placements.Keys);
            var session = new Session(d, "test");
            // Walk the actual interaction set, postponing the engine on half
            // the seeds. Only scripted native events may bypass the site list.
            for (int turn = 0; !session.Won; turn++)
            {
                Require(turn < 55, "field route stalled " + i);
                var next = session.Available().Where(o => o.Id != "kasim")
                    .OrderBy(o => o.Id == "hydra" ? 3 : o.Id == ((i & 4) == 0 ? "engine" : "plans") ? 2 : 0).First();
                string id = next.Id;
                if (i < 32) scenes.Check(session, id);
                if (id == "engine" && !session.Has("plans")) engineFirst = true;
                if (!session.Has("engine") && id == "teo") earlyTeo = true;
                if (!session.Has("engine") && id == "neclord") earlyNeclord = true;
                foreach (var spot in routes.ToArray())
                    if (spot.Active(session)) routes.Remove(spot);
                if (next.Kind == "Chest")
                {
                    var loc = d.Chests.Single(c => c.ObjectiveId == id);
                    session.FinishChest(Begin(session, loc), Outcome.Success);
                }
                else if (next.IsEncounter)
                {
                    Require(id is "toran" or "gide" or "hydra" || sites.Any(s => s.Type == ToranLiberationSites.Kind.Battle && s.Id == id && s.Active(session)), "missing fight " + id);
                    session.FinishEncounter(session.BeginEncounter(id), Outcome.Victory);
                }
                else if (id == "paintings")
                {
                    var gallery = new LiberationGallery();
                    foreach (int n in new[] { 1, 1, 2, 3 }) gallery.Touch(session, n, "frame");
                    Require(!session.Has(id), "gallery rejects wrong order");
                    foreach (int n in new[] { 3, 2, 4, 1 }) gallery.Touch(session, n, "frame");
                }
                else if (id == "march") session.Complete(id, Outcome.Success);
                else
                {
                    Require(sites.Any(s => s.Type == ToranLiberationSites.Kind.Story && s.Id == id && s.Active(session)), "missing contact " + id);
                    if (i % 2 == 0)
                        LiberationConversations.FinishScene(session, id, id == "warren" && session.Has("milich"));
                    else LiberationConversations.Interact(session, id);
                    int before = session.History.Length;
                    Require(LiberationConversations.FinishScene(session, id, false) == "", "late scene end " + id);
                    LiberationConversations.Interact(session, id);
                    Require(before == session.History.Length, "repeat conversation " + id);
                }
                Require(session.Has(id), "local event failed " + id);
            }
        }
        scenes.Report();
        Require(coverage.Count == data.Chests.Length, "all expanded anchors appear");
        Require(routes.Count == 0, "unusable point " + string.Join(", ", routes.Select(r => r.Id)));
        Require(earlyTeo && earlyNeclord && engineFirst, "both branches can lead");
        Console.WriteLine("512 field routes completed, including Teo and Neclord before Engine. All {0} native chest anchors drawn.", coverage.Count);
    }

    public static void Run()
    {
        PannuTests();
        InvalidLayouts();
        var sample = LiberationGenerator.FromVersion(LiberationGenerator.LegacyVersion, "AGILEN", "gregminster", "earned");
        Require(sample.Fingerprint == "L2-5a34e09f3044-2bb73d73-eb768e90" &&
            sample.Placements.Count == 11 && sample.Placements["chest_seifu_crossroads"] == "key.earring" &&
            sample.Placements["chest_moravia_west"] == "key.engine", "supplied AGILEN spoiler parity");
        CheckField();
        int count = 0;
        foreach (string seed in new[] { "Liberation", "Óðinn 42", "crossover", "000000" })
            foreach (string start in new[] { "gregminster", "toran" })
                foreach (string flight in new[] { "earned", "start" })
                    foreach (bool reverse in new[] { false, true }) { Walk(seed, start, flight, reverse); count++; }
        Console.WriteLine("Passed {0} full C# campaigns, chest and battle retries, gates, gallery, saves and rejected restores.", count);
    }

    public static void Main() { Run(); }
}
