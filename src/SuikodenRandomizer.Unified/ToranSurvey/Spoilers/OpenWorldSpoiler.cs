using System;
using StarsOfDestiny.Liberation;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class OpenWorldSpoiler
{
    private readonly AvatarShuffleProfile _profile;
    private readonly OpenWorldOptions _rules;
    private readonly TreasureShuffleProfile? _treasure;
    private readonly LiberationSealPlan _seals;
    private CampaignData? _story;
    private bool _pannu;
    private readonly (int First, int Second) _starters;
    private readonly StringBuilder _body = new();
    private readonly StringBuilder _navigation = new();
    private string Seed => _profile.Seed;

    private OpenWorldSpoiler(AvatarShuffleProfile profile, OpenWorldOptions rules, TreasureShuffleProfile? treasure,
        bool originalChests, SealTravel travel, bool reusableTalisman, bool fortressLayout, bool wideTalismanPlacement)
    {
        _profile = profile;
        _rules = rules;
        _treasure = treasure;
        _seals = new(Seed, originalChests, travel, reusableTalisman, fortressLayout, wideTalismanPlacement);
        _starters = profile.GetOpenWorldStartingRoles();
    }

    internal static string DirectoryPath(string configDirectory) =>
        Path.Combine(configDirectory, "SuikodenRandomizer", "Spoilers");

    internal static string Write(string configDirectory, AvatarShuffleProfile profile, OpenWorldOptions rules,
        TreasureShuffleProfile? treasure, bool originalChests = false, SealTravel travel = SealTravel.Legacy,
        bool reusableTalisman = false, bool fortressLayout = false, bool wideTalismanPlacement = false) =>
        WriteReport(configDirectory, profile, rules, treasure, originalChests, null,
            travel: travel, reusableTalisman: reusableTalisman, fortressLayout: fortressLayout, wideTalismanPlacement: wideTalismanPlacement);

    internal static string Write(string configDirectory, AvatarShuffleProfile profile, OpenWorldOptions rules,
        TreasureShuffleProfile? treasure, string start, string flight, bool pannu = false) =>
        WriteReport(configDirectory, profile, rules, treasure, false, LiberationGenerator.Create(profile.Seed, start, flight), pannu);

    private static string WriteReport(string configDirectory, AvatarShuffleProfile profile, OpenWorldOptions rules,
        TreasureShuffleProfile? treasure, bool originalChests, CampaignData? story, bool pannu = false,
        SealTravel travel = SealTravel.Legacy, bool reusableTalisman = false, bool fortressLayout = false, bool wideTalismanPlacement = false)
    {
        // The character fingerprint alone does not distinguish different rules for one seed.
        string key = FormattableString.Invariant(
            $"world-meetings-v3|{originalChests}|{profile.Fingerprint}|{(int)rules.Features}|{rules.RecruitmentMode}|{rules.ExperienceMultiplier}|{rules.PotchMultiplier}|{rules.LevelOneStart}|{treasure?.Fingerprint}");
        if (rules.MatchRecruitLevelsToTir) key += "|recruit-level-tir";
        if (story is not null) key += "|" + story.Fingerprint;
        if (travel != SealTravel.Legacy) key += "|guardians-v1|" + travel;
        if (travel != SealTravel.Legacy && rules.EnemyDifficulty is { } enemies && rules.BossDifficulty is { } bosses)
            key += "|balance-v5|" + enemies.Serialize() + "|" + bosses.Serialize();
        if (travel != SealTravel.Legacy && rules.Variety.HasValue) key += "|variety-v6|" + (rules.ExpandedBossPool ? 1 : 0);
        if (travel != SealTravel.Legacy && rules.SevenSealsV8)
        {
            key += rules.SevenSealsV12 ? $"|seven-seals-v12|{rules.Difficulty}|{rules.GraduatedExperience}"
                : rules.SevenSealsV11 ? $"|seven-seals-v11|{rules.Difficulty}|{rules.GraduatedExperience}"
                : rules.SevenSealsV10 ? $"|seven-seals-v10|{rules.Difficulty}|{rules.GraduatedExperience}"
                : rules.SevenSealsV9 ? "|seven-seals-v9" : "|seven-seals-v8";
            if (rules.NearVanilla) key += "-near-vanilla";
        }
        else if (travel != SealTravel.Legacy && rules.SevenSealsV7) key += "|seven-seals-v7";
        if (pannu) key += "|pannu-v1";
        if (reusableTalisman) key += wideTalismanPlacement ? "|reusable-talisman-v2" : "|reusable-talisman-v1";
        if (fortressLayout) key += "|pirate-fortress-v1";
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..12].ToLowerInvariant();
        string label = new(profile.Seed.Take(42).Select(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
            or >= '0' and <= '9' or '-' or '_' ? c : '_').ToArray());
        string folder = DirectoryPath(configDirectory);
        string layout = story is not null ? "-liberation" : originalChests ? "-original-chests" : "";
        string path = Path.Combine(folder, $"OpenWorld-{label}{layout}-{digest}.html");
        string html = new OpenWorldSpoiler(profile, rules, treasure, originalChests, travel, reusableTalisman, fortressLayout, wideTalismanPlacement)
        { _story = story, _pannu = pannu }.Render(digest);
        Directory.CreateDirectory(folder);
        if (File.Exists(path) && File.ReadAllText(path) == html) return path;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, html, new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return path;
    }

    private static string Escape(string text) => WebUtility.HtmlEncode(text);
    private static string Name(int id) => CombatCatalog.GetName(id);
    private string FighterAt(int role) => Name(_profile.GetDonor(role));
    private static string Change(string before, string after) => before == after ? after : before + " → " + after;
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string On(bool value) => value ? "On" : "Off";

    private string Render(string digest)
    {
        if (_story is null) Progression();
        else LiberationProgression(_story);
        if (_pannu)
        {
            string bridge = PannuBattle.Label(PannuBattle.SeedBridge(_story!.Seed));
            Start("pannu", "Pannu Yakuta", "After the dwarf chief, before the Dragon. Capture G2 or rout all three defenders.",
                "Deployment", "Imperial command", "Bridge guards", "Round 2");
            Row(true, "D8 / G8 / J8", "G3", "E4 / I4", "Advance to " + bridge);
            End();
        }
        Recruits();
        Chests();
        Shops();
        Battles();
        Rules();

        var html = new StringBuilder(_body.Length + 10000);
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<title>Open World spoiler · ").Append(Escape(Seed)).Append("</title>").Append(Style)
            .Append("</head><body id=\"top\"><header><div class=\"wrap\"><p class=\"kicker\">Stars of Destiny &nbsp; / &nbsp; Suikoden I · Open World</p>")
            .Append("<h1>Seed <strong>").Append(Escape(Seed)).Append("</strong></h1><p class=\"party\">")
            .Append("Tir McDohl &nbsp;·&nbsp; ").Append(Escape(FighterAt(_starters.First))).Append(" &nbsp;·&nbsp; ")
            .Append(Escape(FighterAt(_starters.Second))).Append("</p><p class=\"meta\">")
            .Append(_rules.RecruitmentMode).Append(" &nbsp; / &nbsp; ").Append(_rules.ExperienceMultiplier)
            .Append("× XP &nbsp; / &nbsp; ").Append(_rules.PotchMultiplier).Append("× Potch &nbsp; / &nbsp; Report ")
            .Append(digest).Append("</p></div></header><div class=\"tools\"><div class=\"wrap\">")
            .Append("<nav aria-label=\"Jump to section\">").Append(_navigation).Append("</nav>")
            .Append("<div class=\"filters\"><input id=\"query\" type=\"search\" aria-label=\"Search all tables\" placeholder=\"Find a fighter, location, item or battle ID\">")
            .Append("<label><input id=\"changed\" type=\"checkbox\"> Changes only</label><output aria-live=\"polite\"></output>")
            .Append("<button id=\"clear\" type=\"button\">Reset</button></div></div></div><main class=\"wrap\">")
            .Append(_body).Append("<p id=\"empty\" hidden>No matching rows. Clear a filter to see more.</p>")
            .Append("<footer>Characters &nbsp;").Append(_profile.Fingerprint).Append("<br>Treasure &nbsp;")
            .Append(_treasure?.Fingerprint ?? "Off").Append("</footer></main>").Append(Script).Append("</body></html>");
        return html.ToString();
    }

    private void Start(string id, string title, string description, params string[] headings)
    {
        _navigation.Append("<a href=\"#").Append(id).Append("\">").Append(Escape(title)).Append("</a>");
        _body.Append("<section id=\"").Append(id).Append("\"><h2>").Append(Escape(title))
            .Append("</h2><p>").Append(Escape(description)).Append("</p><div class=\"scroll\"><table><thead><tr>");
        foreach (string heading in headings) _body.Append("<th scope=\"col\">").Append(Escape(heading)).Append("</th>");
        _body.Append("</tr></thead><tbody>");
    }

    private void Row(bool changed, params string[] values)
    {
        _body.Append(changed ? "<tr class=\"changed\">" : "<tr>");
        foreach (string value in values)
            _body.Append("<td>").Append(Escape(value)).Append("</td>");
        _body.Append("</tr>");
    }

    private void End() => _body.Append("</tbody></table></div></section>");

    private static string DifficultySummary(bool active, bool guardians, EncounterDifficulty? limits)
    {
        string status = active ? "Active" : guardians ? "Guardians only" : "Inactive";
        if (limits is null) return status + " · legacy rolls";
        static string Offset(int x) => x.ToString("+0;-0;0", CultureInfo.InvariantCulture);
        static string Offsets(EncounterRange r) => Offset(r.Minimum) + " to " + Offset(r.Maximum);
        return $"{status} · Lv. {Range(limits.Level.Minimum, limits.Level.Maximum)} · {Range(limits.Stat.Minimum, limits.Stat.Maximum)}% of normalized stats" +
            $"\nAdaptive {On(limits.Adaptive)} · level offsets {Offsets(limits.AdaptiveLevel)} · stat offsets {Offsets(limits.AdaptiveStat)} percentage points";
    }

    private void Rules()
    {
        string explanation = "These rules govern the initial seed. Battle outcomes, drops awarded and later character growth depend on play.";
        bool builtIn = _seals.Guarded && _rules.UsesProfileStats;
        if (builtIn && _rules.ScalesEndgameBosses)
            explanation = $"Regular enemies keep their local levels. Above a living active party median of {OpenWorldOptions.EndgameLevel}, supported bosses gain one level per extra party level, starting at the higher of their original level and {OpenWorldOptions.EndgameLevel}. Guardians scale with seals collected and roll up to four levels above the median. Both cap at level 99. The profile adjusts HP, DEX, PROT, SPD and LCK after scaling.";
        else if (builtIn)
            explanation = "Regular enemies and bosses keep the local encounter level. Guardians adapt to the living party median and the number of seals collected. The profile adjusts HP, DEX, PROT, SPD and LCK.";
        else if (_seals.Guarded)
            explanation = _rules.BossDifficulty is null
                ? "This campaign predates difficulty sliders. Guardians always use their original seeded rolls."
                : "Guardians always use boss limits. The solo Furball keeps its training roll when enemy variation is on. Adaptive levels follow the living active party median within the absolute limits. Offsets apply only with Adaptive on.";
        Start("rules", "Settings", explanation,
            "Setting", "Value");
        Row(true, "Objective", _story is null ? "Seven Seals" : "Liberation Campaign");
        if (_story is not null)
        {
            Row(true, "Opening", _story.Start);
            Row(true, "Airship", _story.Flight);
            Row(true, "Key layout", _story.Fingerprint);
        }
        Row(true, "Party mode", _rules.RecruitmentMode.ToString());
        Row(_rules.LevelOneStart, "Starting party level", _rules.LevelOneStart ? "1" : "Original");
        Row(_rules.MatchRecruitLevelsToTir, "New recruit level", _rules.MatchRecruitLevelsToTir
            ? "Tir's level when the fighter joins the roster" : _rules.LevelOneStart ? "1" : "Original");
        bool nativeXp = _seals.Guarded && _rules.SevenSealsV9;
        Row(nativeXp || _rules.ExperienceMultiplier != 1, "Battle experience", Number(_rules.ExperienceMultiplier) + "×" +
            (nativeXp && _rules.GraduatedExperience
                ? " · Graduated battle XP. Against higher-level foes, base XP per fighter is capped at 1,250 / 1,500 / 1,750 / 2,000 for level gaps of 1 / 2 / 3 / 4 or more. The ceiling rises by 1,000 per level behind the party median and by 500 per median level above 20. It ends at 30. Fortune and the multiplier apply afterward."
                : nativeXp ? " · Native battle XP. Each fighter receives the game's award at the selected multiplier."
                : _seals.Guarded && _rules.SevenSealsV7
                    ? " · Six equal shares before Fortune. Empty slots and fallen fighters forfeit their shares." : ""));
        Row(_rules.PotchMultiplier != 1, "Battle Potch", Number(_rules.PotchMultiplier) + "×");
        if (builtIn)
            Row(true, "Encounter curve", _rules.Difficulty + " · Original physical attack and magic belong to each enemy, even after shuffling. HD difficulty is set in the game.");
        else if (_seals.Guarded && _rules.SevenSealsV8)
        {
            Row(true, "Encounter curve", (_rules.NearVanilla ? "Near Vanilla" : "Seven Seals") +
                " · Regional pressure within active limits. HD difficulty is set in the game." +
                (_rules.SevenSealsV9
                    ? " Original physical attack and magic belong to each enemy, even after shuffling." : ""));
        }
        Row(_treasure != null, "Shuffle treasure chests", On(_treasure != null));
        if (_seals.Guarded && _rules.Variety.HasValue)
        {
            Row(_rules.ExpandedBossPool, "Expanded boss pool", On(_rules.ExpandedBossPool));
        }
        foreach (var feature in Enum.GetValues<OpenWorldFeatures>())
        {
            if (feature == OpenWorldFeatures.None) continue;
            bool enabled = (_rules.Features & feature) != 0;
            if (_seals.Guarded && feature is OpenWorldFeatures.EnemyStats or OpenWorldFeatures.BossStats)
            {
                bool bosses = feature == OpenWorldFeatures.BossStats;
                if (builtIn)
                {
                    var percent = EncounterDifficulty.ProfilePercent(_rules.Difficulty, bosses);
                    string description = bosses && _rules.ScalesEndgameBosses ? "% of level-adjusted boss and guardian stats" :
                        "% of original stats" + (bosses ? " · Guardians use the same percentage after adaptive scaling." : "");
                    if (bosses && _rules.SevenSealsV12)
                    {
                        int limit = EncounterDifficulty.EndgameBossHpLimit(_rules.Difficulty);
                        description += FormattableString.Invariant($" · Above party median {OpenWorldOptions.EndgameLevel}, up to {limit:N0} base HP per actor before HD difficulty and Suikoden Fix.");
                    }
                    Row(true, bosses ? "Boss stats" : "Regular enemy stats", Range(percent.Minimum, percent.Maximum) + description);
                    continue;
                }
                Row(enabled || bosses, bosses ? "Boss stats" : "Regular enemy stats",
                    DifficultySummary(enabled, bosses, bosses ? _rules.BossDifficulty : _rules.EnemyDifficulty));
                continue;
            }
            Row(enabled, feature switch
            {
                OpenWorldFeatures.ItemShops => "Item shop stock",
                OpenWorldFeatures.EquipmentShops => "Equipment shop stock",
                OpenWorldFeatures.Prices => "Shop purchase prices",
                OpenWorldFeatures.Recruits => "Fighter shuffle",
                OpenWorldFeatures.Enemies => "Regular enemy shuffle",
                OpenWorldFeatures.Bosses => "Boss shuffle",
                OpenWorldFeatures.EnemyStats => "Regular enemy stats",
                OpenWorldFeatures.BossStats => "Boss stats",
                OpenWorldFeatures.EnemyDrops => "Enemy drop items",
                OpenWorldFeatures.DropRarity => "Enemy drop rarity",
                OpenWorldFeatures.GasparInKaku => "Gaspar in Kaku",
                OpenWorldFeatures.RecruitWeaponLevels => "Starting weapon levels",
                OpenWorldFeatures.RecruitStats => "Starting stats",
                OpenWorldFeatures.RecruitRunes => "Starting runes",
                OpenWorldFeatures.RecruitEquipment => "Starting equipment",
                OpenWorldFeatures.RecruitItems => "Starting items",
                _ => feature.ToString()
            }, On(enabled));
        }
        End();
    }
}
