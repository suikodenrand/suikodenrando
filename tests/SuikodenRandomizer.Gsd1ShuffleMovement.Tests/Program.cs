using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Unified;
using UnityEngine;
using Row = OPD_DATA.AnimeTable;
using Pattern = OPD_DATA.PatternTable;

internal static class Program
{
    private static int _checks;
    private static readonly JsonSerializerOptions Fields = new()
    {
        IncludeFields = true,
        Converters = { new ExportFlag() }
    };

    // The exported isOverriteBlendMode flag uses an integer on disk.
    private sealed class ExportFlag : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType != JsonTokenType.Number ? reader.GetBoolean() : reader.GetInt32() switch
            {
                0 => false,
                1 => true,
                _ => throw new JsonException("Unsupported OPD flag.")
            };
        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) =>
            writer.WriteBooleanValue(value);
    }

    private static void Check(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
        _checks++;
    }

    private static OPD_DATA NewBank(bool dash, byte speed = 9)
    {
        var data = new OPD_DATA
        {
            id = dash ? "shu_field_01" : "test_field_00",
            path = "person",
            atlas = new(),
            normal_atlas = new(),
            anime_table = new(),
            anime_kazu = dash ? 8 : 4,
            pattern_table = new(),
            pattern_kazu = dash ? 48 : 12
        };
        data.name = data.id;
        for (int i = 0; i < data.anime_kazu; i++)
        {
            var row = new Row { timer_kazu = dash ? 6 : 4, timer_table = new(), timer_flg = 1, loop_flg = 1 };
            for (int f = 0; f < row.timer_kazu; f++)
                row.timer_table.Add(new Row.Timer
                {
                    pattern_no = dash ? i * 6 + f : i * 3 + (f == 3 ? 1 : f),
                    timer = dash ? (byte)5 : speed
                });
            data.anime_table.Add(row);
        }
        for (int i = 0; i < data.pattern_kazu; i++)
        {
            var p = new Pattern { center_x = 3, center_y = dash ? 34 : i == 10 ? 35 : 36, size_x = 24, size_y = 48 };
            p.obj_table.Add(new Pattern.Obj
            {
                sprite_name = "person_" + i,
                size_x = 24,
                size_y = 48,
                offset_x = dash ? i % 7 - 3 : 0,
                offset_y = dash ? i % 2 : 0,
                flag = (dash ? i / 6 is 3 or 5 or 7 : i >= 9) ? 2u : 0u
            });
            data.pattern_table.Add(p);
        }
        return data;
    }

    private static AvatarRuntime Bind(OPD_DATA walk, int actor = 17)
    {
        PLAYER_DATA Player() => new() { field_data = new PLAYER_FIELD { opd_data = walk } };
        return AvatarRuntime.Current = new AvatarRuntime { Actor = actor, Proxy = Player(), Original = Player() };
    }

    private static Village_c Map(OPD_DATA dash) => new() { v_work = new VILLAGE_WORK { dash_opd = dash } };

    private static OPD_DATA Factory(Village_c map, OPD_DATA original)
    {
        Gsd1PlayerSpriteFactory.Prefix(map, ref original);
        return original;
    }

    private static void Inactive(AvatarRuntime runtime)
    {
        Check(!Gsd1ShuffleMovement.TryGetViews(runtime, out var walk, out var dash) &&
            walk == IntPtr.Zero && dash == IntPtr.Zero, "An inactive bridge exposed a movement pointer.");
    }

    private static void NativeOnly(Village_c map, AvatarRuntime runtime, OPD_DATA walk, OPD_DATA dash)
    {
        Gsd1PlayerSpriteScope.Prefix(map, out var state);
        for (int i = 0; i < 6; i++)
        {
            var source = i < 3 ? walk : dash;
            Check(Factory(map, source) == source, "Unqualified player or NPC received an atlas bank.");
        }
        Gsd1PlayerSpriteScope.Finalizer(state, null);
        Inactive(runtime);
    }

    private static string Geometry(Pattern p)
    {
        var o = p.obj_table.Single();
        return string.Join('|', p.center_x, p.center_y, p.size_x, p.size_y, p.flag, p.padding0, p.padding1,
            p.isOverriteBlendMode, p.atari_data.Count, o.flag, o.offset_x, o.offset_y, o.size_x, o.size_y, o.u, o.v,
            o.sprite_name, o.tmp_sprite_name, o.overwriteBlendMode, o.shadow_y);
    }

    private static string Timing(Row row) => string.Join('|', row.timer_kazu, row.abe_flg, row.timer_flg,
        row.loop_flg, string.Join(',', row.timer_table!.Select(t => t.pattern_no + ":" + t.timer)));

    private static string Snapshot(OPD_DATA bank) => string.Join('|', bank.id, bank.path, bank.anime_kazu,
        bank.pattern_kazu, string.Join(';', bank.anime_table!.Select(Timing)), string.Join(';', bank.pattern_table!.Select(Geometry)));

    private static void Verify(OPD_DATA source, OPD_DATA view, bool dash, OPD_DATA? tir)
    {
        Check(source.Pointer != view.Pointer && view.path == source.path && view.id == source.id &&
            view.name == source.name && source.atlas == view.atlas && source.normal_atlas == view.normal_atlas &&
            source.sprites != view.sprites && source.normal_sprites != view.normal_sprites &&
            source.pattern_table != view.pattern_table && source.anime_table != view.anime_table,
            "Bank ownership or identity mismatch.");
        Check(view.anime_kazu == 8 && view.anime_table?.Count == 8 && view.pattern_kazu == (dash ? 48 : 25) &&
            view.pattern_table?.Count == view.pattern_kazu, "Player layout mismatch.");
        var used = new HashSet<int>();
        for (int d = 0; d < 8; d++)
        {
            var row = view.anime_table![d];
            if (!dash && d >= 4)
            {
                if (tir != null) Check(Timing(row) == Timing(tir.anime_table![d]), "Wrong native diagonal timing.");
                Check(row.timer_table!.Select(t => t.pattern_no).SequenceEqual(new[] { 0, 1, 2, 1 }.Select(i => 13 + 3 * (d - 4) + i))
                    && row.timer_table!.All(t => t.timer == 8), "Wrong diagonal movement sequence.");
            }
            else
            {
                var original = source.anime_table![d];
                Check(row != original && row.timer_table != original.timer_table && Timing(row) == Timing(original),
                    "A native walk or dash timer changed.");
            }
            foreach (var timer in row.timer_table!)
            {
                Check((uint)timer.pattern_no < view.pattern_kazu, "Timer points outside the view.");
                used.Add(timer.pattern_no);
            }
        }
        Check(dash ? used.Count == 48 : used.Count == 24 && !used.Contains(12), "Missing steps or incorrect spare.");
        for (int p = 0; p < view.pattern_kazu; p++)
        {
            int index = dash || p < 12 ? p : p == 12 ? 11 : 6 + (p - 13) % 6;
            var original = source.pattern_table![index];
            var copy = view.pattern_table![p];
            Check(copy != original && copy.obj_table != original.obj_table && copy.obj_table[0] != original.obj_table[0] &&
                copy.atari_data != original.atari_data && Geometry(original) == Geometry(copy), "Pose changed at " + source.id + "/" + p);
        }
    }

    private static (OPD_DATA Walk, OPD_DATA Dash) Enter(Village_c map, AvatarRuntime runtime, OPD_DATA walk, OPD_DATA dash)
    {
        Gsd1PlayerSpriteScope.Prefix(map, out var state);
        Check(Factory(Map(dash), walk) == walk, "A different village was redirected.");
        Check(Factory(map, dash) == dash, "Dash routed before native walk ownership.");
        var main = Factory(map, walk);
        Check(main != walk && Factory(map, walk) == main && Factory(map, walk) == main, "Walk layers disagree.");
        Check(Factory(map, walk) == walk, "Extra walk/NPC was redirected.");
        var run = Factory(map, dash);
        Check(run != dash && Factory(map, dash) == run && Factory(map, dash) == run, "Dash layers disagree.");
        Check(Factory(map, dash) == dash, "Extra dash was redirected.");
        Check(Gsd1ShuffleMovement.TryGetViews(runtime, out var w, out var d) &&
            w == main.Pointer && d == run.Pointer, "Movement pointer unavailable during construction.");
        Check(Gsd1PlayerSpriteScope.Finalizer(state, null) is null, "Native initialization unexpectedly failed.");
        Check(Gsd1ShuffleMovement.TryGetViews(runtime, out w, out d) &&
            w == main.Pointer && d == run.Pointer, "Wrong active movement pointers.");
        Check(Factory(map, walk) == walk && Factory(map, dash) == dash, "Non-player creation was redirected.");
        return (main, run);
    }

    private static void Exercise(int actor, OPD_DATA walk, OPD_DATA dash, OPD_DATA? tir = null)
    {
        var before = (Snapshot(walk), Snapshot(dash));
        var runtime = Bind(walk, actor);
        var map = Map(dash);
        var pair = Enter(map, runtime, walk, dash);
        Verify(walk, pair.Walk, false, tir);
        Verify(dash, pair.Dash, true, tir);
        Check(Enter(map, runtime, walk, dash) == pair, "Repeated setup replaced the same live views.");
        Gsd1PlayerSpriteRelease.Postfix(map);
        Inactive(runtime);
        Check(UnityEngine.Object.Destroyed.Contains(pair.Walk.Pointer) && UnityEngine.Object.Destroyed.Contains(pair.Dash.Pointer) &&
            !UnityEngine.Object.Destroyed.Contains(walk.Pointer) && !UnityEngine.Object.Destroyed.Contains(dash.Pointer),
            "Cleanup did not respect view ownership.");
        Check(before == (Snapshot(walk), Snapshot(dash)) && runtime.Proxy!.field_data!.opd_data == walk &&
            runtime.Original!.field_data!.opd_data == walk && map.v_work!.dash_opd == dash, "Original bank or pointer changed.");
    }

    private static void Gates()
    {
        var walk = NewBank(false);
        var dash = NewBank(true);
        var map = Map(dash);
        var runtime = Bind(walk);
        NativeOnly(map, runtime, walk, dash);
        Gsd1ShuffleMovement.EnableAtlas();
        runtime.IsActive = false;
        NativeOnly(map, runtime, walk, dash);
        runtime.IsActive = true;
        runtime.IsFixedRoster = true;
        NativeOnly(map, runtime, walk, dash);
        runtime.IsFixedRoster = false;
        foreach (var profile in new Profile?[] { null, new(IsOpenWorld: true), new(IncludesTir: false) })
        {
            runtime.State.Profile = profile;
            NativeOnly(map, runtime, walk, dash);
        }
        runtime = Bind(walk, 8);
        NativeOnly(map, runtime, walk, dash);
        runtime = Bind(walk);
        runtime.Original!.field_data!.opd_data = NewBank(false);
        NativeOnly(map, runtime, walk, dash);
        runtime = Bind(walk);
        map.v_work!.dash_opd = null;
        NativeOnly(map, runtime, walk, dash);
        map.v_work.dash_opd = dash;
        map.player = null;
        NativeOnly(map, runtime, walk, dash);
        map.player = new NativeObject();
        map.player_normal = null;
        NativeOnly(map, runtime, walk, dash);
        map.player_normal = new NativeObject();
        map.player_dash = null;
        NativeOnly(map, runtime, walk, dash);
        map.player_dash = new NativeObject();
        walk.anime_table![0].timer_table![0].pattern_no = 42;
        NativeOnly(map, runtime, walk, dash);
        walk.anime_table[0].timer_table![0].pattern_no = 0;
        ScriptableObject.ThrowCreation = true;
        try { NativeOnly(map, runtime, walk, dash); }
        finally { ScriptableObject.ThrowCreation = false; }
        ScriptableObject.CreationHook = obj => obj.Pointer = dash.Pointer;
        try { NativeOnly(map, runtime, walk, dash); }
        finally { ScriptableObject.CreationHook = null; }
        Check(!UnityEngine.Object.Destroyed.Contains(dash.Pointer), "Aliased source was destroyed.");
        Gsd1PlayerSpriteScope.Prefix(map, out var state);
        var initial = Factory(map, walk);
        var nested = Map(dash);
        Gsd1PlayerSpriteScope.Prefix(nested, out var previous);
        Check(Factory(nested, walk) != initial && Factory(map, walk) == walk,
            "Nested setup crossed village ownership.");
        Gsd1PlayerSpriteScope.Finalizer(previous, null);
        Gsd1PlayerSpriteRelease.Postfix(nested);
        Check(Factory(map, walk) == initial, "Outer player scope was not restored.");
        var failure = new InvalidOperationException("Injected native failure");
        Check(Gsd1PlayerSpriteScope.Finalizer(state, failure) == failure && Factory(map, walk) == walk, "Exception leaked a scope.");
        Inactive(runtime);
        var pair = Enter(map, runtime, walk, dash);
        Check(pair.Walk == initial, "Incomplete setup lost a retained native view.");
        var next = Map(dash);
        var second = Enter(next, runtime, walk, dash);
        Check(pair.Walk != second.Walk && pair.Dash != second.Dash, "Village views alias.");
        Gsd1PlayerSpriteRelease.Postfix(map);
        Check(Gsd1ShuffleMovement.TryGetViews(runtime, out var active, out _) && active == second.Walk.Pointer,
            "Old map cleanup retired new map sprites.");
        runtime.Actor = 0;
        Inactive(runtime);
        runtime.Actor = 17;
        runtime.Proxy = new PLAYER_DATA { field_data = new PLAYER_FIELD { opd_data = walk } };
        Inactive(runtime);
        runtime = Bind(walk);
        Enter(next, runtime, walk, dash);
        walk.atlas = new NativeObject();
        Inactive(runtime);
        var replacement = Enter(next, runtime, walk, dash);
        Check(replacement.Walk != second.Walk, "New atlas reused a stale view.");
        Gsd1PlayerSpriteRelease.Postfix(next);
    }

    private static void Exported(string root)
    {
        string text = File.ReadAllText(Path.Combine(root, "data", "catalog.js")).TrimEnd().TrimEnd(';');
        using var index = JsonDocument.Parse(text[(text.IndexOf('=') + 1)..]);
        using var ops = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "work", "ops.json")));
        var banks = index.RootElement.GetProperty("banks");
        OPD_DATA Load(int id)
        {
            string key = banks[id].GetProperty("k").GetString()!;
            var data = ops.RootElement.GetProperty(key);
            return new OPD_DATA
            {
                id = data.GetProperty("code").GetString()!,
                name = data.GetProperty("name").GetString()!,
                path = data.GetProperty("kind").GetString()!,
                atlas = new(),
                anime_kazu = data.GetProperty("n").GetInt32(),
                pattern_kazu = data.GetProperty("p").GetInt32(),
                anime_table = data.GetProperty("sequences").Deserialize<Il2CppSystem.Collections.Generic.List<Row>>(Fields),
                pattern_table = data.GetProperty("patterns").Deserialize<Il2CppSystem.Collections.Generic.List<Pattern>>(Fields)
            };
        }
        var tir = Load(192);
        var run = Load(569);
        var actors = new HashSet<int>();
        foreach (var a in index.RootElement.GetProperty("actors").EnumerateArray())
        {
            if (a.GetProperty("game").GetInt32() != 1 || a.GetProperty("pool").GetString() != "shuffle") continue;
            int actor = a.GetProperty("id").GetInt32();
            Check(actors.Add(actor), "Duplicate actor.");
            Exercise(actor, Load(a.GetProperty("bank").GetInt32()), run, tir);
        }
        Check(actors.Count == 75 && actors.Contains(0) && !actors.Contains(8), "Wrong replacement roster.");
        Console.WriteLine("S1 exported metadata passed for all 75 replacements, 900 cardinal, 900 diagonal and 3,600 dash poses.");
    }

    private static void Main(string[] args)
    {
        Gates();
        for (byte speed = 8; speed <= 13; speed++)
            Exercise(speed == 8 ? 0 : 43, NewBank(false, speed), NewBank(true));
        if (args is ["--atlas", var root]) Exported(root);
        else if (args.Length > 0) throw new ArgumentException("Optional arguments: --atlas <Hero-Atlas directory>.");
        Console.WriteLine("S1 private player movement checks passed: " + _checks + ".");
    }
}
