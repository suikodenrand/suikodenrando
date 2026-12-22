using System;
using System.Collections.Generic;
using Ability = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Ability;
using Trait = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Trait;

namespace SuikodenRandomizer.AvatarPlugin;

// Lifetime is the admitted encounter. Store no native wrappers. Species own
// the roll, individual combatants own their charges, caps and random streams.
internal sealed class VariantBattle
{
    internal enum Strike { Other, Physical, Magic }
    private sealed class Unit
    {
        internal IntPtr Pointer;
        internal int Code, Maximum, Hp, Defense, Available;
        internal Trait Trait;
        internal Ability Kind => Trait.Kind;
        internal bool SeenAlive, Fallen, Spent;
        internal int Guarded = -1, Charging = -1;
        internal int Reflected, Drained, RegenRounds;
        internal Strike Last;
        internal uint Random;

        internal bool Chance(int percent)
        {
            // A local stream never advances either game's battle randomizer.
            Random = unchecked(Random * 1664525u + 1013904223u);
            return (Random >> 8) % 100 < percent;
        }
    }

    private readonly Dictionary<int, Trait> _traits = new();
    private readonly Unit[] _units = new Unit[12];
    private IntPtr _work;
    private int _players, _count, _round = -1, _boundary = -1;
    private int _martyrs;
    private bool _loss;
    private (int Source, int Target, Strike Type, int Amount) _roll;

    internal VariantBattle()
    {
        for (int i = 0; i < _units.Length; i++) _units[i] = new();
    }

    internal void Assign(int code, Trait trait) => _traits[code] = trait;

    internal string? Name(int code, IntPtr actor)
    {
        if (!_traits.TryGetValue(code, out var trait)) return null;
        for (int i = _players; i < _count; i++)
        {
            var unit = _units[i];
            if (actor == IntPtr.Zero || unit.Pointer != actor) continue;
            if (unit.Code != code) return null;
            if (unit.Charging >= 0 && !unit.Spent) return "Charged Strike (ready)";
        }
        return trait.Name;
    }

    internal bool Begin(IntPtr work, int players, int count, int round)
    {
        if (work == IntPtr.Zero || players is < 1 or > 6 || count - players is < 1 or > 6 || round < 0) return false;
        if (_work == IntPtr.Zero) (_work, _players, _count) = (work, players, count);
        if (_work != work || _players != players || _count != count || round < _round) return false;
        if (round == _round) return true;
        _round = round;
        _roll = default;
        for (int i = 0; i < count; i++)
        {
            var u = _units[i];
            u.Reflected = 0;
            u.Last = Strike.Other;
        }
        return true;
    }

    // HP here excludes already queued damage. Available is the amount a
    // secondary hit can safely take without killing or altering a pending KO.
    internal bool Sync(int slot, IntPtr actor, int code, int hp, int max, int defense, int available, bool killed)
    {
        if ((uint)slot >= _count || actor == IntPtr.Zero || max <= 0) return false;
        var u = _units[slot];
        if (u.Pointer == IntPtr.Zero)
        {
            (u.Pointer, u.Code, u.Maximum) = (actor, code, max);
            if (slot >= _players) u.Trait = _traits.GetValueOrDefault(code);
            u.Random = u.Trait.Seed ^ unchecked((uint)(slot + 1) * 2654435761u);
        }
        if (u.Pointer != actor || u.Code != code || u.Maximum != max) return false;
        u.Hp = killed ? 0 : Math.Clamp(hp, 0, max);
        u.Available = Math.Max(0, Math.Min(u.Hp - 1, available));
        u.Defense = Math.Clamp(defense, 0, 999);
        if (u.Hp > 0) u.SeenAlive = true;
        if (slot >= _players && killed && u.SeenAlive && !u.Fallen)
        {
            u.Fallen = _loss = true;
            if (u.Kind == Ability.Martyr) _martyrs++;
        }
        return true;
    }

    private bool Opponents(int source, int target) => (uint)source < _count && (uint)target < _count &&
        (source < _players) != (target < _players) && _units[source].Hp > 0 && _units[target].Hp > 0;

    internal bool Resist(int target) => target >= _players && target < _count && _units[target] is
    { Hp: > 0, Kind: Ability.Stubborn } u && u.Chance(50);

    // Use the game's ordinary miss path. No turn queue, animation or timer edits.
    internal bool Miss(int source, int target, bool chargeable)
    {
        _roll = default;
        if (!Opponents(source, target)) return false;
        var u = _units[source];
        if (chargeable && u.Kind == Ability.ChargedStrike && !u.Spent)
        {
            if (u.Charging < 0) u.Charging = _round;
            return u.Charging == _round;
        }
        return _units[target].Kind == Ability.QuickReflexes && _units[target].Chance(10);
    }

    // An attack calculation qualifies exactly one matching damage event.
    // Raw, percentage, instant-death and status callbacks never earn offense.
    internal void Roll(int source, int target, Strike type, int amount)
    {
        _roll = Opponents(source, target) && amount is > 0 and <= short.MaxValue
            ? (source, target, type, amount) : default;
    }

    internal readonly record struct Impact(int Source, int Target, Strike Type, int Requested,
        int Guard, int Intercepted, bool LastStand, bool Charge);

