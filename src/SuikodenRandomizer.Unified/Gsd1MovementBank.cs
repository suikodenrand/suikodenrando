using System;
using System.Collections.Generic;
using UnityEngine;
using Row = global::OPD_DATA.AnimeTable;
using Pattern = global::OPD_DATA.PatternTable;

namespace SuikodenRandomizer.Unified;

// Native playerMoveBase3 tests the active OPD's row count for all four
// diagonals. Give it the original eight-row layout without changing input,
// collision, character speed or a shared field asset.
internal sealed class Gsd1MovementBank
{
    // A map can keep its native anime sprites past the campaign boundary.
    // Never share a view across villages with independent teardown.
    private static readonly Dictionary<(IntPtr Village, IntPtr Source, IntPtr Atlas, IntPtr Normal),
        Gsd1MovementBank> Banks = new();
    internal global::OPD_DATA Source { get; }
    internal global::OPD_DATA View { get; }
    private readonly int _count;

    private Gsd1MovementBank(global::OPD_DATA source, global::OPD_DATA view, int count)
    {
        Source = source;
        View = view;
        _count = count;
    }

    internal bool Ready => Source.atlas is { } atlas && atlas.Pointer != IntPtr.Zero &&
        View.atlas?.Pointer == atlas.Pointer && View.normal_atlas?.Pointer == Source.normal_atlas?.Pointer &&
        View.anime_kazu == 8 && View.anime_table?.Count == 8 &&
        View.pattern_kazu == _count && View.pattern_table?.Count == _count;

    internal static Gsd1MovementBank FindOrCreate(IntPtr village, global::OPD_DATA source, IntPtr other, bool dash)
    {
        int rows = dash ? 8 : 4, poses = dash ? 48 : 12;
        if (source.Pointer == IntPtr.Zero || source.path != "person" || string.IsNullOrEmpty(source.id) ||
            (dash ? source.id != "shu_field_01" : !source.id.EndsWith("_field_00", StringComparison.Ordinal)) ||
            source.anime_kazu != rows || source.pattern_kazu != poses || source.anime_table?.Count != rows ||
            source.pattern_table?.Count != poses || source.atlas is not { } atlas || atlas.Pointer == IntPtr.Zero)
            throw new InvalidOperationException("Unsupported S1 field bank.");
        var key = (village, source.Pointer, atlas.Pointer, source.normal_atlas?.Pointer ?? IntPtr.Zero);
        if (Banks.TryGetValue(key, out var cached))
        {
            if (!cached.Ready) throw new InvalidOperationException("Stale S1 field view.");
            return cached;
        }
        var animations = new Il2CppSystem.Collections.Generic.List<Row>();
        var patterns = new Il2CppSystem.Collections.Generic.List<Pattern>();
        for (int i = 0; i < rows; i++)
            animations.Add(CopyRow(source.anime_table[i], i, dash));
        for (int i = 0; i < poses; i++)
            patterns.Add(CopyPattern(source.pattern_table[i], dash));
        if (!dash)
        {
            // shu_field_00 leaves P12 outside its timers. P13–24 get distinct
            // numbers, with real donor side steps underneath as a safe fallback.
            patterns.Add(CopyPattern(source.pattern_table[11], false));
            for (int i = 0; i < 12; i++) patterns.Add(CopyPattern(source.pattern_table[6 + i % 6], false));
            for (int i = 4; i < 8; i++) animations.Add(CopyRow(source.anime_table[2 + i % 2], i, false));
        }
        var view = ScriptableObject.CreateInstance<global::OPD_DATA>();
        if (view is null || view.Pointer == IntPtr.Zero || source.Pointer == view.Pointer || other == view.Pointer)
            throw new InvalidOperationException("S1 movement view is not detached.");
        foreach (var existing in Banks.Values)
            if (view.Pointer == existing.Source.Pointer || view.Pointer == existing.View.Pointer)
                throw new InvalidOperationException("S1 movement view is already in use.");
        try
        {
            // OnDestroy clears both dictionaries. No shared caches, even for
            // mirrored sprites which refer to the same named atlas entries.
            view.sprites = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
            view.normal_sprites = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
            view.id = source.id;
            view.path = source.path;
            view.name = source.name;
            view.atlas = atlas;
            view.normal_atlas = source.normal_atlas;
            view.anime_table = animations;
            view.anime_kazu = animations.Count;
            view.pattern_table = patterns;
            view.pattern_kazu = patterns.Count;
            view.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            var bank = new Gsd1MovementBank(source, view, dash ? 48 : 25);
            if (!bank.Ready || view.sprites.Pointer == source.sprites?.Pointer ||
                view.normal_sprites.Pointer == source.normal_sprites?.Pointer)
                throw new InvalidOperationException("S1 movement view readback failed.");
            Banks.Add(key, bank);
            return bank;
        }
        catch
        {
            // A failed initialization must never destroy or clear a native bank.
            view.sprites = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
            view.normal_sprites = new Il2CppSystem.Collections.Generic.Dictionary<string, Sprite>();
            UnityEngine.Object.Destroy(view);
            throw;
        }
    }

