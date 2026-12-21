extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using Shop = GSD1.h_omise_c;
using ShopWork = GSD1.h_omise_c.OMISE_WORK;
using Window = GSD1.Q_window_c;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch(typeof(Shop), nameof(Shop.omise_kau04))]
internal static class S1ShopEquipmentPicker
{
    private const int Purchase = 1, ReturnToStock = 2, Wait = -1, Capacity = 9;
    private const ushort EquipmentCategoryMask = 0xE0;
    private const uint Confirm = 0x20, Cancel = 0x40, Up = 0x1000, Down = 0x4000;
    private static Picker? _picker;

    internal static void Reset() => _picker = null;

    private sealed record Offer(ShopWork Work, GSD1.OMISE_DATA Stock, GSD1.PARTY_DATA Party,
        int StockIndex, int PlayerIndex, ushort ItemId, GSD1.BOUGU_DATA Item, GSD1.PLAYER_DATA Player,
        GSD1.PLAYER_BASE Bag, GSD1.WIN Window, int Price)
    {
        internal static Offer? Read(ShopWork work)
        {
            int stockIndex = work.selected_item;
            int playerIndex = work.selected_player;
            if (work.omise_data is not { syohin: { } stock } data || (uint)stockIndex >= stock.Count
                || work.player_data is not { } players || (uint)playerIndex >= players.Count || playerIndex >= work.player_kazu
                || players[playerIndex] is not { player_base: { } bag } player
                || GSD1.OldSrcBase.game_work?.party_data is not { } party
                || work.window is not { } windows || (uint)Shop.ITEM_WIN >= windows.Count
                || windows[Shop.ITEM_WIN] is not { } window) return null;

            ushort id = stock[stockIndex];
            if (id == 0 || GSD1.G_item_c_data.item_data_table is not { } catalog || id >= catalog.Count
                || catalog[id]?.TryCast<GSD1.BOUGU_DATA>() is not { } armor || (armor.type & 0xc) != 0) return null;
            return new(work, data, party, stockIndex, playerIndex, id, armor, player, bag, window, armor.nedan);
        }

        internal bool Same(Offer other) => Work.Pointer == other.Work.Pointer && Stock.Pointer == other.Stock.Pointer
            && Party.Pointer == other.Party.Pointer && Player.Pointer == other.Player.Pointer && Bag.Pointer == other.Bag.Pointer
            && Item.Pointer == other.Item.Pointer && Window.Pointer == other.Window.Pointer
            && StockIndex == other.StockIndex && PlayerIndex == other.PlayerIndex && ItemId == other.ItemId && Price == other.Price;
    }

    private readonly record struct Choice(byte Slot, GSD1.PLAYER_ITEM? Item)
    {
        private readonly ushort _itemId = Item?.item_id ?? 0;
        private readonly byte _flags = Item?.soubi ?? 0;
        private readonly byte _data = Item?.data ?? 0;

        internal bool Same(Choice current) => Slot == current.Slot && Item?.Pointer == current.Item?.Pointer
            && _itemId == current._itemId && _flags == current._flags && _data == current._data;

        internal string Label => Slot switch
        {
            1 => "Equip: Head",
            2 => "Equip: Body",
            3 => "Equip: Shield",
            4 => "Equip: Accessory 1",
            5 => "Equip: Accessory 2",
            _ => "Put in inventory"
        };
    }

    private sealed class Picker(Offer offer, List<Choice> choices, string? inventoryOnlyReason)
    {
        internal int Index;
        internal bool Released;
        internal readonly Offer Offer = offer;
        internal readonly List<Choice> Choices = choices;

        internal void Draw(string? message = null)
        {
            Window.QClearWindow(Offer.Window);
            for (int i = 0; i < Choices.Count; i++)
                DrawRow(i, (i == Index ? "> " : "  ") + Choices[i].Label);
            message ??= inventoryOnlyReason;
            if (message is not null) DrawRow(Choices.Count + 1, message);
            else if (Choices[Index].Item is { } removed)
            {
                DrawRow(Choices.Count + 1, "Replace and keep:");
                DrawRow(Choices.Count + 2, GSD1.G1_string_id_h.G1_SID_MSG(Shop.get_player_item_name(removed)));
            }
        }

