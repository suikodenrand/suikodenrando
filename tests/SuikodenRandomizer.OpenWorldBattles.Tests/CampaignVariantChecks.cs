using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

internal static partial class Program
{
    private static StoryRandomizerRules Profile(SevenSealsDifficulty difficulty, CampaignExtras extras = CampaignExtras.None,
        bool cap = false, bool permanent = false, int xp = 1, int potch = 1, OpenWorldFeatures features = OpenWorldFeatures.None,
        bool scale = false) =>
        new(features, permanent, xp, potch, false, EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses,
            difficulty, cap, extras, scale);

    private static string MixedSeed(bool second, string bank, int row, string tough, string ordinary) =>
        Enumerable.Range(0, 1000).Select(i => "matched-" + i).First(seed =>
            ToranEncounterPlan.Variant(seed, second, bank, row, tough) == Tier.Elite &&
            ToranEncounterPlan.Variant(seed, second, bank, row, ordinary) == Tier.Ordinary);

    private static void CheckCampaignVariants()
    {
        CheckProfileBindings();
        CheckScriptedFormationWithMixing();
        CheckScriptedProfiles();
        CheckSecondBossTable();
        foreach (bool permanent in new[] { false, true })
        {
            foreach (bool cap in new[] { false, true })
            {
                CheckFirstVariantRewards(false, cap, permanent);
                CheckFirstVariantRewards(true, cap, permanent);
                CheckSecondVariantRewards(cap, permanent);
            }
        }
        CheckVariantLevelGap();
        Console.WriteLine("Both native enemy lists passed positioning, shared names, levels, selection, colour, pulse, death and stale row checks.");
        CheckProfileBounds();
        CheckEncounterPools();
        Check(ToranEncounterPlan.VariantExperience(100, 400, 200) == 113 &&
            ToranEncounterPlan.VariantExperience(100, 400, 0) == 100 &&
            ToranEncounterPlan.VariantExperience(int.MaxValue, 300, 600) == int.MaxValue &&
            ToranEncounterPlan.VariantExperience(0, 300, 600) == 0 &&
            ToranEncounterPlan.VariantPotch(-100, Tier.Elite, short.MaxValue) == -100 &&
            ToranEncounterPlan.VariantPotch(30000, Tier.Elite, short.MaxValue) == short.MaxValue &&
            ToranEncounterPlan.VariantStat(0, Tier.Elite, false, 999) == 0 &&
            ToranEncounterPlan.VariantRate(0, Tier.Elite) == 0 &&
            ToranEncounterPlan.VariantRate(5, Tier.Veteran) == 8 &&
            ToranEncounterPlan.VariantRate(10, Tier.Elite) == 10 &&
            ToranEncounterPlan.VariantRate(255, Tier.Elite) == 255, "Variant safety limits or weighted awards drifted.");
        CheckFirstPotchEncoding();
        Console.WriteLine("Cross-game variants passed: profiles, mixed KOs, Fortune, ceiling, XP and potch, shared art, drops, retry, cleanup, saved rules and Permanent Death.");
    }

