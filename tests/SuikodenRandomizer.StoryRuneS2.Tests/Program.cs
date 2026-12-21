using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Unified;
using Page = SuikodenRandomizer.Unified.S2BattleStoryRune;

int checks = 0;
void Check(bool pass, string what)
{
    if (!pass) throw new InvalidOperationException(what);
    checks++;
}

var manager = new BattleManager();
var work = manager.battle_work;
work.player_kazu = 2;
var window = work.window_work;
var hero = new BattlePlayerCharacter { chara_id = 1, chara_no = 1, party_player_no = 5, battle_work = work };
var guest = new BattlePlayerCharacter { chara_id = 29, chara_no = 0, party_player_no = 0, battle_work = work };
work.pm_data[1] = hero;
work.pm_data[0] = guest;
var original = new C_VARIA_DAT { mon_eqp = new(3), mp = new(4), level = 41, max_hp = 260, now_hp = 93 };
original.mon_eqp[0] = 17;
original.mon_eqp[1] = 13;
original.mon_eqp[2] = 1;
original.mp[0] = 3;
work.c_varia_dat[1] = original;
work.c_varia_dat[0] = new C_VARIA_DAT { mon_eqp = new(3) };
var roster = new Il2CppReferenceArray<C_VARIA_DAT>(80);
roster[1] = original;
OldSrcBase.game_work = new GAME_WORK
{
    party_data = new PARTY_DATA { party_cha_no = new(6) },
    chara_data = new CHARA_DATA { c_varia_dat = roster }
};
OldSrcBase.game_work.party_data.party_cha_no[5] = 1;
byte rune = 3;
int reads = 0;
Page.ReadOrdinaryRune = () => { reads++; return rune; };
const string List = nameof(BattleManager.command_magic00);
const string Spells = nameof(BattleManager.command_magic01);

void Actor(byte slot)
{
    window.selected_player = slot;
    window.selected_player_data = work.c_varia_dat[slot];
    Page.Prepare.Prefix(manager, slot, out var state);
    try { manager.make_command_data(slot); }
    finally { Page.Prepare.Finalizer(state); }
    Page.Commands.Prefix(manager);
}
Page.Choice? Start(string method)
{
    Page.Menu.Prefix(manager, typeof(BattleManager).GetMethod(method)!, out var result);
    return result;
}
void Choose()
{
    Page.Reset();
    Actor(1);
    var state = Start(nameof(BattleManager.command_magic));
    try
    {
        int chosen = manager.GetEqpEmblNo(1);
        window.window_index = window.embl_index = window.selected_monsyo = chosen;
    }
    finally { Page.Menu.Finalizer(state); }
}
void Queue(sbyte index = 2, sbyte spell = 0)
{
    hero.c_koudou = 2;
    hero.c_monsyo = index;
    hero.c_item = spell;
    var menu = Start(Spells);
    try { Page.Targeting.Postfix(manager, 1); }
    finally { Page.Menu.Finalizer(menu); }
}
void Untouched(string reason)
{
    Check(roster[1] == original && original.mon_eqp.SequenceEqual(new byte[] { 17, 13, 1 }) &&
        work.c_varia_dat[1] == original && window.selected_player_data == work.c_varia_dat[window.selected_player], reason);
}
void NativeCast(string reason)
{
    Page.Resolve.Prefix(hero, out var scope);
    try { Check(scope == null && work.c_varia_dat[1] == original, reason); }
    finally { Page.Resolve.Finalizer(scope); }
}

// Emulate only the native single-step cursor movement from command_magic00
// and command_magic01. The linked production hooks perform all paging.
byte Step(int delta, bool spells, bool repeat = false)
{
    uint key = spells ? delta > 0 ? g2_pad_h.P1_RIGHT : g2_pad_h.P1_LEFT : delta > 0 ? g2_pad_h.P1_DOWN : g2_pad_h.P1_UP;
    S2BattleInput.Pressed = repeat ? 0 : key;
    S2BattleInput.Repeated = repeat ? key : 0;
    var state = Start(spells ? Spells : List);
    try
    {
        var row = spells ? window.embl_index : window.window_index;
        for (int i = 0; i < 3; i++)
        {
            row = (row + delta + window.embl_eqp_kazu) % window.embl_eqp_kazu;
            if (window.embl_use_flg[row] != 1) continue;
            if (spells) window.embl_index = row;
            else window.window_index = row;
            window.selected_monsyo = window.embl_window_data[row];
            return window.selected_player_data.mon_eqp[window.selected_monsyo];
        }
        throw new InvalidOperationException("No enabled entry for the native cursor.");
    }
    finally
    {
        Page.Menu.Finalizer(state);
        S2BattleInput.Pressed = S2BattleInput.Repeated = 0;
    }
}