        private void DrawRow(int row, string text)
        {
            Window.QSetCursorWindow(Offer.Window, 0, row);
            // Match the native inventory draw, including its row-text cursor sync.
            Window.QAddStrWindow(Offer.Window, text, text.Length, true);
        }
    }

    private static List<Choice> ChoicesFor(Offer offer, out string? inventoryOnlyReason)
    {
        var choices = new List<Choice> { new(0, null) };
        inventoryOnlyReason = "Cannot wear this gear";
        if (!JoiningEquipmentPlan.Unrestricted && !JoiningEquipmentCatalogEntry.Compatible(offer.Item.soubi_type, offer.Item.type,
                offer.Player.soubi_type, offer.Player.sex)) return choices;

        inventoryOnlyReason = "Equipment data invalid";
        if (offer.Bag.item is not { } items || offer.Bag.item_kazu > Math.Min(items.Count, Capacity)
            || GSD1.G_cmd_c.soubi_table is not { } slots) return choices;

        var used = new GSD1.PLAYER_ITEM?[6];
        for (int i = 0; i < offer.Bag.item_kazu; i++)
        {
            if (items[i] is not { } item) return choices;
            int slot = item.soubi & 0x7f;
            if (slot is < 1 or > 5) continue;
            if (used[slot] is not null) return choices; // An inconsistent equipped slot cannot be replaced safely.
            used[slot] = item;
        }

        // Native G_cmd_c.add_soubi matches the item category to the slot row, then
        // writes that row's item_data as PLAYER_ITEM.soubi. soubi_type is a separate
        // character wearability mask. Both accessory rows share category 0xE0.
        int category = offer.Item.type & EquipmentCategoryMask;
        bool matchedSlot = false;
        for (int slot = 1; slot <= 5; slot++)
        {
            foreach (var definition in slots)
            {
                if (definition.item_data != slot || definition.item_type != category) continue;
                matchedSlot = true;
                var old = used[slot];
                if (old is null || RemovableArmor(old)) choices.Add(new((byte)slot, old));
                break;
            }
        }
        inventoryOnlyReason = choices.Count > 1 ? null : matchedSlot ? "Gear slots blocked" : "No matching gear slot";
        return choices;
    }

    private static bool RemovableArmor(GSD1.PLAYER_ITEM item) =>
        ((item.soubi & 0x80) == 0 || CharacterEquipmentLocks.Active)
        && GSD1.G_item_c_data.item_data_table is { } catalog
        && item.item_id != 0 && item.item_id < catalog.Count
        && catalog[item.item_id]?.TryCast<GSD1.BOUGU_DATA>() is not null;

    // Phase 0 is the native recipient transition. Phase 1 performs exactly one
    // grant and debit, then plays the shopkeeper's purchase line and sound.
    // Run after S1ShopPurchasePatch has entered the scoped randomized quote.
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    internal static bool Prefix(ref int __result, out Transaction? __state)
    {
        __state = null;
        if (Shop.omise_work is not { step: Purchase } work)
        {
            Reset();
            return true;
        }

        if (_picker?.Offer.Work.Pointer != work.Pointer) Reset();
        __result = Wait;
        try
        {
            var offer = Offer.Read(work);
            var pad = GSD1.OldSrcBase.sys_work;
            if (_picker is not { } picker)
            {
                if (offer is null) return true;
                var choices = ChoicesFor(offer, out string? inventoryOnlyReason);
                _picker = new Picker(offer, choices, inventoryOnlyReason);
                if (inventoryOnlyReason is not null)
                    S1ShopEquipment.TraceInventoryOnly($"{inventoryOnlyReason}. Item={offer.ItemId} "
                        + $"type=0x{offer.Item.type:X4} wearMask=0x{offer.Item.soubi_type:X2} "
                        + $"recipient={offer.Player.chara_id} mask=0x{offer.Player.soubi_type:X2} sex={offer.Player.sex} "
                        + $"unlock={CharacterEquipmentLocks.Active}.");
                _picker.Draw();
                return false;
            }

            uint pressed = pad.PadTrig;
            if (!picker.Released)
            {
                picker.Released = ((pad.PadData | pressed) & (Confirm | Cancel)) == 0;
                return false;
            }
            if ((pressed & Cancel) != 0)
            {
                GSD1.sd_calls_c.sd_call(0x504, false);
                work.step = ReturnToStock;
                Reset();
                return true; // Native cancel animation and stock-list cursor restoration.
            }
            if ((pressed & Confirm) != 0)
            {
                var choice = picker.Choices[picker.Index];
                if (offer is null || !picker.Offer.Same(offer))
                    return Reject(picker, "Offer changed");
                if (offer.Price < 0 || offer.Party.mochi_kin < offer.Price)
                    return Reject(picker, "Not enough potch");
                if (offer.Bag.item_kazu >= Capacity || offer.Bag.item is not { } items
                    || offer.Bag.item_kazu >= items.Count || items[offer.Bag.item_kazu] is not { } pocket)
                    return Reject(picker, "Inventory is full");
                if (choice.Slot != 0 && !ChoicesFor(offer, out _).Exists(choice.Same))
                    return Reject(picker, "Slot unavailable");

                __state = new Transaction(offer.Bag, offer.Party, offer.Window, offer.Player,
                    pocket, choice.Item, choice.Slot, offer.ItemId, offer.Price);
                Reset();
                return true;
            }

            uint vertical = pad.PadRTrig & (Up | Down);
            if (vertical is Up or Down)
            {
                int count = picker.Choices.Count;
                picker.Index = (picker.Index + (vertical == Down ? 1 : count - 1)) % count;
                picker.Draw();
                GSD1.sd_calls_c.sd_call(0x502, false);
            }
            return false;
        }
        catch (Exception error)
        {
            S1ShopEquipment.Report(error);
            // Keep the native commit gated even if the picker could not render.
            if ((GSD1.OldSrcBase.sys_work.PadTrig & Cancel) == 0) return false;
            work.step = ReturnToStock;
            Reset();
            return true;
        }
    }

