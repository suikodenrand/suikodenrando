using System;
using System.Linq;
using ShareUI.Battle;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Unified;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using Ability = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Ability;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;
using S1 = SuikodenRandomizer.AvatarPlugin.ToranDiscoveryBattles;
using S2 = SuikodenRandomizer.Suikoden2Plugin.Gsd2StoryEncounters;

internal static partial class Program
{
    private static void CheckAbilityHooks()
    {
        var saved = (AvatarRuntime.Current, Gsd2Runtime.Current, ToranCampaign.Current, OldSrcBase.game_work,
            BattleBase.battle_work, BattleBase.monster_yattuke_flg, BattleManager.Instance);
        int rolls = OldSrcBase.Rolls;
        try
        {
            ToranCampaign.Current = null;
            foreach (var kind in new[] { Ability.Armored, Ability.SpellResistant, Ability.Unyielding,
                Ability.Aggressive, Ability.SecondWind, Ability.ChargedStrike, Ability.Thorns })
            {
                AbilityFirst(kind);
                AbilitySecond(kind);
            }
            Check(rolls == OldSrcBase.Rolls, "Variant Abilities consumed native RNG.");
        }
        finally
        {
            S1.Release();
            S2.Release();
            (AvatarRuntime.Current, Gsd2Runtime.Current, ToranCampaign.Current, OldSrcBase.game_work,
                BattleBase.battle_work, BattleBase.monster_yattuke_flg, BattleManager.Instance) = saved;
        }
    }

    private static (string Seed, string Name, int Level) AbilitySeed(bool second, string bank, int row, string species, Ability kind)
    {
        int level = kind switch { Ability.ChargedStrike => 36, Ability.Thorns => 21, Ability.Aggressive => 11, _ => 8 };
        for (int i = 0; i < 5000; i++)
        {
            string seed = "ability-" + i;
            var rank = ToranEncounterPlan.Variant(seed, second, bank, row, species);
            var trait = ToranEncounterPlan.AbilityFor(true, rank, seed, second, bank, row, species, level, false, true);
            if (trait.Kind == kind) return (seed, trait.Name, level);
        }
        throw new InvalidOperationException("Missing trait " + kind);
    }

    private static OpenWorldOptions WithAbilities() =>
        Profile(SevenSealsDifficulty.Original, CampaignExtras.EnemyVariants | CampaignExtras.VariantAbilities).Options;

    private static void CheckTraitCaption(bool second, string label, PM_DATA enemy)
    {
        var active = UnifiedPlugin.Router.CurrentGame;
        try
        {
            BattleEnemyDisplay.Clear();
            UnifiedPlugin.Router.CurrentGame = second ? ActiveGame.Gsd2 : ActiveGame.Gsd1;
            var ui = new UIBattleMain();
            var cell = ui.m_monster.m_monsterList[0].m_textMeshList[0];
            cell.text = "Killer Ivy";
            ui.SetMonsterWindowMonsterNameColor(0, true);
            ui.SetMonsterWindowMonsterNameColor(0, true);
            Check(cell.text == $"Lvl. 74 {label} Killer Ivy  {enemy.hp}/{enemy.max_hp}" && cell.color != UIBattleMain.Normal,
                "Missing ability name, duplicated prefix or lost rank color. " + cell.text);
        }
        finally { UnifiedPlugin.Router.CurrentGame = active; BattleEnemyDisplay.Clear(); }
    }

