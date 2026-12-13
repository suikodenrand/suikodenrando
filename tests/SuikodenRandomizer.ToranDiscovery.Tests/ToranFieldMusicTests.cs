using System;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class ToranFieldMusicTests
{
    internal static void Run()
    {
        var music = new ToranFieldMusic();
        Check(ToranFieldMusic.IsFieldCue(0x201) && ToranFieldMusic.IsFieldCue(0x202) &&
            !ToranFieldMusic.IsFieldCue(0x203) && !ToranFieldMusic.IsFieldCue(0x505), "only field cues intercepted");
        // Moravia and every other region use the walking mode for normal exits.
        Check(music.ObserveRequest(false, 0) == 0x201, "town-to-foot");
        Check(music.Pending(false, 0) == null, "no restart on consecutive walking ticks");
        Check(music.Pending(false, 1) == 0x202, "board boat");
        music.ObserveRequest(false, 1);
        Check(music.Pending(false, 1) == null, "no restart while sailing");
        Check(music.Pending(true, 0) == null, "boat-to-airship uses the same theme");
        Check(music.Pending(false, 0) == 0x201, "disembark/land");
        music.ObserveRequest(false, 0);
        Check(music.Pending(true, 0) == 0x202, "airship takeoff ignores persisted walking transport");
        music.ObserveRequest(true, 0);
        music.Reset();
        Check(music.Pending(true, 0) == 0x202, "restore flight after field reconstruction");
        Check(music.ObserveRequest(true, 0) == 0x202 && music.Pending(true, 1) == null, "flight region crossing");
        music.Reset();
        Check(music.Pending(false, 0) == 0x201, "return to land in a new field");
        NativeAdapter();
        Console.WriteLine("Seven Seals transport music policy and native adapter fixtures passed.");
    }

    private static void NativeAdapter()
    {
        var previous = ToranCampaign.Current;
        var game = OldSrcBase.game_work;
        var world = OldSrcBase.global_work;
        bool flight = ToranDiscoveryAirship.Flying;
        try
        {
            ToranCampaign.Current = new ToranCampaign(travel: SealTravel.Free) { OpenWorld = true };
            OldSrcBase.game_work = new();
            OldSrcBase.global_work = new();
            var party = OldSrcBase.game_work.party_data;
            var field = OldSrcBase.global_work.fmain_c;
            field.f_work.isLoaded = true;
            field.auto_exe = byte.MaxValue;
            party.area_no = 7;
            // A normal sound request in town is not a field transition.
            int cue = 0x202;
            ToranDiscoveryFieldMusicPatch.Prefix(ref cue);
            Check(cue == 0x202, "town music request untouched");
            ToranDiscoveryFieldMusicPatch.VillageExitDepth = 1;
            ToranDiscoveryFieldMusicPatch.Prefix(ref cue);
            ToranDiscoveryFieldMusicPatch.VillageExitDepth = 0;
            Check(cue == 0x201, "rewrite Moravia's native FIELD2 request to walking");
            party.field_village_flag = 1;
            P_sound_c.Requests.Clear();
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 0, "no duplicate request on first ready field tick");
            field.field_apx = 1;
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 1 && P_sound_c.Requests[0] == 0x202, "boat request on live transport change");
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 1, "steady boat does not request again");
            ToranDiscoveryAirship.Flying = true;
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 1, "no request between boat and airship");
            ToranDiscoveryAirship.Flying = false;
            field.field_apx = 0;
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 2 && P_sound_c.Requests[1] == 0x201, "landing requests walking");
            field.field_exit_flg = 1;
            field.field_apx = 1;
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(P_sound_c.Requests.Count == 2, "unready transitioning field has no request");
            ToranDiscoveryFieldMusicPatch.LeaveField();
            field.field_exit_flg = 0;
            party.party_ido_syudan = 1;
            party.field_village_flag = 0;
            cue = 0x201;
            ToranDiscoveryFieldMusicPatch.VillageExitDepth = 1;
            ToranDiscoveryFieldMusicPatch.Prefix(ref cue);
            ToranDiscoveryFieldMusicPatch.VillageExitDepth = 0;
            Check(cue == 0x202, "village exits to fishing boat use saved destination transport");
            party.field_village_flag = 1;
            cue = 0x505;
            ToranDiscoveryFieldMusicPatch.Prefix(ref cue);
            Check(cue == 0x505, "unrelated cue is not rewritten");
            ToranCampaign.Current = new ToranCampaign { OpenWorld = true };
            cue = 0x201;
            ToranDiscoveryFieldMusicPatch.Prefix(ref cue);
            ToranDiscoveryFieldMusicPatch.ObserveField(field);
            Check(cue == 0x201 && P_sound_c.Requests.Count == 2, "legacy campaign not affected");
        }
        finally
        {
            ToranDiscoveryFieldMusicPatch.VillageExitDepth = 0;
            ToranCampaign.Current = previous;
            OldSrcBase.game_work = game;
            OldSrcBase.global_work = world;
            ToranDiscoveryAirship.Flying = flight;
            P_sound_c.Requests.Clear();
        }
    }

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Transport music: " + detail);
    }
}
