extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranWipeEvents
{
    private readonly record struct Room(byte Area, byte Village, byte Map)
    {
        internal static Room Of(GSD1.PARTY_DATA party) => new(party.area_no, party.vil_no, party.map_no);
    }

    // An event may set, clear, and set the same bit. Preserve its first value while
    // retaining changes to other bits in the same byte, including changes made in combat.
    private sealed class FlagChanges
    {
        private readonly Dictionary<(bool Story, int Index), (byte Mask, byte Before)> _changes = new();

        internal void Add(bool story, int index, byte before, byte after)
        {
            byte changed = (byte)(before ^ after);
            if (changed == 0) return;
            var key = (story, index);
            _changes.TryGetValue(key, out var old);
            _changes[key] = ((byte)(old.Mask | changed), (byte)(old.Before | (before & changed & ~old.Mask)));
        }

        internal void Restore(GSD1.GAME_WORK game)
        {
            foreach (var (key, change) in _changes)
            {
                var bank = key.Story ? game.storyFlagS : game.tmpEventFlagS;
                if (bank is not null && key.Index < bank.Count)
                    bank[key.Index] = (byte)((bank[key.Index] & ~change.Mask) | change.Before);
            }
        }
    }

    private sealed record Scene(ToranCampaign Run, Room Room, int Number, GSD1.EVENT_WK Entry, IntPtr Driver)
    {
        internal FlagChanges Flags { get; } = new();
        internal byte Formation;
    }

    private sealed record Fight(ToranCampaign Run, GSD1.GAME_WORK Game, GSD1.BATTLE_DATA Data, Scene? Event)
    {
        internal FlagChanges Callback { get; } = new();
        internal bool Owns(ToranCampaign run, GSD1.GAME_WORK game) =>
            Run == run && Game.Pointer == game.Pointer && Data.Pointer == game.battle_data?.Pointer;
    }

    private static Scene? _event, _guard;
    private static Fight? _fight;

    private static ToranCampaign? Active => ToranCampaign.Current is { } run && run.Runtime.IsActive
        && ToranOpenParty.Enabled(run) && run.Options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke ? run : null;

    internal static void Begin(GSD1.Event_c driver)
    {
        if (driver.eventComTMPindex != 0)
        {
            // A map can resume the current event at the command after EVENTBATTLE
            // (vb8:1:3 writes its victory flags there). End only that pending continuation.
            if (_guard is { } recovered && recovered.Run == Active && driver.eventNo == recovered.Number &&
                GSD1.OldSrcBase.game_work?.party_data is { } here && Room.Of(here) == recovered.Room &&
                driver.eventComTMP is { } remaining && remaining.SequenceEqual(recovered.Entry.eventCom))
            {
                driver.eventComTMP = new Il2CppStructArray<byte>(new byte[] { 0xfd });
                driver.eventComTMPindex = 0;
            }
            return;
        }
        _event = null;
        if (Active is not { } run || GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party
            || driver.eventWK is not { } entry || driver.eventComTMP is not { } code) return;
        var room = Room.Of(party);
        if (room is { Area: 1 or 9, Village: 48, Map: 1 }) return; // ToranDiscoveryBoss owns its chamber.
        // Only an actual dispatch below can bind this candidate to a battle.
        if (code.Contains((byte)GSD1.EVENT_COMMAND.EVENTBATTLE))
            _event = new(run, room, driver.eventNo, entry, driver.Pointer);
    }

    internal readonly record struct Write(int Index, byte Before, bool Story, byte Formation, IntPtr PreviousBattle);

    internal static Write? BeforeDispatch(GSD1.Event_c driver, GSD1.EVENT_COMMAND command)
    {
        if (command is not (GSD1.EVENT_COMMAND.EVENTFSET or GSD1.EVENT_COMMAND.EVENTFRSET or
            GSD1.EVENT_COMMAND.STORYFSET or GSD1.EVENT_COMMAND.EVENTBATTLE) || _event is not { } scene ||
            scene.Run != Active || scene.Driver != driver.Pointer || scene.Number != driver.eventNo ||
            driver.eventWK?.Pointer != scene.Entry.Pointer || GSD1.OldSrcBase.game_work is not { } game ||
            game.party_data is null || Room.Of(game.party_data) != scene.Room || driver.eventComTMP is not { } code)
            return null;
        int pos = driver.eventComTMPindex;
        if (pos <= 0 || pos >= code.Count || code[pos - 1] != (byte)command) return null;
        if (command == GSD1.EVENT_COMMAND.EVENTBATTLE)
            return code[pos] < 0xfe ? new(-1, 0, false, code[pos], game.battle_data?.Pointer ?? IntPtr.Zero) : null;
        bool story = command == GSD1.EVENT_COMMAND.STORYFSET;
        var bank = story ? game.storyFlagS : game.tmpEventFlagS;
        int index = code[pos];
        return bank is not null && pos + 1 < code.Count && index < bank.Count ? new(index, bank[index], story, 0, IntPtr.Zero) : null;
    }

    internal static void AfterDispatch(Write? write, bool ran)
    {
        if (!ran || write is not { } value || _event is not { } scene || GSD1.OldSrcBase.game_work is not { } game) return;
        if (value.Index >= 0)
        {
            var bank = value.Story ? game.storyFlagS : game.tmpEventFlagS;
            if (bank is not null && value.Index < bank.Count)
                scene.Flags.Add(value.Story, value.Index, value.Before, bank[value.Index]);
        }
        else if (game.battle_data is { } data && data.Pointer != value.PreviousBattle)
        {
            scene.Formation = value.Formation;
            _fight = new(scene.Run, game, data, scene);
        }
    }

    internal sealed record CallbackFlags(byte[] Temporary, byte[] Story);

    internal static CallbackFlags? BeforeCleanup()
    {
        if (Active is not { } run || GSD1.BattleBase.battle_work?.flg_table is not { Count: > 2 } flags ||
            !flags[2] || GSD1.OldSrcBase.game_work is not { battle_data: { } data } game) return null;
        if (_fight?.Owns(run, game) != true) _fight = new(run, game, data, null);
        return new(game.tmpEventFlagS?.ToArray() ?? Array.Empty<byte>(), game.storyFlagS?.ToArray() ?? Array.Empty<byte>());
    }

    internal static void AfterCleanup(CallbackFlags? original, int result)
    {
        _event = null;
        if (result != -1 || original is null || _fight is not { } fight || Active != fight.Run)
        {
            _fight = null;
            return;
        }
        // Some formations run a village-specific delegate during battle_end_free, before
        // native game-over dispatch. Only its actual writes to these two banks are reversible.
        RecordBank(false, original.Temporary, fight.Game.tmpEventFlagS);
        RecordBank(true, original.Story, fight.Game.storyFlagS);
        void RecordBank(bool story, byte[] before, Il2CppStructArray<byte>? after)
        {
            if (after is null) return;
            for (int i = 0; i < Math.Min(before.Length, after.Count); i++)
                fight.Callback.Add(story, i, before[i], after[i]);
        }
    }

    internal static void Recover(ToranCampaign run)
    {
        var fight = _fight;
        _fight = null;
        if (fight is null || Active != run || GSD1.OldSrcBase.game_work is not { } game || !fight.Owns(run, game)) return;
        fight.Callback.Restore(game);
        if (fight.Event is { } scene && game.party_data is { } party && Room.Of(party) == scene.Room)
        {
            scene.Flags.Restore(game);
            _guard = scene;
        }
    }

    internal static void CheckForm(GSD1.Event_c driver, int mode, ref byte eligible)
    {
        if (mode != 0 || _guard is not { } scene) return;
        if (Active != scene.Run || GSD1.OldSrcBase.game_work?.party_data is not { field_village_flag: 0 } party || Room.Of(party) != scene.Room)
        {
            _guard = null;
            return;
        }
        if (driver.eventWK is not { } entry || entry.eventCom is not { } code) return;
        bool original = code.SequenceEqual(scene.Entry.eventCom);
        // Two different actors can start the same guard fight from the exact same
        // trigger zone (e.g. va3 map 1). The ordinary battle instruction ends those guard scripts.
        if (!original)
        {
            if (eligible == 0 || entry.eventForm is null || !entry.eventForm.SequenceEqual(scene.Entry.eventForm)) return;
            int end = code.Count;
            while (end > 0 && code[end - 1] == 0xfd) end--;
            if (end < 2 || end == code.Count || code[end - 2] != (byte)GSD1.EVENT_COMMAND.EVENTBATTLE ||
                code[end - 1] != scene.Formation) return;
        }
        if (original && eligible == 0) _guard = null; // The player can walk back into the trigger to retry.
        else eligible = 0;
    }

    internal static void LeaveRoom(int result)
    {
        if (result != 0) _guard = null;
    }
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryWipeEventBegin
{
    [HarmonyPrefix] internal static void Prefix(GSD1.Event_c __instance) => ToranWipeEvents.Begin(__instance);
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventCommandFunction))]
internal static class ToranDiscoveryWipeEventDispatch
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, GSD1.EVENT_COMMAND __0, out ToranWipeEvents.Write? __state) =>
        __state = ToranWipeEvents.BeforeDispatch(__instance, __0);
    [HarmonyPostfix]
    internal static void Postfix(ToranWipeEvents.Write? __state, bool __runOriginal) =>
        ToranWipeEvents.AfterDispatch(__state, __runOriginal);
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class ToranDiscoveryWipeEventCleanup
{
    [HarmonyPrefix] internal static void Prefix(out ToranWipeEvents.CallbackFlags? __state) => __state = ToranWipeEvents.BeforeCleanup();
    [HarmonyPostfix]
    internal static void Postfix(ToranWipeEvents.CallbackFlags? __state, int __result) =>
        ToranWipeEvents.AfterCleanup(__state, __result);
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventForm))]
internal static class ToranDiscoveryWipeEventForm
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, int __1, ref byte __result) =>
        ToranWipeEvents.CheckForm(__instance, __1, ref __result);
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetEventMap))]
internal static class ToranDiscoveryWipeEventLeave
{
    [HarmonyPostfix] internal static void Postfix(int __result) => ToranWipeEvents.LeaveRoom(__result);
}
