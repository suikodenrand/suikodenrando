extern alias GSD1;

using System;
using System.Linq;
using StarsOfDestiny.Liberation;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationSites;

namespace SuikodenRandomizer.AvatarPlugin;

// The room interpreter owns Decide, actor facing, collision, chest priority and
// map transitions. These events never poll the keyboard or borrow a rejected
// transfer from another event. Only the temporary room copy gets new records.
internal static class ToranLiberationField
{
    private const byte Marker = 0x6c;
    private static readonly ILookup<(string, int), Site> Rooms = All.ToLookup(s => (s.Asset, s.Room));
    private static readonly LiberationGallery Gallery = new();
    internal static string? Prompt { get; private set; }
    internal static bool OwnsInput => ToranCampaign.Current is { Liberation: not null, AwaitingStart: false } run
        && run.Runtime.IsActive && !LiberationChests.Ready(run);

    internal static void Update()
    {
        Prompt = null;
        if (ToranCampaign.Current is not { Liberation: { } story } run) return;
        try
        {
            LiberationEncounters.Update(run);
            Observe(run, story);
        }
        catch (Exception error) { run.Runtime.Fail("Liberation field interaction failed. " + error.Message); }
    }

    private static void Observe(ToranCampaign run, Session story)
    {
        if (!run.Runtime.IsActive || run.AwaitingStart) return;
        if (!LiberationChests.Ready(run)) return;
        if (story.Pending || story.Won || run.Dialogue.Count > 0 || ToranNativeDialogue.OwnsInput ||
            !ToranDialogueInput.Ready(run) || GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party ||
            GSD1.OldSrcBase.global_work?.village_c is not { player: { } player, vil: { } asset } ||
            GSD1.WindowManager.Instance?.menuWindow?.IsOpen == true ||
            GSD1.WindowManager.Instance?.hdMessageWindow?.IsOpen == true) return;
        foreach (var site in Rooms[(asset.name, party.map_no)])
        {
            if (site.Actor || !site.Contains(player.map_x, player.map_y) || !site.Active(story)) continue;
            if (ToranPannu.Entry(story, site)) { Prompt = "Battle at Pannu Yakuta"; return; }
            Prompt = site.Type == Kind.Travel ? Route(site, story)?.Label : site.Label;
            return;
        }
    }

    private static ToranLiberationRoutes.Route? Route(Site site, Session story) =>
        ToranLiberationRoutes.From(site.Asset, site.Room, story).FirstOrDefault(r => r.Id == site.Id);

    internal static void Prepare(ToranCampaign run, string asset, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        run.StoryScene = null;
        Gallery.Reset();
        if (run.Liberation is null || working.eventDat is not { } events || original.eventDat is not { } stock ||
            working.Pointer == original.Pointer || events.Count < stock.Count || events.Count != working.mapEventMax) return;
        var sites = Rooms[(asset, map)];
        if (!sites.Any() && (asset, map) != ("va2", 3)) return;
        // Do not let the original chapter's automatic movement or choice script
        // take precedence over the new interaction. Keep normal exits and loot.
        void Silence(params int[] indices)
        {
            foreach (int i in indices)
            {
                if (events[i] is not { } e || e.Pointer == stock[i]?.Pointer || e.flag1 == 32) continue;
                e.eventForm = new(new byte[] { 7, 0, 0, 6 });
                if (e.eventPut is { Count: > 0 }) e.eventPut = new(new byte[] { 7, 0, 0, 6 });
                e.eventCom = new(new byte[] { 253 });
            }
        }
        switch (asset, map, stock.Count)
        {
            case ("va2", 0, 46): Silence(23, 24, 28, 29, 30, 31, 32, 33); break;
            case ("va2", 3, 28): Silence(9, 11, 12, 13, 14, 25, 26); break;
            case ("va3", 1, 42):
                // Keep the ordinary stair exit (2) and the entrance-facing
                // command (41). Retire the ambush, fixed cast and auto-walks.
                Silence(0, 1);
                Silence(Enumerable.Range(3, 38).ToArray());
                break;
            case ("va3", 2, 30): Silence(1, 2, 4, 5, 6, 7, 8, 9); break;
            case ("vz3", 2, 6): Silence(1); break;
            case ("va5", 1, 16): Silence(0, 2, 3, 4, 5); break;
            case ("ve2", 22, 11): Silence(0, 4); break;
            case ("ve2", 23, 3): Silence(0, 1); break;
            case ("vg3", 1, 9): Silence(3); break;
            case ("vd1", 1, 6): Silence(1, 2, 3, 4); break;
            case ("vb3", 2, 16): Silence(4, 5, 6, 14, 15); break;
            case ("vb7d", 1, 13): Silence(4, 5, 6, 7, 8, 9, 10); break;
        }
        foreach (Site site in sites)
        {
            if (site.Size != stock.Count) throw new InvalidOperationException($"Unknown Liberation room {asset}/{map}.");
            int index = Array.IndexOf(All, site);
            var code = new byte[] { ToranDiscoveryPassages.NoOperation, 253, Marker, checked((byte)index), 253 };
            GSD1.EVENT_WK entry;
            if (site.Actor)
            {
                if ((site.Type == Kind.Battle || site.Id is "rockland" or "earring" or "abduction") && run.Liberation.Has(site.Id)) continue;
                entry = events[site.Index];
                var source = stock[site.Index];
                if (entry == null || source == null || source.Pointer == entry.Pointer || source.image != site.Image ||
                    source.flag1 is not (3 or 7) || source.eventPut is not { Count: > 0 })
                    throw new InvalidOperationException($"Unknown Liberation actor {asset}/{map}/{site.Index}.");
                entry.flag1 = 3;
                entry.x = (ushort)site.Left;
                entry.y = (ushort)site.Top;
                entry.eventPut = new(new byte[] { 6, 255, 0, 6 });
            }
            else if (site.Type == Kind.Painting)
            {
                // Keep the four original picture events at their own indices.
                int row = 4 - site.Picture;
                entry = events[row];
                if (entry == null || entry.Pointer == stock[row]?.Pointer || entry.flag1 != 0)
                    throw new InvalidOperationException("Unknown gallery event.");
            }
            else
            {
                entry = new GSD1.EVENT_WK { flag1 = 0, eventPut = new(Array.Empty<byte>()) };
            }
            entry.eventForm = new(site.Condition());
            entry.eventCom = new(code);
            if (!site.Actor && site.Type != Kind.Painting)
            {
                events.Add(entry);
                working.mapEventMax = events.Count;
            }
        }
    }

