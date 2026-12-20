using System;
using System.Linq;
using ShareUI.Battle;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Unified;
using UnityEngine;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

namespace SuikodenRandomizer.Shared
{
    internal enum ActiveGame { None, Gsd1, Gsd2 }
}

namespace SuikodenRandomizer.Unified
{
    internal static class UnifiedPlugin
    {
        internal static class Router { internal static ActiveGame CurrentGame; internal static long Generation; }
        internal static class HostLog { internal static void LogWarning(string reason) => throw new Exception(reason); }
    }
}

namespace TMPro
{
    internal sealed class TextMeshProUGUI : UnityEngine.Object
    {
        public bool isActiveAndEnabled = true;
        public bool enableAutoSizing;
        public float fontSize = 32, fontSizeMax, fontSizeMin;
        public string text = "";
        public Color color;
    }
}

namespace ShareUI.Battle
{
    internal sealed class Cell { public System.Collections.Generic.List<TMPro.TextMeshProUGUI> m_textMeshList = new() { new TMPro.TextMeshProUGUI() }; }
    internal sealed class ListWindow
    {
        public System.Collections.Generic.List<Cell> m_monsterList = Enumerable.Range(0, 6).Select(_ => new Cell()).ToList();
    }
    internal sealed class UIBattleMain
    {
        public ListWindow m_monster = new();
        public void SetMonsterWindowMonsterNameColor(int index, bool enabled)
        {
            m_monster.m_monsterList[index].m_textMeshList[0].color = enabled ? Normal : Disabled;
            BattleEnemyDisplay.Postfix(this, index, enabled);
        }
        public static readonly Color Normal = new(1, 1, 1, 0.8f), Disabled = new(0.5f, 0.5f, 0.5f, 0.8f);
    }
}

internal static partial class Program
{
    private static void CheckFirstList(BattleWork work)
    {
        var old = (BattleBase.window_work, work.pm_data, work.pm_kazu, work.nokori_monster);
        try
        {
            UnifiedPlugin.Router.CurrentGame = ActiveGame.Gsd1;
            var menu = BattleBase.window_work = new()
            {
                monster_window_data = new(new[] { 4, 3, 1, 0, 0, 0 }),
                monster_position_data = new(new byte[] { 2, 5, 5, 0, 0, 0 })
            };
            work.pm_kazu = 4;
            work.nokori_monster = 2;
            work.pm_data = Enumerable.Range(0, 5).Select(_ => new PM_DATA { hp = 100, max_hp = 120 }).ToArray();
            work.pm_data[3].kougeki_position = 5;
            work.pm_data[4].kougeki_position = 2;
            CheckList(work.pm_data[3], work.pm_data[4]);
            menu.monster_position_data[0] = 5;
            Check(BattleEnemyDisplay.First(4) == default, "Ambiguous S1 row.");
            menu.monster_position_data[0] = 2;
            work.pm_data[3].dead_flg = 1;
            Check(BattleEnemyDisplay.First(4) == default, "Stale S1 dead slot.");
            work.pm_data[3].dead_flg = 0;
            menu.monster_window_data[1] = 1;
            Check(BattleEnemyDisplay.First(4) == default, "S1 party member in enemy row.");
            menu.monster_window_data[1] = 3;
            work.pm_data[3].kougeki_position = 1;
            Check(BattleEnemyDisplay.First(4) == default, "S1 stale position.");
            CheckEffects();
        }
        finally
        {
            (BattleBase.window_work, work.pm_data, work.pm_kazu, work.nokori_monster) = old;
            UnifiedPlugin.Router.CurrentGame = ActiveGame.None;
        }
    }

    private static void CheckSecondList(BattleManager manager)
    {
        var old = BattleManager.Instance;
        var work = manager.battle_work!;
        try
        {
            UnifiedPlugin.Router.CurrentGame = ActiveGame.Gsd2;
            BattleManager.Instance = manager;
            work.pm_data[2].position = 5;
            work.pm_data[2].hp = work.pm_data[3].hp = 100;
            work.pm_data[2].max_hp = work.pm_data[3].max_hp = 100;
            work.pm_data[3].position = 2;
            CheckList(work.pm_data[2], work.pm_data[3]);
            CheckSecondBossRows(work);
            work.pm_data[3].position = 5;
            Check(BattleEnemyDisplay.Second(4) == default, "Ambiguous S2 row.");
            work.pm_data[3].dead_flg = 1;
            Check(BattleEnemyDisplay.Second(4).Level == 25, "Dead S2 duplicate masked live opponent.");
            work.pm_data[2].dead_flg = 1;
            Check(BattleEnemyDisplay.Second(4) == default, "Dead S2 row.");
        }
        finally
        {
            work.pm_data[2].dead_flg = work.pm_data[3].dead_flg = 0;
            BattleManager.Instance = old;
            UnifiedPlugin.Router.CurrentGame = ActiveGame.None;
        }
    }

