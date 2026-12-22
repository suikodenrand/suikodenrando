extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using ShareUI.Battle;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

namespace SuikodenRandomizer.Unified;

// Both engines write the name and then set the cell's default/disabled
// colour. Cursor changes may repeat only the second call.
[HarmonyPatch(typeof(UIBattleMain), nameof(UIBattleMain.SetMonsterWindowMonsterNameColor))]
internal static class BattleEnemyDisplay
{
    private static bool _warned;
    internal readonly record struct Enemy(int Level, Tier Rank, int Hp, int Maximum, IntPtr Battle, IntPtr Actor, int Code, string? Ability = null)
    {
        internal bool HasHp => Hp > 0 && Hp <= Maximum;
    }

    // Remember the unmodified localized name for colour-only calls. Only a live
    // enemy keeps a label reference between calls. Never use a name as an actor ID.
    private sealed record Row(IntPtr Cell, string Name, string Caption, Enemy Enemy, long Generation, float Minimum)
    {
        internal TMPro.TextMeshProUGUI? Watch;
    }
    private static readonly Row?[] Rows = new Row?[6];
    private static double _nextRefresh;
    private static bool _watching;

    private static Enemy Read(int row) => UnifiedPlugin.Router.CurrentGame switch
    {
        ActiveGame.Gsd1 when AvatarRuntime.Current is { IsAdmitted: true } => First(row),
        ActiveGame.Gsd2 when Gsd2Runtime.Current is { IsAdmitted: true } => Second(row),
        _ => default
    };

    private static string Caption(string name, Enemy enemy)
    {
        string title = enemy.Ability is { Length: > 0 } trait ? trait + " " : enemy.Rank switch { Tier.Veteran => "Veteran ", Tier.Elite => "Elite ", _ => "" };
        return enemy.HasHp
            ? FormattableString.Invariant($"Lvl. {enemy.Level} {title}{name}  {enemy.Hp}/{enemy.Maximum}")
            : FormattableString.Invariant($"Lvl. {enemy.Level} {title}{name}");
    }

    [HarmonyPostfix]
    internal static void Postfix(UIBattleMain __instance, int __0, bool __1)
    {
        try
        {
            if ((uint)__0 >= Rows.Length) return;
            var previous = Rows[__0];
            if (previous != null) previous.Watch = null;
            if (__instance.m_monster?.m_monsterList is not { } rows ||
                __0 >= rows.Count || rows[__0]?.m_textMeshList is not { Count: > 0 } texts ||
                texts[0] is not { } label || string.IsNullOrWhiteSpace(label.text)) return;
            var enemy = Read(__0);
            if (enemy.Level <= 0) return;
            string text = label.text;
            string name = previous?.Cell == label.Pointer && previous.Caption == text ? previous.Name : text;
            if (name.StartsWith("Lvl. ", StringComparison.Ordinal)) return;
            if (!label.enableAutoSizing && label.fontSize > 0)
            {
                label.fontSizeMax = label.fontSize;
                label.fontSizeMin = label.fontSize * 0.65f;
                label.enableAutoSizing = true;
            }
            float minimum = previous?.Cell == label.Pointer ? previous.Minimum : label.fontSizeMin;
            if (label.enableAutoSizing && label.fontSizeMax > 0)
                label.fontSizeMin = enemy.HasHp || enemy.Rank != Tier.Ordinary
                    ? Math.Min(minimum, label.fontSizeMax * (enemy.HasHp ? 0.4f : 0.55f)) : minimum;
            long generation = UnifiedPlugin.Router.Generation;
            if (previous?.Cell != label.Pointer || previous.Enemy != enemy || previous.Name != name || previous.Generation != generation)
                previous = new(label.Pointer, name, Caption(name, enemy), enemy, generation, minimum);
            if (text != previous.Caption) label.text = previous.Caption;
            Rows[__0] = previous;
            if (enemy.HasHp)
            {
                previous.Watch = label;
                _watching = true;
            }
            if (__1 && enemy.Rank != Tier.Ordinary)
                label.color = NameColor(enemy.Rank, label.color);
        }
        catch (Exception error) { Warn(error); }
    }

    internal static void Clear()
    {
        Array.Clear(Rows, 0, Rows.Length);
        _nextRefresh = 0;
        _watching = false;
    }

