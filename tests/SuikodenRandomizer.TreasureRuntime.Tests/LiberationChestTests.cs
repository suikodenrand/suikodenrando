using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using StarsOfDestiny.Liberation;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using UnityEngine.AddressableAssets;

internal static class LiberationChestTests
{
    // Original event table rows and flags exported from the installed village
    // bundles. In particular, the va7 crossroads are table 2, authored map 3.
    private static readonly (string Village, int Map, int Index, byte Bank, byte Mask, int X, int Y)[] Originals =
    {
        ("va7", 1, 2, 170, 0x01, 52, 12),
        ("va7", 1, 3, 170, 0x02, 56, 14),
        ("va7", 2, 4, 170, 0x04, 40, 34),
        ("va7", 3, 1, 170, 0x08, 26, 20),
        ("va7", 6, 2, 170, 0x20, 12, 38),
        ("va7", 6, 3, 170, 0x40, 9, 16),
        ("va7", 6, 4, 170, 0x80, 50, 32),
        ("va7", 11, 2, 171, 0x01, 49, 10),
        ("va8", 0, 5, 171, 0x02, 32, 16),
        ("va8", 1, 2, 171, 0x04, 38, 15),
        ("va8", 2, 2, 171, 0x08, 5, 35),
        ("va8", 4, 2, 171, 0x20, 7, 31),
        ("va8", 7, 2, 171, 0x40, 54, 36),
        ("va8", 8, 3, 171, 0x80, 10, 17),
        ("va8", 9, 4, 172, 0x01, 33, 50),
        ("va4", 3, 9, 172, 0x04, 35, 36),
        ("vb3", 12, 4, 173, 0x02, 26, 24),
        ("vb3", 13, 5, 173, 0x04, 59, 21),
        ("vb3", 13, 7, 173, 0x10, 13, 38),
        ("vb3", 20, 4, 173, 0x40, 73, 12),
        ("vb3", 20, 5, 173, 0x80, 63, 9),
        ("vb3", 20, 6, 174, 0x01, 45, 14),
        ("vb3", 20, 7, 174, 0x02, 35, 14),
        ("vb3", 6, 1, 174, 0x04, 19, 9),
        ("vb3", 8, 1, 174, 0x08, 26, 10),
        ("vb6", 2, 4, 174, 0x10, 18, 19),
        ("vb6", 2, 5, 174, 0x20, 29, 42),
        ("vb6", 4, 4, 174, 0x40, 24, 5),
        ("vb6", 4, 5, 174, 0x80, 10, 22),
        ("vb6", 4, 6, 175, 0x01, 33, 25),
        ("vb5", 0, 5, 175, 0x02, 62, 37),
        ("vb5", 9, 2, 175, 0x04, 56, 43),
        ("vb5", 10, 2, 175, 0x08, 34, 14),
        ("vb5", 13, 2, 175, 0x20, 15, 43),
        ("vb5", 13, 3, 175, 0x40, 34, 21),
        ("vb5", 13, 4, 175, 0x80, 39, 33),
        ("vb5", 16, 2, 176, 0x01, 50, 12),
        ("vb5", 19, 3, 176, 0x02, 14, 40),
        ("vb5", 19, 4, 176, 0x04, 52, 10),
        ("vc1", 1, 2, 176, 0x08, 7, 22),
        ("vc1", 2, 3, 176, 0x10, 40, 27),
        ("vc1", 3, 1, 176, 0x20, 11, 12),
        ("vc1", 4, 3, 176, 0x40, 53, 24),
        ("vc1", 5, 5, 176, 0x80, 24, 33),
        ("vc1", 6, 2, 177, 0x01, 36, 20),
        ("vc1", 7, 2, 177, 0x02, 3, 13),
        ("vc3", 5, 11, 177, 0x04, 30, 38),
        ("vc3", 10, 2, 177, 0x08, 6, 58),
        ("vc3", 10, 3, 177, 0x10, 72, 50),
        ("vc3", 10, 4, 177, 0x20, 32, 28),
        ("vc3", 15, 23, 177, 0x40, 9, 59),
        ("vc3", 20, 2, 177, 0x80, 43, 58),
        ("vc3", 20, 3, 178, 0x01, 32, 25),
        ("vc3", 20, 4, 178, 0x02, 58, 24),
        ("vc3", 24, 1, 178, 0x04, 14, 17),
        ("vc3", 26, 4, 178, 0x10, 9, 49),
        ("vc3", 31, 1, 178, 0x20, 23, 16),
        ("vc6", 1, 9, 178, 0x40, 29, 11),
        ("vc6", 3, 2, 178, 0x80, 26, 13),
        ("vc6", 4, 6, 179, 0x01, 5, 13),
        ("vc6", 6, 1, 179, 0x02, 24, 14),
        ("vc6", 8, 1, 179, 0x04, 23, 13),
        ("vc6", 9, 1, 179, 0x08, 24, 13),
        ("vc6", 10, 1, 179, 0x10, 29, 12),
        ("vd6", 2, 2, 179, 0x20, 13, 43),
        ("vd6", 2, 3, 179, 0x40, 44, 43),
        ("vd6", 3, 2, 179, 0x80, 7, 43),
        ("vd5", 1, 9, 180, 0x01, 69, 41),
        ("vd5", 1, 10, 180, 0x02, 22, 71),
        ("vd5", 6, 0, 180, 0x04, 8, 53),
        ("vd5", 7, 14, 180, 0x08, 31, 69),
        ("vd5", 7, 15, 180, 0x10, 47, 70),
        ("vd7", 0, 2, 180, 0x20, 45, 25),
        ("vf1", 2, 0, 180, 0x40, 28, 23),
        ("vf1", 4, 0, 180, 0x80, 53, 42),
        ("vf1", 7, 0, 181, 0x01, 70, 19),
        ("vf2", 1, 0, 181, 0x02, 50, 8),
        ("vf2", 8, 1, 181, 0x04, 5, 38),
        ("vf2", 8, 0, 181, 0x08, 26, 8),
        ("vf2", 10, 0, 181, 0x10, 7, 15),
        ("vf2", 9, 5, 181, 0x20, 16, 21),
        ("vg2", 1, 3, 181, 0x40, 25, 14),
        ("vg2", 2, 0, 181, 0x80, 23, 12),
        ("vg2", 5, 0, 182, 0x02, 23, 20),
        ("vg3", 1, 7, 182, 0x04, 58, 29),
        ("vh1", 2, 0, 182, 0x08, 8, 13),
        ("vh1", 13, 0, 182, 0x40, 40, 10),
        ("vs1", 6, 5, 183, 0x04, 4, 40),
        ("ve2", 5, 0, 183, 0x08, 27, 17),
        ("ve2", 7, 0, 183, 0x10, 37, 52),
        ("ve2", 7, 1, 183, 0x20, 42, 52),
        ("ve2", 8, 0, 183, 0x40, 37, 9),
        ("ve2", 8, 1, 183, 0x80, 81, 33),
        ("ve2", 9, 0, 184, 0x01, 26, 16),
        ("ve2", 16, 0, 184, 0x10, 22, 18),
        ("ve2", 16, 1, 184, 0x20, 27, 18),
        ("ve2", 19, 0, 184, 0x40, 23, 15),
        ("ve2", 19, 1, 184, 0x80, 28, 15),
        ("ve3", 6, 0, 185, 0x01, 19, 15),
        ("ve3", 7, 0, 185, 0x02, 19, 15),
        ("ve3", 8, 0, 185, 0x04, 20, 17),
        ("ve3", 12, 0, 185, 0x08, 27, 14),
        ("ve3", 13, 0, 185, 0x10, 13, 12),
        ("ve3", 16, 0, 185, 0x20, 13, 13),
        ("ve3", 17, 0, 185, 0x40, 19, 14),
        ("ve3", 18, 0, 185, 0x80, 18, 15),
        ("ve3", 19, 0, 186, 0x01, 19, 11),
        ("ve3", 23, 15, 186, 0x02, 39, 79),
        ("ve3", 24, 1, 186, 0x04, 35, 18),
        ("vh1", 1, 0, 186, 0x08, 53, 27),
        ("vf3", 2, 21, 187, 0x08, 6, 15),
        ("vd2", 4, 6, 187, 0x40, 35, 11),
        ("vd4", 1, 0, 187, 0x80, 31, 8),
        ("vs1", 7, 0, 188, 0x01, 14, 11),
        ("vd6", 4, 0, 197, 0x10, 15, 25),
        ("vd6", 4, 1, 197, 0x20, 24, 25)
    };

