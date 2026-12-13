extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal byte SoulLevel { get; private set; }
    private ushort _originalSpellCount;
    private IntPtr _soulDefinition;

    // The native story's level-up command increments table[1].mahou_kazu.
    // The save manager round-trips that same value. PLAYER_MONSYO.monsyo_level
    // is a different field and does not unlock these spells.
    internal void SyncSoulEater(GSD1.GAME_WORK game, bool announce = false)
    {
        if (Liberation != null || !ToranOpenParty.Enabled(this)) return;
        var definition = GSD1.G_monsyo_c_data.monsyo_data_table?[ViktorCheckpointData.SoulEaterRune];
        if (definition == null || definition.magic is not { Count: >= 5 })
            throw new InvalidOperationException("Soul Eater spell data is unavailable.");

        var rank = SealSoulEater.Rank(LiberationSealPlan.Count(SealMaskFor(game)));
        var previous = SoulLevel == 0 ? definition.mahou_kazu : SoulLevel;
        GSD1.PLAYER_BASE? tir = null;
        var records = game.player_base;
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i] is not { chara_no: CombatCatalog.TirId } hero) continue;
            tir = hero;
            break;
        }
        if (tir?.monsyo_data is not { monsyo_id: ViktorCheckpointData.SoulEaterRune } ||
            tir.magic_point is not { Count: >= 5 } points)
            throw new InvalidOperationException("Tir's Soul Eater or spell charges are unavailable.");

        if (SoulLevel == 0)
        {
            _soulDefinition = definition.Pointer;
            _originalSpellCount = definition.mahou_kazu;
        }
        for (int slot = previous + 1; slot <= rank; slot++)
            points[slot] = SealSoulEater.Charges(points[slot], slot, previous, rank);
        definition.mahou_kazu = rank;
        SoulLevel = rank;
        if (announce && previous < rank)
            Notify("Soul Eater reached Level " + rank + ".?Tir learned " + SealSoulEater.Spells[rank - 1].Spell + "!");
    }

    internal void ReleaseSoulEater()
    {
        if (SoulLevel == 0) return;
        var definition = GSD1.G_monsyo_c_data.monsyo_data_table?[ViktorCheckpointData.SoulEaterRune];
        if (definition?.Pointer == _soulDefinition && definition.mahou_kazu == SoulLevel)
            definition.mahou_kazu = _originalSpellCount;
        SoulLevel = 0;
    }
}

// BattleBase checks a temporary PLAYER_BASE built with just the caster's
// magic stat. Give that calculation the same minimum as a full rest, without
// changing the caster, another character's spells, or the shared MP table.
[HarmonyPatch(typeof(GSD1.BattleBase), "make_magic_window")]
internal static class ToranDiscoverySoulWindow
{
    [ThreadStatic] internal static byte Preview;

    internal static byte Level(GSD1.PLAYER_BASE? caster) =>
        caster is { chara_no: CombatCatalog.TirId, monsyo_data.monsyo_id: ViktorCheckpointData.SoulEaterRune }
        && ToranCampaign.Current is { Liberation: null } run ? run.SoulLevel : (byte)0;

    [HarmonyPrefix]
    internal static void Prefix(int __0, out byte __state)
    {
        __state = Preview;
        Preview = 0;
        if (ToranCampaign.Current is not { SoulLevel: > 0 }) return;
        var actors = GSD1.BattleBase.battle_work?.p_battle_data;
        if (actors != null && (uint)__0 < actors.Count)
            Preview = Level(actors[__0]?.player_data?.player_base);
    }

    [HarmonyFinalizer]
    internal static void Finalizer(byte __state) => Preview = __state;
}

[HarmonyPatch(typeof(GSD1.G_monsyo_h), nameof(GSD1.G_monsyo_h.calc_magic_point))]
internal static class ToranDiscoverySoulRest
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.PLAYER_BASE __0)
    {
        if (ToranCampaign.Current is not { SoulLevel: > 0 }) return;
        int rank = ToranDiscoverySoulWindow.Preview;
        if (rank == 0) rank = ToranDiscoverySoulWindow.Level(__0);
        if (rank == 0 || __0.magic_point is not { Count: >= 5 } points) return;
        for (int slot = 1; slot <= rank; slot++)
            points[slot] = SealSoulEater.Charges(points[slot], slot, 0, rank);
    }
}

[HarmonyPatch(typeof(GSD1.G_cmd_c), nameof(GSD1.G_cmd_c.create_mp_list))]
internal static class ToranDiscoverySoulStatus
{
    [HarmonyPostfix]
    internal static void Postfix(GSD1.PLAYER_BASE __0, Il2CppStructArray<byte> __result)
    {
        if (ToranCampaign.Current is not { SoulLevel: > 0 } || __result is not { Count: >= 8 }) return;
        int rank = ToranDiscoverySoulWindow.Level(__0);
        // Field menu pairs are [current, maximum]. Never refill the current side here.
        for (int slot = 1; slot <= rank; slot++)
        {
            int max = slot * 2 - 1;
            __result[max] = SealSoulEater.Charges(__result[max], slot, 0, rank);
        }
    }
}