    private static bool Reject(Picker picker, string message)
    {
        picker.Draw(message);
        GSD1.sd_calls_c.sd_call(0x505, false);
        return false;
    }

    [HarmonyFinalizer]
    internal static void Finalizer(Transaction? __state, Exception? __exception)
    {
        if (__state is null) return;
        try { __state.Finish(__exception is null); }
        catch (Exception error) { S1ShopEquipment.Report(error); }
    }

    internal sealed class Transaction(GSD1.PLAYER_BASE bag, GSD1.PARTY_DATA party, GSD1.WIN window,
        GSD1.PLAYER_DATA player, GSD1.PLAYER_ITEM pocket, GSD1.PLAYER_ITEM? removed, byte slot, ushort itemId, int price)
    {
        private readonly byte _count = bag.item_kazu;
        private readonly int _potch = party.mochi_kin;
        private readonly ushort _pocketId = pocket.item_id;
        private readonly byte _pocketData = pocket.data;
        private readonly byte _pocketSlot = pocket.soubi;
        private readonly byte _removedSlot = removed?.soubi ?? 0;

        internal void Finish(bool nativeReturned)
        {
            try
            {
                if (!nativeReturned || bag.item_kazu != _count + 1 || pocket.item_id != itemId || pocket.soubi != 0
                    || party.mochi_kin != _potch - price)
                    throw new InvalidOperationException("The native shop did not complete the quoted purchase.");
                if (slot == 0) return;
                // Both items share the recipient's pocket array. Clear only the old
                // equipment flag and mark the newly appended item as equipped.
                if (removed is not null) removed.soubi = 0;
                pocket.soubi = slot;
            }
            catch
            {
                pocket.item_id = _pocketId;
                pocket.data = _pocketData;
                pocket.soubi = _pocketSlot;
                if (removed is not null) removed.soubi = _removedSlot;
                bag.item_kazu = _count;
                party.mochi_kin = _potch;
                throw;
            }
            // Refresh the native recipient panel after adjusting the equipment flags.
            Shop.make_item_window(window, player);
        }
    }
}

[HarmonyPatch]
internal static class S1ShopEquipmentReset
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.DeclaredMethod(typeof(Shop), nameof(Shop.init_omise)) ?? throw new MissingMethodException(nameof(Shop.init_omise)),
        AccessTools.DeclaredMethod(typeof(Shop), nameof(Shop.omise_exit)) ?? throw new MissingMethodException(nameof(Shop.omise_exit))
    };

    [HarmonyPrefix]
    private static void Prefix() => S1ShopEquipmentPicker.Reset();
}
