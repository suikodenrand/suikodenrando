using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Unified;
using static SuikodenRandomizer.Unified.S2FieldStoryRune;

internal static class FieldMenuChecks
{
    internal static void Run()
    {
        int checks = 0;
        void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
            checks++;
        }

        var targets = Targets().ToDictionary(m => m.Name);
        Require(targets.Count == 6 && targets.Values.All(m => m.GetParameters().Single().ParameterType == typeof(MACHICON)),
            "All command phases need the native map.");
        var roster = OldSrcBase.game_work.chara_data.c_varia_dat;
        while (roster.Count <= 20) roster.Add(new() { Pointer = 100 + roster.Count, mon_eqp = new([0, 5, 0]) });
        var actor = roster[1];
        var original = actor.mon_eqp;
        var input = OldSrcBase.sys_work;
        var map = input.mcon;
        var work = (fcommand.COMCON)map.comcon;
        var pos = work.box_pos;
        var menu = WindowManager.Instance.menuWindow.menuEmblem;
        var cells = menu.m_emblemList.cellList;
        fcommand.OnRows = Rows.Postfix;
        const uint left = 0x8000, right = 0x2000, confirm = 0x20, cancel = 0x40;

        void Setup(byte id = 3)
        {
            Reset();
            StoryRuneSlots.Current = new StoryRuneSelection(2, id, _ => throw new InvalidOperationException("Unexpected store"));
            actor.mon_eqp = original;
            original[0] = 5; original[1] = 13; original[2] = 7;
            pos[1] = 1; pos[2] = 2; pos[7] = 1; pos[8] = 0; pos[14] = 1;
            work.party_cno[1] = 1;
            input.pad_trg = input.pad_trg3 = 0;
            menu.IsChoosable = fcommand.CanSelect = true;
            menu.Open = menu.Grayed = false;
            fcommand.ThrowOnRefresh = false;
        }

        void Phase(string step, uint key, int expected, Action? native = null)
        {
            input.pad_trg = key;
            var before = actor.mon_eqp;
            var saved = before.ToArray();
            Prefix(map, targets["CommandMonsyo" + step], out var state);
            try
            {
                Require(actor.mon_eqp[1] == expected, $"Wrong right hand during {step}, expected {expected}.");
                Require(before.SequenceEqual(saved) && actor.mon_eqp[0] == saved[0] && actor.mon_eqp[2] == saved[2],
                    "A physical row changed.");
                native?.Invoke();
            }
            finally
            {
                Restore(state);
                Require(ReferenceEquals(actor.mon_eqp, before) && before.SequenceEqual(saved), "Field view leaked.");
                input.pad_trg = 0;
            }
        }

