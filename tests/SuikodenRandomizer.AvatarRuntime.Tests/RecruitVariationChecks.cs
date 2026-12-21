extern alias GSD1;

using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

internal static partial class Program
{
    private static void RunRecruitVariationChecks()
    {
        const CampaignExtras extras = CampaignExtras.IndependentRecruitStats | CampaignExtras.ShuffleRecruitGrowth;
        static OpenWorldOptions Options(OpenWorldFeatures features, CampaignExtras flags) =>
            new(features, OpenWorldRecruitmentMode.Roster, 1, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses,
                EncounterVariety.None, sevenSealsV12: true, extras: flags);
        var ids = CombatCatalog.NormalCombatIds;
        Case("Independent attributes, growth and option isolation across 256 S1 seeds", () =>
        {
            Check(!Options(OpenWorldFeatures.None, extras).IndependentRecruitStats &&
                Options(OpenWorldFeatures.None, extras).ShuffleRecruitGrowth, "Growth and starting stats were coupled.");
            var profiles = Enumerable.Range(0, 7).Select(_ => new System.Collections.Generic.HashSet<int>()).ToArray();
            for (int i = 0; i < 256; i++)
            {
                string seed = "variation-" + i;
                var columns = RecruitVariation.Independent(seed, 1, ids);
                var replay = RecruitVariation.Independent(seed, 1, ids.Reverse().ToArray());
                var growth = RecruitVariation.Growth(seed, 1, ids);
                Check(growth.Values.Order().SequenceEqual(ids) &&
                    growth.OrderBy(p => p.Key).SequenceEqual(RecruitVariation.Growth(seed, 1, ids.Reverse().ToArray()).OrderBy(p => p.Key)),
                    "Growth dropped fighters or depended on meeting order.");
                for (int column = 0; column < 7; column++)
                {
                    var source = ids.Select(id => columns[id][column]);
                    Check(source.Order().SequenceEqual(ids) && source.SequenceEqual(ids.Select(id => replay[id][column])) &&
                        !source.SequenceEqual(ids.Select(id => growth[id])), "A column reused growth or lost an eligible fighter.");
                    profiles[column].Add(columns[2][column]);
                }
            }
            Check(profiles.All(s => s.Count > 55), "An attribute did not vary enough across seeds.");
        });

        foreach (bool include in new[] { false, true })
            Case($"S1 seeded protagonist stats with Tir in cast={include} survive save and reload", () =>
            {
                var w = EquipmentWorld(includeTir: include);
                var rules = new StoryRandomizerRules(OpenWorldFeatures.None, false, 1, 1, false,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Original,
                    extras: extras, shuffleHeroStats: true);
                w.Runtime.HeroRules = rules;
                w.Runtime.CampaignRules = rules.Options;
                var profile = w.Runtime.Profile;
                var roles = include ? profile.RoleIds.Where(profile.KeepsCanonicalLoadout).ToArray() : new[] { 8 };
                var before = roles.ToDictionary(id => id, id => AvatarNativeData.CloneBase(w.Base(id)));
                GSD1.Default_c.Build = StartingTemplates;
                try
                {
                    w.Ready();
                    foreach (int id in roles)
                    {
                        var plan = HeroStatPlan.Create(rules, profile.Seed, 1, id, include ? profile.GetDonor(id) : id, ids)!;
                        var previous = before[id];
                        var actual = w.Base(id);
                        Check(actual.buki_data.level == previous.buki_data.level && actual.item[0].data == previous.item[0].data &&
                            actual.level == previous.level && actual.max_hp == Math.Max(1, previous.max_hp -
                                SuikodenRandomizer.Core.Avatars.S1CombatTemplates.MaximumHp(id) +
                                SuikodenRandomizer.Core.Avatars.S1CombatTemplates.MaximumHp(plan.Starts[0])) &&
                            actual.seicho_type.SequenceEqual(w.Originals[plan.Growth].seicho_type) &&
                            Enumerable.Range(0, 6).All(i => actual.noryoku[i] == Math.Clamp(previous.noryoku[i] -
                                SuikodenRandomizer.Core.Avatars.S1CombatTemplates.Stat(id, i) +
                                SuikodenRandomizer.Core.Avatars.S1CombatTemplates.Stat(plan.Starts[i + 1], i), 0, 255)),
                            "Tir roll changed progression, gear or a stat source.");
                    }
                    w.Base(8).hp = 0;
                    w.Base(8).noryoku[2] = 209;
                    var save = VarianceSave(w, include ? 'b' : 'c');
                    WriteEquipmentCampaign(w, save);
                    w.Runtime.PrepareLoad(save);
                    w.Ready();
                    Check(w.Base(8).noryoku[2] == 209 && w.Base(8).hp == 0, "Loading rerolled Tir or revived him.");
                }
                finally { GSD1.Default_c.Build = null; }
            });

        Case("S1 recruit rolls preserve the Tir exchange templates and both story inventories", () =>
        {
            var w = EquipmentWorld(includeTir: true);
            w.Runtime.CampaignRules = Options(OpenWorldFeatures.RecruitItems | OpenWorldFeatures.RecruitStats,
                extras | CampaignExtras.ExpandedRecruitItems);
            w.Runtime.BeginNewGame();
            var protectedIds = w.Runtime.Profile.RoleIds.Where(w.Runtime.Profile.KeepsCanonicalLoadout).ToArray();
            Check(protectedIds.Length == 2, "Tir exchange needs a second party member.");
            var before = protectedIds.ToDictionary(id => id, id => AvatarNativeData.CloneBase(w.Base(id)));
            GSD1.Default_c.Build = StartingTemplates;
            try
            {
                w.Ready();
                SetVarianceParty(w, CombatCatalog.TirId, protectedIds.Single(id => id != CombatCatalog.TirId));
                w.Ready();
                foreach (int id in protectedIds) CheckTirCombat(w, id, before[id], true);
            }
            finally { GSD1.Default_c.Build = null; }
        });

        foreach (bool openWorld in new[] { true, false })
            foreach (var active in new[] { CampaignExtras.ShuffleRecruitGrowth, CampaignExtras.IndependentRecruitStats, extras })
                Case($"S1 {(openWorld ? "Seven Seals" : "Shuffle")} initializes {active} only once", () =>
                {
                    bool independent = active.HasFlag(CampaignExtras.IndependentRecruitStats);
                    bool growth = active.HasFlag(CampaignExtras.ShuffleRecruitGrowth);
                    var options = Options(independent ? OpenWorldFeatures.RecruitStats : OpenWorldFeatures.None, active);
                    var w = openWorld ? NewGrowthWorld(options.Features) : EquipmentWorld();
                    if (openWorld) w.Runtime.Discovery = new ToranCampaign(options);
                    else
                    {
                        w.Runtime.CampaignRules = options;
                        w.Runtime.BeginNewGame();
                        SetVarianceParty(w, CombatCatalog.TirId, 2);
                    }
                    var templates = StartingTemplates();
                    var native = templates.player_base.ToDictionary(row => row!.chara_no, row => row!);
                    int reads = 0;
                    GSD1.Default_c.Build = () => { reads++; return templates; };
                    try
                    {
                        foreach (int id in ids)
                            for (int column = 0; column < 6; column++)
                                w.Base(id).noryoku[column] = (byte)(native[id].noryoku[column] + 8);
                        string tir = AvatarNativeData.Fingerprint(w.Base(CombatCatalog.TirId));
                        w.Ready();
                        Check(AvatarNativeData.Fingerprint(w.Base(CombatCatalog.TirId)) == tir, "A variation changed Tir.");
                        var columns = RecruitVariation.Independent(w.Runtime.CampaignSeed, 1, ids);
                        var sources = RecruitVariation.Growth(w.Runtime.CampaignSeed, 1, ids);
                        foreach (int role in ids)
                        {
                            int id = w.Runtime.Profile.GetDonor(role);
                            var member = w.Base(role);
                            int Source(int index) => independent ? columns[id][index] : id;
                            Check(member.level == (openWorld ? 1 : 1 + id % 50) && member.exp == (openWorld ? 0 : id * 3) &&
                                member.max_hp == (openWorld ? 20 : 100) + Source(0) && member.hp == member.max_hp &&
                                Enumerable.Range(0, 6).All(i => member.noryoku[i] == (openWorld ? 12 : 20) + i + Source(i + 1)),
                                "Rolled attributes used the wrong donor, level or starting delta.");
                            var expected = growth ? native[sources[id]].seicho_type :
                                openWorld ? native[id].seicho_type : w.Originals[id].seicho_type;
                            Check(member.seicho_type.SequenceEqual(expected) && w.Runtime.ProxyFor(role)!.seicho_type.SequenceEqual(expected),
                                "Growth was applied to the wrong record.");
                        }
                        int reserve = ids.Last();
                        var fighter = w.Base(reserve);
                        GSD1.BattleBase.g1_level_up(fighter);
                        fighter.hp = 0;
                        fighter.magic_point[1] = 0;
                        fighter.buki_data.level = 14;
                        string earned = AvatarNativeData.Fingerprint(fighter);
                        var saved = VarianceSave(w, (char)((openWorld ? '0' : '4') + (int)active));
                        var call = EnterSave();
                        try { InvokePatch(typeof(AvatarSaveCapturePatch), "Postfix", saved, true); }
                        finally { ExitSave(call); }
                        Check(!call.BindingFailed, "The variation campaign was not saved.");
                        object?[] load = { saved, null };
                        InvokePatch(typeof(AvatarSaveRestorePatch), "Prefix", load);
                        InvokePatch(typeof(AvatarSaveRestorePatch), "Postfix", true, load[1]);
                        Check(w.Runtime.IsActive && reads == 1 && AvatarNativeData.Fingerprint(w.Base(reserve)) == earned &&
                            w.Runtime.ProxyFor(reserve)!.seicho_type.SequenceEqual(fighter.seicho_type),
                            "Growth, KO, MP or earned state was rerolled during reload.");
                    }
                    finally { GSD1.Default_c.Build = null; }
                });
    }
}