    // The native window can stay open across HP commits. Poll just its live
    // rows, without touching selection, disabled colours or pending damage.
    internal static void Refresh()
    {
        try
        {
            if (!_watching) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextRefresh) return;
            _nextRefresh = now + 0.1;
            _watching = false;
            for (int i = 0; i < Rows.Length; i++)
            {
                if (Rows[i] is not { Watch: { } label } row) continue;
                if (row.Generation != UnifiedPlugin.Router.Generation || label == null)
                {
                    Rows[i] = null;
                    continue;
                }
                if (!label.isActiveAndEnabled)
                {
                    _watching = true;
                    continue;
                }
                var current = Read(i);
                if (!current.HasHp || current.Battle != row.Enemy.Battle || current.Actor != row.Enemy.Actor ||
                    current.Code != row.Enemy.Code || label.text != row.Caption)
                {
                    row.Watch = null;
                    continue;
                }
                _watching = true;
                if (current == row.Enemy) continue;
                string caption = Caption(row.Name, current);
                label.text = caption;
                Rows[i] = row with { Enemy = current, Caption = caption };
            }
        }
        catch (Exception error) { Clear(); Warn(error); }
    }

    private static void Warn(Exception error)
    {
        if (_warned) return;
        _warned = true;
        UnifiedPlugin.HostLog.LogWarning("Enemy list update skipped. " + error.Message);
    }

    // MakeMonsterWindow walks the live prefix of two parallel arrays.
    // The position is one-based and the slot is an absolute combatant index.
    internal static Enemy First(int row)
    {
        if (GSD1.BattleBase.window_work is not { monster_window_data: { } slots, monster_position_data: { } positions } ||
            GSD1.BattleBase.battle_work is not
            {
                nokori_monster: >= 1 and <= 6, pm_data: { } actors,
                b_chara: { } views, monster_data_table: { } table
            } battle ||
            slots.Count < battle.nokori_monster || positions.Count < battle.nokori_monster) return default;
        int slot = -1;
        for (int i = 0; i < battle.nokori_monster; i++)
        {
            if (positions[i] != row + 1) continue;
            if (slot != -1) return default;
            slot = slots[i];
        }
        if (slot <= battle.player_kazu || slot > battle.pm_kazu || slot >= actors.Count || slot >= views.Count ||
            actors[slot] is not { hp: > 0, dead_flg: 0 } actor || actor.kougeki_position != row + 1 ||
            views[slot] is not { chara_id: > 0 } view) return default;
        int id = view.chara_id;
        return id <= table.Count && table[id - 1] is { level: > 0 } monster
            ? new Enemy(monster.level, ToranDiscoveryBattles.TierFor(id), actor.hp,
                actor.max_hp, battle.Pointer, actor.Pointer, id, ToranDiscoveryBattles.AbilityName(id, actor.Pointer)) : default;
    }

    // UpdateUnitWindow addresses rear cells 3 positions after front cells.
    // S2 indexes both combatants and definitions directly.
    internal static Enemy Second(int row)
    {
        if (GSD2.BattleManager.Instance?.battle_work is not { pm_data: { } actors, monster_data: { } table } battle ||
            battle.player_kazu < 0 || battle.pm_kazu > actors.Count || battle.pm_kazu - battle.player_kazu > 6) return default;
        Enemy result = default;
        for (int slot = battle.player_kazu; slot < battle.pm_kazu; slot++)
        {
            if (actors[slot] is not { } actor || actor.DeadCheck() ||
                actor.GetPosition(true) - 1 + (actor.CheckRowFormation(2) ? 3 : 0) != row) continue;
            int id = actor.chara_id;
            if (result.Level != 0 || id >= table.Count || table[id] is not { level: > 0 } monster) return default;
            result = new Enemy(monster.level, Gsd2StoryEncounters.RewardTier(id, monster), actor.hp,
                actor.max_hp, battle.Pointer, actor.Pointer, id, Gsd2StoryEncounters.AbilityName(id, actor.Pointer, monster));
        }
        return result;
    }

    internal static Color NameColor(Tier tier, Color native) => tier switch
    {
        Tier.Veteran => new Color(1f, 0.76f, 0.27f, native.a),
        Tier.Elite => new Color(0.86f, 0.60f, 1f, native.a),
        _ => native
    };
}