        Setup();
        Phase("00", 0, 13, () => fcommand.FCSetAllMonsyo(map));
        Require(cells[1].rightText.text == "< Bright Shield >", "Missing page cue.");
        Phase("01", right, 3);
        Require(cells[1].rightText.text == "< Water >" && cells[0].rightText.text == "5" &&
            cells[2].rightText.text == "7", "Wrong rows on the party screen.");
        Rows.Postfix(map);
        Require(cells[1].rightText.text == "< Water >", "Repeated marker.");
        Phase("01", confirm, 3);
        Phase("10", left, 13);
        Require(fcommand.HelpRune == 13 && fcommand.CursorRune == 13 && menu.Hand == 1 && menu.Open,
            "Failed to restore the native Bright Shield help and spell list.");
        Phase("10", right, 3);
        Require(fcommand.HelpRune == 3 && fcommand.CursorRune == 3 && menu.Hand == 1 && menu.Open,
            "Water help and spell list did not follow the toggle.");
        pos[14] = 0;
        Phase("10", right, 3, () => fcommand.FCSetMonsyoCursorHD(map, false));
        Require(fcommand.CursorRune == 5, "Horizontal navigation changed the head slot.");
        pos[14] = 2;
        Phase("10", left, 3, () => fcommand.FCSetMonsyoCursorHD(map, false));
        Require(fcommand.CursorRune == 7, "Horizontal navigation changed the left hand.");
        pos[14] = 1;
        Phase("10", confirm, 3, () => pos[7] = pos[14]);
        Phase("20", right, 3);
        Phase("20", cancel, 3, () => fcommand.FCSetAllMonsyo(map));
        Require(cells[1].rightText.text == "< Water >", "Cancel lost the selected rune.");
        // Mirror the two native target paths. Only the test's simulated game
        // may heal or spend a charge. Production must supply the correct row.
        int[] hp = [20, 15, 6];
        int[] mp = [2, 0, 1, 0];
        void Target(bool all, uint key)
        {
            Phase(all ? "30" : "31", key, 3, () =>
            {
                Require(fcommand.Read(map, pos[7]) == 3, "Target lookup did not see Water.");
                if (key != confirm || mp[pos[8]] == 0) return;
                bool spent = false;
                for (int i = 0; i < hp.Length; i++)
                {
                    if ((!all && pos[2] != i) || hp[i] is 0 or >= 20) continue;
                    hp[i] = 20;
                    spent = true;
                }
                if (spent) mp[pos[8]]--;
            });
        }
        Phase("20", confirm, 3);
        Target(false, cancel);
        Target(false, left);
        Require(hp.SequenceEqual([20, 15, 6]) && mp[0] == 2, "Cancel or movement spent a charge.");
        Target(false, confirm);
        Require(hp.SequenceEqual([20, 15, 20]) && mp[0] == 1, "Wrong target or MP cost.");
        Target(false, confirm);
        Require(mp[0] == 1, "Full target used MP.");
        pos[8] = 2;
        hp[0] = 4;
        Target(true, cancel);
        Require(mp[2] == 1 && hp[0] == 4, "Cancel all changed the party.");
        Target(true, confirm);
        Require(hp.All(v => v == 20) && mp[2] == 0, "Group spell spent the wrong number of charges.");
        hp[0] = 8;
        Target(true, confirm);
        Require(hp[0] == 8 && mp[2] == 0, "Cast with no MP.");
        Phase("10", cancel, 3);
        Phase("01", confirm, 3);
        Phase("10", left, 13);
        Phase("20", confirm, 13);
        Phase("31", confirm, 13);
        Require(StoryRuneSlots.Current?.Equipped == 3, "Field choice changed the binding.");

        Setup();
        foreach (uint key in new[] { 0u, 0x1000u, 0x4000u, left | right, left | cancel, right | confirm, left | 0x10u })
            Phase("10", key, 13);
        input.pad_trg3 = 0x1000;
        Phase("01", left, 13);
        input.pad_trg3 = left;
        Phase("10", 0, 13);
        input.pad_trg3 = 0;
        menu.IsChoosable = false;
        Phase("10", left, 13);
        menu.IsChoosable = true;
        fcommand.CanSelect = false;
        Phase("10", right, 3);
        Require(!menu.Open && menu.Grayed, "Native disabled state bypassed.");
        pos[1] = 0;
        Phase("01", left, 13, () => fcommand.FCSetAllMonsyo(map));
        Require(cells[1].rightText.text == "5", "A different caster acquired the marker.");
        pos[1] = 1;
        Phase("10", 0, 13);
        Phase("10", left, 3);
        Phase("00", 0, 13);
        Phase("10", 0, 13);
        Phase("10", right, 3);
        work.Pointer++;
        Phase("20", 0, 13);
        Phase("10", right, 3);
        StoryRuneSlots.Current = new(2, 3);
        Phase("31", confirm, 13);
        Phase("01", left, 3);
        StoryRuneSlots.Current = new(2, 1);
        Phase("10", 0, 13);
        Phase("10", right, 1);
        Require(cells[1].rightText.text == "< Fire >", "Wrong replacement after a rune change.");
        actor.mon_eqp = new(original);
        Phase("10", 0, 13);
        Setup();
        input.mcon = new() { Pointer = 400 };
        Phase("10", left, 13);
        input.mcon = map;
        work.party_cno[1] = 0;
        Phase("01", left, 13);
        Setup();
        pos[1] = 8;
        Phase("10", left, 13);
        Setup();
        original[1] = 0;
        Phase("10", left, 0);
        Setup(0);
        Phase("01", left, 13, () => fcommand.FCSetAllMonsyo(map));
        Require(cells[1].rightText.text == "Bright Shield", "Empty slot marker.");
        StoryRuneSlots.Current = null;
        Phase("10", right, 13);
        StoryRuneSlots.Current = new(1, 3);
        Phase("01", right, 13);
        Setup();
        OldSrcBase.game_work.ovit_data.embl_data[3].magic_no.Clear();
        Phase("10", right, 13, () => fcommand.FCSetAllMonsyo(map));
        Require(cells[1].rightText.text == "Bright Shield", "Invalid spell data advertised a page.");
        OldSrcBase.game_work.ovit_data = new();
        work.ovit_data = null!;
        Phase("10", right, 3);
        Require(cells[1].rightText.text == "< Water >", "The live catalog was ignored.");
        Phase("10", left, 13);
        work.ovit_data = new();
        Phase("10", left, 3, () =>
        {
            Prefix(map, targets["CommandMonsyo10"], out var nested);
            Require(nested == null && actor.mon_eqp[1] == 3, "Reentry switched twice.");
            Restore(nested);
        });
        try { Phase("31", confirm, 3, () => throw new ApplicationException("simulated interruption")); }
        catch (ApplicationException) { }
        Require(actor.mon_eqp[1] == 13, "Exception leaked the temporary hand.");
        Phase("20", 0, 3, Reset);
        Phase("10", 0, 13);
        fcommand.ThrowOnRefresh = true;
        Phase("10", left, 13);
        Require(cells[1].rightText.text == "< Bright Shield >", "Failed refresh left a misleading label.");
        Require(UnifiedPlugin.HostLog.Warnings.Any(line => line.Contains("Injected cursor failure", StringComparison.Ordinal)),
            "Failed refresh did not report a diagnostic.");

