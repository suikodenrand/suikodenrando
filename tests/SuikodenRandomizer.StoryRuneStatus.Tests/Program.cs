using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShareUI.Component;
using SuikodenRandomizer.Unified;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

int count = 0;
void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
    count++;
}

void Enter(int game, int rune, bool acquired = true)
{
    StoryRuneSlots.Game = game;
    StoryRuneSlots.Current = rune == -1 ? null : new((byte)rune);
    OrbInventory.Acquired = acquired;
}

const string story = "Dévoreur d'âmes";
const string shield = "Bouclier lumineux";
const string key = "StarsOfDestiny.StoryRune";
const string right = "<color=#DCC88C>Main droite</color>";

void First(CharacterDetailSetter ui, int role = 8, string name = story)
{
    ui.UpdateEmblemInfoNameTexts(true, true, true, true, null);
    ui.SetCharacterEmblemData(name, "", "");
    S1RuneStatus.Postfix(ui, role);
}

void Second(CharacterDetailSetter ui, int role = 1, string name = shield, string hand = right)
{
    S2RuneStatus.Prefix(ui);
    ui.UpdateEmblemInfoNameTexts(true, true, true, false, new Il2CppStringArray(["Tête", hand, "Main gauche"]));
    ui.SetCharacterEmblemData("Nord", name, "Sud");
    S2RuneStatus.Postfix(ui, role);
}

static string[] Values(CharacterDetailSetter ui) => ui.emblemWindowInfoValueTexts.Select(v => v.text).ToArray();
static VerticalLayoutGroup Group(CharacterDetailSetter ui) => ui.Panel.GetComponent<VerticalLayoutGroup>();

void FirstChecks()
{
    var ui = new CharacterDetailSetter();
    ui.Panel.SetActive(false);
    foreach (var (rune, text) in new[] { (0, "Empty"), (2, "Rune de feu"), (3, "Rune de l’eau"), (5, "Lightning Rune") })
    {
        Enter(1, rune);
        First(ui);
        Check(!ui.Panel.activeSelf, "I must allow the initial fill before the menu opens.");
        Check(ui.emblemWindowInfoNameTexts.Select(label => label.text).SequenceEqual(["Story Rune Slot", "Rune Slot", ""]),
            "I slot names are wrong.");
        Check(ui.emblemWindowInfoNameTexts[0].gameObject.activeSelf && ui.Rows[1].gameObject.activeSelf,
            "I additional slot is hidden.");
        Check(!ui.Rows[2].gameObject.activeSelf, "I added a blank third slot.");
        Check(Values(ui).SequenceEqual([story, text, ""]), "I localized ordinary or story name missing.");
        Check(StoryRuneSlots.Current!.Equipped == rune && OrbInventory.Acquired, "I inspected equipment changed.");
        First(ui, 4, "Lune");
        Check(Values(ui).SequenceEqual(["Lune", "", ""]) && !ui.Rows[1].gameObject.activeSelf &&
            !ui.emblemWindowInfoNameTexts[0].gameObject.activeSelf, "I leaked a slot into a companion.");
    }
    foreach (var (game, rune, got, normal) in new[] { (1, -1, true, story), (1, 2, false, "Lune"), (2, 3, true, story), (1, 2, true, "") })
    {
        Enter(game, rune, got);
        First(ui, 8, normal);
        Check(Values(ui).SequenceEqual([normal, "", ""]) && !ui.Rows[1].gameObject.activeSelf, "I pre-story or inactive display changed.");
    }
    Enter(1, 2);
    S1RuneStatus.Postfix(null!, 8);
    foreach (var kind in new[] { "missing label", "short array", "absent values" })
    {
        var stub = new CharacterDetailSetter();
        stub.UpdateEmblemInfoNameTexts(true, true, true, true, null);
        stub.SetCharacterEmblemData(story, "", "");
        if (kind == "missing label") stub.emblemWindowInfoNameTexts[1] = null!;
        if (kind == "short array") stub.emblemWindowInfoNameTexts.RemoveAt(1);
        if (kind == "absent values") stub.emblemWindowInfoValueTexts = null!;
        S1RuneStatus.Postfix(stub, 8);
        Check(!stub.Rows[1].gameObject.activeSelf, "I unsupported panel changed: " + kind);
    }
}

void CheckSavedSize(CharacterDetailSetter ui)
{
    Check(Group(ui).spacing == 4 && ui.Rows.All(row => row.minHeight == 43.51f && row.preferredHeight == 43.51f),
        "II row heights or spacing were not restored.");
    Check(ui.emblemWindowInfoNameTexts.All(t => t.fontSize == 36) && ui.emblemWindowInfoValueTexts.All(t => t.fontSize == 36),
        "II native text size changed after leaving the hero.");
    Check(ui.Panel.transform.Find(key)?.gameObject.activeSelf != true, "II left an extra visible row.");
}

