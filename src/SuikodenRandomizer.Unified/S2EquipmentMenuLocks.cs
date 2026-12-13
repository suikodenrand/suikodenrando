extern alias GSD2;

using HarmonyLib;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_eqp_chk))]
internal static class S2EquipmentMenuLocks
{
    internal static byte RemovableMask(int role, int place, byte locks)
    {
        // Places 0–2 are armor. The top two bits encode the number of locked
        // accessory places. Places 6–8 are body runes with one bit per slot.
        if (place is >= 0 and <= 2) return (byte)(1 << place);
        if (place is >= 3 and <= 5) return (locks >> 6) >= place - 2 ? (byte)0xc0 : (byte)0;

        // Riou and Jowy's right hands are used by the Bright Shield and Black
        // Sword sequence. Keep their fixed bit along with the native story flag.
        if (place == 7 && role is 1 or 80 or 81 or 146 or 155 or 174) return 0;
        return place is >= 6 and <= 8 ? (byte)(8 << (place - 6)) : (byte)0;
    }

    [HarmonyPrefix]
    internal static void Prefix(int __0, int __1, out (GSD2.C_KOTEI_DAT? Definition, byte Lock) __state)
    {
        __state = default;
        if (__0 < 0 || (uint)__1 > 8) return;
        var roster = GSD2.OldSrcBase.game_work?.chara_data?.c_kotei_dat;
        if (roster is null || (uint)__0 >= (uint)roster.Count || roster[__0] is not { } definition) return;
        byte locks = definition.soubi_henkou;
        byte mask = RemovableMask(__0, __1, locks);
        if ((locks & mask) == 0) return;
        __state = (definition, locks);
        definition.soubi_henkou = (byte)(locks & ~mask);
    }

    [HarmonyFinalizer]
    internal static void Restore((GSD2.C_KOTEI_DAT? Definition, byte Lock) __state)
    {
        // This native check only reads the fixed character data. Its other
        // branches still run, including story eligibility and unavailable slots.
        if (__state.Definition is { } definition) definition.soubi_henkou = __state.Lock;
    }
}