    private static void AbilityFirst(Ability kind)
    {
        const string bank = "c_data_battle_00";
        var game = OldSrcBase.game_work = new();
        var tough = Actor(bank + "_monster_data_00", 74, 1000, 20);
        var (seed, label, level) = AbilitySeed(false, bank, 2, tough.id, kind);
        var plain = Actor(bank + "_monster_data_01", (byte)level, 1000, 20);
        var party = Party("mixed", 100, [1, 1, 1, 2, 0, 0]);
        var original = game.battle_data.battle_ground = new()
        {
            id = bank,
            monster_party = new[] { party, party, party },
            monster_data = new[] { tough, plain }
        };
        game.war_no = 2;
        var run = AvatarRuntime.Current = new() { CampaignSeed = seed, CampaignRules = WithAbilities() };
        Check(S1.Ready(), "S1 failed to prepare.");
        var active = game.battle_data.battle_ground;
        var work = BattleBase.battle_work = new()
        {
            battle_phase_no = 3,
            player_kazu = 1,
            monster_kazu = 4,
            pm_kazu = 5,
            battle_kaisuu = 1,
            flg_table = new(3),
            b_chara = Enumerable.Range(0, 6).Select(_ => new ActorView()).ToArray(),
            pm_data = Enumerable.Range(0, 6).Select(_ => new PM_DATA { hp = 1000, max_hp = 1000 }).ToArray()
        };
        BattleBase.monster_yattuke_flg = new(4);
        for (int i = 2; i <= 5; i++)
        {
            byte code = i == 5 ? (byte)2 : (byte)1;
            work.b_chara[i].chara_id = code;
            work.pm_data[i].hp = work.pm_data[i].max_hp = active.monster_data[code - 1].hp;
        }
        var foe = work.pm_data[2];
        Check(S1.AbilityName(1, foe.Pointer) == label && S1.TierFor(1) != Tier.Ordinary, "S1 trait name or area mismatch.");
        var window = BattleBase.window_work;
        try
        {
            BattleBase.window_work = new();
            BattleBase.window_work.monster_window_data[0] = 2;
            BattleBase.window_work.monster_position_data[0] = 1;
            work.nokori_monster = 1;
            work.monster_data_table = active.monster_data.ToArray().Select(m => new MONSTER_DATA { id = m.id, level = m.level }).ToArray();
            foe.kougeki_position = 1;
            CheckTraitCaption(false, label, foe);
        }
        finally { BattleBase.window_work = window; }
        S1EliteRecovery.Postfix(-1);
        int Hit(int from, int to, int amount, bool spell = false, bool raw = false)
        {
            if (spell) S1.Spell.Postfix(to, from, amount);
            else if (!raw) S1.Physical.Postfix(from, to, amount);
            S1.VariantHit.Prefix(to, ref amount, false, out var state);
            work.pm_data[to].damage += (short)amount;
            S1.VariantHit.Postfix(to, state, true);
            return amount;
        }
        if (kind == Ability.SecondWind)
        {
            foe.hp = 600;
            work.battle_kaisuu++;
            S1EliteRecovery.Postfix(-1);
            S1EliteRecovery.Postfix(-1);
            Check(foe.hp == 750 && work.pm_data[3].hp == 1500, "S1 recovery crossed duplicate actors.");
        }
        else if (kind == Ability.Unyielding)
        {
            Check(Hit(1, 2, 1800) == 1499 && Hit(1, 2, 50) == 50 && Hit(1, 3, 1800) == 1499, "S1 Last Stand shared or repeated.");
        }
        else if (kind == Ability.Aggressive)
            Check(Hit(2, 1, 100) == 105 && Hit(2, 1, 100, raw: true) == 100, "S1 area cap or raw hit changed.");
        else if (kind == Ability.ChargedStrike)
        {
            int success = -1;
            S1.Accuracy.Postfix(2, 1, ref success);
            Check(success == 0 && S1.AbilityName(1, foe.Pointer)!.Contains("ready"), "S1 charge missing.");
            work.battle_kaisuu++;
            Check(Hit(2, 1, 100) == 130 && Hit(2, 1, 100) == 100, "S1 charge repeated.");
        }
        else if (kind == Ability.Thorns)
        {
            Hit(1, 2, 900);
            Check(work.pm_data[1].hp == 950, "S1 reflection limit failed.");
        }
        else Check(Hit(1, 2, 100, kind == Ability.SpellResistant) == (kind == Ability.Armored ? 85 : 80), "S1 damage type.");
        run.IsAdmitted = false;
        Check(S1.AbilityName(1, foe.Pointer) == null && Hit(1, 3, 100) == 100, "S1 stale campaign.");
        S1.Release();
        Check(game.battle_data.battle_ground == original && tough.hp == 1000, "S1 leaked ability state.");
    }

