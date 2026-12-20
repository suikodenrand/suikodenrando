extern alias GSD1;

using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class AvatarRuntime
{
    internal ToranOpenParty.PartySession? StoryRoster { get; private set; }
    private static string StoryRosterDirectory => Path.Combine(Folder, "story-rosters");
    private bool UsesStoryRoster => !ToranPrivateSlots.DiscoveryPlayer && !IsFixedRoster &&
        CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke;

    internal void ResetStoryRoster() => StoryRoster = null;

    internal void StartStoryRoster() => StoryRoster = UsesStoryRoster ? new(this, new ToranRosterRecord(), null) : null;

    internal void LoadStoryRoster(string identity)
    {
        StoryRoster = null;
        if (!UsesStoryRoster) return;
        var ledger = ToranRosterRecord.Read(StoryRosterDirectory, identity, Profile.Fingerprint)
            ?? throw new InvalidDataException("The permanent-loss record for this story save is missing.");
        StoryRoster = new(this, ledger, null);
    }

    internal void SaveStoryRoster(string identity) => StoryRoster?.Record.Write(StoryRosterDirectory, identity, Profile.Fingerprint);
}

// Only saved permanent casualties belong here. A KO, a story absence, a
// PARTYLOCK entry, and a native member flag are never evidence of a loss.
internal static class ToranFallen
{
    internal static ToranOpenParty.PartySession? CurrentStory =>
        ToranOpenParty.Current is { Discovery: null, Record.Lost.Count: > 0 } run ? run : null;

    // Check the current game's identity at the cached index every time. Party
    // swaps and reloads can replace the underlying PLAYER_BASE references.
    internal static void KeepDown(ToranOpenParty.PartySession run, int role)
    {
        var records = GSD1.OldSrcBase.game_work?.player_base;
        if (records is null) return;
        if (!run.FallenBaseIndices.TryGetValue(role, out int index) || (uint)index >= records.Count ||
            records[index]?.chara_no != role)
        {
            for (index = 0; index < records.Count && records[index]?.chara_no != role; index++) { }
            if (index == records.Count) return;
            run.FallenBaseIndices[role] = index;
        }
        var fighter = records[index];
        if (fighter.hp != 0) fighter.hp = 0;
    }

    internal static void Reconcile(ToranOpenParty.PartySession run)
    {
        const int capacity = AvatarPartyLayout.ResidentCapacity;
        var game = GSD1.OldSrcBase.game_work;
        if (game?.party_data is not { } party || party.player_kazu > capacity ||
            party.chara_code is not { Count: capacity } codes || party.narabi is not { Count: >= capacity } order ||
            game.player_data is not { Count: >= capacity } residents) return;

        var lost = run.Record.Lost;
        foreach (int role in lost) KeepDown(run, role);
        // Native PARTYLOCK and UnlockMember use b_chara. Preserve living
        // chapter locks and the independent recruitment and story event flags.
        if (run.Discovery is null && party.b_chara is { Count: >= capacity } locks)
            for (int i = 0; i < capacity; i++)
                if (lost.Contains(locks[i])) locks[i] = -1;

        int purge = 0;
        for (int slot = 0; slot < capacity; slot++)
            if (lost.Contains(codes[slot])) purge |= 1 << slot;
        if (purge == 0) return;

        // Native DelPlayer only compacts the active prefix. Also retire legacy
        // staged residents and clear the tail that DelPartyMember scans. Never
        // shift surviving resident IDs or remove unrelated preloaded assets.
        int count = 0, seen = 0;
        Span<sbyte> kept = stackalloc sbyte[capacity];
        for (int i = 0; i < party.player_kazu; i++)
        {
            int slot = order[i];
            if ((uint)slot >= capacity || (seen & (1 << slot)) != 0) return;
            seen |= 1 << slot;
            if ((purge & (1 << slot)) == 0) kept[count++] = (sbyte)slot;
        }
        for (int i = 0; i < capacity; i++) order[i] = i < count ? kept[i] : (sbyte)-1;
        party.player_kazu = (byte)count;
        // SavePartyNarabi stores resident IDs for the scripted Ted encounter.
        // The restoration callback trusts those IDs without checking chara_code.
        if (run.Discovery is null && party.narabi_log is { Count: >= capacity } saved && saved[0] != -1)
        {
            int write = 0;
            for (int i = 0; i < capacity; i++)
            {
                int slot = saved[i];
                if ((uint)slot < capacity && (purge & (1 << slot)) != 0) continue;
                saved[write++] = (sbyte)slot;
            }
            while (write < capacity) saved[write++] = -1;
        }
        for (int slot = 0; slot < capacity; slot++)
        {
            if ((purge & (1 << slot)) == 0) continue;
            codes[slot] = -1;
            residents[slot] = null;
        }
        ToranOpenParty.SyncVillage();
    }
}

