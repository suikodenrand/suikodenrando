extern alias GSD1;

using System;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal ToranFountainContact.Speech? FountainMessage { get; set; }
}

// va1:0:27 opens the ordinary message window, displays mapMSGP[0], waits
// for Decide, then closes. Only replace the localized string inside EVENTMSG.
internal static class ToranFountainContact
{
    internal const int MessageId = 1002000057;
    private static readonly byte[] StockCommands = { 11, 0, 4, 0, 0, 2, 12, 253, 253, 253, 253, 253 };
    private const int FirstOperand = 3, Stride = 8;
    internal sealed record Speech(string[] Sections, byte[] Commands);
    internal sealed record Lookup(ToranCampaign Run, GSD1.Event_c Driver, int Section);
    [ThreadStatic] internal static Lookup? Reading;

    internal static bool IsContact(GSD1.Event_c actor) =>
        actor.eventNo == 27 && actor.eventWK is { flag1: 3, image: 132, x: 101, y: 61 } row &&
        GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0, area_no: 0, vil_no: 0, map_no: 0 } &&
        GSD1.OldSrcBase.global_work?.village_c?.vil?.name == "va1" &&
        ToranDiscoveryChest.BytesMatch(row.eventCom, StockCommands) &&
        (ToranDiscoveryChest.BytesMatch(actor.eventComTMP, StockCommands) ||
            ToranCampaign.Current?.FountainMessage is { } talk && ToranDiscoveryChest.BytesMatch(actor.eventComTMP, talk.Commands));

    internal static Lookup? AtMessage(ToranCampaign run, GSD1.Event_c driver)
    {
        int offset = driver.eventComTMPindex - FirstOperand;
        if (offset < 0 || offset % Stride != 0 || !IsContact(driver)) return null;
        int section = offset / Stride;
        if (section != 0 && (run.FountainMessage is not { } talk || section >= talk.Sections.Length ||
            driver.eventComTMP.Count != talk.Commands.Length)) return null;
        return new(run, driver, section);
    }

    internal static void Replace(string category, int id, ref string text)
    {
        if (Reading is not { } reading || category != "message" || id != MessageId || string.IsNullOrWhiteSpace(text) ||
            !ReferenceEquals(reading.Run, ToranCampaign.Current)) return;
        var run = reading.Run;
        if (run.FountainMessage == null)
        {
            // Answer can open the palace. Resolve it once for the whole
            // conversation, even when the game looks up a line repeatedly.
            var sections = ToranDialogueText.Sections(Answer(run));
            var commands = ToranDialogueText.Chain(StockCommands, Stride - 1, sections.Length);
            run.FountainMessage = new(sections, commands);
            if (sections.Length > 1) reading.Driver.eventComTMP = new(commands);
        }
        text = run.FountainMessage.Sections[reading.Section];
    }

    private static string Answer(ToranCampaign run)
    {
        if (run.Liberation is { } liberation)
        {
            if (liberation.Won) return "The empire has fallen. Toran is free!";
            if (liberation.Has("march")) return "Ain Gide guards the way to Barbarossa. Press on!";
            if (liberation.IsAvailable("march") &&
                liberation.Complete("march", StarsOfDestiny.Liberation.Outcome.Success).Changed)
                return "The fleet is through! Joshua and Leknaat have broken Windy's spell. The way to the palace is clear!";
            if (!liberation.Has("rockland")) return "Two men are tied up by the north wall in Rockland. Someone ought to do something.";
            if (!liberation.Has("earring")) return "Odessa is in the hideout behind the clock at the Lenankamp inn.";
            return "When Sonya yields and the Dragon Knights fly with us, meet me here.";
        }
        if (run.FinaleOpened) return ToranDialogueText.Fountain("fountain.return", run.SealCount);
        if (run.SealCount < 7) return ToranDialogueText.Fountain("fountain.progress", run.SealCount);
        run.OpenFinale();
        return ToranDialogueText.Fountain("fountain.open", run.SealCount);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMsg))]
internal static class ToranDiscoveryFountainMessage
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, out ToranFountainContact.Lookup? __state)
    {
        __state = ToranFountainContact.Reading;
        ToranFountainContact.Reading = null;
        if (ToranCampaign.Current is { } run && ToranOpenParty.Enabled(run))
            ToranFountainContact.Reading = ToranFountainContact.AtMessage(run, __instance);
    }
    [HarmonyFinalizer] internal static void Finalizer(ToranFountainContact.Lookup? __state) => ToranFountainContact.Reading = __state;
}

[HarmonyPatch(typeof(global::TextMasterData), nameof(global::TextMasterData.GetSystemText), new[] { typeof(string), typeof(int) })]
internal static class ToranDiscoveryFountainText
{
    [HarmonyPostfix]
    internal static void Postfix(string __0, int __1, ref string __result)
    {
        ToranFountainContact.Replace(__0, __1, ref __result);
        ToranDiscoveryFlightMessage.Replace(__0, __1, ref __result);
        ToranRecruitInvitation.Replace(__0, __1, ref __result);
    }
}

// AddBackLog serializes the story ID, not the text on screen. The backlog
// resolves that ID again later, after our scoped replacement has ended. Omit
// these synthetic entries rather than replaying the unrelated original scene.
// Page advances and the final confirmation can happen after SetEventMsg returns.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.AddBackLog))]
internal static class ToranDiscoveryDialogueHistory
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance)
    {
        if (ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run)) return true;
        uint id = __instance.backLogMessageId;
        if (id == ToranFountainContact.MessageId && ToranFountainContact.IsContact(__instance)) return false;
        if (ToranDiscoveryFlightMessage.IsBorrowed(__instance)) return false;
        return !ToranDiscoveryAutomaticRecruits.TryMeeting(__instance, out var site) || id != site.MessageId;
    }
}