    internal static void Release(IntPtr village)
    {
        // freeHumanAnime has dropped all three references in both player
        // groups. Only discard our own views. The native loader owns the
        // original dash bank and has already unloaded its address.
        foreach (var pair in Banks)
        {
            if (pair.Key.Village != village) continue;
            Banks.Remove(pair.Key);
            try { UnityEngine.Object.Destroy(pair.Value.View); }
            catch (Exception) { /* Never disrupt native map teardown. */ }
        }
    }

    private static Row CopyRow(Row row, int direction, bool dash)
    {
        byte length = (byte)(dash ? 6 : 4);
        bool diagonal = !dash && direction >= 4;
        if (row is null || row.timer_kazu != length || row.timer_table?.Count != length)
            throw new InvalidOperationException("Incomplete S1 player timing row.");
        var timers = new Il2CppSystem.Collections.Generic.List<Row.Timer>();
        for (int i = 0; i < length; i++)
        {
            var original = row.timer_table[i];
            int phase = !dash && i == 3 ? 1 : i;
            int facing = diagonal ? 2 + direction % 2 : direction;
            if (original is null || original.pattern_no != facing * (dash ? 6 : 3) + phase ||
                (dash ? original.timer != 5 : original.timer is < 8 or > 13))
                throw new InvalidOperationException("Unknown S1 player step.");
            timers.Add(new Row.Timer
            {
                pattern_no = diagonal ? 13 + (direction - 4) * 3 + phase : original.pattern_no,
                timer = diagonal ? (byte)8 : original.timer
            });
        }
        return new Row
        {
            timer_kazu = length,
            timer_table = timers,
            abe_flg = row.abe_flg,
            timer_flg = row.timer_flg,
            loop_flg = row.loop_flg
        };
    }

    private static Pattern CopyPattern(Pattern original, bool dash)
    {
        if (original is null || original.atari_data?.Count != 0 || original.obj_table?.Count != 1 ||
            original.obj_table[0] is not { } part || string.IsNullOrEmpty(part.sprite_name) ||
            (!dash && (part.size_x != 24 || part.size_y != 48 || part.offset_x != 0 || part.offset_y != 0)))
            throw new InvalidOperationException("Unknown S1 player geometry.");
        var objects = new Il2CppSystem.Collections.Generic.List<Pattern.Obj>();
        objects.Add(new Pattern.Obj
        {
            flag = part.flag,
            offset_x = part.offset_x,
            offset_y = part.offset_y,
            size_x = part.size_x,
            size_y = part.size_y,
            u = part.u,
            v = part.v,
            sprite_name = part.sprite_name,
            tmp_sprite_name = part.tmp_sprite_name,
            overwriteBlendMode = part.overwriteBlendMode,
            shadow_y = part.shadow_y
        });
        return new Pattern
        {
            flag = original.flag,
            center_x = original.center_x,
            center_y = original.center_y,
            size_x = original.size_x,
            size_y = original.size_y,
            padding0 = original.padding0,
            padding1 = original.padding1,
            isOverriteBlendMode = original.isOverriteBlendMode,
            atari_data = new Il2CppSystem.Collections.Generic.List<int>(),
            obj_table = objects
        };
    }
}