// Gregminster's early va1 initializer checks Ted, Pahn, Cleo and Gremio.
// It runs on entry to the village, including a save loaded in an interior.
// va1_func00 saves a LoadPlayer slot for va1_func01 to add and remove on
// the next update. Fallen cleanup would clear that slot between callbacks.
// A negative load result tells va1_func00 to continue scanning immediately.
[HarmonyPatch(typeof(GSD1.P_player_c), nameof(GSD1.P_player_c.LoadPlayer))]
internal static class StoryFallenGregminsterPreload
{
    [HarmonyPrefix]
    internal static bool Prefix(int __0, ref int __result)
    {
        if (__0 is not (108 or 6 or 1 or 2) || ToranFallen.CurrentStory is not { } run ||
            !run.Record.Lost.Contains(__0)) return true;
        var game = GSD1.OldSrcBase.game_work;
        if (game?.party_data is not { field_village_flag: 0, area_no: 0, vil_no: 0 } ||
            game.tmpEventFlagS is not { Count: > 3 } flags || (flags[3] & 0x80) != 0) return true;

        __result = -1;
        run.Runtime.Trace($"Gregminster skipped temporary load for fallen role {__0}.");
        return false;
    }
}

// A native PADD writes the join bits, attempts a resident load, then checks HQ
// level even if there is no room. Preserve that full-party path for the fallen.
// MEMADD, actor creation, movement, dialogue and later plot flags stay native.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.AddPartyMember))]
internal static class StoryFallenJoin
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance)
    {
        if (ToranFallen.CurrentStory is not { } run) return true;
        int operand = __instance.eventComTMPindex;
        var script = __instance.eventComTMP;
        if (script is null || operand <= 0 || operand >= script.Count ||
            script[operand - 1] != (byte)GSD1.EVENT_COMMAND.PADD) return true;
        byte first = script[operand];
        int next = operand + (first == byte.MaxValue ? 2 : 1);
        if (next >= script.Count) return true;
        var local = GSD1.OldSrcBase.global_work?.village_c?.mapVillage?.party_member_id;
        int role = first == byte.MaxValue ? script[operand + 1] : local != null && first < local.Count ? local[first] : -1;
        var flags = GSD1.OldSrcBase.game_work?.member_flag;
        if (!run.Record.Lost.Contains(role) || flags is null || (uint)role >= flags.Count) return true;
        __instance.eventComTMPindex = next;
        flags[role] |= 9;
        ToranFallen.KeepDown(run, role);
        __instance.base_level_chk();
        return false;
    }
}

// The native castle and field-service reserve pages build their own candidate
// pool. Preserve the original availability rules and order, excluding only losses.
[HarmonyPatch(typeof(GSD1.Teventf4_c), nameof(GSD1.Teventf4_c.setWorkData))]
internal static class StoryFallenCandidates
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.Teventf4_c __instance)
    {
        if (ToranOpenParty.Current is not { IsNuzlocke: true, Runtime.IsActive: true, Record.Lost.Count: > 0 } run ||
            __instance.func_work is not { } edit ||
            edit.pool is not { Length: > 0 } pool || edit.p_kazu > pool.Length) return;
        int count = 0;
        for (int i = 0; i < edit.p_kazu; i++)
            if (!run.Record.Lost.Contains(pool[i])) pool[count++] = pool[i];
        if (count == edit.p_kazu) return;
        edit.p_kazu = (byte)count;
        // The native status preview still reads the current row when closing.
        if (count == 0) pool[0] = CombatCatalog.TirId;
        edit.cursol = (byte)Math.Clamp((int)edit.cursol, 0, Math.Max(0, count - 1));
        edit.page = (byte)Math.Min(edit.page, edit.cursol / 10);
    }
}

// Duel 1 reads Pahn directly from player_base, independently of the active
// party. Leave the actual verdict, death flag and retreat continuation native.
[HarmonyPatch(typeof(GSD1.G1_i_main_c), nameof(GSD1.G1_i_main_c.player_initialize))]
internal static class StoryFallenDuel
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.G1_i_main_c __instance)
    {
        const int pahn = 6;
        if (ToranFallen.CurrentStory is { } run && run.Record.Lost.Contains(pahn) &&
            __instance.g_ikki_no == 1 && __instance.player_id is { Count: > 1 } ids && ids[1] == pahn)
            ToranFallen.KeepDown(run, pahn);
    }
}

// The ordering and actor loops need a scene count. Their nested sprite
// lookup needs the real slot order instead. Never change GAME_WORK.
internal sealed class StorySceneCount
{
    [ThreadStatic] private static StorySceneCount? _current;
    private readonly StorySceneCount? _previous;
    private readonly GSD1.Village_c _village;
    private readonly GSD1.PARTY_DATA _original;
    private readonly GSD1.PARTY_DATA _display;

