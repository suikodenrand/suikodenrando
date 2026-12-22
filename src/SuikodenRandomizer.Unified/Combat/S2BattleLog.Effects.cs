extern alias GSD2;

using System;

namespace SuikodenRandomizer.Suikoden2Plugin.Combat;

internal sealed partial class S2BattleLog
{
    // The native reaction routines change hp immediately. The displayed number
    // and disp_hp update during playback, sometimes many callbacks later.
    internal readonly record struct Before(string Battle, int Source, int Target, IntPtr Actor, IntPtr Victim,
        int Code, int Hp, uint Status, int Dead, int? Calculation, bool? Critical);

    private readonly record struct Roll(int Seq, int Source, int Target, IntPtr Actor, IntPtr Victim, bool? Critical = null);
    private Roll? _lastRoll;

    private Roll? Adjacent(int source, int target, IntPtr actor, IntPtr victim) =>
        _lastRoll is { } roll && roll.Source == source && roll.Target == target &&
        roll.Actor == actor && roll.Victim == victim && roll.Seq + (roll.Critical.HasValue ? 1 : 0) == _seq ? roll : null;

    private static int Index(GSD2.BATTLE_WORK work, GSD2.PM_DATA actor)
    {
        int i = actor.chara_no;
        return (uint)i < work.pm_kazu && work.pm_data[i]?.Pointer == actor.Pointer ? i : -1;
    }

    private static object Command(GSD2.PM_DATA actor) => new
    {
        action = actor.c_koudou,
        item = actor.c_item,
        rune = actor.c_monsyo,
        mode = actor.c_mode,
        selected = actor.c_mokuhyo,
        position = actor.position,
        hp = actor.hp,
        status = actor.status,
        effective = Values(actor.calc_para)
    };

    internal static Before? Capture(GSD2.PM_DATA actor, int target)
    {
        Before? snapshot = null;
        Record((log, work) =>
        {
            int source = Index(work, actor);
            if (log._limited || source < 0 ||
                (uint)target >= work.pm_kazu || work.pm_data[target] is not { } victim) return;
            if (log._count != work.pm_kazu) log.Scan(work, "slots");
            log.Observe(work, source, "before effect");
            log.Observe(work, target, "before effect");
            var roll = log.Adjacent(source, target, actor.Pointer, victim.Pointer);
            log._lastRoll = null;
            snapshot = new(log._id, source, target, actor.Pointer, victim.Pointer, victim.chara_id, victim.hp,
                victim.status, victim.dead_flg, roll?.Seq, roll?.Critical);
        });
        return snapshot;
    }

    internal static void Result(Before? before, GSD2.ACTION_DATA? action, string kind,
        int? requested, int returned, int? reaction = null, int? element = null)
    {
        if (before is not { } pre) return;
        Record((log, work) =>
        {
            if (pre.Battle != log._id || pre.Source >= work.pm_kazu || pre.Target >= work.pm_kazu ||
                work.pm_data[pre.Source] is not { } actor || actor.Pointer != pre.Actor ||
                work.pm_data[pre.Target] is not { } row || row.Pointer != pre.Victim || row.chara_id != pre.Code) return;
            var now = Read(row);
            log._actors[pre.Target] = now;
            log.Write(kind, new
            {
                source = log.Slot(pre.Source),
                target = log.Slot(pre.Target),
                actionOwner = log.Slot(action?.chara_no ?? -1),
                actionType = action?.action_type,
                command = Command(actor),
                pre.Calculation,
                critical = pre.Critical,
                requested,
                returned,
                reaction,
                element,
                before = pre.Hp,
                hp = now.Hp,
                max = now.Max,
                delta = now.Hp - pre.Hp,
                display = now.Display,
                statusBefore = pre.Status,
                status = now.Status,
                deadBefore = pre.Dead,
                dead = now.Dead,
                knockout = pre.Hp > 0 && now.Hp <= 0,
                revived = pre.Hp <= 0 && now.Hp > 0,
                effective = now.Effective
            });
        });
    }

