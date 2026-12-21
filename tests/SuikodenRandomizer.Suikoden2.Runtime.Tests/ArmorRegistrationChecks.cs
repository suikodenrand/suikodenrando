using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Program
{
    // Deliberately index the result without guarding -1, like G2_item_mvck
    // when Optimize or the equipment preview supplies no item definition.
    private static bool PreviewFindsArmor(GAME_WORK game, PARTY_ITEM item)
    {
        int index = G2_SYS.G2_item_search((item.use_cnt >> 4) & 7, item.item_no, 1);
        return game.have_data[index].union_data == game.ovit_data.bogu_data[item.item_no];
    }

    private static IEnumerable<(string Name, Action Run)> ArmorRegistrationChecks()
    {
        yield return ("S2 unrestricted recruit can keep a shield and accessories on a class 6 donor", () =>
        {
            var game = Fixture(1, 2);
            game.chara_data.c_kotei_dat[2].soubi_kanou = 0;
            game.chara_data.ckd_info[2][1] = 6;
            game.ovit_data.bogu_data[38] = ArmorData(1, 4, 2, 30);
            game.ovit_data.bogu_data[55] = ArmorData(127, 8, 2, 30);
            var original = new Gsd2EquipmentSnapshot
            {
                Armor = [0, 0, 38],
                Items = [55, 55, 0],
                ItemUses = [0x10, 1, 0]
            };
            Gsd2EquipmentSnapshot Plan() => Gsd2EquipmentBalance.Plan(game, game.chara_data, 1, 2, original);
            Check(Plan().TransferToBag.Length == 2, "The ordinary class restrictions were lost.");
            Gsd2EquipmentRules.Unrestricted = true;
            try
            {
                var result = Plan();
                Check(result.TransferToBag.Length == 0 && result.Armor.SequenceEqual(original.Armor) &&
                    result.Items.SequenceEqual(original.Items) && result.ItemUses.SequenceEqual(original.ItemUses),
                    "Unlocked gear was replaced, transferred or confused with a same-ID supply.");
            }
            finally { Gsd2EquipmentRules.Unrestricted = false; }
        }
        );
        yield return ("S2 Optimize and preview can look up the shield, robe and cape immediately after two joins", () =>
        {
            Gsd2Plugin.Mode = "Shuffle";
            Gsd2Plugin.Seed = "equipment-registration";
            Gsd2Plugin.JoiningEquipment = "MatchRole";
            Gsd2Plugin.JoiningWeaponLevel = "MatchRole";
            Gsd2Plugin.IncludeProtagonist = false;
            var game = Fixture(1);
            OldSrcBase.game_work = game;
            var runtime = new Gsd2Runtime();
            runtime.BeginNewGame();
            var choices = runtime.Profile.Assignments.Where(p => p.Key > 1 && p.Value > 1 && p.Key != p.Value && p.Key != 26 && p.Value != 26);
            var a = choices.First();
            var b = choices.First(p => p.Key != a.Key && p.Key != a.Value && p.Value != a.Key && p.Value != a.Value);
            foreach (var pair in new[] { a, b })
            {
                var original = game.chara_data.c_varia_dat[pair.Key];
                for (int ix = 0; ix < 3; ++ix)
                {
                    original.bogu_eqp[ix] = 0;
                    original.item_eqp[ix].item_no = original.item_eqp[ix].use_cnt = 0;
                }
                game.chara_data.c_kotei_dat[pair.Value].soubi_kanou = 0;
                game.chara_data.ckd_info[pair.Value][1] = 6;
            }
            game.chara_data.c_varia_dat[a.Key].bogu_eqp[2] = 38;
            var second = game.chara_data.c_varia_dat[b.Key];
            second.bogu_eqp[1] = 13;
            second.item_eqp[2].item_no = 55;
            second.item_eqp[2].use_cnt = 16;
            game.ovit_data.bogu_data[13] = ArmorData(6, 2, 1, 20);
            game.ovit_data.bogu_data[38] = ArmorData(1, 4, 2, 30);
            game.ovit_data.bogu_data[55] = ArmorData(127, 8, 2, 30);
            runtime.ObserveNativeDataset();
            runtime.CompleteNativeNewGame();
            SetParty(game, 1, (byte)a.Key);
            runtime.Tick();
            var bag = game.party_data.party_item;
            Check(bag[0].item_no == 38 && PreviewFindsArmor(game, bag[0]), "First join needs a reload");
            SetParty(game, 1, (byte)b.Key);
            runtime.Tick();
            void VerifyTransfers()
            {
                var items = bag.Where(x => x.item_no != 0).ToArray();
                Check(items.Select(x => x.item_no).SequenceEqual(new byte[] { 38, 13, 55 }) &&
                    items.All(x => x.use_cnt == 16 && PreviewFindsArmor(game, x)), "Transfer or definition missing");
                Check(game.have_data.Count(x => x.no != 0) == 3, "Unexpected or duplicate registration");
            }
            VerifyTransfers();
            runtime.Tick();
            runtime.BeginSave();
            runtime.BindSnapshot("armor-lookup");
            var saved = Gsd2NativeData.Characters(game.chara_data);
            runtime.EndSave();
            Check(runtime.FaultReason is null, "First join or save failed");
            VerifyTransfers();
            game.chara_data = saved;
            var loaded = new Gsd2Runtime();
            loaded.PrepareLoad("armor-lookup");
            loaded.CompleteLoad(true);
            loaded.Tick();
            Check(loaded.FaultReason is null, "Saved joins could not be loaded");
            VerifyTransfers();
            // Negative control. Removing one entry reproduces the original failure
            // without affecting the two items that remain registered.
            for (int i = 0; i < 3; i++)
            {
                int slot = G2_SYS.G2_item_search(1, bag[i].item_no, 0);
                var registered = game.have_data[slot];
                game.have_data[slot] = new HAVE_DATA();
                Reject<IndexOutOfRangeException>(() => PreviewFindsArmor(game, bag[i]));
                Check(PreviewFindsArmor(game, bag[(i + 1) % 3]) && PreviewFindsArmor(game, bag[(i + 2) % 3]), "Unrelated lookup failed");
                game.have_data[slot] = registered;
            }
        }
        );

        yield return ("S2 repeated armor IDs share one lookup and a consumable with the same ID stays intact", () =>
        {
            var game = Fixture(1);
            OldSrcBase.game_work = game;
            var food = new UNI_DATA();
            G2_SYS.G2_have_data_put(0, 10, food);
            G2_SYS.G2_have_data_put(1, 11, game.ovit_data.bogu_data[11]);
            var existing = game.have_data[1];
            var writes = new List<byte>();
            G2_SYS.BeforeDefinition = row => writes.Add(row.no);
            try
            {
                var transfer = new byte[] { 10, 11, 10, 12, 11, 12 };
                Gsd2ArmorRegistration.Plan(game, transfer)!.Register(game);
                Gsd2ArmorRegistration.Plan(game, transfer)!.Register(game);
            }
            finally { G2_SYS.BeforeDefinition = null; }
            Check(writes.SequenceEqual(new byte[] { 10, 12 }), "Existing armor was registered twice or a new ID was skipped");
            Check(game.have_data[0].union_data == food && game.have_data[0].kind == 0 &&
                game.have_data[1] == existing && game.have_data.Count(x => x.no != 0) == 4, "Other lookup changed");
        }
        );

        yield return ("S2 a full armor lookup postpones the whole transfer and retries when room opens", () =>
        {
            var setup = UnwearableJoin("Shuffle");
            var game = setup.Game;
            var runtime = setup.Runtime;
            var fighter = game.chara_data.c_varia_dat[setup.Role];
            var before = Gsd2EquipmentSnapshot.Capture(fighter);
            int logs = Gsd2Plugin.PluginLog.Lines.Count;
            for (int i = 0; i < 174; i++) game.have_data[i].no = (byte)(i + 1);
            SetParty(game, 1, (byte)setup.Role);
            runtime.Tick();
            runtime.Tick();
            Check(runtime.FaultReason is null && before.Same(Gsd2EquipmentSnapshot.Capture(fighter)) &&
                game.party_data.party_item.All(x => x.item_no == 0 && x.use_cnt == 0) &&
                game.have_data.All(x => x.kind == 0), "Partial write with only two free entries");
            Check(Gsd2Plugin.PluginLog.Lines.Skip(logs).Count(line => line.Contains("pending role=" + setup.Role)) == 1,
                "Deferral was missing or repeated");
            runtime.BeginSave();
            runtime.BindSnapshot("armor-full");
            runtime.EndSave();
            var binding = JsonNode.Parse(File.ReadAllText(BindingFile("armor-full")))!;
            Check(binding["PendingJoiningEquipment"]![setup.Donor.ToString()] != null, "Deferral was lost on save");
            game.have_data[9].no = 0;
            runtime.Tick();
            runtime.Tick();
            Check(runtime.FaultReason is null && game.party_data.party_item.Count(x => x.item_no != 0) == 3 &&
                game.party_data.party_item.Take(3).All(x => PreviewFindsArmor(game, x)) &&
                game.have_data.Count(x => x.kind == 1) == 3, "Retry did not resolve all three lookups once");
        }
        );

        yield return ("S2 waiting for lookup space respects equipment the player changed in the meantime", () =>
        {
            var setup = UnwearableJoin("Shuffle");
            var game = setup.Game;
            var fighter = game.chara_data.c_varia_dat[setup.Role];
            for (int i = 0; i < 176; ++i) game.have_data[i].no = (byte)(i + 1);
            SetParty(game, 1, (byte)setup.Role);
            setup.Runtime.Tick();
            fighter.bogu_eqp[0] = 17;
            setup.Runtime.Tick();
            foreach (var row in game.have_data) row.no = 0;
            setup.Runtime.Tick();
            Check(setup.Runtime.FaultReason is null && fighter.bogu_eqp[0] == 17 &&
                game.party_data.party_item.All(x => x.item_no == 0) && game.have_data.All(x => x.no == 0),
                "Pending registration overwrote a player change");
        }
        );

        yield return ("S2 existing armor definitions work even when there are no free lookup entries", () =>
        {
            var setup = UnwearableJoin("FixedChosen");
            var game = setup.Game;
            foreach (byte id in new byte[] { 10, 11, 12 }) G2_SYS.G2_have_data_put(1, id, game.ovit_data.bogu_data[id]);
            for (int i = 3; i < 176; i++) game.have_data[i].no = (byte)i;
            SetParty(game, 1, (byte)setup.Role);
            setup.Runtime.Tick();
            Check(setup.Runtime.FaultReason is null && game.party_data.party_item.Take(3).All(x => PreviewFindsArmor(game, x)),
                "Existing armor lookups incorrectly required more room");
        }
        );

        yield return ("S2 incomplete lookup data defers only transfers, never native gear with no bag writes", () =>
        {
            var game = Fixture(1);
            OldSrcBase.game_work = game;
            var table = game.have_data;
            var ids = new byte[] { 10 };
            game.have_data = null!;
            Check(Gsd2ArmorRegistration.Plan(game, ids) is null, "Missing table admitted");
            Gsd2ArmorRegistration.Plan(game, Array.Empty<byte>())!.Register(game);
            game.have_data = new Il2CppReferenceArray<HAVE_DATA>(175);
            Check(Gsd2ArmorRegistration.Plan(game, ids) is null, "Short table admitted");
            game.have_data = table;
            table[175] = null!;
            Check(Gsd2ArmorRegistration.Plan(game, ids) is null, "Missing row admitted");
            table[175] = new HAVE_DATA { no = 10, kind = 1 };
            Check(Gsd2ArmorRegistration.Plan(game, ids) is null, "Empty definition admitted");
            table[175] = new HAVE_DATA();
            Check(Gsd2ArmorRegistration.Plan(game, new byte[] { 0 }) is null, "Zero item admitted");
            game.ovit_data.bogu_data[10] = null!;
            Check(Gsd2ArmorRegistration.Plan(game, ids) is null, "Missing catalog item admitted");
        }
        );

        yield return ("S2 partial native registration rolls back every touched lookup and leaves the transfer uncommitted", () =>
        {
            var setup = UnwearableJoin("Shuffle");
            var game = setup.Game;
            var fighter = game.chara_data.c_varia_dat[setup.Role];
            var before = Gsd2EquipmentSnapshot.Capture(fighter);
            var sentinel = new UNI_DATA();
            game.have_data[1].kind = 3;
            game.have_data[1].union_data = sentinel;
            int logs = Gsd2Plugin.PluginLog.Lines.Count, attempted = 0;
            G2_SYS.BeforeDefinition = row =>
            {
                if (++attempted == 2) throw new InvalidOperationException("Injected mid-registration failure");
            };
            try
            {
                SetParty(game, 1, (byte)setup.Role);
                setup.Runtime.Tick();
            }
            finally { G2_SYS.BeforeDefinition = null; }
            Check(attempted == 2 && setup.Runtime.FaultReason is not null && before.Same(Gsd2EquipmentSnapshot.Capture(fighter)),
                "Partial registration silently committed or changed gear");
            Check(game.have_data.All(x => x.no == 0) && game.have_data[0].union_data == null && game.have_data[1].kind == 3 &&
                game.have_data[1].union_data == sentinel && game.party_data.party_item.All(x => x.item_no == 0 && x.use_cnt == 0),
                "Partial registration left lookup or inventory changes");
            Check(!Gsd2Plugin.PluginLog.Lines.Skip(logs).Any(line => line.StartsWith("JOIN EQUIPMENT S2 role=" + setup.Role + ";")),
                "Failed registration was logged as a successful join");
        }
        );

        yield return ("S2 changed game, definition or target prevents a stale armor registration", () =>
        {
            var game = Fixture(1);
            OldSrcBase.game_work = game;
            var ids = new byte[] { 10 };
            var plan = Gsd2ArmorRegistration.Plan(game, ids)!;
            OldSrcBase.game_work = Fixture(1);
            Reject<InvalidOperationException>(() => plan.Register(game));
            Check(OldSrcBase.game_work.have_data.All(x => x.no == 0), "Registered in a different game");
            OldSrcBase.game_work = game;
            var original = game.ovit_data.bogu_data[10];
            game.ovit_data.bogu_data[10] = new BOGU_DATA();
            Reject<InvalidOperationException>(() => plan.Register(game));
            game.ovit_data.bogu_data[10] = original;
            game.have_data[0].no = 31;
            Reject<InvalidOperationException>(() => plan.Register(game));
            Check(game.have_data[0].no == 31 && game.have_data.Skip(1).All(x => x.no == 0), "Wrong item registered");
            var later = Gsd2ArmorRegistration.Plan(game, ids)!;
            game.have_data[0].no = 0;
            Reject<InvalidOperationException>(() => later.Register(game));
            Check(game.have_data.All(x => x.no == 0), "Native call claimed an earlier free slot");
            game.have_data[5] = new HAVE_DATA { kind = 1, no = 10, union_data = original };
            Reject<InvalidOperationException>(() => plan.Register(game));
            Check(game.have_data.Count(x => x.no == 10) == 1, "Existing definition duplicated after the lookup changed");
        }
        );
    }
}
