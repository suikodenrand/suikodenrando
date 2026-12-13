using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class WipeEventChecks
{
    internal static void Run()
    {
        var run = ToranCampaign.Current = new();
        var game = OldSrcBase.game_work = new();
        var work = BattleBase.battle_work = new();
        game.party_data.field_village_flag = 0;
        game.party_data.map_no = 1;
        var driver = new Event_c { eventNo = 32 };
        // va3:1:32/33 share the same native guard trigger and formation.
        byte[] form = [7, 9, 32, 8, 10, 2, 8, 47, 2, 11, 30, 30, 12, 30, 45, 6, 6, 6, 6, 6];
        byte[] script = [10, 8, 9, 47, 2, 71, 0, 253, 253, 253, 253, 253];
        void Begin(byte[] code)
        {
            driver.eventWK = new() { eventCom = code.ToList(), eventForm = form.ToList() };
            driver.eventComTMP = new(code);
            driver.eventComTMPindex = 0;
            ToranWipeEvents.Begin(driver);
        }
        void Dispatch(int offset, Action native, bool ran = true)
        {
            driver.eventComTMPindex = offset + 1;
            var write = ToranWipeEvents.BeforeDispatch(driver, (EVENT_COMMAND)driver.eventComTMP[offset]);
            if (ran) native();
            ToranWipeEvents.AfterDispatch(write, ran);
        }
        void Defeat(Action callback)
        {
            work.flg_table[2] = true;
            var before = ToranWipeEvents.BeforeCleanup();
            callback();
            ToranWipeEvents.AfterCleanup(before, -1);
            ToranWipeEvents.Recover(run);
        }
        byte Eligible(int native, int mode = 0)
        {
            byte result = (byte)native;
            ToranWipeEvents.CheckForm(driver, mode, ref result);
            return result;
        }

        game.tmpEventFlagS[47] = 0x40;
        Begin(script);
        Dispatch(2, () => game.tmpEventFlagS[47] |= 2);
        Dispatch(5, () => game.battle_data = new());
        game.tmpEventFlagS[47] |= 8;
        Defeat(() => { game.tmpEventFlagS[47] |= 4; game.storyFlagS[1] |= 1; });
        Equal(game.tmpEventFlagS[47] == 0x48 && game.storyFlagS[1] == 0, "Defeat must rewind just the battle's scene and callback bits.");
        Equal(Eligible(1) == 0, "The guard immediately restarted the battle.");
        var original = driver.eventWK;
        driver.eventWK = new() { eventForm = form.ToList(), eventCom = [41, 2, 6, 9, 47, 2, 71, 0, 253, 253, 253, 253, 253] };
        Equal(Eligible(1) == 0, "The adjacent actor immediately started the same fight.");
        driver.eventWK = new() { eventForm = form.ToList(), eventCom = [3, 255, 253] };
        Equal(Eligible(1) == 1, "An unrelated exit was blocked.");
        driver.eventWK = original;
        Equal(Eligible(0) == 0 && Eligible(1) == 1, "Leaving and re-entering the trigger did not re-arm the fight.");

        Begin(script);
        Dispatch(2, () => game.tmpEventFlagS[47] |= 2);
        Dispatch(5, () => game.battle_data = new());
        ToranWipeEvents.AfterCleanup(null, 0); // Native win/retreat.
        ToranWipeEvents.Recover(run);
        Equal((game.tmpEventFlagS[47] & 2) != 0 && Eligible(1) == 1, "An ordinary battle return undid the scene.");

        // vb8:1:3 can set flags 37.4 and 45.32 after scheduling its fight.
        byte[] continuation = [71, 0, 9, 37, 4, 9, 45, 32, 253];
        Begin(continuation);
        game.tmpEventFlagS[37] = 4;
        Dispatch(0, () => game.battle_data = new());
        Dispatch(2, () => game.tmpEventFlagS[37] |= 4); // Set before this event, carried in a loaded save.
        Dispatch(5, () => game.tmpEventFlagS[45] |= 32);
        Defeat(() => { });
        Equal(game.tmpEventFlagS[37] == 4 && game.tmpEventFlagS[45] == 0, "The continuation lost a preexisting flag or awarded the follow-up event.");
        driver.eventComTMPindex = 2;
        ToranWipeEvents.Begin(driver);
        Equal(driver.eventComTMP.SequenceEqual(new byte[] { 253 }), "The pending native continuation was executed after recovery.");
        ToranWipeEvents.LeaveRoom(1);
        Equal(Eligible(1) == 1, "Returning to the room did not re-arm a room-wide trigger.");

        Begin(script);
        game.tmpEventFlagS[47] = 0;
        Dispatch(2, () => game.tmpEventFlagS[47] |= 2);
        Dispatch(5, () => { }); // Native did not allocate a battle for this event.
        game.battle_data = new();
        Defeat(() => game.storyFlagS[4] |= 8);
        Equal(game.tmpEventFlagS[47] == 2 && game.storyFlagS[4] == 0 && Eligible(1) == 1, "A failed event launch attached to another encounter.");

        Begin(script);
        Dispatch(5, () => game.battle_data = new());
        var before = ToranWipeEvents.BeforeCleanup();
        game.storyFlagS[4] |= 8;
        ToranWipeEvents.AfterCleanup(before, -1);
        ToranCampaign.Current = new(); // Restoring a save creates another run.
        ToranWipeEvents.Recover(ToranCampaign.Current);
        Equal(game.storyFlagS[4] == 8 && Eligible(1) == 1, "A stale encounter changed a loaded run.");
        ToranCampaign.Current.Options = new OpenWorldOptions(recruitmentMode: OpenWorldRecruitmentMode.Roster);
        Equal(ToranWipeEvents.BeforeCleanup() is null, "Roster-mode cleanup was observed as a Nuzlocke wipe.");
    }

    private static void Equal(bool valid, string failure)
    {
        if (!valid) throw new InvalidOperationException(failure);
    }
}