    internal static void Calculate(GSD2.PM_DATA actor, int target, int result, string kind,
        int? mode = null, GSD2.MAGI_DATA? spell = null, int? input = null) => Record((log, work) =>
    {
        int source = Index(work, actor);
        if (log._limited || source < 0 || (uint)target >= work.pm_kazu || work.pm_data[target] is not { } victim) return;
        if (log._count != work.pm_kazu) log.Scan(work, "slots");
        log.Observe(work, source, "calculation");
        log.Observe(work, target, "calculation");
        var attack = Values(actor.calc_para);
        var defense = Values(victim.calc_para);
        GSD2.MONSTER_ATTACK_DATA? move = null;
        if (kind == "enemy" && mode is >= 0 and < 4 && work.monster_data is { } table && actor.chara_id < table.Count &&
            table[actor.chara_id]?.attack_data is { } moves && mode.Value < moves.Count)
            move = moves[mode.Value];
        // In CalcMonsterDamage the physical bit, not the action family,
        // controls whether the native calculation uses DEF or MAG and MDEF.
        bool? physical = move is null ? null : (move.attack_zokusei & 0x10) != 0;
        int? margin = physical switch
        {
            true => move!.attack - defense?.Def,
            false => move!.attack + attack?.Mag - defense?.Mdef,
            _ => null
        };
        log.Write("ROLL", new
        {
            source = log.Slot(source),
            target = log.Slot(target),
            kind,
            mode,
            input,
            result,
            type = move?.attack_type,
            power = move?.attack,
            flags = move?.attack_zokusei,
            physical,
            margin,
            magicNameId = spell?.name,
            spellPower = spell?.eff_val,
            element = spell?.atrb,
            command = Command(actor),
            defense,
            hp = victim.hp,
            max = victim.max_hp,
            status = victim.status
        });
        log._lastRoll = new(log._seq, source, target, actor.Pointer, victim.Pointer);
    });

    // Normal attacks check for a critical after calculating damage. Only join
    // consecutive observations with the same two native participants.
    internal static void Critical(GSD2.PM_DATA actor, int target, bool result) => Record((log, work) =>
    {
        int source = Index(work, actor);
        if (source < 0 || (uint)target >= work.pm_kazu || work.pm_data[target] is not { } victim) return;
        var roll = log.Adjacent(source, target, actor.Pointer, victim.Pointer);
        log._lastRoll = roll is { Critical: null } current ? current with { Critical = result } : null;
        log.Write("CRITICAL", new
        {
            source = log.Slot(source),
            target = log.Slot(target),
            calculation = log._lastRoll?.Seq,
            critical = result
        });
    });

    internal static void Affinity(GSD2.PM_DATA actor, int element, int power, int adjusted) => Record((log, work) =>
    {
        int index = Index(work, actor);
        if (index >= 0) log.Write("AFFINITY", new { source = log.Slot(index), element, power, adjusted });
    });

    internal static void HitCheck(GSD2.PM_DATA actor, int target, int result) => Record((log, work) =>
    {
        int index = Index(work, actor);
        if (index < 0 || (uint)target >= work.pm_kazu) return;
        log._lastRoll = null;
        log.Write("CHECK", new { source = log.Slot(index), target = log.Slot(target), result, hit = result != 0, command = Command(actor) });
    });

    // This is the number the native game submitted to its renderer. It is
    // distinct from both precomputed HP and the earlier reaction queue.
    internal static void Popup(GSD2.BATTLE_CHARA view, ushort raw, int type, bool accepted) => Record((log, work) =>
    {
        int target = view.chara_no;
        if ((uint)target >= work.pm_kazu || work.b_chara is not { } views || target >= views.Count ||
            views[target]?.Pointer != view.Pointer || work.pm_data[target] is not { } row) return;
        log.Write("POPUP", new
        {
            target = log.Slot(target),
            raw,
            amount = raw & 0x7fff,
            highBit = (raw & 0x8000) != 0,
            type,
            accepted,
            hp = row.hp,
            display = row.disp_hp,
            max = row.max_hp
        });
    });

    internal static void Playback(GSD2.PM_DATA actor, int index) => Record((log, work) =>
    {
        int source = Index(work, actor);
        if (source < 0 || actor.action_data is not { reaction_data: { } reactions } action ||
            (uint)index >= reactions.Count || reactions[index] is not { } reaction ||
            (uint)reaction.mokuhyo >= work.pm_kazu || work.pm_data[reaction.mokuhyo] is not { } target) return;
        log.Write("PLAYBACK", new
        {
            source = log.Slot(source),
            target = log.Slot(reaction.mokuhyo),
            index,
            actionType = action.action_type,
            reaction = reaction.reaction_type,
            amount = reaction.damage,
            secondary = reaction.sub_damage,
            status = reaction.reaction_status,
            hp = target.hp,
            display = target.disp_hp,
            max = target.max_hp,
            displayDamage = target.disp_damage
        });
    });
}