    private static void RefreshEnemyHp()
    {
        UnityEngine.Time.realtimeSinceStartupAsDouble += 0.25;
        BattleEnemyDisplay.Refresh();
    }

    private static void CheckSecondBossRows(BATTLE_WORK work)
    {
        var original = work.monster_data;
        var boss = work.pm_data[2];
        double clock = UnityEngine.Time.realtimeSinceStartupAsDouble;
        int originalHp = boss.hp;
        ushort originalMax = boss.max_hp;
        try
        {
            work.monster_data = new MONSTER_DATA[] { null!, new() { id = "boss_luc1_02", level = 58, hp = 2500 },
                new() { id = "boss_luc1_00", level = 33 } };
            var ui = new UIBattleMain();
            var primary = ui.m_monster.m_monsterList[4].m_textMeshList[0];
            var soldier = ui.m_monster.m_monsterList[1].m_textMeshList[0];
            primary.text = "Luca Blight";
            soldier.text = "White Wolf Soldier";
            boss.hp = 2710;
            boss.max_hp = 3000;
            ui.SetMonsterWindowMonsterNameColor(4, true);
            ui.SetMonsterWindowMonsterNameColor(1, true);
            Check(primary.text == "Lvl. 58 Luca Blight  2710/3000" && soldier.text == "Lvl. 33 White Wolf Soldier  100/100",
                "S2 boss and helper HP or stale tier.");
            boss.hp = 1;
            RefreshEnemyHp();
            Check(primary.text == "Lvl. 58 Luca Blight  1/3000", "S2 live HP refresh.");
            boss.hp = 990;
            ui.SetMonsterWindowMonsterNameColor(4, false);
            Check(primary.text == "Lvl. 58 Luca Blight  990/3000" && primary.color == UIBattleMain.Disabled,
                "S2 disabled colour or healing.");
            primary.text = "Other native text";
            boss.hp = 872;
            RefreshEnemyHp();
            Check(primary.text == "Other native text", "Native text was overwritten by a stale HP update.");
        }
        finally
        {
            BattleEnemyDisplay.Clear();
            UnityEngine.Time.realtimeSinceStartupAsDouble = clock;
            work.monster_data = original;
            boss.hp = originalHp;
            boss.max_hp = originalMax;
        }
    }

