using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;

namespace SaveBindingEditor.Core;

/// <summary>Uses the pinned game-independent 0.14.4 profile implementations.</summary>
public static class ShuffleProfiles
{
    public static ShuffleProfile Create(BindingGame game, string seed, bool includesProtagonist)
    {
        switch (game)
        {
            case BindingGame.SuikodenI:
                var s1 = AvatarShuffleProfile.Create(seed, includesProtagonist);
                return new(game, s1.Seed, s1.IncludesTir, s1.Fingerprint, s1.RoleIds,
                    s1.Assignments, s1);
            case BindingGame.SuikodenII:
                var s2 = Gsd2AvatarProfile.Create(seed, includesProtagonist);
                return new(game, s2.Seed, s2.IncludesProtagonist, s2.Fingerprint, s2.RoleIds,
                    s2.Assignments, s2);
            default:
                throw new ArgumentOutOfRangeException(nameof(game), "Choose Suikoden I or II.");
        }
    }

    public static IReadOnlyList<Character> Characters(BindingGame game, bool includesProtagonist)
    {
        IEnumerable<int> ids = game switch
        {
            BindingGame.SuikodenI => CombatCatalog.NormalCombatIds,
            BindingGame.SuikodenII => Gsd2CharacterCatalog.NormalCombatIds,
            _ => throw new ArgumentOutOfRangeException(nameof(game), "Choose Suikoden I or II.")
        };
        if (includesProtagonist) ids = ids.Append(ProtagonistId(game));
        return Array.AsReadOnly(ids.OrderBy(id => id)
            .Select(id => new Character(id, GetName(game, id), SlotCost(game, id))).ToArray());
    }

    public static string GetName(BindingGame game, int id) => game switch
    {
        BindingGame.SuikodenI => CombatCatalog.GetName(id),
        BindingGame.SuikodenII => id == Gsd2CharacterCatalog.ProtagonistId ? "Riou" : Gsd2CharacterCatalog.GetName(id),
        _ => throw new ArgumentOutOfRangeException(nameof(game), "Choose Suikoden I or II.")
    };

    /// <summary>
    /// The receiving role of a shuffled protagonist must stay fixed: joining
    /// equipment/weapon metadata excludes that role from ordinary initialization.
    /// This restriction preserves the original protected-role set on reload.
    /// </summary>
    public static IReadOnlyList<AssignmentConstraint> RequiredLocks(ShuffleProfile original)
    {
        ArgumentNullException.ThrowIfNull(original);
        int hero = ProtagonistId(original.Game);
        if (!original.IncludesProtagonist) return Array.Empty<AssignmentConstraint>();
        var owners = original.Assignments.Where(pair => pair.Value == hero).ToArray();
        if (!original.RoleIds.Contains(hero) || owners.Length != 1)
            throw new ArgumentException("The saved protagonist mapping is incomplete or duplicated.", nameof(original));
        return Array.AsReadOnly(new[] { new AssignmentConstraint(owners[0].Key, hero) });
    }

    public static void ValidateConstraints(ShuffleProfile original, IReadOnlyList<AssignmentConstraint> constraints)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(constraints);
        ValidateOriginal(original);
        _ = EffectiveConstraints(original, constraints);
    }

    public static bool Matches(ShuffleProfile profile, IReadOnlyList<AssignmentConstraint> constraints)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(constraints);
        return constraints.All(pair => pair is not null && profile.Assignments.TryGetValue(pair.RoleId, out int actual)
            && actual == pair.DonorId);
    }

    internal static IReadOnlyList<AssignmentConstraint> EffectiveConstraints(ShuffleProfile original,
        IReadOnlyList<AssignmentConstraint> constraints)
    {
        var roles = original.RoleIds.ToHashSet();
        var locks = RequiredLocks(original);
        var byRole = new Dictionary<int, int>();
        var byDonor = new Dictionary<int, int>();
        foreach (var pair in locks) { byRole.Add(pair.RoleId, pair.DonorId); byDonor.Add(pair.DonorId, pair.RoleId); }
        foreach (var pair in constraints)
        {
            if (pair is null) throw new ArgumentException("A requested assignment is missing.", nameof(constraints));
            if (!roles.Contains(pair.RoleId) || !roles.Contains(pair.DonorId))
                throw new ArgumentException("Requested roles and replacements must belong to this save's shuffle pool.", nameof(constraints));
            if (SlotCost(original.Game, pair.RoleId) != SlotCost(original.Game, pair.DonorId))
                throw new ArgumentException("Suikoden II replacements must use the same number of party slots as the original role.", nameof(constraints));
            if (locks.Any(value => (pair.RoleId == value.RoleId && pair.DonorId != value.DonorId)
                || (pair.DonorId == value.DonorId && pair.RoleId != value.RoleId)))
                throw new ArgumentException("The protagonist's current receiving role is protected to preserve this save's equipment and weapon history.", nameof(constraints));
            if (byRole.TryGetValue(pair.RoleId, out int donor) && donor != pair.DonorId)
                throw new ArgumentException("One story role cannot have two different replacements.", nameof(constraints));
            if (byDonor.TryGetValue(pair.DonorId, out int role) && role != pair.RoleId)
                throw new ArgumentException("A replacement cannot be assigned to more than one role in a shuffle.", nameof(constraints));
            byRole[pair.RoleId] = pair.DonorId;
            byDonor[pair.DonorId] = pair.RoleId;
        }
        return Array.AsReadOnly(byRole.OrderBy(pair => pair.Key)
            .Select(pair => new AssignmentConstraint(pair.Key, pair.Value)).ToArray());
    }

    private static void ValidateOriginal(ShuffleProfile original)
    {
        var expected = Create(original.Game, original.Seed, original.IncludesProtagonist);
        if (original.Fingerprint != expected.Fingerprint || original.Seed != expected.Seed
            || !original.RoleIds.SequenceEqual(expected.RoleIds)
            || original.Assignments.Count != expected.Assignments.Count
            || expected.Assignments.Any(pair => !original.Assignments.TryGetValue(pair.Key, out int donor) || donor != pair.Value))
            throw new ArgumentException("The selected profile is not a complete supported seed-derived shuffle.", nameof(original));
    }

    private static int ProtagonistId(BindingGame game) => game switch
    {
        BindingGame.SuikodenI => CombatCatalog.TirId,
        BindingGame.SuikodenII => Gsd2CharacterCatalog.ProtagonistId,
        _ => throw new ArgumentOutOfRangeException(nameof(game))
    };

    private static int SlotCost(BindingGame game, int id) => game switch
    {
        BindingGame.SuikodenI => 1,
        BindingGame.SuikodenII => Gsd2CharacterCatalog.GetSlotCost(id),
        _ => throw new ArgumentOutOfRangeException(nameof(game))
    };
}
