using System;
using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

internal static class StoryRuneSlots
{
    private static StoryRuneSelection? _session;
    private static bool _first, _second;
    private static string? _lastError;


    internal static void Install()
    {
        S1BattleStoryRune.ReadOrdinaryRune = () => Read(1);
        S2BattleStoryRune.ReadOrdinaryRune = () => Read(2);
        _first = InstallGame("S1", S1RuneMaster.Patches, typeof(S1BattleStoryMenu), typeof(S1BattleStoryMagic),
            typeof(S1BattleStoryReset), typeof(S1BattleStoryCommands), typeof(S1RuneMasterParty),
            typeof(S1PassiveEffects), typeof(S1PassiveEffects.Speed));
        _second = InstallGame("S2", S2RuneMaster.Patches, typeof(S2BattleStoryRune.Commands), typeof(S2BattleStoryRune.Menu),
            typeof(S2BattleStoryRune.Clear), typeof(S2BattleStoryRune.Panic), typeof(S2BattleStoryRune.Targeting),
            typeof(S2BattleStoryRune.Resolve), typeof(S2BattleStoryRune.Prepare));
        // A missing display hook must never take the Rune Master or casting offline.
        if (_first) InstallGame("S1Field", new[] { typeof(S1FieldStoryRune), typeof(S1FieldStoryRune.Rows) });
        if (_second) InstallGame("S2Field", new[] { typeof(S2FieldStoryRune), typeof(S2FieldStoryRune.Rows) });
        if (_first) InstallGame("S1Status", new[] { typeof(S1RuneStatus) });
        if (_second) InstallGame("S2Status", new[] { typeof(S2RuneStatus), typeof(S2RuneStatusClear) });
    }

    private static bool InstallGame(string prefix, Type[] shop, params Type[] battle)
    {
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".storyRune." + prefix);
        try
        {
            UnifiedPlugin.ApplyPatches(harmony, battle.Concat(shop));
            UnifiedPlugin.HostLog.LogInfo($"Story Rune Slot {prefix} ready ({shop.Length + battle.Length} hooks).");
            return true;
        }
        catch (Exception error)
        {
            try { harmony.UnpatchSelf(); } catch (Exception cleanup) { Warn(cleanup); }
            UnifiedPlugin.HostLog.LogWarning("Story Rune Slot disabled for " + prefix + ". " + error);
            return false;
        }
    }

    private static StoryRuneSelection? Current()
    {
        switch (UnifiedPlugin.Router.CurrentGame)
        {
            case ActiveGame.Gsd1 when _first && AvatarRuntime.Current is { IsActive: true, IsFixedRoster: false } first &&
                first.Profile.ProfileId is AvatarShuffleProfile.OpenWorldProfileId or AvatarShuffleProfile.OpenWorldOriginalProfileId
                    or AvatarShuffleProfile.CurrentProfileId or AvatarShuffleProfile.IncludeTirProfileId:
                return first.StoryRunes;
            case ActiveGame.Gsd2 when _second && Gsd2Runtime.Current is { IsActive: true, Profile.Mode: "Shuffle" } second:
                return second.StoryRunes;
            default: return null;
        }
    }

    private static byte Read(int game)
    {
        try
        {
            var current = Current();
            if (current?.Game == game && ReferenceEquals(_session, current) && current.Equipped != 0)
                return current.BattleRune(OrbInventory.HasStoryRune(game));
        }
        catch (Exception error) { Warn(error); }
        return 0;
    }

    private static void Warn(Exception error)
    {
        if (_lastError == error.Message) return;
        _lastError = error.Message;
        UnifiedPlugin.HostLog.LogWarning("Story Rune Slot unavailable. " + error);
    }

    internal static StoryRuneSelection? Field(int game)
    {
        var slot = Current();
        return slot?.Game == game && ReferenceEquals(slot, _session) ? slot : null;
    }

    internal static void Update()
    {
        try
        {
            var session = Current();
            if (ReferenceEquals(_session, session)) return;
            _session = session;
            StoryRuneStatusLayout.Reset();
            S1FieldStoryRune.Reset();
            S2FieldStoryRune.Reset();
            S1BattleStoryRune.Reset();
            S2BattleStoryRune.Reset();
            S1RuneMaster.Reset();
            S2RuneMaster.Reset();
        }
        catch (Exception error) { Warn(error); }
    }
}
