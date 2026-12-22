extern alias GSD2;

using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Suikoden2Plugin.Combat;

internal sealed partial class S2BattleLog
{
    private readonly record struct Stats(int Pow, int Mag, int Def, int Mdef, int Agi, int Spd, int Luck);
    private readonly record struct Actor(IntPtr Pointer, int Code, int Hp, int Max, int Display, uint Status,
        int Dead, int Position, Stats? Effective);
    private readonly Actor?[] _actors = new Actor?[12];
    private readonly bool[] _details = new bool[12];
    private int _count;

    private string Slot(int index) => index < 0 || index >= _count ? "?" :
        index < _players ? "P" + (index + 1) : "E" + (index - _players + 1);

    private static int[]? Bytes(Il2CppStructArray<byte>? values)
    {
        if (values is null || values.Count > 32) return null;
        var result = new int[values.Count];
        for (int i = 0; i < result.Length; i++) result[i] = values[i];
        return result;
    }

    private static Stats? Values(Il2CppStructArray<int>? v) => v is { Count: >= 7 }
        ? new(v[0], v[1], v[2], v[3], v[4], v[5], v[6]) : null;

    private static Stats? Values(Il2CppStructArray<ushort>? v) => v is { Count: >= 7 }
        ? new(v[0], v[1], v[2], v[3], v[4], v[5], v[6]) : null;

    private static Actor Read(GSD2.PM_DATA row) => new(row.Pointer, row.chara_id, row.hp, row.max_hp, row.disp_hp,
        row.status, row.dead_flg, row.position, Values(row.calc_para));

    private object[] Remaining()
    {
        var result = new List<object>();
        for (int i = 0; i < _count; i++)
            if (_actors[i] is { } a)
                result.Add(new { slot = Slot(i), id = a.Code, hp = a.Hp, max = a.Max, dead = a.Dead });
        return result.ToArray();
    }

    private void Scan(GSD2.BATTLE_WORK work, string stage)
    {
        if (_limited) return;
        for (int i = work.pm_kazu; i < _count; i++)
        {
            if (_actors[i] is not null) Write("LEFT", new { slot = Slot(i), stage });
            _actors[i] = null;
            _details[i] = false;
        }
        _count = work.pm_kazu;
        for (int i = 0; i < _count; i++) Observe(work, i, stage);
    }

    private void Observe(GSD2.BATTLE_WORK work, int index, string stage)
    {
        if (_limited || (uint)index >= _count || work.pm_data[index] is not { max_hp: > 0 } row) return;
        var now = Read(row);
        var prior = _actors[index];
        _actors[index] = now;
        string slot = Slot(index);
        if (prior is not { } old || old.Pointer != now.Pointer || old.Code != now.Code)
        {
            _details[index] = false;
            Write("ACTOR", new
            {
                slot,
                stage,
                id = now.Code,
                hp = now.Hp,
                max = now.Max,
                display = now.Display,
                dead = now.Dead,
                status = now.Status,
                position = now.Position,
                start = Values(row.base_para),
                bonus = Values(row.para_bonus),
                effective = now.Effective
            });
        }
        else if (old != now)
        {
            // HIT/HEAL already contain their own change. Other HP writes (e.g.
            // poison, elite recovery or a script) are explicit, unattributed deltas.
            Write(old.Hp != now.Hp ? "HP" : "STATE", new
            {
                slot,
                stage,
                before = old.Hp,
                hp = now.Hp,
                max = now.Max,
                display = now.Display,
                dead = now.Dead,
                status = now.Status,
                position = now.Position,
                effective = now.Effective
            });
        }
        if (!_details[index])
            _details[index] = index < _players ? Party(work, row, index) : Enemy(work, row, index);
    }

    private bool Party(GSD2.BATTLE_WORK work, GSD2.PM_DATA row, int index)
    {
        if (work.c_varia_dat is not { } members || index >= members.Count || members[index] is not { level: > 0 } member)
            return false;
        int role = row.chara_id;
        int donor = _run.MapDisplayId(role);
        var items = new List<object>();
        if (member.item_eqp is { } equipment)
            for (int i = 0; i < Math.Min(3, equipment.Count); i++)
                if (equipment[i] is { } item)
                    items.Add(new { index = i, id = item.item_no, flags = item.use_cnt, armor = (item.use_cnt & 0x70) == 0x10 });
        Write("PARTY", new
        {
            slot = Slot(index),
            role,
            donor,
            character = Gsd2CharacterCatalog.IsKnownCharacter(donor) ? Gsd2CharacterCatalog.GetName(donor) : null,
            level = member.level,
            xp = member.exp,
            baseStats = Bytes(member.para),
            mp = Bytes(member.mp),
            weaponLevel = member.buki_lv,
            weaponRune = member.buki_mon,
            runes = Bytes(member.mon_eqp),
            armor = Bytes(member.bogu_eqp),
            items
        });
        return true;
    }

    private static GSD2.MONSTER_DATA? Definition(GSD2.BATTLE_DATA? bank, string key)
    {
        if (bank?.monster_data is not { } rows || string.IsNullOrEmpty(key)) return null;
        for (int i = 0; i < Math.Min(256, rows.Count); i++)
            if (rows[i] is { } row && row.id == key) return row;
        return null;
    }

    private static object? Describe(GSD2.MONSTER_DATA? enemy)
    {
        if (enemy is null) return null;
        var moves = new List<object>();
        if (enemy.attack_data is { } table)
            for (int i = 0; i < Math.Min(4, table.Count); i++)
                if (table[i] is { } move)
                    moves.Add(new
                    {
                        index = i,
                        type = move.attack_type,
                        chance = move.attack_prob,
                        power = move.attack,
                        flags = move.attack_zokusei,
                        properties = move.attack_seishitsu,
                        uses = move.kaisu,
                        tech = move.tech,
                        status = move.status,
                        statusChance = move.status_prob,
                        function = move.attack_func_index
                    });
        return new
        {
            enemy.id,
            nameId = enemy.name_id,
            enemy.level,
            enemy.hp,
            stats = Values(enemy.para),
            potch = enemy.mochi_kin,
            flags = enemy.seishitsu_flg,
            moves
        };
    }

    private bool Enemy(GSD2.BATTLE_WORK work, GSD2.PM_DATA row, int index)
    {
        int code = row.chara_id;
        if (work.monster_data is not { } enemies || code >= enemies.Count || enemies[code] is not { level: > 0 } enemy ||
            GSD2.OldSrcBase.game_work?.sys_work?.battle_data is not { } bank) return false;
        var origin = Gsd2StoryEncounters.CombatOrigin(bank);
        string local = Gsd2StoryEncounters.RewardKey(code, enemy);
        Write("ENEMY", new
        {
            slot = Slot(index),
            code,
            tier = Gsd2StoryEncounters.RewardTier(code, enemy).ToString(),
            ability = Gsd2StoryEncounters.AbilityName(code, row.Pointer, enemy),
            local = Describe(Definition(origin.Local, local)),
            native = Describe(Definition(origin.Native, enemy.id)),
            scaled = Describe(Definition(bank, enemy.id)),
            live = Describe(enemy),
            hp = row.hp,
            max = row.max_hp,
            affinities = Bytes(enemy.aisyo),
            resistance = Bytes(enemy.taisei)
        });
        return true;
    }
}
