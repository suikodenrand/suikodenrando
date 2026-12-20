extern alias GSD1;
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace StarsOfDestiny.ShuffleAnimations;

public sealed partial class Plugin
{
    private static void Register(Harmony harmony)
    {
        harmony.CreateClassProcessor(typeof(RoomEnd)).Patch();
        harmony.CreateClassProcessor(typeof(SaveBoundary)).Patch();
        harmony.CreateClassProcessor(typeof(Gone)).Patch();
        harmony.CreateClassProcessor(typeof(Refresh)).Patch();
        harmony.CreateClassProcessor(typeof(Scenery)).Patch();
        Trace.Install(harmony);
    }

    [HarmonyPatch(typeof(GSD1.Village_c), "DeleteTatemonoSprite")]
    private static class RoomEnd
    {
        [HarmonyPrefix]
        private static void Prefix() => Render.ClearRoom("room end");
    }

    [HarmonyPatch(typeof(GSD1.SaveDataManager), "CopySaveDataToGameWork")]
    private static class SaveBoundary
    {
        [HarmonyPrefix]
        private static void Prefix() => Render.ClearRoom("save boundary");
    }

    [HarmonyPatch(typeof(OPDSprite), "OnDestroy")]
    private static class Gone
    {
        [HarmonyPrefix]
        private static void Prefix(OPDSprite __instance)
        {
            try { Render.Destroyed(__instance.Pointer); }
            catch (Exception ex) { Warn(ex); }
        }
    }

    [HarmonyPatch(typeof(GSD1.MapBGManager), "RefleshObject")]
    private static class Refresh
    {
        [HarmonyPostfix]
        private static void Postfix(GSD1.MapBGManager __instance, int __0, bool __2, bool __3, MapEventObjectHD? __result)
        {
            if (!_ready || !__2 || __3 || __0 is not (41 or 42 or >= 52 and <= 56)) return;
            try { if (__result) Render.Refreshed(__instance, __0, __result!); }
            catch (Exception ex) { Warn(ex); }
        }
    }

    [HarmonyPatch(typeof(GSD1.Village_c), "UpdateTatemonoSprite")]
    private static class Scenery
    {
        [HarmonyPostfix]
        private static void Postfix(GSD1.Village_c __instance)
        {
            if (!_ready) return;
            try { Render.Tick(__instance); }
            catch (Exception ex) { Render.ClearRoom("invalid room"); Warn(ex); }
        }
    }

    // Retain identities only while suspended. Animation frames, textures and
    // live scene references must be released when an assignment goes away.
    private sealed class Hold
    {
        internal readonly int Slot, Role, Pattern, Row, Anchor, Donor, Instance;
        internal readonly IntPtr Village, Room, Bank, Owner;
        internal readonly string Binding;
        internal readonly IntPtr[] Targets, Originals;
        internal IntPtr Item;
        internal bool Attached, Failed, Retired;
        internal Hd? Display;
        internal Hold(GSD1.Village_c village, OPDSprite op, int slot, int role, int pattern, string binding, int donor)
        {
            Slot = slot; Role = role; Pattern = pattern; Binding = binding; Donor = donor;
            Row = slot < 52 ? pattern - 2 : pattern;
            Anchor = slot < 52 ? 5 : 0;
            Village = village.Pointer; Room = village.mapVillage.Pointer; Bank = op.data.Pointer;
            Owner = op.Pointer; Instance = op.GetInstanceID();
            Targets = new IntPtr[Anchor + 1]; Originals = new IntPtr[Targets.Length];
            for (int i = 0; i < Targets.Length; i++)
            {
                Targets[i] = op.objList[i].Pointer;
                Originals[i] = op.objList[i].sprite.Pointer;
            }
        }
        internal bool Native(OPDSprite op)
        {
            if (!op || op.GetInstanceID() != Instance || op.Pointer != Owner || op.currentPatternNumber != Pattern ||
                op.data?.Pointer != Bank || op.objList is not { } list || list.Count < Targets.Length) return false;
            for (int i = 0; i < Targets.Length; ++i)
                if (!list[i] || list[i].Pointer != Targets[i]) return false;
            return true;
        }
    }

    private static partial class Render
    {
        private static readonly Dictionary<IntPtr, Hold> Held = new();
        private static readonly List<IntPtr> Lost = new(7);

        private static void Remove(IntPtr key)
        {
            if (Active.Remove(key, out var old)) Restore(old);
        }

