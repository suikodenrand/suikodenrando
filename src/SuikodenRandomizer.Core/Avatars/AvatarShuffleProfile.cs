using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SuikodenRandomizer.Core.Avatars;

/// <summary>An immutable seed-defined bijection of the eligible combat roles.</summary>
public sealed class AvatarShuffleProfile
{
    public const int CurrentVersion = 1;
    public const string DefaultSeed = "stars-of-destiny";
    public const string CurrentProfileId = "combat-avatar-shuffle-v1";
    public const string IncludeTirProfileId = "combat-avatar-shuffle-with-tir-v1";
    public const string ToranDiscoveryProfileId = "toran-shipwright-shuffle-v1";
    public const string OpenWorldProfileId = "s1-open-world-shuffle-v1";
    public const string OpenWorldOriginalProfileId = "s1-open-world-original-v1";
    public const string AlgorithmId = "sha256-splitmix64-fisher-yates-v1";
    public const int MaximumSeedLength = 128;
    private readonly IReadOnlyDictionary<int, int> _assignments;

    private AvatarShuffleProfile(string seed, int[] roles, int[] donors, string profileId)
    {
        Seed = seed;
        IncludesTir = profileId == IncludeTirProfileId;
        ProfileId = profileId;
        RoleIds = Array.AsReadOnly(roles);
        var assignments = new Dictionary<int, int>();
        for (int n = 0; n < roles.Length; n++) assignments.Add(roles[n], donors[n]);
        _assignments = new ReadOnlyDictionary<int, int>(assignments);
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
        {
            writer.Write(ProfileId); writer.Write(CurrentVersion); writer.Write(AlgorithmId);
            writer.Write(Seed); writer.Write(StartPolicy); writer.Write(ProgressionPolicy);
            writer.Write(roles.Length);
            foreach (int role in roles) { writer.Write(role); writer.Write(assignments[role]); }
        }
        using var sha = SHA256.Create();
        Fingerprint = Hex(sha.ComputeHash(stream.ToArray()));
    }

    public string ProfileId { get; }
    public bool IsOpenWorld => ProfileId is OpenWorldProfileId or OpenWorldOriginalProfileId;
    public bool IncludesTir { get; }
    public string Seed { get; }
    public string Fingerprint { get; }
    public string ShuffleAlgorithm => AlgorithmId;
    public string StartPolicy => RoleAvatarProgressionPolicy.StartPolicyId;
    public string ProgressionPolicy => RoleAvatarProgressionPolicy.PolicyId;
    public IReadOnlyList<int> RoleIds { get; }
    public IReadOnlyDictionary<int, int> Assignments => _assignments;
    public bool IsRole(int roleId) => _assignments.ContainsKey(roleId);

    /// <summary>Keep Tir's story rune, equipment and progression local to his canonical role.</summary>
    public bool KeepsCanonicalLoadout(int roleId) =>
        IncludesTir && (roleId == CombatCatalog.TirId || GetDonor(roleId) == CombatCatalog.TirId);

    /// <summary>Protected valid identities remain their own identity in all display lookups.</summary>
    public int GetDonor(int roleId)
    {
        if (roleId < 0 || roleId > 109) throw new ArgumentOutOfRangeException(nameof(roleId));
        return _assignments.TryGetValue(roleId, out int donor) ? donor : roleId;
    }

    public static AvatarShuffleProfile Create(string seed, bool includeTir = false) =>
        Create(seed, includeTir ? IncludeTirProfileId : CurrentProfileId);

    public static AvatarShuffleProfile CreateToranDiscovery(string seed) => Create(seed, ToranDiscoveryProfileId);

    public static AvatarShuffleProfile CreateOpenWorld(string seed, bool shuffleRecruits) =>
        Create(seed, shuffleRecruits ? OpenWorldProfileId : OpenWorldOriginalProfileId);

    public (int First, int Second) GetOpenWorldStartingRoles()
    {
        if (!IsOpenWorld) throw new InvalidOperationException("This campaign does not have Open World starters.");
        var fighters = RoleIds.ToArray();
        new SeededShuffle("s1.openworld.starting-party.v1", Seed).Shuffle(fighters);
        // Native saves store a fighter's role. Choose the two actual fighters first so
        // changing shuffle settings only changes their assigned recruitment locations.
        return (_assignments.Single(pair => pair.Value == fighters[0]).Key,
            _assignments.Single(pair => pair.Value == fighters[1]).Key);
    }

    private static AvatarShuffleProfile Create(string seed, string profileId)
    {
        if (seed is null) throw new ArgumentNullException(nameof(seed));
        if (seed.Length > MaximumSeedLength) throw new ArgumentException("Seed exceeds 128 characters.", nameof(seed));
        string normalized = seed.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length == 0 || normalized.Length > MaximumSeedLength)
            throw new ArgumentException("Seed must contain 1 to 128 characters.", nameof(seed));
        if (normalized.Any(char.IsControl)) throw new ArgumentException("Seed cannot contain control characters.", nameof(seed));
        int[] roles = CombatCatalog.NormalCombatIds.OrderBy(id => id).ToArray();
        if (roles.Length != 75 || roles.Distinct().Count() != 75
            || roles.Any(id => id == CombatCatalog.TirId || id == CombatCatalog.TedId || id == CombatCatalog.OdessaId))
            throw new InvalidOperationException("The reviewed avatar shuffle requires exactly 75 distinct normal combat roles.");
        if (profileId == IncludeTirProfileId) roles = roles.Append(CombatCatalog.TirId).OrderBy(id => id).ToArray();
        int[] donors = (int[])roles.Clone();
        if (profileId != OpenWorldOriginalProfileId) new SeededShuffle(AlgorithmId, normalized).Shuffle(donors);
        if (profileId == ToranDiscoveryProfileId)
        {
            // Gen builds the ship and the actual Kamandol must travel to his workshop.
            foreach (int builder in new[] { 20, 67 })
            {
                int slot = Array.IndexOf(roles, builder), donor = Array.IndexOf(donors, builder);
                (donors[slot], donors[donor]) = (donors[donor], donors[slot]);
            }
        }
        return new AvatarShuffleProfile(normalized, roles, donors, profileId);
    }

    internal static string Hex(byte[] bytes) => string.Concat(bytes.Select(value => value.ToString("x2")));
}
