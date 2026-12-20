extern alias GSD1;

using System;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using Battle = GSD1::BattleBase;

namespace SuikodenRandomizer.Unified;

// S1 queues a spell tier and target, not a rune ID. Remember which rune
// supplied the tier through selection, the round boundary, load and damage.
// Never leave an alternate rune on a native record between calls.
internal static partial class S1BattleStoryRune
{
    private const int MenuPhase = 2;
    private const int RuneCommand = 2;
    private readonly record struct Owner(IntPtr Work, IntPtr Actor, IntPtr Fighter, IntPtr Rune, int Slot, int Round);

    private static Owner _owner;
    private static byte _ordinary;
    private static bool _selected;
    private static int _queuedTier = -1;
    private const uint Confirm = 0x20, Cancel = 0x40, Up = 0x1000, Down = 0x4000;
    private static bool _open;
    private static bool _storyEnabled, _normalEnabled;
    private static int _cursor;
    private static int _consumed = -1;
    internal static Func<byte>? ReadOrdinaryRune { get; set; }
    internal static bool HasChoice => _ordinary != 0;

    internal static void Reset()
    {
        _owner = default;
        _ordinary = 0;
        _selected = false;
        _queuedTier = -1;
        _open = _storyEnabled = _normalEnabled = false;
        _cursor = 0;
        _consumed = -1;
    }

    private static bool FindCaster(GSD1.BATTLE_WORK work, int slot, out Owner owner, out GSD1.PM_DATA? actor,
        out GSD1.PLAYER_MONSYO? rune)
    {
        actor = null;
        rune = null;
        owner = default;
        if (slot is < 1 or > 6 || slot > work.player_kazu ||
            work.p_battle_data is not { } party || slot >= party.Count ||
            party[slot]?.player_data?.player_base is not { chara_no: CombatCatalog.TirId } fighter ||
            fighter.monsyo_data is not { monsyo_id: ViktorCheckpointData.SoulEaterRune } story ||
            work.pm_data is not { } rows || slot >= rows.Count || rows[slot] is not { } caster)
            return false;
        actor = caster;
        rune = story;
        owner = new Owner(work.Pointer, caster.Pointer, fighter.Pointer, story.Pointer, slot, work.battle_kaisuu);
        return true;
    }

    // The native command builder counts enabled rows after probing the
    // actor's single rune. Probe the second page without populating the UI.
    // This also handles a still-locked Soul Eater with a usable ordinary orb.
    internal static void Prepare(int slot)
    {
        if (ReadOrdinaryRune is not { } lookup ||
            Battle.battle_work is not { battle_phase_no: MenuPhase, is_auto: false, party_attack_flg: 0 } work ||
            Battle.window_work is not { command_flg.Count: >= 5 } window ||
            work.flg_table is not { Count: > 6 } flags || flags[6] ||
            !FindCaster(work, slot, out var caster, out var actor, out var story) ||
            window.selected_player != slot || window.selected_player_data?.player_base?.Pointer != caster.Fighter) return;
        Reset();
        if (actor is not { hp: > 0, dead_flg: 0 } || (actor.status & 0xe0) != 0) return;
        byte id = lookup();
        // Type 1 techniques have one native row at index zero. Passives
        // have no command page. Their checks run independently of casting.
        bool technique = id is >= 8 and <= 13;
        if (id is not (>= 2 and <= 13 or >= 27 and <= 31) ||
            GSD1.G_monsyo_c_data.monsyo_data_table is not { } table || id >= table.Count ||
            table[id] is not { magic: { } rows } definition || rows.Count < (technique ? 1 : 5) ||
            (definition.type & 0xff) != (technique ? 1 : 0)) return;

        bool usable;
        story!.monsyo_id = id;
        try { usable = Battle.make_magic_window(slot, false) > 0; }
        finally { Restore(story); }

        _storyEnabled = window.command_flg[RuneCommand] != 0;
        if (!_storyEnabled && !usable) return;
        _normalEnabled = usable;
        _owner = caster;
        _ordinary = id;
        if (!_storyEnabled)
        {
            window.command_flg[RuneCommand] = 1;
            window.command_kazu++;
        }
    }

