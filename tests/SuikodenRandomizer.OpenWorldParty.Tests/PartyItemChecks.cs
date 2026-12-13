using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

internal static class PartyItemChecks
{
    internal static void Run()
    {
        var oldCampaign = ToranCampaign.Current;
        var run = ToranCampaign.Current = new() { SealMask = 127 };
        var party = OldSrcBase.game_work.party_data;
        var menu = WindowManager.Instance.menuWindow.menuTool;
        var work = G_cmd_c.command_work;
        var pad = OldSrcBase.sys_work;
        work.step = 1;
        work.index = 6;
        pad.PadTrig = 0x20;
        party.party_item_kazu = 0;
        AvatarPartyItems.Refresh();
        // The warehouse prefix starts its delegate but leaves native index 6
        // intact. The custom Party Items prefix still sees the same Confirm.
        var picker = work.func;
        WarehouseMenu.Owner = work.Pointer;
        Check(!AvatarPartyItems.OpenIfOnlyCustom() && work.func == picker && work.step == 1 && work.index == 6 &&
              !menu.PartyGray && !menu.DescriptionOpen, "Warehouse confirmation also opened the Party Items list.");
        WarehouseMenu.Owner = IntPtr.Zero;
        Check(menu.Rows.Contains(LiberationSealPlan.Name(7)) && AvatarPartyItems.OpenIfOnlyCustom() && work.func == G_cmd_c.command_dougu40 &&
              menu.PartyGray && menu.DescriptionOpen && menu.Selected == 0 && work.index == 0, "Saved seals failed to open the native empty Party Items screen.");
        Check(AvatarPartyItems.HandleList() && party.party_item_kazu == 0, "A custom row reached native item use.");

        party.party_item_kazu = 4;
        party.party_item[0] = 42;
        party.party_item[1] = 8;
        party.party_item[2] = 10;
        party.party_item[3] = 11;
        AvatarPartyItems.Refresh();
        Check(menu.Rows.Length == 10 && menu.Rows[0] == "Native 42" && menu.Rows[4] == LiberationSealPlan.Name(1) &&
              menu.Page == 1 && menu.Pages == 2 && !AvatarPartyItems.HandleList(), "Native items must stay first and retain their use action.");
        pad.PadTrig = 0;
        pad.PadRTrig = 1;
        for (int i = 0; i < 10; i++) Check(AvatarPartyItems.HandleList(), "Lost input on a paged Party Items list.");
        Check(menu.Page == 2 && menu.Pages == 2 && menu.Rows[0] == LiberationSealPlan.Name(7) && menu.Selected == 0 &&
              menu.Description.Contains("Gregminster") && work.index < party.party_item_kazu, "Scrolling did not reveal later seals or retained an unsafe native index.");
        pad.PadTrig = 0x40;
        Check(!AvatarPartyItems.HandleList() && menu.Page == 1, "Cancel failed to return to the native picker.");
        pad.PadRTrig = pad.PadTrig = 0;
        var original = OldSrcBase.game_work.party_data;
        OldSrcBase.game_work.party_data = new();
        Check(!AvatarPartyItems.HandleList(), "Stale rows leaked into another save.");
        OldSrcBase.game_work.party_data = original;
        ToranCampaign.Current = null;
        AvatarPartyItems.Refresh();
        Check(!AvatarPartyItems.HandleList() && !AvatarPartyItems.OpenIfOnlyCustom(), "Vanilla Party Items was intercepted.");
        var oldRuntime = AvatarRuntime.Current;
        var treasure = TreasureShuffleProfile.Create("native-keepsake-test");
        var chest = LiberationSealPlan.ExtraChest(treasure.Seed);
        var flags = OldSrcBase.game_work.tmpEventFlagS;
        byte oldFlag = flags[chest.FlagIndex];
        flags[chest.FlagIndex] |= chest.FlagMask;
        AvatarRuntime.Current = new() { TreasureActive = true, TreasureProfile = treasure };
        party.party_item_kazu = 0;
        work.index = 6;
        work.step = 1;
        pad.PadTrig = 0x20;
        AvatarPartyItems.Refresh();
        Check(menu.Rows.SequenceEqual(new[] { "10 arrows" }) && AvatarPartyItems.OpenIfOnlyCustom() && menu.Description.Contains("arrows"),
            "An already-opened story chest failed to appear in native Party Items after loading.");
        flags[chest.FlagIndex] = oldFlag;
        run.Seals = new("talisman-menu", false, SealTravel.Free, true);
        run.SealMask = 0;
        ToranCampaign.Current = run;
        AvatarRuntime.Current = null;
        var talisman = run.Seals.EscapeTalismanChest!;
        byte savedFlag = flags[talisman.FlagIndex];
        flags[talisman.FlagIndex] &= (byte)~talisman.FlagMask;
        AvatarPartyItems.Refresh();
        Check(!AvatarKeyItems.Names(run).Contains(LiberationSealPlan.EscapeTalisman), "Undiscovered talisman appeared.");
        var grant = new Event_c
        {
            eventWK = new() { flag1 = 32, eventPut = new byte[] { 8, (byte)talisman.FlagIndex, talisman.FlagMask, 6, 0, 6 }.ToList() },
            eventComTMP = new(talisman.Script.ToArray()),
            eventComTMPindex = talisman.ItemOperandOffset
        };
        Check(!AvatarKeyItemChest.Prefix(grant, out _) && grant.eventKettei == 1 &&
            run.Notices.Contains("Found the Escape Talisman.") && (flags[talisman.FlagIndex] & talisman.FlagMask) != 0,
            "Native chest claim did not grant the permanent talisman.");
        Check(AvatarKeyItemChest.Prefix(grant, out _), "Claim was replayed at command end.");
        work.index = 6;
        work.step = 1;
        AvatarPartyItems.Refresh();
        Check(menu.Rows.SequenceEqual(new[] { LiberationSealPlan.EscapeTalisman }) && AvatarPartyItems.OpenIfOnlyCustom(),
            "Collected talisman did not appear in Party Items.");
        var village = OldSrcBase.global_work.village_c;
        string oldAsset = village.vil.name;
        var oldLocation = (party.field_village_flag, party.area_no, party.vil_no, party.map_no, party.x, party.y);
        run.Talisman = new(widePlacement: true);
        village.vil.name = "va7";
        (party.field_village_flag, party.area_no, party.vil_no, party.map_no, party.x, party.y) =
            (0, 0, 6, 0, 32, 59);
        ToranEscapeTalisman.EnterRoom(village);
        var entry = run.Talisman.Entrance;
        Check(run.Talisman.WidePlacement && entry?.Map == 0 && entry.X == 32 && entry.Y == 59, "Native arrival did not capture entry.");
        var stock = new EVENT_WK { flag1 = 0, eventCom = new(new byte[] { 3, 255, 253 }) };
        var room = new EVENT_VL { mapEventMax = 1, eventDat = new() { stock } };
        ToranEscapeTalisman.Prepare(run, "va7", 6, room);
        Check(room.mapEventMax == 2 && room.eventDat[0] == stock && stock.eventCom.SequenceEqual(new byte[] { 3, 255, 253 }),
            "The synthetic travel event replaced a stock exit.");
        for (int i = 0; i < 2; i++)
        {
            (party.map_no, party.x, party.y) = (6, 15, 23);
            ToranEscapeTalisman.EnterRoom(village);
            Check(run.Talisman.WidePlacement && run.Talisman.Entrance == entry, "A floor change replaced the entrance or placement policy.");
            var driver = new Event_c { eventWK = room.eventDat[1], eventComTMP = new(room.eventDat[1].eventCom.ToArray()) };
            WindowManager.Instance.menuWindow.IsOpen = true;
            Check(AvatarPartyItems.HandleList() && menu.Description.Contains("Close the menu"), "Confirm did not queue escape.");
            byte result = 0;
            ToranEscapeTalisman.Filter(driver, 0, ref result);
            Check(result == 0, "Escape started while the native picker was open.");
            WindowManager.Instance.menuWindow.IsOpen = false;
            var unrelated = new Event_c { eventWK = stock };
            ToranEscapeTalisman.Filter(unrelated, 0, ref result);
            Check(result == 0, "An unrelated native event was forced.");
            ToranEscapeTalisman.Filter(driver, 0, ref result);
            Check(result == 1, "The dedicated event did not activate after closing the menu.");
            ToranEscapeTalisman.Dispatch(driver);
            Check(driver.eventComTMP.SequenceEqual(new byte[] { 3, 0, 32, 59, 253 }) &&
                party.party_item_kazu == 0 && (flags[talisman.FlagIndex] & talisman.FlagMask) != 0,
                "Escape used the wrong entrance or consumed the key.");
            result = 0;
            ToranEscapeTalisman.Filter(driver, 0, ref result);
            Check(result == 0, "The same escape request replayed.");
        }
        (party.area_no, party.vil_no, party.map_no) = (0, 0, 0);
        village.vil.name = "va1";
        ToranEscapeTalisman.EnterRoom(village);
        Check(AvatarPartyItems.HandleList() && menu.Description.Contains("cannot be used here"), "Town escape was not rejected.");
        Check(run.Talisman.WidePlacement && run.Talisman.Entrance == null, "Town retained a dungeon entrance or lost the placement policy.");
        run.TalismanRestoring = true;
        (party.area_no, party.vil_no, party.map_no) = (0, 6, 6);
        village.vil.name = "va7";
        ToranEscapeTalisman.EnterRoom(village);
        party.map_no = 7;
        ToranEscapeTalisman.EnterRoom(village);
        Check(run.Talisman.Entrance == null, "A later floor invented an entrance for an unbound restore.");

        foreach (bool wide in new[] { false, true })
        {
            foreach (bool reload in new[] { false, true })
            {
                run.Talisman = new(widePlacement: wide);
                ToranEscapeTalisman.EnterField();
                Arrive("vb3", 1, 2, 20, 39, 38);
                var lepant = new EscapeEntrance(EscapeRegion.Lepant, 1, 2, 20, 39, 38);
                Detour("vb3", 1, 2, 28, 21, 59, lepant, reload);
                Arrive("vb3", 1, 2, 20, 9, 39);
                CheckReturn(lepant);
                Arrive("vb3", 1, 2, 28, 21, 59);
                Arrive("vb3", 1, 2, 29, 19, 28);
                if (reload) Reload("vb3", 1, 2, 29, 19, 28);
                Arrive("vb3", 1, 2, 30, 19, 26);
                CheckReturn(lepant);
                Arrive("vb3", 1, 2, 0, 29, 74);
                Check(run.Talisman.Entrance == null && run.Talisman.WidePlacement == wide, "A visit to Kouan retained Lepant's entrance.");

                Arrive("vf2", 5, 1, 0, 19, 10);
                var seek = new EscapeEntrance(EscapeRegion.SeekValley, 5, 1, 0, 19, 10);
                Arrive("vf2", 5, 1, 6, 11, 14);
                Detour("vf4", 5, 4, 1, 19, 27, seek, reload);
                Arrive("vf2", 5, 1, 6, 11, 14);
                CheckReturn(seek);
                Arrive("vf4", 5, 4, 0, 19, 27);
                Check(run.Talisman.Entrance == null && run.Talisman.WidePlacement == wide, "The story-only Seek scene counted as a detour.");
            }
            ToranEscapeTalisman.EnterField();
            Reload("vb3", 1, 2, 28, 21, 59);
            Arrive("vb3", 1, 2, 29, 19, 28);
            Check(run.Talisman.Entrance == null, "A save in the roulette room invented an entrance.");
            Reload("vf4", 5, 4, 1, 19, 27);
            Arrive("vf2", 5, 1, 6, 11, 14);
            Check(run.Talisman.Entrance == null, "An unbound Seek save invented an entrance.");
        }

        void Reload(string asset, byte area, byte number, byte map, byte x, byte y)
        {
            run.Talisman = EscapeTalismanState.Parse(run.Talisman!.ToString());
            run.TalismanRegion = EscapeRegion.None;
            run.TalismanRestoring = true;
            Arrive(asset, area, number, map, x, y);
        }

        void Detour(string asset, byte area, byte number, byte map, byte x, byte y, EscapeEntrance expected, bool reload)
        {
            Arrive(asset, area, number, map, x, y);
            if (reload) Reload(asset, area, number, map, x, y);
            var side = new EVENT_VL { mapEventMax = 1, eventDat = new() { stock } };
            ToranEscapeTalisman.Prepare(run, asset, map, side);
            Check(run.Talisman!.Entrance == expected && side.mapEventMax == 1 &&
                AvatarPartyItems.HandleList() && menu.Description.Contains("cannot be used here"), "A detour consumed the entrance or allowed escape.");
        }

        void CheckReturn(EscapeEntrance expected)
        {
            var current = new EVENT_VL { mapEventMax = 1, eventDat = new() { stock } };
            ToranEscapeTalisman.Prepare(run, village.vil.name, party.map_no, current);
            var escape = new Event_c { eventWK = current.eventDat[1], eventComTMP = new(current.eventDat[1].eventCom.ToArray()) };
            Check(run.Talisman!.Entrance == expected && AvatarPartyItems.HandleList() && menu.Description.Contains("Close the menu"),
                "The detour replaced the original dungeon entrance or disabled the item.");
            ToranEscapeTalisman.Dispatch(escape);
            Check(escape.eventComTMP.SequenceEqual(new byte[] { 3, expected.Map, expected.X, expected.Y, 253 }),
                "The escape transfer returned to the wrong room or tile.");
        }

        ToranEscapeTalisman.EnterField();
        Arrive("ve2", 4, 1, 3, 27, 28);
        var qlonEntrance = new EscapeEntrance(EscapeRegion.Qlon, 4, 1, 3, 27, 28);
        Arrive("ve2", 4, 1, 22, 23, 38);
        Arrive("vi1", 8, 0, 0, 23, 35);
        Check(run.Talisman.Entrance == qlonEntrance, "The sword portal erased the original Qlon entrance.");
        var pastRoom = new EVENT_VL { mapEventMax = 1, eventDat = new() { stock } };
        ToranEscapeTalisman.Prepare(run, "vi1", 0, pastRoom);
        Check(pastRoom.mapEventMax == 1 && ToranEscapeTalisman.Request().Contains("cannot be used here"),
            "The Talisman could be used inside the village.");
        Arrive("vi1", 8, 0, 2, 19, 27);
        Check(run.Talisman.Entrance == qlonEntrance, "Entering a village house erased the Qlon entrance.");
        string inVillage = run.Talisman.ToString();
        foreach (bool reload in new[] { false, true })
        {
            if (reload)
            {
                run.Talisman = EscapeTalismanState.Parse(inVillage);
                run.TalismanRegion = EscapeRegion.None;
                run.TalismanRestoring = true;
                Arrive("vi1", 8, 0, 2, 19, 27);
                Arrive("vi1", 8, 0, 0, 37, 57);
            }
            Arrive("ve2", 4, 1, 22, 23, 51);
            var qlonRoom = new EVENT_VL { mapEventMax = 1, eventDat = new() { stock } };
            ToranEscapeTalisman.Prepare(run, "ve2", 22, qlonRoom);
            var escape = new Event_c { eventWK = qlonRoom.eventDat[1], eventComTMP = new(qlonRoom.eventDat[1].eventCom.ToArray()) };
            Check(ToranEscapeTalisman.Request().Contains("Close the menu"), "Qlon no longer accepted an escape request.");
            ToranEscapeTalisman.Dispatch(escape);
            Check(escape.eventComTMP.SequenceEqual(new byte[] { 3, 3, 27, 28, 253 }),
                "The village return replaced the cave entrance with the lower cave landing.");
        }
        run.Talisman = new();
        run.TalismanRestoring = true;
        Arrive("vi1", 8, 0, 0, 23, 35);
        Arrive("ve2", 4, 1, 22, 23, 51);
        Check(run.Talisman.Entrance == null, "A village save without provenance treated the portal landing as the cave entrance.");

        void Arrive(string asset, byte area, byte number, byte map, byte x, byte y)
        {
            village.vil.name = asset;
            (party.area_no, party.vil_no, party.map_no, party.x, party.y) = (area, number, map, x, y);
            ToranEscapeTalisman.EnterRoom(village);
        }

        (party.field_village_flag, party.area_no, party.vil_no, party.map_no, party.x, party.y) = oldLocation;
        village.vil.name = oldAsset;
        AvatarPartyItems.Refresh();
        Check(menu.Rows.SequenceEqual(new[] { LiberationSealPlan.EscapeTalisman }), "Refresh lost the collected talisman.");
        flags[talisman.FlagIndex] = savedFlag;
        AvatarRuntime.Current = oldRuntime;
        ToranCampaign.Current = oldCampaign;
    }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class WarehouseMenu
    {
        internal static IntPtr Owner;
        internal static bool OwnsPicker(IntPtr work) => Owner == work;
    }
}
