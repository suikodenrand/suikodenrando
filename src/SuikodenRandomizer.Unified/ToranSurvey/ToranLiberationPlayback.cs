extern alias GSD1;

using System;
using System.Linq;
using HarmonyLib;
using StarsOfDestiny.Liberation;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationSites;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationScenes;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal ToranLiberationPlayback? StoryScene { get; set; }
}

// Keep the original VIL, its text tables and all other events intact. Only
// the active interpreter's temporary command list plays the shortened scene.
internal sealed record ToranLiberationPlayback(Session Story, Site Site, Cut Script, IntPtr Driver, IntPtr Command)
{
    internal static bool Start(ToranCampaign run, GSD1.Event_c driver, Site site)
    {
        run.StoryScene = null;
        if (run.Liberation is not { } story || Original(site) == null || !story.IsAvailable(site.Id)) return false;
        try
        {
            var village = GSD1.OldSrcBase.global_work?.village_c?.vil;
            if (village?.name != site.Asset || village.eventData is not { } rooms) return false;
            byte[]? Read(int map, int row) =>
                map < rooms.Count && rooms[map]?.eventDat is { } list && row < list.Count
                ? list[row]?.eventCom?.ToArray() : null;
            if (Build(site, story, Read) is { } cut)
            {
                var script = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(cut.Commands);
                run.StoryScene = new(story, site, cut, driver.Pointer, script.Pointer);
                driver.eventComTMP = script;
                run.Runtime.Trace($"LIBERATION native scene {site.Asset}/{site.Room} {site.Id}");
                return true;
            }
            run.Runtime.Trace($"LIBERATION unknown event revision at {site.Id}. Using local interaction.");
        }
        catch (Exception error)
        {
            run.StoryScene = null;
            run.Runtime.Trace($"LIBERATION scene unavailable at {site.Id}. {error.Message}");
        }
        // Different game revisions must still have a way through the campaign.
        return false;
    }

    internal static ToranLiberationPlayback? Current(GSD1.Event_c driver)
    {
        if (ToranCampaign.Current is not { StoryScene: { } scene } run ||
            !ReferenceEquals(run.Liberation, scene.Story) || scene.Driver != driver.Pointer ||
            driver.eventComTMP?.Pointer != scene.Command || ToranLiberationField.Match(driver) != scene.Site)
            return null;
        return scene;
    }

    internal static void Finish(ToranCampaign run, GSD1.Event_c driver)
    {
        if (Current(driver) is not { } scene || !scene.Script.IsCommit(driver.eventComTMPindex)) return;
        run.StoryScene = null;
        if (scene.Story.Pending || scene.Story.Won || !scene.Story.IsAvailable(scene.Site.Id)) return;
        if (scene.Site.Type == Kind.Battle)
        {
            // Begin the encounter after the last line or choice. Reading at
            // one's own pace must never start the combat watchdog.
            if (LiberationEncounters.Start(run, scene.Site.Id, driver)) driver.eventComTMPindex = 0;
            else run.Notify("The fight could not start here. Leave the room and try again.");
            return;
        }
        if (scene.Site.Type == Kind.Painting)
        {
            ToranLiberationField.TouchPainting(run, scene.Story, scene.Site, true);
            return;
        }
        var extra = LiberationConversations.FinishScene(scene.Story, scene.Site.Id, scene.Script.IncludesKasim);
        if (extra.Length != 0) run.Notify(extra);
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventCommandFunction))]
internal static class ToranDiscoveryLiberationSceneEnd
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, GSD1.EVENT_COMMAND __0, bool __runOriginal)
    {
        if (!__runOriginal || (byte)__0 != ToranDiscoveryPassages.NoOperation ||
            ToranCampaign.Current is not { StoryScene: not null } run) return;
        try { ToranLiberationPlayback.Finish(run, __instance); }
        catch (Exception error) { run.Runtime.Fail("Liberation scene completion failed. " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMsg2))]
internal static class ToranDiscoveryLiberationLine
{
    internal sealed record Reading(ToranLiberationPlayback Scene, Edit Line);
    [ThreadStatic] internal static Reading? Active;

    [HarmonyPrefix]
    private static void Prefix(GSD1.Event_c __instance, out Reading? __state)
    {
        __state = Active;
        Active = null;
        if (ToranLiberationPlayback.Current(__instance) is not { } scene) return;
        int operand = __instance.eventComTMPindex;
        foreach (var edit in scene.Script.Edits)
            if (edit.Operand == operand) { Active = new(scene, edit); break; }
    }

    [HarmonyFinalizer]
    private static void Finalizer(Reading? __state) => Active = __state;
}

[HarmonyPatch(typeof(global::TextMasterData), nameof(global::TextMasterData.GetSystemText), new[] { typeof(string), typeof(int) })]
internal static class ToranDiscoveryLiberationText
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Postfix(string __0, int __1, ref string __result)
    {
        if (__0 == "message" && ToranDiscoveryLiberationLine.Active is { } reading &&
            reading.Line.TextId == __1 && ReferenceEquals(ToranCampaign.Current?.StoryScene, reading.Scene))
            __result = reading.Line.Value;
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.AddBackLog))]
internal static class ToranDiscoveryLiberationBacklog
{
    // The backlog can only store the old ID, which would display the full
    // original speech. Keep unchanged dialogue and omit only edited lines.
    [HarmonyPrefix]
    private static bool Prefix(GSD1.Event_c __instance) =>
        ToranLiberationPlayback.Current(__instance) is not { } scene ||
            !scene.Script.Edits.Any(e => e.TextId == __instance.backLogMessageId);
}
