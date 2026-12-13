extern alias GSD1;

using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.AvatarPlugin;

// Keep native recruitment and protect the chosen party from scripted removals and fixed leveling.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventCommandFunction))]
internal static class ToranDiscoveryStoryParty
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance, GSD1.EVENT_COMMAND __0, out ToranDiscoveryRecruit.Grant? __state)
    {
        __state = null;
        if (__0 is not (GSD1.EVENT_COMMAND.PADD or GSD1.EVENT_COMMAND.PDEL or GSD1.EVENT_COMMAND.PADDGM or
            GSD1.EVENT_COMMAND.EVENTLV) ||
            ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run)) return true;
        var script = __instance.eventComTMP;
        int operand = __instance.eventComTMPindex;
        // GoEventCommand has consumed the opcode and called its regular dispatch.
        // A native callback can also call the dispatcher directly or rewrite a
        // command. Only consume bytecode at a matching original instruction.
        if (script is null || operand <= 0 || operand >= script.Count || script[operand - 1] != (byte)__0) return true;
        byte first = script[operand];
        if (__0 == GSD1.EVENT_COMMAND.EVENTLV)
        {
            // Modes 0-2 give one story role fixed or Tir-relative levels. Modes 3-4 are party XP.
            if (!run.Options.LevelOneStart || first > 2 || script.Count - operand <= 3) return true;
            int role = script[operand + 1];
            if (role != CombatCatalog.TirId && !CombatCatalog.IsNormalCombat(role)) return true;
            __instance.eventComTMPindex = operand + 3;
            return false;
        }
        bool extended = __0 switch
        {
            GSD1.EVENT_COMMAND.PADD => first == 0xff,
            GSD1.EVENT_COMMAND.PDEL => first is 0xfc or 0xfe,
            _ => false
        };
        int next = operand + (extended ? 2 : 1);
        if (next >= script.Count) return true;
        if (__0 == GSD1.EVENT_COMMAND.PADD)
        {
            var local = GSD1.OldSrcBase.global_work?.village_c?.mapVillage?.party_member_id;
            int role = extended ? script[operand + 1] : local != null && first < local.Count ? local[first] : -1;
            if (ToranDiscoveryAutomaticRecruits.IsRelocated(role) && !ToranOpenParty.IsRecruited(run, role))
            {
                __instance.eventComTMPindex = next;
                return false;
            }
            if (CombatCatalog.IsNormalCombat(role) && !ToranOpenParty.IsLost(role))
            {
                __state = new(run, role, -1);
                var party = GSD1.OldSrcBase.game_work?.party_data;
                if (party is null || (party.player_kazu < 6 && !ToranOpenParty.ActiveRoles().Contains(role)))
                    return true;
                // Native PADD sets these bits before loading a resident. A full
                // formation can keep the new fighter in reserve without evicting anyone.
                var flags = GSD1.OldSrcBase.game_work?.member_flag;
                if (flags != null && role < flags.Count) flags[role] |= 9;
            }
        }
        __instance.eventComTMPindex = next;
        return false;
    }

    [HarmonyPostfix]
    internal static void Postfix(ToranDiscoveryRecruit.Grant? __state) => ToranDiscoveryRecruit.Postfix(__state);
}