    // Return true only when command01 itself should receive this input.
    // The native command cursor remains on Rune. The two-row submenu owns
    // no game step, so Back can restore the command list without unwinding
    // a character, and the real Confirm enters the native spell selector.
    internal static bool Menu(int frame, uint pressed, uint repeated)
    {
        if (_ordinary == 0 || Battle.battle_work is not { battle_phase_no: MenuPhase, is_auto: false } work ||
            Battle.window_work is not { window_step: 2 } window || window.selected_player != _owner.Slot)
            return true;
        if (_consumed == frame) return false;
        if (!FindCaster(work, _owner.Slot, out var caster, out var actor, out _) || caster != _owner ||
            window.selected_player_data?.player_base?.Pointer != caster.Fighter ||
            actor is not { hp: > 0, dead_flg: 0 } || (actor.status & 0xe0) != 0)
            return Abort();

        // Back from native spell selection has returned to this actor.
        _selected = false;
        _queuedTier = -1;
        if (!_open)
        {
            if (window.window_index != RuneCommand || (pressed & Confirm) == 0) return true;
            if (ReadOrdinaryRune?.Invoke() != _ordinary) return Abort();
            _cursor = _storyEnabled ? 0 : 1;
            _open = true;
            _consumed = frame;
            OpenPicker();
            return false;
        }

        if ((pressed & Cancel) != 0)
        {
            _consumed = frame;
            RefreshWindow(_owner.Slot);
            _open = false;
            Sound(0x504);
            return false;
        }
        if ((pressed & Confirm) != 0)
        {
            if (_cursor == 1 && ReadOrdinaryRune?.Invoke() != _ordinary) return Abort();
            _consumed = frame;
            RefreshWindow(_owner.Slot);
            _open = false;
            _selected = _cursor == 1;
            return true;
        }
        if ((repeated & (Up | Down)) is Up or Down && _storyEnabled && _normalEnabled)
        {
            _consumed = frame;
            _cursor ^= 1;
            MoveCursor();
            Sound(0x502);
        }
        return false;
    }

    internal static bool Abort()
    {
        bool wasOpen = _open;
        int slot = _owner.Slot;
        bool enabledBySlot = !_storyEnabled && _normalEnabled;
        Reset();
        if ((wasOpen || enabledBySlot) && Battle.window_work is { } window && window.selected_player == slot)
        {
            if (enabledBySlot && window.command_flg[RuneCommand] != 0)
            {
                window.command_flg[RuneCommand] = 0;
                window.command_kazu--;
            }
            RefreshWindow(slot);
            return false;
        }
        return true;
    }

    private static bool ValidRow(int row) => _ordinary is >= 8 and <= 13 ? row == 0 : row is >= 1 and <= 4;

    internal static GSD1.PLAYER_MONSYO? Project(string method, int argument)
    {
        if (!_selected || Battle.battle_work is not { } work ||
            !FindCaster(work, _owner.Slot, out var current, out var row, out var story) ||
            current.Work != _owner.Work || current.Actor != _owner.Actor ||
            current.Fighter != _owner.Fighter || current.Rune != _owner.Rune)
            return null;

        if (method is nameof(Battle.command_magic)
            or nameof(Battle.command_magic01) or nameof(Battle.command_magic02))
        {
            int slot = Battle.window_work?.selected_player ?? -1;
            if (current.Round != _owner.Round || slot != _owner.Slot || work.battle_phase_no != MenuPhase || work.is_auto)
                return null;
            // command_magic01 stores c_item before dispatching command_magic02
            // for the chosen spell. Reopening the command row clears the draft.
            if (method == nameof(Battle.command_magic02) && row is { c_koudou: RuneCommand } && ValidRow(row.c_item))
                _queuedTier = row.c_item;
        }
        else
        {
            // battle_main_initialize increments battle_kaisuu after input.
            // player_magic_sub also checks *other* allied level-four casts
            // when resolving paired spells, before it spends native MP.
            if (current.Round != _owner.Round + 1 || work.battle_phase_no != 4 || work.is_auto ||
                row is not { c_koudou: RuneCommand } || !ValidRow(row.c_item) || row.c_item != _queuedTier) return null;
            int slot = method == nameof(Battle.battle_turn_magic_load) ? work.battle_chara_no : argument;
            if (slot != _owner.Slot && (method != nameof(Battle.player_magic_sub) || row.c_item != 4 ||
                slot < 1 || slot > work.player_kazu || slot >= work.pm_data.Count ||
                work.pm_data[slot] is not { c_koudou: RuneCommand, c_item: 4 })) return null;
        }
        return Apply(story!);
    }

    private static GSD1.PLAYER_MONSYO Apply(GSD1.PLAYER_MONSYO story)
    {
        story.monsyo_id = _ordinary;
        return story;
    }

    internal static void Restore(GSD1.PLAYER_MONSYO? projection)
    {
        if (projection != null) projection.monsyo_id = ViktorCheckpointData.SoulEaterRune;
    }
}