    private static void Check(bool accepted, string message)
    {
        if (!accepted) throw new InvalidOperationException(message);
    }

    private static Il2CppStructArray<byte> Native(IReadOnlyList<byte> data)
    {
        var result = new Il2CppStructArray<byte>(data.Count);
        for (int i = 0; i < data.Count; i++) result[i] = data[i];
        return result;
    }

    private static void LoadOriginals()
    {
        Addressables.Tables.Clear();
        foreach (var (name, map, index, bank, mask, x, y) in Originals)
        {
            string address = $"gsd1-classic-vil-{name}-{name}";
            if (!Addressables.Tables.TryGetValue(address, out var table))
                Addressables.Tables.Add(address, table = new VIL { name = name });
            var room = table.eventData[map] ??= new EVENT_VL();
            while (room.eventDat.Count <= index) room.eventDat.Add(null);
            Check(S1TreasureCatalog.TryGetChest(bank, mask, out var stock), "Unrecognized fixture.");
            room.eventDat[index] = new EVENT_WK
            {
                x = x,
                y = y,
                flag1 = 32,
                eventCom = Native(stock.Script),
                eventPut = Native(new byte[] { 8, bank, mask, 6, 0, 6, 6, 6, 6 })
            };
        }
    }

    private static Event_c Open(Chest anchor)
    {
        var asset = Addressables.Tables[$"gsd1-classic-vil-{anchor.AssetName}-{anchor.AssetName}"];
        OldSrcBase.global_work.vil = asset;
        var row = asset.eventData[anchor.MapIndex]!.eventDat[anchor.EventIndex]!;
        var put = row.eventPut!;
        S1TreasureCatalog.TryGetChest(put[1], put[2], out var stock);
        OldSrcBase.game_work.tmpEventFlagS[put[1]] |= put[2];
        return new Event_c
        {
            eventWK = row,
            eventNo = anchor.EventIndex,
            eventComTMP = Native(stock.Script),
            eventComTMPindex = stock.ItemOperandOffset
        };
    }

