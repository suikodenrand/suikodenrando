extern alias GSD1;

using System;
using System.IO;
using System.Text;
using HarmonyLib;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    // S1 damage_disp adds a signed amount to PM_DATA.damage. battle_main
    // later applies the whole batch to hp, clamps it, and clears damage.
    // Keep per-call amounts and actual HP confirmations separate.
    private sealed partial class CombatJournal
    {
        private readonly StringBuilder _lines = new();
        private readonly int[] _hp = new int[13];
        private readonly IntPtr[] _actors = new IntPtr[13];
        private readonly int[] _hits = new int[13];
        private readonly string _file = Path.Combine(AvatarRuntime.Folder, "s1-combat.log");
        private readonly int _players;
        private readonly int _count;
        private readonly IntPtr _work;
        private readonly IntPtr _party;
        private int _events;
        private int _sequence;
        private int _round;
        private bool _finished;

        internal CombatJournal(Encounter state, GSD1.BATTLE_WORK work)
        {
            _players = work.player_kazu;
            _count = work.pm_kazu;
            _work = work.Pointer;
            _party = work.pm_data.Pointer;
            _round = work.battle_kaisuu;
            Directory.CreateDirectory(AvatarRuntime.Folder);
            if (File.Exists(_file) && new FileInfo(_file).Length > 2 * 1024 * 1024)
                File.Move(_file, _file + ".previous", true);
            Write($"BEGIN {state.Source.id}[{state.Row}] encounter={state.Donor?.Bank ?? state.Source.id} difficulty={state.Rules.Difficulty}");
        }

        private string Slot(int i) => i <= 0 || i > _count ? "?" : i <= _players ? "P" + i : "E" + (i - _players);

        private void Write(string message)
        {
            if (_finished) return;
            if (++_events >= 2048)
            {
                _finished = true;
                message = "LIMIT further events suppressed for this battle";
            }
            _lines.Append(DateTime.UtcNow.ToString("O")).Append(" round=").Append(_round).Append(' ').AppendLine(message);
        }

        private string Enemies()
        {
            var text = new StringBuilder();
            for (int i = _players + 1; i <= _count; i++)
                text.Append(' ').Append(Slot(i)).Append('=').Append(_actors[i] == IntPtr.Zero ? "?" : _hp[i].ToString());
            return text.ToString();
        }

        internal bool Matches(GSD1.BATTLE_WORK work) => !_finished && work.Pointer == _work &&
            work.pm_data.Pointer == _party && work.player_kazu == _players && work.pm_kazu == _count;

        internal void Flush()
        {
            if (_lines.Length == 0) return;
            File.AppendAllText(_file, _lines.ToString());
            _lines.Clear();
        }

        internal void Observe(Encounter state, GSD1.BATTLE_WORK work, bool end, bool beforeHit)
        {
            _round = work.battle_kaisuu;
            var rows = work.pm_data;
            for (int i = 1; i <= _count; i++)
            {
                if (rows[i] is not { max_hp: > 0 } row) continue;
                int hp = row.hp;
                if (_actors[i] != row.Pointer)
                {
                    _actors[i] = row.Pointer;
                    _hits[i] = 0;
                    _hp[i] = hp;
                    string details = "";
                    if (i > _players && work.b_chara is { } views && i < views.Count &&
                        views[i] is { chara_id: > 0 } view && state.Ground?.monster_data is { } table &&
                        view.chara_id <= table.Count && table[view.chara_id - 1] is { } definition)
                    {
                        var stats = definition.noryoku;
                        string combat = stats is { Count: >= 5 } ? $" STR={stats[0]} MAG={stats[4]}" : "";
                        details = $" id={definition.id} level={definition.level} tier={TierFor(view.chara_id)}{combat}";
                        if (AbilityName(view.chara_id, row.Pointer) is { } ability) details += $" ability={ability}";
                    }
                    Write($"ACTOR {Slot(i)} hp={hp}/{row.max_hp}{details}");
                }
                else if (hp != _hp[i] || (_hits[i] > 0 && row.damage == 0))
                {
                    int delta = hp - _hp[i];
                    Write($"HP {Slot(i)} {_hp[i]}->{hp}/{row.max_hp} change={delta:+0;-0;0} events={_hits[i]}" +
                        (hp == 0 ? " KO" : ""));
                    _hp[i] = hp;
                    if (row.damage == 0) _hits[i] = 0;
                }
                if (i <= _players && !_recorded[i])
                    RecordMember(state, work, row, i, end || beforeHit || _round > 1);
            }
            if (end)
            {
                Write("END remaining" + Enemies());
                _finished = true;
            }
            if (_lines.Length != 0 && !end) Write("REMAINING" + Enemies());
            Flush();
        }

        internal void Hit(GSD1.BATTLE_WORK work, int target, int requested, int before, GSD1.PM_DATA row)
        {
            if (_actors[target] != row.Pointer) return;
            int amount = unchecked((short)(row.damage - before));
            int acting = work.battle_chara_no;
            string command = acting > 0 && acting <= _count && work.pm_data[acting] is { } actor
                ? $" command={actor.c_koudou} itemOrSkill={actor.c_item}" : "";
            string kind = amount > 0 ? "HIT" : amount < 0 ? "HEAL" : "ZERO";
            _hits[target]++;
            Write($"{kind} #{++_sequence} acting={Slot(acting)}{command} target={Slot(target)} requested={requested} " +
                $"queued={amount} hpBeforeBatch={row.hp}/{row.max_hp} pending={row.damage} " +
                $"projected={Math.Clamp((int)row.hp - row.damage, 0, (int)row.max_hp)}");
            Flush();
        }
    }

    // No native references are held by the journal. Discard it with its
    // encounter, and disable just this recording on any diagnostic failure.
    internal static int ObserveCombat(int target = 0, int requested = 0, int before = int.MinValue, bool end = false)
    {
        if (_current is not { JournalOff: false, Ground: { } ground, Modern: false, Training: false, Patrol: null } state)
            return int.MinValue;
        try
        {
            if (AvatarRuntime.Current is not { IsAdmitted: true, IsFixedRoster: false, Discovery: null } run ||
                !state.Rules.StoryProfiles || GSD1.OldSrcBase.game_work is not { battle_data: { } owner } game ||
                owner.battle_ground?.Pointer != ground.Pointer ||
                !state.Owns(run, owner, game.war_no, GSD1.ChapterManager.GR1Instance?.activeChapter?.Pointer ?? IntPtr.Zero) ||
                GSD1.BattleBase.battle_work is not { player_kazu: >= 1 and <= 6, monster_kazu: >= 1 and <= 6, pm_data: { } rows } work ||
                work.pm_kazu != work.player_kazu + work.monster_kazu || rows.Count <= work.pm_kazu ||
                target < 0 || target > work.pm_kazu || (end && state.Journal is null)) return int.MinValue;
            var journal = state.Journal ??= new CombatJournal(state, work);
            if (!journal.Matches(work)) return int.MinValue;
            if (before == int.MinValue) journal.Observe(state, work, end, target > 0);
            if (target > 0 && rows[target] is { max_hp: > 0 } row)
            {
                if (before != int.MinValue) journal.Hit(work, target, requested, before, row);
                return row.damage;
            }
        }
        catch (Exception error)
        {
            state.JournalOff = true;
            try { state.Campaign.Trace("S1 combat logging paused for this battle: " + error.GetType().Name); }
            catch (Exception) { /* Logging must never interrupt the battle. */ }
        }
        return int.MinValue;
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.damage_disp))]
internal static class S1HitEvents
{
    [HarmonyPrefix]
    internal static void Prefix(int __0, out int __state) =>
        __state = __0 > 0 ? ToranDiscoveryBattles.ObserveCombat(__0) : int.MinValue;

    [HarmonyPostfix]
    internal static void Postfix(int __0, int __1, int __state, bool __runOriginal)
    {
        if (__runOriginal && __state != int.MinValue) ToranDiscoveryBattles.ObserveCombat(__0, __1, __state);
    }
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_main))]
internal static class S1HitTotals
{
    [HarmonyPostfix]
    internal static void Postfix() => ToranDiscoveryBattles.ObserveCombat();
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class S1HitEnd
{
    [HarmonyPrefix]
    internal static void Prefix() => ToranDiscoveryBattles.ObserveCombat(end: true);
}
