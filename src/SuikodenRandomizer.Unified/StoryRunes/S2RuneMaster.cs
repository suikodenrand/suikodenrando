extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Suikoden2Plugin;
using Town = GSD2.monsyo;
using Castle = GSD2.EventOverlayClass.hmonsyo;

namespace SuikodenRandomizer.Unified;

// The ordinary right hand belongs to the Rune Master. Outside the shop the
// stock three-slot record always carries Bright Shield for events and saves.
// Both Rune Masters resolve the same roster entry via G2_varia_dat(1).
internal static partial class S2RuneMaster
{
    private const int Hero = 1, RightHand = 1, Shield = 13;

    internal static Type[] Patches => new[] { typeof(Shop), typeof(Payment), typeof(Lock), typeof(Compatibility) };

    [ThreadStatic] private static View? _current;

    internal static bool AllowsExchange(int role, int id, int place) =>
        role != Hero || _current == null || _current.Allows(id, place);

    internal static void Reset()
    {
        _current?.Close();
        // Keep a cancelled request distinguishable from vanilla equipment
        // until the next OK or the outstanding delayed payment arrives.
        if (_pending is { } selected) _pending = selected with { Slot = null };
    }

    internal sealed class View
    {
        private readonly Il2CppStructArray<byte> _physical;
        private readonly GSD2.C_VARIA_DAT _hero;
        internal readonly StoryRuneSelection Slot;
        internal readonly Il2CppStructArray<byte> Body;

        internal View(GSD2.C_VARIA_DAT hero, StoryRuneSelection slot)
        {
            Slot = slot;
            _hero = hero;
            _physical = hero.mon_eqp;
            Body = Gsd2NativeData.Bytes(_physical);
            Body[RightHand] = slot.Equipped;
        }

        internal void Open()
        {
            _hero.mon_eqp = Body;
            _current = this;
        }

        internal void Close()
        {
            if (!ReferenceEquals(this, _current)) return;
            _current = null;
            _hero.mon_eqp = _physical;
        }

        internal bool Allows(int id, int place)
        {
            if (id <= 0) return true; // Native availability probe, including empty rows.
            if (Gsd2EquipmentRules.IsStoryRune(id)) return false;
            if (Body[RightHand] == id) return false;
            // Leave the hero's original head and left-hand rules to the game.
            return place != 8 || (StoryRuneSelection.Supports(2, id) && Body[0] != id && Body[2] != id);
        }
    }

    private static View? Prepare()
    {
        if (_current != null || StoryRuneSlots.Field(2) is not { } slot || !OrbInventory.HasStoryRune(2) ||
            GSD2.OldSrcBase.game_work?.chara_data?.c_varia_dat is not { Count: > Hero } roster ||
            roster[Hero] is not { mon_eqp: { Count: 3 } runes } hero || runes[RightHand] != Shield)
            return null;
        return new View(hero, slot);
    }

    // Only these native shop callbacks inspect equipment. Never hold a
    // substitute across a frame, through an event, or on shop exit.
    [HarmonyPatch]
    internal static class Shop
    {
        [HarmonyTargetMethods]
        internal static IEnumerable<MethodBase> Targets()
        {
            // Both IsHazusuOk methods share the same body on the supported build.
            yield return Method(typeof(Town), nameof(Town.IsHazusuOk));
            foreach (var type in new[] { typeof(Town), typeof(Castle) })
            {
                yield return Method(type, nameof(Town.SMPartyWinFunc1));
                yield return Method(type, nameof(Town.SMSoudouFunc1));
                yield return Method(type, nameof(Town.SMSoudouFunc2));
                yield return Method(type, nameof(Town.SMSouchk2));
                yield return Method(type, nameof(Town.SMSoudaredouOk));
                yield return Method(type, nameof(Town.SMSoudaredouCom));
                yield return Method(type, nameof(Town.SMDokofuinOpen));
                yield return Method(type, nameof(Town.SMDokofuinOk));
                yield return Method(type, nameof(Town.SMDokofuinCom));
            }
        }

        [HarmonyPrefix]
        internal static void Prefix(GSD2.DOUGUCON __0, MethodBase __originalMethod, out View? __state)
        {
            __state = null;
            try
            {
                __state = Prepare();
                if (__originalMethod.Name is nameof(Town.SMSoudaredouOk) or nameof(Town.SMDokofuinOk))
                {
                    // The OK action may run nested inside a preview callback.
                    // A different selection supersedes a cancelled confirmation.
                    _pending = null;
                    if ((__state ?? _current) is { } preview)
                        _pending = Selection.Capture(__0, preview, __originalMethod.Name == nameof(Town.SMDokofuinOk));
                }
                __state?.Open();
            }
            catch (Exception e)
            {
                __state?.Close();
                UnifiedPlugin.HostLog.LogWarning("Rune Master preview unavailable. " + e.Message);
            }
        }

        [HarmonyFinalizer] internal static void Finalizer(View? __state) => __state?.Close();
    }

    private static MethodBase Method(Type type, string name) =>
        AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);

    [HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_eqp_chk))]
    internal static class Lock
    {
        // Place 7 normally blocks both a fixed right hand and the Bright
        // Shield event flag. Neither applies to the separate shop hand.
        // Retain the final character-availability test (G2_eqp_chk + 0x1e7).
        [HarmonyPostfix]
        internal static void Postfix(int __0, int __1, ref int __result)
        {
            if (_current != null && __0 == Hero && __1 == 7 && __result != 0 &&
                GSD2.G2_SYS.G2_cha_flag(2, Hero) != 0)
                __result = 0;
        }
    }

    [HarmonyPatch(typeof(GSD2.G2_SYS), nameof(GSD2.G2_SYS.G2_embl_seigen))]
    internal static class Compatibility
    {
        // Unlike G2_eqp_chk the eligibility path uses 1-based positions.
        // Apply the separate hand's spell and duplicate rules in either mode.
        [HarmonyPostfix]
        internal static void Postfix(int __1, int __2, int __3, ref int __result)
        {
            if (__3 is >= 7 and <= 9 && __result >= 0 && !AllowsExchange(__1, __2, __3)) __result = -1;
        }
    }
}
