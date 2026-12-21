using System;
using System.Collections.Generic;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class HarmonyPatch(Type type, string method) : Attribute
    {
        internal Type Target { get; } = type;
        internal string Method { get; } = method;
    }
    internal sealed class HarmonyPrefix : Attribute { }
    internal sealed class HarmonyFinalizer : Attribute { }
}

internal static partial class Program
{
    private static void CharacterEquipmentLockChecks()
    {
        const int role = 2; // Flik
        var game = Fixture(1, role, 80);
        OldSrcBase.game_work = game;
        var fixedData = game.chara_data.c_kotei_dat[role];
        const byte locks = 0x91; // Head armor, two accessories and right-hand rune.
        fixedData.soubi_henkou = locks;
        game.chara_data.c_kotei_dat[1].soubi_henkou = 0x10;
        game.chara_data.c_kotei_dat[80].soubi_henkou = 0x10;
        var fighter = game.chara_data.c_varia_dat[role];
        fighter.bogu_eqp[0] = 37;
        fighter.mon_eqp[1] = 5;
        var bag = new List<byte>();

        int CheckSlot(int character, int place, bool enabled = true)
        {
            if (!enabled) return G2_SYS.G2_eqp_chk(character, place);
            S2EquipmentMenuLocks.Prefix(character, place, out var edits);
            try { return G2_SYS.G2_eqp_chk(character, place); }
            finally { S2EquipmentMenuLocks.Restore(edits); }
        }

        bool Replace(int place, byte id, bool compatible, bool canceled, bool full)
        {
            if (CheckSlot(role, place) != 0 || !compatible || canceled || full) return false;
            var slots = place == 0 ? fighter.bogu_eqp : fighter.mon_eqp;
            int slot = place == 0 ? 0 : 1;
            bag.Add(slots[slot]);
            slots[slot] = id;
            return true;
        }

        Check(CheckSlot(role, 0, false) == -1 && CheckSlot(role, 7, false) == -1 && CheckSlot(role, 4, false) == -1,
            "The default native menu allowed the fixed piece, accessory or rune.");
        Check(CheckSlot(role, 3) == 0 && CheckSlot(role, 4) == 0 && CheckSlot(role, 5) == 0
            && CheckSlot(1, 7) == -1 && CheckSlot(80, 7) == -1,
            "Fixed accessories stayed locked or the Bright Shield or Black Sword slot was opened.");
        Gsd2EquipmentRules.Unrestricted = true;
        try
        {
            byte before = fixedData.soubi_henkou;
            fighter.mon_eqp[1] = 13;
            Check(CheckSlot(role, 7) == -1, "Bright Shield was removable.");
            fighter.mon_eqp[1] = 11;
            Check(CheckSlot(role, 7) == -1, "McDohl's Soul Eater was removable.");
            fighter.mon_eqp[1] = 14;
            Check(CheckSlot(role, 7) == -1, "Black Sword was removable.");
            fighter.mon_eqp[1] = 5;
            Check(CheckSlot(role, 7) == 0 && fixedData.soubi_henkou == before, "Ordinary rune stayed locked or flag leaked.");
        }
        finally { Gsd2EquipmentRules.Unrestricted = false; }
        Check(!Replace(0, 17, compatible: false, canceled: false, full: false)
            && !Replace(7, 3, compatible: true, canceled: true, full: false)
            && !Replace(7, 0, compatible: true, canceled: false, full: true)
            && bag.Count == 0 && fighter.bogu_eqp[0] == 37 && fighter.mon_eqp[1] == 5 && fixedData.soubi_henkou == locks,
            "An incompatible item, cancel, or full bag changed the S2 loadout.");
        Check(Replace(0, 21, compatible: true, canceled: false, full: false)
            && Replace(7, 0, compatible: true, canceled: false, full: false)
            && bag.Count == 2 && bag[0] == 37 && bag[1] == 5 && fixedData.soubi_henkou == locks,
            "The S2 menu failed to replace armor or return the removed rune exactly once.");

        game.chara_data = Gsd2NativeData.Characters(game.chara_data);
        Check(game.chara_data.c_varia_dat[role].bogu_eqp[0] == 21 && game.chara_data.c_varia_dat[role].mon_eqp[1] == 0
            && CheckSlot(role, 0) == 0 && CheckSlot(role, 0, false) == -1,
            "Reopening a saved fighter lost the changed loadout or native lock definition.");
    }
}
