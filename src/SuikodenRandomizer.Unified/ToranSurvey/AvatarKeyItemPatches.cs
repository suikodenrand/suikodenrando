extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Core.Treasure;

namespace SuikodenRandomizer.AvatarPlugin;

// Check the untouched native command before the ordinary shuffle substitutes its
// inventory operand. Stock chests set a saved collection bit and play the open
// sound before ITEM. Some layouts defer writing the bit until the receipt.
[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.eventItem))]
internal static class AvatarKeyItemChest
{
    internal sealed record Claim(TreasureChest Chest);

    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    internal static bool Prefix(GSD1.Event_c __instance, out Claim? __state)
    {
        __state = null;
        var run = ToranCampaign.Current;
        if (run?.Liberation is not null) return true;
        var treasure = AvatarRuntime.Current is { TreasureActive: true } runtime ? runtime.TreasureProfile : null;
        if (run == null && treasure == null) return true;
        if (__instance.eventWK is not { flag1: 0x20, eventPut: { Count: >= 5 } put } ||
            put[0] != 8 || put[3] != 6 || put[4] != 0 ||
            !S1TreasureCatalog.TryGetChest(put[1], put[2], out var chest) || chest.ItemOperandOffset != __instance.eventComTMPindex ||
            !ToranDiscoveryChest.BytesMatch(__instance.eventComTMP, chest.Script)) return true;

        if (run == null)
        {
            // Story campaigns keep their existing treasure shuffle and grant rules.
            if (treasure != null && AvatarKeyItems.HasExtra(chest)) __state = new(chest);
            return true;
        }

        var rewards = run.Seals.Rewards(treasure);
        if (rewards.PartyItems(chest) is not string contents ||
            GSD1.OldSrcBase.game_work?.tmpEventFlagS is not { } flags || chest.FlagIndex >= flags.Count)
            return true;

        // This replaces both ITEM <inventory id> and ITEM 255 (its stock receipt).
        // Resume at COMMANDEND, skipping the full-bag branch. Do not edit the
        // native command array or leave an uninitialized inventory item for the UI.
        int end = chest.ItemOperandOffset + 14;
        if (end >= chest.Script.Count || chest.Script[end] != 0xfd) return true;
        if (run.Seals.Guarded)
            foreach (var (bank, mask, stars) in run.Seals.Chests)
                if (chest.FlagIndex == bank && chest.FlagMask == mask)
                {
                    // If another interpreter bypassed the command hook, leave this chest claimable.
                    if (!SuikodenRandomizer.Core.Discovery.LiberationSealPlan.Has(run.SealMask, stars))
                    {
                        flags[bank] &= (byte)~mask;
                        run.Notify("The guardian is still here. Try the chest again.");
                    }
                    __instance.eventComTMPindex = end;
                    return false;
                }
        flags[chest.FlagIndex] |= chest.FlagMask;
        __instance.eventKettei = 1;
        __instance.eventComTMPindex = end;
        ToranDiscoveryChest.CreditKeyChest(run, chest);
        run.Runtime.Trace($"TREASURE chest={chest.LocationId}; party reward={contents}");
        run.Notify(SuikodenRandomizer.Core.Discovery.SealJourney.Purpose(contents) != null
            ? SuikodenRandomizer.Core.Discovery.SealJourney.Pickup(contents) : ToranDialogueText.Pickup(contents),
            arrows: rewards.HasArrows(chest));
        if (!run.Seals.Guarded && GSD1.OldSrcBase.game_work is { } game) run.SyncSoulEater(game, announce: true);
        return false;
    }

    [HarmonyPostfix]
    internal static void Postfix(GSD1.Event_c __instance, Claim? __state, bool __runOriginal)
    {
        if (!__runOriginal || __state is not { } claim || ToranCampaign.Current != null) return;
        if (__instance.eventKettei == 0 && GSD1.OldSrcBase.game_work?.tmpEventFlagS is { } flags &&
            claim.Chest.FlagIndex < flags.Count)
            flags[claim.Chest.FlagIndex] &= (byte)~claim.Chest.FlagMask;
    }
}
