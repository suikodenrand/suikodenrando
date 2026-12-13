extern alias GSD1;

using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    partial void ChallengeKeeper(int stars, GSD1.Event_c driver) =>
        SealGuardians.Request(this, driver, stars, null);

    internal bool FortressDefeated { get; private set; }

    internal void ChallengeFortress(GSD1.Event_c driver) =>
        SealGuardians.Request(this, driver, Seals.FortressSeal, null, fortress: true);

    internal void WinFortress()
    {
        if (FortressDefeated) return;
        FortressDefeated = true;
        if (Seals.FortressSeal is > 0 and var stars) WinSeal(stars, null);
        else Notify("The guardian of the Pirates' Fortress has fallen.");
    }

    internal void WinSeal(int stars, TreasureChest? chest)
    {
        if (LiberationSealPlan.Has(SealMask, stars)) return;
        string receipt;
        bool arrows = false;
        if (chest is not null)
        {
            var flags = GSD1.OldSrcBase.game_work?.tmpEventFlagS;
            if (flags == null || chest.FlagIndex >= flags.Count) return;
            var rewards = Seals.Rewards(Runtime.TreasureActive ? Runtime.TreasureProfile : null);
            string? contents = rewards.PartyItems(chest);
            if (contents == null) return;
            receipt = ToranDialogueText.Pickup(contents);
            arrows = rewards.HasArrows(chest);
            flags[chest.FlagIndex] |= chest.FlagMask;
            ToranDiscoveryChest.CreditKeyChest(this, chest);
        }
        else receipt = ToranDialogueText.Seal(stars, "keeper");
        _sealProgress |= 1 << (stars - 1);
        Notify(receipt, arrows: arrows);
        if (GSD1.OldSrcBase.game_work is { } game) SyncSoulEater(game, announce: true);
    }
}

internal static partial class ToranDiscoveryBattles
{
    static partial void IdentifyWorld(AvatarRuntime campaign, GSD1.BATTLE_DATA owner, ref bool modern, ref int stars)
    {
        modern = campaign.Discovery?.Seals.Guarded == true;
        if (modern) stars = SealGuardians.Stars(owner);
    }
}

// Loan a single formation to the event interpreter. Never modify an element
// of the map's original bank array, including in rooms with their own boss.
internal static class SealGuardians
{
    private sealed class Attempt(ToranCampaign run, int style, TreasureChest? chest,
        GSD1.MAP room, GSD1.VIL_BATTLE_SO bank, int rgb, bool fortress)
    {
        internal readonly ToranCampaign Run = run;
        internal readonly int Style = style;
        internal readonly bool Fortress = fortress;
        internal readonly TreasureChest? Chest = chest;
        internal readonly GSD1.MAP Room = room;
        internal readonly GSD1.VIL_BATTLE_SO Bank = bank;
        internal readonly int Rgb = rgb;
        internal readonly double Started = Time.realtimeSinceStartupAsDouble;
        internal readonly Il2CppReferenceArray<GSD1.VIL_BATTLE_SO>? Original = room.opd_ext_patch;
        internal readonly Il2CppReferenceArray<GSD1.VIL_BATTLE_SO> Temporary = new(1);
        internal readonly IntPtr PreviousOwner = GSD1.OldSrcBase.game_work?.battle_data?.Pointer ?? IntPtr.Zero;
        internal IntPtr Owner;
        internal bool Restored, TintFailed;

        internal void Restore()
        {
            if (Restored) return;
            if (Room.opd_ext_patch?.Pointer == Temporary.Pointer) Room.opd_ext_patch = Original;
            Restored = true;
        }
    }

    private static readonly Dictionary<string, AsyncOperationHandle<GSD1.VIL_BATTLE_SO>> Assets = new();
    private static ToranCampaign? _run;
    private static Attempt? _pending;

    internal static void Close()
    {
        Reset();
        foreach (var handle in Assets.Values)
            if (handle.IsValid()) Addressables.Release<GSD1.VIL_BATTLE_SO>(handle);
        Assets.Clear();
        _run = null;
    }

    private static void Reset()
    {
        var previous = _pending;
        _pending = null;
        previous?.Restore();
    }

