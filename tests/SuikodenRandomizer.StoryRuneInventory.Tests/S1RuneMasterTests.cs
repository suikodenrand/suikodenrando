extern alias GSD1;

using System;
using System.Linq;
using SuikodenRandomizer.Unified;
using Shop = GSD1.h_monsyo_c;

internal static class S1RuneMasterTests
{
    internal static void Run()
    {
        var previous = GSD1.OldSrcBase.game_work;
        var tables = GSD1.G_monsyo_c_data.monsyo_data_table;
        try { Exercise(); }
        finally
        {
            GSD1.OldSrcBase.game_work = previous;
            GSD1.G_monsyo_c_data.monsyo_data_table = tables;
            Shop.monsyo_work = null;
            Shop.monsyo_fuuin_table = [];
            StoryRuneSlots.Session = null;
            S1RuneMaster.Reset();
        }
    }

    private static void Exercise()
    {
        int count = 0;
        void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
            count++;
        }

        var game = GSD1.OldSrcBase.game_work = new();
        game.party_data = new() { chara_code = [8, 4], narabi = [1, 0], player_kazu = 2 };
        GSD1.G_monsyo_c_data.monsyo_data_table = Enumerable.Range(0, 32).Select(_ => new GSD1.MONSYO_DATA()).ToList();
        foreach (short id in game.party_data.chara_code)
        {
            var actor = new GSD1.PLAYER_DATA { chara_id = id };
            actor.player_base.chara_no = id;
            actor.player_base.item = Enumerable.Range(0, 9).Select(_ => new GSD1.PLAYER_ITEM()).ToList();
            game.player_data.Add(actor);
        }
        var hero = game.player_data[0].player_base;
        var donor = game.player_data[1].player_base;
        var story = hero.monsyo_data;
        var work = Shop.monsyo_work = new() { player_kazu = 2, player_data = [game.player_data[1], game.player_data[0]], index = 1 };
        Shop.monsyo_fuuin_table = [new(0, 0), new(31, 169), new(2, 62), new(3, 63), new(22, 154)];
        donor.item[0] = new() { item_id = 4, soubi = 1, data = 3 };
        donor.item[1] = new() { item_id = 169 };
        donor.item[2] = new() { item_id = 63 };
        donor.item_kazu = 3;
        byte saved = 0;
        var slot = StoryRuneSlots.Session = new StoryRuneSelection(1, 0, value => saved = value);
        int result = 0;

        byte Preview(int index)
        {
            S1RuneMaster.Preview.Prefix(index, out var state);
            try { return work.player_data[index].player_base.monsyo_data.monsyo_id; }
            finally { S1RuneMaster.Preview.Restore(state); }
        }

        void Confirm(int from, int item, int entry)
        {
            work.selected_player = from;
            work.selected_item = item;
            work.fuuin_no = entry;
            work.index = 1;
            work.step = 1;
            GSD1.OldSrcBase.sys_work.PadTrig = 0x20;
            Check(!S1RuneMaster.Attach.Prefix(ref result, out var change) && change == null && result == -1,
                "Hero confirmation did not stay in the native shop.");
            GSD1.OldSrcBase.sys_work.PadTrig = 0;
        }

        void ConfirmRemove(int row = 1, bool approved = true)
        {
            work.index = row;
            work.step = 1;
            GSD1.OldSrcBase.sys_work.PadTrig = 0x20;
            S1RuneMaster.RemovalChoice.Prefix(out var token);
            work.selected_player = row;
            work.selected_item = 2;
            if (approved) work.step = 0;
            S1RuneMaster.RemovalChoice.Capture(token);
            GSD1.OldSrcBase.sys_work.PadTrig = 0;
        }

        // Mirrors the order in monsyo_tsukeru03 step 10. Native del_item
        // shifts references, then add_item overwrites the recycled record.
        void Commit(bool interrupt = false)
        {
            Check(work.step == 10 && ReferenceEquals(hero.monsyo_data, story), "Confirmation altered Soul Eater.");
            Check(S1RuneMaster.Attach.Prefix(ref result, out var change) && change != null &&
                !ReferenceEquals(hero.monsyo_data, story) && Preview(1) == slot.Equipped, "Wrong attach projection.");
            var bag = work.player_data[work.selected_player].player_base;
            int old = Shop.GetMonsyoItemId(hero.monsyo_data.monsyo_id);
            hero.monsyo_data.monsyo_id = (byte)Shop.monsyo_fuuin_table[work.fuuin_no].monsyo_id;
            var recycled = bag.item[work.selected_item];
            bag.item_kazu--;
            for (int i = work.selected_item; i < bag.item_kazu; i++) bag.item[i] = bag.item[i + 1];
            bag.item[bag.item_kazu] = recycled;
            if (old > 0)
            {
                recycled.item_id = (ushort)old;
                bag.item_kazu++;
            }
            work.step = 11;
            S1RuneMaster.Attach.Finish(change, interrupt ? new Exception("Controlled interruption") : null);
            Check(ReferenceEquals(hero.monsyo_data, story) && story.monsyo_id == 1, "Story record lost during exchange.");
        }

