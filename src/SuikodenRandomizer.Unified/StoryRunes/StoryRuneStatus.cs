extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShareUI.Component;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Unified;

// Both HD menus call the status extension before opening the panel and again
// on party selection. The argument is the story role, even with a donor face.
internal static class StoryRuneStatus
{
    private static string? _lastError;

    internal static string? Ordinary(int game)
    {
        var slot = StoryRuneSlots.Field(game);
        if (slot == null || !OrbInventory.HasStoryRune(game)) return null;
        int id = slot.Equipped;
        if (id == 0) return "Empty";
        string? name = null;
        if (game == 2) name = GSD2.fcommand.FCGetMonsyoName(id);
        else if (GSD1.G_monsyo_c_data.monsyo_data_table is { } table && id < table.Count &&
            table[id] is { } data) name = GSD1.G1_string_id_h.G1_SID_MSG(data.name);
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith("?", StringComparison.Ordinal))
            name = OrbInventory.RuneName(game, id);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    internal static void Warn(Exception error)
    {
        if (error.Message == _lastError) return;
        _lastError = error.Message;
        UnifiedPlugin.HostLog.LogWarning("Story rune status display unavailable. " + error.Message);
    }
}

[HarmonyPatch(typeof(GSD1.UICharacterStatusExtension), nameof(GSD1.UICharacterStatusExtension.SetCharacterStatus))]
internal static class S1RuneStatus
{
    [HarmonyPostfix]
    internal static void Postfix(CharacterDetailSetter __0, int __1)
    {
        if (__1 != CombatCatalog.TirId || __0 == null) return;
        try
        {
            if (StoryRuneStatus.Ordinary(1) is not { } normal ||
                __0.emblemWindowInfoNameTexts is not { Count: 3 } labels ||
                __0.emblemWindowInfoValueTexts is not { Count: 3 } values) return;
            for (int i = 0; i < 3; i++)
                if (labels[i] == null || values[i] == null) return;
            // I normally hides the slot names and the two unused rows. The
            // game reapplies that visibility for every subsequent character.
            string story = values[0].text;
            if (string.IsNullOrWhiteSpace(story)) return;
            var unused = values[2].rectTransform.parent;
            if (unused == null || unused != labels[2].rectTransform.parent ||
                unused == values[1].rectTransform.parent || unused == values[0].rectTransform.parent) return;
            __0.UpdateEmblemInfoNameTexts(true, true, true, false,
                new Il2CppStringArray(new[] { "Story Rune Slot", "Rune Slot", "" }));
            __0.SetCharacterEmblemData(story, normal, "");
            unused.gameObject.SetActive(false);
        }
        catch (Exception error) { StoryRuneStatus.Warn(error); }
    }
}

[HarmonyPatch(typeof(GSD2.UICharacterStatusExtension), nameof(GSD2.UICharacterStatusExtension.SetCharacterStatus))]
internal static class S2RuneStatus
{
    [HarmonyPrefix]
    internal static void Prefix(CharacterDetailSetter __0) => StoryRuneStatusLayout.Restore(__0);

    [HarmonyPostfix]
    internal static void Postfix(CharacterDetailSetter __0, int __2)
    {
        if (__2 != Gsd2CharacterCatalog.ProtagonistId || __0 == null) return;
        try
        {
            if (StoryRuneStatus.Ordinary(2) is { } normal) StoryRuneStatusLayout.Show(__0, normal);
        }
        catch (Exception error)
        {
            StoryRuneStatusLayout.Restore(__0);
            StoryRuneStatus.Warn(error);
        }
    }
}

[HarmonyPatch(typeof(GSD2.UICharacterStatusExtension), nameof(GSD2.UICharacterStatusExtension.SetNonCombatCharacterStatus))]
internal static class S2RuneStatusClear
{
    [HarmonyPrefix]
    internal static void Prefix(CharacterDetailSetter __0) => StoryRuneStatusLayout.Restore(__0);
}