byte[] order = { 17, 13, 3, 1 };
// Each of four logical choices can be passive (0), available (1), or
// unavailable (2). Include synthetic masks with only row four usable.
for (int mask = 0; mask < 81; mask++)
{
    manager.Available = id => (byte)(mask / (int)Math.Pow(3, Array.IndexOf(order, id)) % 3);
    var enabled = order.Where(id => manager.Available(id) == 1).ToArray();
    foreach (bool spells in new[] { false, true })
    {
        Choose();
        Check((window.command_flg[2] == 1) == (enabled.Length != 0), "Rune command did not reflect all four choices.");
        if (enabled.Length == 0) continue;
        var opening = Start(List);
        try
        {
            Check(window.selected_player_data.mon_eqp[window.selected_monsyo] == enabled[0],
                "The initial cursor did not point to the first enabled rune.");
            if (enabled.Length == 1 && enabled[0] == 1)
                Check(window.selected_monsyo == 2 && window.selected_player_data.mon_eqp.SequenceEqual(new byte[] { 13, 3, 1 }),
                    "A sole usable fourth rune was left offscreen.");
        }
        finally { Page.Menu.Finalizer(opening); }
        int at = 0;
        foreach (int delta in new[] { 1, 1, 1, 1, -1, -1, -1, -1, 1, -1 })
        {
            at = (at + delta + enabled.Length) % enabled.Length;
            byte id = Step(delta, spells, !spells && delta < 0);
            Check(id == enabled[at], $"Wrong native page or cursor for {mask}, spell list {spells}.");
            Check(window.embl_kazu == 3 && window.embl_eqp_kazu == 3, "A passive rune broke the row counts.");
            Queue((sbyte)window.selected_monsyo);
            Page.Resolve.Prefix(hero, out var scope);
            try { Check(work.c_varia_dat[1].mon_eqp[hero.c_monsyo] == id, "The accepted spell changed before casting."); }
            finally { Page.Resolve.Finalizer(scope); }
            Check(hero.c_monsyo == window.selected_monsyo, "The original command reference leaked.");
        }
        Untouched("Native page scroll leaked a temporary reference.");
    }
}
Check(manager.Draws > 0, "The native list did not redraw at an edge.");
manager.Available = id => id == 0 ? (byte)0 : (byte)1;
Choose();
Check(Step(-1, false) == 1, "Up from the first rune did not wrap to the fourth.");
window.embl_index = window.window_index;
Check(Step(-1, true) == 3, "Left from the fourth rune did not select the third.");
S2BattleInput.Pressed = g2_pad_h.P1_CANCEL | g2_pad_h.P1_RIGHT;
var cancel = Start(Spells);
try
{
    Check(window.selected_player_data.mon_eqp[window.selected_monsyo] == 3,
        "Cancel plus horizontal input changed the selected rune.");
    window.window_index = window.embl_index;
}
finally { Page.Menu.Finalizer(cancel); }
S2BattleInput.Pressed = 0;
Check(Step(-1, false) == 13 && Step(-1, false) == 17, "Returning from the spell list lost the page position.");
foreach (byte placeholder in new byte[] { 0, 128 })
{
    foreach (int free in new[] { 0, 2 })
    {
        byte native = original.mon_eqp[free];
        original.mon_eqp[free] = placeholder;
        Choose();
        var state = Start(List);
        try
        {
            Check(window.selected_player_data.mon_eqp[free] == 3 && window.selected_player_data.mon_eqp[1] == 13 &&
                original.mon_eqp[free] == placeholder, "Spare display position altered a lock or replaced Bright Shield.");
        }
        finally { Page.Menu.Finalizer(state); }
        Queue((sbyte)free);
        Page.Resolve.Prefix(hero, out var spell);
        try { Check(hero.c_monsyo == 1 && work.c_varia_dat[1].mon_eqp[1] == 3, "Extra spell did not use the right hand."); }
        finally { Page.Resolve.Finalizer(spell); }
        original.mon_eqp[free] = native;
    }
}

