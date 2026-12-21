extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed record ToranCampaign(OpenWorldOptions Options)
    {
        internal LiberationSealPlan Seals { get; init; } = new("growth-fixture");
    }

    internal sealed partial class AvatarRuntime
    {
        internal StoryRandomizerRules HeroRules { get; set; } = StoryRandomizerRules.Original;
        partial void ReadHeroRules(ref StoryRandomizerRules rules) => rules = HeroRules;
        internal ToranCampaign? Discovery { get; set; }
        internal OpenWorldOptions CampaignRules { get; set; } = new(OpenWorldFeatures.None, experienceMultiplier: 1);
        internal string CampaignSeed => JoiningWeaponSeed;
    }

    // The loadout suite exercises the inventory and rune implementations. Count
    // calls here to verify their integration with the actual avatar transaction.
    internal static class ToranRecruitLoadout
    {
        internal static int Calls;
        internal static void ApplyInventory(OpenWorldOptions options, string seed, int id, GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target, bool reusableTalisman = false)
        {
            if (reusableTalisman) RemoveTalisman(target);
            if (options.ShuffleRecruitItems) target.item[0].data = 37;
        }
        internal static void RemoveTalisman(GSD1.PLAYER_BASE target)
        {
            for (int i = 0; i < target.item_kazu; i++)
                if (target.item[i].item_id == 73)
                {
                    target.item[i].item_id = 72;
                    target.item[i].data = 3;
                }
        }
        internal static void ApplyTraits(OpenWorldOptions options, string seed, int id, GSD1.PLAYER_DATA donor,
            GSD1.PLAYER_BASE target, bool startWeaponAtOne)
        {
            if (options.ShuffleRecruitWeaponLevels) target.buki_data.level = 12;
            if (options.ShuffleRecruitRunes) target.monsyo_data!.monsyo_id = 2;
        }
        internal static void Apply(OpenWorldOptions options, string seed, int id, GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target, bool reusableTalisman = false)
        {
            if (reusableTalisman) RemoveTalisman(target);
            if (donor.chara_id != id || target.level != 1 || target.hp != target.max_hp)
                throw new InvalidOperationException("Incorrect recruit loadout initialization boundary.");
            Calls++;
        }
    }
}

internal static partial class Program
{
    private static GSD1.GAME_WORK StartingTemplates()
    {
        var templates = new GSD1.GAME_WORK();
        // Native order differs from character ID order. Give each record a
        // distinct profile and authentic array lengths to expose indexing errors.
        foreach (int id in CombatCatalog.NormalCombatIds.Reverse())
        {
            templates.player_base.Add(new GSD1.PLAYER_BASE
            {
                chara_no = id,
                level = 1,
                hp = (ushort)(20 + id),
                max_hp = (ushort)(20 + id),
                noryoku = Enumerable.Range(0, 6).Select(i => (byte)(12 + id + i)).ToList(),
                seicho_type = Enumerable.Range(0, 7).Select(i => (byte)((id + i) % 16)).ToArray()
            });
        }
        return templates;
    }

    private static World NewGrowthWorld(OpenWorldFeatures features)
    {
        var w = new World(false);
        w.Runtime.NewWorldFixture = AvatarShuffleProfile.CreateOpenWorld("first stats", shuffleRecruits: true);
        w.Runtime.BeginNewGame();
        w.Runtime.Discovery = new ToranCampaign(new OpenWorldOptions(features));
        ToranRecruitLoadout.Calls = 0;
        return w;
    }