    private static bool Opened(Event_c driver)
    {
        var put = driver.eventWK!.eventPut!;
        return (OldSrcBase.game_work.tmpEventFlagS[put[1]] & put[2]) != 0;
    }

    internal static void Run()
    {
        LoadOriginals();
        var runtime = AvatarRuntime.Current!;
        var run = ToranCampaign.Current = new ToranCampaign();
        var covered = new HashSet<string>();
        try
        {
            for (int i = 0; i < 350 && covered.Count < Originals.Length; i++)
            {
                var data = LiberationGenerator.Create("preflight-" + i, i % 2 == 0 ? "gregminster" : "toran");
                run.Liberation = new Session(data, "test");
                for (int frame = 0; frame < 40 && !LiberationChests.Ready(run); frame++) LiberationChests.Update(run);
                Check(LiberationChests.Ready(run) && Addressables.Outstanding == 0, runtime.FaultReason ?? "Preflight failed.");
                covered.UnionWith(data.Placements.Keys);
            }
            Check(covered.Count == Originals.Length, "Did not load every original anchor.");
            var story = run.Liberation = new Session(LiberationGenerator.Create("AGILEN"), "agilen");
            var selected = story.Data.Chests.Where(c => story.Data.Placements.ContainsKey(c.ObjectiveId)).ToArray();
            var early = selected.First(c => story.IsAvailable(c.ObjectiveId));
            var later = selected.First(c => !story.IsAvailable(c.ObjectiveId));
            Addressables.Done = false;
            LiberationChests.Update(run);
            var waiting = Open(early);
            Check(!LiberationChests.Prefix(waiting, out _) && !Opened(waiting), "Preflight consumed a chest.");
            LiberationChests.Update(null);
            Check(Addressables.Outstanding == 0, "Exiting while loading leaked a handle.");
            Addressables.Done = true;
            for (int frame = 0; frame < 40; frame++) LiberationChests.Update(run);
            var locked = Open(later);
            Check(!LiberationChests.Prefix(locked, out _) && !Opened(locked) && !story.Pending &&
                locked.eventComTMP![locked.eventComTMPindex] == 0xfd, "Locked chest consumed or stalled.");
            var changed = Open(early);
            changed.eventComTMP![changed.eventComTMP.Count - 1] ^= 1;
            Check(!LiberationChests.Prefix(changed, out _) && !Opened(changed), "Modified padding passed.");
            var full = Open(early);
            Check(LiberationChests.Prefix(full, out var failed) && story.Pending, "No delivery ticket.");
            full.eventKettei = 0;
            LiberationChests.Postfix(full, failed, true);
            Check(!story.Pending && !Opened(full) && !story.Has(early.ObjectiveId), "Full inventory granted a key.");
            var retry = Open(early);
            Check(LiberationChests.Prefix(retry, out var claim) && story.Pending, "Retry rejected.");
            retry.eventKettei = 1;
            LiberationChests.Postfix(retry, claim, true);
            Check(!story.Pending && story.Has(story.Data.Placements[early.ObjectiveId]) && Opened(retry), "Missing successful key.");
            var duplicate = Open(early);
            Check(!LiberationChests.Prefix(duplicate, out _) && Opened(duplicate) && story.History.Length == 1,
                "Duplicate pickup allowed.");
            var ordinary = Open(story.Data.Chests.First(c => !story.Data.Placements.ContainsKey(c.ObjectiveId)));
            Check(LiberationChests.Prefix(ordinary, out var none) && none == null, "Ordinary chest was reserved.");
            foreach (var profile in new TreasureShuffleProfile?[] { null, runtime.TreasureProfile })
            {
                var plan = OpenWorldChestPlan.Liberation(profile);
                foreach (var chest in S1TreasureCatalog.Chests.Where(c => c.IsShuffleEligible))
                    Check(plan.PartyItems(chest) == null && plan.InventoryItem(chest) != null, "Seal displaced Liberation loot.");
            }
            run.Liberation = new Session(story.Data, "damaged");
            var original = Open(early).eventWK!.eventCom!;
            original[original.Count - 1] ^= 1;
            for (int frame = 0; frame < 40; frame++) LiberationChests.Update(run);
            Check(!LiberationChests.Ready(run) && runtime.FaultReason != null && Addressables.Outstanding == 0,
                "An incompatible original was admitted.");
        }
        finally
        {
            ToranCampaign.Current = null;
            LiberationChests.Update(null);
        }
    }
}
