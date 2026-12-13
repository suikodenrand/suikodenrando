using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace UnityEngine
{
    public sealed class GameObject
    {
        public bool activeSelf = true;
        public void SetActive(bool value) => activeSelf = value;
    }
    public class Panel { public GameObject gameObject = new(); public bool IsOpen, IsOpening; }
}

public sealed class WIN { public bool Destroyed; }
public static class Q_window_c
{
    public static void QDestroyWindow(ref WIN? window)
    {
        if (window is { Destroyed: true }) throw new InvalidOperationException("Window destroyed twice.");
        if (window != null) window.Destroyed = true;
        window = null;
    }
}

public sealed class VILLAGE_WORK
{
    public Il2CppStructArray<short> party_chara = new(new short[6]);
    public Action<VILLAGE_WORK>? event_func;
}

// Model the native handoffs separately from the managed menu driver. The
// first page assigns a callback, the picker replaces it and its 99 step
// relinquishes the callback only when it is running outside the HQ service.
public sealed class Teventf4_c : NativeObject
{
    public sealed class MAIN_WORK
    {
        public byte cursol;
        public WIN? winS;
        public bool Tflg;
    }
    public sealed class FUNC_WORK
    {
        public byte[] pool = new byte[78];
        public byte p_kazu, cursol, page;
        public WIN? winS = new(), winM, winY, winP, winE;
        public Face? face = new();
        public UnityEngine.Panel hd_status = new();
        public sealed class Face
        {
            public bool Released;
            public void DestroyFaceBuff() => Released = true;
        }
    }

    public static Teventf4_c? Current;
    public static Action<Teventf4_c>? AfterCandidates;
    public static Func<int, int?>? ExistingSlot;
    public MAIN_WORK main_work = new();
    public FUNC_WORK func_work = null!;

    public void partyMemberSeiriSeiton(VillageWork village) { }

    // Both select_window_moji2 (Remove) and party_window_moji (Add)
    // obtain the drawing state through GlobalWork, even on a private event.
    private void DrawParty()
    {
        var edit = OldSrcBase.global_work.teventf4_c!.func_work;
        if (edit.winS == null || edit != func_work)
            throw new InvalidOperationException("Drawing the party on a different event's window.");
    }

    public void member_main01(VILLAGE_WORK work)
    {
        Current = this;
        main_work.winS ??= new();
        if (OldSrcBase.sys_work.PadRTrig == 0x4000) main_work.cursol++;
        if (OldSrcBase.sys_work.PadTrig == 0x40) main_work.cursol = 2;
        if (OldSrcBase.sys_work.PadTrig is not (0x20 or 0x40)) return;
        Q_window_c.QDestroyWindow(ref main_work.winS);
        work.event_func = member_main02;
    }
    public void member_main02(VILLAGE_WORK work)
    {
        if (main_work.cursol == 2) throw new InvalidOperationException("HQ map exit attempted from the field.");
        work.event_func = next =>
        {
            func_work = new();
            if (main_work.cursol == 0) setWorkData();
            else
            {
                var game = OldSrcBase.game_work;
                foreach (var slot in game.party_data.narabi.Take(game.party_data.player_kazu))
                    func_work.pool[func_work.p_kazu++] = (byte)game.player_data[slot]!.chara_id;
            }
            DrawParty();
            next.event_func = Select;
        };
    }

    public void setWorkData()
    {
        var game = OldSrcBase.game_work;
        var active = game.party_data.narabi.Take(game.party_data.player_kazu).Select(i => game.player_data[i]!.chara_id).ToArray();
        func_work.p_kazu = 0;
        foreach (int role in Enumerable.Range(0, game.member_flag.Count))
            if ((game.member_flag[role] & 5) == 1 && !active.Contains(role))
                func_work.pool[func_work.p_kazu++] = (byte)role;
        if (func_work.cursol >= func_work.p_kazu) func_work.cursol = (byte)(func_work.p_kazu - 1);
        AfterCandidates?.Invoke(this);
        _ = func_work.pool[func_work.cursol]; // native status preview reads even on the closing frame
    }

    private void Select(VILLAGE_WORK work)
    {
        if (OldSrcBase.sys_work.PadRTrig == 0x4000) func_work.cursol++;
        if (OldSrcBase.sys_work.PadTrig == 0x20 && func_work.cursol < func_work.p_kazu)
        {
            int role = func_work.pool[func_work.cursol];
            var party = OldSrcBase.game_work.party_data;
            if (main_work.cursol == 0 && party.player_kazu < 6)
            {
                int slot = ExistingSlot?.Invoke(role) ?? P_player_c.LoadPlayer(role);
                if (slot >= 0) P_player_c.AddPlayer(slot);
                setWorkData();
            }
            else if (main_work.cursol == 1 && role != 8)
                P_player_c.DelPlayer(party.chara_code.IndexOf((short)role));
            DrawParty();
        }
        if (OldSrcBase.sys_work.PadTrig != 0x40) return;
        Q_window_c.QDestroyWindow(ref func_work.winS);
        func_work.face!.DestroyFaceBuff();
        func_work = null!;
        if (main_work.Tflg) throw new InvalidOperationException("A village scene retained ownership.");
        work.event_func = null;
    }
}
