using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

internal static class PartyCursorChecks
{
    private const uint Up = 0x1000, Down = 0x4000, Accept = 0x20, Cancel = 0x40;

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Party cursor: " + detail);
    }

    internal static void Run()
    {
        ToranPartyMenu.Close();
        int[] fighters = CombatCatalog.NormalCombatIds.Where(id => id != CombatCatalog.TirId).Take(13).ToArray();
        WipeChecks.Start([CombatCatalog.TirId, fighters[0], fighters[1]], fighters[2..]);
        // Story Nuzlocke retains its own locked-member replacement list.
        ToranCampaign.Current = null;
        AvatarRuntime.Current = new() { Profile = SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile.Create("story-cursors") };
        AvatarPlugin.StoryRules = new(OpenWorldFeatures.None, true, 1, 1, false);
        AvatarRuntime.Current.StartStory();
        AvatarPlugin.StoryRules = StoryRandomizerRules.Original;
        WindowManager.Instance = new();
        var list = WindowManager.Instance.menuWindow.menuCommon.windowList;
        var work = G_cmd_c.command_work = new() { step = 3 };
        string[] stock = ["Items", "Rune", "Equip", "Formation", "Status", "Options", "Quit"];

        bool Frame(uint press = 0, uint direction = 0)
        {
            OldSrcBase.sys_work.PadTrig = press;
            OldSrcBase.sys_work.PadRTrig = direction;
            return ToranPartyMenu.Run();
        }

        void Indicator(int selected)
        {
            var marked = list.cellList.Select((cell, index) => (cell, index)).Where(row => row.cell.CursorActive)
                .Select(row => row.index).ToArray();
            Check(selected < list.m_enableCellNum && marked.SequenceEqual(selected < 0 ? Array.Empty<int>() : [selected]),
                $"expected indicator {selected}, found [{string.Join(", ", marked)}] in {list.m_enableCellNum} visible rows.");
        }

        void Move(uint direction, int expected, bool changedPage = false)
        {
            int previous = list.DataWrites;
            Check(!Frame(direction: direction), "custom navigation reached the stock command handler.");
            Indicator(expected);
            Check(list.DataWrites - previous == (changedPage ? 1 : 0), "moving the cursor rebuilt the wrong page.");
        }

        list.SetData(new(stock));
        list.SetSelectOneCell(work.index);
        Check(Frame(), "stock commands lost control.");
        Indicator(0);
        Check(list.m_enableCellNum == 8, "the Party command was missing.");
        Move(Up, 7);
        Move(Up, 6);
        Check(work.index == 6, "leaving Party failed to restore the stock Quit index.");
        Move(Down, 7);
        Check(!Frame(Accept), "the Party command reached the stock dispatcher.");
        Indicator(0);
        Check(list.cellList[0].leftText.text == "Add a fighter", "the active party page was missing.");
        Move(Down, 1);
        Move(Up, 0);
        Check(!Frame(Accept), "reserve selection reached the stock dispatcher.");
        Indicator(0);
        string firstReserve = list.cellList[0].leftText.text;
        for (int i = 1; i <= 6; i++) Move(Down, i);
        Move(Down, 0, true);
        Check(list.cellList[0].leftText.text != firstReserve && list.m_enableCellNum == 5,
            "the reserve page did not scroll to the remaining fighters and Back.");
        Move(Up, 6, true);
        Check(list.cellList[0].leftText.text == firstReserve, "returning to page one changed the reserve order.");
        Check(!Frame(Cancel), "Back from reserves closed the native menu.");
        Indicator(0);
        Check(!Frame(Cancel), "Back from the party closed the native menu.");
        Indicator(7);
        Move(Down, 0);

        // Enter a normal command and return through the stock seven-row menu.
        Check(Frame(Accept), "Items did not receive the native confirmation.");
        Check(list.m_enableCellNum == 7, "the custom Party row leaked into the native submenu.");
        Indicator(work.index);
        work.step = 4;
        list.ClearSelect();
        Check(Frame(direction: Down), "Party intercepted navigation in a native submenu.");
        Indicator(-1);
        list.SetData(new(stock));
        list.SetSelectOneCell(work.index);
        work.step = 3;
        Check(Frame(), "the stock root did not regain control.");
        Indicator(0);
        Move(Up, 7);
        Check(Frame(Cancel), "Cancel on Party did not close the native root.");
        Indicator(work.index);
        Check(list.VisibleCells.Select(cell => cell.leftText.text).SequenceEqual(stock), "closing failed to restore stock labels.");

        list.SetSelectOneCell(work.index);
        Check(Frame(), "reopening did not restore the native menu.");
        Indicator(work.index);
        Move(Up, 7);
        Check(!Frame(Accept), "could not reopen the active party.");
        Move(Down, 1);
        var previousList = list;
        list = WindowManager.Instance.menuWindow.menuCommon.windowList = new();
        list.SetData(new(stock));
        work.index = 4;
        list.SetSelectOneCell(work.index);
        Check(Frame() && previousList.m_enableCellNum == 7 && previousList.cellList.All(cell => !cell.CursorActive),
            "a replaced native window retained its roster labels or cursor.");
        Indicator(4);
        work.index = 0;
        list.SetSelectOneCell(0);
        Move(Up, 7);
        OldSrcBase.game_work.party_data.field_village_flag = 0;
        Check(Frame() && list.m_enableCellNum == 7, "the Party row survived leaving an eligible area.");
        Indicator(work.index);
        OldSrcBase.game_work.party_data.field_village_flag = 1;
        Check(Frame(), "returning to the overworld did not restore stock navigation.");
        ToranPartyMenu.Close();
        Indicator(-1);
        AvatarRuntime.Current = null;
        OldSrcBase.sys_work.PadTrig = OldSrcBase.sys_work.PadRTrig = 0;
    }
}
