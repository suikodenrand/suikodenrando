using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Hooks = SuikodenRandomizer.Suikoden2Plugin.Combat.S2CombatHooks;

internal static partial class S2CombatChecks
{
    private static void Require(bool value, string detail)
    {
        if (!value) throw new InvalidOperationException(detail);
    }

    private static MONSTER_DATA Monster(string id, byte level, ushort hp, ushort strength, int name)
    {
        var row = new MONSTER_DATA
        {
            id = id,
            level = level,
            hp = hp,
            name_id = name,
            para = new(new ushort[] { strength, 108, 102, 92, 97, 103, 79 })
        };
        row.attack_data[0] = new() { attack_type = 1, attack_prob = 100, attack = strength, attack_zokusei = 16 };
        return row;
    }

    private static BATTLE_DATA Bank(string bank, string first, MONSTER_DATA enemy, int row)
    {
        var party = new MONSTER_PARTY_DATA { monster_kazu = 6, monster_code = new(new sbyte[] { 7, 7, 7, 7, 7, 7 }) };
        var result = new BATTLE_DATA
        {
            id = bank,
            monster_data = new(8),
            monster_party = Enumerable.Repeat(party, row + 1).ToArray()
        };
        result.monster_data[1] = Monster(first, 8, 50, 30, 1);
        result.monster_data[7] = enemy;
        return result;
    }

    internal static void Run(string? example = null, string? seed = null)
    {
        var directory = Directory.CreateTempSubdirectory("combat-s2-");
        string folder = Paths.ConfigPath;
        var previous = (Gsd2Runtime.Current, BattleManager.Instance, OldSrcBase.game_work.sys_work);
        try
        {
            Paths.ConfigPath = directory.FullName;
            Gsd2StoryEncounters.Release();
            if (example is null)
            {
                ReplayPass();
                CheckShuffleBalance();
            }
            Play(example, seed);
        }
        finally
        {
            Gsd2StoryEncounters.Release();
            (Gsd2Runtime.Current, BattleManager.Instance, OldSrcBase.game_work.sys_work) = previous;
            Paths.ConfigPath = folder;
            directory.Delete(true);
        }
    }

