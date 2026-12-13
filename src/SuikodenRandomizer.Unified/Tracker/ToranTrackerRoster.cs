using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Scenes;

namespace SuikodenRandomizer.AvatarPlugin;

// Save data uses the original role, while PopTracker shows the recruit's shuffled
// identity. Keep this mapping for the campaign, then read the ledger on every poll.
internal sealed class ToranTrackerRoster
{
    private sealed record Fighter(ToranWorldSites.RecruitSite Site, string Recruited, string Lost, string StarterCode, string Local, bool Starter);
    private sealed record Region(string Remaining, string Total, string Done);
    private readonly Fighter[] Fighters;
    private readonly Dictionary<string, Region> Regions = new(StringComparer.Ordinal);

    internal ToranTrackerRoster(AvatarShuffleProfile profile, ToranWorldSites.RecruitSite[] sites, bool fortressOffers = false)
    {
        var starters = profile.GetOpenWorldStartingRoles();
        var pirates = fortressOffers ? ToranWorldSites.FortressRecruits.ToDictionary(offer => offer.Role) : null;
        Fighters = sites.Select(planned =>
        {
            // Guarded saves with the earlier layout have both invitations.
            // Prefer the fortress on the map and count each fighter once.
            var site = pirates is not null && pirates.TryGetValue(planned.Role, out var offer) ? offer : planned;
            int id = profile.GetDonor(site.Role);
            bool starter = site.Role == starters.First || site.Role == starters.Second;
            string local = site.Late ? NativeVillage(site.Role) : site.Village;
            if (!starter)
            {
                Add(local);
                Add(site.Village);
            }
            return new Fighter(site, $"fighter_{id}", $"lost_{id}", $"starter_{id}", local, starter);
        }).ToArray();
    }

    private void Add(string asset)
    {
        if (asset.Length > 0 && !Regions.ContainsKey(asset))
            Regions.Add(asset, new($"recruits_{asset}", $"recruit_total_{asset}", $"recruit_done_{asset}"));
    }

    // Local conversations outside the scene registry follow the same exceptions as
    // SpoilerCatalog.Meeting. Never infer a village by parsing localized display text.
    private static string NativeVillage(int role) =>
        RecruitmentSceneRegistry.Entries.FirstOrDefault(s => s.SourceId == role)?.AssetName ??
        (role switch
        {
            20 or 67 => "vd2",
            22 => "vg3",
            69 => "vc2",
            70 => "vb6",
            72 => "ve1",
            _ => ""
        });

    internal bool IsStarter(int index) => Fighters[index].Starter;
    internal ToranWorldSites.RecruitSite Site(int index) => Fighters[index].Site;

    internal void Capture(ToranRosterRecord record, bool permadeath, bool alternate, Dictionary<string, object> values)
    {
        foreach (var region in Regions.Values)
            values[region.Remaining] = values[region.Total] = values[region.Done] = 0;
        int joined = 0, lost = 0, starters = 0;
        foreach (var fighter in Fighters)
        {
            // A permanent loss never reopens the original recruitment. Only
            // the roster ledger can record a loss. A temporary KO cannot.
            bool taken = record.Recruited.Contains(fighter.Site.Role);
            bool fallen = taken && permadeath && record.Lost.Contains(fighter.Site.Role);
            values[fighter.Recruited] = taken;
            values[fighter.Lost] = fallen;
            if (taken) joined++;
            if (fallen) lost++;
            if (fighter.Starter)
            {
                if (taken) starters++;
                values[fighter.StarterCode] = taken;
                continue;
            }

            // A late alternative replaces a native offer without double-counting.
            if (!Regions.TryGetValue(alternate ? fighter.Site.Village : fighter.Local, out var region)) continue;
            values[region.Total] = (int)values[region.Total] + 1;
            string key = taken ? region.Done : region.Remaining;
            values[key] = (int)values[key] + 1;
        }
        values["permadeath"] = permadeath;
        values["fighter_count"] = joined;
        values["field_count"] = joined - starters;
        values["living_count"] = joined - lost;
        values["lost_count"] = lost;
    }
}
