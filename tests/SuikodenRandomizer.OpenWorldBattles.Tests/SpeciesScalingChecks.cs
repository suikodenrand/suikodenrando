using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    private static void CheckSpeciesScaling()
    {
        const string siren = "g_data_battle_00_monster_data_02";
        const string gide = "vac_map_28_battle_01_monster_data_00";
        ushort[] native = [260, 60, 20, 90, 160, 40];
        ushort[] boss = [500, 80, 120, 130, 410, 90];
        var normal = Profile(SevenSealsDifficulty.Original).Options;
        ushort[] Siren(int level) => ToranEncounterPlan.SpeciesStats(normal, "179", siren, 32, level, 250, native, false, false, null);
        Check(Siren(32).SequenceEqual(new ushort[] { 250, 260, 60, 20, 90, 160, 40 }) &&
            Siren(7)[5] == 35 && Siren(9)[5] == 45 && Siren(9)[1] == 73, "Siren identity, level or caster strength");
        Check(ToranEncounterPlan.SpeciesStats(normal, "179", gide, 60, 60, 8000, boss, false, true, 15)
            .SequenceEqual(new ushort[] { 8000, 500, 80, 120, 130, 410, 90 }), "Native boss at own level");
        Check(ToranEncounterPlan.MovePower(70, 25, 40, true, 1, 0x10) == 154 &&
            ToranEncounterPlan.MovePower(340, 56, 25, true, 1, 0x10) == 75 &&
            ToranEncounterPlan.MovePower(0, 30, 65, false, 2, 1) == 0, "S2 move growth");
        foreach (bool second in new[] { false, true })
            foreach (bool isBoss in new[] { false, true })
                foreach (var difficulty in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
                {
                    var options = Profile(difficulty, CampaignExtras.WiderStats).Options;
                    ushort[] source = second ? [340, 85, 100, 50, 62, 82, 0] : isBoss ? boss : native;
                    var before = source.ToArray();
                    ushort[] last = new ushort[source.Length + 1];
                    for (int level = 1; level <= 99; level++)
                    {
                        var stats = ToranEncounterPlan.SpeciesStats(options, "179", second ? "boss_gol_00" : isBoss ? gide : siren,
                            second ? 55 : isBoss ? 60 : 32, level, (ushort)(isBoss ? 8000 : 250), source, second, isBoss, 15);
                        Check(stats[0] is > 0 and <= 30000 && stats.Skip(1).All(v => v <= 999) &&
                            (!second || stats[^1] == 0) && stats.Zip(last).All(pair => pair.First >= pair.Second),
                            "Non-monotone or unsafe species growth");
                        last = stats;
                    }
                    Check(before.SequenceEqual(source), "Source mutation");
                }
        Console.WriteLine("PASS both game curves through levels 1-99, native zeros and stat limits. Siren Lv. 7 STR 57 MAG 35, Lv. 9 STR 73 MAG 45.");
        CheckGideReplay();
    }

    private static void CheckGideReplay()
    {
        const string dragon = "vb5g_map_01_battle_01", gide = "vac_map_28_battle_01", seed = "179";
        static VIL_BATTLE_SO Solo(string bank, MONSTER_DATA_SO actor) => new()
        {
            id = bank,
            monster_data = VarietyChecks.BossDefinitions(bank, actor),
            monster_party = new[] { Party(bank, unchecked((int)0xc0000000), [1, 0, 0, 0, 0, 0]) }
        };
        ToranCampaign.Current = null;
        var game = OldSrcBase.game_work = new();
        game.player_base = new PLAYER_BASE[] { new() { chara_no = 8, level = 15, hp = 128 } };
        game.party_data.chara_code = new(new byte[] { 8, 0, 0, 0, 0, 0 });
        var local = Actor(ToranEncounterPlan.BossActorId(dragon), 30, 3700, 2000);
        local.noryoku = new(new ushort[] { 175, 50, 35, 65, 130, 40 });
        var visitor = Actor(ToranEncounterPlan.BossActorId(gide), 60, 8000, 5000);
        visitor.noryoku = new(new ushort[] { 500, 80, 120, 130, 410, 90 });
        var source = game.battle_data.battle_ground = Solo(dragon, local);
        var incoming = Solo(gide, visitor);
        var folder = Directory.CreateTempSubdirectory("shuffle-dragon-");
        try
        {
            foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
            {
                var cfg = Profile(profile, CampaignExtras.MoreBosses | CampaignExtras.BossVariants | CampaignExtras.WiderStats,
                    features: OpenWorldFeatures.Bosses);
                string slot = profile.ToString();
                cfg.Store(folder.FullName, slot, "179-test", seed);
                string file = StoryRandomizerRules.BindingPath(folder.FullName, slot);
                var original = File.ReadAllBytes(file);
                var saved = StoryRandomizerRules.Load(folder.FullName, slot, "179-test", seed);
                AvatarRuntime.Current = new() { CampaignSeed = seed, CampaignRules = saved.Options, ActiveSlots = [0] };
                for (int i = 0; i < 2; i++)
                {
                    Check(!ToranDiscoveryBattles.Ready() && Addressables.LastKey == "gsd1-classic-battle-" + gide,
                        "Gide seed assignment changed " + Addressables.LastKey);
                    var lease = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                    lease.Result = incoming;
                    lease.IsDone = true;
                    lease.Status = AsyncOperationStatus.Succeeded;
                    Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.Ready(), "Gide entry");
                    var seen = game.battle_data.battle_ground.monster_data[0];
                    var stats = ToranEncounterPlan.SpeciesStats(saved.Options, seed, visitor.id, 60, 30, 8000, visitor.noryoku.ToArray(), false, true, 15);
                    var tier = ToranDiscoveryBattles.TierFor(1);
                    CheckGideList(seen, i);
                    CheckCombatLog(folder.FullName, seen, profile.ToString(), i);
                    Check(tier == ToranEncounterPlan.Tier.Veteran && seen.id == visitor.id && seen.level == 30 &&
                        seen.noryoku[0] == 172 && seen.noryoku[4] == 119 &&
                        seen.hp == ToranEncounterPlan.VariantStat(stats[0], tier, true, 30000) &&
                        seen.monster_function_index == 58 && seen.action_function_index[6] == 59 &&
                        seen.mochi_kin == ToranEncounterPlan.FirstVariantPotch(local.mochi_kin, tier) &&
                        visitor.noryoku[0] == 500 && visitor.noryoku[4] == 410 &&
                        local.noryoku[0] == 175 && local.hp == 3700, "Gide stats, tier, moves or rewards");
                    Console.WriteLine($"Seed 179 {profile} retry={i} Dragon -> {seen.id} {tier} L{seen.level} HP {seen.hp} STR {seen.noryoku[0]} MAG {seen.noryoku[4]}.");
                    ToranDiscoveryBattles.Release();
                    Check(game.battle_data.battle_ground == source && lease.Released, "Gide release");
                }
                Check(File.ReadAllBytes(file).SequenceEqual(original), "Save settings changed");
            }
        }
        finally { folder.Delete(true); }
    }
}
