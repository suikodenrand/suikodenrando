extern alias GSD1;

using System;
using System.Linq;
using HarmonyLib;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.set_party_money))]
internal static class ToranDiscoveryExperienceChest
{
    [HarmonyPrefix]
    internal static bool Prefix(GSD1.Event_c __instance)
    {
        if (__instance.eventComTMPindex != 3 || ToranCampaign.Current is not { } run || !ToranOpenParty.Enabled(run) ||
            run.Runtime is not { TreasureActive: true, TreasureProfile: { } profile } ||
            __instance.eventWK is not { flag1: 32, eventPut: { Count: 9 } put } ||
            !ToranDiscoveryChest.BytesMatch(__instance.eventComTMP, ToranPayoutScript.Experience)) return true;
        byte bank = put[1], mask = put[2];
        var site = OpenWorldPayoutChest.All.FirstOrDefault(c => c.FlagIndex == bank && c.FlagMask == mask);
        if (site == null || !site.IsExperience(profile.Seed) ||
            !ToranDiscoveryChest.BytesMatch(put, new byte[] { 8, bank, mask, 6, 0, 6, 6, 6, 6 })) return true;

        // Skip the zero-value EVENTGET and finish at COMMANDEND. The native
        // collection bit also protects the alternate layout and saved re-entry.
        __instance.eventComTMPindex = 7;
        if (GSD1.OldSrcBase.game_work?.tmpEventFlagS is not { } flags || bank >= flags.Count ||
            (flags[bank] & mask) != 0) return false;
        int amount = site.Reward(profile.Seed);
        flags[bank] |= mask;
        try
        {
            Award(amount);
        }
        catch (AvatarShuffleRollbackException error)
        {
            // Unverified partial growth must never be saved or retried.
            run.Runtime.Fail("Could not restore party XP after opening a chest: " + error.Message);
            return false;
        }
        catch (Exception error)
        {
            flags[bank] &= (byte)~mask;
            run.Runtime.Trace($"XP chest {bank}/{mask} left unopened: {error}");
            run.Notify("No XP awarded. Try opening the chest again with a living fighter below level 99.");
            return false;
        }
        run.Runtime.Trace($"TREASURE chest={bank}/{mask}; XP per living fighter={amount}");
        run.Notify($"Each living party member earned {amount:N0} XP (level 99 maximum).");
        return false;
    }

    private static void Award(int amount)
    {
        // The save owns growth by role, including Tir. Displayed donor IDs and
        // resident slots can differ from the active formation.
        int[] active = ToranOpenParty.ActiveRoles();
        var bases = active.Distinct().Where(role => !ToranOpenParty.IsLost(role))
            .ToDictionary(role => role, AvatarNativeData.FindBase);
        var roles = bases.Where(p => p.Value.hp > 0 && p.Value.level < 99).Select(p => p.Key).ToArray();
        if (roles.Length == 0) throw new InvalidOperationException("No eligible fighter.");
        var result = AvatarShuffleTransaction.Execute<GSD1.PLAYER_BASE>(roles,
            role => AvatarNativeData.CloneBase(bases[role]),
            (role, _) =>
            {
                var fighter = bases[role];
                int total = fighter.exp + amount;
                int levels = Math.Min(total / 1000, 99 - fighter.level);
                for (int i = 0; i < levels; i++)
                {
                    fighter.exp = 0;
                    GSD1.BattleBase.g1_level_up(fighter);
                }
                // As in battle, keep spent spell charges and call native
                // growth once per level. Excess XP at the level cap is lost.
                fighter.exp = (ushort)(fighter.level == 99 ? 0 : total % 1000);
            },
            (role, before, after) => after.chara_no == role &&
                after.level == Math.Min(99, before.level + (before.exp + amount) / 1000) &&
                after.exp == (after.level == 99 ? 0 : (before.exp + amount) % 1000),
            (role, before) => AvatarNativeData.CopyBase(before, bases[role]),
            (left, right) => AvatarNativeData.Fingerprint(left) == AvatarNativeData.Fingerprint(right),
            () => active.SequenceEqual(ToranOpenParty.ActiveRoles()));
        if (!result.Committed)
            throw new InvalidOperationException("XP chest grant failed at " + result.FailureStage, result.Failure);
    }
}