Choose();
int readsBeforeIdle = reads;
for (int i = 0; i < 50; i++) Page.Commands.Prefix(manager);
Check(reads == readsBeforeIdle, "An idle command repeatedly scanned the orb inventory.");
Untouched("The button refresh leaked a temporary rune.");
var active = Start(List);
try
{
    Check(active != null && window.selected_player_data == work.c_varia_dat[1], "Menu and battle row disagree.");
    Check(window.selected_player_data.mon_eqp.SequenceEqual(new byte[] { 17, 13, 3 }), "Incorrect initial visible rows.");
    Check(roster[1] == original && roster[1].mon_eqp[1] == 13, "Save during menu saw the extra rune.");
    Check(window.selected_player_data.mp == original.mp, "Native MP pool changed.");
    throw new ApplicationException("simulated menu failure");
}
catch (ApplicationException) { }
finally { Page.Menu.Finalizer(active); }
Untouched("Menu finalizer left a transient row.");
Queue();
Actor(0);
var other = Start(List);
Check(other == null, "A different actor opened the hero's menu.");
Page.Resolve.Prefix(guest, out var guestScope);
Check(guestScope == null, "A different actor cast the hero's spell.");
Page.Resolve.Prefix(hero, out var action);
try
{
    Check(action != null && work.c_varia_dat[1].mon_eqp[1] == 3 && hero.c_monsyo == 1, "The queued page was lost after a later actor.");
    Check(roster[1].mon_eqp[1] == 13, "A nested save saw the action page.");
    work.c_varia_dat[1].mp[0]--;
    throw new ApplicationException("simulated action failure");
}
catch (ApplicationException) { }
finally { Page.Resolve.Finalizer(action); }
Untouched("Action finalizer did not unwind.");
Check(original.mp[0] == 2, "Native MP debit was lost.");
NativeCast("An already resolved command was replayed.");

Choose();
Queue();
hero.c_item = 1;
NativeCast("An altered spell reused the previous choice.");
Choose();
Queue();
hero.c_monsyo = 0;
NativeCast("The head slot received a right-hand override.");
Choose();
Queue();
Page.Commands.Prefix(manager);
NativeCast("Cancel and reopen retained a queued action.");
Choose();
Queue();
Page.Clear.Prefix();
NativeCast("A new command phase retained the choice.");
Choose();
Queue();
Page.Panic.Prefix(manager, 1);
NativeCast("A forced action inherited a manual selection.");
Choose();
Queue();
Page.Panic.Prefix(manager, 0);
rune = 0;
Page.Resolve.Prefix(hero, out var accepted);
try { Check(accepted != null && work.c_varia_dat[1].mon_eqp[1] == 3, "A confirmed spell reverted at resolution."); }
finally { Page.Resolve.Finalizer(accepted); }
rune = 3;
Choose();
Queue();
Page.Reset();
NativeCast("A new campaign inherited the pending action.");
manager.IsAuto = true;
Choose();
Queue();
NativeCast("Auto mode used the manual choice.");
manager.IsAuto = false;
hero.hp = 0;
Choose();
Queue();
NativeCast("A fallen fighter linked an ordinary rune.");
hero.hp = 120;
foreach (byte invalid in new byte[] { 0, 11, 13, 14, 17, 18, 255 })
{
    rune = invalid;
    Choose();
    Queue();
    NativeCast("An unsupported rune was offered.");
}
rune = 3;
Choose();
Queue();
work.c_varia_dat[1] = new C_VARIA_DAT { mon_eqp = original.mon_eqp };
Page.Resolve.Prefix(hero, out var stale);
Check(stale == null, "A replacement native fighter inherited the choice.");
work.c_varia_dat[1] = original;
Untouched("The save roster changed.");
Check(roster.BarrierWrites == 0 && work.c_varia_dat.BarrierWrites > 0 && work.c_varia_dat.BarrierWrites % 2 == 0,
    "Battle references were not restored in pairs.");

// Reproduce the recorded loadout through command selection, targeting and resolution.
original.mon_eqp[0] = 8;
original.mon_eqp[2] = 65;
rune = 2;
manager.Available = id => (byte)(id is 8 or 13 or 2 ? 1 : 0);
AffinityChecks.Run(hero, guest, Check, (id, spell, resolve) =>
{
    Choose();
    sbyte slot = id switch { 8 => 0, 13 => 1, 2 => 2, _ => throw new ArgumentException() };
    for (int i = 0; i < slot; i++) Step(1, false);
    Check(window.selected_monsyo == slot, "The recorded spell was not selected.");
    Queue(slot, spell);
    Page.Resolve.Prefix(hero, out var cast);
    try
    {
        Check(work.c_varia_dat[1].mon_eqp[hero.c_monsyo] == id && hero.c_item == spell,
            "The spell or the casting rune changed.");
        resolve();
    }
    finally { Page.Resolve.Finalizer(cast); }
    Check(work.c_varia_dat[1] == original && roster[1].mon_eqp.SequenceEqual(new byte[] { 8, 13, 65 }),
        "Affinity resolution changed the roster or the story rune.");
});
Console.WriteLine($"{checks} S2 Story Rune battle checks passed (managed double).");
