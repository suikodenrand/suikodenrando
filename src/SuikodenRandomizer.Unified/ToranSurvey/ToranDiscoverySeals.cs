extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Core.Discovery;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal LiberationSealPlan Seals { get; }
    private int _sealProgress;
    internal int SealMask => SealMaskFor(GSD1.OldSrcBase.game_work);

    // During a native load the destination may differ from the previous global game.
    private int SealMaskFor(GSD1.GAME_WORK? game)
    {
        if (Liberation is not null) return 0;
        int mask = _sealProgress & LiberationSealPlan.AllSeals;
        var bank = game?.tmpEventFlagS;
        // Native collection bits are already tied to the snapshot. This also
        // credits a returning player whose assigned chest was opened before v4.
        if (!Seals.Guarded && bank != null)
            foreach (var (index, flag, stars) in Seals.Chests)
                if (index < bank.Count && (bank[index] & flag) != 0) mask |= 1 << (stars - 1);
        return mask;
    }

    internal int SealCount => LiberationSealPlan.Count(SealMask);
    internal bool FinaleOpened => Liberation?.Has("march") ?? ((_sealProgress & LiberationSealPlan.Opened) != 0);
    internal void OpenFinale()
    {
        if (SealMask == LiberationSealPlan.AllSeals)
            _sealProgress = LiberationSealPlan.AllSeals | LiberationSealPlan.Opened;
    }

    partial void ChallengeKeeper(int stars, GSD1.Event_c driver);

    internal void MeetSealKeeper(int id, GSD1.Event_c? driver = null)
    {
        var (stars, favor) = Seals.Contact(id);
        if (stars == 0) return;
        if (LiberationSealPlan.Has(SealMask, stars)) { Notify(ToranDialogueText.Read("seal.return")); return; }
        if (favor == 1)
        {
            var target = Seals.CourierChest;
            var flags = GSD1.OldSrcBase.game_work?.tmpEventFlagS;
            if (flags == null || target.FlagIndex >= flags.Count || (flags[target.FlagIndex] & target.FlagMask) == 0)
            {
                Notify(ToranDialogueText.Read("seal.courier").Replace("{location}", target.AreaName));
                return;
            }
        }
        if (favor == 2 && !BossDefeated)
        {
            Notify(ToranDialogueText.Read("seal.guardian"));
            return;
        }
        if (Seals.Guarded)
        {
            if (driver != null) ChallengeKeeper(stars, driver);
            return;
        }
        _sealProgress |= 1 << (stars - 1);
        Notify(ToranDialogueText.Seal(stars, "keeper"));
        if (GSD1.OldSrcBase.game_work is { } game) SyncSoulEater(game, announce: true);
    }
}

internal static partial class ToranDiscoveryPassages
{
    // The interpreter consumes DUMMY without yielding. If COMMANDEND has to wait
    // for an existing window, it retries at offset one, past the keeper grant.
    internal const byte NoOperation = 0x54, CommandEnd = 0xfd, SealMarker = 0x73, LocalMarker = 0x72;

    private static byte[] ScriptFor(byte marker, int id) => new byte[] { NoOperation, CommandEnd, marker, (byte)id, CommandEnd };

    internal static bool MatchesResident(ToranWorldSites.Keeper k, byte marker, GSD1.Event_c driver) =>
        GSD1.OldSrcBase.global_work?.village_c is { fm_party_data: { field_village_flag: 0 } party } village &&
        driver.eventWK is { flag1: 3 } actor && k.Map == party.map_no && k.Village == village.vil?.name &&
        driver.eventNo == k.Event && actor.image == k.Image && actor.x == k.X && actor.y == k.Y &&
        ToranDiscoveryChest.BytesMatch(actor.eventCom, ScriptFor(marker, k.Id));

    internal static void PlaceResidents(ToranCampaign run, string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (working.Pointer == original.Pointer || working.eventDat is not { } room || original.eventDat is not { } stock ||
            room.Count != stock.Count || working.mapEventMax != room.Count) return;
        foreach (var k in run.KeeperSites)
            if (Place(k, SealMarker)) return;
        foreach (var local in run.LocalSites)
            if (Place(local.Actor, LocalMarker)) return;

        bool Place(ToranWorldSites.Keeper k, byte marker)
        {
            if (k.Village != village || k.Map != map || k.Event != room.Count) return false;
            // Keep the original residents and all later dialogue branches.
            // The new actor has no chapter, party or quest prerequisites.
            room.Add(new GSD1.EVENT_WK
            {
                flag1 = 3,
                image = k.Image,
                x = checked((ushort)k.X),
                y = checked((ushort)k.Y),
                eventPut = new(new byte[] { 6, 255, k.Facing, 6 }),
                eventForm = new(new byte[] { 5, 6 }),
                eventCom = new(ScriptFor(marker, k.Id))
            });
            working.mapEventMax = room.Count;
            return true;
        }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoverySealTalk
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance)
    {
        if (__instance.eventComTMPindex != 0 || __instance.eventComTMP is not { Count: 5 } script ||
            script[0] != ToranDiscoveryPassages.NoOperation || script[1] != ToranDiscoveryPassages.CommandEnd ||
            script[4] != ToranDiscoveryPassages.CommandEnd || ToranCampaign.Current is not { } run ||
            !run.Runtime.IsActive || !ToranOpenParty.Enabled(run)) return;

        byte marker = script[2], id = script[3];
        if (marker == ToranDiscoveryPassages.LocalMarker && id < run.LocalSites.Length)
        {
            var local = run.LocalSites[id];
            if (local.Actor.Id != id || !ToranDiscoveryPassages.MatchesResident(local.Actor, marker, __instance)) return;
            run.Notify(SealJourney.Conversation(local.Item, run.Seals.TravelKeys[local.Item], run.HasTravelKey(local.Item)));
        }
        else if (marker == ToranDiscoveryPassages.SealMarker)
        {
            foreach (var keeper in run.KeeperSites)
                if (keeper.Id == id && ToranDiscoveryPassages.MatchesResident(keeper, marker, __instance))
                {
                    run.MeetSealKeeper(id, __instance);
                    return;
                }
        }
    }
}
