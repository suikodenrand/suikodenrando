using System;
using System.IO;
using System.Linq;
using System.Net;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

internal static class RecruitSpoilerChecks
{
    private const CampaignExtras Extra = CampaignExtras.ShuffleRecruitGrowth |
        CampaignExtras.IndependentRecruitStats | CampaignExtras.ExpandedRecruitItems;
    private const OpenWorldFeatures Traits = OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitItems;

    internal static void Run(ShuffleSpoilerInput input, string missingGame)
    {
        var source = input with
        {
            Rules = new StoryRandomizerRules(Traits, false, 1, 1, false, EncounterDifficulty.Enemies,
                EncounterDifficulty.Bosses, SevenSealsDifficulty.Original, extras: Extra),
            EquipmentPolicy = "Donor"
        };
        int game = input.Game;
        string seed = input.Profile.Seed;
        string html = ShuffleSpoiler.Render(source, missingGame);
        Require(html.Contains("Growth from") && html == ShuffleSpoiler.Render(source, missingGame),
            "Growth source or deterministic report replay failed.");
        if (game == 2)
        {
            Require(html.Contains("Original levels unavailable") && html.Contains("Original inventory unavailable"),
                "Missing S2 files produced invented attribute or pocket rolls.");
            string? location = Environment.GetEnvironmentVariable("SOD_GAME_DIR");
            if (string.IsNullOrWhiteSpace(location)) return;
            html = ShuffleSpoiler.Render(source, location);
        }

        string Name(int id) => WebUtility.HtmlEncode(ShuffleProfiles.GetName(input.Profile.Game, id));
        var ids = game == 1 ? CombatCatalog.NormalCombatIds : Gsd2CharacterCatalog.NormalCombatIds;
        var growth = RecruitVariation.Growth(seed, game, ids);
        var columns = RecruitVariation.Independent(seed, game, ids);
        var section = html.Split("<section id=\"kits\">")[1].Split("</section>")[0];
        foreach ((int role, int donor) in input.Profile.Assignments)
        {
            string row = section.Split("<tr").Single(s =>
                s[(s.IndexOf('>') + 1)..].StartsWith($"<td>{Name(donor)}</td>", StringComparison.Ordinal));
            bool protectedRole = BindingDocument.KeepsCanonical(input.Profile, role);
            Require(row.Contains($"<td>{Name(protectedRole ? donor : growth[donor])}</td></tr>"),
                "Growth preview disagrees with the fighter's source.");
            if (protectedRole) continue;
            int[] sources = columns[donor];
            Require(row.Contains(WebUtility.HtmlEncode("HP · ") + Name(sources[0])) &&
                row.Contains(WebUtility.HtmlEncode("MAG · ") + Name(sources[game == 1 ? 5 : 2])),
                "Stat preview disagrees with production HP or MAG source.");
        }
        if (game == 2)
        {
            Require(section.Contains("Pocket 1") && section.Contains("No item roll"),
                "S2 native supplies or natural exceptions are missing.");
            return;
        }
        Require(section.Contains("Rune Piece", StringComparison.OrdinalIgnoreCase), "Expanded S1 supplies were omitted.");
        string matched = ShuffleSpoiler.Render(source with { EquipmentPolicy = "MatchRole" }, missingGame);
        Require(matched.Contains("First eligible pocket"), "A matched bag implied a guaranteed free slot.");
        var root = Directory.CreateTempSubdirectory("sod-recruit-spoiler-");
        try
        {
            var profile = AvatarShuffleProfile.CreateOpenWorld(seed, true);
            var options = new OpenWorldOptions(Traits | OpenWorldFeatures.Recruits, OpenWorldRecruitmentMode.Roster,
                1, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                sevenSealsV12: true, extras: Extra);
            string path = OpenWorldSpoiler.Write(root.FullName, profile, options, null, travel: SealTravel.Progressive,
                reusableTalisman: true, fortressLayout: true, wideTalismanPlacement: true);
            string world = File.ReadAllText(path);
            Require(world.Contains("Growth from") && world.Contains(WebUtility.HtmlEncode("STR · ")) &&
                world.Contains("Rune Piece", StringComparison.OrdinalIgnoreCase), "Seven Seals omitted recruit details.");
        }
        finally { root.Delete(true); }
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition) throw new InvalidDataException(failure);
    }
}