    private static void RunOpenWorldGrowthChecks()
    {
        RunRecruitVariationChecks();
        foreach (string mode in new[] { "Shuffle", "FixedChosen", "FixedRandom" })
        {
            Case("Story recruits retain their level, rolls and earned inventory in " + mode, () =>
            {
                var w = EquipmentWorld(mode);
                w.Runtime.CampaignRules = new OpenWorldOptions(OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitRunes |
                    OpenWorldFeatures.RecruitWeaponLevels | OpenWorldFeatures.RecruitItems);
                w.Runtime.BeginNewGame();
                var baseline = StartingTemplates();
                GSD1.Default_c.Build = () => baseline;
                try
                {
                    var originals = CombatCatalog.NormalCombatIds.ToDictionary(id => id, id => AvatarNativeData.CloneBase(w.Base(id)));
                    SetVarianceParty(w, CombatCatalog.TirId, 2);
                    w.Ready();
                    int actor = w.Runtime.MapDisplayId(2);
                    var assigned = OpenWorldRecruitStats.Assign(w.Runtime.CampaignSeed, true)[actor];
                    var old = originals[actor];
                    var target = w.Base(2);
                    Check(target.level == old.level && target.exp == old.exp && target.max_hp == Math.Clamp(old.max_hp - actor + assigned, 1, ushort.MaxValue),
                        "The story join lost its native level, experience or starting-stat adjustment.");
                    Check(target.buki_data.level == 12 && target.monsyo_data!.monsyo_id == 2 && target.item[0].data == 37,
                        "The original joining policy overwrote a rolled recruit trait.");
                    target.buki_data.level = 15;
                    target.item[0].data = 4;
                    SetVarianceParty(w, CombatCatalog.TirId);
                    w.Ready();
                    SetVarianceParty(w, CombatCatalog.TirId, 2);
                    w.Ready();
                    Check(w.Base(2).buki_data.level == 15 && w.Base(2).item[0].data == 4, "A rejoin rerolled the earned loadout.");
                }
                finally { GSD1.Default_c.Build = null; }
            });
        }
        foreach (bool randomStats in new[] { false, true })
        {
            Case("Fresh fighter traits, reserve growth and save replay with randomized stats=" + randomStats, () =>
            {
                var features = randomStats
                    ? OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitRunes | OpenWorldFeatures.RecruitEquipment |
                        OpenWorldFeatures.RecruitItems | OpenWorldFeatures.RecruitWeaponLevels
                    : OpenWorldFeatures.None;
                var w = NewGrowthWorld(features);
                var originals = StartingTemplates();
                int reads = 0;
                GSD1.Default_c.Build = () => { reads++; return originals; };
                try
                {
                    var tir = w.Base(CombatCatalog.TirId);
                    string tirBefore = AvatarNativeData.Fingerprint(tir);
                    w.Ready();
                    Check(reads == 1 && ToranRecruitLoadout.Calls == 75, "Initialization did not prepare each recruit exactly once.");
                    Check(AvatarNativeData.Fingerprint(tir) == tirBefore, "The recruit options changed Tir.");
                    var expected = OpenWorldRecruitStats.Assign(w.Runtime.Profile.Seed, randomStats);
                    Check(expected.Values.Distinct().Count() == 75 && expected.Any(pair => pair.Key != pair.Value) == randomStats,
                        "Starting stat assignments are not a full eligible permutation.");
                    foreach (int role in CombatCatalog.NormalCombatIds)
                    {
                        int id = w.Runtime.Profile.GetDonor(role);
                        int statId = expected[id];
                        var result = w.Base(role);
                        Check(result.level == 1 && result.exp == 0 && result.hp == 20 + statId && result.max_hp == result.hp,
                            "Incorrect level, HP or XP for " + role);
                        Check(result.noryoku.SequenceEqual(Enumerable.Range(0, 6).Select(i => (byte)(12 + statId + i))) &&
                            result.seicho_type.SequenceEqual(Enumerable.Range(0, 7).Select(i => (byte)((id + i) % 16))) &&
                            w.Runtime.ProxyFor(role)!.seicho_type.SequenceEqual(result.seicho_type),
                            "Starting stats or ongoing growth use the wrong fighter.");
                        Check(result.magic_point[0] == 0 && result.magic_point[1] == Math.Min(9, result.noryoku[4] / 8),
                            "The native MP calculation did not run on the final stats.");
                    }
                    var reserve = w.Base(CombatCatalog.NormalCombatIds.Last());
                    reserve.level = 12;
                    reserve.hp = 0;
                    reserve.exp = 280;
                    reserve.magic_point[1] = 0;
                    reserve.noryoku[0] += 9;
                    reserve.buki_data.level = 7;
                    string earned = AvatarNativeData.Fingerprint(reserve);
                    var saved = VarianceSave(w, randomStats ? '8' : '9');
                    var call = EnterSave();
                    try { InvokePatch(typeof(AvatarSaveCapturePatch), "Postfix", saved, true); }
                    finally { ExitSave(call); }
                    Check(!call.BindingFailed, "Could not bind fresh fighter records.");
                    object?[] load = { saved, null };
                    InvokePatch(typeof(AvatarSaveRestorePatch), "Prefix", load);
                    InvokePatch(typeof(AvatarSaveRestorePatch), "Postfix", true, load[1]);
                    Check(w.Runtime.IsActive && AvatarNativeData.Fingerprint(reserve) == earned &&
                        reserve.hp == 0 && reserve.level == 12 && reserve.magic_point[1] == 0 && reserve.buki_data.level == 7 &&
                        reads == 1 && ToranRecruitLoadout.Calls == 75, "A reserve or fallen fighter's earned progress was reset on reload.");
                }
                finally { GSD1.Default_c.Build = null; }
            });
        }
        Case("Legacy Open World campaigns preserve their donor levels and original equipment rules", () =>
        {
            var w = NewGrowthWorld(OpenWorldFeatures.None);
            w.Runtime.Discovery = new ToranCampaign(OpenWorldOptions.Legacy);
            int role = CombatCatalog.NormalCombatIds.First(id => w.Base(w.Runtime.Profile.GetDonor(id)).level > 1);
            var donor = w.Base(w.Runtime.Profile.GetDonor(role));
            var original = (donor.level, donor.max_hp, donor.exp);
            w.Ready();
            var fighter = w.Base(role);
            Check((fighter.level, fighter.max_hp, fighter.exp) == original && ToranRecruitLoadout.Calls == 0,
                "The new level-one initialization changed a legacy campaign.");
        });
        Case("A talisman campaign preserves the native-level donor permutation and substitutes its consumable", () =>
        {
            var w = NewGrowthWorld(OpenWorldFeatures.None);
            w.Runtime.Discovery = new ToranCampaign(OpenWorldOptions.Legacy)
            {
                Seals = new LiberationSealPlan("growth-fixture", false, SealTravel.Free, true)
            };
            int role = CombatCatalog.NormalCombatIds.First(id => w.Base(w.Runtime.Profile.GetDonor(id)).level > 1);
            var donor = w.Base(w.Runtime.Profile.GetDonor(role));
            donor.item[0].item_id = 73;
            donor.item[0].data = 1;
            donor.item_kazu = 1;
            var original = (donor.level, donor.max_hp, donor.exp);
            w.Ready();
            var fighter = w.Base(role);
            Check((fighter.level, fighter.max_hp, fighter.exp) == original && fighter.item[0].item_id == 72 &&
                fighter.item[0].data == 3 && ToranRecruitLoadout.Calls == 0, "Talisman sanitation replaced the donor transaction.");
        });
        Case("Failed initialization restores earlier fighters and their original native caches", () =>
        {
            var w = NewGrowthWorld(OpenWorldFeatures.RecruitStats);
            var before = CombatCatalog.NormalCombatIds.ToDictionary(id => id, id => AvatarNativeData.Fingerprint(w.Base(id)));
            GSD1.Default_c.Build = StartingTemplates;
            try
            {
                AvatarNativeData.FailCopyRoleOnce = CombatCatalog.NormalCombatIds[7];
                Check(!w.Runtime.EnsureProxy("failing native setter", true) && !w.Runtime.State.IsInitialized,
                    "A partial recruit permutation became active.");
                Check(before.All(pair => AvatarNativeData.Fingerprint(w.Base(pair.Key)) == pair.Value &&
                    w.Cache[pair.Key] == w.Originals[pair.Key]), "Fighter rollback left a partially initialized kit.");
            }
            finally { GSD1.Default_c.Build = null; }
        });
    }
}
