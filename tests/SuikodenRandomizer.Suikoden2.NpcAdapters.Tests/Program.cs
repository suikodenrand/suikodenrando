using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SuikodenRandomizer.Suikoden2Plugin;

internal static class Program
{
    private static readonly JsonDocument Fixtures = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/original-small-field-banks.json")));
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, Converters = { new SerializedByteBoolean() } };
    private static void Main()
    {
        var tests = new (string, Action)[] {
            ("four directional pairs, release, held axis and dash preservation", CardinalMovement),
            ("expanded lead banks support both strides, diagonals, stops and scoped dash", EightWay),
            ("destroyed player banks are rebuilt for the same source", ExpiredPlayerBanks),
            ("saved Shuffle profile, scoped animation, nested calls and Toggle Dash errors", ShuffleMovement),
            ("dash copies walking frames at twice the cadence without source edits", DashAnimation),
            ("ordinary 12- and 16-pattern lead banks preserve every object, collision list and timer", OrdinaryLeadBanks),
            ("only the active hero's raw walk bank can replace dash", HeroBankScope),
            ("unknown lead layouts fail closed and leave original movement available", DashRejection),
            ("dash retries, cache lifetime and pointer aliases protect existing views", DashLifetime),
            ("all three original metadata fixtures create exact4/12 native views", OriginalFixtures),
            ("nested tables, timers, geometry and caches are independently owned", IndependentOwnership),
            ("original timing and mirror flags survive complete pattern copying", TimingAndMirror),
            ("wrong identity, count, selected row, geometry and resource states reject", RejectChangedSources),
            ("unused original extra poses remain inaccessible in the view", ExtraPosesExcluded),
            ("registered adapters pass the actual NPC factory boundary once", FactoryIntegration),
            ("whole custom banks and counterfeit named four-row banks still reject", NoNameBypass),
            ("custom poses, character factories and HD shared banks retain native input", ExistingBoundaries),
            ("one source pointer reuses its view; another source owns a distinct view", Reuse),
            ("campaign turnover retains old renderer resources without table reset", Retirement),
            ("allocation failure remains optional and can retry without source writes", AllocationFailure),
            ("failed readback destroys only private candidate caches and publishes nothing", FailedReadback),
            ("failed cleanup quarantines its candidate without clearing original caches", CleanupFailure),
            ("optional normal atlas shares only its atlas reference and owns both caches", OptionalNormalAtlas),
            ("Unity pointer aliasing cannot destroy a source or a previously verified view", PointerAliasing),
            ("optional warning failure cannot fault native campaign dispatch", WarningFailure),
            ("failed automatic attempts back off per donor/source; success/reset clear only timers", RetryBackoff),
            ("atlas opt-in uses Riou timing only on the detached illustrated rows", AtlasTiming)
        };
        foreach (var (name, run) in tests)
        {
            UnityEngine.ScriptableObject.CreationHook = null; UnityEngine.ScriptableObject.ThrowCreation = false;
            UnityEngine.Object.BeforeDestroy = null;
            Gsd2Runtime.Current = new(); Gsd2Graphics.Projected.Clear(); Gsd2Graphics.Requests.Clear();
            Gsd2Plugin.PluginLog.Warnings.Clear();
            run(); Console.WriteLine("PASS " + name);
        }
        Console.WriteLine(tests.Length + "/" + tests.Length + " production-linked NPC adapter tests passed.");
    }
    private static void CardinalMovement()
    {
        foreach (uint x in new uint[] { 0x2000, 0x8000 })
            foreach (uint y in new uint[] { 0x1000, 0x4000 })
                foreach (uint buttons in new uint[] { 0, 0xFFFF0FFF })
                {
                    uint state = 0;
                    Eq(buttons | x, Gsd2CardinalInput.Filter(buttons | x | y, ref state));
                    Eq(buttons | x, Gsd2CardinalInput.Filter(buttons | x | y, ref state));
                    Eq(buttons, Gsd2CardinalInput.Filter(buttons, ref state));
                    Eq(buttons | y, Gsd2CardinalInput.Filter(buttons | y, ref state));
                    Eq(buttons | y, Gsd2CardinalInput.Filter(buttons | x | y, ref state));
                    Eq(buttons | x, Gsd2CardinalInput.Filter(buttons | x, ref state));
                    Eq(buttons, Gsd2CardinalInput.Filter(buttons | 0xF000, ref state));
                }
    }
    private static void ExpiredPlayerBanks()
    {
        var source = Source(79);
        var walk = Gsd2NpcDirectionAdapters.PlayerWalk(source)!;
        var dash = Gsd2NpcDirectionAdapters.Dash(walk)!;
        UnityEngine.Object.Destroy(dash);
        True(!Gsd2NpcDirectionAdapters.EightWay(walk));
        var fresh = Gsd2NpcDirectionAdapters.PlayerWalk(source)!;
        True(fresh.Pointer != walk.Pointer && Gsd2NpcDirectionAdapters.EightWay(fresh));
        UnityEngine.Object.Destroy(fresh);
        var again = Gsd2NpcDirectionAdapters.PlayerWalk(source)!;
        True(again.Pointer != fresh.Pointer && Gsd2NpcDirectionAdapters.EightWay(again));
        Ptr(again, Gsd2NpcDirectionAdapters.PlayerWalk(source));
    }
    private static void EightWay()
    {
        var runtime = Gsd2Runtime.Current!;
        runtime.Active = true;
        runtime.Profile = new SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile("Shuffle", true);
        var pad = OldSrcBase.sys_work = new();
        var map = pad.mcon = new MACHICON();
        var native = map.syuopd[1] = Source(1);
        foreach (var (id, source) in new[] { (2, OrdinaryLead()), (26, OrdinaryLead(4)), (42, OrdinaryLead(4, 1)), (48, Source(48)), (79, Source(79)) })
        {
            runtime.Lead = id;
            var walk = Gsd2NpcDirectionAdapters.PlayerWalk(source)!;
            Ptr(walk, Gsd2NpcDirectionAdapters.PlayerWalk(source));
            var dash = Gsd2NpcDirectionAdapters.Dash(walk)!;
            True(Gsd2NpcDirectionAdapters.EightWay(walk));
            True(!Gsd2NpcDirectionAdapters.EightWay(source) && !Gsd2NpcDirectionAdapters.EightWay(dash));
            True(!Gsd2NpcDirectionAdapters.IsVerified(walk) && walk.Pointer != dash.Pointer && walk.Pointer != source.Pointer);
            int width = source.pattern_kazu == 16 ? 4 : 3;
            Eq(width * 8 + 4, walk.pattern_kazu);
            Eq(48, dash.pattern_kazu);
            foreach (var bank in new[] { walk, dash })
            {
                Eq(19, bank.anime_kazu);
                for (int row = 0; row < 19; row++)
                {
                    var animation = bank.anime_table![row];
                    var timers = animation.timer_table!;
                    Eq(animation.timer_kazu, timers.Count);
                    int dir = row < 8 ? row % 4 : row < 11 ? 4 : 4 + (row - 11) % 4;
                    int step = bank == dash ? 6 : width;
                    int start = step * dir + (bank == walk && dir >= 4 ? 4 : 0);
                    int ticks = 0;
                    foreach (var timer in timers)
                    {
                        True(timer.pattern_no >= 0 && timer.pattern_no < bank.pattern_table!.Count);
                        ticks += timer.timer;
                        if (row is >= 8 and <= 10) continue;
                        True(timer.pattern_no >= start && timer.pattern_no < start + step);
                        var pose = bank.pattern_table![timer.pattern_no];
                        int facing = dir >= 4 ? 2 + (dir & 1) : dir;
                        True(Enumerable.Range(facing * width, width).Any(i =>
                            source.pattern_table![i].obj_table[0].sprite_name == pose.obj_table[0].sprite_name));
                    }
                    if (bank == dash) { Eq(6, timers.Count); Eq(16, ticks); }
                }
            }
            Gsd2Graphics.Projected[1] = map.syuopd[0] = walk;
            foreach (uint buttons in new uint[] { 0x3002, 0x2002, 0, 0x6002, 0, 0x9002, 0, 0xC002, 0 })
            {
                pad.pad_dat = buttons;
                Gsd2ShuffleMovement.Prefix(out var frame);
                Eq(buttons, pad.pad_dat);
                OPD_DATA? result = native;
                Gsd2ShuffleDash.PlayerBank(map, 1, ref result);
                Ptr(dash, result);
                Gsd2ShuffleMovement.Restore(frame, null);
                Eq(buttons, pad.pad_dat);
            }
            map.syuopd[0] = source;
            pad.pad_dat = 0x3002;
            Gsd2ShuffleMovement.Prefix(out var stale);
            Eq(0x2002u, pad.pad_dat);
            Gsd2ShuffleMovement.Restore(stale, null);
            Eq(0x3002u, pad.pad_dat);
            source.atlas = null;
            True(!Gsd2NpcDirectionAdapters.EightWay(walk));
        }
        var bad = OrdinaryLead();
        bad.anime_table![0].timer_table![0].pattern_no = 90;
        True(Gsd2NpcDirectionAdapters.PlayerWalk(bad) is null);
        Gsd2Graphics.Projected.Clear();
        OldSrcBase.sys_work = null;
    }
    // Opt-in is process-wide. Exercise fallback ownership before enabling it.
    private static void AtlasTiming()
    {
        var slow = Source(79);
        var npc = View(79, slow);
        var oldWalk = Gsd2NpcDirectionAdapters.PlayerWalk(slow)!;
        var oldRun = Gsd2NpcDirectionAdapters.Dash(oldWalk)!;
        var ordinaryDash = Gsd2NpcDirectionAdapters.Dash(slow)!;
        Gsd2NpcDirectionAdapters.EnableAtlasTiming();
        var newWalk = Gsd2NpcDirectionAdapters.PlayerWalk(slow)!;
        True(newWalk.Pointer != oldWalk.Pointer);
        Gsd2NpcDirectionAdapters.EnableAtlasTiming();
        Ptr(newWalk, Gsd2NpcDirectionAdapters.PlayerWalk(slow));
        Ptr(oldRun, Gsd2NpcDirectionAdapters.Dash(oldWalk));
        Ptr(npc, Gsd2NpcDirectionAdapters.Find(79, slow));
        Ptr(ordinaryDash, Gsd2NpcDirectionAdapters.Dash(slow));
        Eq(4, npc.anime_kazu); Eq(4, ordinaryDash.anime_kazu);
        True(!Gsd2NpcDirectionAdapters.EightWay(npc) && !Gsd2NpcDirectionAdapters.EightWay(slow));
        Eq(16, oldRun.anime_table![0].timer_table!.Sum(f => (int)f.timer));
        Eq(44, oldWalk.anime_table![11].timer_table!.Sum(f => (int)f.timer));
        Eq(44, npc.anime_table![0].timer_table!.Sum(f => (int)f.timer));
        Eq(24, ordinaryDash.anime_table![0].timer_table!.Sum(f => (int)f.timer));
        Eq(44, slow.anime_table![0].timer_table!.Sum(f => (int)f.timer));

        var runtime = Gsd2Runtime.Current!;
        runtime.Active = true;
        runtime.Profile = new SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile("Shuffle", true);
        var pad = OldSrcBase.sys_work = new();
        var map = pad.mcon = new MACHICON();
        var native = map.syuopd[1] = Source(1);
        // Raw slots in the two four-picture walks are ordered differently.
        // Both must play atlas steps 0,1,2,1 or the alternate 2,1,0,1.
        foreach (var (id, source) in new[] { (2, OrdinaryLead()), (26, OrdinaryLead(4, 1)), (42, OrdinaryLead(4)), (48, Source(48)), (79, slow) })
        {
            runtime.Lead = id;
            int width = id is 26 or 42 ? 4 : 3;
            int[] phases = id == 26 ? new[] { 1, 0, 1, 2 } : new[] { 0, 1, 2, 1 };
            var walk = Gsd2NpcDirectionAdapters.PlayerWalk(source)!;
            var run = Gsd2NpcDirectionAdapters.Dash(walk)!;
            Eq(19, walk.anime_kazu); Eq(19, run.anime_kazu);
            Eq(width * 8 + 4, walk.pattern_kazu); Eq(48, run.pattern_kazu);
            for (int row = 0; row < 19; row++)
            {
                var walkSteps = walk.anime_table![row].timer_table!;
                var runSteps = run.anime_table![row].timer_table!;
                int direction = row < 8 ? row % 4 : row < 11 ? 4 : 4 + (row - 11) % 4;
                bool alternate = row is >= 4 and <= 7 or >= 15;
                Eq(6, runSteps.Count);
                for (int i = 0; i < 6; i++)
                {
                    Eq(direction * 6 + (i + (alternate ? 3 : 0)) % 6, runSteps[i].pattern_no);
                    Eq((byte)5, runSteps[i].timer);
                }
                if (row is >= 8 and <= 10) continue;
                Eq(4, walkSteps.Count);
                for (int i = 0; i < 4; i++)
                {
                    int beat = (i + (alternate ? 2 : 0)) % 4;
                    if (row < 8)
                    {
                        var original = source.anime_table![direction].timer_table![beat];
                        Eq(original.pattern_no, walkSteps[i].pattern_no);
                        Eq(original.timer, walkSteps[i].timer);
                        True(original.Pointer != walkSteps[i].Pointer);
                    }
                    else
                    {
                        int slot = walkSteps[i].pattern_no - 4 - direction * width;
                        True(slot >= 0 && slot < width);
                        Eq(beat == 3 ? 1 : beat, phases[slot]);
                        Eq((byte)8, walkSteps[i].timer);
                    }
                }
            }
            int first = 4 * width;
            var rows = walk.anime_table!;
            True(rows[8].timer_table!.Select(f => (f.pattern_no, (int)f.timer)).SequenceEqual(
                new[] { (source.anime_table![0].timer_table![1].pattern_no, 8), (first, 8) }));
            True(rows[9].timer_table!.Select(f => (f.pattern_no, (int)f.timer)).SequenceEqual(new[] { (first + 1, 3) }));
            True(rows[10].timer_table!.Select(f => (f.pattern_no, (int)f.timer)).SequenceEqual(new[] { (first + 2, 8), (first + 3, 24) }));
            Gsd2Graphics.Projected[1] = map.syuopd[0] = walk;
            OPD_DATA? actual = native;
            Gsd2ShuffleDash.PlayerBank(map, 1, ref actual);
            Ptr(native, actual);
            pad.pad_dat = 0x3002u;
            Gsd2ShuffleMovement.Prefix(out var frame);
            Eq(0x3002u, pad.pad_dat);
            Gsd2ShuffleDash.PlayerBank(map, 1, ref actual);
            Gsd2ShuffleMovement.Restore(frame, null);
            Ptr(run, actual); Ptr(native, map.syuopd[1]);
        }
        Gsd2Graphics.Projected.Clear();
        OldSrcBase.sys_work = null;
    }
    private static void ShuffleMovement()
    {
        var pad = OldSrcBase.sys_work = new();
        var run = Gsd2Runtime.Current!;
        var inputs = GRInputManager.Instance = new();
        var cancel = inputs.keys[GRInputManager.Type.Cancel] = new();
        var banks = new MACHICON();
        var walk = banks.syuopd[0] = Source(79);
        Gsd2Graphics.Projected[1] = walk;
        var original = banks.syuopd[1] = Source(48);
        foreach (bool active in new[] { false, true })
            foreach (bool included in new[] { false, true })
                foreach (string mode in new[] { "Fixed", "Shuffle" })
                    foreach (int lead in new[] { 1, 79 })
                    {
                        run.Active = active;
                        run.Lead = lead;
                        run.Profile = new SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile(mode, included);
                        bool scoped = active && included && mode == "Shuffle";
                        bool adapted = scoped && lead != 1;
                        pad.pad_dat = 0x3002u;
                        Gsd2ShuffleMovement.Prefix(out var frame);
                        Eq(adapted ? 0x2002u : 0x3002u, pad.pad_dat);
                        Eq(adapted, Gsd2ShuffleMovement.MovingPlayer);
                        Gsd2ShuffleMovement.Prefix(out var nested);
                        OPD_DATA? request = original;
                        Gsd2ShuffleDash.PlayerBank(banks, 0, ref request);
                        Ptr(original, request);
                        Gsd2ShuffleDash.PlayerBank(banks, 1, ref request);
                        Ptr(adapted ? Gsd2NpcDirectionAdapters.Dash(walk)! : original, request);
                        Gsd2ShuffleMovement.Restore(nested, null);
                        Eq(adapted, Gsd2ShuffleMovement.MovingPlayer);
                        Gsd2ShuffleMovement.Restore(frame, null);
                        Eq(0x3002u, pad.pad_dat);
                        True(!Gsd2ShuffleMovement.MovingPlayer);
                        request = original;
                        Gsd2ShuffleDash.PlayerBank(banks, 1, ref request);
                        Ptr(original, request);
                    }
        foreach (uint buttons in new[] { 0x2000u, 0x3000u })
            foreach (bool pressed in new[] { true, false })
            {
                pad.pad_dat = buttons;
                cancel.press = pressed;
                Gsd2ShuffleMovement.Prefix(out var frame);
                pad.pad_dat |= 2;
                cancel.press = !pressed;
                Gsd2ShuffleMovement.Restore(frame, new InvalidOperationException("simulated native failure"));
                Eq(buttons, pad.pad_dat);
                Eq(pressed, cancel.press);
                True(!Gsd2ShuffleMovement.MovingPlayer);
            }
        GRInputManager.Instance = null;
        pad.pad_dat = 0x5000u;
        Gsd2ShuffleMovement.Prefix(out var unavailable);
        Eq(0u, pad.pad_dat);
        Gsd2ShuffleMovement.Restore(unavailable, null);
        Eq(0x5000u, pad.pad_dat);
        OldSrcBase.sys_work = null;
    }
    private static void DashAnimation()
    {
        foreach (int donor in new[] { 48, 79 })
        {
            var walk = Source(donor);
            var dash = Gsd2NpcDirectionAdapters.Dash(walk)!;
            True(dash.Pointer != walk.Pointer);
            Ptr(dash, Gsd2NpcDirectionAdapters.Dash(walk));
            for (int row = 0; row < 4; row++)
                for (int i = 0; i < 4; i++)
                {
                    var before = walk.anime_table![row].timer_table![i];
                    var after = dash.anime_table![row].timer_table![i];
                    Eq(before.pattern_no, after.pattern_no);
                    Eq((before.timer + 1) / 2, (int)after.timer);
                    True(before.Pointer != after.Pointer && after.timer > 0);
                }
            True(View(donor, walk).Pointer != dash.Pointer);
        }
        var invalid = Source(48);
        invalid.anime_table![0].timer_table![0].pattern_no = 255;
        True(Gsd2NpcDirectionAdapters.Dash(invalid) is null);
    }

    // Synthetic ordinary banks. No serialized game records are needed here.
    private static OPD_DATA OrdinaryLead(int width = 3, int rotate = 0)
    {
        var bank = new OPD_DATA
        {
            name = "lead",
            id = "lead",
            path = "person",
            atlas = new NativeObject(),
            anime_kazu = 4,
            pattern_kazu = width * 4,
            anime_table = new(),
            pattern_table = new()
        };
        for (int row = 0; row < 4; row++)
        {
            var animation = new OPD_DATA.AnimeTable { timer_kazu = 4, timer_table = new() };
            for (int frame = 0; frame < 4; frame++)
            {
                int offset = width == 3 && frame == 3 ? 1 : (frame + rotate) % width;
                animation.timer_table.Add(new OPD_DATA.AnimeTable.Timer
                {
                    pattern_no = row * width + offset,
                    timer = (byte)(8 + row + frame)
                });
            }
            bank.anime_table.Add(animation);
        }
        for (int i = 0; i < bank.pattern_kazu; i++)
        {
            var pattern = new OPD_DATA.PatternTable { center_x = -i, center_y = i };
            if (i % 2 == 0) pattern.atari_data.AddRange(new[] { 0, 0, 0, 0 });
            for (int j = 0; j <= i % 3; j++)
                pattern.obj_table.Add(new OPD_DATA.PatternTable.Obj
                {
                    sprite_name = "part-" + i + "-" + j,
                    offset_x = i,
                    offset_y = j,
                    shadow_y = i + j
                });
            bank.pattern_table.Add(pattern);
        }
        return bank;
    }
    private static void OrdinaryLeadBanks()
    {
        foreach (var source in new[] { OrdinaryLead(), OrdinaryLead(4), OrdinaryLead(4, 1) })
        {
            var first = source.anime_table![0].timer_table!;
            first[0].timer = 0; first[1].timer = 1; first[2].timer = byte.MaxValue;
            var dash = Gsd2NpcDirectionAdapters.Dash(source)!;
            True(dash is not null && !Gsd2NpcDirectionAdapters.IsVerified(dash));
            True(Gsd2NpcDirectionAdapters.Prepare(79, source) is null);
            Eq(source.pattern_kazu, dash!.pattern_kazu);
            Eq(source.pattern_kazu, dash.pattern_table!.Count);
            for (int row = 0; row < 4; row++)
                for (int frame = 0; frame < 4; frame++)
                {
                    var a = source.anime_table[row].timer_table![frame]; var b = dash.anime_table![row].timer_table![frame];
                    Eq(a.pattern_no, b.pattern_no);
                    Eq(a.timer is 0 or 1 or 255 ? (int)a.timer : (a.timer + 1) / 2, (int)b.timer);
                }
            for (int i = 0; i < source.pattern_kazu; i++)
            {
                var a = source.pattern_table![i]; var b = dash.pattern_table[i];
                True(a.Pointer != b.Pointer && a.obj_table.Pointer != b.obj_table.Pointer);
                True(a.atari_data.Pointer != b.atari_data.Pointer && a.atari_data.SequenceEqual(b.atari_data));
                Eq(a.center_x, b.center_x); Eq(a.center_y, b.center_y); Eq(a.obj_table.Count, b.obj_table.Count);
                for (int j = 0; j < a.obj_table.Count; j++)
                {
                    True(a.obj_table[j].Pointer != b.obj_table[j].Pointer);
                    Eq(a.obj_table[j].sprite_name, b.obj_table[j].sprite_name);
                    Eq(a.obj_table[j].shadow_y, b.obj_table[j].shadow_y);
                }
            }
            dash.pattern_table[^1].obj_table[^1].sprite_name = "changed";
            True(source.pattern_table![^1].obj_table[^1].sprite_name != "changed");
        }
    }
    private static void HeroBankScope()
    {
        var run = Gsd2Runtime.Current!;
        run.Profile = new SuikodenRandomizer.Core.Suikoden2.Gsd2AvatarProfile("Shuffle", true);
        var pad = OldSrcBase.sys_work = new() { pad_dat = 0x3000 };
        var banks = new MACHICON();
        var native = banks.syuopd[1] = Source(1);
        foreach (var pair in new[] { (79, Source(79)), (48, Source(48)), (26, OrdinaryLead(4, 1)), (3, OrdinaryLead()) })
        {
            run.Lead = pair.Item1;
            var walk = pair.Item2;
            Gsd2Graphics.Projected[1] = walk;
            Gsd2ShuffleMovement.Prefix(out var frame);
            var npc = Gsd2NpcDirectionAdapters.Prepare(run.Lead, walk);
            foreach (var stale in new[] { native, npc, run.Lead == 79 ? Source(79) : OrdinaryLead(), null })
            {
                banks.syuopd[0] = stale;
                OPD_DATA? result = native;
                Gsd2ShuffleDash.PlayerBank(banks, 1, ref result);
                Ptr(native, result);
            }
            banks.syuopd[0] = walk;
            OPD_DATA? request = native;
            Gsd2ShuffleDash.PlayerBank(banks, 1, ref request);
            True(request is not null && request.Pointer != native.Pointer && request.Pointer != walk.Pointer);
            Ptr(Gsd2NpcDirectionAdapters.Dash(walk), request);
            Ptr(walk, banks.syuopd[0]); Ptr(native, banks.syuopd[1]);
            Gsd2Graphics.Projected.Clear();
            request = native;
            Gsd2ShuffleDash.PlayerBank(banks, 1, ref request);
            Ptr(native, request);
            Gsd2ShuffleMovement.Restore(frame, null);
            Eq(0x3000u, pad.pad_dat);
        }
        Eq(0, Gsd2Graphics.Requests.Count);
        OldSrcBase.sys_work = null;
    }
    private static void DashRejection()
    {
        foreach (var mutate in new Action<OPD_DATA>[] {
            x => x.path = "battle", x => x.id = "other", x => x.anime_kazu = 5, x => x.pattern_kazu = 16,
            x => x.anime_table![2].timer_table!.RemoveAt(1), x => x.anime_table![3].timer_table![0].pattern_no = 0,
            x => x.anime_table![0].timer_table![0].pattern_no = 1, x => x.pattern_table![0].obj_table.Clear(),
            x => x.pattern_table![1].obj_table[1].sprite_name = "", x => x.pattern_table![0].atari_data[3] = 7,
            x => x.pattern_table![2].obj_table.Add(new()), x => x.ThrowName = true
        })
        {
            var source = OrdinaryLead(); mutate(source);
            True(Gsd2NpcDirectionAdapters.Dash(source) is null);
            True(!UnityEngine.Object.Destroyed.Contains(source.Pointer));
        }
        var unknown = Source(48); unknown.pattern_table![0].center_y++;
        True(Gsd2NpcDirectionAdapters.Dash(unknown) is null);
        True(Gsd2NpcDirectionAdapters.Dash(Source(1)) is null);
        True(Gsd2Runtime.Current!.FaultReason is null);
    }
    private static void DashLifetime()
    {
        var source = OrdinaryLead(); var atlas = source.atlas;
        source.atlas = null; True(Gsd2NpcDirectionAdapters.Dash(source, 1f) is null); source.atlas = atlas;
        UnityEngine.ScriptableObject.ThrowCreation = true;
        Gsd2Plugin.PluginLog.ThrowWarnings = true;
        try { True(Gsd2NpcDirectionAdapters.Dash(source, 1f) is null); }
        finally { UnityEngine.ScriptableObject.ThrowCreation = false; Gsd2Plugin.PluginLog.ThrowWarnings = false; }
        True(Gsd2NpcDirectionAdapters.Dash(source, 1.5f) is null);
        var dash = Gsd2NpcDirectionAdapters.Dash(source, 2f)!;
        True(dash is not null && Gsd2NpcDirectionAdapters.Dash(dash) is null);
        Gsd2Runtime.Current = new();
        Ptr(dash, Gsd2NpcDirectionAdapters.Dash(source));
        source.atlas = new();
        True(Gsd2NpcDirectionAdapters.Dash(source) is null);
        source.atlas = atlas;
        var npc = View(79, Source(79));
        foreach (var retained in new[] { source, dash!, npc })
        {
            UnityEngine.ScriptableObject.CreationHook = value => value.Pointer = retained.Pointer;
            True(Gsd2NpcDirectionAdapters.Dash(OrdinaryLead()) is null);
            True(Gsd2NpcDirectionAdapters.Prepare(48, Source(48)) is null);
            True(!UnityEngine.Object.Destroyed.Contains(retained.Pointer));
        }
        UnityEngine.ScriptableObject.CreationHook = null;
        Ptr(dash, Gsd2NpcDirectionAdapters.Dash(source));
        True(Gsd2NpcDirectionAdapters.Dash(OrdinaryLead())!.Pointer != dash!.Pointer);
    }
    private static OPD_DATA Source(int donor)
    {
        var row = Fixtures.RootElement.GetProperty("rows").EnumerateArray().Single(x => x.GetProperty("donorId").GetInt32() == donor);
        var bank = row.GetProperty("bank");
        var data = JsonSerializer.Deserialize<OPD_DATA>(bank.GetRawText(), Json)!;
        data.name = bank.GetProperty("m_Name").GetString()!;
        data.atlas = new NativeObject(); data.normal_atlas = null;
        data.sprites = new(); data.normal_sprites = new();
        data.sprites.Add("existing-original-cache", new UnityEngine.Sprite());
        data.normal_sprites.Add("existing-original-normal-cache", new UnityEngine.Sprite());
        return data;
    }
    private static OPD_DATA View(int donor, OPD_DATA source) => Gsd2NpcDirectionAdapters.Prepare(donor, source)
        ?? throw new Exception("Qualified original source was rejected: " + string.Join(";", Gsd2Plugin.PluginLog.Warnings));
    private static void True(bool value) { if (!value) throw new Exception("Assertion failed."); }
    private static void Eq<T>(T a, T b) { if (!EqualityComparer<T>.Default.Equals(a, b)) throw new Exception("Expected " + a + ", got " + b); }
    private static void Ptr(NativeObject? a, NativeObject? b) => Eq(a?.Pointer ?? IntPtr.Zero, b?.Pointer ?? IntPtr.Zero);
    private static void OriginalFixtures()
    {
        foreach (int donor in new[] { 1, 48, 79 })
        {
            var source = Source(donor); var view = View(donor, source);
            True(view.Pointer != source.Pointer); True(Gsd2NpcDirectionAdapters.IsVerified(view));
            Eq(view.Pointer, Gsd2NpcDirectionAdapters.Find(donor, source)!.Pointer);
            Eq(4, view.anime_kazu); Eq(4, view.anime_table!.Count); Eq(12, view.pattern_kazu); Eq(12, view.pattern_table!.Count);
            Eq(0, view.sprites!.Count); Eq(0, view.normal_sprites!.Count); Eq(1, source.sprites!.Count); Eq(1, source.normal_sprites!.Count);
            Ptr(source.atlas, view.atlas); True((view.hideFlags & UnityEngine.HideFlags.DontUnloadUnusedAsset) != 0);
            True(!Gsd2NpcDirectionAdapters.IsVerified(source));
        }
    }
    private static void IndependentOwnership()
    {
        var source = Source(48); var view = View(48, source);
        True(source.anime_table!.Pointer != view.anime_table!.Pointer); True(source.pattern_table!.Pointer != view.pattern_table!.Pointer);
        for (int direction = 0; direction < 4; direction++)
        {
            var a = source.anime_table[direction]; var b = view.anime_table[direction];
            True(a.Pointer != b.Pointer); True(a.timer_table!.Pointer != b.timer_table!.Pointer);
            for (int frame = 0; frame < 4; frame++) True(a.timer_table[frame].Pointer != b.timer_table[frame].Pointer);
        }
        for (int pattern = 0; pattern < 12; pattern++)
        {
            var a = source.pattern_table[pattern]; var b = view.pattern_table[pattern];
            True(a.Pointer != b.Pointer); True(a.atari_data.Pointer != b.atari_data.Pointer);
            True(a.obj_table.Pointer != b.obj_table.Pointer); True(a.obj_table[0].Pointer != b.obj_table[0].Pointer);
        }
        view.anime_table[0].timer_table![0].pattern_no = 10;
        view.pattern_table[0].obj_table[0].u = 1234; view.pattern_table[0].atari_data.Add(99);
        view.sprites!.Add("adapter-only", new UnityEngine.Sprite()); view.normal_sprites!.Clear();
        Eq(0, source.anime_table[0].timer_table![0].pattern_no); Eq(0, source.pattern_table[0].obj_table[0].u);
        Eq(0, source.pattern_table[0].atari_data.Count); Eq(1, source.sprites!.Count); Eq(1, source.normal_sprites!.Count);
    }
    private static void TimingAndMirror()
    {
        foreach (int donor in new[] { 1, 48, 79 })
        {
            var source = Source(donor); var view = View(donor, source);
            foreach (var animation in view.anime_table!) foreach (var timer in animation.timer_table!) Eq((byte)(donor == 79 ? 11 : 8), timer.timer);
            Eq((uint)2, view.pattern_table![9].obj_table[0].flag);
            Eq(source.pattern_table![9].obj_table[0].sprite_name, view.pattern_table[9].obj_table[0].sprite_name);
            Eq(source.pattern_table[9].obj_table[0].offset_x, view.pattern_table[9].obj_table[0].offset_x);
        }
    }
    private static void RejectChangedSources()
    {
        var changes = new Action<OPD_DATA>[] {
            x => x.name = "shu-clone", x => x.id = "other", x => x.path = "enemy",
            x => x.anime_kazu++, x => x.pattern_kazu++, x => x.anime_table!.RemoveAt(4),
            x => x.pattern_table!.RemoveAt(12), x => x.anime_table![0].timer_kazu = 3,
            x => x.anime_table![0].timer_table![0].pattern_no = 12,
            x => x.anime_table![0].timer_table![0].timer++, x => x.anime_table![1].abe_flg = 1,
            x => x.anime_table![1].timer_flg = 1, x => x.anime_table![1].loop_flg = 1,
            x => x.pattern_table![0].center_x++, x => x.pattern_table![0].size_y++,
            x => x.pattern_table![0].atari_data.Add(2), x => x.pattern_table![9].obj_table[0].flag = 0,
            x => x.pattern_table![0].obj_table[0].sprite_name = "unproved",
            x => x.pattern_table![0].obj_table[0].tmp_sprite_name = "unproved",
            x => x.pattern_table![0].obj_table[0].offset_y++, x => x.pattern_table![0].obj_table[0].shadow_y++,
            x => x.pattern_table![0].isOverriteBlendMode = true, x => x.atlas = null,
            x => x.sprites = null, x => x.normal_sprites = null, x => x.ThrowName = true
        };
        foreach (var change in changes)
        {
            var source = Source(1); change(source);
            True(Gsd2NpcDirectionAdapters.Prepare(1, source) is null); True(Gsd2NpcDirectionAdapters.Find(1, source) is null);
            True(!Gsd2NpcDirectionAdapters.IsVerified(source));
        }
        foreach (int unsupported in new[] { 0, 2, 49, 50, 72, 74, 80, 83 }) True(Gsd2NpcDirectionAdapters.Prepare(unsupported, Source(1)) is null);
        True(Gsd2NpcDirectionAdapters.Prepare(48, Source(1)) is null);
        True(Gsd2Runtime.Current!.FaultReason is null);
    }
    private static void ExtraPosesExcluded()
    {
        var source = Source(1); source.anime_table![18].timer_table![0].pattern_no = 9876;
        var view = View(1, source); Eq(4, view.anime_kazu); Eq(12, view.pattern_kazu);
        True(view.anime_table!.All(a => a.timer_table!.All(t => t.pattern_no < 12)));
        for (int requested = 4; requested < source.anime_kazu; requested++) True(requested >= view.anime_kazu);
        // Native AnimeChange rejects by anime_kazu before changing its current row.
        True(source.anime_kazu > view.anime_kazu);
    }
    private static EVENT_HUMAN Actor(OPD_DATA source, byte type = 1) => new() { otyp = type, ano = 0, fpno = 83, opd = source, anime = new(), x = 82, y = 78 };
    private static EVENTCON Scene(params EVENT_HUMAN[] actors) => new()
    {
        okaz = actors.Length,
        ehuman = Enumerable.Range(0, 8).Select(_ => new EVENT_HUMAN()).Concat(actors).ToList()
    };
    private static OPD_DATA? Factory(EVENTCON scene, OPD_DATA original, int ano = 0, bool character = false)
    {
        Gsd2NpcSpriteContextPatch.Prefix(scene, out var context);
        OPD_DATA? input = original;
        try
        {
            Gsd2NpcSpriteFactoryPatch.Prefix(ref input, ano, 1, character, out var state);
            try { Gsd2NpcSpriteFactoryPatch.Postfix(ANIME.AnimeCreate(input, ano, 1, character, "test", false), state); }
            finally { Gsd2NpcSpriteFactoryPatch.Finalizer(null, state); }
            return input;
        }
        finally { Gsd2NpcSpriteContextPatch.Finalizer(null, context); }
    }
    private static OPD_DATA Stage()
    {
        var data = Source(48); data.name = "vb02_14"; data.anime_kazu = 4;
        data.anime_table!.RemoveRange(4, data.anime_table.Count - 4); return data;
    }
    private static void FactoryIntegration()
    {
        foreach (int donor in new[] { 1, 48, 79 })
        {
            var view = View(donor, Source(donor)); Gsd2Graphics.Projected[28] = view;
            var stage = Stage(); var actor = Actor(stage); var anime = actor.anime;
            for (int direction = 0; direction < 4; direction++) Ptr(view, Factory(Scene(actor), stage, direction));
            Ptr(stage, actor.opd); Ptr(anime, actor.anime); Eq((ushort)83, actor.fpno); Eq(82, actor.x); Eq(78, actor.y);
        }
        True(Gsd2Graphics.Requests.All(id => id == 28));
    }
    private static void NoNameBypass()
    {
        foreach (int donor in new[] { 1, 48, 79 })
        {
            var whole = Source(donor); Gsd2Graphics.Projected[28] = whole;
            var stage = Stage(); Ptr(stage, Factory(Scene(Actor(stage)), stage));
            whole.anime_kazu = 4; whole.anime_table!.RemoveRange(4, whole.anime_table.Count - 4);
            whole.pattern_kazu = 12; whole.pattern_table!.RemoveRange(12, whole.pattern_table.Count - 12);
            True(!Gsd2NpcDirectionAdapters.IsVerified(whole)); Ptr(stage, Factory(Scene(Actor(stage)), stage));
        }
    }
    private static void ExistingBoundaries()
    {
        var view = View(79, Source(79)); Gsd2Graphics.Projected[28] = view;
        var stage = Stage(); var actor = Actor(stage);
        Ptr(stage, Factory(Scene(actor), stage, 4)); Ptr(stage, Factory(Scene(actor), stage, character: true));
        Ptr(stage, Factory(Scene(actor, Actor(view, 3)), stage));
        Ptr(stage, Factory(Scene(actor, Actor(stage, 4)), stage));
        actor.ano = 4; Ptr(stage, Factory(Scene(actor), stage));
    }
    private static void Reuse()
    {
        var first = Source(48); var view = View(48, first);
        UnityEngine.ScriptableObject.ThrowCreation = true; Ptr(view, View(48, first));
        UnityEngine.ScriptableObject.ThrowCreation = false;
        var second = Source(48); var secondView = View(48, second); True(view.Pointer != secondView.Pointer);
        True(Gsd2NpcDirectionAdapters.Find(1, first) is null);
    }
    private static void Retirement()
    {
        var source = Source(1); var view = View(1, source); var nativeRenderer = new ANIME { data = view };
        Gsd2Runtime.Current = new(); Gsd2Runtime.Current.Profile = new(); Gsd2Graphics.Projected.Clear();
        Ptr(view, nativeRenderer.data); Ptr(view, Gsd2NpcDirectionAdapters.Find(1, source));
        True(!UnityEngine.Object.Destroyed.Contains(view.Pointer)); True(Gsd2NpcDirectionAdapters.IsVerified(view));
    }
    private static void AllocationFailure()
    {
        var source = Source(48); UnityEngine.ScriptableObject.ThrowCreation = true;
        True(Gsd2NpcDirectionAdapters.Prepare(48, source) is null); True(Gsd2NpcDirectionAdapters.Find(48, source) is null);
        Eq(1, source.sprites!.Count); Eq(1, source.normal_sprites!.Count); True(!UnityEngine.Object.Destroyed.Contains(source.Pointer));
        True(Gsd2Runtime.Current!.FaultReason is null); UnityEngine.ScriptableObject.ThrowCreation = false; View(48, source);
    }
    private static void FailedReadback()
    {
        var source = Source(48); OPD_DATA? candidate = null;
        UnityEngine.ScriptableObject.CreationHook = value => { candidate = (OPD_DATA)value; source.id = "external-change-during-allocation"; };
        UnityEngine.Object.BeforeDestroy = value =>
        {
            var rejected = (OPD_DATA)value; True(rejected.sprites!.Pointer != source.sprites!.Pointer);
            True(rejected.normal_sprites!.Pointer != source.normal_sprites!.Pointer);
        };
        True(Gsd2NpcDirectionAdapters.Prepare(48, source) is null);
        True(candidate is not null && UnityEngine.Object.Destroyed.Contains(candidate.Pointer));
        True(!Gsd2NpcDirectionAdapters.IsVerified(candidate)); True(Gsd2NpcDirectionAdapters.Find(48, source) is null);
        Eq(1, source.sprites!.Count); Eq(1, source.normal_sprites!.Count);
    }
    private static void CleanupFailure()
    {
        var source = Source(79); OPD_DATA? candidate = null;
        UnityEngine.ScriptableObject.CreationHook = value => { candidate = (OPD_DATA)value; source.id = "changed"; };
        UnityEngine.Object.BeforeDestroy = _ => throw new InvalidOperationException("injected cleanup failure");
        True(Gsd2NpcDirectionAdapters.Prepare(79, source) is null);
        True(candidate is not null && !Gsd2NpcDirectionAdapters.IsVerified(candidate));
        True(!UnityEngine.Object.Destroyed.Contains(source.Pointer)); Eq(1, source.sprites!.Count); Eq(1, source.normal_sprites!.Count);
        True(Gsd2Runtime.Current!.FaultReason is null);
    }
    private static void OptionalNormalAtlas()
    {
        var source = Source(79); source.normal_atlas = new NativeObject(); var view = View(79, source);
        Ptr(source.normal_atlas, view.normal_atlas); True(source.normal_sprites!.Pointer != view.normal_sprites!.Pointer);
        var absent = Source(79); var withoutNormals = View(79, absent); True(withoutNormals.normal_atlas is null);
        True(withoutNormals.normal_sprites is not null);
    }
    private static void PointerAliasing()
    {
        var original = Source(48); var existing = View(48, original);
        var fresh = Source(48);
        UnityEngine.ScriptableObject.CreationHook = value => value.Pointer = existing.Pointer;
        True(Gsd2NpcDirectionAdapters.Prepare(48, fresh) is null);
        True(!UnityEngine.Object.Destroyed.Contains(existing.Pointer)); True(Gsd2NpcDirectionAdapters.IsVerified(existing));
        Ptr(existing, Gsd2NpcDirectionAdapters.Find(48, original));
        UnityEngine.ScriptableObject.CreationHook = value => value.Pointer = fresh.Pointer;
        True(Gsd2NpcDirectionAdapters.Prepare(48, fresh) is null);
        True(!UnityEngine.Object.Destroyed.Contains(fresh.Pointer)); Eq(1, fresh.sprites!.Count); Eq(1, fresh.normal_sprites!.Count);
    }
    private static void WarningFailure()
    {
        var source = Source(79); source.name = "unproved";
        Gsd2Plugin.PluginLog.ThrowWarnings = true;
        try { True(Gsd2NpcDirectionAdapters.Prepare(79, source) is null); }
        finally { Gsd2Plugin.PluginLog.ThrowWarnings = false; }
        True(Gsd2Runtime.Current!.FaultReason is null); True(Gsd2NpcDirectionAdapters.Find(79, source) is null);
    }
    private static void RetryBackoff()
    {
        var retry = new Gsd2NpcDirectionAdapters.RetryGate();
        var a = new IntPtr(71); var b = new IntPtr(72);
        True(retry.Begin(1, a, 10f)); True(!retry.Begin(1, a, 10.1f)); True(!retry.Begin(1, a, 10.999f));
        True(retry.Begin(1, b, 10.1f)); True(retry.Begin(48, a, 10.1f));
        True(retry.Begin(1, a, 11f)); True(!retry.Begin(1, a, 11.5f));
        retry.Complete(1, a); True(retry.Begin(1, a, 11.5f));
        True(!retry.Begin(48, a, 10.5f)); retry.Clear(); True(retry.Begin(48, a, 10.5f));
        var source = Source(1); var view = View(1, source);
        retry.Clear(); Ptr(view, Gsd2NpcDirectionAdapters.Find(1, source));
        True(Gsd2NpcDirectionAdapters.IsVerified(view)); True(!UnityEngine.Object.Destroyed.Contains(view.Pointer));
    }
    private sealed class SerializedByteBoolean : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType is JsonTokenType.True or JsonTokenType.False) return reader.GetBoolean();
            int value = reader.GetInt32();
            if (value is not (0 or 1)) throw new JsonException("Original serialized bool must be0/1.");
            return value != 0;
        }
        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteBooleanValue(value);
    }
}