    private static void CheckGideList(MONSTER_DATA_SO boss, int retry)
    {
        var old = (BattleBase.window_work, BattleBase.battle_work, UnifiedPlugin.Router.CurrentGame,
            UnifiedPlugin.Router.Generation, UnityEngine.Time.realtimeSinceStartupAsDouble);
        try
        {
            UnifiedPlugin.Router.CurrentGame = ActiveGame.Gsd1;
            BattleBase.window_work = new()
            {
                monster_window_data = new(new[] { 7, 0, 0, 0, 0, 0 }),
                monster_position_data = new(new byte[] { 2, 0, 0, 0, 0, 0 })
            };
            var actors = Enumerable.Range(0, 8).Select(_ => new PM_DATA()).ToArray();
            var gide = actors[7];
            gide.hp = 2500;
            gide.max_hp = (ushort)(boss.hp * 12 / 10);
            gide.kougeki_position = 2;
            var work = BattleBase.battle_work = new BattleWork
            {
                player_kazu = 6,
                monster_kazu = 1,
                pm_kazu = 7,
                nokori_monster = 1,
                pm_data = actors,
                b_chara = Enumerable.Range(0, 8).Select(_ => new ActorView { chara_id = 1 }).ToArray(),
                monster_data_table = new MONSTER_DATA[] { new() { level = boss.level, hp = boss.hp } }
            };
            var ui = new UIBattleMain();
            var label = ui.m_monster.m_monsterList[1].m_textMeshList[0];
            label.text = "Ain Gide";
            ui.SetMonsterWindowMonsterNameColor(1, true);
            string Expected(int hp) => $"Lvl. 30 Veteran Ain Gide  {hp}/{gide.max_hp}";
            Check(label.text == Expected(2500) && label.color == new Color(1f, 0.76f, 0.27f, 0.8f), "Wrong Gide label " + label.text);
            Console.WriteLine($"PASS seed 179 retry={retry} {label.text} (synthetic live max, definition {boss.hp})");
            if (gide.max_hp == 6885)
            {
                // Committed round-end HP, Toran Castle, Expert, Dec 20.
                foreach (int hp in new[] { 6885, 6094, 5570, 5260, 4586, 4109, 3754, 3688, 3333, 3273, 2826,
                    2620, 2488, 2281, 2221, 1715, 1557, 1391, 1151, 1079, 1079 })
                {
                    gide.hp = hp;
                    RefreshEnemyHp();
                    Check(label.text == Expected(hp), "Toran Castle replay " + label.text);
                }
                Console.WriteLine("PASS round 20 " + label.text);
                gide.hp = 2500;
                RefreshEnemyHp();
            }
            gide.damage = 320;
            RefreshEnemyHp();
            Check(label.text == Expected(2500), "Pending damage was shown before commit.");
            gide.hp -= gide.damage;
            gide.damage = 0;
            RefreshEnemyHp();
            Check(label.text == Expected(2180), "Damage did not refresh while list remained open.");
            gide.hp += 210;
            ui.SetMonsterWindowMonsterNameColor(1, false);
            ui.SetMonsterWindowMonsterNameColor(1, false);
            Check(label.text == Expected(2390) && label.color == UIBattleMain.Disabled, "Healing, disabled or repeated selection.");
            label.isActiveAndEnabled = false;
            gide.hp = 173;
            RefreshEnemyHp();
            Check(label.text == Expected(2390), "Hidden label modified.");
            label.isActiveAndEnabled = true;
            RefreshEnemyHp();
            Check(label.text == Expected(173) && label.color == UIBattleMain.Disabled, "Reopened boss label stale.");
            gide.max_hp = 0;
            ui.SetMonsterWindowMonsterNameColor(1, true);
            Check(label.text == "Lvl. 30 Veteran Ain Gide", "Invalid max HP rendered.");
            gide.max_hp = 5000;
            ui.SetMonsterWindowMonsterNameColor(1, true);
            work.pm_data[7] = new PM_DATA { hp = 88, max_hp = 5000, kougeki_position = 2 };
            RefreshEnemyHp();
            Check(label.text == Expected(173), "Timed refresh adopted a replacement actor.");
            work.pm_data[7] = gide;
            ui.SetMonsterWindowMonsterNameColor(1, true);
            UnifiedPlugin.Router.Generation++;
            gide.hp = 43;
            RefreshEnemyHp();
            Check(label.text == "Lvl. 30 Veteran Ain Gide  173/5000", "New session received old HP updates.");
        }
        finally
        {
            BattleEnemyDisplay.Clear();
            (BattleBase.window_work, BattleBase.battle_work, UnifiedPlugin.Router.CurrentGame,
                UnifiedPlugin.Router.Generation, UnityEngine.Time.realtimeSinceStartupAsDouble) = old;
        }
    }

    private static void CheckList(PM_DATA variant, PM_DATA ordinary)
    {
        var old = (variant.hp, variant.max_hp, ordinary.hp, ordinary.max_hp,
            UnityEngine.Time.realtimeSinceStartupAsDouble);
        try
        {
            variant.hp = 100;
            variant.max_hp = 120;
            ordinary.hp = 48;
            ordinary.max_hp = 69;
            CheckListRows(variant, ordinary);
        }
        finally
        {
            BattleEnemyDisplay.Clear();
            (variant.hp, variant.max_hp, ordinary.hp, ordinary.max_hp,
                UnityEngine.Time.realtimeSinceStartupAsDouble) = old;
        }
    }