    internal static void Update()
    {
        var run = ToranCampaign.Current is { Seals.Guarded: true } current ? current : null;
        try
        {
            if (!ReferenceEquals(run, _run))
            {
                Close();
                if (run == null || !run.Runtime.IsActive) return;
                _run = run;
                for (int i = 1; i <= 7; i++)
                {
                    var bank = ToranEncounterPlan.Guardian(run.Runtime.CampaignSeed, i, run.Runtime.CampaignRules.ExpandedBossPool).Bank;
                    if (!Assets.ContainsKey(bank)) Load(bank);
                }
            }
            if (_pending is { } a && (a.Owner == IntPtr.Zero
                ? Time.realtimeSinceStartupAsDouble - a.Started > 25
                : GSD1.OldSrcBase.game_work?.battle_data?.Pointer != a.Owner)) Reset();
        }
        catch (Exception e) { run?.Runtime.Trace("Seal guardian preparation failed: " + e.Message); }
    }

    private static void Load(string bank) =>
        Assets[bank] = Addressables.LoadAssetAsync<GSD1.VIL_BATTLE_SO>((Il2CppSystem.String)("gsd1-classic-battle-" + bank));

    internal static void Request(ToranCampaign run, GSD1.Event_c driver, int stars, TreasureChest? chest, bool fortress = false)
    {
        // Stop the original chest's SETFLAG before it can grant anything.
        driver.eventComTMP = new(new byte[] { 253 });
        if (_pending != null || !run.Runtime.IsActive ||
            (fortress ? run.FortressDefeated : LiberationSealPlan.Has(run.SealMask, stars))) return;
        try
        {
            int style = fortress ? ToranEncounterPlan.FortressStyle(run.Runtime.CampaignSeed, stars) : stars;
            bool expanded = run.Runtime.CampaignRules.ExpandedBossPool;
            var guardian = fortress
                ? ToranEncounterPlan.FortressGuardian(run.Runtime.CampaignSeed, stars, expanded)
                : ToranEncounterPlan.Guardian(run.Runtime.CampaignSeed, style, expanded);
            if (!ReferenceEquals(_run, run) || GSD1.OldSrcBase.global_work?.village_c?.mapVillage is not { } room)
            {
                run.Notify("The guardian is waking. Try again in a moment.");
                return;
            }
            if (expanded && Assets.TryGetValue(guardian.Bank, out var planned) && planned.IsValid() && planned.IsDone &&
                (planned.Status != AsyncOperationStatus.Succeeded || planned.Result is not { } candidate ||
                 candidate.id != guardian.Bank || !ToranDiscoveryBattles.CompatibleBossBank(candidate, 0)))
            {
                guardian = ToranEncounterPlan.Guardian(run.Runtime.CampaignSeed, style);
                run.Runtime.Trace("Expanded guardian unavailable; using the original pool.");
            }
            if (!Assets.TryGetValue(guardian.Bank, out var handle) || !handle.IsValid() ||
                handle.IsDone && handle.Status != AsyncOperationStatus.Succeeded)
            {
                if (handle != null && handle.IsValid()) Addressables.Release<GSD1.VIL_BATTLE_SO>(handle);
                Load(guardian.Bank);
                run.Notify("The guardian is waking. Try again in a moment.");
                return;
            }
            if (!handle.IsDone || handle.Result is not { } bank || bank.id != guardian.Bank ||
                bank.monster_party is not { Count: > 0 } parties || parties[0]?.monster_kazu != 1)
            {
                run.Notify("The guardian is waking. Try again in a moment.");
                return;
            }
            if (expanded && !ToranDiscoveryBattles.CompatibleBossBank(bank, 0))
            {
                // Even a fallback must pass the native solo-formation contract.
                run.Notify("The guardian is still here. Try again.");
                return;
            }
            var attempt = new Attempt(run, style, chest, room, bank, guardian.Rgb, fortress);
            attempt.Temporary[0] = bank;
            _pending = attempt;
            room.opd_ext_patch = attempt.Temporary;
            driver.eventComTMP = new(new byte[] { 71, 0, 253 });
            string site = fortress ? LiberationSealPlan.FortressName : $"Seal {stars}";
            run.Runtime.Trace($"{site} challenged: {guardian.Color} {guardian.Bank}.");
        }
        catch (Exception e)
        {
            Reset();
            run.Runtime.Trace("Guardian dispatch failed: " + e.Message);
            run.Notify("The guardian is still here. Try again.");
        }
    }

