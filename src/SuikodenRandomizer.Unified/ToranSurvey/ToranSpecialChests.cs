extern alias GSD1;

using System.Linq;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.AvatarPlugin;

// These five sites sit outside the normal item shuffle. The mirror and cane
// scripts also contain direct quest grants which an ITEM operand swap cannot remove.
internal static class ToranSpecialChests
{
    private static readonly byte[] Cane =
        { 65, 150, 10, 3, 0, 0, 12, 10, 10, 1, 28, 0, 0, 3, 2, 1, 0, 80, 0, 86, 9, 16, 32, 253, 253, 253, 253, 253 };

    internal static void Prepare(ToranCampaign run, string village, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        if (events is null || events.Count != room.mapEventMax) return;
        if (run.Runtime.TreasureActive && run.Runtime.TreasureProfile is { } profile)
            PreparePayouts(profile.Seed, village, map, room);
        switch (village, map, events.Count)
        {
            case ("vc3", 32, 2): Replace(1, 23, 16, 16, 32); break;
            case ("vd2", 4, 8): Replace(5, 41, 11, 187, 32); break;
            case ("vg2", 4, 2): Replace(0, 23, 12, 182, 1); break;
            case ("ve2", 10, 2): Replace(0, 23, 16, 184, 2); break;
            case ("ve2", 13, 2): Replace(0, 48, 21, 184, 8); break;
        }

        void Replace(int index, int x, int y, byte bank, byte mask)
        {
            var entry = events[index];
            if (entry is not { flag1: 32 } || entry.x != x || entry.y != y ||
                !ToranDiscoveryChest.BytesMatch(entry.eventPut, new byte[] { 8, bank, mask, 6, 0, 6, 6, 6, 6 }) ||
                !ToranDiscoveryChest.BytesMatch(entry.eventForm, new byte[] { 8, bank, mask, 5, 6, 6, 6, 6, 6 })) return;
            var treasure = run.Runtime.TreasureActive ? run.Runtime.TreasureProfile : null;
            var plan = run.Liberation is null ? run.Seals.Rewards(treasure) : OpenWorldChestPlan.Liberation(treasure);
            int item;
            if (bank == 16)
            {
                if (!ToranDiscoveryChest.BytesMatch(entry.eventCom, Cane)) return;
                item = plan.VaultReward;
            }
            else
            {
                if (!S1TreasureCatalog.TryGetChest(bank, mask, out var chest) || chest.IsShuffleEligible ||
                    !ToranDiscoveryChest.BytesMatch(entry.eventCom, chest.Script) ||
                    plan.InventoryItem(chest) is not int reward) return;
                item = reward;
            }

            // Borrow the ordinary chest beside the mirror. Its ITEM 255 receipt
            // uses the current chest's own flag and handles a full inventory.
            if (!S1TreasureCatalog.TryGetChest(187, 64, out var ordinary)) return;
            var commands = ordinary.Script.ToArray();
            commands[ordinary.ItemOperandOffset] = checked((byte)item);
            entry.eventCom = new(commands);
        }
    }

    private static void PreparePayouts(string seed, string village, int map, GSD1.EVENT_VL room)
    {
        var events = room.eventDat;
        foreach (var site in OpenWorldPayoutChest.All)
        {
            bool alternate = village == "vz2" && site.Village == "va2";
            if (map != site.Map || (!alternate && village != site.Village)) continue;
            int x = alternate ? 34 : site.X;
            int y = alternate ? site.Y == 14 ? 15 : 19 : site.Y;
            byte bank = site.FlagIndex, mask = site.FlagMask;
            for (int i = 0; i < events.Count; i++)
            {
                var entry = events[i];
                if (entry is not { flag1: 32 } || entry.x != x || entry.y != y ||
                    !ToranDiscoveryChest.BytesMatch(entry.eventPut, new byte[] { 8, bank, mask, 6, 0, 6, 6, 6, 6 }) ||
                    !ToranDiscoveryChest.BytesMatch(entry.eventForm, new byte[] { 8, bank, mask, 5, 6, 6, 6, 6, 6 }) ||
                    !ToranDiscoveryChest.BytesMatch(entry.eventCom, ToranPayoutScript.Original(site))) continue;
                entry.eventCom = new(site.IsExperience(seed) ? ToranPayoutScript.Experience : ToranPayoutScript.Potch(site, site.Reward(seed)));
                break;
            }
        }
    }
}
