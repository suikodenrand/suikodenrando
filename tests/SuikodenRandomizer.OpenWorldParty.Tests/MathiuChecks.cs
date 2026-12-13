using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

internal static class MathiuChecks
{
    private const uint Down = 0x4000, Up = 0x1000, Yes = 0x20, Back = 0x40;
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("Mathiu menu: " + message);
    }

    internal static void Connect()
    {
        Teventf4_c.AfterCandidates = ToranDiscoveryMathiuCandidates.Postfix;
        Teventf4_c.ExistingSlot = role =>
        {
            int result = -2;
            return ToranDiscoveryMathiuResident.Prefix(role, ref result) ? null : result;
        };
    }

    internal static void Change(Func<uint, uint, bool> runFrame, int role, bool add)
    {
        var original = OldSrcBase.global_work.teventf4_c;
        bool Frame(uint press, uint direction)
        {
            bool result = runFrame(press, direction);
            Check(OldSrcBase.global_work.teventf4_c == original, "the picker took over the village controller between frames.");
            return result;
        }
        var manager = WindowManager.Instance;
        var menu = manager.menuWindow;
        Check(menu.gameObject.activeSelf && !menu.menuCommon.gameObject.activeSelf &&
            !menu.menuTopPartyList.gameObject.activeSelf && !manager.commonHeader.gameObject.activeSelf,
            "the field menu still covers the picker or its status panel was disabled.");
        Check(!Frame(0, 0), "opening the service also moved a field-menu cursor.");
        var driver = Teventf4_c.Current!;
        Check(driver.main_work.winS != null, "the native Mathiu dialog did not open.");
        if (!add) Check(!Frame(0, Down), "Remove reached the original field menu.");
        Check(!Frame(Yes, 0) && !Frame(0, 0), "picker did not consume the selection.");
        var picker = driver.func_work;
        var candidates = picker.pool.Take(picker.p_kazu).Select(id => (int)id).ToArray();
        var active = ToranOpenParty.ActiveRoles();
        if (add)
            Check(candidates.All(id => !active.Contains(id) && ToranOpenParty.CanSelectHere(ToranOpenParty.Current!, id)),
                "an unearned, unavailable or fallen reserve appeared.");
        else Check(active.SequenceEqual(candidates), "Remove was ordered by resident slot instead of visible formation.");
        int row = Array.IndexOf(candidates, role);
        Check(row >= 0, "missing fighter " + role);
        for (int i = 0; i < row; i++) Check(!Frame(0, Down), "picker navigation reached the original field menu.");
        Check(!Frame(Yes, 0) && !Frame(Back, 0), "picker passed input to the field menu.");
        Check(picker.face!.Released && driver.func_work == null, "the native picker never released its face buffer.");
    }

    internal static void Run()
    {
        ToranPartyMenu.Close();
        var run = WipeChecks.Start([CombatCatalog.TirId], 2, 3, 10);
        var session = ToranOpenParty.Current!;
        session.Record.Lose(3);
        var game = OldSrcBase.game_work;
        game.member_flag[10] = 8; // earned reserve omitted by the stock castle filter
        game.member_flag[17] = 9; // native-only flags do not establish an earned recruit
        game.party_data.chara_code[4] = 2;
        game.player_data[4] = new() { chara_id = 2 };
        var manager = WindowManager.Instance = new();
        var menu = manager.menuWindow;
        var list = menu.menuCommon.windowList;
        list.SetData(new(["Items", "Rune", "Equip", "Formation", "Status", "Options", "Quit"]));
        G_cmd_c.command_work = new();
        bool Frame(uint press = 0, uint direction = 0)
        {
            OldSrcBase.sys_work.PadTrig = press;
            OldSrcBase.sys_work.PadRTrig = direction;
            return ToranPartyMenu.Run();
        }
        Check(Frame() && !Frame(0, Up) && !Frame(Yes), "no overworld handoff.");
        var global = OldSrcBase.global_work;
        var previous = global.teventf4_c;
        global.teventf4_c = null;
        Change(Frame, 2, add: true);
        global.teventf4_c = previous;
        Check(game.party_data.narabi[1] == 4 && game.party_data.chara_code.Count(role => role == 2) == 1,
            "the native picker duplicated a staged resident.");
        Change(Frame, 10, add: true);
        Check(!Frame(Back) && list.Selected == 7 && menu.menuCommon.gameObject.activeSelf &&
            menu.menuTopPartyList.gameObject.activeSelf && manager.commonHeader.gameObject.activeSelf,
            "the last reserve did not return to a usable native command menu.");
        Check(game.member_flag[17] == 9 && game.member_flag[3] == 9, "filtering changed the game's membership flags.");
        var other = new Teventf4_c { func_work = new() { p_kazu = 1 } };
        other.func_work.pool[0] = 3;
        ToranDiscoveryMathiuCandidates.Postfix(other);
        Check(other.func_work.p_kazu == 1 && Teventf4_c.ExistingSlot!(2) == null, "native hooks leaked outside the picker.");
        ToranPartyMenu.Close();

        run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.FieldExchange);
        game.party_data.field_village_flag = 0;
        game.party_data.map_no = 9;
        game.party_data.vil_no = 8;
        foreach (int id in new[] { 4, 6 })
        {
            game.member_flag[id] = 9;
            ToranOpenParty.Register(run, id);
        }
        ToranOpenParty.NoteRecruitRoom(run, 4);
        Check(Frame() && !Frame(0, Up) && !Frame(Yes), "no field exchange at the recruit meeting.");
        Change(Frame, 4, add: true);
        Check(!Frame(Back) && list.Selected == 7 && menu.menuCommon.gameObject.activeSelf && ToranOpenParty.ActiveRoles().Contains(4),
            "returning a local recruit failed to restore Party at the meeting room.");
        ToranPartyMenu.Close();

        game.party_data.field_village_flag = 1;
        run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke);
        manager.commonHeader.gameObject.SetActive(false);
        Check(Frame() && !Frame(0, Up) && !Frame(Yes) && !Frame() && !Frame(Yes) && !Frame(), "could not interrupt the picker.");
        var live = Teventf4_c.Current!.func_work;
        var window = live.winS!;
        ToranPartyMenu.Close();
        Check(window.Destroyed && live.face!.Released && !live.hd_status.gameObject.activeSelf &&
            menu.menuCommon.gameObject.activeSelf && !manager.commonHeader.gameObject.activeSelf,
            "an interrupted picker leaked a window or changed pre-existing panel visibility.");

        // A failure while constructing a native page must release the global
        // controller before the command handler closes the private windows.
        global.teventf4_c = other;
        var failure = new InvalidOperationException("Interrupted native picker");
        Teventf4_c.AfterCandidates = driver =>
        {
            Check(global.teventf4_c == driver && driver != other, "the private page drew on the village controller.");
            throw failure;
        };
        try
        {
            Check(Frame() && !Frame(0, Up) && !Frame(Yes) && !Frame() && !Frame(Yes), "could not reopen the picker.");
            Frame();
            throw new InvalidOperationException("Missing simulated picker failure.");
        }
        catch (InvalidOperationException error) when (error == failure)
        {
            Check(global.teventf4_c == other && other.func_work.winS is { Destroyed: false } &&
                Teventf4_c.ExistingSlot!(2) == null, "failed native frame retained the private controller or party hooks.");
        }
        finally
        {
            ToranPartyMenu.Close();
            Connect();
            global.teventf4_c = previous;
        }
        Console.WriteLine("Native Mathiu dialog, add/remove, redraws, controller restoration, reserve filtering, formation refresh and interrupted return passed.");
    }
}
