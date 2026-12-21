using System;
using SuikodenRandomizer.Unified;

internal static class EquipmentLockChecks
{
    internal static void Run(Action<bool, string> check)
    {
        UnrestrictedChecks.Run(check);
        var fighter = new PLAYER_DATA();
        var armor = new PLAYER_ITEM { item_id = 49, soubi = 0x84 };
        var extra = new PLAYER_ITEM { item_id = 72, soubi = 0x83 };
        G_item_c_data.item_data_table[49] = new BOUGU_DATA();
        G_item_c_data.item_data_table[72] = new ITEM_BASE();
        var pack = fighter.player_base;
        pack.item.AddRange(new[] { armor, extra });
        pack.item_kazu = 2;
        G_cmd_c.command_work.player_data.Add(fighter);
        G_cmd_c.command_work.player_kazu = 1;

        bool Replace(bool enabled, bool compatible, bool canceled)
        {
            System.Collections.Generic.List<S1EquipmentMenuLocks.Original>? edits = null;
            if (enabled) S1EquipmentMenuLocks.Prefix(out edits);
            try
            {
                if (canceled || !compatible || armor.soubi != 4) return false;
                armor.soubi = 0;
                return true;
            }
            finally { S1EquipmentMenuLocks.Restore(edits); }
        }

        check(!Replace(false, true, false) && !Replace(true, false, false) && !Replace(true, true, true)
            && armor.soubi == 0x84 && extra.soubi == 0x83, "The adapter bypassed compatibility, changed fixed non-armor, or lost the lock on cancellation.");
        check(Replace(true, true, false) && armor.soubi == 0 && pack.item_kazu == 2,
            "Native unequip of fixed armor did not retain the item and its new slot state.");
        G_cmd_c.command_work = new();

        var rune = pack.monsyo_data;
        rune.monsyo_id = 10; // Falcon Rune, which has an actual removable orb.
        rune.monsyo_level = 1;
        h_monsyo_c.monsyo_work.player_data.Add(fighter);
        int Preview(bool enabled)
        {
            if (!enabled) return h_monsyo_c.make_monsyo_window(0);
            S1RuneMenuLocks.Prefix(0, out var edits);
            try { return h_monsyo_c.make_monsyo_window(0); }
            finally { S1RuneMenuLocks.Restore(edits); }
        }
        check(Preview(false) == 0 && Preview(true) == 1 && rune.monsyo_level == 1,
            "The rune preview failed to offer the orb or changed its saved lock.");
        rune.monsyo_id = 1;
        check(Preview(true) == 0 && rune.monsyo_level == 1, "Soul Eater was exposed to removal.");
        rune.monsyo_id = 32;
        check(Preview(true) == 0 && rune.monsyo_level == 1, "A rune without an orb became removable.");
        rune.monsyo_id = 10;
        void Remove(int tableIndex)
        {
            S1RuneRemovalLock.Prefix(out var original);
            _ = h_monsyo_c.monsyo_hazusu02(tableIndex);
            S1RuneRemovalLock.ClearAfterRemoval(original);
        }
        Remove(0);
        pack.item_kazu = 9;
        Remove(1);
        check(rune.monsyo_id == 10 && rune.monsyo_level == 1 && pack.item.Count == 2,
            "Cancel or full inventory lost a locked rune or added an orb.");
        pack.item_kazu = 2;
        Remove(1);
        check(rune.monsyo_id == 0 && rune.monsyo_level == 0 && pack.item_kazu == 3 && pack.item[2].item_id == 137,
            "Native removal did not return one orb and free the slot.");
        h_monsyo_c.monsyo_work = new();
    }
}
