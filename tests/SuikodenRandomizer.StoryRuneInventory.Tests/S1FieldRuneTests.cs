using System;
using System.Linq;
using SuikodenRandomizer.Unified;

internal static class S1FieldRuneTests
{
    internal static void Run()
    {
        int count = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            count++;
        }

        var game = OldSrcBase.game_work = new GAME_WORK();
        var work = G_cmd_c.command_work = new G_cmd_c.COMMAND_WORK();
        var ui = WindowManager.Instance = new WindowManager();
        var water = StoryRuneSlots.Session = new StoryRuneSelection(1, 3);
        var table = G_monsyo_c_data.monsyo_data_table = Enumerable.Range(0, 34).Select(i => new MONSYO_DATA { name = i }).ToList();
        const byte fixtureSpell = 99;
        table[3].magic[1] = fixtureSpell;
        game.party_data.player_kazu = 6;
        game.party_data.chara_code = [2, 3, 4, 5, 6, 8];
        game.player_data = game.party_data.chara_code.Select(id => new PLAYER_DATA
        {
            chara_id = id,
            player_base = new() { chara_no = id, monsyo_data = new() { monsyo_id = (byte)(id == 8 ? 1 : 2) } }
        }).ToList();
        var hero = game.player_data[5].player_base;
        var soul = hero.monsyo_data;
        var friend = game.player_data[0].player_base;
        work.player_kazu = 6;
        void Arrange(int position)
        {
            game.party_data.narabi = [0, 1, 2, 3, 4];
            game.party_data.narabi.Insert(position, 5);
            work.player_data = game.party_data.narabi.Select(i => game.player_data[i]).ToList();
            work.index = work.selected_player = position;
            work.step = 1;
        }

        byte Tick(string phase, uint input = 0, Action? native = null)
        {
            OldSrcBase.sys_work.PadTrig = input;
            S1FieldStoryRune.Prefix(typeof(G_cmd_c).GetMethod("command_monsyo" + phase)!, out var state);
            try
            {
                native?.Invoke();
                return hero.monsyo_data.monsyo_id;
            }
            finally
            {
                S1FieldStoryRune.Restore(state);
                Check(ReferenceEquals(hero.monsyo_data, soul) && friend.monsyo_data.monsyo_id == 2,
                    "A field step replaced the player's record or affected another member.");
            }
        }

        void Redraw(int row, bool explain = false)
        {
            ui.Names = ["Native row"];
            S1FieldStoryRune.Rows.Postfix(row, explain);
        }

        for (int pos = 0; pos < 6; pos++)
        {
            Arrange(pos);
            foreach (byte id in new byte[] { 2, 3, 4, 5, 6, 7, 27, 28, 29, 30, 31 })
            {
                StoryRuneSlots.Session = new StoryRuneSelection(1, id);
                Check(Tick("00") == (pos == 0 ? id : 1), "Incorrect first member.");
                foreach (var phase in new[] { "01", "02", "03", "10" })
                {
                    Check(Tick(phase) == id && soul.monsyo_id == 1, $"Rune {id} at row {pos} leaked or changed at {phase}.");
                }
            }
        }