        // Riou may occupy any compacted position. Walking off his row, even
        // during the native redraw, must not project the hand onto the next actor.
        var savedParty = work.party_cno;
        for (byte index = 0; index < 6; index++)
        {
            Setup();
            work.party_number = 6;
            work.party_cno = new([20, 9, 7, 6, 19, 18]);
            work.party_cno[index] = 1;
            pos[1] = index;
            Phase("01", right, 3);
            Phase("01", 0x4000, 3, () =>
            {
                pos[1] = (byte)((index + 1) % 6);
                fcommand.FCSetAllMonsyo(map);
                Require(cells[1].rightText.text == "5", "Page leaked during a native party change.");
            });
            Phase("01", 0x1000, 13, () => { pos[1] = index; fcommand.FCSetAllMonsyo(map); });
            Require(cells[1].rightText.text == "< Bright Shield >", "Returning to Riou restored stale data.");
        }
        work.party_cno = savedParty;
        work.party_number = 3;
        foreach (byte id in Enumerable.Range(1, 16).Where(n => StoryRuneSelection.Supports(2, n)))
        {
            Setup(id);
            original[0] = original[2] = 0;
            Phase("01", right, id);
            Phase("10", confirm, id);
            Phase("20", confirm, id);
            Phase("31", cancel, id);
            Phase("10", left, 13);
            Require(StoryRuneSlots.Current?.Equipped == id, "Switching changed the equipped rune.");
        }
        Setup();
        Phase("10", right, 3);
        pos[7] = 0;
        Phase("31", confirm, 13, () => Require(fcommand.Read(map, 0) == 5, "Head spell used the right hand."));
        pos[7] = 2;
        Phase("30", confirm, 13, () => Require(fcommand.Read(map, 2) == 7, "Left spell used the right hand."));
        original[2] = 0;
        Phase("10", 0, 13);
        Phase("10", right, 3);
        StoryRuneSlots.Current = null;
        Phase("10", 0, 13);
        Setup();
        Phase("01", left, 3);
        original[1] = 0;
        Phase("10", confirm, 0);
        original[1] = 13;
        Phase("10", 0, 13);
        Setup();
        Console.WriteLine($"S2 native field command bridge passed {checks} assertions with simulated menus, HP and MP.");
    }
}