    internal Impact Prepare(int source, int target, int amount, int resistance = 0)
    {
        var roll = _roll;
        _roll = default;
        if (amount is <= 0 or > short.MaxValue || resistance is < 0 or > 2) return default;
        // S1's display function has no source parameter. Its calculation knows
        // the actual attacker even for counters and attacks made out of turn.
        if (source == -1 && roll.Type != Strike.Other && roll.Target == target) source = roll.Source;
        if (!Opponents(source, target)) return default;
        var a = _units[source];
        var b = _units[target];
        var type = roll.Source == source && roll.Target == target ? roll.Type : Strike.Other;
        if (source >= _players)
        {
            if (type != Strike.Physical || amount != roll.Amount && amount != 2 * roll.Amount) return default;
            bool charge = a.Kind == Ability.ChargedStrike && !a.Spent && a.Charging >= 0 && a.Charging < _round;
            int bonus = a.Kind switch
            {
                Ability.Aggressive => 10,
                Ability.Vengeful when _loss && !a.Fallen => 10,
                Ability.Enraged when a.Hp * 10 < a.Maximum * 3 => 15,
                Ability.ChargedStrike when charge => 30,
                _ => 0
            };
            // Leave room for the native elemental weakness multiplier.
            if (amount > short.MaxValue / 2) return default;
            int boosted = Math.Min(short.MaxValue / 2, amount + amount * Math.Min(bonus, a.Trait.OffensiveLimit) / 100);
            return new(source, target, type, boosted, -1, 0, false, charge);
        }

        int effective = resistance switch { 1 => amount * 2, 2 => amount / 2, _ => amount };
        if (effective is <= 0 or > short.MaxValue) return default;
        int percent = b.Kind switch
        {
            Ability.Armored when type == Strike.Physical => 85,
            Ability.SpellResistant when type == Strike.Magic => 80,
            Ability.Adaptive when type != Strike.Other && type == b.Last => 75,
            Ability.Aggressive => 115,
            Ability.Enraged when b.Hp * 10 < b.Maximum * 3 => 120,
            _ => 100
        };
        int guard = -1;
        bool commander = false;
        for (int i = _players; i < _count; i++)
        {
            var ally = _units[i];
            if (i == target || ally.Hp <= 0) continue;
            commander |= ally.Kind == Ability.Commander;
            if (guard < 0 && ally.Available > 0 &&
                (ally.Kind == Ability.Guardian && ally.Guarded != _round || ally.Kind == Ability.Protective && !ally.Spent))
                guard = i;
        }
        // Apply a single extra tenth of the live defense at the damage step.
        // Never change a shared monster definition or a party member's stats.
        int armor = commander && type == Strike.Physical ? b.Defense / 10 : 0;
        int damage = Math.Clamp((effective - armor) * percent / 100, 1, short.MaxValue);
        int intercept = 0;
        if (guard >= 0)
        {
            var ally = _units[guard];
            intercept = Math.Min(ally.Available, damage / (ally.Kind == Ability.Guardian ? 2 : 4));
            damage -= intercept;
        }
        bool last = b.Kind == Ability.Unyielding && !b.Spent && damage >= b.Hp;
        if (last) damage = b.Hp - 1;
        // S2 applies the elemental factor after this hook. Preserve the exact
        // original input on a no-op, including odd half-resisted values.
        int requested = damage == effective ? amount : resistance switch
        {
            1 => last ? damage / 2 : Math.Max(1, damage / 2),
            2 => Math.Min(short.MaxValue, damage * 2),
            _ => damage
        };
        return new(source, target, type, requested, guard, intercept, last, false);
    }

    // Called only after the native routine confirms the hit. Secondary costs
    // bypass the damage hooks and cannot recurse, kill or generate loot.
    internal void Commit(Impact hit, int actual, Action<int, int> pay)
    {
        var a = _units[hit.Source];
        var b = _units[hit.Target];
        if (hit.LastStand && (actual > 0 || hit.Requested == 0)) b.Spent = true;
        if (actual <= 0) return;
        int damage = Math.Min(b.Hp, actual);
        if (hit.Charge) a.Spent = true;
        if (hit.Type != Strike.Other) b.Last = hit.Type;
        if (hit.Intercepted > 0)
        {
            var guard = _units[hit.Guard];
            guard.Guarded = _round;
            guard.Spent = true;
            pay(hit.Guard, hit.Intercepted);
        }
        if (b.Kind == Ability.Thorns && hit.Type == Strike.Physical)
        {
            int cost = Math.Min(Math.Min(a.Available, damage / 10), a.Maximum / 20 - a.Reflected);
            if (cost <= 0) return;
            a.Reflected += cost;
            pay(hit.Source, cost);
        }
        if (a.Kind == Ability.Vampiric)
            a.Drained = Math.Min(a.Maximum / 20, a.Drained + damage / 5);
    }

    internal void Boundary(Action<int, int> heal)
    {
        if (_boundary == _round) return;
        bool initial = _boundary < 0;
        _boundary = _round;
        int martyrs = _martyrs;
        _martyrs = 0;
        for (int i = _players; i < _count; i++)
        {
            var u = _units[i];
            int gain = u.Drained;
            u.Drained = 0;
            if (u.Hp <= 0 || u.Fallen) continue;
            if (u.Kind == Ability.Regenerating && !initial && u.RegenRounds++ < 3)
                gain += u.Maximum * 3 / 100;
            if (u.Kind == Ability.SecondWind && !u.Spent && u.Hp <= u.Maximum / 2)
            {
                u.Spent = true;
                gain += Math.Max(1, u.Maximum / 10);
            }
            gain += martyrs * (u.Maximum / 10);
            gain = Math.Min(gain, u.Maximum - u.Hp);
            if (gain > 0) heal(i, gain);
        }
    }
}