void SecondChecks()
{
    var ui = new CharacterDetailSetter();
    ui.Panel.layer = 7;
    Transform? first = null;
    foreach (var (rune, text) in new[] { (0, "Empty"), (1, "Rune de feu"), (3, "Rune de l’eau"), (9, "Lightning Rune") })
    {
        Enter(2, rune);
        Second(ui);
        var extra = ui.Panel.transform.Find(key);
        first ??= extra;
        Check(ReferenceEquals(first, extra) && extra.gameObject.activeSelf && ui.Panel.transform.Children.Count == 4,
            "II failed to reuse one additional story row.");
        var label = extra.Find("Slot").GetComponent<TextMeshProUGUI>();
        var value = extra.Find("Rune").GetComponent<TextMeshProUGUI>();
        Check(label.text == "<color=#DCC88C>Story Rune Slot</color>" && value.text == shield, "II story row lost localization or tint.");
        Check(Values(ui).SequenceEqual(["Nord", text, "Sud"]) && ui.emblemWindowInfoNameTexts[1].text == right,
            "II overwrote another native slot or misread the hand.");
        Check(StoryRuneSlots.Current!.Equipped == rune && OrbInventory.Acquired, "II display changed equipped data.");
        Check(!label.raycastTarget && !value.raycastTarget && label.enableAutoSizing && value.enableAutoSizing &&
            !label.enableWordWrapping && !value.enableWordWrapping && label.rectTransform.anchorMax.x < value.rectTransform.anchorMin.x,
            "II extra labels intercept input, wrap, or overlap.");
        Check(label.font == ui.emblemWindowInfoNameTexts[1].font && value.font == ui.emblemWindowInfoValueTexts[1].font &&
            extra.gameObject.layer == ui.Panel.layer, "II did not use the active panel style.");
        float height = ui.Rows.Sum(x => x.preferredHeight) + extra.GetComponent<LayoutElement>().preferredHeight + Group(ui).spacing * 3;
        Check(height <= 3 * 43.51f + 8 && ui.Rows.All(row => row.minHeight == 34.625f) &&
            ui.emblemWindowInfoValueTexts.All(t => t.fontSize == 28), "II four rows exceed original vertical budget.");
        Second(ui, 29, "Lune");
        CheckSavedSize(ui);
        Check(Values(ui).SequenceEqual(["Nord", "Lune", "Sud"]), "II changed a different character's hand.");
    }

    foreach (var (game, rune, got, name) in new[] { (1, 2, true, shield), (2, -1, true, shield), (2, 1, false, "Lune"), (2, 1, true, "") })
    {
        Enter(game, rune, got);
        Second(ui, 1, name);
        CheckSavedSize(ui);
        Check(Values(ui).SequenceEqual(["Nord", name, "Sud"]), "II inactive, pre-story or empty native hand changed.");
    }

    Enter(2, 1);
    Second(ui, hand: "Hand");
    Second(ui, hand: "Hand");
    Check(first!.Find("Slot").GetComponent<TextMeshProUGUI>().text == "Story Rune Slot", "II reused stale markup.");
    var popup = new CharacterDetailSetter();
    popup.Rows[2].minHeight = 37;
    popup.emblemWindowInfoValueTexts[0].fontSize = 24;
    Group(popup).spacing = 6;
    Second(popup);
    Check(popup.emblemWindowInfoValueTexts[0].fontSize == 24, "II enlarged a compact native font.");
    S2RuneStatusClear.Prefix(ui);
    CheckSavedSize(ui);
    Check(Values(ui)[1] == shield && Values(popup)[1] == "Rune de feu", "II clearing a noncombat card altered another open panel.");
    Second(ui);
    StoryRuneStatusLayout.Reset();
    StoryRuneStatusLayout.Reset();
    CheckSavedSize(ui);
    Check(Values(ui)[1] == shield && Values(popup)[1] == shield && Group(popup).spacing == 6 && popup.Rows[2].minHeight == 37 &&
        popup.Rows[2].preferredHeight == 43.51f && !popup.Panel.transform.Find(key).gameObject.activeSelf, "II session reset lost original per-panel layout.");
}

void UnsupportedPanels()
{
    Enter(2, 1);
    S2RuneStatus.Prefix(null!);
    S2RuneStatus.Postfix(null!, 1);
    S2RuneStatusClear.Prefix(null!);
    foreach (var kind in new[] { "missing label", "short list", "dead value", "different row", "different list", "unmeasured row" })
    {
        var ui = new CharacterDetailSetter();
        ui.SetCharacterEmblemData("A", shield, "B");
        var foreign = new GameObject("other");
        if (kind == "missing label") ui.emblemWindowInfoNameTexts = null!;
        if (kind == "short list") ui.emblemWindowInfoNameTexts.RemoveAt(1);
        if (kind == "dead value") ui.emblemWindowInfoValueTexts[2] = null!;
        if (kind == "different row") ui.emblemWindowInfoValueTexts[2].rectTransform.SetParent(ui.Rows[0].transform, false);
        if (kind == "different list") ui.Rows[2].transform.SetParent(foreign.transform, false);
        if (kind == "unmeasured row")
        {
            foreign.transform.SetParent(ui.Panel.transform, false);
            ui.emblemWindowInfoNameTexts[2].rectTransform.SetParent(foreign.transform, false);
            ui.emblemWindowInfoValueTexts[2].rectTransform.SetParent(foreign.transform, false);
        }
        S2RuneStatus.Postfix(ui, 1);
        Check(ui.Panel.transform.Find(key) == null && ui.emblemWindowInfoValueTexts[1].text == shield && Group(ui).spacing == 4,
            "II changed an unsupported panel: " + kind);
    }
}

FirstChecks();
SecondChecks();
UnsupportedPanels();
Check(UnifiedPlugin.HostLog.Warnings.Count == 0, "Unexpected exceptions: " + string.Join(", ", UnifiedPlugin.HostLog.Warnings));
Console.WriteLine($"{count} status display checks passed for native menu doubles in both games.");