    private static void AbilitySecond(Ability kind)
    {
        const string bank = "va11_00";
        var game = OldSrcBase.game_work = new();
        var chapter = new BattleChapter();
        var tough = new MONSTER_DATA { id = "va11_00_00", hp = 1000, level = 74 };
        var (seed, label, level) = AbilitySeed(true, bank, 9, tough.id, kind);
        var plain = new MONSTER_DATA { id = "va11_00_01", hp = 1000, level = (byte)level };
        var party = new MONSTER_PARTY_DATA
        {
            monster_kazu = 5,
            monster_code = new(new sbyte[] { 1, 1, 1, 2, 0, 2 }),
            data = { battle_start_func_index = 20 }
        };
        var system = game.sys_work;
        system.yobi[0] = 10;
        var move = tough.attack_data[0] = new() { attack = 100, attack_type = 1, attack_prob = 100, attack_zokusei = 16 };
        var original = system.battle_data = new()
        {
            id = bank,
            monster_party = Enumerable.Repeat(party, 10).ToArray(),
            monster_data = new[] { null!, tough, plain }
        };
        var run = Gsd2Runtime.Current = new() { IsAdmitted = true, CampaignSeed = seed, CampaignRules = WithAbilities() };
        Check(S2.Ready(chapter), "S2 failed to prepare.");
        var active = system.battle_data!;
        var work = new BATTLE_WORK
        {
            battle_phase_no = 4,
            player_kazu = 1,
            monster_kazu = 5,
            pm_kazu = 6,
            monster_party_index = 10,
            monster_party_data = active.monster_party[9],
            monster_data = active.monster_data,
            battle_kaisuu = 1,
            flg_table = new(3),
            pm_data = Enumerable.Range(0, 6).Select(_ => new PM_DATA()).ToArray()
        };
        var player = new BattlePlayerCharacter { hp = 1000, max_hp = 1000, disp_hp = 1000 };
        work.pm_data[0] = player;
        var manager = BattleManager.Instance = new() { battle_work = work };
        for (int i = 1; i <= 5; i++)
        {
            byte code = i > 3 ? (byte)2 : (byte)1;
            ushort max = work.monster_data[code].hp;
            work.pm_data[i] = new BattleMonsterCharacter { chara_no = i, chara_id = code, hp = max, max_hp = max, disp_hp = (short)max };
        }
        var foe = (BattleMonsterCharacter)work.pm_data[1];
        Check(S2.AbilityName(1, foe.Pointer, active.monster_data[1]) == label, "S2 trait name or area mismatch.");
        for (int i = 1; i <= 5; i++) work.pm_data[i].position = (byte)i;
        CheckTraitCaption(true, label, foe);
        S2EliteRecovery.Postfix(manager, -1);
        int Hit(PM_DATA source, int target, short amount, bool spell = false, bool raw = false)
        {
            if (source == foe && !raw) S2.EnemyAttack.Postfix(foe, target, 0, amount);
            else if (spell) S2.Spell.Postfix(player, target, amount);
            else if (!raw) S2.Physical.Postfix(player, target, amount);
            S2.VariantHit.Prefix(source, target, ref amount, 0, out var state);
            work.pm_data[target].hp -= amount;
            S2.VariantHit.Postfix(target, state, true);
            return amount;
        }
        if (kind == Ability.SecondWind)
        {
            foe.hp = foe.disp_hp = 600;
            work.battle_kaisuu++;
            S2EliteRecovery.Postfix(manager, -1);
            S2EliteRecovery.Postfix(manager, -1);
            Check(foe.hp == 750 && foe.disp_hp == 750 && work.pm_data[2].hp == 1500, "S2 recovery did not match the actor.");
        }
        else if (kind == Ability.Unyielding)
            Check(Hit(player, 1, 1800) == 1499 && Hit(player, 1, 50) == 50 && Hit(player, 2, 1800) == 1499, "S2 Last Stand failed.");
        else if (kind == Ability.Aggressive)
        {
            Check(Hit(foe, 0, 100) == 105 && Hit(foe, 0, 100, raw: true) == 100, "S2 area cap or raw hit changed.");
            move.attack_type = 2;
            Check(Hit(foe, 0, 100) == 100, "S2 boosted a special.");
        }
        else if (kind == Ability.ChargedStrike)
        {
            bool success = true;
            S2.Charge.Postfix(foe, 0, move, ref success);
            Check(!success && S2.AbilityName(1, foe.Pointer, active.monster_data[1])!.Contains("ready"), "S2 charge missing.");
            work.battle_kaisuu++;
            Check(Hit(foe, 0, 100) == 130 && Hit(foe, 0, 100) == 100, "S2 charge repeated.");
        }
        else if (kind == Ability.Thorns)
        {
            Hit(player, 1, 900);
            Check(player.hp == 950 && player.disp_hp == 950, "S2 reflection limit failed.");
        }
        else Check(Hit(player, 1, 100, kind == Ability.SpellResistant) == (kind == Ability.Armored ? 85 : 80), "S2 damage type.");
        run.IsAdmitted = false;
        Check(S2.AbilityName(1, foe.Pointer, active.monster_data[1]) == null && Hit(player, 2, 100) == 100, "S2 stale campaign.");
        S2.Release();
        Check(system.battle_data == original && tough.hp == 1000, "S2 leaked ability state.");
    }
}
