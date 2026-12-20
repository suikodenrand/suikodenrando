using System;
using SuikodenRandomizer.Unified;
using Selector = SuikodenRandomizer.Unified.S1BattleStoryRune;

int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    checks++;
}

var work = BattleBase.battle_work;
var menu = BattleBase.window_work;
int reads = 0;
byte linked = 2;
Selector.ReadOrdinaryRune = () => { reads++; return linked; };

PLAYER_BASE Begin(int slot)
{
    Selector.Reset();
    work = BattleBase.battle_work = new();
    menu = BattleBase.window_work = new() { selected_player = slot };
    for (int i = 1; i <= 6; i++)
        if (i != slot) work.p_battle_data[i].player_data.player_base.chara_no = i;
    menu.selected_player_data = work.p_battle_data[slot].player_data;
    return menu.selected_player_data.player_base;
}

const uint Confirm = 0x20, Cancel = 0x40, Up = 0x1000, Down = 0x4000;

void ChooseOrdinary(int frame)
{
    Check(!Selector.Menu(frame, Confirm, 0) && Selector.VisibleRow == 0, "Rune did not open the native selector.");
    Check(!Selector.Menu(frame, Confirm, 0) && Selector.VisibleRow == 0, "Double confirm consumed the opening frame.");
    Check(!Selector.Menu(frame + 1, 0, Down) && Selector.VisibleRow == 1, "Down did not select the ordinary rune.");
    Check(Selector.Menu(frame + 2, Confirm, 0) && Selector.VisibleRow == -1, "Confirmation did not restore the native menu.");
}

static byte Observe(string phase, int slot)
{
    var projection = Selector.Project(phase, slot);
    try { return projection?.monsyo_id ?? 0; }
    finally { Selector.Restore(projection); }
}

int runs = 0;
foreach (byte id in new byte[] { 2, 3, 4, 5, 6, 7, 27, 28, 29, 30, 31 })
    for (int slot = 1; slot <= 6; slot++)
    {
        linked = id;
        var tir = Begin(slot);
        int other = slot == 1 ? 2 : 1;
        G_monsyo_c_data.monsyo_data_table[1].mahou_kazu = 2;
        int openingReads = reads;
        int previews = 0;
        BattleBase.Magic = (selected, update) =>
        {
            Check(!update && selected == slot && tir.monsyo_data.monsyo_id == linked, "Wrong command preview.");
            previews++;
            return 4;
        };
        Selector.Prepare(slot);
        BattleBase.Magic = null;
        Check(previews == 1 && tir.monsyo_data.monsyo_id == 1, "Native availability probe leaked into the field.");
        for (int frame = 0; frame <= 20; frame++) Check(Selector.Menu(frame, 0, 0), "Idle menu was intercepted.");
        Check(reads == openingReads + 1, "The link was re-read every frame.");
        Check(Observe("command_magic", 9) == 0, "Did not default to Soul Eater.");
        menu.window_index = 0;
        Check(Selector.Menu(21, Confirm, 0), "Ordinary attack was intercepted.");
        menu.window_index = 2;
        Check(!Selector.Menu(22, Confirm, 0) && !Selector.Menu(23, 0, Up) && Selector.VisibleRow == 1,
            "Up did not wrap to the bottom.");
        Check(!Selector.Menu(24, Cancel, 0) && Selector.VisibleRow == -1 && Selector.Menu(25, Cancel, 0),
            "Back did not stop at the native command menu.");
        ChooseOrdinary(26);
        foreach (string step in new[] { "command_magic", "command_magic01", "command_magic02" })
            Check(Observe(step, 9) == id && tir.monsyo_data.monsyo_id == 1, "Rune not scoped to " + step);
        menu.selected_player = other;
        Check(Observe("command_magic", 9) == 0, "A second caster got Tir's rune.");
        menu.selected_player = slot;
        Check(!Selector.Menu(30, Confirm, 0) && Selector.Menu(31, Confirm, 0), "Could not select Soul Eater.");
        Check(Observe("command_magic", 9) == 0, "Reverting to Soul Eater failed.");
        ChooseOrdinary(32);
        var row = work.pm_data[slot];
        row.c_koudou = 2;
        row.c_item = 3;
        Check(Observe("command_magic02", 9) == id, "Could not select the ordinary rune tier.");
        work.battle_phase_no = 4;
        work.battle_kaisuu++;
        work.battle_chara_no = slot;
        var cast = Selector.Project("player_magic_sub", slot);
        try
        {
            Check(cast?.monsyo_id == id, "Failed to recover the queued source.");
            // Stand in for the native debit. Restoration must not refill spent MP.
            tir.magic_point[row.c_item]--;
        }
        finally { Selector.Restore(cast); }
        Check(Observe("battle_turn_magic_load", 9) == id && Observe("calc_magic_damage", slot) == id, "Spell loader/damage lost the rune.");
        Check(Observe("player_magic_sub", other) == 0 && Observe("calc_magic_damage", other) == 0, "Other characters were affected.");
        row.c_item = 4;
        Check(Observe("player_magic_sub", slot) == 0, "A different queued tier inherited the draft.");
        row.c_item = 3;
        Check(tir.monsyo_data.monsyo_id == 1 && tir.monsyo_data.monsyo_level == 3 &&
            tir.magic_point[3] == 1 && G_monsyo_c_data.monsyo_data_table[1].mahou_kazu == 2, "Story rank, level or MP changed.");
        row.c_koudou = 3;
        Check(Observe("player_magic_sub", slot) == 0, "A superseded cast remained selected.");
        row.c_koudou = 2;
        work.battle_kaisuu++;
        Check(Observe("player_magic_sub", slot) == 0, "Selection leaked to a later round.");
        runs++;
    }