    private static void Play(string? example, string? seed)
    {
        // Exercise the same formation loader used by a real Shuffle game.
        seed ??= Enumerable.Range(1, 10000).Select(i => "fixture/" + i)
            .First(s => Gsd2EncounterPlan.Regular(s, "vb08_00", "vb08_00_00", 8, "6", true) is { Bank: "vi08_01", Row: 16 });
        var run = Gsd2Runtime.Current = new Gsd2Runtime
        {
            IsAdmitted = true,
            CampaignSeed = seed,
            CampaignRules = OpenWorldOptions.ForStory(OpenWorldFeatures.Enemies, false, 2, 3,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Original, false,
                CampaignExtras.MixedFormations | CampaignExtras.WiderStats)
        };
        var sys = OldSrcBase.game_work.sys_work = new();
        var chapter = new BattleChapter();
        sys.yobi[0] = 9;
        var local = Monster("vb08_00_06", 3, 40, 20, 261);
        var native = Monster("vi08_00_06", 53, 410, 310, 572);
        sys.battle_data = Bank("vb08_00", "vb08_00_00", local, 8);
        int rolls = OldSrcBase.Rolls;
        Require(!Gsd2StoryEncounters.Ready(chapter) && Addressables.LastKey.EndsWith("vi08_01", StringComparison.Ordinal), "Missing pass donor.");
        var load = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
        load.Result = Bank("vi08_01", "vi08_00_00", native, 16);
        load.Status = AsyncOperationStatus.Succeeded;
        load.IsDone = true;
        Require(Gsd2StoryEncounters.Ready(chapter), "Missing battle.");
        var selected = sys.battle_data.monster_data[7];
        Require(selected.level == 3 && selected.attack_data[0].attack == 24 && selected.para[0] == 18,
            $"Knight power should be 24 at level 3 while POW stays 18. Observed {selected.attack_data[0].attack} and {selected.para[0]}.");
        // 410 HP at level 53 projects to 40 at level 3, before the 85–115% roll.
        Require(selected.hp is >= 34 and <= 46, "Knight HP fell outside the level 3 Shuffle range.");

        var live = Monster(selected.id, 3, selected.hp, 18, 572);
        live.para = selected.para;
        live.attack_data = selected.attack_data;
        var data = new C_VARIA_DAT
        {
            level = 8,
            exp = 950,
            now_hp = 80,
            max_hp = 80,
            buki_lv = 3,
            buki_mon = 7,
            para = new(new byte[] { 21, 39, 33, 24, 28, 36, 33 }),
            bogu_eqp = new(new byte[] { 1, 13, 0 }),
            mon_eqp = new(new byte[] { 3, 4, 0 })
        };
        data.item_eqp[0] = new() { item_no = 48, use_cnt = 16 };
        data.item_eqp[1] = new() { item_no = 45, use_cnt = 16 };
        data.item_eqp[2] = new() { item_no = 30, use_cnt = 2 };
        var luc = new BattlePlayerCharacter
        {
            chara_id = 21,
            chara_no = 0,
            hp = 80,
            max_hp = 80,
            disp_hp = 80,
            position = 1,
            calc_para = new(new int[] { 60, 39, 50, 24, 28, 36, 33 })
        };
        var work = new BATTLE_WORK
        {
            player_kazu = 1,
            monster_kazu = 6,
            pm_kazu = 7,
            pm_data = new(7),
            monster_party_index = 9,
            c_varia_dat = new[] { data },
            battle_kaisuu = 1,
            monster_data = new(8),
            flg_table = new(8),
            exit_work = new() { exp = new[] { 30 }, monster_okane = 71, nokori_player_kazu = 1, monster_item = new() { item_no = 3 } },
            dead_monster_data = new(6)
        };
        work.monster_data[7] = live;
        work.pm_data[0] = luc;
        for (int i = 1; i <= 6; i++)
        {
            work.pm_data[i] = new BattleMonsterCharacter
            {
                chara_id = 7,
                chara_no = i,
                position = (byte)i,
                hp = live.hp,
                max_hp = live.hp,
                disp_hp = (short)live.hp,
                calc_para = new(new int[] { 18, 6, 6, 7, 13, 14, 11 })
            };
            work.dead_monster_data[i - 1] = new() { chara_id = 7 };
        }
        var manager = BattleManager.Instance = new()
        {
            battle_work = work,
            exp_table = new(Enumerable.Repeat(5, 30).ToArray())
        };
        string file = Path.Combine(Paths.ConfigPath, "SuikodenRandomizer", "s2-combat.log");
        var knight = (BattleMonsterCharacter)work.pm_data[1];
        var action = knight.action_data = new() { chara_no = 1, action_type = 1 };
        var playerAction = luc.action_data = new() { chara_no = 0, action_type = 3 };
        run.IsAdmitted = false;
        Hooks.Start.Postfix(manager);
        Hooks.Hit.Prefix(knight, 0, out var inactive);
        run.IsAdmitted = true;
        run.Profile = ("FixedRandom", 2);
        Hooks.Start.Postfix(manager);
        Require(!File.Exists(file) && inactive == null, "Unadmitted or fixed-party logging.");
        run.Profile = ("Shuffle", 2);
        Hooks.Start.Postfix(manager);
        Hooks.Round.Postfix(manager, -1);
        Hooks.EnemyCheck.Postfix(knight, 0, false);
        Hooks.EnemyCheck.Postfix(knight, 0, true);
        Hooks.EnemyRoll.Postfix(knight, 0, 0, 1);
        Hooks.EnemyCritical.Postfix(knight, 0, false);
        Hooks.Hit.Prefix(knight, 0, out var hit);
        Require(hit.HasValue && luc.hp == 80, "Missing or invasive capture.");
        luc.hp = 79;
        Hooks.Hit.Postfix(action, 1, 0, 0, 1, hit);
        action.reaction_data.Add(new() { mokuhyo = 0, reaction_type = 0, damage = 1 });
        luc.disp_damage = 1;
        Hooks.Playback.Postfix(knight, 0);
        var view = new BATTLE_CHARA { chara_no = 0 };
        work.b_chara = new ActorView[] { view };
        Hooks.Popup.Postfix(new BATTLE_CHARA(), 999, 0, true);
        Hooks.Popup.Postfix(view, 1, 0, true);
        luc.disp_hp = 79;
        Hooks.Heal.Prefix(luc, 0, out var heal);
        luc.hp = 80;
        Hooks.Heal.Postfix(playerAction, 90, 6, 80, heal);
        luc.disp_hp = 80;
        Hooks.Affinity.Postfix(luc, 1, 900, 900);
        Hooks.Spell.Postfix(luc, new() { name = 777, atrb = 1, eff_val = 900 }, 2, 932);
        Hooks.Hit.Prefix(luc, 2, out var spell);
        work.pm_data[2].hp = 0;
        Hooks.Hit.Postfix(playerAction, 932, 0, 1, 932, spell);
        Hooks.PlayerCheck.Postfix(luc, 1, 1);
        Hooks.PlayerRoll.Postfix(luc, 1, 8);
        Hooks.PlayerCritical.Postfix(luc, 1, true);
        Hooks.Hit.Prefix(luc, 1, out var critical);
        work.pm_data[1].hp -= 24;
        Hooks.Hit.Postfix(playerAction, 24, 1, 0, 24, critical);
        Hooks.Hit.Prefix(luc, 1, out var blocked);
        Hooks.Hit.Postfix(playerAction, 24, 0, 5, 0, blocked);
        work.pm_data[3].hp -= 4;
        work.battle_kaisuu = 2;
        Hooks.Round.Postfix(manager, -1);
        Hooks.Death.Prefix(luc, 3, out var death);
        work.pm_data[3].hp = 0;
        Hooks.Death.Postfix(playerAction, 0, death);
        for (int i = 1; i <= 6; i++)
        {
            if (work.pm_data[i].hp <= 0) continue;
            Hooks.Hit.Prefix(luc, i, out var finalHit);
            work.pm_data[i].hp = 0;
            Hooks.Hit.Postfix(playerAction, 99, 0, 0, 99, finalHit);
        }
        work.dead_monster = 6;
        work.flg_table[7] = true;
        Hooks.Win.Postfix(manager);
        Hooks.XpNative.Postfix(manager, work);
        Gsd2CampaignExperience.Postfix(work, manager);
        Hooks.XpFinal.Postfix(manager, work);
        Hooks.LootNative.Postfix(manager, work);
        Gsd2CampaignVictoryRewards.Postfix(work);
        Hooks.LootFinal.Postfix(manager, work);
        data.level = 9;
        data.exp = 10;
        work.exit_work.org_level = new(new ushort[] { 8 });
        work.exit_work.org_exp = new(new ushort[] { 950 });
        work.exit_work.new_level = new(new ushort[] { 9 });
        work.exit_work.new_exp = new(new ushort[] { 10 });
        Hooks.RewardsComplete.Prefix(manager);
        Hooks.Store.Postfix(manager);
        Hooks.Free.Prefix(manager);
        Hooks.Destroy.Prefix(chapter);
        Require(run.Warnings == 0 && local.attack_data[0].attack == 20 && native.attack_data[0].attack == 310 &&
            live.attack_data[0].attack == 24 && work.exit_work.exp![0] == 60 && work.exit_work.monster_okane == 213 &&
            luc.hp == 80 && data.item_eqp[2].use_cnt == 2 && OldSrcBase.Rolls == rolls, "Combat observer affected gameplay.");
        Verify(file, seed, live.hp);
        if (example is not null) File.Copy(file, example);
        Boundaries(manager, work, run, file, chapter, luc, knight, playerAction);
        Console.WriteLine("PASS S2 battle log. Six identical Knights, live HP, hit, miss, critical, spell, heal, blocked hit, KO, direct changes, rewards and ownership.");
    }
}
