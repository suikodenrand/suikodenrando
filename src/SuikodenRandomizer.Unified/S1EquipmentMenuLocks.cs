extern alias GSD1;

using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch]
internal static class S1EquipmentMenuLocks
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets() => new[]
    {
        AccessTools.Method(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_soubi00)),
        AccessTools.Method(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_soubi01)),
        AccessTools.Method(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_soubi02)),
        AccessTools.Method(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.command_soubi03))
    };

    internal readonly record struct Original(GSD1.PLAYER_ITEM Item, ushort Id, byte Data, byte Slot);

    // Give the field equipment menu the normal equipped flag during its native
    // operation. Keep the equipped slot, category and item record intact.
    // The existing Optimize command runs before this scope and uses its own plan.
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    internal static void Prefix(out List<Original>? __state)
    {
        __state = null;
        if (GSD1.G_cmd_c.command_work is not { } menu || menu.player_data is not { } party
            || menu.player_kazu is < 1 or > 6 || menu.player_kazu > party.Count
            || GSD1.G_item_c_data.item_data_table is not { } catalog) return;

        for (int i = 0; i < menu.player_kazu; i++)
        {
            if (party[i]?.player_base is not { } fighter || fighter.item is not { } items || fighter.item_kazu > items.Count) continue;
            for (int pocket = 0; pocket < fighter.item_kazu; pocket++)
            {
                var item = items[pocket];
                if (item is null || (item.soubi & 0x80) == 0 || (item.soubi & 0x7f) is < 1 or > 5
                    || item.item_id == 0 || item.item_id >= catalog.Length || catalog[item.item_id]?.TryCast<GSD1.BOUGU_DATA>() is null) continue;
                byte slot = (byte)(item.soubi & 0x7f);
                (__state ??= new()).Add(new Original(item, item.item_id, item.data, slot));
                item.soubi = slot;
            }
        }
    }

    [HarmonyFinalizer]
    internal static void Restore(List<Original>? __state)
    {
        if (__state is null) return;
        foreach (var (item, id, data, slot) in __state)
        {
            // Native unequip writes zero. Native replacement may reuse the pocket.
            if (item.item_id == id && item.data == data && item.soubi == slot)
                item.soubi = (byte)(0x80 | slot);
        }
    }
}
