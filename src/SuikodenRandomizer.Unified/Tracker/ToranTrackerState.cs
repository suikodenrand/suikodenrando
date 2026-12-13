using System;
using System.Collections.Generic;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

// A snapshot describes committed progress. Never send the seed, save identity,
// file paths or the subset of chests chosen for keys to a public tracker.
internal static class ToranTrackerState
{
    internal static string Mode(string? requested) => requested?.Trim().ToLowerInvariant() switch
    {
        "developer" => "developer",
        "blind" => "blind",
        _ => "standard"
    };

    internal static Dictionary<string, object> Create(int seals, bool guardian, bool finale, bool gide, bool hydra,
        bool airship, string mode, string here, HashSet<string> seen, bool boat = true, bool pass = true,
        SealTravel travel = SealTravel.Legacy)
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["active"] = true,
            ["campaign"] = "seals",
            ["view"] = Mode(mode),
            ["here"] = here,
            ["airship"] = airship,
            ["kwaba_pass"] = pass,
            ["boat"] = boat
        };
        foreach (string place in seen) values["seen_" + place] = true;
        int count = 0;
        for (int i = 1; i <= 7; i++)
        {
            bool held = (seals & (1 << (i - 1))) != 0;
            values["seal" + i] = held;
            if (held) count++;
        }
        values["key_count"] = count;
        values["travel_mode"] = travel switch
        {
            SealTravel.Progressive => "progressive",
            SealTravel.Free => "free",
            _ => "legacy"
        };
        // A seal enters the save only on victory. A canceled guardian fight
        // never earns a check, and pre-guardian saves keep their original totals.
        values["guardian_count"] = travel == SealTravel.Legacy ? 0 : count;
        values["ruins"] = guardian;
        values["fountain"] = finale;
        values["gide"] = gide;
        values["hydra"] = hydra;
        int bossesWon = (guardian ? 1 : 0) + (gide ? 1 : 0) + (hydra ? 1 : 0);
        values["boss_count"] = bossesWon + (int)values["guardian_count"];
        values["soul_level"] = (int)SealSoulEater.Rank(count);
        return values;
    }

    internal static void CaptureTravel(Dictionary<string, object> data, LiberationSealPlan seals)
    {
        // Use the save's placement policy, never the seed or the location of a key.
        // The core can be collected before the license, while flight is still locked.
        data["wide_travel"] = seals.WideTravelPlacement;
        data["wind_rune_core"] = seals.TravelKeys.TryGetValue(SealJourney.Flight, out var core) &&
            data.TryGetValue($"chest_{core.FlagIndex}_{core.FlagMask}", out var opened) && opened is true;
    }

    internal static void CaptureFortress(Dictionary<string, object> data, bool available, bool defeated, int sealStars)
    {
        bool won = available && defeated;
        data["fortress_available"] = available;
        data["fortress_defeated"] = won;
        // An assigned seal already contributes to the seven guardian victories.
        if (won && sealStars == 0) data["boss_count"] = (int)data["boss_count"] + 1;
    }

    internal static void LimitVisibility(Dictionary<string, object> data, HashSet<string> seen)
    {
        if (data["view"] is "developer") return;
        bool blind = data["view"] is "blind";
        List<string>? remove = null;
        foreach (string key in data.Keys)
        {
            if (key.StartsWith("reward_", StringComparison.Ordinal) || key.StartsWith("seal_location_", StringComparison.Ordinal) ||
                (key.StartsWith("recruit_", StringComparison.Ordinal) && int.TryParse(key.AsSpan(8), out _)) ||
                (blind && (key.StartsWith("recruits_", StringComparison.Ordinal) ||
                    key.StartsWith("recruit_total_", StringComparison.Ordinal) || key.StartsWith("recruit_done_", StringComparison.Ordinal))
                    && !seen.Contains(key[(key.LastIndexOf('_') + 1)..])))
                (remove ??= new List<string>()).Add(key);
        }
        if (remove != null) foreach (var key in remove) data.Remove(key);
    }
}
