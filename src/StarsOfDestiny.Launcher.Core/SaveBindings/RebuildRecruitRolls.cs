using System.Collections.Generic;
using System.Linq;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

namespace SaveBindingEditor.Core;

// The game rolls starting values on New Game. A rebuilt save skips that path,
// so apply the same source permutations before replaying the saved levels.
internal sealed class RebuildRecruitRolls
{
    private readonly ShuffleSpoilerInput _input;
    private readonly IReadOnlyDictionary<int, int>? _growth;
    private readonly IReadOnlyDictionary<int, int>? _whole;
    private readonly IReadOnlyDictionary<int, int[]>? _independent;
    private readonly HashSet<int> _newRoles;
    private readonly Dictionary<int, HeroStatPlan> _hero = new();
    internal IReadOnlyDictionary<int, int> Assignments { get; }

    internal static IReadOnlyDictionary<int, int> StatAssignments(ShuffleSpoilerInput input)
    {
        if (input.Profile.IncludesProtagonist || !input.Rules.ShuffleHeroStats) return input.Profile.Assignments;
        int hero = HeroStatPlan.Hero(input.Game);
        return new Dictionary<int, int>(input.Profile.Assignments) { [hero] = hero };
    }

    internal bool RebuildHero(int donor) => _hero.ContainsKey(donor);

    internal RebuildRecruitRolls(ShuffleSpoilerInput input, NativeSaveDocument save)
    {
        _input = input;
        int game = input.Game;
        string seed = input.Profile.Seed;
        var ids = game == 1 ? CombatCatalog.NormalCombatIds : Gsd2CharacterCatalog.NormalCombatIds;
        Assignments = StatAssignments(input);
        foreach (var (role, donor) in Assignments)
            if (HeroStatPlan.Create(input.Rules, seed, game, role, donor, ids) is { } plan)
                _hero.Add(donor, plan);
        var rules = input.Rules.Options;
        if (rules.ShuffleRecruitGrowth) _growth = RecruitVariation.Growth(seed, game, ids);
        // Both supported stat resources store original level-one starts. Never
        // use current party levels as pools for the level-one permutation.
        if (rules.ShuffleRecruitStats)
        {
            if (rules.IndependentRecruitStats) _independent = RecruitVariation.Independent(seed, game, ids);
            else _whole = game == 1 ? OpenWorldRecruitStats.Assign(seed, true) : Gsd2RecruitRoll.StartingStats(seed, _ => 1);
        }
        _newRoles = RebuildProgress.UnusedRoles(save, input);
    }

    internal int Growth(int donor) => _hero.GetValueOrDefault(donor)?.Growth ?? _growth?[donor] ?? donor;
    internal int Source(int donor, int column) => _hero.GetValueOrDefault(donor)?.Starts[column] ?? _independent?[donor][column] ?? _whole?[donor] ?? donor;

    internal string Detail(int donor)
    {
        var hero = _hero.GetValueOrDefault(donor);
        if (hero == null && _whole == null && _independent == null && _growth == null) return "";
        string Name(int id) => ShuffleProfiles.GetName(_input.Profile.Game, id);
        var columns = hero == null ? _independent?[donor] : hero.Independent ? hero.Starts : null;
        string stats = columns == null ? Name(Source(donor, 0)) : string.Join(" / ", columns.Select(Name));
        return $" Starting HP and stats from {stats}. Growth from {Name(Growth(donor))}.";
    }

    internal int StartingWeapon(int role, int donor, int current)
    {
        if (!_newRoles.Contains(role)) return current;
        if (_input.Rules.Options.ShuffleRecruitWeaponLevels)
            return _input.Game == 1 ? ToranRecruitRolls.WeaponLevel(_input.Profile.Seed, donor)
                : Gsd2RecruitRoll.WeaponLevel(_input.Profile.Seed, donor);
        return _input.WeaponPolicy == "Level1" ? 1 : current;
    }
}