    private static void CheckSecondBossTable()
    {
        var saved = (Gsd2Runtime.Current, OldSrcBase.game_work);
        try
        {
            foreach (string id in new[] { Gol, Dor, Wolf, Harpy, Rat })
                foreach (int mode in new[] { 0, 1, 2 })
                    foreach (Tier tier in Enum.GetValues<Tier>())
                    {
                        var game = OldSrcBase.game_work = new();
                        var system = game.sys_work;
                        var chapter = new BattleChapter();
                        var bank = system.battle_data = BossFixture(id);
                        system.yobi[0] = 1;
                        var local = bank.monster_data[1];
                        bank.monster_party[0].item_no = mode == 1 ? 8 : 0;
                        if (id != Rat) local.item_data[0].use_cnt = 0;
                        if (mode == 2)
                        {
                            local.item_data[0].item_no = 97;
                            local.item_data[0].use_cnt = 0x20;
                            local.item_prob[0] = 255;
                        }
                        var seed = Enumerable.Range(0, 1000).Select(i => $"orb-{i}").First(s =>
                            ToranEncounterPlan.Variant(s, true, id, 0, local.id) == tier);
                        Gsd2Runtime.Current = new()
                        {
                            IsAdmitted = true,
                            CampaignSeed = seed,
                            CampaignRules = Profile(SevenSealsDifficulty.Original, CampaignExtras.BossVariants).Options
                        };
                        Check(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.TierFor(1) == tier,
                            "S2 test boss was not prepared at its intended tier.");
                        var actor = system.battle_data!.monster_data[1];
                        var work = new BATTLE_WORK { monster_data = system.battle_data.monster_data };
                        var original = (actor.item_data, actor.item_prob);
                        for (int pass = 0; pass < 2; pass++)
                        {
                            Gsd2CampaignVictoryRewards.Prefix(work, out var scope);
                            bool bonus = mode == 0 && tier != Tier.Ordinary && id != Rat;
                            var expected = Gsd2EncounterPlan.BossOrb(seed, local.id, tier);
                            Check(bonus ? scope?.Count == 1 && expected ==
                                (actor.item_data[0].item_no, actor.item_data[0].use_cnt, actor.item_prob[0]) &&
                                local.item_data[0].item_no == 0 && local.item_prob[0] == 0 :
                                scope is null && original == (actor.item_data, actor.item_prob), "S2 boss reward override or alias drift.");
                            Gsd2CampaignVictoryRewards.Finalizer(scope);
                            Check(original == (actor.item_data, actor.item_prob), "S2 bonus table escaped the reward call.");
                        }
                        var foreign = BossFixture(id == Dor ? Gol : Dor);
                        foreign.monster_data[1].item_data[0].use_cnt = 0;
                        work.monster_data = foreign.monster_data;
                        Gsd2CampaignVictoryRewards.Prefix(work, out var unrelated);
                        Check(unrelated is null && Gsd2StoryEncounters.RewardTier(1, new() { id = actor.id }) == tier,
                            "S2 applied an orb to a foreign table or lost the tier on a native copy.");
                        Gsd2StoryEncounters.Release(chapter);
                    }
        }
        finally
        {
            Gsd2StoryEncounters.Release();
            (Gsd2Runtime.Current, OldSrcBase.game_work) = saved;
        }
    }

    private static void CheckFirstPotchEncoding()
    {
        static int Native(int raw) => (raw & 1) == 1 ? raw / 10 * 100 : raw;
        foreach (var (raw, veteran, elite) in new[]
        {
            (0, 0, 0), (10, 16, 20), (70, 106, 140), (150, 226, 300), (250, 376, 500),
            (550, 826, 1100), (3392, 5088, 6784), (7001, 105000, 140000), (10001, 150000, 200000),
            (20000, 30000, 40000), (32761, 327600, 327600)
        })
        {
            Check(ToranEncounterPlan.FirstVariantPotch(raw, Tier.Ordinary) == raw &&
                Native(ToranEncounterPlan.FirstVariantPotch(raw, Tier.Veteran)) == veteran &&
                Native(ToranEncounterPlan.FirstVariantPotch(raw, Tier.Elite)) == elite, "S1 encoded potch mismatch at " + raw);
        }
        for (int raw = 0; raw <= short.MaxValue; raw++)
        {
            int normal = Native(raw);
            int veteran = Native(ToranEncounterPlan.FirstVariantPotch(raw, Tier.Veteran));
            int elite = Native(ToranEncounterPlan.FirstVariantPotch(raw, Tier.Elite));
            Check(veteran >= normal && elite >= veteran && veteran <= normal * 3 / 2 + 99 &&
                elite <= normal * 2 + 99, "S1 coin scaling crossed native limits.");
        }
        Check(ToranEncounterPlan.VariantPotch(70, Tier.Veteran, ushort.MaxValue) == 105,
            "S2 uses literal potch even for an odd award.");
    }

