extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Town = GSD2.monsyo;
using Castle = GSD2.EventOverlayClass.hmonsyo;

namespace SuikodenRandomizer.Unified;

internal static partial class S2RuneMaster
{
    [ThreadStatic] private static Selection? _pending;

    // The native confirmation dialog and payment are separated by several
    // frames. Bind that request to this shop, campaign, price and actual item.
    private sealed record Selection(IntPtr Shop, IntPtr Party, StoryRuneSelection? Slot,
        byte Before, byte After, bool Remove, short Price, int Source)
    {
        internal static Selection? Capture(GSD2.DOUGUCON shop, View view, bool remove)
        {
            if (shop.by != RightHand || shop.pst is not { } members ||
                (uint)shop.pano >= (uint)members.Count || members[shop.pano]?.cno != Hero ||
                shop.ddat is not { kin: >= 0 } cost || GSD2.OldSrcBase.game_work?.party_data is not { } party)
                return null;
            byte old = view.Slot.Equipped;
            if (remove) return old == 0 ? null : new(shop.Pointer, party.Pointer, view.Slot, old, 0, true, cost.kin, -1);
            if (party.party_item is not { Count: >= 30 } items || (uint)shop.dno >= 30 ||
                items[shop.dno] is not { use_cnt: 0x20, item_no: > 0 } orb || !view.Allows(orb.item_no, 8))
                return null;
            return new(shop.Pointer, party.Pointer, view.Slot, old, orb.item_no, false, cost.kin, shop.dno);
        }
    }

    // Town and HQ share this exact commit edge. Each native method decrements
    // wtim at mstep 1, calls G2_item_move once or twice, then charges ddat.kin.
    // The return codes of the native moves aren't checked by the shop.
    [HarmonyPatch]
    internal static class Payment
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            foreach (var type in new[] { typeof(Town), typeof(Castle) })
            {
                yield return Method(type, nameof(Town.SMMaidoCom));
                yield return Method(type, nameof(Town.SMMaidoFuinCom));
            }
        }

        [HarmonyPrefix]
        internal static bool Prefix(GSD2.DOUGUCON __0, MethodBase __originalMethod, out Receipt? __state)
        {
            __state = null;
            if (__0 is not { mstep: 1, wtim: 1 }) return true;
            var selected = _pending;
            _pending = null;
            if (selected is null)
            {
                // Ordinary transactions elsewhere are native. A protected
                // hero hand must never go through a stale native checkout.
                if (__0.by != RightHand || (_current is null && StoryRuneSlots.Field(2) is null)) return true;
                if (__0.pst is { } members && (uint)__0.pano < (uint)members.Count &&
                    members[__0.pano] is { } actor && actor.cno != Hero) return true;
                if (_current is null && !OrbInventory.HasStoryRune(2)) return true;
            }

            try
            {
                bool remove = __originalMethod.Name == nameof(Town.SMMaidoFuinCom);
                if (selected != null && Prepare() is { } view && GSD2.OldSrcBase.game_work?.party_data is { } bag &&
                    selected == Selection.Capture(__0, view, remove) && bag.gold >= selected.Price)
                {
                    var receipt = new Receipt(view, bag, selected.Price);
                    if (receipt.Ready(remove, __0.dno))
                    {
                        __state = receipt;
                        view.Open();
                        return true;
                    }
                }
            }
            catch (Exception error)
            {
                __state?.View.Close();
                __state = null;
                UnifiedPlugin.HostLog.LogWarning("Rune Master exchange unavailable. " + error.Message);
            }
            // A stale selection must not charge potch or grant an orb. Let
            // the shop perform its usual cleanup on the next update.
            __0.mstep = 2;
            __0.wtim = 1;
            GSD2.OldSrcBase.SD_call(0x500, null);
            return false;
        }

        [HarmonyFinalizer]
        internal static void Finalizer(Receipt? __state, Exception? __exception)
        {
            if (__state is null) return;
            try
            {
                bool completed = ReferenceEquals(_current, __state.View) && __exception is null;
                __state.View.Close();
                if (completed && __state.Commit()) return;
            }
            catch (Exception error)
            {
                UnifiedPlugin.HostLog.LogWarning("Rune Master exchange failed. " + error.Message);
            }
            __state.RollBack();
            UnifiedPlugin.HostLog.LogWarning("Cancelled an incomplete right-hand Rune Master exchange.");
        }
    }

    internal sealed class Receipt
    {
        private const int Capacity = 30;
        private const byte Orb = 0x20;
        private readonly GSD2.PARTY_DATA _party;
        private readonly uint _beforeGold, _afterGold;
        private readonly byte _before;
        private byte _after;
        private readonly (byte Id, byte Kind)[] _items = new (byte, byte)[Capacity];
        internal readonly View View;

        internal Receipt(View view, GSD2.PARTY_DATA party, short price)
        {
            View = view;
            _before = view.Slot.Equipped;
            _party = party;
            _beforeGold = party.gold;
            _afterGold = _beforeGold - (uint)price;
            var bag = party.party_item;
            if (bag.Count < Capacity) throw new InvalidOperationException("Incomplete party inventory.");
            for (int i = 0; i < Capacity; i++)
            {
                var item = bag[i];
                _items[i] = (item.item_no, item.use_cnt);
            }
        }

        internal bool Ready(bool remove, int source)
        {
            if (remove) return _before != 0 && Array.Exists(_items, item => item.Id == 0);
            if ((uint)source >= Capacity || _items[source] is not { Id: > 0, Kind: Orb } chosen ||
                !View.Allows(chosen.Id, 8)) return false;
            _after = chosen.Id;
            return true;
        }

        internal bool Commit()
        {
            var body = View.Body;
            if (body[RightHand] != _after || _party.gold != _afterGold ||
                !ReferenceEquals(StoryRuneSlots.Field(2), View.Slot) || !OrbInventory.HasStoryRune(2) ||
                GSD2.OldSrcBase.game_work?.party_data?.Pointer != _party.Pointer) return false;

            // The native bag can compact on a move. Compare multisets including
            // the slotted orb and all non-orbs, ignoring unused slot bytes.
            static int Key(byte id, byte kind) => id == 0 ? 0 : (kind << 8) | id;
            int[] before = new int[Capacity + 1], after = new int[Capacity + 1];
            var inventory = _party.party_item;
            for (int i = 0; i < Capacity; i++)
            {
                before[i] = Key(_items[i].Id, _items[i].Kind);
                var item = inventory[i];
                after[i] = Key(item.item_no, item.use_cnt);
            }
            before[Capacity] = Key(_before, Orb);
            after[Capacity] = Key(_after, Orb);
            Array.Sort(before);
            Array.Sort(after);
            return before.AsSpan().SequenceEqual(after) && View.Slot.TryChange(_before, _after);
        }

        internal void RollBack()
        {
            var bag = _party.party_item;
            for (int i = 0; i < Capacity; i++)
            {
                var item = bag[i];
                item.item_no = _items[i].Id;
                item.use_cnt = _items[i].Kind;
            }
            _party.gold = _beforeGold;
        }
    }
}
