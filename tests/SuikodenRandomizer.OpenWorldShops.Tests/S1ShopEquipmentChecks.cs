using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Unified;

internal static class S1ShopEquipmentChecks
{
    private const uint Confirm = 0x20, Cancel = 0x40, Down = 0x4000;
    private const byte OldGear = 41, Gear = 42;

    internal static void Run()
    {
        // Bandana is item 1 with type 0x80 and wearability mask 0x02 in the
        // shipped G_item_c_data constructor. The two values must stay distinct.
        var headwear = new Counter(occupied: false);
        headwear.Work.omise_data.syohin[0] = 1;
        headwear.Work.player_data[0].soubi_type = 0x02;
        var otherMember = new PLAYER_DATA();
        headwear.Work.player_data.Insert(0, otherMember);
        headwear.Work.player_kazu = 2;
        headwear.Work.selected_player = 1;
        G_item_c_data.item_data_table[1] = new BOUGU_DATA { type = 0x80, soubi_type = 0x02, nedan = 50 };
        headwear.Start();
        Require(headwear.Rows.SequenceEqual(new[] { "> Put in inventory", "  Equip: Head" }),
            "Native Bandana data offered only inventory or the wrong slot");
        headwear.Frame(repeat: Down);
        headwear.Frame(Confirm);
        Require(headwear.Bag.item[0].soubi == 1 && headwear.Potch == 450 && otherMember.player_base.item_kazu == 0,
            "Head purchase did not write the native slot for the selected recipient");

        foreach (var (type, mask, slot, label) in new[]
        {
            (Type: (ushort)0xA0, Mask: (byte)0x38, Slot: 2, Label: "  Equip: Body"),
            (Type: (ushort)0xC0, Mask: (byte)0x40, Slot: 3, Label: "  Equip: Shield")
        })
        {
            var armor = new Counter(occupied: false);
            armor.Armor.type = type;
            armor.Armor.soubi_type = mask;
            armor.Work.player_data[0].soubi_type = mask;
            armor.Start();
            Require(armor.Rows.SequenceEqual(new[] { "> Put in inventory", label }), "Native category offered the wrong slot");
            armor.Frame(repeat: Down);
            armor.Frame(Confirm);
            Require(armor.Bag.item[0].soubi == slot && armor.Potch == 300, "Native category committed the wrong worn flag");
        }

        var shop = new Counter(occupied: true);
        shop.Frame(Confirm, Confirm);
        shop.Frame(Confirm, Confirm);
        Require(shop.Purchases == 0, "A held recipient confirmation made a purchase");
        shop.Frame();
        shop.Frame(repeat: Down);
        Require(shop.Rows.Contains("Replace and keep:") && shop.Rows.Contains("Item 41"), "No replaced-gear preview");
        shop.Frame(Confirm);
        shop.Frame(Confirm, Confirm);
        Require(shop.Purchases == 1 && shop.Potch == 300 && shop.Bag.item_kazu == 2
            && shop.Old.item_id == OldGear && shop.Old.soubi == 0 && shop.Old.data == 7
            && shop.Bag.item[1].item_id == Gear && shop.Bag.item[1].soubi == 4
            && shop.Window.Refreshes == 1, "Occupied-slot purchase, repeat protection or native refresh failed");

        shop = new Counter(occupied: false);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Frame(repeat: Down);
        shop.Frame(Confirm);
        Require(shop.Bag.item[0].soubi == 5 && shop.Bag.item_kazu == 1, "Could not choose empty Accessory 2");

        shop = new Counter(occupied: true);
        shop.Start();
        shop.Frame(Confirm);
        Require(shop.Potch == 300 && shop.Old.soubi == 4 && shop.Bag.item[1].soubi == 0,
            "Bag choice changed the existing equipment");

        shop = new Counter(occupied: true);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Frame(Cancel);
        Require(shop.Purchases == 0 && shop.Potch == 500 && shop.Bag.item_kazu == 1 && shop.Old.soubi == 4
            && shop.Work.step == 3 && sd_calls_c.LastSound == 0x504, "Cancel mutated the purchase or missed native return");

        shop = new Counter(occupied: true, money: 199);
        shop.Start();
        shop.Frame(Confirm);
        Require(shop.Rows.Contains("Not enough potch") && shop.Potch == 199 && shop.Purchases == 0,
            "Insufficient potch reached native commit");

        shop = new Counter(occupied: true, full: true);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Frame(Confirm);
        Require(shop.Rows.Contains("Inventory is full") && shop.Potch == 500 && shop.Purchases == 0
            && shop.Bag.item_kazu == 9 && shop.Old.soubi == 4, "Full inventory reached native commit");

        shop = new Counter(occupied: true, locked: true);
        shop.Start();
        Require(!shop.Rows.Any(row => row.Contains("Accessory 1", StringComparison.Ordinal))
            && shop.Rows.Any(row => row.Contains("Accessory 2", StringComparison.Ordinal)), "Lock denied the wrong accessory slot");
        CharacterEquipmentLocks.Active = true;
        shop = new Counter(occupied: true, locked: true);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Frame(Confirm);
        Require(shop.Old.soubi == 0 && shop.Bag.item[1].soubi == 4, "Unlock did not release the worn accessory");
        shop = new Counter(occupied: true, locked: true);
        shop.Old.item_id = 25;
        shop.Start();
        Require(!shop.Rows.Any(row => row.Contains("Accessory 1", StringComparison.Ordinal)),
            "Unlock allowed a non-armor record to be replaced");
        CharacterEquipmentLocks.Active = false;

        JoiningEquipmentPlan.Unrestricted = true;
        try
        {
            shop = new Counter(occupied: true);
            shop.Armor.type |= 0x200;
            shop.Start();
            shop.Frame(repeat: Down);
            shop.Frame(Confirm);
            Require(shop.Purchases == 1 && shop.Old.soubi == 0 && shop.Bag.item[1].soubi == 4,
                "Unrestricted shop could not equip an otherwise incompatible accessory.");
        }
        finally { JoiningEquipmentPlan.Unrestricted = false; }

        shop = new Counter(occupied: true);
        shop.Armor.type |= 0x200; // Recipient has sex 0.
        shop.Start();
        shop.Frame();
        Require(shop.Rows.SequenceEqual(new[] { "> Put in inventory", "Cannot wear this gear" }),
            "Restricted equipment offered an incompatible slot or no explanation");
        Require(S1ShopEquipment.InventoryOnlyCalls == 1 && S1ShopEquipment.InventoryOnlyDetail?.Contains(
            "Item=42 type=0x02E0 wearMask=0x80 recipient=0 mask=0x80 sex=0 unlock=False.", StringComparison.Ordinal) == true,
            "The inventory-only diagnostic omitted native values or repeated on idle frames");
        shop.Frame(Confirm);
        Require(shop.Purchases == 1 && shop.Bag.item[1].soubi == 0, "Incompatible armor could no longer be bought for inventory");

        shop = new Counter(occupied: true, locked: true);
        shop.Bag.item[1].item_id = OldGear;
        shop.Bag.item[1].soubi = 0x85;
        shop.Bag.item_kazu = 2;
        shop.Start();
        Require(shop.Rows.SequenceEqual(new[] { "> Put in inventory", "Gear slots blocked" }),
            "Locked accessory slots were offered or their explanation was missing");

        shop = new Counter(occupied: false);
        var nativeRows = G_cmd_c.soubi_table;
        try
        {
            G_cmd_c.soubi_table = [];
            shop.Start();
            Require(shop.Rows.SequenceEqual(new[] { "> Put in inventory", "No matching gear slot" }),
                "Missing slot mapping was not explained");
        }
        finally { G_cmd_c.soubi_table = nativeRows; }

        shop = new Counter(occupied: true);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Old.soubi |= 0x80;
        shop.Frame(Confirm);
        Require(shop.Rows.Contains("Slot unavailable") && shop.Purchases == 0 && shop.Old.soubi == 0x84,
            "Confirmation accepted a slot that changed while selecting");

        shop = new Counter(occupied: true);
        shop.Start();
        shop.Work.omise_data.syohin[0] = OldGear;
        shop.Frame(Confirm);
        Require(shop.Rows.Contains("Offer changed") && shop.Purchases == 0, "Changed stock was purchased");

        shop = new Counter(occupied: true);
        shop.Start();
        shop.Frame(repeat: Down);
        shop.Frame(Confirm, nativeFault: true);
        Require(shop.Potch == 500 && shop.Bag.item_kazu == 1 && shop.Old.soubi == 4 && shop.Bag.item[1].item_id == 0,
            "Partial native purchase did not restore potch and pockets");

        shop = new Counter(occupied: false);
        shop.Work.omise_data.syohin[0] = 25;
        shop.Frame();
        Require(shop.Purchases == 1 && shop.Window.Rows.Count == 0 && shop.Bag.item[0].soubi == 0,
            "Consumable purchase used the equipment picker");

        shop = new Counter(occupied: false);
        foreach (bool openWorld in new[] { false, true })
        {
            shop = new Counter(occupied: false);
            var run = AvatarRuntime.Current = new() { CampaignSeed = "shop-equip", IsOpenWorld = openWorld };
            var source = shop.Work.omise_data;
            var sold = new OpenWorldShopPlan(run.CampaignSeed, openWorld)
                .Stock(source.syohin.ToArray(), 25, true, true)[0];
            G_item_c_data.item_data_table[sold] = shop.Armor;
            var randomized = source;
            S1Shops.Open(ref randomized);
            shop.Work.omise_data = randomized;
            int quote = new OpenWorldShopPlan(run.CampaignSeed, openWorld).PurchasePrice(sold, 200, 25);
            shop.Start();
            shop.Frame(repeat: Down);
            shop.Frame(Confirm);
            Require(shop.Bag.item[0].item_id == sold && shop.Bag.item[0].soubi == 4 && shop.Potch == 500 - quote
                && shop.Armor.nedan == 200 && source.syohin[0] == Gear, "Shuffled stock, displayed quote or catalog restore regressed");
        }
        AvatarRuntime.Current = null;
        S1Shops.Close();
        Console.WriteLine("S1 shop equipment adapter passed the shipped category table, all five slots, inventory-only diagnostics, input, locks, rollback, consumables and randomized quotes.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Counter
    {
        internal readonly h_omise_c.OMISE_WORK Work;
        private readonly PARTY_DATA _party;
        internal readonly BOUGU_DATA Armor = new() { nedan = 200, type = 0xE0, soubi_type = 0x80 };
        internal readonly PLAYER_BASE Bag;
        internal PLAYER_ITEM Old => Bag.item[0];
        internal WIN Window => Work.window[6];
        internal string[] Rows => Window.Rows.Values.ToArray();
        internal int Potch => _party.mochi_kin;
        internal int Purchases;

        internal Counter(bool occupied, int money = 500, bool locked = false, bool full = false)
        {
            Work = h_omise_c.omise_work = new()
            {
                step = 1,
                player_kazu = 1,
                player_data = [new() { soubi_type = 128 }],
                window = Enumerable.Range(0, 10).Select(_ => new WIN()).ToList(),
                omise_data = new() { syohin = new([Gear, 0]) }
            };
            _party = OldSrcBase.game_work.party_data = new() { mochi_kin = money, vil_no = 25 };
            Bag = Work.player_data[0].player_base;
            Bag.item = Enumerable.Range(0, 9).Select(_ => new PLAYER_ITEM()).ToList();
            Bag.item_kazu = (byte)(full ? 9 : occupied ? 1 : 0);
            Old.item_id = occupied ? OldGear : (ushort)0;
            Old.soubi = (byte)(occupied ? locked ? 0x84 : 4 : 0);
            Old.data = (byte)(occupied ? 7 : 0);
            G_item_c_data.item_data_table[Gear] = Armor;
            G_item_c_data.item_data_table[OldGear] = new BOUGU_DATA { nedan = 120, type = 0xE0, soubi_type = 0x80 };
            G_item_c_data.item_data_table[25] = new ITEM_BASE { nedan = 50 };
            S1ShopEquipment.InventoryOnlyCalls = 0;
            S1ShopEquipment.InventoryOnlyDetail = null;
            S1ShopEquipmentPicker.Reset();
        }

        internal void Start()
        {
            Frame(Confirm, Confirm);
            Frame();
        }

        internal void Frame(uint edge = 0, uint held = 0, uint repeat = 0, bool nativeFault = false)
        {
            OldSrcBase.sys_work = new() { PadTrig = edge, PadData = held, PadRTrig = repeat };
            S1ShopPurchasePatch.Prefix(out var prices);
            int result = 0;
            if (S1ShopEquipmentPicker.Prefix(ref result, out var transaction))
            {
                if (Work.step == 1)
                {
                    ushort id = Work.omise_data.syohin[Work.selected_item];
                    _party.mochi_kin -= G_item_c_data.item_data_table[id].nedan;
                    Bag.item[Bag.item_kazu++].item_id = id;
                    Work.step = 2;
                    Purchases++;
                }
                else if (Work.step == 2 && (edge & (Confirm | Cancel)) != 0) Work.step = 3;
            }
            S1ShopEquipmentPicker.Finalizer(transaction, nativeFault ? new InvalidOperationException("test interruption") : null);
            S1ShopPurchasePatch.Finalizer(prices);
        }
    }
}

namespace SuikodenRandomizer.Unified
{
    internal static class CharacterEquipmentLocks { internal static bool Active; }
    internal static class S1ShopEquipment
    {
        internal static int InventoryOnlyCalls;
        internal static string? InventoryOnlyDetail;

        internal static void Report(Exception error) { }
        internal static void TraceInventoryOnly(string detail)
        {
            InventoryOnlyCalls++;
            InventoryOnlyDetail = detail;
        }
    }
}
