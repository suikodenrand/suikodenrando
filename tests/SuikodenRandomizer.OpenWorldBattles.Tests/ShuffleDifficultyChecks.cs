using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Program
{
    private static void CheckShuffleDifficulty()
    {
        var zero = new EncounterRange(0, 0);
        var low = new EncounterDifficulty(false, new(1, 1), new(65, 65), zero, zero);
        var high = new EncounterDifficulty(false, new(99, 99), new(255, 255), zero, zero);
        var adaptive = new EncounterDifficulty(true, new(1, 99), new(65, 255), zero, zero);
        OpenWorldOptions Rules(OpenWorldFeatures flags, EncounterDifficulty enemies, EncounterDifficulty bosses) =>
            new StoryRandomizerRules(flags, true, 1, 1, false, enemies, bosses).Options;

        var replay = ToranEncounterPlan.StoryRoll("bound seed", "native slot", secondGame: false);
        Check(replay.SequenceEqual(ToranEncounterPlan.StoryRoll("bound seed", "native slot", secondGame: false)) &&
            !replay.SequenceEqual(ToranEncounterPlan.StoryRoll("bound seed", "native slot", secondGame: true)),
            "Shuffle difficulty lost deterministic replay or shared a random stream across games.");

        for (int i = 0; i < 256; i++)
        {
            byte roll = (byte)i;
            Check(ToranEncounterPlan.StoryLevel(low, 70, 50, false, roll) == 1 &&
                ToranEncounterPlan.StoryLevel(high, 1, 3, true, roll) == 99 &&
                ToranEncounterPlan.StoryLevel(adaptive, 44, 10, false, roll) == 44 &&
                ToranEncounterPlan.StoryLevel(EncounterDifficulty.StoryEnemies, 88, 10, false, roll) is >= 7 and <= 13 &&
                ToranEncounterPlan.StoryLevel(EncounterDifficulty.StoryBosses, 1, 50, true, roll) is >= 48 and <= 52,
                "Story level ranges, native anchors or the adaptive intersection drifted.");
        }
        Check(ToranEncounterPlan.StoryStat(100, low.Stat, 0) == 65 &&
            ToranEncounterPlan.StoryStat(100, high.Stat, 255) == 255 &&
            ToranEncounterPlan.StoryStat(20000, high.Stat, 0, hp: true) == 30000 &&
            ToranEncounterPlan.StoryStat(600, high.Stat, 0) == 999 &&
            ToranEncounterPlan.StoryStat(0, high.Stat, 0) == 0, "Story percentages or native caps drifted.");

        var game = OldSrcBase.game_work = new();
        var s1 = AvatarRuntime.Current = new() { ActiveSlots = [0, 1, 3] };
        game.party_data.chara_code = new(new byte[] { CombatCatalog.TirId, 7, 21, 10, 0, 0 });
        game.player_base = new PLAYER_BASE[]
        {
            new() { chara_no = CombatCatalog.TirId, level = 12, hp = 1 },
            new() { chara_no = 7, level = 99, hp = 0 },
            new() { chara_no = 21, level = 99, hp = 88 },
            new() { chara_no = 10, level = 29, hp = 20 }
        };
        var basis = Actor("local_actor", 16, 1000, 80);
        basis.noryoku[0] = 0;
        basis.noryoku[1] = 600;
        var extra = Actor("secondary_actor", 90, 100, 8);
        var regular = Party("local", 100, [1, 0, 0, 0, 0, 0]);
        var bank = game.battle_data.battle_ground = new()
        {
            id = "a_data_battle_00",
            monster_data = new[] { basis, extra },
            monster_party = new[] { regular }
        };
        s1.CampaignRules = Rules(OpenWorldFeatures.None, high, high);
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == bank, "Inactive S1 difficulty touched the battle.");
        s1.CampaignRules = Rules(OpenWorldFeatures.EnemyStats, adaptive, high);
        Check(ToranDiscoveryBattles.Ready() &&
            game.battle_data.battle_ground.monster_data[0] is { level: 20, hp: 1000, mochi_kin: 80 } first &&
            first.noryoku[0] == 0 && game.battle_data.battle_ground.monster_data[1] == extra,
            "S1 Shuffle included reserves or KOs, changed rewards, or scaled a secondary actor.");
        game.player_base[3].level = 49;
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.monster_data[0].level == 20, "S1 reapplied difficulty mid-battle.");
        ToranDiscoveryBattles.Release();
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.monster_data[0].level == 30,
            "S1 Shuffle did not pick up the next party.");
        ToranDiscoveryBattles.Release();
        regular.data.function_index[0] = 1;
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == bank, "S1 scripted ordinary row was scaled.");
        regular.data.function_index[0] = 0;
        regular.party_flg = unchecked((int)0xc0000000);
        s1.CampaignRules = Rules(OpenWorldFeatures.BossStats, low, high);
        bank.id = "ve1_map_00_battle_01";
        Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground == bank, "S1 forced defeat was scaled.");
        bank.id = "vc6_map_13_battle_01";
        Check(ToranDiscoveryBattles.Ready() &&
            game.battle_data.battle_ground.monster_data[0] is { level: 99, hp: 2550 } boss && boss.noryoku[1] == 999,
            "The eligible S1 boss did not use its independent bounds.");
        ToranDiscoveryBattles.Release();
        AvatarRuntime.Current = null;

        var s2 = Gsd2Runtime.Current = new() { IsAdmitted = true };
        var system = game.sys_work;
        var chapter = new BattleChapter();
        game.party_data.party_cha_no = new(new[] { 1, 2, 2, 4, 0, 0, 3 });
        game.chara_data.c_varia_dat = new C_VARIA_DAT[]
        {
            new(), new() { level = 12, now_hp = 40 }, new() { level = 29, now_hp = 1 },
            new() { level = 99, now_hp = 88 }, new() { level = 99, now_hp = 0 }
        };
        var s2Actor = new MONSTER_DATA
        {
            id = "va11_00_00",
            level = 16,
            hp = 1000,
            mochi_kin = 80,
            para = new(new ushort[] { 0, 600, 20 })
        };
        var formation = new MONSTER_PARTY_DATA
        {
            monster_kazu = 3,
            monster_code = new(new sbyte[] { 1, 1, 1, 0, 0, 0 })
        };
        var s2Bank = system.battle_data = new BATTLE_DATA
        {
            id = "va11_00",
            monster_data = new[] { null!, s2Actor },
            monster_party = new[] { formation, formation }
        };
        int originalRolls = OldSrcBase.Rolls;
        s2.CampaignRules = Rules(OpenWorldFeatures.None, high, high);
        Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data == s2Bank && OldSrcBase.Rolls == originalRolls,
            "Inactive S2 difficulty touched the battle or its RNG.");
        s2.CampaignRules = Rules(OpenWorldFeatures.EnemyStats, adaptive, high);
        OldSrcBase.NextRow = 1;
        Check(Gsd2StoryEncounters.Ready(chapter) && OldSrcBase.Rolls == originalRolls + 1 &&
            system.battle_data!.monster_data[1] is { level: 20, hp: 1000, mochi_kin: 80 } scaled &&
            scaled.para[0] == 0 && scaled.item_data == s2Actor.item_data, "S2 Shuffle did not read distinct living active fighters or preserve rewards.");
        game.chara_data.c_varia_dat[2].level = 49;
        Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data!.monster_data[1].level == 20 &&
            Gsd2StoryEncounters.SupplyRow() == system && system.yobi[0] == 2 && OldSrcBase.Rolls == originalRolls + 1,
            "S2 adaptive difficulty retuned mid-battle or rerolled the row.");
        system.yobi[0] = 0;
        Gsd2StoryEncounters.Release(chapter);
        Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data!.monster_data[1].level == 30,
            "S2 Shuffle did not update after the party changed.");
        Gsd2StoryEncounters.Release(chapter);
        game.chara_data.c_varia_dat[2].now_hp = 0;
        game.chara_data.c_varia_dat[1].now_hp = 0;
        Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data!.monster_data[1].level == 12,
            "S2 did not use Riou's level when there was no living active fighter.");
        Gsd2StoryEncounters.Release(chapter);
        formation.data.command_func_index = 7;
        Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data == s2Bank, "S2 scripted ordinary row was scaled.");
        Gsd2StoryEncounters.Release(chapter);
        formation.data.command_func_index = 0;
        formation.party_flg = 0x10000000;
        formation.monster_kazu = 1;
        formation.monster_code = new(new sbyte[] { 1, 0, 0, 0, 0, 0 });
        formation.data.battle_start_func_index = 1467;
        formation.data.battle_end_func_index = 1468;
        system.yobi[0] = 1;
        s2.CampaignRules = Rules(OpenWorldFeatures.BossStats, low, high);
        foreach (string protectedBank in new[] { "boss_lus1", "boss_las", "boss_ryo" })
        {
            s2Bank.id = protectedBank;
            Check(Gsd2StoryEncounters.Ready(chapter) && system.battle_data == s2Bank, "S2 forced or phase-driven fight was scaled.");
        }
        s2Bank.id = "boss_rat";
        Check(Gsd2StoryEncounters.Ready(chapter) &&
            system.battle_data!.monster_data[1] is { level: 99, hp: 2550 } s2Boss && s2Boss.para[1] == 999 &&
            system.battle_data.monster_party[0] == formation,
            "An eligible S2 boss lost its selected strength or its native formation.");
        Gsd2StoryEncounters.Release(chapter);
        Gsd2Runtime.Current = null;
        OldSrcBase.NextRow = 0;
        Console.WriteLine("Verified Shuffle difficulty through both battle adapters, including Permanent Death, caps, rewards, and protected scripts.");
    }
}
