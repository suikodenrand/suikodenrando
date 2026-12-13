extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranTravel
{
    internal sealed record Stop(string Name, byte Area, byte Village, byte Map, byte X, byte Y, int Check = -1);
    internal static readonly Stop[] Stops =
    {
        new("Toran Castle", 1, 25, 0, 16, 43),
        new("Garan Fortress", 1, 3, 0, 76, 23, ToranSurveyPlan.Garan),
        new("Kaku tavern", 1, 1, 5, 15, 21, ToranSurveyPlan.Kaku),
        new("Great Forest Village", 1, 5, 0, 33, 43, ToranSurveyPlan.Sansuke),
        new("Great Forest trail", 1, 5, 2, 3, 36, ToranSurveyPlan.Trail),
        new("Mt. Seifu", 0, 6, 1, 9, 35, ToranSurveyPlan.Medicine),
        new("Mt. Tigerwolf", 0, 7, 0, 22, 39, ToranSurveyPlan.Circlet),
        new("Kaku inn (save)", 1, 1, 3, 31, 16)
    };
    internal static readonly string[] RewardNames = { "Garan recruit", "Kaku recruit", "Sansuke's house", "Forest trail cache", "Mt. Seifu medicine", "Mt. Tigerwolf circlet" };
    private readonly ToranSurveyCampaign _survey;
    private Stop? _queued, _inTransit;
    private IntPtr _driver, _entry;
    private (int, int, int) _origin;
    private double _requestedAt;
    private bool _report;
    internal bool Busy => _inTransit is not null || _queued is not null || _report;

    internal ToranTravel(ToranSurveyCampaign survey) => _survey = survey;

    internal void Choose(int digit)
    {
        if (Busy) { _survey.Message = "Travel request in progress."; return; }
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (party is null) return;
        if (digit == 9) _report = true;
        else
        {
            var stop = Stops[digit - 1];
            if (stop.Check >= 0 && !_survey.Plan.Admits(stop.Check, _survey.Mask))
            {
                _survey.Message = "That destination needs its region's pass.";
                return;
            }
            _queued = stop;
        }
        _origin = (party.area_no, party.vil_no, party.map_no);
        _requestedAt = UnityEngine.Time.realtimeSinceStartupAsDouble;
        _survey.Message = "Walk a step on a town or dungeon map to continue.";
    }

    internal void Update()
    {
        if (!Busy || UnityEngine.Time.realtimeSinceStartupAsDouble - _requestedAt < 15) return;
        _queued = _inTransit = null;
        _driver = _entry = IntPtr.Zero;
        _report = false;
        _survey.Message = "No travel confirmed. Close dialogue or menus, enter a town, then choose again.";
    }

    internal void CheckForm(GSD1.Event_c driver, int mode, ref byte eligible)
    {
        if (mode != 0) return;
        var game = GSD1.OldSrcBase.game_work;
        var party = game?.party_data;
        var entry = driver.eventWK;
        if (party is null || entry is null) return;
        if (eligible != 0)
        {
            int check = ToranChecks.Identify(party, entry);
            if (check >= 0 && !_survey.Plan.Admits(check, _survey.Mask))
            {
                eligible = 0;
                _survey.Message = "This survey site needs its region's pass.";
            }
            return;
        }

        if ((_queued is null && !_report) || _entry != IntPtr.Zero || entry.flag1 != 0
            || (party.area_no, party.vil_no, party.map_no) != _origin) return;
        // Only borrow a rejected, non-actor ambient form in a normal input scan. The real
        // event driver schedules the transition. Its persistent map asset is never edited.
        if (_report) { _report = false; _survey.Report(); return; }
        _driver = driver.Pointer;
        _entry = entry.Pointer;
        eligible = 1;
    }

    internal void BeforeCommand(GSD1.Event_c driver)
    {
        if (_queued is not { } stop || _entry == IntPtr.Zero || driver.Pointer != _driver
            || driver.eventWK?.Pointer != _entry) return;
        // Stock 03 FA area village map x y, followed by a native END. GoEventCommand
        // owns the cursor through fades/retries and SetEventMap returns a cross-village transition.
        driver.eventComTMP = new Il2CppStructArray<byte>(new byte[] { 3, 250, stop.Area, stop.Village, stop.Map, stop.X, stop.Y, 253 });
        driver.eventComTMPindex = 0;
        _inTransit = stop;
        _queued = null;
        _driver = _entry = IntPtr.Zero;
        _requestedAt = UnityEngine.Time.realtimeSinceStartupAsDouble;
        _survey.Message = "Travelling to " + stop.Name + ".";
        _survey.Runtime.Trace("TORAN SURVEY native transfer to " + stop.Name);
    }

    internal void Arrived(GSD1.PARTY_DATA party)
    {
        if (_inTransit is not { } target) return;
        bool matched = (party.area_no, party.vil_no, party.map_no) == (target.Area, target.Village, target.Map);
        _survey.Message = matched ? "Arrived at " + target.Name + "." : "Travel landed on an unexpected map. Open the board to return.";
        _survey.BoardOpen = false;
        _survey.Runtime.Trace("TORAN SURVEY " + _survey.Message + " Actual " + party.area_no + "/" + party.vil_no + "/" + party.map_no);
        _inTransit = null;
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), "GoEventForm")]
internal static class ToranFormPatch
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Event_c __instance, int __1, ref byte __result)
    {
        if (ToranSurveyCampaign.Current is not { } survey) return;
        try { survey.Travel.CheckForm(__instance, __1, ref __result); }
        catch (Exception ex) { survey.Runtime.Fail("Toran event check failed: " + ex.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), "GoEventCommand")]
internal static class ToranCommandPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GSD1.Event_c __instance)
    {
        if (ToranSurveyCampaign.Current is not { } survey) return;
        try { survey.Travel.BeforeCommand(__instance); }
        catch (Exception ex) { survey.Runtime.Fail("Toran travel failed: " + ex.Message); }
    }
}
