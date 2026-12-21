using System;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Unified;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class AvatarNativeData
    {
        internal static Il2CppStructArray<byte> CloneBytes(Il2CppStructArray<byte> bytes) => new(bytes);
    }
}

internal static class UnrestrictedChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var actor = new PLAYER_DATA { chara_id = 5, soubi_type = 2 };
        actor.player_base.chara_no = 5;
        var menu = G_cmd_c.command_work;
        menu.player_data.Add(actor);
        menu.player_kazu = 1;
        var shield = new BOUGU_DATA { soubi_type = 64, type = 0x800 };
        int answer = 0;
        S1Wearability.Postfix(actor, shield, ref answer);
        check(answer == 64, "Wearer and sex requirements still blocked a shield.");
        answer = 0;
        shield.soubi_type = 0;
        S1Wearability.Postfix(actor, shield, ref answer);
        check(answer == 0, "A non-equipment mask gained a slot.");
        S1ShieldSlots.Prefix(out var restore);
        S1ShieldSlots.Prefix(out var nested);
        S1ShieldSlots.Restore(nested);
        check(actor.soubi_type == (2 | 0x40), "The shield preview lost or changed unrelated armor bits.");
        S1ShieldSlots.Restore(restore);
        check(actor.soubi_type == 2, "Shield menu changed the actor permanently.");
        G_cmd_c.command_work = new();

        var shop = h_monsyo_c.monsyo_work;
        shop.player_data.Add(actor);
        shop.player_kazu = 1;
        shop.fuuin_no = 1;
        shop.step = 1;
        var types = actor.monsyu_type;
        OldSrcBase.sys_work.PadTrig = 0x20;
        S1OrbEligibility.Prefix(out var request);
        check(actor.monsyu_type[0] == 10 && types.All(t => t == 0), "Technique confirmation missed the allowlist.");
        S1OrbEligibility.Restore(request);
        check(ReferenceEquals(actor.monsyu_type, types), "Technique permission persisted past the preview.");
        OldSrcBase.sys_work.PadTrig = 0;
        S1OrbEligibility.Prefix(out var cancel);
        check(cancel.Player == null, "Cancellation changed the character.");
        OldSrcBase.sys_work.PadTrig = 0x20;
        actor.player_base.monsyo_data.monsyo_id = 1;
        S1OrbEligibility.Prefix(out var story);
        check(story.Player == null, "The shop was allowed to replace Soul Eater.");
        actor.chara_id = actor.player_base.chara_no = CombatCatalog.TirId;
        actor.player_base.monsyo_data.monsyo_id = 0;
        S1OrbEligibility.Prefix(out var hero);
        check(hero.Player == null, "Tir's separate shop handler was bypassed.");
        OldSrcBase.sys_work.PadTrig = 0;
        h_monsyo_c.monsyo_work = new();
    }
}
