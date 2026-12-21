extern alias GSD2;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

[HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_eqp_chk))]
internal static class S2EquipmentMenuLocks
{
    internal readonly record struct State(GSD2.C_KOTEI_DAT? Definition, Il2CppStructArray<byte>? Weapon, byte Lock);
    private const byte FixedWeaponRune = 0x40;

    // Both the blacksmith's removal check (place 9) and its attachment
    // check (place 10) read this flag independently. Leave the weapon
    // identity, level, rune and every other flag to the game.
    internal static State OpenWeapon(int role)
    {
        var game = GSD2.OldSrcBase.game_work;
        if (!Gsd2EquipmentRules.Unrestricted || !Gsd2CharacterCatalog.IsStoryRole(role) ||
            game?.arms_data is not { } weapons || role >= weapons.Count ||
            weapons[role] is not { info: { Count: >= 2 } flags } weapon || (flags[0] & FixedWeaponRune) == 0 ||
            game.chara_data?.c_varia_dat is not { } roster || role >= roster.Count || roster[role] is not { } actor ||
            (actor.buki_mon != 0 && !Gsd2EquipmentRules.IsWeaponRune(actor.buki_mon)) ||
            Gsd2EquipmentRules.IsStoryRune(weapon.mon_no)) return default;
        byte original = flags[0];
        flags[0] = (byte)(original & ~FixedWeaponRune);
        return new(null, flags, original);
    }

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
    internal static void Prefix(int __0, int __1, out State __state)
    {
        __state = __1 == 9 ? OpenWeapon(__0) : default;
        if (__0 < 0 || (uint)__1 > 8 || Gsd2EquipmentRules.Unrestricted && !Gsd2CharacterCatalog.IsStoryRole(__0)) return;
        var roster = GSD2.OldSrcBase.game_work?.chara_data?.c_kotei_dat;
        if (roster is null || (uint)__0 >= (uint)roster.Count || roster[__0] is not { } definition) return;
        byte locks = definition.soubi_henkou;
        byte mask = RemovableMask(__0, __1, locks);
        byte temporary = (byte)(locks & ~mask);
        if (__1 is >= 6 and <= 8)
        {
            var actors = GSD2.OldSrcBase.game_work?.chara_data?.c_varia_dat;
            if (actors == null || __0 >= actors.Count || actors[__0]?.mon_eqp is not { Count: 3 } slots) return;
            // The Rune Sage's separate Riou hand contains the ordinary ID
            // here. Never remove a story rune's fixed flag in either mode.
            int bit = 8 << (__1 - 6);
            if (Gsd2EquipmentRules.IsStoryRune(slots[__1 - 6])) temporary = (byte)(locks | bit);
            else if (Gsd2EquipmentRules.Unrestricted) temporary = (byte)(locks & ~bit);
        }
        if (temporary == locks) return;
        __state = new(definition, null, locks);
        definition.soubi_henkou = temporary;
    }

    [HarmonyFinalizer]
    internal static void Restore(State __state)
    {
        // This native check only reads the fixed character data. Its other
        // branches still run, including story eligibility and unavailable slots.
        if (__state.Definition is { } definition) definition.soubi_henkou = __state.Lock;
        if (__state.Weapon is { } flags && flags[0] == (__state.Lock & ~FixedWeaponRune))
            flags[0] = __state.Lock;
    }
}