        Check(Preview(1) == 0 && ReferenceEquals(hero.monsyo_data, story), "Before story acquisition");
        story.monsyo_id = 1;
        donor.monsyo_data.monsyo_id = 27;
        Check(Preview(1) == 0 && Preview(0) == 27 && story.monsyo_id == 1, "Preview changed a different slot.");
        work.step = 1;
        Check(S1RuneMaster.Attach.Prefix(ref result, out _), "Cancel must remain native.");
        work.index = 0;
        GSD1.OldSrcBase.sys_work.PadTrig = 0x20;
        Check(S1RuneMaster.Attach.Prefix(ref result, out _), "Intercepted another recipient.");
        StoryRuneSlots.Session = null;
        work.index = 1;
        Check(S1RuneMaster.Attach.Prefix(ref result, out _) && Preview(1) == 1, "Unaffected mode changed.");
        work.selected_player = 0;
        work.step = 0;
        Check(S1RuneMaster.Remove.Prefix(ref result, out var other) && other == null, "Normal removal intercepted.");
        work.selected_player = 1;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _) && story.monsyo_id == 1, "Stale native story removal.");
        StoryRuneSlots.Session = slot;

        Confirm(0, 1, 4);
        Check(work.step == 1, "Wrong native orb mapping allowed.");
        Confirm(0, 1, 1);
        StoryRuneSlots.Session = null;
        S1RuneMaster.Reset();
        work.index = 0;
        Check(!S1RuneMaster.Attach.Prefix(ref result, out _) && work.step == 1 &&
            ReferenceEquals(hero.monsyo_data, story), "Shop commit after session switch.");
        StoryRuneSlots.Session = slot;
        Confirm(0, 1, 1);
        work.Pointer += 1;
        Check(!S1RuneMaster.Attach.Prefix(ref result, out _) && work.step == 1, "Attach in a different shop.");
        Confirm(0, 1, 1);
        game.party_data.narabi = [0, 1];
        Check(!S1RuneMaster.Attach.Prefix(ref result, out _) && work.step == 1 && donor.item_kazu == 3,
            "Stale shop order.");
        game.party_data.narabi = [1, 0];
        Confirm(0, 1, 1);
        donor.item[1].soubi = 1;
        Check(!S1RuneMaster.Attach.Prefix(ref result, out _) && work.step == 1 && saved == 0, "Changed source accepted.");
        donor.item[1].soubi = 0;
        Confirm(0, 1, 1);
        Commit();
        Check(saved == 31 && Preview(1) == 31 && donor.item_kazu == 2 && donor.item[1].item_id == 63 &&
            donor.item[0] is { item_id: 4, soubi: 1, data: 3 }, "Cross-character equip or pocket shift.");
        donor.item[2].item_id = 0;
        Check(slot.BattleRune(true) == 31 && slot.BattleRune(false) == 0, "Still depends on source item or skips story.");
        game.party_data.player_kazu = 1;
        game.party_data.narabi = [0, 1];
        Check(slot.BattleRune(OrbInventory.HasStoryRune(1)) == 31, "Departed holder disabled an equipped rune.");
        game.party_data.player_kazu = 2;
        game.party_data.narabi = [1, 0];

        Confirm(0, 1, 3);
        Commit(true);
        Check(saved == 31 && donor.item_kazu == 2 && donor.item[1].item_id == 63, "Interrupted replacement rollback.");
        Confirm(0, 1, 3);
        Commit();
        Check(saved == 3 && donor.item_kazu == 2 && donor.item[1].item_id == 169, "Replaced orb was not returned.");

        hero.item_kazu = 9;
        hero.item[6].item_id = 62;
        Confirm(1, 6, 2);
        Commit();
        Check(saved == 2 && hero.item_kazu == 9 && hero.item[8].item_id == 63, "Full-pocket replacement.");

        ConfirmRemove(1, false);
        Check(work.step == 1, "Full pockets should keep the chooser open.");
        ConfirmRemove();
        Check(!S1RuneMaster.Remove.Prefix(ref result, out var full) && full == null && work.step == 1 &&
            saved == 2 && ReferenceEquals(hero.monsyo_data, story), "Full-pocket removal.");
        hero.item_kazu = 8;
        ConfirmRemove();
        work.selected_item = 1;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _) && saved == 2, "Wrong return item.");
        ConfirmRemove();
        work.selected_player = 0;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _) && donor.monsyo_data.monsyo_id == 27, "Different actor.");
        ConfirmRemove();
        StoryRuneSlots.Session = new StoryRuneSelection(1, 2);
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _) && saved == 2, "Different session with same rune.");
        StoryRuneSlots.Session = slot;
        ConfirmRemove();
        work.Pointer += 1;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _), "Different shop on removal.");
        ConfirmRemove();
        S1RuneMaster.Reset();
        work.selected_player = 0;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _), "Reset and recipient change on removal.");
        ConfirmRemove(0);
        Check(S1RuneMaster.Remove.Prefix(ref result, out var normal) && normal == null, "Next normal removal blocked.");
        for (int attempt = 0; attempt < 2; attempt++)
        {
            ConfirmRemove();
            Check(S1RuneMaster.Remove.Prefix(ref result, out var change) && change != null &&
                hero.monsyo_data.monsyo_id == 2, "Missing remove projection.");
            hero.monsyo_data.monsyo_id = 0;
            hero.item[hero.item_kazu++].item_id = attempt == 0 ? (ushort)169 : (ushort)62;
            work.step = 1;
            Check(Preview(1) == 0, "Re-inserted ordinary rune during removal.");
            S1RuneMaster.Remove.Finish(change, null);
            if (attempt == 0)
                Check(saved == 2 && hero.item_kazu == 8 && hero.item[8].item_id == 63, "Invalid native return rollback.");
        }
        Check(saved == 0 && hero.item_kazu == 9 && hero.item[8].item_id == 62 && Preview(1) == 0 &&
            story.monsyo_id == 1 && ReferenceEquals(hero.monsyo_data, story), "Removal failed.");
        work.step = 0;
        Check(!S1RuneMaster.Remove.Prefix(ref result, out _) && hero.item_kazu == 9, "Duplicate removal.");
        // Exercise every native orb through confirmation, exchange, party
        // query and removal. A passive must never overwrite Soul Eater.
        foreach (var (id, item) in Shop.OrbIds)
        {
            GSD1.G_monsyo_c_data.monsyo_data_table[id].type = (ushort)(id is >= 8 and <= 13 ? 0x8001 : id is >= 14 and <= 26 ? 2 : 0);
            Shop.monsyo_fuuin_table[4] = new((short)id, (short)item);
            hero.item[8].item_id = (ushort)item;
            Confirm(1, 8, 4);
            Commit();
            Check(saved == id && Preview(1) == id && hero.item_kazu == 8, "Equip " + id);
            int champion = 0, sunbeam = 0, existing = 1;
            S1RuneMasterParty.Postfix(24, ref champion);
            S1RuneMasterParty.Postfix(20, ref sunbeam);
            S1RuneMasterParty.Postfix(24, ref existing);
            Check(champion == (id == 24 ? 1 : 0) && sunbeam == (id == 20 ? 1 : 0) && existing == 1, "Party effect " + id);
            var native = GSD1.BattleBase.battle_work;
            native.player_kazu = 2;
            native.p_battle_data = [new(), new() { player_data = game.player_data[1] }, new() { player_data = game.player_data[0] }];
            int observations = 0;
            foreach (var method in S1PassiveEffects.Targets())
            {
                S1PassiveEffects.Prefix(method, out var effect);
                if (effect != null)
                {
                    observations++;
                    Check(hero.monsyo_data.monsyo_id == id && story.monsyo_id == 1 &&
                        donor.monsyo_data.monsyo_id == 27, "Wrong passive owner.");
                    S1PassiveEffects.Prefix(method, out var nested);
                    Check(nested == null, "Nested effect displaced the original.");
                }
                S1PassiveEffects.Restore(effect);
                Check(ReferenceEquals(hero.monsyo_data, story), "Passive leaked.");
            }
            Check(observations == (id switch { 14 => 2, 15 or 16 or 17 or 18 or 20 or 22 or 23 or 25 or 26 => 1, _ => 0 }),
                "Wrong effect count for rune " + id);
            S1PassiveEffects.Speed.Prefix(donor, out var otherSpeed);
            Check(otherSpeed == null, "Gale applied to companion.");
            S1PassiveEffects.Speed.Prefix(hero, out var speed);
            Check((speed != null) == (id == 19), "Gale availability");
            S1PassiveEffects.Speed.Finalizer(speed);
            if (id == 24)
            {
                StoryRuneSlots.Session = null;
                int inactive = 0;
                S1RuneMasterParty.Postfix(24, ref inactive);
                StoryRuneSlots.Session = slot;
                game.party_data.player_kazu = 1;
                S1RuneMasterParty.Postfix(24, ref inactive);
                game.party_data.player_kazu = 2;
                Check(inactive == 0 && item == 151, "Champion persisted outside the party or session.");
            }
            ConfirmRemove();
            work.selected_item = 4;
            Check(S1RuneMaster.Remove.Prefix(ref result, out var change) && change != null &&
                hero.monsyo_data.monsyo_id == id, "Remove " + id);
            hero.monsyo_data.monsyo_id = 0;
            hero.item[hero.item_kazu++].item_id = (ushort)item;
            work.step = 1;
            S1RuneMaster.Remove.Finish(change, null);
            int removed = 0;
            S1RuneMasterParty.Postfix(24, ref removed);
            Check(saved == 0 && hero.item_kazu == 9 && hero.item[8].item_id == item &&
                ReferenceEquals(hero.monsyo_data, story) && story.monsyo_id == 1 && removed == 0, "Return " + id);
        }
        Console.WriteLine($"{count} S1 Rune Master assertions passed, all 30 orbs including Champion and Sunbeam.");
    }
}