    private static void CheckScriptedProfiles()
    {
        var previousGame = OldSrcBase.game_work;
        var previousAvatar = AvatarRuntime.Current;
        var previousRun = ToranCampaign.Current;
        ToranCampaign.Current = null;
        var game = OldSrcBase.game_work = new();
        var runtime = AvatarRuntime.Current = new() { ActiveSlots = [0], CampaignSeed = "phase-test" };
        game.party_data.chara_code = new(new byte[] { 8, 0, 0, 0, 0, 0 });
        var hero = new PLAYER_BASE { chara_no = 8, hp = 1 };
        game.player_base = new[] { hero };
        try
        {
            foreach (var (id, forms, controller, level, hp, callbacks) in new (string, int, int, byte, ushort, short[])[]
            {
                ("ve3_map_20_battle_01", 1, 685, 55, 7500, [684, 0, 0, 0, 0, 0, 0]),
                ("vf2_map_09_battle_01", 2, 821, 60, 5000, [0, 0, 818, 819, 820, 0, 0]),
                ("vzv_map_00_battle_00", 3, 1050, 75, 10000, [1045, 1046, 1047, 1048, 1049, 0, 0])
            })
            {
                var party = Party(id + "_monster_party_00", -1073741824, forms == 3 ? [1, 1, 1, 0, 0, 0] : [1, 0, 0, 0, 0, 0]);
                party.data.function_index = (short[])callbacks.Clone();
                party.item_no = 0;
                var actors = Enumerable.Range(0, forms).Select(i =>
                {
                    var actor = Actor(id + "_monster_data_0" + i, level, hp, 2000);
                    actor.monster_function_index = controller;
                    actor.seishitsu_flg = (ushort)(forms == 1 ? 0xc004 : 0x4000);
                    short[] tail = forms == 1 ? [686, 687, 688, 689] : forms == 3 ? [] :
                        i == 0 ? [822, 823, 824] : [822, 823, 824, 1107];
                    actor.action_function_index = new(new short[8].Concat(tail).ToArray());
                    return actor;
                }).ToArray();
                var bank = game.battle_data.battle_ground = new() { id = id, monster_party = new[] { party }, monster_data = actors };
                var features = OpenWorldFeatures.Bosses | OpenWorldFeatures.BossStats;
                foreach (var rules in Enum.GetValues<SevenSealsDifficulty>().Select(d => Profile(d,
                    CampaignExtras.MoreBosses | CampaignExtras.BossVariants, features: features)).Append(
                        new(features, false, 1, 1, false, EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses)))
                {
                    var options = runtime.CampaignRules = rules.Options;
                    foreach (int median in new[] { 60, 61, 75, 99, 61 })
                    {
                        hero.level = median;
                        Check(ToranDiscoveryBattles.Ready(), id + " tried to replace a scripted opponent.");
                        var active = game.battle_data.battle_ground;
                        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == active &&
                            active.monster_party[0] == party && party.data.function_index.ToArray().SequenceEqual(callbacks),
                            "A scripted party or its phase callbacks changed.");
                        for (int i = 0; i < forms; i++)
                        {
                            var source = actors[i];
                            var actual = active.monster_data[i];
                            ushort[] basis = [hp, .. source.noryoku.ToArray()];
                            var expected = options.UsesProfileStats
                                ? ToranEncounterPlan.CampaignStrength(options, runtime.CampaignSeed, source.id, level,
                                    basis, 0, options.BossDifficulty, median, false, 0)
                                : new ToranEncounterPlan.Strength(level, basis);
                            Check(actual.hp == expected.Stats[0] && actual.level == expected.Level &&
                                actual.noryoku.ToArray().SequenceEqual(expected.Stats.Skip(1)) &&
                                actual.seishitsu_flg == source.seishitsu_flg && actual.ArtAndAi == source.ArtAndAi &&
                                actual.monster_function_index == controller && actual.item == source.item && actual.mochi_kin == 2000 &&
                                ToranDiscoveryBattles.TierFor(i + 1) == Tier.Ordinary && source.hp == hp && source.level == level,
                                source.id + " drifted from its profile or lost the original script, reward or trait.");
                        }
                        ToranDiscoveryBattles.Release();
                        Check(game.battle_data.battle_ground == bank, "A scripted boss leaked into a retry.");
                    }
                }
                runtime.CampaignRules = Profile(SevenSealsDifficulty.Expert, features: features).Options;
                for (int fault = 0; fault < 4; fault++)
                {
                    if (fault == 0) party.data.function_index[2]++;
                    if (fault == 1) actors[^1].monster_function_index++;
                    if (fault == 2) actors[^1].action_function_index[0]++;
                    if (fault == 3) party.monster_code[1]++;
                    Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == bank,
                        "An unverified script variant inherited a profile.");
                    ToranDiscoveryBattles.Release();
                    party.data.function_index[2] = callbacks[2];
                    actors[^1].monster_function_index = controller;
                    actors[^1].action_function_index[0] = 0;
                }
            }
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            OldSrcBase.game_work = previousGame;
            AvatarRuntime.Current = previousAvatar;
            ToranCampaign.Current = previousRun;
        }
    }

    private static void CheckScriptedFormationWithMixing()
    {
        // Three native map rows have the ordinary battle flag and nonzero callbacks.
        // A drop override still prepares the original battle, even with no donor.
        foreach (string id in new[] { "vg2_map_00_battle_00", "vg2_map_01_battle_00", "vs1_map_02_battle_00" })
        {
            var game = OldSrcBase.game_work = new();
            game.war_no = id.StartsWith("vs1", StringComparison.Ordinal) ? 6 : 0;
            short[] callbacks = game.war_no == 0 ? [0, 0, 893, 894, 895, 0, 0] : [0, 0, 1008, 1009, 1010, 0, 0];
            var original = Party(id, 100, [1, 0, 0, 0, 0, 0]);
            original.data.function_index = callbacks;
            var actor = Actor(id + "_monster_data_00", 22, 240, 57);
            actor.item = new(new byte[] { 1, 5, 0, 0, 0, 0 });
            var bank = game.battle_data.battle_ground = new()
            {
                id = id,
                monster_data = new[] { actor },
                monster_party = Enumerable.Repeat(original, game.war_no + 1).ToArray()
            };
            ToranCampaign.Current = null;
            AvatarRuntime.Current = new()
            {
                CampaignSeed = "130",
                CampaignRules = Profile(SevenSealsDifficulty.Expert, CampaignExtras.MixedFormations | CampaignExtras.EnemyVariants,
                    features: OpenWorldFeatures.Enemies | OpenWorldFeatures.EnemyDrops).Options
            };
            Check(ToranDiscoveryBattles.Ready(), "Scripted native row attempted to load a donor.");
            var applied = game.battle_data.battle_ground;
            Check(applied.monster_party[game.war_no] == original && original.data.function_index.ToArray().SequenceEqual(callbacks) &&
                applied.monster_data[0].hp == 240 && applied.monster_data[0].item[0] != 1 && actor.item[0] == 1 &&
                ToranDiscoveryBattles.TierFor(1) == Tier.Ordinary, "Mixed groups suppressed original callbacks, drops or actor ownership.");
            ToranDiscoveryBattles.Release();
            Check(game.battle_data.battle_ground == bank, "Scripted formation remained overridden.");
            AvatarRuntime.Current = null;
        }
    }

    private static void CheckProfileBindings()
    {
        var root = Directory.CreateTempSubdirectory("sod-bind-");
        try
        {
            const string seed = "f9f93352a2";
            var rules = new[] {
                new StoryRandomizerRules(OpenWorldFeatures.Enemies, false, 2, 3, true),
                new StoryRandomizerRules(OpenWorldFeatures.EnemyStats, true, 1, 1, false,
                    EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses),
                Profile(SevenSealsDifficulty.Original),
                Profile(SevenSealsDifficulty.Original, scale: true),
                Profile(SevenSealsDifficulty.Expert, (CampaignExtras)255, true, true, 3, 4),
                Profile(SevenSealsDifficulty.Hard, OpenWorldOptions.ReadExtras(k => k == "EnemyVariants")),
                Profile(SevenSealsDifficulty.Original, CampaignExtras.VariantAbilities | CampaignExtras.BossVariants),
                Profile(SevenSealsDifficulty.Custom, CampaignExtras.EnemyVariants, features: OpenWorldFeatures.BossStats)
            };
            for (int n = 0; n < rules.Length; n++)
            {
                string id = "fixture" + n;
                var expected = rules[n];
                expected.Store(root.FullName, id, "fixture", seed);
                string path = StoryRandomizerRules.BindingPath(root.FullName, id);
                byte[] original = File.ReadAllBytes(path);
                var restored = StoryRandomizerRules.Load(root.FullName, id, "fixture", seed);
                restored.Store(root.FullName, id, "fixture", seed);
                Check(File.ReadAllBytes(path).SequenceEqual(original) &&
                    restored.Options.StoryProfiles == (n >= 2) && restored.Options.Difficulty == expected.Options.Difficulty &&
                    restored.Options.EndgameBossScaling == expected.Options.EndgameBossScaling &&
                    restored.Options.Extras == expected.Options.Extras && restored.Options.GraduatedExperience == expected.Options.GraduatedExperience &&
                    restored.Options.Features == expected.Options.Features && restored.PermanentLosses == expected.PermanentLosses &&
                    restored.Options.ExperienceMultiplier == expected.Options.ExperienceMultiplier &&
                    restored.Options.PotchMultiplier == expected.Options.PotchMultiplier && restored.ShuffleChests == expected.ShuffleChests &&
                    !restored.ForParty(false, false).Options.StoryProfiles &&
                    restored.ForParty(false, false).Options.Extras == CampaignExtras.None,
                    "Saved Shuffle settings migrated on reload or leaked into fixed-party mode.");
                if (expected.Options.StoryProfiles)
                {
                    string[] legacy = File.ReadAllLines(path);
                    Check(legacy[0] == "story-rules-v4", "Expected an explicit scaling field.");
                    legacy[0] = "story-rules-v3";
                    legacy[4] = legacy[4][..^2];
                    File.WriteAllLines(path, legacy);
                    var old = File.ReadAllBytes(path);
                    var prior = StoryRandomizerRules.Load(root.FullName, id, "fixture", seed);
                    prior.Store(root.FullName, id, "fixture", seed);
                    Check(prior.Options.ScalesEndgameBosses == (prior.Options.Difficulty != SevenSealsDifficulty.Custom)
                        && old.SequenceEqual(File.ReadAllBytes(path)), "Older Shuffle campaign changed during reload.");
                }
                try
                {
                    StoryRandomizerRules.Load(root.FullName, id, "different fingerprint", seed);
                    throw new InvalidOperationException("A different snapshot accepted this save's profile.");
                }
                catch (InvalidDataException) { }
            }
            Check(!StoryRandomizerRules.Load(root.FullName, "missing", "fixture", seed).Options.StoryProfiles,
                "Unbound legacy saves should keep original settings.");
        }
        finally { root.Delete(true); }
    }

    private static void CheckFirstVariantRewards(bool world, bool cap, bool permanent)
    {
        const string area = "vad_map_00_battle_00";
        var game = OldSrcBase.game_work = new();
        var hero = new PLAYER_BASE { chara_no = CombatCatalog.TirId, level = 10, hp = 100 };
        game.party_data.chara_code = new(new byte[] { CombatCatalog.TirId, 0, 0, 0, 0, 0 });
        game.player_base = new[] { hero };
        var elite = Actor(area + "_monster_data_00", 25, 1000, 40);
        var stock = Actor(area + "_monster_data_01", 24, 1000, 40);
        elite.item = new(new byte[] { 1, 5, 2, 255, 0, 5 });
        stock.opd_data = elite.opd_data;
        string seed = MixedSeed(false, area, 0, elite.id, stock.id);
        var formation = Party("mixed", 100, [1, 2, 0, 0, 0, 0]);
        var bank = game.battle_data.battle_ground = new()
        {
            id = area,
            monster_data = new[] { elite, stock },
            monster_party = new[] { formation }
        };
        ToranCampaign.Current = world ? new() { Seals = new(seed, false, SealTravel.Progressive) } : null;
        var run = AvatarRuntime.Current = new() { ActiveSlots = [0], CampaignSeed = seed };
        run.CampaignRules = world
            ? new(OpenWorldFeatures.None, permanent ? OpenWorldRecruitmentMode.Nuzlocke : OpenWorldRecruitmentMode.Roster,
                2, 3, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
                difficulty: SevenSealsDifficulty.Original, sevenSealsV12: true, graduatedExperience: cap, extras: CampaignExtras.EnemyVariants)
            : Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants, cap, permanent, 2, 3).Options;
        for (int retry = 0; retry < 2; retry++)
        {
            Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.Ready(), "S1 tier requested an unexpected donor.");
            var applied = game.battle_data.battle_ground;
            var result = applied.monster_data[0];
            Check(result is { level: 25, hp: 1500, mochi_kin: 80 } && result.noryoku[0] == elite.noryoku[0] &&
                result.item.ToArray().SequenceEqual(new byte[] { 1, 10, 2, 255, 0, 5 }) && applied.monster_data[1].hp == 1000 &&
                applied.monster_data[1].mochi_kin == 40 && elite.item[1] == 5 && elite.hp == 1000 &&
                applied.monster_party[0] == formation && applied.monster_party[0].item_no == 7,
                $"S1 variant changed original assets, the wrong enemy, or a protected reward (world={world}).");
            var views = Enumerable.Range(0, 5).Select(_ => new ActorView { chara_id = 1 }).ToArray();
            foreach (var view in views) view.anime_sp.opd_data = stock.opd_data;
            views[4].chara_id = 2;
            var fight = BattleBase.battle_work = new()
            {
                player_kazu = 2,
                monster_kazu = 2,
                b_chara = views,
                p_battle_data = new P_BATTLE_DATA[] { new(), new(), new() },
                monster_data_table = new MONSTER_DATA[] { new() { level = 25 }, new() { level = 24 } }
            };
            fight.p_battle_data[1].player_data.player_base = new() { level = 10, monsyo_data = new() { monsyo_id = 22 } };
            fight.p_battle_data[2].player_data.player_base.level = 10;
            ToranDiscoveryBattles.DrawEnemyColors();
            ToranDiscoveryBattles.DrawEnemyColors();
            Check(views[3].anime_sp.opd_sprite.Last == ToranDiscoveryBattles.Highlight(views[3].anime_sp.color, Tier.Elite, UnityEngine.Time.realtimeSinceStartupAsDouble) &&
                views[1].anime_sp.opd_sprite.Last == default && views[4].anime_sp.opd_sprite.Last == default,
                "S1 elite palette leaked to shared art or tinted a player.");
            CheckFirstList(fight);
            BattleBase.g1_exp_table = new(30);
            BattleBase.g1_exp_table[29] = 6000;
            BattleBase.g1_exp_table[28] = 2000;
            BattleBase.monster_yattuke_flg = new(new[] { true, true });
            for (int recalc = 0; recalc < 2; recalc++)
            {
                BattleBase.exit_work = new() { exp = new[] { 77, 16000, 0, 96 }, monster_okane = 120 };
                S1CampaignExperience.Postfix();
                S1CampaignPotch.Postfix();
                Check(BattleBase.exit_work.exp!.ToArray().SequenceEqual(new[] { 77, cap ? 11000 : 44000, 0, 96 }) &&
                    BattleBase.exit_work.monster_okane == 360, "S1 weighted XP, cap, Fortune, KO or potch applied twice.");
            }
            BattleBase.monster_yattuke_flg[0] = false;
            BattleBase.exit_work!.exp = new[] { 0, 4000, 0 };
            S1CampaignExperience.Postfix();
            Check(BattleBase.exit_work.exp[1] == 8000, "Uncredited elite earned S1 XP.");
            ToranDiscoveryBattles.Release();
            Check(game.battle_data.battle_ground == bank && ToranDiscoveryBattles.TierFor(1) == Tier.Ordinary,
                "S1 variant leaked after release.");
        }
        if (world)
        {
            bank.id = "a_data_battle_00";
            run.CampaignSeed = MixedSeed(false, bank.id, 0, elite.id, stock.id);
            Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.TierFor(1) == Tier.Ordinary &&
                game.battle_data.battle_ground.monster_data[0].hp == 1000, "Elite tier leaked into Seven Seals training.");
            ToranDiscoveryBattles.Release();
        }
        BattleBase.g1_exp_table = null;
        BattleBase.battle_work = null;
        BattleBase.exit_work = null;
        AvatarRuntime.Current = null;
        ToranCampaign.Current = null;
    }

    private static void CheckSecondVariantRewards(bool cap, bool permanent)
    {
        var game = OldSrcBase.game_work = new();
        var chapter = new BattleChapter();
        var system = game.sys_work;
        game.party_data.party_cha_no = new(new[] { 1, 2, 0, 0, 0, 0 });
        game.chara_data.c_varia_dat = new C_VARIA_DAT[]
        {
            new(), new() { level = 10, now_hp = 50 }, new() { level = 10, now_hp = 50 }
        };
        var elite = new MONSTER_DATA
        {
            id = "va11_00_00",
            level = 25,
            hp = 1000,
            mochi_kin = 40,
            para = new(new ushort[] { 107, 113, 100, 101, 102, 103, 104 }),
            item_data = new PARTY_ITEM[] { new() { item_no = 2, use_cnt = 2 }, new() { item_no = 14, use_cnt = 4 }, new() },
            item_prob = new(new byte[] { 5, 255, 5 })
        };
        var stock = new MONSTER_DATA { id = "va11_00_01", level = 24, hp = 1000, mochi_kin = 40, opd_data = elite.opd_data };
        const string area = "va11_00";
        string seed = MixedSeed(true, area, 9, elite.id, stock.id);
        var formation = new MONSTER_PARTY_DATA
        {
            monster_kazu = 5,
            monster_code = new(new sbyte[] { 1, 1, 1, 2, 0, 2 }),
            item_no = 7
        };
        system.yobi[0] = 10;
        var bank = system.battle_data = new BATTLE_DATA
        {
            id = area,
            monster_data = new[] { null!, elite, stock },
            monster_party = Enumerable.Repeat(formation, 10).ToArray()
        };
        var run = Gsd2Runtime.Current = new()
        {
            IsAdmitted = true,
            CampaignSeed = seed,
            CampaignRules = Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants, cap, permanent, 2, 3).Options
        };
        for (int retry = 0; retry < 2; retry++)
        {
            Check(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.Ready(chapter) && system.yobi[0] == 10,
                "S2 tier changed the selected formation or tried to load a donor.");
            var applied = system.battle_data!;
            var result = applied.monster_data[1];
            Check(result is { level: 25, hp: 1500, mochi_kin: 80 } && result.para[0] == 107 && result.para[1] == 113 &&
                result.para[2] == 120 && applied.monster_data[2] == stock && elite.hp == 1000 &&
                applied.monster_party[9] == formation && applied.monster_party[9].item_no == 7,
                "S2 variant affected the wrong enemy, their attacks, or a protected reward.");
            var views = Enumerable.Range(0, 4).Select(_ => new ActorView { chara_id = 1, anime_xyz = new() }).ToArray();
            foreach (var view in views) view.anime_xyz!.anime_sp.opd_data = elite.opd_data;
            views[3].chara_id = 2;
            var fight = new BATTLE_WORK
            {
                player_kazu = 2,
                pm_kazu = 4,
                b_chara = views,
                pm_data = views.Select(view => new PM_DATA { chara_id = view.chara_id }).ToArray(),
                c_varia_dat = new C_VARIA_DAT[] { new() { level = 10 }, new() { level = 10 } },
                dead_monster = 2,
                dead_monster_data = new MONSTER_DEAD_DATA[] { new() { chara_id = 1 }, new() { chara_id = 2 } },
                monster_data = applied.monster_data
            };
            var manager = new BattleManager { battle_work = fight, exp_table = new(30) };
            manager.exp_table[29] = 6000;
            manager.exp_table[28] = 2000;
            CheckSecondList(manager);
            Gsd2StoryEncounters.Draw(manager);
            Gsd2StoryEncounters.Draw(manager);
            Check(views[2].anime_xyz!.anime_sp.opdSprite.Last == ToranDiscoveryBattles.Highlight(views[2].anime_xyz!.anime_sp.color, Tier.Elite, UnityEngine.Time.realtimeSinceStartupAsDouble) &&
                views[1].anime_xyz!.anime_sp.opdSprite.Last == default && views[3].anime_xyz!.anime_sp.opdSprite.Last == default,
                "S2 elite palette leaked to shared art or tinted a player.");
            for (int recalc = 0; recalc < 2; recalc++)
            {
                fight.exit_work = new() { exp = new[] { 16000, 0 }, nokori_player_kazu = 1, monster_okane = 120 };
                Gsd2CampaignExperience.Postfix(fight, manager);
                Gsd2CampaignVictoryRewards.Prefix(fight, out var scope);
                Check(scope?.Count == 1 && result.item_prob.ToArray().SequenceEqual(new byte[] { 10, 255, 5 }) &&
                    result.item_data == elite.item_data && elite.item_prob[0] == 5, "S2 rare bonus changed protected slots or native definitions.");
                Gsd2CampaignVictoryRewards.Postfix(fight);
                Gsd2CampaignVictoryRewards.Finalizer(scope);
                Check(result.item_prob == elite.item_prob && fight.exit_work.exp!.ToArray().SequenceEqual(new[] { cap ? 11000 : 44000, 0 }) &&
                    fight.exit_work.monster_okane == 360, "S2 repeated result lost drop restoration, weighted XP, cap, Fortune, KO or potch.");
            }
            fight.dead_monster_data[0].chara_id = 2;
            fight.dead_monster = 1;
            fight.exit_work!.exp = new[] { 4000, 0 };
            Gsd2CampaignExperience.Postfix(fight, manager);
            Check(fight.exit_work.exp[0] == 8000, "Uncredited elite earned S2 XP.");
            fight.monster_data = new MONSTER_DATA[] { null!, new() { id = "foreign", level = result.level } };
            fight.dead_monster_data[0].chara_id = 1;
            fight.exit_work.exp = new[] { 100, 0 };
            Gsd2CampaignExperience.Postfix(fight, manager);
            Check(fight.exit_work.exp[0] == 200, "A different actor at the active elite code inherited the bonus.");
            fight.monster_data = applied.monster_data;
            fight.dead_monster_data[0].chara_id = 200;
            fight.exit_work.exp = new[] { 4321, 0 };
            Gsd2CampaignExperience.Postfix(fight, manager);
            Check(fight.exit_work.exp[0] == 8642, "Malformed kill credit produced a bonus.");
            run.IsAdmitted = false;
            Check(Gsd2StoryEncounters.TierFor(1) == Tier.Ordinary, "S2 variant stayed active after leaving the campaign.");
            run.IsAdmitted = true;
            Gsd2StoryEncounters.Release(chapter);
            Check(system.battle_data == bank && Gsd2StoryEncounters.TierFor(1) == Tier.Ordinary,
                "S2 variant leaked after release.");
        }
        Gsd2Runtime.Current = null;
    }

    private static void CheckProfileBounds()
    {
        const string bank = "vb5g_map_01_battle_01";
        ushort[] native = [3700, 175, 50, 35, 65, 130, 40];
        ushort[] attributes = [175, 130, 35, 50, 65, 130, 40];
        foreach (bool enabled in new[] { false, true })
        {
            var story = Profile(SevenSealsDifficulty.Original, scale: enabled).Options;
            Check(ToranEncounterPlan.VaryStats(story, false, bank) == enabled &&
                !ToranEncounterPlan.VaryStats(story, true, "ordinary"), "S1 Original changed a native encounter.");
            foreach (int median in new[] { 60, 61, 99 })
            {
                var one = ToranEncounterPlan.CampaignStrength(story, "179", bank + "_monster_data_00", 30, native,
                    0, story.BossDifficulty, median, false, 0);
                var two = ToranEncounterPlan.SecondProfile(story, "179", "boss_gol_00", 30, 3700, attributes, true, median);
                var enemy = ToranEncounterPlan.SecondProfile(story, "179", "ordinary", 30, 3700, attributes, false, median);
                int target = enabled && median > 60 ? median : 30;
                Check(one.Level == target && two.Level == target && enemy.Level == 30 && enemy.Stats.Skip(1).SequenceEqual(attributes),
                    "Shuffle boss scaling did not honor its switch or affected a regular enemy.");
                Check(target == 30 ? one.Stats.SequenceEqual(native) && two.Stats.SequenceEqual(enemy.Stats)
                    : one.Stats[0] > native[0] && two.Stats[0] > native[0] && one.Stats[1] == 175 && one.Stats[5] == 130 &&
                        two.Stats[1] == 175 && two.Stats[2] == 130, "Original boss stats changed outside the requested growth.");
            }
        }

        foreach (var difficulty in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
            foreach (bool boss in new[] { false, true })
                foreach (bool wider in new[] { false, true })
                {
                    var options = Profile(difficulty, wider ? CampaignExtras.WiderStats : CampaignExtras.None, scale: true).Options;
                    var range = EncounterDifficulty.ProfilePercent(difficulty, boss, wider);
                    string actor = boss ? "vc6_map_13_battle_01_monster_data_00" : "ordinary";
                    for (int n = 0; n < 128; n++)
                    {
                        string seed = "checkpoint-" + n;
                        var first = ToranEncounterPlan.CampaignStrength(options, seed, actor, 12, [1000, 19, 100, 100, 100, 101, 100],
                            0, null, 60, false, 0);
                        var second = ToranEncounterPlan.SecondProfile(options, seed, actor, 12, 1000, [19, 101, 100, 100, 100, 100, 100], boss, 60);
                        foreach (var stats in new[] { first.Stats, second.Stats })
                            Check(stats[0] >= range.Minimum * 10 && stats[0] <= range.Maximum * 10 &&
                                stats[3] >= range.Minimum && stats[3] <= range.Maximum, "Preset percentages escaped stat bounds.");
                        Check(first.Level == 12 && second.Level == 12 && first.Stats[1] == 19 && first.Stats[5] == 101 &&
                            second.Stats[1] == 19 && second.Stats[2] == 101, "Profile changed a native attack or level.");
                        var later = ToranEncounterPlan.SecondProfile(options, seed, actor, 75, 29999, [10, 20, 0, 0, 100, 100, 100], boss, 61);
                        Check(later.Level == (boss ? 76 : 75) && later.Stats[0] <= short.MaxValue && later.Stats[3] == 0 &&
                            later.Stats[1] == 10 && later.Stats[2] == 20, "S2 signed HP limit, boss lead, sentinel or attack changed.");
                    }
                }
    }

    private static void CheckEncounterPools()
    {
        Check(ToranEncounterPlan.CompatibleShape("3", "12", true) && !ToranEncounterPlan.CompatibleShape("3", "12", false) &&
            !ToranEncounterPlan.CompatibleShape("3", "22", true) && !ToranEncounterPlan.CompatibleShape("-", "-", true),
            "Mixed formations ignored party size or an excluded formation.");
        var local = ToranEncounterPlan.Layout([1, 2, 2, 3, 0, 0]);
        var donor = ToranEncounterPlan.Layout([2, 0, 2, 2, 0, 2]);
        Check(ToranEncounterPlan.SourceSlot(local, donor, 1) == 1 && ToranEncounterPlan.SourceSlot(local, donor, 0) == -1,
            "Mixed encounter incorrectly mapped a secondary actor.");
        int mixed = 0;
        for (int i = 0; i < 1024; i++)
        {
            string seed = "pool-" + i;
            var pool = Gsd2EncounterPlan.ExpandedBossBanks;
            var donors = pool.Select(bank => Gsd2EncounterPlan.Boss(seed, bank, true).Bank).ToArray();
            Check(donors.Distinct().Count() == pool.Length && donors.All(pool.Contains) &&
                !pool.Where((bank, n) => bank == donors[n]).Any() && donors[^1] is "boss_hap1" or "boss_rat" &&
                pool[Array.IndexOf(donors, Gsd2EncounterPlan.AdditionalBoss)] is "boss_hap1" or "boss_rat",
                "S2 expanded pool repeated a boss or used an incompatible phase.");
            var choice = Gsd2EncounterPlan.Regular(seed, "va11_00", "va11_00_00", 0, "3", true)!.Value;
            if (!Gsd2EncounterPlan.MatchesRegularRow(choice.Bank, choice.Row, "3")) mixed++;
        }
        Check(mixed is > 30 and < 1000, "Mixed formations never changed shape or omitted compatible matchups.");
    }
}