    internal static Site? Match(GSD1.Event_c driver)
    {
        if (driver.eventWK is not { eventCom: { Count: 5 } cmd } row ||
            cmd[0] != ToranDiscoveryPassages.NoOperation || cmd[1] != 253 || cmd[2] != Marker ||
            cmd[3] >= All.Length || cmd[4] != 253) return null;
        Site site = All[cmd[3]];
        if (GSD1.OldSrcBase.global_work?.village_c is not { fm_party_data: { field_village_flag: 0 } party, vil: { } asset } ||
            asset.name != site.Asset || party.map_no != site.Room) return null;
        if (site.Actor ? row.flag1 != 3 || row.x != site.Left || row.y != site.Top || row.image != site.Image
            : row.flag1 != 0) return null;
        return site;
    }

    internal static bool Filter(ToranCampaign run, GSD1.Event_c driver, int mode, ref byte result)
    {
        if (Match(driver) is not { } site || run.Liberation is not { } story) return false;
        if (mode == 0 && (story.Pending || story.Won || !LiberationChests.Ready(run) ||
            run.Dialogue.Count != 0 || !site.Active(story))) result = 0;
        return true;
    }

    internal static bool Dispatch(ToranCampaign run, GSD1.Event_c driver)
    {
        if (run.Liberation is not { } story || driver.eventComTMPindex != 0 || driver.eventComTMP is not { Count: 5 } cmd ||
            cmd[2] != Marker || Match(driver) is not { } site || cmd[3] != Array.IndexOf(All, site) ||
            cmd[0] != ToranDiscoveryPassages.NoOperation || cmd[1] != 253 || cmd[4] != 253) return false;
        if (story.Pending || story.Won || !LiberationChests.Ready(run) || !site.Active(story)) return true;
        if (site.Actor && driver.eventNo != site.Index) return true;
        run.Runtime.Trace($"LIBERATION {site.Asset}/{site.Room} {site.Type} {site.Id}");
        if (ToranPannu.Entry(story, site))
        {
            ToranPannu.Start(run, story, site.Room);
            return true;
        }
        if (site.Type != Kind.Travel && ToranLiberationPlayback.Start(run, driver, site)) return true;
        switch (site.Type)
        {
            case Kind.Travel:
                if (Route(site, story) is not { } stop) break;
                if (ToranLiberationRoutes.Denied(story, stop.Area, stop.Village, stop.Map) is { } reason)
                    run.Notify(reason);
                else if (site.Id is "hideout" or "inn")
                {
                    var rows = GSD1.OldSrcBase.global_work?.village_c?.vil?.eventData?[site.Room]?.eventDat;
                    var original = rows is { Count: > 2 } ? rows[2]?.eventCom?.ToArray() : null;
                    driver.eventComTMP = new(ToranLiberationScenes.Clock(site.Id, original));
                }
                else driver.eventComTMP = new(new byte[] { 3, 250, stop.Area, stop.Village, stop.Map, stop.X, stop.Y, 253 });
                break;
            case Kind.Battle:
                if (!LiberationEncounters.Start(run, site.Id, driver))
                    run.Notify("The fight could not start here. Leave the room and try again.");
                break;
            case Kind.Painting:
                TouchPainting(run, story, site, false);
                break;
            default:
                run.Notify(LiberationConversations.Interact(story, site.Id));
                break;
        }
        return true;
    }

    internal static void TouchPainting(ToranCampaign run, Session story, Site site, bool nativeClick)
    {
        var message = Gallery.Touch(story, site.Picture, site.Label, nativeClick);
        if (message.Length != 0) run.Notify(message);
    }
}