    private StorySceneCount(GSD1.Village_c village, int count)
    {
        _village = village;
        _original = village.fm_party_data;
        _display = new() { player_kazu = (byte)count };
        village.fm_party_data = _display;
        _previous = _current;
        _current = this;
    }

    internal static StorySceneCount? Extend(GSD1.Village_c village, int count) =>
        village.fm_party_data is { player_kazu: >= 1 } party && count > party.player_kazu
            ? new(village, count) : null;

    internal static StorySceneCount? PauseForLookup()
    {
        var scope = _current;
        if (scope == null || scope._village.fm_party_data?.Pointer != scope._display.Pointer) return null;
        scope._village.fm_party_data = scope._original;
        return scope;
    }

    internal void Resume()
    {
        if (_current == this && _village.fm_party_data?.Pointer == _original.Pointer) _village.fm_party_data = _display;
    }

    internal void Restore()
    {
        if (_current == this) _current = _previous;
        if (_village.fm_party_data?.Pointer == _display.Pointer) _village.fm_party_data = _original;
    }
}

// SetEventHuman (explicit placement) and SetPartyHuman (followers) each
// request three independent sprites per actor. h2DACreateEvent normally
// searches living residents using narabi, so a permanent casualty returns
// null. Supply only its field artwork using the same factory and arguments.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.h2DACreateEvent))]
internal static class StoryFallenSceneSprite
{
    [HarmonyPrefix]
    internal static bool Prefix(int __0, ref GSD1.AnimeSPRITE __result, out StorySceneCount? __state)
    {
        __state = StorySceneCount.PauseForLookup();
        if (ToranFallen.CurrentStory is not { } run || !run.Record.Lost.Contains(__0)) return true;

        // The cached proxy already owns its donor's field data. Never map
        // the donor twice or insert the actor into a resident slot.
        var actor = run.Runtime.ProxyFor(__0);
        var model = actor?.chara_id == __0 ? actor.field_data?.opd_data : null;
        if (model == null && run.Runtime.TryGetOriginal(run.Runtime.MapDisplayId(__0), out var original))
            model = original.field_data?.opd_data;
        if (model == null) return true;
        var sprite = GSD1.AnimeSpriteManager.Create2DAnime(model, 1, null, false, false);
        if (sprite == null) return true;
        __result = sprite;
        return false;
    }

    [HarmonyFinalizer] internal static void Finalizer(StorySceneCount? __state) => __state?.Resume();
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.seiretuPartyMember))]
internal static class StoryFallenSceneOrder
{
    [HarmonyPrefix]
    internal static void Prefix(GSD1.Event_c __instance, out StorySceneCount? __state)
    {
        __state = null;
        if (ToranFallen.CurrentStory is not { } run ||
            GSD1.OldSrcBase.global_work?.village_c is not { v_work.party_chara.Count: >= 6 } village) return;
        var script = __instance.eventComTMP;
        int pos = __instance.eventComTMPindex;
        if (script is null || pos < 1 || pos >= script.Count ||
            script[pos - 1] != (byte)GSD1.EVENT_COMMAND.JUNBAN) return;
        int count = script[pos];
        if (count is < 2 or > 6 || pos + count >= script.Count || script[pos + 1] != CombatCatalog.TirId) return;
        // JUNBAN consumes just min(player_kazu, count) IDs. A missing actor
        // would otherwise leave the final role byte to be executed as an opcode.
        for (int i = 2; i <= count; i++)
            if (run.Record.Lost.Contains(script[pos + i]))
            {
                __state = StorySceneCount.Extend(village, count);
                return;
            }
    }

    [HarmonyFinalizer] internal static void Finalizer(StorySceneCount? __state) => __state?.Restore();
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.SetPartyHuman))]
internal static class StoryFallenSceneActors
{
    [HarmonyPrefix]
    internal static void Prefix(out StorySceneCount? __state)
    {
        __state = null;
        if (ToranFallen.CurrentStory is not { } run ||
            GSD1.OldSrcBase.global_work?.village_c is not { v_work.party_chara.Count: >= 6 } village) return;
        var actors = village.v_work.party_chara;
        if (actors[0] != CombatCatalog.TirId) return;
        bool hasFallen = false;
        int count = 1;
        while (count < 6 && actors[count] >= 0)
            hasFallen |= run.Record.Lost.Contains(actors[count++]);
        if (hasFallen) __state = StorySceneCount.Extend(village, count);
    }

    [HarmonyFinalizer] internal static void Finalizer(StorySceneCount? __state) => __state?.Restore();
}
