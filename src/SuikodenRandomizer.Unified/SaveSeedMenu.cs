extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Suikoden2Plugin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuikodenRandomizer.Unified;

internal static class SaveSeedMenu
{
    private const string BadgeName = "Stars of Destiny Seed";
    private static readonly Dictionary<IntPtr, SeedStatus> Seeds = new();
    private static readonly HashSet<string> Warnings = new(StringComparer.Ordinal);

    private readonly record struct SeedStatus(string? Seed, bool Unavailable = false, int?[]? Party = null);

    internal static void Install()
    {
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".SaveSeedMenu");
        try { UnifiedPlugin.ApplyPatches(harmony, new[] { typeof(SaveSeedMenuInitPatch), typeof(SaveSeedMenuRowPatch) }); }
        catch (Exception error)
        {
            try { harmony.UnpatchSelf(); } catch { }
            WarnOnce(error);
        }
    }

    internal static void Reset() => Seeds.Clear();

    internal static void Refresh(UISaveLoadSlot row, int listIndex, SaveDataSlotInfo info)
    {
        var parent = row.rectTrans;
        if (parent == null) return;
        var existing = parent.Find(BadgeName);
        if (existing != null) existing.gameObject.SetActive(false);
        if (info is null || !info.isDataExist || info.isInvalidData) return;

        SeedStatus? status = global::SystemObject.mode switch
        {
            global::SystemObject.Mode.GSD1 => ReadS1(listIndex, info),
            global::SystemObject.Mode.GSD2 => ReadS2(listIndex, info),
            _ => null
        };
        if (status is not { } saved) return;

        var badge = existing != null ? existing.GetComponent<Image>() : CreateBadge(parent, row.set.txtMap);
        Render(badge, saved);
        if (saved.Party is { } ids && row.set.partySet?.party is { } labels)
        {
            // The native list reuses these rows across multiple saves. Resolve
            // names from this snapshot, including when no campaign is loaded.
            for (int i = 0; i < ids.Length && i < labels.Count; i++)
            {
                if (ids[i] is not int id || labels[i] is not { } label) continue;
                string name = AvatarPresentation.SavedPartyName(id);
                if (!string.IsNullOrEmpty(name)) label.text = name;
            }
        }
    }

    private static SeedStatus? ReadS1(int listIndex, SaveDataSlotInfo info)
    {
        var slots = GSD1.UISaveLoad1.Inst?.saveDataList;
        if (slots is null || !slots.TryGetValue(listIndex, out var slot) || slot?.index != info.index || slot.data is not { } save)
            return null;
        return ReadOnce(save.Pointer, () =>
        {
            var saved = AvatarRuntime.ReadSavedMenu(save);
            return new SeedStatus(saved.Seed, Party: saved.Party);
        });
    }

    private static SeedStatus? ReadS2(int listIndex, SaveDataSlotInfo info)
    {
        var menu = GSD2.UISaveLoad2.Inst;
        if (menu == null || menu.funcType == UISaveLoadBase.FuncType.Select) return null;
        var slots = menu.saveDataList;
        if (slots is null || !slots.TryGetValue(listIndex, out var slot) || slot?.index != info.index || slot.data2 is not { } save)
            return null;
        return ReadOnce(save.Pointer, () =>
        {
            // The supported Steam build invokes this read callback inline. It
            // supplies the same decoded JSON used for the campaign identity.
            const global::SystemObject.Mode game = global::SystemObject.Mode.GSD2;
            string path = info.isClearSave ? ShareSaveData.ClearSavePath(game) : SystemSave.GetPath(game, info.index);
            string? json = null;
            Il2CppSystem.Action<string> receive = (Action<string>)(data => json = data);
            SystemSave.Load(path, receive, false);
            return !string.IsNullOrEmpty(json) ? new SeedStatus(Gsd2Runtime.ReadSavedSeed(json))
                : throw new InvalidOperationException("The native save reader did not return the slot contents.");
        });
    }

    private static SeedStatus ReadOnce(IntPtr snapshot, Func<SeedStatus> read)
    {
        if (Seeds.TryGetValue(snapshot, out var status)) return status;
        try { status = read(); }
        catch (Exception error) { status = new SeedStatus(null, Unavailable: true); WarnOnce(error); }
        Seeds.Add(snapshot, status);
        return status;
    }

    private static Image CreateBadge(RectTransform parent, TextMeshProUGUI style)
    {
        var gameObject = new GameObject(BadgeName, Il2CppType.Of<RectTransform>());
        gameObject.layer = parent.gameObject.layer;
        var rect = gameObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.62f, 0);
        rect.anchorMax = new Vector2(1, 0);
        rect.offsetMin = new Vector2(0, 5);
        rect.offsetMax = new Vector2(-16, 45);
        var badge = gameObject.AddComponent<Image>();
        badge.raycastTarget = false;

        var labelObject = new GameObject("Label", Il2CppType.Of<RectTransform>());
        labelObject.layer = gameObject.layer;
        var label = labelObject.AddComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.raycastTarget = false;
        label.font = style.font;
        label.fontSharedMaterial = style.fontSharedMaterial;
        label.fontSize = label.fontSizeMax = 32;
        label.fontSizeMin = 21;
        label.enableAutoSizing = true;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.richText = false;
        label.margin = new Vector4(12, 0, 12, 0);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return badge;
    }

    private static void Render(Image badge, SeedStatus status)
    {
        var label = badge.GetComponentInChildren<TextMeshProUGUI>(true);
        if (status.Seed is { Length: > 0 } seed)
        {
            badge.color = new Color32(22, 71, 73, 240);
            label.color = new Color32(208, 251, 239, 255);
            label.text = "Seed: " + seed.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }
        else
        {
            badge.color = status.Unavailable ? new Color32(74, 52, 27, 240) : new Color32(40, 45, 54, 235);
            label.color = status.Unavailable ? new Color32(255, 223, 169, 255) : new Color32(224, 229, 235, 255);
            label.text = status.Unavailable ? "Seed unavailable" : "No seed binding";
        }
        badge.gameObject.SetActive(true);
    }

    internal static void WarnOnce(Exception error)
    {
        string message = $"{error.GetType().Name}: {error.Message}";
        if (Warnings.Add(message)) UnifiedPlugin.HostLog.LogWarning("Save seed display: " + message);
    }
}

[HarmonyPatch]
internal static class SaveSeedMenuInitPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(GSD1.UISaveLoad1), nameof(GSD1.UISaveLoad1.Init));
        yield return AccessTools.DeclaredMethod(typeof(GSD2.UISaveLoad2), nameof(GSD2.UISaveLoad2.Init));
    }

    private static void Prefix() => SaveSeedMenu.Reset();
}

[HarmonyPatch(typeof(UISaveLoadSlot), nameof(UISaveLoadSlot.UpdateItem))]
internal static class SaveSeedMenuRowPatch
{
    private static void Postfix(UISaveLoadSlot __instance, int __0, SaveDataSlotInfo __1)
    {
        try { SaveSeedMenu.Refresh(__instance, __0, __1); }
        catch (Exception error) { SaveSeedMenu.WarnOnce(error); }
    }
}
