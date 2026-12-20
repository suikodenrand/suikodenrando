extern alias GSD1;

using System;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using Shop = GSD1.h_monsyo_c;
using Work = GSD1.h_monsyo_c.MONSYO_WORK;

namespace SuikodenRandomizer.Unified;

// The Rune Master displays the ordinary socket. The original Soul Eater
// record stays locked and is restored before returning to the game loop.
internal static class S1RuneMaster
{
    internal static Type[] Patches { get; } = { typeof(Preview), typeof(Attach), typeof(RemovalChoice), typeof(Remove) };

    private const uint Confirm = 0x20;
    internal sealed record Offer(StoryRuneSelection? Slot, byte OldRune, IntPtr ShopPointer, IntPtr HeroPointer,
        int Row, IntPtr Holder = default, OrbChoice? Orb = null)
    {
        internal bool Matches(Work work, int row, GSD1.PLAYER_BASE? hero, StoryRuneSelection? slot) =>
            Slot != null && ReferenceEquals(Slot, slot) && OldRune == Slot.Equipped &&
            ShopPointer == work.Pointer && HeroPointer == hero?.Pointer && Row == row;
    }
    private static Offer? _confirmed, _removal;

    // The native shop commits one update after confirmation. Forgetting a
    // pending choice on reset would send that commit to a different actor.
    internal static void Reset()
    {
        if (_confirmed != null) _confirmed = _confirmed with { Slot = null };
        if (_removal != null) _removal = _removal with { Slot = null };
    }

    private static GSD1.PLAYER_BASE? Player(Work work, int row) =>
        work.player_data is { } roster && (uint)row < roster.Count && row < work.player_kazu &&
        roster[row] is { player_base: { } actor } player && player.chara_id == actor.chara_no ? actor : null;

    private static GSD1.PLAYER_BASE? Hero(Work work, int row) =>
        Player(work, row) is
        {
            chara_no: CombatCatalog.TirId,
            monsyo_data.monsyo_id: ViktorCheckpointData.SoulEaterRune
        } hero ? hero : null;

    // init_monsyo captures player_data in narabi order. A shop left open
    // across a roster rebuild must never consume an item from a stale row.
    private static bool Current(int row, GSD1.PLAYER_BASE actor)
    {
        if (GSD1.OldSrcBase.game_work is not
            {
                party_data: { narabi: { } order } party,
                player_data: { } residents
            } || (uint)row >= order.Count || row >= party.player_kazu) return false;
        int index = order[row];
        return (uint)index < residents.Count && actor.Pointer != IntPtr.Zero &&
            residents[index]?.player_base?.Pointer == actor.Pointer;
    }

    // The shop uses table indexes, not rune IDs or pocket item IDs.
    private static Shop.MONSYO_FUUIN? Entry(int index) =>
        Shop.monsyo_fuuin_table is { } table && index is > 0 and <= 30 && index < table.Count &&
        table[index] is { } entry && StoryRuneSelection.Supports(1, entry.monsyo_id) &&
        entry.item_id > 0 && entry.item_id == Shop.GetMonsyoItemId(entry.monsyo_id) ? entry : null;

    [HarmonyPatch(typeof(Shop), nameof(Shop.make_monsyo_window))]
    internal static class Preview
    {
        [HarmonyPrefix]
        internal static void Prefix(int __0, out (GSD1.PLAYER_BASE? Hero, GSD1.PLAYER_MONSYO? Story) __state)
        {
            __state = default;
            if (Shop.monsyo_work is not { } work || Hero(work, __0) is not { } hero ||
                StoryRuneSlots.Field(1) is not { } slot || !Current(__0, hero) || !OrbInventory.HasStoryRune(1)) return;
            // The nested preview during a commit already sees an ordinary
            // record, so Hero() declines it. Never re-inject an old rune.
            __state = (hero, hero.monsyo_data);
            hero.monsyo_data = new GSD1.PLAYER_MONSYO { monsyo_id = slot.Equipped };
        }

        [HarmonyFinalizer]
        internal static void Restore((GSD1.PLAYER_BASE? Hero, GSD1.PLAYER_MONSYO? Story) __state)
        {
            if (__state.Hero is { } hero && __state.Story is { } story) hero.monsyo_data = story;
        }
    }

    [HarmonyPatch(typeof(Shop), nameof(Shop.monsyo_tsukeru03))]
    internal static class Attach
    {
        private const int ChooseTarget = 1, Commit = 10;

