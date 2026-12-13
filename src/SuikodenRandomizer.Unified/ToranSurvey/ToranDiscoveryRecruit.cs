extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Scenes;
using SuikodenRandomizer.Core.Avatars;
using System;
using System.Collections.Generic;
using System.Linq;

using static SuikodenRandomizer.AvatarPlugin.ToranWorldSites;

namespace SuikodenRandomizer.AvatarPlugin;

// The stock event grants the canonical role. The ordinary character randomizer
// already supplies its shuffled name, portrait, field sprite and combat data.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventMemberIn))]
internal static class ToranDiscoveryRecruit
{
    internal sealed record Grant(ToranCampaign Campaign, int Role, int Check, GSD1.Event_c? Meeting = null);

    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance, out Grant? __state)
    {
        __state = null;
        if (ToranCampaign.Current is not { } run || GSD1.OldSrcBase.game_work?.party_data is not { } party) return true;
        var code = __instance.eventComTMP;
        int cursor = __instance.eventComTMPindex;
        if (code is null || cursor < 1 || cursor >= code.Count || code[cursor - 1] != 0x45) return true;
        if (code[cursor] == 0xff && cursor + 1 < code.Count && ToranOpenParty.Enabled(run) &&
            ToranDiscoveryAutomaticRecruits.IsRelocated(code[cursor + 1]))
        {
            // The native FF form toggles membership (or Stallion's absence bit).
            // Story scenes must not remove or silently add a field recruit.
            __instance.eventComTMPindex = cursor + 2;
            return false;
        }
        int role = code[cursor];
        if (!CombatCatalog.IsNormalCombat(role)) return true; // FF,id is a lifecycle toggle, not a join.
        bool meeting = ToranOpenParty.Enabled(run) && ToranDiscoveryAutomaticRecruits.IsMeeting(__instance, role);
        bool recruited = ToranOpenParty.IsRecruited(run, role);
        if (ToranOpenParty.Enabled(run) && (ToranOpenParty.IsLost(role) ||
            (meeting ? recruited : ToranDiscoveryAutomaticRecruits.IsRelocated(role) && !recruited)))
        {
            // A story MEMADD must not grant this role before its field meeting;
            // a repeated meeting must not resurrect or grant the fighter twice.
            __instance.eventComTMPindex = meeting ? ToranDiscoveryAutomaticRecruits.EndCursor(__instance) : cursor + 1;
            return false;
        }
        int check = Array.FindIndex(RewardScenes, scene =>
            scene.SourceId == role && scene.MatchesMap(party.area_no, party.vil_no, party.map_no) &&
            scene.EventIndex == __instance.eventNo && __instance.eventWK is { } entry &&
            scene.X == entry.x && scene.Y == entry.y &&
            scene.MembershipSites.Any(site => site.Offset + 1 == cursor && site.Opcode == 0x45));
        if (check >= 0 || ToranOpenParty.Enabled(run)) __state = new Grant(run, role, check, meeting ? __instance : null);
        return true;
    }

    [HarmonyPostfix]
    internal static void Postfix(Grant? __state)
    {
        if (__state is not { } grant || !ReferenceEquals(ToranCampaign.Current, grant.Campaign)) return;
        if (GSD1.OldSrcBase.game_work?.member_flag is not { } flags || grant.Role >= flags.Count ||
            (flags[grant.Role] & 1) == 0)
        {
            if (grant.Meeting is { } failed) failed.eventComTMPindex = ToranDiscoveryAutomaticRecruits.EndCursor(failed);
            return;
        }
        if (ToranOpenParty.Enabled(grant.Campaign))
        {
            Register(grant.Campaign, grant.Role);
            if (grant.Meeting is { } driver)
            {
                if (!ToranOpenParty.IsRecruited(grant.Campaign, grant.Role))
                    driver.eventComTMPindex = ToranDiscoveryAutomaticRecruits.EndCursor(driver);
                else
                    grant.Campaign.Runtime.Trace("TORAN DISCOVERY " + ToranOpenParty.Name(grant.Campaign, grant.Role) + " joined your roster.");
            }
        }
        if (grant.Check >= 0) grant.Campaign.Credit(grant.Check);
    }

    internal static void Register(ToranCampaign run, int role)
    {
        if (ToranOpenParty.IsLost(role)) return;
        // MEMADD and PADD can both run for the same fighter. Only the first
        // successful addition to the roster sets their level, even in reserve.
        if (ToranOpenParty.Register(run, role) && run.Options.MatchRecruitLevelsToTir)
            ToranOpenParty.MatchRecruitLevel(run, role);
        ToranOpenParty.NoteRecruitRoom(run, role);
    }

    // CSLVCHK is a three-byte minimum castle-level comparison. Set the
    // threshold to zero only in build-matched conditions on actual recruit events.
    internal static void OpenCastleRequirements(string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (working.eventDat is not { } room || original.eventDat is not { } stock || room.Count != stock.Count) return;
        foreach (var site in RecruitmentSceneRegistry.Entries)
        {
            if (site.AssetName != village || site.EventTableIndex != map || (uint)site.EventIndex >= room.Count) continue;
            var source = stock[site.EventIndex];
            var current = room[site.EventIndex];
            if (source is null || current is null || source.image != site.Image || source.x != site.X || source.y != site.Y ||
                source.flag1 != site.Flags || source.eventCom is not { } code || !Same(code, site.Commands)) continue;
            if (RemoveMinimum(current.eventForm, site.Conditions, site.Key, ToranCampaign.Current?.Runtime.Profile) is { } form) current.eventForm = new(form);
            if (RemoveMinimum(current.eventPut, site.Placement) is { } put) current.eventPut = new(put);
        }
        ToranCastleRecruitRequirements.Apply(village, map, working, original);
    }

    private static bool Same(Il2CppStructArray<byte> bytes, IReadOnlyList<byte> expected)
    {
        if (bytes.Count != expected.Count) return false;
        for (int i = 0; i < bytes.Count; i++) if (bytes[i] != expected[i]) return false;
        return true;
    }

    private static byte[]? RemoveMinimum(Il2CppStructArray<byte>? actual, IReadOnlyList<byte> expected,
        string? key = null, AvatarShuffleProfile? profile = null)
    {
        if (actual is null || !Same(actual, expected)) return null;
        byte[]? result = null;
        for (int i = 0; i < expected.Count;)
        {
            int op = expected[i];
            if (op == 6) return result; // Placement arrays can have sprite parameters after END.
            int width = op switch
            {
                3 or 5 or 26 => 1,
                4 or (>= 13 and <= 18) or (>= 21 and <= 25) => 2,
                1 or 2 or (>= 7 and <= 12) or 19 or 20 => 3,
                _ => 0
            };
            if (width == 0 || i + width > expected.Count) return null;
            if (op == 20 && expected[i + 2] != 0)
            {
                result ??= actual.ToArray();
                result[i + 2] = 0;
            }
            if (profile is not null && IsIdentityPredicate(key, op, i))
            {
                byte role = ResolveIdentityRole(profile, expected[i + 1]);
                if (role != expected[i + 1])
                {
                    result ??= actual.ToArray();
                    result[i + 1] = role;
                }
            }
            i += width;
        }
        return null;
    }

    // Only the reviewed quest predicates require an actual displayed identity.
    // Native roster membership and grants remain stored under canonical roles.
    private static bool IsIdentityPredicate(string? key, int op, int offset) => key switch
    {
        "vf4:1:0" => op == 14 && offset is 3 or 5 or 7 or 9,
        "vb6:12:5" => (op == 14 && offset == 3) || (op == 19 && offset == 5),
        "vf3:1:2" => op == 14 && offset == 3,
        _ => false
    };

    internal static byte ResolveIdentityRole(AvatarShuffleProfile profile, byte identity)
    {
        foreach (var pair in profile.Assignments)
            if (pair.Value == identity) return checked((byte)pair.Key);
        return identity;
    }

    // A starter or a previously recruited fighter is absent from the original
    // map. Award their location check on approach, including after a permanent KO.
    internal static void CheckVisitedSpot()
    {
        if (ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) || (run.Mask & 7) == 7 ||
            GSD1.OldSrcBase.global_work?.village_c is not { } village ||
            village.fm_party_data is not { field_village_flag: 0 } party || village.player is not { } player) return;
        for (int i = 0; i < RewardScenes.Length; i++)
        {
            var site = RewardScenes[i];
            if (!ToranDiscoveryPlan.Has(run.Mask, i) && site.MatchesMap(party.area_no, party.vil_no, party.map_no) &&
                Math.Abs(player.map_x - site.X) <= 2 && Math.Abs(player.map_y - site.Y) <= 2 &&
                ToranOpenParty.IsRecruited(run, site.SourceId)) run.Credit(i);
        }
    }
}

[HarmonyPatch(typeof(GSD1.MapChapter), nameof(GSD1.MapChapter.Update))]
internal static class ToranDiscoveryRecruitVisit
{
    [HarmonyPostfix] private static void Postfix() => ToranDiscoveryRecruit.CheckVisitedSpot();
}