    internal static int Stars(GSD1.BATTLE_DATA owner) =>
        _pending is { } a && a.Owner == owner.Pointer && ReferenceEquals(a.Run, ToranCampaign.Current) &&
        ToranDiscoveryBattles.OriginalGround(owner)?.Pointer == a.Bank.Pointer ? a.Style : 0;

    internal static void GuardChest(GSD1.Event_c __instance)
    {
        if (__instance.eventComTMPindex != 0 || ToranCampaign.Current is not { Seals.Guarded: true } run ||
            !run.Runtime.IsActive || __instance.eventWK is not { flag1: 32, eventPut: { Count: >= 5 } put } ||
            put[0] != 8 || put[3] != 6 || put[4] != 0) return;
        foreach (var (bank, mask, stars) in run.Seals.Chests)
            if (put[1] == bank && put[2] == mask &&
                S1TreasureCatalog.TryGetChest(bank, mask, out var chest) &&
                ToranDiscoveryChest.BytesMatch(__instance.eventComTMP, chest.Script))
            {
                Request(run, __instance, stars, chest);
                return;
            }
    }

    internal static void Begin()
    {
        if (_pending is not { } a || a.Owner != IntPtr.Zero) return;
        a.Restore();
        if (!ReferenceEquals(a.Run, ToranCampaign.Current) ||
            GSD1.OldSrcBase.game_work?.battle_data is not { } owner ||
            a.PreviousOwner == owner.Pointer ||
            ToranDiscoveryBattles.OriginalGround(owner)?.Pointer != a.Bank.Pointer)
        {
            Reset();
            return;
        }
        a.Owner = owner.Pointer;
    }

    internal static void Palette()
    {
        if (_pending is null)
        {
            ToranDiscoveryBattles.DrawEnemyColors();
            return;
        }
        if (_pending is not { TintFailed: false } a || a.Owner == IntPtr.Zero) return;
        try
        {
            if (GSD1.OldSrcBase.game_work?.battle_data is not { } owner || owner.Pointer != a.Owner ||
                GSD1.BattleBase.battle_work?.b_chara is not { } actors ||
                a.Bank.monster_data[ToranEncounterPlan.BossActorCode(a.Bank.id) - 1].opd_data is not { } art) return;
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i]?.anime_sp is not { } sprite || sprite.opd_data?.Pointer != art.Pointer ||
                    sprite.opd_sprite is not { } view) continue;
                view.SetColor(ToranDiscoveryBattles.Tint(sprite.color, a.Rgb));
            }
        }
        catch (Exception e)
        {
            a.TintFailed = true;
            a.Run.Runtime.Trace("Guardian tint unavailable: " + e.Message);
        }
    }

    internal static void Reward()
    {
        if (_pending is not { } a || GSD1.OldSrcBase.game_work?.battle_data is not { } owner ||
            Stars(owner) == 0 || !LiberationEncounters.DefeatedAll()) return;
        if (a.Fortress) a.Run.WinFortress();
        else a.Run.WinSeal(a.Style, a.Chest);
    }

    internal static void End() => Reset();
}

[HarmonyPatch(typeof(GSD1.Event_c), nameof(GSD1.Event_c.GoEventCommand))]
internal static class ToranDiscoveryGuardianGuardChest
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GSD1.Event_c __instance) => SealGuardians.GuardChest(__instance);
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle))]
internal static class ToranDiscoveryGuardianBegin
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix() => SealGuardians.Begin();
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_draw))]
internal static class ToranDiscoveryGuardianPalette
{
    [HarmonyPostfix]
    private static void Postfix() => SealGuardians.Palette();
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.calc_exp))]
internal static class ToranDiscoveryGuardianReward
{
    [HarmonyPostfix]
    private static void Postfix() => SealGuardians.Reward();
}

[HarmonyPatch(typeof(GSD1.BattleBase), nameof(GSD1.BattleBase.battle_end_free))]
internal static class ToranDiscoveryGuardianEnd
{
    [HarmonyPrefix]
    private static void Prefix() => SealGuardians.End();
}