        private static void Forget(IntPtr key, string reason)
        {
            if (!Held.Remove(key, out var entry)) return;
            entry.Display?.Release();
            Remove(key);
            Trace.Event(entry, reason);
        }
        internal static void Destroyed(IntPtr key)
        {
            Forget(key, "destroyed");
            Trace.End(key);
        }
        internal static void ClearRoom(string reason)
        {
            try
            {
                foreach (var h in Held.Values)
                {
                    h.Display?.Release();
                    Remove(h.Owner);
                    Trace.Event(h, reason);
                }
            }
            catch (Exception ex) { Warn(ex); }
            finally { Held.Clear(); }
        }
        private static void Suspend()
        {
            if (Held.Count == 0) return;
            string? admitted = _screenSession(out int game);
            foreach (var h in Held.Values)
            {
                // A later return to the same seed must never revive a retired owner.
                if (game != 1 || admitted != h.Binding || _screenActor(1, h.Role) != h.Donor)
                    h.Retired = true;
                h.Display?.Release();
                if (h.Retired) h.Display = null;
                h.Attached = false;
            }
        }
        private static void Capture(OPDSprite op, int n)
        {
            if (n is not (>= 30 and <= 34 or 90 or 91) || op.data is not { } bank || bank.path != "vil") return;
            var (slot, role) = (bank.id, bank.anime_kazu, bank.pattern_kazu, n) switch
            {
                ("va8_map_00_00", 37, 37, 30) => (52, 6),
                ("va8_map_00_00", 37, 37, 34) => (53, 8),
                ("va8_map_00_00", 37, 37, 33) => (54, 1),
                ("va8_map_00_00", 37, 37, 32) => (55, 2),
                ("va8_map_00_00", 37, 37, 31) => (56, 35),
                ("va2_map_00_00", 93, 95, 90) => (41, 12),
                ("va2_map_00_00", 93, 95, 91) => (42, 31),
                _ => (-1, -1)
            };
            if (slot < 0 || Held.Count >= 7 || op.currentPatternNumber != n ||
                GSD1.OldSrcBase.global_work?.village_c is not { } v || !Room(v, slot, bank.Pointer) ||
                _screenSession(out int game) is not { } binding || game != 1) return;
            int donor = _screenActor(1, role);
            if (donor < 0 || donor == role || op.objList is not { } list || list.Count < (slot < 52 ? 6 : 1)) return;
            for (int i = 0; i < (slot < 52 ? 6 : 1); i++)
                if (!list[i] || !list[i].sprite) return;
            Held[op.Pointer] = new Hold(v, op, slot, role, n, binding, donor);
        }

        private static bool Room(GSD1.Village_c v, int slot, IntPtr bank) =>
            v.mapVillage is { } map && map.tatemono_kazu == (slot < 52 ? 41 : 52) &&
            map.opd_table is { Length: > 0 } table && table[0]?.Pointer == bank;

        internal static void Refreshed(GSD1.MapBGManager manager, int slot, MapEventObjectHD hd)
        {
            if (Held.Count == 0 || hd.objID != slot || hd.addObj || !hd.visibleSync || hd.animationSync) return;
            var v = GSD1.OldSrcBase.global_work?.village_c;
            if (v?.bg_manager?.Pointer != manager.Pointer) return;
            foreach (var h in Held.Values)
            {
                if (h.Retired || h.Slot != slot || h.Village != v.Pointer || v.mapVillage?.Pointer != h.Room || h.Failed) continue;
                if (h.Display is { } old && !old.Same(hd))
                {
                    old.Release(); h.Display = null; h.Failed = true;
                    Trace.Event(h, "HD owner changed");
                }
                if (!h.Failed) h.Display ??= Hd.Find(h, hd);
            }
        }

        internal static void Tick(GSD1.Village_c village)
        {
            if (Held.Count == 0) return;
            string? binding = _screenSession(out int game);
            if (binding is null || game != 1 || GSD1.OldSrcBase.global_work?.village_c?.Pointer != village.Pointer)
            {
                ClearRoom("unbound/game"); return;
            }
            var active = _session(out int activeGame);
            var list = village.map_tatemono;
            int count = village.map_tatemono_kazu;
            if (list == null || count < 0 || count > list.Count || (active != null && (activeGame != 1 || active != binding)))
            {
                ClearRoom("invalid map/session"); return;
            }
            Lost.Clear();
            foreach (var h in Held.Values)
            {
                if (h.Retired || h.Binding != binding || h.Village != village.Pointer || village.mapVillage?.Pointer != h.Room ||
                    _screenActor(1, h.Role) != h.Donor || !Room(village, h.Slot, h.Bank))
                {
                    Lost.Add(h.Owner); continue;
                }
                GSD1.TATEMONO? item = null;
                // Extras may move in the list on removal. Match the native id.
                for (int j = count - 1; j >= 0; --j)
                    if (list[j] is { } t && t.id == h.Slot && t.anime_sprite?.opd_sprite?.Pointer == h.Owner)
                    {
                        item = t; break;
                    }
                if (item == null || (h.Item != IntPtr.Zero && h.Item != item.Pointer) ||
                    item.anime_sprite is not { } anim || anim.anime_no != h.Row ||
                    anim.opd_sprite is not { } op || !h.Native(op))
                {
                    Lost.Add(h.Owner); continue;
                }
                h.Item = item.Pointer;
                if (active == null)
                {
                    h.Display?.Release();
                    Remove(h.Owner);
                    if (h.Attached) Trace.Event(h, "suspend");
                    h.Attached = false; continue;
                }
                if (_storyActor(1, h.Role) != h.Donor) { Lost.Add(h.Owner); continue; }
                if (!Active.TryGetValue(h.Owner, out var state))
                {
                    bool clean = true;
                    for (int j = 0; j < h.Originals.Length; j++)
                        if (op.objList[j].sprite?.Pointer != h.Originals[j]) clean = false;
                    if (!clean) { Lost.Add(h.Owner); continue; }
                    ApplyPattern(op, h.Pattern);
                    if (!Active.TryGetValue(h.Owner, out state)) continue;
                    Trace.Event(h, "reapplied");
                }
                h.Attached = true;
                Image? art = null;
                foreach (var part in state)
                {
                    if (part.Target == null) break;
                    if (part.Target.sprite?.Pointer != part.Replacement?.Pointer)
                    {
                        Trace.Event(h, "later OPD writer"); art = null; break;
                    }
                    if (part.Target.Pointer == h.Targets[h.Anchor]) art = part.Art;
                }
                if (art == null) { Lost.Add(h.Owner); continue; }
                if (h.Display != null && !h.Display.Update(h, art))
                {
                    h.Display.Release(); h.Display = null; h.Failed = true;
                }
                Trace.Sample(op, "village");
            }
            foreach (var key in Lost) Forget(key, "ownership lost");
        }
    }
}
