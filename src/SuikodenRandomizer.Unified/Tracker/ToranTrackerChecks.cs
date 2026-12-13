extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.AvatarPlugin;

// All native reads happen on the game thread. The cached layout contains only managed,
// seed-stable labels. Every poll starts from the current save's flags and roster.
internal static class ToranTrackerChecks
{
    private static readonly ConditionalWeakTable<ToranCampaign, ToranTrackerRoster> Rosters = new();
    private static readonly ConditionalWeakTable<ToranCampaign, Dictionary<string, string>> Reveals = new();
    private static readonly (int Bank, (byte Mask, string Code)[] Rows)[] Banks =
        S1TreasureCatalog.Chests.Select(c => (c.FlagIndex, c.FlagMask))
            .Concat(OpenWorldPayoutChest.All.Select(c => ((int)c.FlagIndex, c.FlagMask)))
            .Append((16, (byte)32)) // Flowing Water Cane chest in the Dwarves' Vault
            .GroupBy(c => c.Item1).OrderBy(group => group.Key)
            .Select(group => (group.Key, group.Select(c => (c.Item2, $"chest_{group.Key}_{c.Item2}")).ToArray()))
            .ToArray();

    internal static void Capture(ToranCampaign run, Dictionary<string, object> values, bool developer)
    {
        var flags = GSD1.OldSrcBase.game_work?.tmpEventFlagS;
        if (flags is null || flags.Count <= Banks[^1].Bank || ToranOpenParty.Current is not { } party ||
            !ReferenceEquals(party.Discovery, run)) return;

        int opened = 0;
        foreach (var (bank, rows) in Banks)
        {
            // Alternate maps share a flag. Read each native byte only once.
            int bits = flags[bank];
            foreach (var (mask, code) in rows)
            {
                bool collected = (bits & mask) != 0;
                values[code] = collected;
                if (collected) opened++;
            }
        }
        values["chest_count"] = opened;
        ToranTrackerState.CaptureTravel(values, run.Seals);

        int seals = run.SealMask;
        int keepers = LiberationSealPlan.Has(seals, run.Seals.FortressSeal) ? 1 : 0;
        foreach (var keeper in run.KeeperSites)
        {
            int stars = run.Seals.Contact(keeper.Id).Stars;
            if (LiberationSealPlan.Has(seals, stars)) keepers++;
        }
        values["keeper_count"] = keepers;

        ToranTrackerState.CaptureFortress(values, ToranPiratesFortress.Enabled(run), run.FortressDefeated, run.Seals.FortressSeal);
        var roster = Rosters.GetValue(run, static campaign => new ToranTrackerRoster(campaign.Runtime.Profile,
            campaign.RecruitSites, ToranPiratesFortress.Enabled(campaign)));
        bool alternate = seals == LiberationSealPlan.AllSeals;
        roster.Capture(party.Record, party.IsNuzlocke, alternate, values);

        if (!developer) return;
        if (!Reveals.TryGetValue(run, out var labels))
        {
            labels = DeveloperLabels(run, roster);
            Reveals.Add(run, labels);
        }
        foreach (var pair in labels)
            values[pair.Key] = pair.Value;
    }

    private static Dictionary<string, string> DeveloperLabels(ToranCampaign run, ToranTrackerRoster roster)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var treasure = run.Runtime.TreasureActive ? run.Runtime.TreasureProfile : null;
        var plan = run.Seals.Rewards(treasure);
        var rooms = SpoilerCatalog.ChestSites.ToDictionary(c => (c.Bank, c.Mask), c => c.Room);
        foreach (var chest in S1TreasureCatalog.Chests)
        {
            string label = plan.InventoryItem(chest) is int item ? SpoilerCatalog.Items[item].Name : plan.PartyItems(chest)!;
            result[$"reward_{chest.FlagIndex}_{chest.FlagMask}"] = label;
        }
        result["reward_16_32"] = SpoilerCatalog.Items[plan.VaultReward].Name;
        foreach (var cash in OpenWorldPayoutChest.All)
            result[$"reward_{cash.FlagIndex}_{cash.FlagMask}"] = cash.Reward(treasure?.Seed)
                + (cash.IsExperience(treasure?.Seed) ? " XP" : " Potch");
        foreach (var (bank, mask, stars) in run.Seals.Chests)
            if (S1TreasureCatalog.TryGetChest(bank, mask, out var chest))
                result[$"seal_location_{stars}"] = chest.AreaName + " / " + rooms[(bank, mask)];
        foreach (var keeper in run.KeeperSites)
        {
            int stars = run.Seals.Contact(keeper.Id).Stars;
            if (stars != 0)
                result[$"seal_location_{stars}"] = SpoilerCatalog.Spot(keeper.Village, keeper.Map, keeper.X, keeper.Y);
        }
        if (run.Seals.FortressSeal is > 0 and var fortressStars)
            result[$"seal_location_{fortressStars}"] = LiberationSealPlan.FortressName + " / Interior";
        for (int i = 0; i < run.RecruitSites.Length; i++)
        {
            var site = roster.Site(i);
            string field = SpoilerCatalog.Spot(site.Village, site.Map, site.X, site.Y);
            result[$"recruit_{run.Runtime.Profile.GetDonor(site.Role)}"] = roster.IsStarter(i) ? "Starting party"
                : site.Late ? SpoilerCatalog.Meeting(site.Role) + " / Late offer at " + field : field;
        }
        return result;
    }
}