linked = 3;
Begin(2);
Selector.Prepare(2);
ChooseOrdinary(2);
work.pm_data[1].c_koudou = work.pm_data[2].c_koudou = 2;
work.pm_data[1].c_item = work.pm_data[2].c_item = 4;
Observe("command_magic02", 9);
work.battle_phase_no = 4;
work.battle_kaisuu++;
Check(Observe("player_magic_sub", 1) == linked, "Level-four pair check could not inspect Tir's cast.");
foreach (var invalidate in new Action[]
{
    () => work.is_auto = true, () => work.party_attack_flg = 1, () => work.flg_table[6] = true,
    () => menu.window_step = 0, () => menu.selected_player_data = null, () => work.battle_phase_no = 4,
    () => work.pm_data[1].status = 0x80, () => work.pm_data[1].hp = 0, () => work.pm_data[1].dead_flg = 1,
    () => menu.selected_player_data!.player_base.monsyo_data.monsyo_id = 0,
    () => menu.selected_player_data!.player_base.chara_no = 5
})
{
    Begin(1);
    invalidate();
    Selector.Prepare(1);
    Check(Selector.Menu(0, Confirm, 0) && Observe("command_magic", 1) == 0, "Intercepted an ineligible command.");
}

for (byte id = 8; id <= 13; id++)
{
    linked = id;
    var techniqueHero = Begin(1);
    G_monsyo_c_data.monsyo_data_table[id].type = 0x8001;
    BattleBase.Magic = (_, _) => 1;
    Selector.Prepare(1);
    ChooseOrdinary(0);
    work.pm_data[1].c_koudou = 2;
    work.pm_data[1].c_item = 0;
    Check(Observe("command_magic02", 1) == id, "Technique target");
    work.battle_phase_no = 4;
    work.battle_kaisuu++;
    work.battle_chara_no = 1;
    Check(Observe("battle_turn_magic_load", 1) == id && Observe("player_magic_sub", 1) == id &&
        techniqueHero.monsyo_data.monsyo_id == 1, "Technique not restored");
    work.pm_data[1].c_item = 1;
    Check(Observe("player_magic_sub", 1) == 0, "Technique leaked to an unrelated spell");
    G_monsyo_c_data.monsyo_data_table[id].type = 0;
}
BattleBase.Magic = null;
foreach (byte unsupported in new byte[] { 0, 1, 8, 14, 22, 24, 26, 32, 255 })
{
    linked = unsupported;
    Begin(1);
    Selector.Prepare(1);
    Check(Selector.Menu(0, Confirm, 0) && Observe("command_magic", 1) == 0, "Non-magic or invalid rune linked.");
}

linked = 2;
Begin(1);
Selector.Prepare(1);
Selector.Menu(0, Confirm, 0);
Selector.Menu(1, 0, Down);
linked = 0;
Check(!Selector.Menu(2, Confirm, 0) && Selector.VisibleRow == -1 && Observe("command_magic", 9) == 0,
    "A stale inventory link was accepted.");
linked = 3;
Begin(1);
Selector.Prepare(1);
ChooseOrdinary(1);
work.pm_data[1].Pointer++;
Check(Observe("command_magic", 3) == 0, "Caster replacement leaked the previous choice.");

Begin(1);
menu.command_flg[2] = 0;
menu.command_kazu = 4;
Selector.Prepare(1);
Check(menu.command_flg[2] == 1 && menu.command_kazu == 5, "Locked story magic hid a usable ordinary rune.");
Check(!Selector.Menu(0, Confirm, 0) && Selector.VisibleRow == 1 && !Selector.Menu(1, 0, Up) && Selector.VisibleRow == 1,
    "Disabled Soul Eater was selectable.");
linked = 0;
Check(!Selector.Menu(2, Confirm, 0) && menu.command_kazu == 4 && menu.command_flg[2] == 0, "Stale link retained the extra command.");

linked = 3;
Begin(1);
BattleBase.Magic = (_, _) => 0;
Selector.Prepare(1);
Check(!Selector.Menu(0, Confirm, 0) && !Selector.Menu(1, 0, Down) && Selector.VisibleRow == 0 && Selector.Menu(2, Confirm, 0),
    "Ordinary rune ignored a zero native tier count.");
Begin(1);
menu.command_flg[2] = 0;
menu.command_kazu = 4;
Selector.Prepare(1);
Check(Selector.Menu(0, Confirm, 0) && menu.command_kazu == 4, "Two locked runes opened Rune.");
var hero = Begin(1);
BattleBase.Magic = (_, _) => throw new InvalidOperationException("refresh failed");
try { Selector.Prepare(1); }
catch (InvalidOperationException error) when (error.Message == "refresh failed") { }
Check(hero.monsyo_data.monsyo_id == 1 && Observe("command_magic", 1) == 0, "Failed preview was not rolled back.");
BattleBase.Magic = null;
Selector.Prepare(1);
ChooseOrdinary(4);
Selector.Reset();
Check(Observe("command_magic", 1) == 0, "Reset leaked a selection.");
Console.WriteLine($"Story Rune S1 passed {checks} managed checks across {runs} rune and party positions.");

namespace SuikodenRandomizer.Unified
{
    internal static partial class S1BattleStoryRune
    {
        internal static int VisibleRow { get; private set; } = -1;
        private static void OpenPicker() => MoveCursor();
        private static void MoveCursor() => VisibleRow = _cursor;
        private static void Sound(int effect) { }
        private static void RefreshWindow(int slot) => VisibleRow = -1;
    }
}