        [HarmonyPrefix]
        internal static bool Prefix(ref int __result, out S1RuneMasterChange? __state)
        {
            __state = null;
            if (Shop.monsyo_work is not { step: ChooseTarget or Commit } work) return true;
            var pending = _confirmed;
            _confirmed = null;
            bool commit = work.step == Commit;
            if (!commit && (GSD1.OldSrcBase.sys_work.PadTrig & Confirm) == 0) return true;
            var hero = Hero(work, work.index);
            var slot = StoryRuneSlots.Field(1);
            if (commit && (pending != null || hero != null) && pending?.Matches(work, work.index, hero, slot) != true)
                return Reject(work, ref __result);
            if (hero == null || slot == null) return true;

            var owner = Player(work, work.selected_player);
            if (owner == null || !Current(work.index, hero) || !Current(work.selected_player, owner) ||
                Entry(work.fuuin_no) is not { } entry ||
                !OrbInventory.TryResolve(1, new OrbChoice(owner.chara_no, work.selected_item,
                    entry.item_id, entry.monsyo_id, ""), out var orb))
                return Reject(work, ref __result);

            // Native confirmation rejects character 8 unconditionally at
            // RVA 0x1242eca. Admit only the extra socket after applying
            // the table, ownership and loose-item checks.
            if (!commit)
            {
                _confirmed = new Offer(slot, slot.Equipped, work.Pointer, hero.Pointer, work.index, owner.Pointer, orb);
                work.step = Commit;
                __result = -1;
                return false;
            }

            // Native step 10 consumes selected_item from selected_player,
            // appending the old orb there when replacing an existing rune.
            if (pending == null || pending.Holder != owner.Pointer || pending.Orb != orb ||
                (__state = S1RuneMasterChange.Begin(slot, hero, owner, orb)) == null)
                return Reject(work, ref __result);
            return true;
        }

        [HarmonyFinalizer]
        internal static void Finish(S1RuneMasterChange? __state, Exception? __exception) =>
            __state?.Finish(__exception == null && Shop.monsyo_work?.step == Commit + 1);
    }

    [HarmonyPatch(typeof(Shop), nameof(Shop.monsyo_hazusu01))]
    internal static class RemovalChoice
    {
        [HarmonyPrefix]
        internal static void Prefix(out Offer? __state)
        {
            __state = null;
            _removal = null;
            if (Shop.monsyo_work is { step: 1 } work && (GSD1.OldSrcBase.sys_work.PadTrig & Confirm) != 0 &&
                Hero(work, work.index) is { } hero && StoryRuneSlots.Field(1) is { } slot &&
                slot.Equipped != 0 && Current(work.index, hero))
                __state = new Offer(slot, slot.Equipped, work.Pointer, hero.Pointer, work.index);
        }

        // Only the successful confirm branch transitions from step 1 to 0
        // (RVA 0x1240017). Full pockets and empty slots stay on step 1.
        [HarmonyPostfix]
        internal static void Capture(Offer? __state)
        {
            if (__state != null && Shop.monsyo_work is { step: 0 } work)
                _removal = __state;
        }
    }

    [HarmonyPatch(typeof(Shop), nameof(Shop.monsyo_hazusu02))]
    internal static class Remove
    {
        [HarmonyPrefix]
        internal static bool Prefix(ref int __result, out S1RuneMasterChange? __state)
        {
            __state = null;
            if (Shop.monsyo_work is not { step: 0 } work) return true;
            var pending = _removal;
            _removal = null;
            var hero = Hero(work, work.selected_player);
            if (hero == null && pending == null) return true;
            // hazusu01 already checked space. Repeat the check before
            // hazusu02 clears the rune and appends the orb to Tir's pocket.
            if (hero == null || StoryRuneSlots.Field(1) is not { } slot ||
                pending?.Matches(work, work.selected_player, hero, slot) != true ||
                !Current(work.selected_player, hero) || !OrbInventory.HasStoryRune(1) ||
                Entry(work.selected_item)?.monsyo_id != slot.Equipped ||
                (__state = S1RuneMasterChange.Begin(slot, hero, hero, null)) == null)
                return Reject(work, ref __result);
            return true;
        }

        [HarmonyFinalizer]
        internal static void Finish(S1RuneMasterChange? __state, Exception? __exception) =>
            __state?.Finish(__exception == null && Shop.monsyo_work?.step == 1);
    }

    // Step 1 awaits a new target on attach and a dismissal on removal.
    private static bool Reject(Work work, ref int result)
    {
        work.step = 1;
        result = -1;
        GSD1.P_sound_c.Qsd_call(0x505, false);
        return false;
    }
}
