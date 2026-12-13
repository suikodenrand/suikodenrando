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

    private void Rules()
    {
        Start("rules", "Settings", "These rules govern the initial seed. Battle outcomes, drops awarded and later character growth depend on play.",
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
        Row(_rules.ExperienceMultiplier != 1, "Battle experience", Number(_rules.ExperienceMultiplier) + "×");
        Row(_rules.PotchMultiplier != 1, "Battle Potch", Number(_rules.PotchMultiplier) + "×");
        Row(_treasure != null, "Shuffle treasure chests", On(_treasure != null));
        if (_seals.Guarded && _rules.Variety.HasValue)
        {
            Row(_rules.ExpandedBossPool, "Expanded boss pool", On(_rules.ExpandedBossPool));
        }
        foreach (var feature in Enum.GetValues<OpenWorldFeatures>())
        {
            if (feature == OpenWorldFeatures.None) continue;
            bool enabled = (_rules.Features & feature) != 0;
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