    private static void CheckListRows(PM_DATA variant, PM_DATA ordinary)
    {
        var ui = new UIBattleMain();
        var list = ui.m_monster.m_monsterList;
        var elite = list[4].m_textMeshList[0];
        var plain = list[1].m_textMeshList[0];
        var absent = list[0].m_textMeshList[0];
        elite.text = plain.text = "Bandit";
        absent.text = "unassigned";
        ui.SetMonsterWindowMonsterNameColor(4, true);
        ui.SetMonsterWindowMonsterNameColor(1, true);
        ui.SetMonsterWindowMonsterNameColor(0, true);
        var purple = new Color(0.86f, 0.60f, 1f, 0.8f);
        Check(elite.text == "Lvl. 25 Elite Bandit  100/120" && elite.color == purple, "Elite list row or level mismatch.");
        Check(plain.text == "Lvl. 24 Bandit  48/69" && plain.color == UIBattleMain.Normal, "Same-name ordinary row.");
        Check(absent.text == "unassigned" && !absent.enableAutoSizing, "Unowned label.");
        Check(elite.enableAutoSizing && elite.fontSizeMax == 32 && elite.fontSizeMin > 0, "Long name fitting.");
        ui.SetMonsterWindowMonsterNameColor(4, false);
        Check(elite.text == "Lvl. 25 Elite Bandit  100/120" && elite.color == UIBattleMain.Disabled, "Disabled highlight masked.");
        ui.SetMonsterWindowMonsterNameColor(4, true);
        Check(elite.text == "Lvl. 25 Elite Bandit  100/120" && elite.color == purple, "Duplicate prefix or lost highlight.");
        ordinary.hp = 9;
        RefreshEnemyHp();
        Check(plain.text == "Lvl. 24 Bandit  9/69" && elite.text == "Lvl. 25 Elite Bandit  100/120",
            "Same-name damage crossed enemy slots.");
        ui.SetMonsterWindowMonsterNameColor(1, false);
        ordinary.hp = 39;
        variant.hp = 67;
        RefreshEnemyHp();
        Check(plain.text == "Lvl. 24 Bandit  39/69" && plain.color == UIBattleMain.Disabled &&
            elite.text == "Lvl. 25 Elite Bandit  67/120" && elite.color == purple,
            "Live healing, variant damage or selection colour.");
        ordinary.max_hp = 0;
        ui.SetMonsterWindowMonsterNameColor(1, true);
        Check(plain.text == "Lvl. 24 Bandit" && plain.fontSizeMin == 32 * 0.65f, "Invalid max or stale sizing.");
        ordinary.max_hp = 69;
        plain.text = "双頭のドラゴン";
        ui.SetMonsterWindowMonsterNameColor(1, true);
        Check(plain.text == "Lvl. 24 双頭のドラゴン  39/69", "Translated name changed.");
        plain.text = "";
        ui.SetMonsterWindowMonsterNameColor(1, true);
        Check(plain.text == "", "Empty name exposed.");
        var game = UnifiedPlugin.Router.CurrentGame;
        UnifiedPlugin.Router.CurrentGame = ActiveGame.None;
        elite.text = "Bandit";
        ui.SetMonsterWindowMonsterNameColor(4, true);
        Check(elite.text == "Bandit" && elite.color == UIBattleMain.Normal, "Inactive profile touched.");
        UnifiedPlugin.Router.CurrentGame = game;
        BattleEnemyDisplay.Postfix(ui, -1, true);
        BattleEnemyDisplay.Postfix(ui, 6, true);
        Console.WriteLine($"PASS {game} simultaneous regular and Elite HP, damage, healing, disabled selection and localized name.");
    }

    private static void CheckEffects()
    {
        var white = new Color(1, 1, 1, 0.5f);
        var amber = BattleEnemyDisplay.NameColor(Tier.Veteran, white);
        Check(amber == new Color(1, 0.76f, 0.27f, 0.5f), "Veteran text mismatch.");
        Check(BattleEnemyDisplay.NameColor(Tier.Ordinary, white) == white, "Normal colour changed.");
        foreach (var rank in new[] { Tier.Veteran, Tier.Elite })
        {
            var peak = ToranDiscoveryBattles.Highlight(white, rank, 0.5);
            var trough = ToranDiscoveryBattles.Highlight(white, rank, 1.5);
            Check(peak.a == white.a && trough.a == white.a && peak.r > trough.r && peak.b > trough.b &&
                (rank == Tier.Veteran ? peak.r > 1.5f && peak.b < 0.4f : peak.b > 1.5f && peak.g < 0.6f),
                "Sprite highlight colour, pulse or alpha.");
            var hit = new Color(1, 0, 0, 1);
            Check(ToranDiscoveryBattles.Highlight(hit, rank, 0) == hit, "Hit feedback washed out.");
            Check(ToranDiscoveryBattles.Highlight(default, rank, 1) == default, "Invisible sprite revealed.");
        }
        Check(ToranDiscoveryBattles.Highlight(white, Tier.Ordinary, 1) == white, "Ordinary opponent glowed.");
    }

    private static void CheckVariantLevelGap()
    {
        // A single level 10 opponent, three survivors, no Fortune or scaling.
        // Contributions sampled from the game's 30-entry level-gap table.
        foreach (var (level, index, contribution, ordinary, veteran, elite) in new[]
        {
            (8, 16, 900, 300, 375, 450),
            (10, 14, 200, 66, 83, 99),
            (12, 12, 120, 40, 50, 60),
            (15, 9, 50, 16, 20, 24),
            (18, 6, 15, 5, 6, 8),
            (25, 0, 1, 5, 6, 8)
        })
        {
            int basis = Math.Max(5, contribution / 3);
            Check(ToranEncounterPlan.TableIndex(10, level) == index &&
                ToranEncounterPlan.VariantExperience(basis, contribution, 0) == ordinary &&
                ToranEncounterPlan.VariantExperience(basis, contribution, contribution) == veteran &&
                ToranEncounterPlan.VariantExperience(basis, contribution, 2L * contribution) == elite,
                "Level difference or variant XP changed.");
            Console.WriteLine($"Enemy level 10, fighter {level}, ordinary {ordinary}, veteran {veteran}, elite {elite}.");
        }
    }
}
