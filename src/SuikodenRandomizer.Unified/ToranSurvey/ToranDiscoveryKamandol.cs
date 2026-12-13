extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Linq;
using System.Security.Cryptography;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryKamandol
{
    private const int Gen = 20, Kamandol = 67, Engine = 176;
    private static bool InTeien(GSD1.PARTY_DATA? party) => party is not null
        && (party.area_no, party.vil_no) is (3, 1) or (9, 5);

    private sealed record Meeting(Il2CppStructArray<byte> Offer, Il2CppStructArray<byte> FullLegacyParty,
        Il2CppStructArray<byte> Repeat, Il2CppStructArray<byte>? BeforeGen = null, Il2CppStructArray<byte>? OwnsEngine = null,
        Il2CppStructArray<byte>? FullLegacyOwnsEngine = null)
    {
        internal bool Owns(Il2CppStructArray<byte>? script) =>
            Same(script, Offer) || Same(script, FullLegacyParty) || Same(script, Repeat) || Same(script, BeforeGen) ||
            Same(script, OwnsEngine) || Same(script, FullLegacyOwnsEngine);
    }

    private static Meeting? _gen, _kamandol;

    private static bool Same(Il2CppStructArray<byte>? script, Il2CppStructArray<byte>? expected)
    {
        if (script == null || expected == null || script.Count != expected.Count) return false;
        if (script.Pointer == expected.Pointer) return true;
        for (int i = 0; i < script.Count; i++) if (script[i] != expected[i]) return false;
        return true;
    }

    internal static void Prepare(ToranCampaign run, string village, int map, GSD1.EVENT_VL room, GSD1.EVENT_VL original)
    {
        if (village != "vd2" || map is not (1 or 2)) return;
        bool gen = map == 1;
        int count = gen ? 6 : 3;
        if (original.eventDat?.Count != count || room.eventDat?.Count != count) return;
        var npc = original.eventDat[0];
        if (npc is not { flag1: 3, x: 23 } || npc.image != (gen ? Gen : Kamandol) || npc.y != (gen ? 14 : 18)) return;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int i = 0; i < (gen ? 4 : 1); i++)
        {
            var actor = original.eventDat[i];
            if (actor?.image != npc.image || (i > 0 && actor.flag1 != 1) ||
                (i == 0 && actor.eventPut == null) || actor.eventForm == null || actor.eventCom == null) return;
            if (actor.eventPut is { } placement) hash.AppendData(placement.ToArray());
            hash.AppendData(actor.eventForm.ToArray());
            hash.AppendData(actor.eventCom.ToArray());
        }
        if (Convert.ToHexString(hash.GetHashAndReset()) != (gen
            ? "33B492F5DB69B1FCA54AF2AFE0C20E00897BAA3ABC11254026B83D69D063434B"
            : "658451BEFCBF84C7C689379FBA79D57DE8E6FF8552842D5EF5079BFB5D31A862")) return;

        var meeting = gen
            ? _gen ??= GenMeeting(original.eventDat[2].eventCom.ToArray(), original.eventDat[1].eventCom.ToArray())
            : _kamandol ??= WorkshopMeeting(npc.eventCom.ToArray());
        var working = room.eventDat[0];
        working.eventPut = new(npc.eventPut.ToArray()[(gen ? 3 : 6)..]);
        working.eventForm = new(new byte[] { 5, 6 }); // Native EVENTTAP.
        working.eventCom = Select(run, map, meeting);
        if (gen)
            for (int i = 1; i <= 3; i++) room.eventDat[i].eventForm = new(new byte[] { 7, 0, 0, 6 });
    }

    // Use complete stock instructions from Gen's native offer. Only the actor
    // on the workbench (0) and the player (0x80) open windows. The original
    // second answer branches to SIGN_B, then PADD 0 resolves to Gen in this room.
    private static Meeting GenMeeting(byte[] scene, byte[] repeat)
    {
        byte[] offer = [.. scene[29..73], .. scene[90..93], .. scene[96..108], .. scene[120..132]];
        byte[] receipt = scene[214..];
        return new(new([.. offer, .. scene[157..159], .. receipt]), new([.. offer, .. scene[138..154], .. receipt]), new(repeat));
    }

    // The original JUNBAN, 5, Tir, Viktor, Flik, Gremio, Gen consumes only
    // min(5, party size) operands. Its remaining role IDs execute as opcodes,
    // and later windows use those missing followers. Keep Kamandol's own
    // lines, the native local PADD, the join receipt and the engine award.
    private static Meeting WorkshopMeeting(byte[] scene)
    {
        byte[] offer = [.. scene[21..33], .. scene[59..71], .. scene[143..155]];
        byte[] receipt = scene[285..304];
        byte[] join = [.. offer, .. scene[239..241], .. receipt];
        byte[] full = [.. offer, .. scene[220..236], .. receipt];
        byte[] hint = [11, 0, 18, 0, Kamandol, 28, 0, 0, 8, 2, 12, 253];
        return new(new([.. join, .. scene[313..]]), new([.. full, .. scene[313..]]), new([.. scene[143..155], 253]),
            new(hint), new([.. join, 253]), new([.. full, 253]));
    }

    private static bool Earned(ToranCampaign run, int role) => ToranOpenParty.IsRecruited(run, role) ||
        ToranOpenParty.IsLost(role) || (GSD1.OldSrcBase.game_work?.member_flag is { } flags && role < flags.Count && (flags[role] & 1) != 0);

    private static Il2CppStructArray<byte> Select(ToranCampaign run, int map, Meeting meeting)
    {
        if (Earned(run, map == 1 ? Gen : Kamandol)) return meeting.Repeat;
        var game = GSD1.OldSrcBase.game_work;
        bool full = !ToranOpenParty.Enabled(run) && game?.party_data?.player_kazu >= 6;
        var offer = full ? meeting.FullLegacyParty : meeting.Offer;
        if (map == 1) return offer;
        if (!Earned(run, Gen)) return meeting.BeforeGen!;
        var withoutEngine = full ? meeting.FullLegacyOwnsEngine! : meeting.OwnsEngine!;
        if (game?.tmpEventFlagS is { Count: > 192 } flags && (flags[192] & 32) != 0) return withoutEngine;
        if (game?.party_data is { party_item: { } items } party)
            for (int i = 0; i < Math.Min((int)party.party_item_kazu, items.Count); i++)
                if (items[i] == Engine) return withoutEngine;
        return offer;
    }

    internal static void OnTalk(ToranCampaign run, GSD1.Event_c driver)
    {
        if (driver.eventComTMPindex != 0 || driver.eventNo != 0 ||
            GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0, map_no: 1 or 2 } party || !InTeien(party) ||
            GSD1.OldSrcBase.global_work?.village_c?.vil?.name != "vd2") return;
        var meeting = party.map_no == 1 ? _gen : _kamandol;
        if (driver.eventWK is { flag1: 3, x: 23 } row && row.image == (party.map_no == 1 ? Gen : Kamandol) &&
            row.y == (party.map_no == 1 ? 14 : 18) && meeting != null && meeting.Owns(row.eventCom) && meeting.Owns(driver.eventComTMP))
            driver.eventComTMP = Select(run, party.map_no, meeting);
    }

    internal static bool IsHint(GSD1.Event_c driver) => driver.eventNo == 0 && driver.eventComTMPindex == 6 &&
        driver.eventWK is { flag1: 3, image: Kamandol, x: 23, y: 18 } &&
        GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0, map_no: 2 } party && InTeien(party) &&
        GSD1.OldSrcBase.global_work?.village_c?.vil?.name == "vd2" &&
        _kamandol?.BeforeGen is { } hint && driver.eventComTMP?.Pointer == hint.Pointer;
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryTeienTalk
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance)
    {
        if (__instance.eventComTMPindex == 0 && __instance.eventNo == 0 && ToranCampaign.Current is { } run)
            ToranDiscoveryKamandol.OnTalk(run, __instance);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMsg2))]
internal static class ToranDiscoveryTeienHint
{
    [ThreadStatic] internal static bool Reading;
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, out bool __state)
    {
        __state = Reading;
        Reading = ToranCampaign.Current != null && ToranDiscoveryKamandol.IsHint(__instance);
    }
    [HarmonyFinalizer] internal static void Finalizer(bool __state) => Reading = __state;
}

[HarmonyPatch(typeof(global::TextMasterData), nameof(global::TextMasterData.GetSystemText), new[] { typeof(string), typeof(int) })]
internal static class ToranDiscoveryTeienHintText
{
    [HarmonyPostfix]
    internal static void Postfix(string __0, int __1, ref string __result)
    {
        if (ToranDiscoveryTeienHint.Reading && __0 == "message" && __1 == 1078000045 && !string.IsNullOrWhiteSpace(__result))
            __result += "\u2228Speak to the shipwright next door first.";
    }
}
