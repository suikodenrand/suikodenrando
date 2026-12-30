using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.Unified;

internal static class CampaignStatus
{
    // Compact view keeps only the first line. Show the saved loss rule there
    // even if nobody has fallen or the launcher settings have since changed.
    internal static string Summary(string mode, string seed, OpenWorldOptions rules)
    {
        string label = mode.ToUpperInvariant() switch
        {
            "FIXEDCHOSEN" => "Fixed Roster (Chosen)",
            "FIXEDRANDOM" => "Fixed Roster (Random)",
            "FIXED ROSTER" => "Fixed Roster",
            _ => mode
        };
        if (rules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) label += " | Permanent Death";
        return label + " | Seed: " + (string.IsNullOrWhiteSpace(seed) ? "Unavailable" : seed.Replace('\r', ' ').Replace('\n', ' '));
    }

    internal static string SevenSeals(string seed, OpenWorldOptions rules)
    {
        string party = rules.RecruitmentMode == OpenWorldRecruitmentMode.FieldExchange ? "Field exchange" : "Party and reserves";
        return Summary("Open World · Seven Seals", seed, rules) + $"\n{party} | {rules.ExperienceMultiplier}× battle XP";
    }
}