        Arrange(2);
        StoryRuneSlots.Session = water;
        Tick("01", native: () => Redraw(2));
        Check(ui.Names is ["<  Water Rune  >", "Soul Eater"] && ui.Dimmed == 1, "Native list does not show both runes.");
        Tick("01", native: () => Redraw(1));
        Check(ui.Names is ["Native row"], "Another party member kept Tir's rows.");
        Check(Tick("01", 0x2000) == 1 && ui.Names is ["<  Soul Eater  >", "Water Rune"], "Right did not restore story selection.");
        Check(Tick("02", 0x8000) == 1 && Tick("03", 0x2000) == 1, "Target or spell input changed the rune.");
        Check(Tick("01", 0x8020) == 1 && Tick("01", 0xa000) == 1, "Simultaneous input switched runes.");
        Check(Tick("01", 0x8000) == 3, "Left did not select Water again.");
        Tick("01", 0x20, () => Redraw(2, true));
        Check(ui.Names is ["Water Rune", "Soul Eater"], "The spell page advertised member-only controls.");
        work.step = 3;
        Check(Tick("01", 0x2000) == 3 && Tick("02", 0x40) == 3 && hero.magic_point[1] == 2, "Cancelled spell spent MP or switched page.");
        work.step = 1;
        work.index = 0; // Target cursor is no longer on the caster.
        // Stand-in for the game's effect. Verify lookup and ownership, never implement healing in the patch.
        Check(Tick("03", 0x20, () =>
        {
            Check(table[soul.monsyo_id].magic[1] == fixtureSpell, "Targeting used a different spell.");
            hero.magic_point[1]--;
            friend.hp += 10;
        }) == 3 && Tick("10") == 3 && friend.hp == 70 && hero.magic_point[1] == 1 && soul.monsyo_id == 1,
            "The native effect was lost or charged twice.");
        hero.magic_point[1] = 0;
        Check(Tick("02") == 3 && Tick("10") == 3 && hero.magic_point[1] == 0, "The field menu refilled an exhausted tier.");
        work.selected_player = 0;
        Check(Tick("02") == 1 && Tick("03") == 1 && Tick("10") == 1, "Non-hero spell was redirected.");

        Arrange(2);
        try { Tick("02", native: () => throw new OperationCanceledException()); }
        catch (OperationCanceledException) { }
        Check(soul.monsyo_id == 1 && Tick("02") == 3, "Failed native draw leaked the projected ID.");
        Tick("01", 0x2000);
        Tick("00");
        Check(Tick("01") == 3, "Reopening the menu kept a stale selection.");
        Tick("01", 0x2000);
        StoryRuneSlots.Session = new StoryRuneSelection(1, 3);
        Check(Tick("01") == 3, "A different campaign inherited the previous page.");
        Check(StoryRuneSlots.Session.TryChange(3, 0) && Tick("01") == 1, "Removed equipment remained available.");
        Check(StoryRuneSlots.Session.TryChange(0, 28) && Tick("01") == 28, "Replacement was not visible on the next visit.");
        Check(StoryRuneSlots.Session.TryChange(28, 3), "Could not restore Water.");
        ui.IsChoosable = false;
        Check(Tick("01", 0x2000) == 3, "Page switched during a transition.");
        ui.IsChoosable = true;
        ui.cellList[1].leftText.text = "Foreign label";
        Check(Tick("01", 0x2000, () => Redraw(2)) == 3 && ui.Names is ["Native row"], "An occupied row was overwritten.");
        ui.cellList[1].leftText.text = "";
        ui.cellList.RemoveRange(1, 2);
        Check(Tick("01", 0x8000, () => Redraw(2)) == 3 && ui.Names is ["Native row"], "Unknown UI changed the original row.");
        game.party_data.narabi.Reverse();
        Check(Tick("01") == 1, "Stale resident was accepted.");
        Arrange(2);
        table[3].type = 1;
        Check(Tick("01") == 1, "A passive rune was exposed.");
        table[3].type = 0;
        soul.monsyo_id = 0;
        Check(Tick("01") == 0, "Projection before story acquisition.");
        soul.monsyo_id = 1;
        StoryRuneSlots.Session = new StoryRuneSelection(1);
        Check(Tick("01") == 1, "Empty slot changed the native menu.");
        StoryRuneSlots.Session = new StoryRuneSelection(2, 3);
        Check(Tick("01") == 1, "Game II leaked into I.");
        StoryRuneSlots.Session = null;
        Check(Tick("01") == 1, "Inactive profile changed a native rune.");
        Console.WriteLine($"S1 field menu passed {count} managed checks including 11 runes in all 6 formation positions.");
    }
}
