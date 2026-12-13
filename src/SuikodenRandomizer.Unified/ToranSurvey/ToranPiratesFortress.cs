extern alias GSD1;

using System;
using System.Linq;
using System.Security.Cryptography;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranPiratesFortress
{
    private const int ChallengeEvent = 3;
    private static readonly byte[] Stand = [6, 255, 0, 6];
    private static readonly byte[] Talk = [5, 6];
    private static readonly byte[] Never = [7, 0, 0, 6];
    private static readonly byte[] Approach =
        [11, ToranWorldSites.FortressChallengeX, ToranWorldSites.FortressChallengeX,
        12, ToranWorldSites.FortressChallengeY, ToranWorldSites.FortressChallengeY, 4, 0, 6];
    private static readonly byte[] Challenge = [0x54, 0xfd, 0x74, 0xfd];
    private static readonly byte[] End = [0xfd];
    private static readonly string[] CommandHashes =
    {
        "DBD7F20664A306645F69ACC394CC8C9FAF14294CE4FE40410BA73F8ACF6C8D31",
        "D8206EEA0EA3229BB5E14C6BA269041D9385FBBB63B3FF5A74CE274CAF9C4356",
        "3807A8B0549BA44FF4D566F751B2FC0ECA03D68057A8F016627614F32363612A",
        "63E5C59E7B28E87F8BFAE398BAFF6327957950A54840DA20892AFAFA710FAFC3",
        "7F403C71F5B2017FAACEE34C066E034D7DD4092D15AB88FC1C697C38305D180C",
        "66CD927E6FC0D219CBB733FE5FB4E2A0261BE12C578448E78F46E1DD1C317282",
        "F5326518559A85479EE303BA15ADFD25D9CC630FD8C7185B25F14570FD5F98A7",
        "6AD6630CDE9259403107648B6A7BAD0CD26FEB29A70D64D7E91E1A5FB7FCA896",
        "5FA8A8942D64A70F249F450B9C123DDB930BFE81022B6BCF50A12C6282FA3EDF",
        "DDA2F71639F1BEFA42D60A39613B20F45D2D976543792AE4A6302C8ED8DBC946"
    };

    internal static bool Enabled(ToranCampaign run) =>
        run.Seals.Guarded && run.Liberation is null && ToranOpenParty.Enabled(run);

    internal static void Prepare(ToranCampaign run, string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (village != "vb8" || map != 1 || !Enabled(run) ||
            original.eventDat is not { Count: 10 } stock || working.eventDat is not { Count: 10 } room ||
            original.Pointer == working.Pointer || working.mapEventMax != room.Count) return;
        for (int i = 0; i < CommandHashes.Length; i++)
            if (stock[i]?.eventCom is not { } command || room[i] is null || room[i].Pointer == stock[i].Pointer ||
                Convert.ToHexString(SHA256.HashData(command.ToArray())) != CommandHashes[i]) return;
        foreach (var site in ToranWorldSites.FortressRecruits)
            if (stock[site.Event] is not { } actor || actor.image != site.Role || actor.x != site.X || actor.y != site.Y) return;

        // Row zero is the native exit to the outside landing. Rows 2–7
        // supplied Anji's linked dialogue and timed story-battle branches.
        for (int i = 2; i <= 7; i++)
        {
            var row = room[i];
            row.flag1 = row.image = 0;
            row.eventPut = new(Array.Empty<byte>());
            row.eventForm = new(Never);
            row.eventCom = new(End);
        }
        foreach (var site in ToranWorldSites.FortressRecruits)
        {
            var row = room[site.Event];
            bool available = ToranDiscoveryAutomaticRecruits.Available(run, site);
            row.flag1 = 3;
            row.eventPut = new(available ? Stand : Never);
            row.eventForm = new(available ? Talk : Never);
            row.eventCom = new(available
                ? ToranDiscoveryAutomaticRecruits.Invitation(site.Role, ToranDiscoveryAutomaticRecruits.Sections(run, site).Length)
                : End);
        }
        if (run.FortressDefeated) return;
        room[ChallengeEvent].eventForm = new(Approach);
        room[ChallengeEvent].eventCom = new(Challenge);
    }

    internal static bool IsChallenge(ToranCampaign run, GSD1.Event_c driver) =>
        Enabled(run) &&
        driver.eventWK is { flag1: 0, image: 0, x: 0, y: 0 } row &&
        GSD1.OldSrcBase.global_work?.village_c is { vil.name: "vb8", fm_party_data: { field_village_flag: 0, map_no: 1 } } &&
        ToranDiscoveryChest.BytesMatch(row.eventForm, Approach) && ToranDiscoveryChest.BytesMatch(row.eventCom, Challenge);

    internal static bool TryRequest(ToranCampaign run, GSD1.Event_c driver) =>
        driver.eventNo == ChallengeEvent && driver.eventComTMPindex == 0 &&
        IsChallenge(run, driver) && ToranDiscoveryChest.BytesMatch(driver.eventComTMP, Challenge);
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranPiratesFortressGate
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, int __1, ref byte __result)
    {
        if (__1 == 0 && __result != 0 && ToranCampaign.Current is { FortressDefeated: true } run &&
            ToranPiratesFortress.IsChallenge(run, __instance)) __result = 0;
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranPiratesFortressBattle
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is { } run && ToranPiratesFortress.TryRequest(run, __instance))
            run.ChallengeFortress(__instance);
    }
}
