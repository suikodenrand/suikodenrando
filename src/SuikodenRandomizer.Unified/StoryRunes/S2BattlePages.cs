extern alias GSD2;

using System;
using Manager = GSD2.BattleManager;

namespace SuikodenRandomizer.Unified;

// The native list, back stack and rune cursor have three physical rows.
// Keep their physical indices intact. Only this managed view has a fourth
// entry, and only when all three native slots are already occupied.
internal sealed class S2BattlePages
{
    private readonly byte[] _ids;
    private readonly byte[] _availability = new byte[4];
    private int _start;

    internal S2BattlePages(byte head, byte shield, byte left, byte extra)
    {
        // A locked position (bit 7) is skipped by GetEqpEmblNo. A borrowed
        // display row never grants a real equipment slot or changes a lock.
        if (head is 0 or >= 128) _ids = new[] { extra, shield, left };
        else if (left is 0 or >= 128) _ids = new[] { head, shield, extra };
        else _ids = new[] { head, shield, extra, left };
    }

    internal byte this[int row] => _ids[_start + row];

    internal void Populate(GSD2.C_VARIA_DAT page)
    {
        for (int row = 0; row < 3; row++) page.mon_eqp[row] = this[row];
    }

    // Probe once while building the command, before native make_command_data
    // computes its enabled buttons. Eligibility depends on MP, status, targets
    // and sometimes another character. Never infer it from the rune ID.
    internal void Prepare(Manager manager, GSD2.C_VARIA_DAT page, GSD2.WINDOW_WORK window)
    {
        if (_ids.Length == 3) return;
        for (int start = 1; start >= 0; start--)
        {
            _start = start;
            Populate(page);
            int first = manager.GetEqpEmblNo(window.selected_player);
            if (window.embl_eqp_kazu != 3 || window.embl_use_flg is not { Count: >= 3 } flags ||
                window.embl_window_data is not { Count: >= 3 } rows)
                throw new InvalidOperationException("Unexpected S2 rune window size.");
            for (int i = 0; i < 3; i++)
            {
                if (rows[i] != i) throw new InvalidOperationException("Unexpected S2 rune window order.");
                _availability[start + i] = flags[i];
            }
            if (start == 0 && first < 0 && _availability[3] == 1) _start = 1;
        }
        Populate(page);
    }

    internal void Navigate(Manager manager, GSD2.C_VARIA_DAT page, GSD2.WINDOW_WORK window, string method)
    {
        if (_ids.Length != 4 || window.window_step != 2 || window.embl_eqp_kazu != 3 ||
            method is not (nameof(Manager.command_magic00) or nameof(Manager.command_magic01))) return;

        // Match the engine's own priority: decision and back, then vertical
        // movement (with repeat) on the rune list, horizontal on a spell list.
        var (trigger, repeated) = S2BattleInput.Read();
        if ((trigger & (GSD2.g2_pad_h.P1_OK | GSD2.g2_pad_h.P1_CANCEL)) != 0) return;
        bool spells = method == nameof(Manager.command_magic01);
        int physical = spells ? window.embl_index : window.window_index;
        if ((uint)physical >= 3) return;
        int step;
        if (spells)
        {
            uint horizontal = trigger & (GSD2.g2_pad_h.P1_LEFT | GSD2.g2_pad_h.P1_RIGHT);
            step = horizontal == 0 ? 0 : horizontal == GSD2.g2_pad_h.P1_RIGHT ? 1 : -1;
        }
        else
        {
            uint repeat = trigger | repeated;
            step = (repeat & GSD2.g2_pad_h.P1_UP) != 0 ? -1 : (repeat & GSD2.g2_pad_h.P1_DOWN) != 0 ? 1 : 0;
        }
        if (step == 0) return;
        int next = _start + physical;
        for (int i = 0; i < 4; i++)
        {
            next = (next + step + 4) % 4;
            if (_availability[next] == 1) break;
        }
        if (_availability[next] != 1 || (uint)(next - _start) < 3) return;

        // Slide only when crossing an edge. The original game still receives
        // the input and advances the cursor exactly once. Put it one step
        // before the desired row in the new view, including wraparound.
        _start = next == 0 ? 0 : 1;
        Populate(page);
        // Both pages have three nonempty runes, including passive runes
        // (flag 0) and exhausted spells (flag 2). Keep both native counts.
        for (int i = 0; i < 3; i++)
            window.embl_use_flg[i] = _availability[_start + i];
        int before = (next - _start - step + 3) % 3;
        if (spells) window.embl_index = before;
        else
        {
            window.window_index = before;
            manager.make_embl_window(window.selected_player);
        }
    }
}
