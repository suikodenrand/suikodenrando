extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using Command = GSD1.G_cmd_c;
using Cell = ShareUI.UIWindowListCell.Data;

namespace SuikodenRandomizer.Unified;

// The field menu reads one rune directly in command_monsyo01, then looks up
// the spell again during targeting. Project it for each native call only.
// Leave the original player, MP pool, field eligibility and healing code intact.
[HarmonyPatch]
internal static class S1FieldStoryRune
{
    private const byte Soul = ViktorCheckpointData.SoulEaterRune;
    private const uint Left = 0x8000, Right = 0x2000, DirectionsAndButtons = 0xf060;
    private readonly record struct Page(StoryRuneSelection Slot, IntPtr Work, IntPtr Hero, int Row, byte Ordinary);
    private static Page? _story;
    [ThreadStatic] private static Page? _active;
    private static string? _lastError;

    internal static void Reset() => _story = null;

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.Method(typeof(Command), nameof(Command.command_monsyo00)), // open
        AccessTools.Method(typeof(Command), nameof(Command.command_monsyo01)), // member and rune
        AccessTools.Method(typeof(Command), nameof(Command.command_monsyo02)), // spell
        AccessTools.Method(typeof(Command), nameof(Command.command_monsyo03)), // target
        AccessTools.Method(typeof(Command), nameof(Command.command_monsyo10))  // effect and refresh
    };

    // init_field_command stores the actual residents in party order. Verify
    // the menu still belongs to this party, including after a formation change.
    private static GSD1.PLAYER_BASE? Hero(Command.COMMAND_WORK work, out int row)
    {
        row = -1;
        if (work.player_data is not { } members || work.player_kazu is < 1 or > 6 || work.player_kazu > members.Count ||
            GSD1.OldSrcBase.game_work is not
            {
                party_data: { narabi: { } order, chara_code: { } codes } party, player_data: { } residents
            } || party.player_kazu != work.player_kazu || party.player_kazu > order.Count) return null;
        for (int i = 0; i < work.player_kazu; i++)
        {
            if (members[i] is not { chara_id: CombatCatalog.TirId, player_base: { chara_no: CombatCatalog.TirId } hero }) continue;
            int slot = order[i];
            if ((uint)slot >= codes.Count || codes[slot] != CombatCatalog.TirId || (uint)slot >= residents.Count ||
                hero.Pointer == IntPtr.Zero || residents[slot]?.player_base?.Pointer != hero.Pointer) return null;
            row = i;
            return hero;
        }
        return null;
    }

    [HarmonyPrefix]
    internal static void Prefix(MethodBase __originalMethod, out GSD1.PLAYER_MONSYO? __state)
    {
        __state = null;
        if (_active.HasValue) return;
        try
        {
            string phase = __originalMethod.Name;
            if (phase == nameof(Command.command_monsyo00)) Reset();
            if (StoryRuneSlots.Field(1) is not { Equipped: > 0 } slot ||
                Command.command_work is not { } work ||
                Hero(work, out int row) is not { monsyo_data: { monsyo_id: Soul } rune } hero ||
                GSD1.G_monsyo_c_data.monsyo_data_table is not { } table || slot.Equipped >= table.Count ||
                table[slot.Equipped] is not { magic.Count: >= 5 } entry || (entry.type & 0xff) != 0) return;

            bool member = phase == nameof(Command.command_monsyo01);
            if (!member && (phase == nameof(Command.command_monsyo00) ? 0 : work.selected_player) != row) return;
            var page = new Page(slot, work.Pointer, hero.Pointer, row, slot.Equipped);
            // Step 1 reads Up/Down for the party. Use only fresh horizontal
            // presses here, never in the spell list or target selector.
            if (member && work.step == 1 && work.index == row &&
                GSD1.OldSrcBase.sys_work is { } input && (input.PadTrig & DirectionsAndButtons) is Left or Right &&
                GSD1.WindowManager.Instance?.menuWindow?.menuEmblem is { IsChoosable: true } &&
                Draw(page, _story != page, true))
            {
                _story = _story == page ? null : page;
                GSD1.P_sound_c.Qsd_call(0x502, false);
            }
            __state = rune;
            _active = page;
            if (_story != page) rune.monsyo_id = page.Ordinary;
        }
        catch (Exception error) { Warn(error); }
    }

    [HarmonyFinalizer]
    internal static void Restore(GSD1.PLAYER_MONSYO? __state)
    {
        if (__state == null) return;
        try { if (__state.monsyo_id != Soul) __state.monsyo_id = Soul; }
        finally { _active = null; }
    }

    [HarmonyPatch(typeof(Command), nameof(Command.make_monsyo_window))]
    internal static class Rows
    {
        [HarmonyPostfix]
        internal static void Postfix(int __0, bool __1)
        {
            if (_active is not { } page || page.Row != __0) return;
            try { Draw(page, _story == page, !__1); }
            catch (Exception error) { Warn(error); }
        }
    }

    // S1 uses only the first of three native cells. Keep the selected rune
    // there so native help, grayout and the spell list agree. The next
    // ordinary one-row redraw hides the extra cell when changing members.
    private static bool Draw(Page page, bool story, bool arrows)
    {
        if (GSD1.WindowManager.Instance?.menuWindow?.menuEmblem is not { } menu ||
            menu.m_emblemList?.cellList is not { Count: >= 2 } cells ||
            cells[0]?.rightText == null || cells[1]?.rightText == null ||
            !string.IsNullOrWhiteSpace(cells[1].leftText?.text)) return false;
        string selected = Name(story ? Soul : page.Ordinary);
        string other = Name(story ? page.Ordinary : Soul);
        var rows = new Il2CppSystem.Collections.Generic.List<Cell>();
        rows.Add(new Cell { rightText = arrows ? $"<  {selected}  >" : selected });
        rows.Add(new Cell { rightText = other });
        menu.SetEmblemList(rows);
        menu.SetEmblemListFontColor(1, true);
        return true;
    }

    private static string Name(byte rune)
    {
        string? name = GSD1.G_monsyo_c_data.monsyo_data_table[rune] is { } data
            ? GSD1.G1_string_id_h.G1_SID_MSG(data.name) : null;
        return string.IsNullOrWhiteSpace(name) || name.StartsWith("?", StringComparison.Ordinal)
            ? OrbInventory.RuneName(1, rune) : name;
    }

    private static void Warn(Exception error)
    {
        if (_lastError == error.Message) return;
        _lastError = error.Message;
        UnifiedPlugin.HostLog.LogWarning("S1 field rune menu unavailable. " + error.Message);
    }
}
