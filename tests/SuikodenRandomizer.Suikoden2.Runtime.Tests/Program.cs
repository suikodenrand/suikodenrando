using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Shared;

internal static partial class Program
{

    private static void Check(bool valid, string message)
    {
        if (!valid)
            throw new Exception(message);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static Il2CppStructArray<byte> Bytes(int count, int seed)
    {
        var bytes = new Il2CppStructArray<byte>(count);
        for (int i = 0; i < count; i++)
            bytes[i] = (byte)((seed + i) % 250);
        return bytes;
    }

    private static GAME_WORK Fixture(params byte[] roles)
    {
        const int count = 128;
        var game = new GAME_WORK
        {
            chara_data = new CHARA_DATA
            {
                c_kotei_dat = new Il2CppReferenceArray<C_KOTEI_DAT>(count),
                c_varia_dat = new Il2CppReferenceArray<C_VARIA_DAT>(count),
                ckd_info = new Il2CppSystem.Collections.Generic.List<Il2CppSystem.Collections.Generic.List<byte>>(),
                _serialized_ckd_info = new Il2CppSystem.Collections.Generic.List<IMPORT_GAME_DATA.NestDataClass<byte>>(),
                suki_value = new Il2CppStructArray<sbyte>(count)
            },
            party_data = new PARTY_DATA
            {
                party_cha_no = Bytes(8, 0),
                party_item = new Il2CppReferenceArray<PARTY_ITEM>(64)
            },
            ovit_data = new OVIT_DATA { bogu_data = new Il2CppReferenceArray<BOGU_DATA>(256) },
            c_teg_dat = new C_TEG_DAT { name = new Il2CppStructArray<int>(count) },
            arms_data = new Il2CppReferenceArray<ARMS_DATA>(count),
            chara_flag = Enumerable.Range(0, count).Select(i => (byte)(i % 7)).ToArray(),
            story_flag = new byte[] { 3, 17, 91, 128 }
        };
        for (int index = 0; index < 64; index++)
            game.party_data.party_item[index] = new PARTY_ITEM();
        for (int index = 0; index < 256; index++)
            game.ovit_data.bogu_data[index] = new BOGU_DATA
            {
                name = index,
                info = Bytes(2, 0),
                bonus = new Il2CppStructArray<sbyte>(7),
                atrb = Bytes(4, 0),
                set_status = Bytes(3, 0),
                blk_status = Bytes(3, 0),
                def_val = (sbyte)(index % 100),
                botch = (ushort)(index * 10)
            };
        foreach (var armor in game.ovit_data.bogu_data)
        {
            armor.info[0] = 127;
            armor.info[1] = 15;
        }
        for (int i = 0; i < count; i++)
        {
            game.chara_data.c_kotei_dat[i] = new C_KOTEI_DAT
            {
                seicyo_type = Bytes(8, i),
                monsyo_seigen = Bytes(8, i + 1),
                mon_zoku_aisyo = Bytes(8, i + 2),
                mon_kosu_type = Bytes(8, i + 3),
                soubi_henkou = (byte)i,
                soubi_kanou = 37,
                okori_panic = (byte)(i + 2)
            };
            var items = new Il2CppReferenceArray<PARTY_ITEM>(3);
            for (int n = 0; n < 3; n++)
                items[n] = new PARTY_ITEM { item_no = (byte)(i + n), use_cnt = (byte)(n + 1) };
            game.chara_data.c_varia_dat[i] = new C_VARIA_DAT
            {
                level = (byte)(1 + i % 70),
                exp = (ushort)(i * 101),
                now_hp = (ushort)(100 + i),
                max_hp = (ushort)(200 + i),
                mp = Bytes(4, i),
                para = Bytes(7, i + 1),
                buki_lv = (byte)(1 + i % 16),
                buki_mon = (byte)(i % 8),
                mon_eqp = Bytes(3, i + 2),
                bogu_eqp = Bytes(3, i + 3),
                item_eqp = items,
                todome = (ushort)(i + 4)
            };
            var row = new Il2CppSystem.Collections.Generic.List<byte>();
            row.Add((byte)i);
            row.Add((byte)(new[] { 49, 50, 72, 74 }.Contains(i) ? 0x60 : i == 26 ? 6 : 0));
            row.Add((byte)(i + 2));
            if (i == 26)
                game.chara_data.c_varia_dat[i].buki_lv = 0; // Class 6 uses a natural weapon at level zero.
            game.chara_data.ckd_info.Add(row);
            var mirror = new Il2CppSystem.Collections.Generic.List<byte>();
            mirror.AddRange(row);
            game.chara_data._serialized_ckd_info.Add(new IMPORT_GAME_DATA.NestDataClass<byte> { data = mirror });
            game.c_teg_dat.name[i] = 10000 + i;
            game.chara_data.suki_value[i] = (sbyte)(i % 100);
            game.arms_data[i] = new ARMS_DATA
            {
                name_1 = 20000 + i,
                name_2 = 21000 + i,
                name_3 = 22000 + i,
                info = Bytes(17, i),
                mon_no = (byte)(i % 10)
            };
        }
        SetParty(game, roles.Length == 0 ? new byte[] { 1, 80 } : roles);
        return game;
    }

    private static void SetParty(GAME_WORK game, params byte[] roles)
    {
        for (int i = 0; i < 8; i++)
            game.party_data.party_cha_no[i] = i < roles.Length ? roles[i] : (byte)0;
    }

    private static string Variables(CHARA_DATA d) => JsonSerializer.Serialize(d.c_varia_dat.Select(v => new { v.level, v.exp, v.now_hp, v.max_hp, mp = v.mp.ToArray(), para = v.para.ToArray(), v.buki_lv, v.buki_mon, runes = v.mon_eqp.ToArray(), armor = v.bogu_eqp.ToArray(), items = v.item_eqp.Select(x => new { x.item_no, x.use_cnt }).ToArray(), v.todome }));

    private static string Statics(CHARA_DATA d) => JsonSerializer.Serialize(new { info = d.ckd_info.Select(x => x.ToArray()).ToArray(), fixedRows = d.c_kotei_dat.Select(x => new { growth = x.seicyo_type.ToArray(), limit = x.monsyo_seigen.ToArray(), affinity = x.mon_zoku_aisyo.ToArray(), count = x.mon_kosu_type.ToArray(), x.soubi_henkou, x.soubi_kanou, x.okori_panic }).ToArray(), friendship = d.suki_value.ToArray() });

    private static string Arms(GAME_WORK game) => JsonSerializer.Serialize(game.arms_data.Select(x => new { x.name_1, x.name_2, x.name_3, info = x.info.ToArray(), x.mon_no }));

    private static Gsd2Runtime Start(string mode = "Shuffle", params byte[] roles)
    {
        Gsd2Plugin.Seed = "actual-linked-runtime";
        Gsd2Plugin.Mode = mode;
        Gsd2Plugin.Companions = "2,3,4,5,6";
        Gsd2Plugin.IncludeProtagonist = false;
        Gsd2Plugin.StartPoint = "Opening";
        OldSrcBase.game_work = Fixture(roles);
        Gsd2Graphics.IsReady = false;
        var runtime = new Gsd2Runtime();
        Gsd2Runtime.Current = runtime;
        runtime.BeginNewGame();

        runtime.ObserveNativeDataset();
        runtime.CompleteNativeNewGame();
        return runtime;
    }

    private static string BindingFile(string json) => Path.Combine(BepInEx.Paths.ConfigPath, "SuikodenRandomizer", "gsd2-campaigns", Gsd2Runtime.Hash(json) + ".json");

    private static Gsd2Runtime PendingCamp()
    {
        Gsd2Plugin.Seed = "actual-linked-camp";
        Gsd2Plugin.Mode = "Shuffle";
        Gsd2Plugin.IncludeProtagonist = false;
        Gsd2Plugin.StartPoint = Gsd2CampStart.Point;
        OldSrcBase.game_work = Fixture(1);
        Gsd2Graphics.IsReady = false;
        var runtime = new Gsd2Runtime();
        Gsd2Runtime.Current = runtime;
        runtime.BeginNewGame();

        runtime.ObserveNativeDataset();
        return runtime;
    }

    private static void ResetCampCollaborators()
    {
        Gsd2Plugin.JoiningWeaponLevel = "MatchRole";
        Gsd2Plugin.JoiningEquipment = "Donor";
        Gsd2CampStart.BeforeApply = null;
        Gsd2CampStart.Applications = 0;
        Gsd2CampNativeGuard.PlayerReady = true;
        Gsd2CampNativeGuard.RejectFresh = false;
        Gsd2CampNativeGuard.RejectMap = false;
        Gsd2CampNativeGuard.RejectPlayer = false;
        Gsd2CampNativeGuard.FreshChecks = 0;
        Gsd2CampNativeGuard.MapChecks = 0;
        Gsd2CampNativeGuard.PlayerChecks = 0;
        Gsd2RejectedSaveMirrorGuard.EnsureCalls = 0;
        Gsd2RejectedSaveMirrorGuard.RejectEnsure = false;
    }

    private static void SnapshotBindingConflicts()
    {
        const string snapshot = "identical-native-json";
        var first = Start("FixedChosen", 1);
        var firstGame = OldSrcBase.game_work;
        first.BeginSave();
        Check(
            first.BindSnapshot(snapshot) && first.BindSnapshot(snapshot),
            "An identical repeat binding was refused");
        string path = BindingFile(snapshot);
        var existing = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        existing.Remove("JoiningEquipment"); // Older bindings default to the donor policy.
        var roles = existing["CanonicalRoles"]!.AsObject();
        string key = roles.First().Key;
        var value = roles[key];
        roles.Remove(key);
        roles.Add(key, value); // Equivalent dictionary with a different order.
        File.WriteAllText(path, existing.ToJsonString(), System.Text.Encoding.Unicode);
        var originalBytes = File.ReadAllBytes(path);
        Check(first.BindSnapshot(snapshot), "A semantically identical legacy binding was refused");

        Gsd2Plugin.JoiningWeaponLevel = "Level1";
        var second = Start("FixedChosen", 1);
        second.BeginSave();
        Reject<InvalidDataException>(() => second.BindSnapshot(snapshot));
        Check(
            File.ReadAllBytes(path).SequenceEqual(originalBytes),
            "A conflicting policy modified an existing binding");

        const string race = "simultaneous-native-save";
        var successes = new bool[2];
        var contenders = new[] { first, second };
        using var barrier = new System.Threading.Barrier(2);
        System.Threading.Tasks.Parallel.For(0, 2, index =>
        {
            barrier.SignalAndWait();
            try
            {
                successes[index] = contenders[index].BindSnapshot(race);
            }
            catch (InvalidDataException)
            {
            }
        });
        Check(
            successes.Count(written => written) == 1,
            "Competing policies must produce exactly one successful binding");
        Check(
            contenders[Array.IndexOf(successes, true)].BindSnapshot(race),
            "The winning binding could not be reused");
        Reject<InvalidDataException>(() => contenders[Array.IndexOf(successes, false)].BindSnapshot(race));
        second.EndSave();
        OldSrcBase.game_work = firstGame;
        first.EndSave();
        var loaded = new Gsd2Runtime();
        loaded.PrepareLoad(snapshot);
        Check(
            loaded.ActiveJoiningWeaponLevel == first.ActiveJoiningWeaponLevel,
            "Reload picked the colliding campaign's policy");
    }

    private static void CampaignBindingPaths()
    {
        const string snapshot = "campaign-path-check";
        string root = BepInEx.Paths.ConfigPath;
        BepInEx.Paths.ConfigPath = Path.Combine(root, "path-check");
        string path = BindingFile(snapshot);
        string folder = Path.GetDirectoryName(path)!;
        string parent = Path.GetDirectoryName(folder)!;
        var runtime = new Gsd2Runtime();

        void Missing()
        {
            Check(Gsd2Runtime.ReadSavedSeed(snapshot) is null, "A missing binding supplied a seed");

            runtime.PrepareLoad(snapshot);
            runtime.CompleteLoad(true);
            Check(!runtime.IsAdmitted && !runtime.HoldNativeUpdate, "A genuine native save was blocked");
        }

        void Blocked<T>() where T : Exception
        {
            Reject<T>(() => Gsd2Runtime.ReadSavedSeed(snapshot));
            try
            {
                runtime.PrepareLoad(snapshot);
            }
            catch (T error)
            {
                // Gsd2LoadPatch catches a failed preparation and faults its owner.
                runtime.Fail(error.Message);
                Check(!runtime.IsAdmitted && runtime.HoldNativeUpdate, "An unreadable campaign was admitted");
                Reject<InvalidOperationException>(() => runtime.BeginSave());
                return;
            }
            throw new InvalidOperationException("An unreadable campaign was accepted as unbound");
        }
        try
        {
            Missing();
            Check(!Directory.Exists(BepInEx.Paths.ConfigPath), "A missing binding read created folders");
            Directory.CreateDirectory(BepInEx.Paths.ConfigPath);
            foreach (string blocker in new[] { parent, folder })
            {
                File.WriteAllText(blocker, "blocked");
                Blocked<InvalidDataException>();
                Check(
                    File.ReadAllText(blocker) == "blocked" &&
                    Directory.GetFileSystemEntries(Path.GetDirectoryName(blocker)!).Length == 1,
                    "A failed read changed the blocked folder");
                File.Delete(blocker);
                Directory.CreateDirectory(blocker);
            }
            Directory.CreateDirectory(path);
            Blocked<UnauthorizedAccessException>();
            Check(
                Directory.GetFileSystemEntries(path).Length == 0,
                "A failed read wrote into a directory at the JSON path");
            Directory.Delete(path);
            using (var locked = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Blocked<IOException>();
            File.WriteAllText(path, "{");
            Blocked<JsonException>();
            Check(File.ReadAllText(path) == "{", "A malformed binding was replaced");
            File.Delete(path);
            Missing();
            Check(Directory.GetFileSystemEntries(folder).Length == 0, "A binding read left unexpected files");
        }
        finally
        {
            BepInEx.Paths.ConfigPath = root;
        }
    }

    private static void Main()
    {
        Directory.CreateDirectory(BepInEx.Paths.ConfigPath);
        var tests = new (string Name, Action Run)[]
        {
            ("campaign reads distinguish absent, blocked, locked and malformed paths", CampaignBindingPaths),
            ("S2 equipment and rune adapter retains native gates and fixed character data", CharacterEquipmentLockChecks),
            ("identical S2 saves preserve the original binding across repeat and competing writes", SnapshotBindingConflicts),
            ("shuffled weapon starts follow the native role while donor identity and earned upgrades survive reload", () =>
            {
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "role-weapon-regression";
                Gsd2Plugin.IncludeProtagonist = false;
                Gsd2Plugin.StartPoint = "Opening";
                var game = Fixture(1, 80);
                OldSrcBase.game_work = game;
                var original = game.chara_data;
                var arms = game.arms_data;
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();
                // Character 26 has a level-zero natural weapon. Both sides of this swap need weapons that can be sharpened.
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value && p.Key != 26 && p.Value != 26);
                int role = pair.Key, donor = pair.Value;
                original.c_varia_dat[role].buki_lv = 2;
                original.c_varia_dat[donor].buki_lv = 13;
                var expected = Gsd2FighterRecord.Capture(original.c_varia_dat[donor]);
                expected.WeaponLevel = 2;

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                Check(
                    JsonSerializer.Serialize(Gsd2FighterRecord.Capture(game.chara_data.c_varia_dat[role])) == JsonSerializer.Serialize(expected),
                    "Weapon normalization changed donor stats/runes/equipment or retained late weapon13");
                Check(
                    game.arms_data[role].name_1 == arms[donor].name_1 && game.arms_data[role].info[0] == arms[donor].info[0],
                    "Weapon normalization replaced donor weapon identity");
                Check(
                    original.c_varia_dat[donor].buki_lv == 13 && original.c_varia_dat[role].buki_lv == 2,
                    "Original native weapon starts were mutated");
                Check(
                    Gsd2Plugin.PluginLog.Lines.Any(line => line.Contains("role=" + role + "; donor=" + donor + "; nativeRole=2; donorBefore=13; after=2; policy=MatchRole")),
                    "Joining weapon log omitted native/donor/policy values");
                game.chara_data.c_varia_dat[role].buki_lv = 12;
                runtime.CompleteNativeNewGame();
                runtime.Tick();
                Check(game.chara_data.c_varia_dat[role].buki_lv == 12, "Repeated initialization erased sharpening");

                runtime.BeginSave();
                runtime.BindSnapshot("role-weapon-save");
                var saved = Gsd2NativeData.Characters(game.chara_data);
                runtime.EndSave();
                var binding = JsonNode.Parse(File.ReadAllText(BindingFile("role-weapon-save")))!;
                Check(
                    binding["JoiningWeaponLevel"]!.GetValue<string>() == "MatchRole",
                    "Weapon policy was not bound to the save");

                Gsd2Plugin.JoiningWeaponLevel = "Level1";
                OldSrcBase.game_work = Fixture(1, 80);
                OldSrcBase.game_work.chara_data = saved;
                var loaded = new Gsd2Runtime();
                loaded.PrepareLoad("role-weapon-save");
                loaded.CompleteLoad(true);
                loaded.Tick();
                Check(
                    loaded.ActiveJoiningWeaponLevel == "MatchRole" &&
                    OldSrcBase.game_work.chara_data.c_varia_dat[role].buki_lv == 12,
                    "Reload applied current config or reset saved sharpening");
            }),
            ("Level1 preserves protected protagonist rows and native natural weapons", () =>
            {
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "level-one-protection";
                Gsd2Plugin.IncludeProtagonist = true;
                Gsd2Plugin.StartPoint = "Opening";

                Gsd2Plugin.JoiningWeaponLevel = "Level1";
                var game = Fixture(1, 80);
                OldSrcBase.game_work = game;
                var original = game.chara_data;
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                foreach (var pair in runtime.Profile.Assignments)
                {
                    byte expected = pair.Key == 1 || pair.Value == 1 || pair.Key >= 80 ? original.c_varia_dat[pair.Key].buki_lv : pair.Value == 26 ? (byte)0 : (byte)1;
                    Check(
                        game.chara_data.c_varia_dat[pair.Key].buki_lv == expected,
                        "Level1 damaged protected/natural weapon semantics at role " + pair.Key);
                }

                Check(
                    runtime.Profile.Assignments.Any(pair => pair.Value == 26 && pair.Key != 1),
                    "Fixture never exercised natural donor");
                Gsd2Plugin.JoiningWeaponLevel = "MatchRole";
                game = Fixture(1, 80);
                OldSrcBase.game_work = game;
                runtime = new Gsd2Runtime();
                runtime.BeginNewGame();
                int armedRole = runtime.Profile.Assignments.First(pair => pair.Key != 1 && pair.Value != 1 && pair.Value != 26).Key;
                game.chara_data.c_varia_dat[armedRole].buki_lv = 0;

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                Check(
                    game.chara_data.c_varia_dat[armedRole].buki_lv == 1,
                    "Armed donor inherited invalid native-role weapon0");
            }),
            ("fixed weapons initialize on first role assignment then retain sharpening across moves and saves", () =>
            {
                Gsd2Plugin.Mode = "FixedChosen";
                Gsd2Plugin.Seed = "fixed-weapon-assignment";
                Gsd2Plugin.Companions = "2,3,4,5,6";
                Gsd2Plugin.StartPoint = "Opening";
                var game = Fixture(1);
                game.chara_data.c_varia_dat[2].buki_lv = 13;
                game.chara_data.c_varia_dat[3].buki_lv = 14;
                OldSrcBase.game_work = game;
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                game.chara_data.c_varia_dat[7].buki_lv = 4;
                SetParty(game, 1, 7);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(7) == 2 && game.chara_data.c_varia_dat[7].buki_lv == 4,
                    "Fixed donor retained late weapon or ignored native event role start");
                game.chara_data.c_varia_dat[7].buki_lv = 9;
                SetParty(game, 1, 8);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(8) == 2 && game.chara_data.c_varia_dat[8].buki_lv == 9,
                    "Fixed donor weapon reset when assigned another role");
                SetParty(game, 1, 7);
                runtime.Tick();
                Check(game.chara_data.c_varia_dat[7].buki_lv == 9, "Fixed donor sharpening reset on return");

                runtime.BeginSave();
                runtime.BindSnapshot("fixed-weapon-save");
                var saved = Gsd2NativeData.Characters(game.chara_data);
                runtime.EndSave();
                var node = JsonNode.Parse(File.ReadAllText(BindingFile("fixed-weapon-save")))!;
                Check(
                    node["JoiningWeaponInitializedDonors"]!.AsArray().Select(x => x!.GetValue<int>()).SequenceEqual(new[] { 2 }),
                    "Fixed save did not distinguish first assignment from unused donors");

                Gsd2Plugin.JoiningWeaponLevel = "Level1";
                OldSrcBase.game_work = Fixture(1, 7);
                game = OldSrcBase.game_work;
                game.chara_data = saved;
                var loaded = new Gsd2Runtime();
                loaded.PrepareLoad("fixed-weapon-save");
                loaded.CompleteLoad(true);
                Check(game.chara_data.c_varia_dat[7].buki_lv == 9, "Fixed reload reset upgraded weapon");

                game.chara_data.c_varia_dat[9].buki_lv = 5;
                SetParty(game, 1, 7, 9);
                loaded.Tick();
                Check(
                    loaded.MapDisplayId(9) == 3 && game.chara_data.c_varia_dat[9].buki_lv == 5,
                    "Unused fixed donor did not use saved MatchRole policy at its first assignment");
            }),
            ("legacy bindings keep prior and unassigned donor weapons despite new configuration", () =>
            {
                var runtime = Start("FixedChosen", 1, 7);
                var game = OldSrcBase.game_work;
                game.chara_data.c_varia_dat[7].buki_lv = 12;

                runtime.BeginSave();
                runtime.BindSnapshot("legacy-weapon-save");
                var saved = Gsd2NativeData.Characters(game.chara_data);
                runtime.EndSave();
                string path = BindingFile("legacy-weapon-save");
                var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                node.Remove("JoiningWeaponLevel");
                node.Remove("JoiningWeaponInitializedDonors");
                node["Fighters"]!["3"]!["WeaponLevel"] = 14;
                File.WriteAllText(path, node.ToJsonString());

                Gsd2Plugin.JoiningWeaponLevel = "Level1";
                OldSrcBase.game_work = Fixture(1, 7);
                game = OldSrcBase.game_work;
                game.chara_data = saved;
                var loaded = new Gsd2Runtime();
                loaded.PrepareLoad("legacy-weapon-save");
                loaded.CompleteLoad(true);
                game.chara_data.c_varia_dat[8].buki_lv = 2;
                SetParty(game, 1, 7, 8);
                loaded.Tick();
                Check(
                    loaded.ActiveJoiningWeaponLevel == "Donor" &&
                    game.chara_data.c_varia_dat[7].buki_lv == 12 &&
                    game.chara_data.c_varia_dat[8].buki_lv == 14,
                    "Legacy binding was retroactively normalized");
                loaded.BeginSave();
                loaded.BindSnapshot("legacy-weapon-resave");
                loaded.EndSave();
                Check(
                    JsonNode.Parse(File.ReadAllText(BindingFile("legacy-weapon-resave")))!["JoiningWeaponLevel"]!.GetValue<string>() == "Donor",
                    "Legacy compatibility policy was lost on resave");
            }),
            ("invalid saved weapon policies and initialized donor records are rejected", () =>
            {
                var runtime = Start("FixedChosen", 1, 7);

                runtime.BeginSave();
                runtime.BindSnapshot("bad-weapon-binding");
                runtime.EndSave();
                string path = BindingFile("bad-weapon-binding"), original = File.ReadAllText(path);
                foreach (string policy in new[]
                {
                    "",
                    "Level13",
                    "matchrole"
                }

                )
                {
                    var node = JsonNode.Parse(original)!;
                    node["JoiningWeaponLevel"] = policy;
                    File.WriteAllText(path, node.ToJsonString());
                    Reject<InvalidDataException>(() => new Gsd2Runtime().PrepareLoad("bad-weapon-binding"));
                }

                foreach (int[] ids in new[]
                {
                    new[]
                    {
                        2,
                        2
                    },
                    new[]
                    {
                        127
                    },
                    Array.Empty<int>()
                }

                )
                {
                    var node = JsonNode.Parse(original)!;
                    node["JoiningWeaponInitializedDonors"] = JsonSerializer.SerializeToNode(ids);
                    File.WriteAllText(path, node.ToJsonString());
                    Reject<InvalidDataException>(() => new Gsd2Runtime().PrepareLoad("bad-weapon-binding"));
                }
            }),
            ("new game projects detached donor records once without touching canonical party or flags", () =>
            {
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "actual-linked-runtime";
                Gsd2Plugin.IncludeProtagonist = false;
                Gsd2Plugin.StartPoint = "Opening";
                var game = Fixture(1, 80, 2);
                OldSrcBase.game_work = game;
                var original = game.chara_data;
                var originalNames = game.c_teg_dat.name;
                var originalArms = game.arms_data;
                string fixedBefore = Statics(original), varsBefore = Variables(original), armsBefore = Arms(game);
                byte[] flags = (byte[])game.chara_flag.Clone(), story = (byte[])game.story_flag.Clone(), party = game.party_data.party_cha_no.ToArray();
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();
                Check(!runtime.HoldNativeUpdate, "Uninitialized opening was blocked");

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value && p.Key > 1 && p.Value > 1);
                int role = pair.Key, donor = pair.Value;
                Check(game.chara_data.Pointer != original.Pointer, "Original data was published directly");
                Check(game.chara_data.c_varia_dat[role].level == original.c_varia_dat[donor].level, "Donor start missing");
                Check(
                    game.chara_data.c_kotei_dat[role].seicyo_type[0] == original.c_kotei_dat[donor].seicyo_type[0],
                    "Growth template not projected");
                Check(
                    game.arms_data[role].name_1 == originalArms[donor].name_1 &&
                    game.arms_data[role].info[0] == originalArms[donor].info[0],
                    "Weapon template missing");
                Check(game.c_teg_dat.name[role] == originalNames[donor], "Donor name missing");
                Check(
                    Statics(original) == fixedBefore && Variables(original) == varsBefore,
                    "Imported original template mutated");
                Check(
                    flags.SequenceEqual(game.chara_flag) &&
                    story.SequenceEqual(game.story_flag) &&
                    party.SequenceEqual(game.party_data.party_cha_no),
                    "Canonical membership/story/party identity changed");
                game.chara_data.c_varia_dat[role].level = 77;
                game.chara_data.c_varia_dat[role].now_hp = 123;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 201;
                game.arms_data[role].info[0] = 219;
                runtime.CompleteNativeNewGame();

                runtime.ObserveNativeDataset();
                runtime.Tick();
                Check(
                    game.chara_data.c_varia_dat[role].level == 77 && game.chara_data.c_varia_dat[role].bogu_eqp[0] == 201,
                    "Repeated boundary reset earned state");
                Check(originalArms[donor].info[0] != (byte)219, "Projected weapon aliases imported weapon bytes");
                Check(
                    armsBefore == JsonSerializer.Serialize(originalArms.Select(x => new { x.name_1, x.name_2, x.name_3, info = x.info.ToArray(), x.mon_no })),
                    "Original arms changed");
            }),
            ("final native boundary refreshes late static changes without mutating original templates", () =>
            {
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "late-native-initialization";
                Gsd2Plugin.IncludeProtagonist = false;
                Gsd2Plugin.StartPoint = "Opening";
                var game = Fixture(1, 80, 2);
                OldSrcBase.game_work = game;
                Gsd2Graphics.IsReady = false;
                var original = game.chara_data;
                var originalNames = game.c_teg_dat.name;
                var originalArms = game.arms_data;
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();

                runtime.ObserveNativeDataset();
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value);
                int role = pair.Key, donor = pair.Value;
                original.c_kotei_dat[donor].seicyo_type[0] = 222;
                original.ckd_info[donor][0] = 221;
                originalNames[donor] = 34567;
                originalArms[donor].name_1 = 45678;
                originalArms[donor].info[0] = 219;
                original.c_kotei_dat[role].seicyo_type[0] = 223;
                original.ckd_info[role][0] = 220;
                originalNames[role] = 34568;
                originalArms[role].name_1 = 45679;
                originalArms[role].info[0] = 218;
                original.c_varia_dat[donor].now_hp = 977;
                string statics = Statics(original), vars = Variables(original), names = JsonSerializer.Serialize(originalNames.ToArray());
                Func<string> originalWeaponState = () => JsonSerializer.Serialize(originalArms.Select(x => new { x.name_1, x.name_2, x.name_3, info = x.info.ToArray(), x.mon_no }));
                string weapons = originalWeaponState();
                Check(
                    ReferenceEquals(game.chara_data, original),
                    "Native initialization fixture replaced the dataset instead of mutating its rows");
                runtime.CompleteNativeNewGame();
                Check(
                    game.chara_data.c_kotei_dat[role].seicyo_type[0] == 222 &&
                    game.chara_data.ckd_info[role][0] == 221 &&
                    game.c_teg_dat.name[role] == 34567 &&
                    game.arms_data[role].name_1 == 45678 &&
                    game.arms_data[role].info[0] == 219,
                    "Projection used an early cached static template");
                Check(game.chara_data.c_varia_dat[role].now_hp == 977, "Projection omitted the late native donor start");

                game.chara_data.c_varia_dat[role].now_hp = 33;
                runtime.CompleteNativeNewGame();
                Check(game.chara_data.c_varia_dat[role].now_hp == 33, "Duplicate final boundary reapplied native starts");

                runtime.BeginSave();
                Check(
                    game.chara_data.c_kotei_dat[role].seicyo_type[0] == 223 &&
                    game.chara_data.ckd_info[role][0] == 220 &&
                    game.c_teg_dat.name[role] == 34568 &&
                    game.arms_data[role].name_1 == 45679 &&
                    game.arms_data[role].info[0] == 218,
                    "Canonical save lost late original role statics");
                Check(
                    game.chara_data.c_kotei_dat[donor].seicyo_type[0] == 222 &&
                    game.c_teg_dat.name[donor] == 34567 &&
                    game.arms_data[donor].name_1 == 45678,
                    "Canonical save lost late original donor statics");
                Check(
                    game.chara_data.c_varia_dat[role].now_hp == 33,
                    "Canonical save reset progression after the native boundary");
                runtime.EndSave();
                Check(
                    Statics(original) == statics &&
                    Variables(original) == vars &&
                    JsonSerializer.Serialize(originalNames.ToArray()) == names &&
                    originalWeaponState() == weapons,
                    "Projection or save mutated the final original templates");
            }),
            ("first autosave after native initialization binds donor starts before graphics are ready", () =>
            {
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "first-native-autosave";
                Gsd2Plugin.IncludeProtagonist = false;
                Gsd2Plugin.StartPoint = "Opening";
                var game = Fixture(1, 80, 2);
                OldSrcBase.game_work = game;
                Gsd2Graphics.IsReady = false;
                var original = game.chara_data;
                var runtime = new Gsd2Runtime();
                runtime.BeginNewGame();

                runtime.ObserveNativeDataset();
                Reject<InvalidOperationException>(() => runtime.BeginSave());
                Check(ReferenceEquals(game.chara_data, original), "Pending save changed native tables");

                runtime.CompleteNativeNewGame();
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value);
                int role = pair.Key, donor = pair.Value;
                Check(
                    runtime.TablesReady && !runtime.IsActive && runtime.HoldNativeUpdate,
                    "Autosave fixture did not precede graphics readiness");

                runtime.BeginSave();
                Check(
                    game.chara_data.c_varia_dat[role].now_hp == 100 + donor &&
                    game.chara_data.c_varia_dat[role].bogu_eqp[0] == donor + 3,
                    "Initial autosave omitted initialized donor starts");
                Check(
                    game.chara_data.ckd_info[role][0] == role &&
                    game.chara_data.c_kotei_dat[role].seicyo_type[0] == role &&
                    game.c_teg_dat.name[role] == 10000 + role &&
                    game.arms_data[role].name_1 == 20000 + role,
                    "Initial autosave leaked projected static tables");
                string json = JsonSerializer.Serialize(new { variables = JsonNode.Parse(Variables(game.chara_data)), statics = JsonNode.Parse(Statics(game.chara_data)), names = game.c_teg_dat.name.ToArray(), arms = JsonNode.Parse(Arms(game)) });
                runtime.BindSnapshot(json);
                var binding = JsonNode.Parse(File.ReadAllText(BindingFile(json)))!;
                Check(
                    binding["Initialized"]!.GetValue<bool>() &&
                    binding["SaveIdentity"]!.GetValue<string>() == Gsd2Runtime.Hash(json),
                    "Initial autosave binding was missing or not bound to its native JSON");
                var saved = Gsd2NativeData.Characters(game.chara_data);
                var names = Gsd2NativeData.Names(game.c_teg_dat.name);
                var arms = Gsd2NativeData.Arms(game.arms_data);
                runtime.EndSave();
                OldSrcBase.game_work = Fixture(1, 80, 2);
                game = OldSrcBase.game_work;
                game.chara_data = saved;
                game.c_teg_dat.name = names;
                game.arms_data = arms;
                Gsd2Plugin.Seed = "ignored-after-autosave";
                var loaded = new Gsd2Runtime();
                loaded.PrepareLoad(json);
                loaded.CompleteLoad(true);
                Check(
                    loaded.Profile.Seed == "first-native-autosave" &&
                    game.chara_data.c_varia_dat[role].now_hp == 100 + donor &&
                    game.chara_data.c_varia_dat[role].bogu_eqp[0] == donor + 3,
                    "Reload did not retain the first autosave donor starts");
                game.chara_data.c_varia_dat[role].now_hp = 29;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 237;
                loaded.CompleteNativeNewGame();
                loaded.Tick();
                loaded.CompleteNativeNewGame();
                Check(
                    game.chara_data.c_varia_dat[role].now_hp == 29 && game.chara_data.c_varia_dat[role].bogu_eqp[0] == 237,
                    "Reload reapplied donor starts over earned progress");
            }),
            ("chapter readiness gate waits for graphics and remains fault-closed", () =>
            {
                var runtime = Start();
                Check(
                    runtime.IsAdmitted && runtime.TablesReady && !runtime.IsActive && runtime.HoldNativeUpdate,
                    "Prepared state advanced original chapter before resources");
                Gsd2Graphics.IsReady = true;
                Check(runtime.IsActive && !runtime.HoldNativeUpdate, "Ready graphics did not open gate");

                runtime.BeginSave();
                Check(runtime.TablesReady, "Save discarded admitted projection");

                runtime.EndSave();
                Check(runtime.IsActive && !runtime.HoldNativeUpdate, "Save did not restore readiness");

                runtime.Fail("test fault");
                Check(runtime.HoldNativeUpdate && !runtime.IsActive, "Fault did not stop native chapter");
                var native = new Gsd2Runtime();
                native.PrepareLoad("unbound-gate");
                native.CompleteLoad(true);
                Check(!native.HoldNativeUpdate && !native.IsAdmitted, "Unbound original save was paused");
            }),
            ("save temporarily publishes canonical static names/arms and restores exact projected objects", () =>
            {
                var runtime = Start();
                var game = OldSrcBase.game_work;
                var projected = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                int role = runtime.Profile.Assignments.First(p => p.Key != p.Value).Key;
                game.chara_data.c_varia_dat[role].now_hp = 57;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 223;

                runtime.BeginSave();
                Check(game.chara_data.Pointer != projected.Pointer, "Save used projected static table");
                Check(
                    game.c_teg_dat.name[role] == 10000 + role &&
                    game.arms_data[role].name_1 == 20000 + role &&
                    game.chara_data.ckd_info[role][0] == role,
                    "Save leaked donor static data");
                Check(
                    game.chara_data.c_varia_dat[role].now_hp == 57 && game.chara_data.c_varia_dat[role].bogu_eqp[0] == 223,
                    "Save lost earned progression");
                Reject<InvalidOperationException>(() => runtime.BeginSave());
                runtime.BindSnapshot("save-canonical");
                runtime.EndSave();
                runtime.EndSave();
                Check(
                    ReferenceEquals(game.chara_data, projected) &&
                    ReferenceEquals(game.c_teg_dat.name, names) &&
                    ReferenceEquals(game.arms_data, arms),
                    "Save cleanup did not restore exact published ownership");
                Check(File.Exists(BindingFile("save-canonical")), "Save binding not written");
                Reject<InvalidOperationException>(() => runtime.BindSnapshot("outside-scope"));
            }),
            ("load restores saved profile while ignoring changed config and never reapplies donor starts", () =>
            {
                var first = Start();
                var game = OldSrcBase.game_work;
                int role = first.Profile.Assignments.First(p => p.Key != p.Value).Key;
                string fingerprint = first.Profile.Fingerprint;
                game.chara_data.c_varia_dat[role].now_hp = 31;
                game.chara_data.c_varia_dat[role].level = 88;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 230;
                first.BeginSave();
                first.BindSnapshot("earned-save");
                var loaded = Gsd2NativeData.Characters(game.chara_data);
                var loadedNames = Gsd2NativeData.Names(game.c_teg_dat.name);
                var loadedArms = Gsd2NativeData.Arms(game.arms_data);
                first.EndSave();
                Gsd2Plugin.Mode = "FixedChosen";
                Gsd2Plugin.Companions = "invalid";
                Gsd2Plugin.Seed = "different-config";
                Gsd2Plugin.StartPoint = "different-config";
                OldSrcBase.game_work = Fixture(1, 80);
                OldSrcBase.game_work.chara_data = loaded;
                OldSrcBase.game_work.c_teg_dat.name = loadedNames;
                OldSrcBase.game_work.arms_data = loadedArms;
                var next = new Gsd2Runtime();
                next.PrepareLoad("earned-save");
                next.CompleteLoad(true);
                Check(
                    next.Profile.Fingerprint == fingerprint && next.ActiveStartPoint == "Opening",
                    "Current config overrode saved identity");
                Check(
                    OldSrcBase.game_work.chara_data.c_varia_dat[role].now_hp == 31 &&
                    OldSrcBase.game_work.chara_data.c_varia_dat[role].level == 88 &&
                    OldSrcBase.game_work.chara_data.c_varia_dat[role].bogu_eqp[0] == 230,
                    "Load reset HP/equipment/level");
                Check(next.HoldNativeUpdate, "Load did not wait for donor resources");
                Gsd2Graphics.IsReady = true;
                Check(next.IsActive && !next.HoldNativeUpdate, "Loaded resources never admitted");
            }),
            ("fixed departure and return transfer earned fighter state with canonical role IDs intact", () =>
            {
                var runtime = Start("FixedChosen", 1, 7, 8);
                var game = OldSrcBase.game_work;
                Check(runtime.MapDisplayId(7) == 2 && runtime.MapDisplayId(8) == 3, "Initial fixed order wrong");

                game.chara_data.c_varia_dat[7].now_hp = 19;
                game.chara_data.c_varia_dat[7].bogu_eqp[0] = 202;
                SetParty(game, 1, 9, 8);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(9) == 2 &&
                    game.chara_data.c_varia_dat[9].now_hp == 19 &&
                    game.chara_data.c_varia_dat[9].bogu_eqp[0] == 202,
                    "Vacated fighter record reset");
                SetParty(game, 1, 7, 8);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(7) == 2 && game.chara_data.c_varia_dat[7].now_hp == 19,
                    "Returning role lost fighter state");
                Check(
                    game.party_data.party_cha_no[1] == 7 && game.party_data.party_cha_no[2] == 8,
                    "Fixed roster changed story IDs");
            }),
            ("six nonhero roles borrow display hero without copying hero combat state and reclaim safely", () =>
            {
                var runtime = Start("FixedChosen", 7, 8, 9, 10, 11, 12);
                var game = OldSrcBase.game_work;
                Check(
                    runtime.MapDisplayId(12) == 1 && !Enumerable.Range(0, 6).Any(i => game.party_data.party_cha_no[i] == 1),
                    "Display borrowing inserted canonical protagonist");
                Check(
                    game.chara_data.c_varia_dat[12].level == 13 && game.chara_data.c_varia_dat[12].now_hp == 112,
                    "Borrowed role received hero combat data");
                game.chara_data.c_varia_dat[12].now_hp = 39;
                game.chara_data.c_varia_dat[12].bogu_eqp[0] = 207;
                SetParty(game, 1, 7, 8, 9, 10, 11);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(1) == 1 && game.chara_data.c_varia_dat[12].now_hp == 39,
                    "Hero return clobbered borrowed role progression");
                SetParty(game, 7, 8, 9, 10, 11, 12);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(12) == 1 &&
                    game.chara_data.c_varia_dat[12].now_hp == 39 &&
                    game.chara_data.c_varia_dat[12].bogu_eqp[0] == 207,
                    "Reborrowing reset canonical borrowed-role state");
            }),
            ("reordering a fixed party keeps its character table and graphics ready", () =>
            {
                var runtime = Start("FixedChosen", 1, 7, 8);
                var game = OldSrcBase.game_work;
                var characters = game.chara_data;
                Gsd2Graphics.IsReady = true;
                Check(!runtime.HoldNativeUpdate, "Fixture must start with an active party.");
                SetParty(game, 1, 8, 7);
                runtime.Tick();
                Check(runtime.MapDisplayId(7) == 2 && runtime.MapDisplayId(8) == 3, "Reordering reassigned fighters.");
                Check(ReferenceEquals(game.chara_data, characters), "Reordering replaced the live character table.");
                Check(Gsd2Graphics.IsReady && !runtime.HoldNativeUpdate, "Reordering interrupted chapter updates.");
            }),
            ("departed fixed roles restore canonical growth and character metadata", () =>
            {
                var runtime = Start("FixedChosen", 1, 7);
                var game = OldSrcBase.game_work;
                Check(game.chara_data.ckd_info[7][0] == 2, "Fixture did not project role7");
                SetParty(game, 1, 8);
                runtime.Tick();
                Check(
                    game.chara_data.ckd_info[7][0] == 7 && game.chara_data.c_kotei_dat[7].seicyo_type[0] == 7,
                    "Departed role retained stale donor metadata/growth");
                Check(
                    game.c_teg_dat.name[7] == 10007 && game.arms_data[7].name_1 == 20007,
                    "Departed role retained donor names/weapon templates");
            }),
            ("canonical large-role formation class survives fixed donor presentation", () =>
            {
                var runtime = Start("FixedChosen", 1, 49);
                var game = OldSrcBase.game_work;
                Check(
                    (game.chara_data.ckd_info[49][1] & 0x60) == 0x60,
                    "Fixed donor projection removed native canonical two-cell reservation");
            }),
            ("save preserves live friendship changes alongside earned combat state", () =>
            {
                var runtime = Start();
                var game = OldSrcBase.game_work;
                game.chara_data.suki_value[7] = 91;

                runtime.BeginSave();
                Check(
                    game.chara_data.suki_value[7] == 91,
                    "Canonical save reset live friendship values to new-game baseline");
                runtime.EndSave();
            }),
            ("borrowed protagonist preserves natural-weapon metadata with legal weapon level zero", () =>
            {
                var runtime = Start("FixedChosen", 7, 8, 9, 10, 11, 26);
                var game = OldSrcBase.game_work;
                Check(runtime.MapDisplayId(26) == 1, "Fixture did not borrow protagonist for original animal role");
                Check(game.chara_data.c_varia_dat[26].buki_lv == 0, "Native natural-weapon level0 was rejected or reset");
                Check(
                    (game.chara_data.ckd_info[26][1] & 15) == 6,
                    "KeepCanonical mixed hero combat metadata with natural-weapon level0, risking native arms table underflow");
            }),
            ("normal fighter and borrowed canonical role preserve separate progress across repeated handoffs", () =>
            {
                var runtime = Start("FixedChosen", 1, 7, 8, 9, 10, 11);
                var game = OldSrcBase.game_work;
                Check(
                    runtime.MapDisplayId(11) == 6 && game.chara_data.c_varia_dat[11].now_hp == 106,
                    "Fixture lacked distinct donor6 initial state");
                game.chara_data.c_varia_dat[11].now_hp = 17;
                game.chara_data.c_varia_dat[11].bogu_eqp[0] = 211;
                SetParty(game, 1, 7, 8, 9, 10, 12);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(12) == 6 && game.chara_data.c_varia_dat[12].now_hp == 17,
                    "Normal fighter progression did not transfer");
                Check(
                    game.chara_data.c_varia_dat[11].now_hp == 111 && game.chara_data.c_varia_dat[11].bogu_eqp[0] == 14,
                    "Departing role did not restore its distinct canonical state");
                SetParty(game, 7, 8, 9, 10, 12, 11);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(11) == 1 &&
                    game.chara_data.c_varia_dat[11].now_hp == 111 &&
                    game.chara_data.c_varia_dat[11].bogu_eqp[0] == 14,
                    "Borrowed hero reused prior donor6 stats/equipment");
                game.chara_data.c_varia_dat[11].now_hp = 29;
                game.chara_data.c_varia_dat[11].bogu_eqp[0] = 217;
                SetParty(game, 1, 7, 8, 9, 10, 11);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(11) == 6 &&
                    game.chara_data.c_varia_dat[11].now_hp == 17 &&
                    game.chara_data.c_varia_dat[11].bogu_eqp[0] == 211,
                    "Returning normal fighter lost its separate record");
                SetParty(game, 1, 7, 8, 9, 10, 12);
                runtime.Tick();
                SetParty(game, 7, 8, 9, 10, 12, 11);
                runtime.Tick();
                Check(
                    runtime.MapDisplayId(11) == 1 &&
                    game.chara_data.c_varia_dat[11].now_hp == 29 &&
                    game.chara_data.c_varia_dat[11].bogu_eqp[0] == 217,
                    "Borrowed canonical progress was reset on second interval");
                Check(
                    game.chara_data.c_varia_dat[12].now_hp == 17 && game.chara_data.c_varia_dat[1].now_hp == 101,
                    "Borrowing contaminated donor6 or canonical hero state");
            }),
            ("fixed borrowed progress persists across an actual binding save/load", () =>
            {
                var runtime = Start("FixedChosen", 7, 8, 9, 10, 11, 12);
                var game = OldSrcBase.game_work;
                Check(runtime.MapDisplayId(12) == 1, "Fixture lacked borrowed hero");

                game.chara_data.c_varia_dat[12].now_hp = 37;
                game.chara_data.c_varia_dat[12].bogu_eqp[0] = 231;

                runtime.BeginSave();
                runtime.BindSnapshot("borrowed-save");
                var loaded = Gsd2NativeData.Characters(game.chara_data);
                var names = Gsd2NativeData.Names(game.c_teg_dat.name);
                var arms = Gsd2NativeData.Arms(game.arms_data);
                runtime.EndSave();
                OldSrcBase.game_work = Fixture(7, 8, 9, 10, 11, 12);
                game = OldSrcBase.game_work;
                game.chara_data = loaded;
                game.c_teg_dat.name = names;
                game.arms_data = arms;
                Gsd2Plugin.Mode = "Shuffle";
                Gsd2Plugin.Seed = "new-config";
                var restored = new Gsd2Runtime();
                restored.PrepareLoad("borrowed-save");
                restored.CompleteLoad(true);
                Check(
                    restored.MapDisplayId(12) == 1 &&
                    game.chara_data.c_varia_dat[12].now_hp == 37 &&
                    game.chara_data.c_varia_dat[12].bogu_eqp[0] == 231,
                    "Borrowed canonical state did not survive load");
                SetParty(game, 1, 7, 8, 9, 10, 11);
                restored.Tick();
                SetParty(game, 7, 8, 9, 10, 11, 12);
                restored.Tick();
                Check(
                    game.chara_data.c_varia_dat[12].now_hp == 37 && game.chara_data.c_varia_dat[12].bogu_eqp[0] == 231,
                    "Loaded borrowed state failed later handoff");
            }),
            ("return to title retires an active projection, preserves progress, and admits one fresh new game", () =>
            {
                var runtime = Start();
                var game = OldSrcBase.game_work;
                int role = runtime.Profile.Assignments.First(p => p.Key != p.Value).Key;
                game.chara_data.c_varia_dat[role].now_hp = 23;
                game.chara_data.c_varia_dat[role].level = 61;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 233;
                game.chara_data.suki_value[7] = 88;
                Gsd2Graphics.IsReady = true;
                Check(runtime.IsActive && runtime.MapDisplayId(role) != role, "Fixture was not an active mapped campaign");

                runtime.CancelPendingNewGame();
                Check(
                    !runtime.IsAdmitted &&
                    !runtime.TablesReady &&
                    !runtime.IsActive &&
                    !runtime.HoldNativeUpdate &&
                    runtime.MapDisplayId(role) == role,
                    "Return to title retained campaign admission, mappings or chapter gate");
                Check(
                    game.chara_data.ckd_info[role][0] == role && game.chara_data.c_kotei_dat[role].seicyo_type[0] == role,
                    "Return to title retained donor character templates");
                Check(
                    game.c_teg_dat.name[role] == 10000 + role &&
                    game.arms_data[role].name_1 == 20000 + role &&
                    game.arms_data[role].info[0] == role,
                    "Return to title retained donor name/weapon tables");
                Check(
                    game.chara_data.c_varia_dat[role].now_hp == 23 &&
                    game.chara_data.c_varia_dat[role].level == 61 &&
                    game.chara_data.c_varia_dat[role].bogu_eqp[0] == 233 &&
                    game.chara_data.suki_value[7] == 88,
                    "Return to title reset earned combat or friendship state");
                runtime.CancelPendingNewGame();
                Check(!runtime.IsAdmitted && !runtime.HoldNativeUpdate, "Repeated title retirement was not harmless");

                Gsd2Plugin.Seed = "fresh-after-title";
                runtime.BeginNewGame();
                OldSrcBase.game_work = Fixture(1, 80);

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                game = OldSrcBase.game_work;
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value);
                Check(
                    runtime.Profile.Seed == "fresh-after-title" &&
                    game.chara_data.c_varia_dat[pair.Key].now_hp == 100 + pair.Value,
                    "Subsequent new game retained old campaign progression or mapping");
                game.chara_data.c_varia_dat[pair.Key].now_hp = 41;
                runtime.CompleteNativeNewGame();
                Check(
                    game.chara_data.c_varia_dat[pair.Key].now_hp == 41,
                    "Fresh new game initialized donor starts more than once");
            }),
            ("unbound saves leave native data untouched and wrong-build/profile bindings are rejected", () =>
            {
                OldSrcBase.game_work = Fixture(1, 80);
                var game = OldSrcBase.game_work;
                string before = Statics(game.chara_data) + Variables(game.chara_data) + Arms(game);
                var ptr = game.chara_data.Pointer;
                var native = new Gsd2Runtime();
                native.PrepareLoad("ordinary-save");
                native.CompleteLoad(true);
                Check(
                    !native.IsAdmitted &&
                    game.chara_data.Pointer == ptr &&
                    before == Statics(game.chara_data) + Variables(game.chara_data) + Arms(game),
                    "Unbound save changed");
                foreach (string field in new[]
                {
                    "Build",
                    "ProfileFingerprint",
                    "Game",
                    "SaveIdentity",
                    "StartPoint"
                }

                )
                {
                    var runtime = Start();

                    runtime.BeginSave();
                    string json = "invalid-" + field;
                    runtime.BindSnapshot(json);
                    runtime.EndSave();
                    string path = BindingFile(json);
                    var node = JsonNode.Parse(File.ReadAllText(path))!;
                    node[field] = "invalid";
                    File.WriteAllText(path, node.ToJsonString());
                    var load = new Gsd2Runtime();
                    Reject<InvalidDataException>(() => load.PrepareLoad(json));
                }
            }),
            ("camp legacy completion defers until strict final boundary before donor publication", () =>
            {
                var runtime = PendingCamp();
                var game = OldSrcBase.game_work;
                var original = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                string vars = Variables(original);
                bool beforeProjection = false;
                Gsd2CampStart.BeforeApply = world =>
                {
                    beforeProjection = ReferenceEquals(world.chara_data, original) && ReferenceEquals(world.c_teg_dat.name, names) && ReferenceEquals(world.arms_data, arms) && Variables(world.chara_data) == vars && Gsd2CampNativeGuard.FreshChecks == 1 && Gsd2RejectedSaveMirrorGuard.EnsureCalls == 1;
                };
                runtime.CompleteNativeNewGame();
                runtime.Tick();
                Check(
                    !runtime.TablesReady &&
                    Gsd2CampStart.Applications == 0 &&
                    !runtime.NeedsCampInitialSavePosition &&
                    ReferenceEquals(game.chara_data, original),
                    "Legacy helper admitted the camp before options/import completed");
                Reject<InvalidOperationException>(() => runtime.BeginSave());
                runtime.CompleteNativeNewGame(true);
                Check(
                    beforeProjection &&
                    Gsd2CampStart.Applications == 1 &&
                    runtime.TablesReady &&
                    runtime.NeedsCampInitialSavePosition,
                    "Strict final boundary did not apply camp before projection");
                var pair = runtime.Profile.Assignments.First(p => p.Key != p.Value);
                Check(
                    game.chara_data.c_varia_dat[pair.Key].now_hp == original.c_varia_dat[pair.Value].now_hp &&
                    Variables(original) == vars,
                    "Camp initialization copied a played capture or mutated original starts");
            }),
            ("strict camp completion and initial binding are one shot and preserve earned progress", () =>
            {
                var runtime = PendingCamp();
                Reject<InvalidOperationException>(() => runtime.MarkCampInitialSnapshotBound());
                runtime.CompleteNativeNewGame(true);
                var game = OldSrcBase.game_work;
                int role = runtime.Profile.Assignments.First(p => p.Key != p.Value).Key;
                Check(
                    runtime.HoldNativeUpdate && !runtime.IsActive && runtime.NeedsCampInitialSavePosition,
                    "Camp resource/initial binding state was not armed");
                game.chara_data.c_varia_dat[role].now_hp = 24;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 238;
                runtime.MarkCampInitialSnapshotBound();
                Check(!runtime.NeedsCampInitialSavePosition, "Camp initial binding was not consumed");
                Reject<InvalidOperationException>(() => runtime.MarkCampInitialSnapshotBound());
                runtime.CompleteNativeNewGame(true);
                runtime.CompleteNativeNewGame();
                runtime.Tick();
                Check(
                    Gsd2CampStart.Applications == 1 &&
                    Gsd2CampNativeGuard.FreshChecks == 1 &&
                    game.chara_data.c_varia_dat[role].now_hp == 24 &&
                    game.chara_data.c_varia_dat[role].bogu_eqp[0] == 238,
                    "Camp completion repeated or reset progression");
                Gsd2Graphics.IsReady = true;
                Check(runtime.IsActive && !runtime.HoldNativeUpdate, "Camp resources did not release normal chapter gate");
            }),
            ("bound camp load keeps stored policy and progression without reapplying current config", () =>
            {
                var runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                var game = OldSrcBase.game_work;
                int role = runtime.Profile.Assignments.First(p => p.Key != p.Value).Key;
                string fingerprint = runtime.Profile.Fingerprint;
                game.chara_data.c_varia_dat[role].now_hp = 21;
                game.chara_data.c_varia_dat[role].bogu_eqp[0] = 239;

                runtime.BeginSave();
                runtime.BindSnapshot("actual-camp-binding");
                var loaded = Gsd2NativeData.Characters(game.chara_data);
                var names = Gsd2NativeData.Names(game.c_teg_dat.name);
                var arms = Gsd2NativeData.Arms(game.arms_data);
                runtime.EndSave();
                runtime.MarkCampInitialSnapshotBound();
                Gsd2Plugin.StartPoint = "Opening";
                Gsd2Plugin.Mode = "FixedChosen";
                Gsd2Plugin.Companions = "invalid";
                Gsd2Plugin.Seed = "ignored-camp-config";
                OldSrcBase.game_work = Fixture(1);
                game = OldSrcBase.game_work;
                game.chara_data = loaded;
                game.c_teg_dat.name = names;
                game.arms_data = arms;
                var restored = new Gsd2Runtime();
                restored.PrepareLoad("actual-camp-binding");
                restored.CompleteLoad(true);
                restored.CompleteNativeNewGame(true);
                restored.ObserveCampMap(new MACHICON());
                restored.VerifyCampPlayer(new MACHICON());
                Check(
                    restored.ActiveStartPoint == Gsd2CampStart.Point &&
                    restored.Profile.Fingerprint == fingerprint &&
                    Gsd2CampStart.Applications == 1 &&
                    !restored.NeedsCampInitialSavePosition,
                    "Camp save was reinterpreted using current config or reapplied");
                Check(
                    restored.FaultReason is null &&
                    game.chara_data.c_varia_dat[role].now_hp == 21 &&
                    game.chara_data.c_varia_dat[role].bogu_eqp[0] == 239 &&
                    Gsd2CampNativeGuard.MapChecks == 0,
                    "Camp load retained a new-game spawn guard or reset progression");
            }),
            ("title cancellation disarms pending/applied camp state and permits a fresh campaign", () =>
            {
                var runtime = PendingCamp();
                runtime.CancelPendingNewGame();
                runtime.CompleteNativeNewGame(true);
                Check(
                    !runtime.IsAdmitted &&
                    !runtime.NeedsCampInitialSavePosition &&
                    Gsd2CampStart.Applications == 0 &&
                    !runtime.HoldNativeUpdate,
                    "Cancelled pending camp was still admitted");
                OldSrcBase.game_work = Fixture(1);
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame(true);
                var game = OldSrcBase.game_work;
                int role = runtime.Profile.Assignments.First(p => p.Key != p.Value).Key;
                game.chara_data.c_varia_dat[role].now_hp = 25;
                runtime.CancelPendingNewGame();
                Check(
                    !runtime.IsAdmitted &&
                    !runtime.NeedsCampInitialSavePosition &&
                    !runtime.HoldNativeUpdate &&
                    game.chara_data.c_varia_dat[role].now_hp == 25 &&
                    game.c_teg_dat.name[role] == 10000 + role &&
                    game.arms_data[role].name_1 == 20000 + role,
                    "Applied camp was not retired canonically");
                runtime.ObserveCampMap(new MACHICON());
                runtime.VerifyCampPlayer(new MACHICON());
                Check(runtime.FaultReason is null, "Cancelled camp retained a spawn guard");

                OldSrcBase.game_work = Fixture(1);
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame(true);
                Check(
                    Gsd2CampStart.Applications == 2 && runtime.NeedsCampInitialSavePosition,
                    "Fresh camp campaign could not initialize after title");
            }),
            ("fresh-world guard refusal faults before camp writes or donor publication", () =>
            {
                var runtime = PendingCamp();
                var game = OldSrcBase.game_work;
                var original = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                string before = Variables(original) + Statics(original);
                Gsd2CampNativeGuard.RejectFresh = true;
                Reject<InvalidOperationException>(() => runtime.CompleteNativeNewGame(true));
                Check(
                    runtime.FaultReason is not null &&
                    runtime.HoldNativeUpdate &&
                    !runtime.IsAdmitted &&
                    !runtime.TablesReady &&
                    Gsd2CampStart.Applications == 0 &&
                    !runtime.NeedsCampInitialSavePosition,
                    "Unsafe pre-field context was not rejected");
                Check(
                    ReferenceEquals(game.chara_data, original) &&
                    ReferenceEquals(game.c_teg_dat.name, names) &&
                    ReferenceEquals(game.arms_data, arms) &&
                    before == Variables(original) + Statics(original),
                    "Fresh guard rejection changed native data");
            }),
            ("camp transaction failure cannot publish a partial donor campaign", () =>
            {
                var runtime = PendingCamp();
                var game = OldSrcBase.game_work;
                var original = game.chara_data;
                Gsd2CampStart.BeforeApply = _ => throw new InvalidOperationException("injected camp write failure");
                Reject<InvalidOperationException>(() => runtime.CompleteNativeNewGame(true));
                Check(
                    runtime.FaultReason is not null &&
                    runtime.HoldNativeUpdate &&
                    !runtime.TablesReady &&
                    ReferenceEquals(game.chara_data, original) &&
                    !runtime.NeedsCampInitialSavePosition &&
                    Gsd2CampStart.Applications == 0,
                    "Failed camp transaction was published");
            }),
            ("missing mirror protection refuses camp before any world or template publication", () =>
            {
                var runtime = PendingCamp();
                var original = OldSrcBase.game_work.chara_data;
                Gsd2RejectedSaveMirrorGuard.RejectEnsure = true;
                Reject<InvalidOperationException>(() => runtime.CompleteNativeNewGame(true));
                Check(
                    runtime.FaultReason is not null &&
                    runtime.HoldNativeUpdate &&
                    Gsd2CampNativeGuard.FreshChecks == 0 &&
                    Gsd2CampStart.Applications == 0 &&
                    !runtime.TablesReady &&
                    ReferenceEquals(OldSrcBase.game_work.chara_data, original),
                    "Unprotected mirror reached camp transaction");
            }),
            ("camp map and player mismatches fault native dispatch while successful observation retires the guard", () =>
            {
                var runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                Gsd2Graphics.IsReady = true;
                runtime.VerifyCampPlayer(new MACHICON());
                Check(
                    runtime.FaultReason is not null && runtime.HoldNativeUpdate && !runtime.IsActive,
                    "Unobserved camp map reached field input");
                ResetCampCollaborators();
                runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                Gsd2Graphics.IsReady = true;
                Gsd2CampNativeGuard.RejectMap = true;
                runtime.ObserveCampMap(new MACHICON());
                Check(runtime.FaultReason is not null && runtime.HoldNativeUpdate, "Map mismatch did not fault admission");
                ResetCampCollaborators();
                runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                var map = new MACHICON();
                runtime.ObserveCampMap(map);
                runtime.ObserveCampMap(new MACHICON());
                Check(runtime.FaultReason is not null && runtime.HoldNativeUpdate, "Second initial map was accepted");
                ResetCampCollaborators();
                runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                map = new MACHICON();
                runtime.ObserveCampMap(map);
                runtime.VerifyCampPlayer(new MACHICON());
                Check(
                    runtime.FaultReason is not null && runtime.HoldNativeUpdate,
                    "Player from a different controller was accepted");
                ResetCampCollaborators();
                runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                map = new MACHICON();
                runtime.ObserveCampMap(map);
                Gsd2CampNativeGuard.RejectPlayer = true;
                runtime.VerifyCampPlayer(map);
                Check(
                    runtime.FaultReason is not null && runtime.HoldNativeUpdate,
                    "Player-coordinate mismatch did not fault admission");
                ResetCampCollaborators();
                runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);
                map = new MACHICON();
                runtime.ObserveCampMap(map);
                Gsd2CampNativeGuard.PlayerReady = false;
                runtime.VerifyCampPlayer(map);
                Check(
                    runtime.FaultReason is null && Gsd2CampNativeGuard.PlayerChecks == 1,
                    "Not-yet-created player was treated as a mismatch");
                Gsd2CampNativeGuard.PlayerReady = true;
                runtime.VerifyCampPlayer(map);
                Gsd2CampNativeGuard.RejectPlayer = true;
                runtime.VerifyCampPlayer(new MACHICON());
                runtime.ObserveCampMap(new MACHICON());
                Check(
                    runtime.FaultReason is null && Gsd2CampNativeGuard.PlayerChecks == 2 && Gsd2CampNativeGuard.MapChecks == 1,
                    "Verified first spawn kept intercepting later maps");
            }),
            ("faulted owned save cannot silently admit an unbound snapshot", () =>
            {
                var runtime = PendingCamp();
                runtime.CompleteNativeNewGame(true);

                runtime.BeginSave();
                runtime.Fail("injected initial storage refusal");
                Reject<InvalidOperationException>(() => runtime.BindSnapshot("owned-faulted-camp-save"));
                Check(!File.Exists(BindingFile("owned-faulted-camp-save")), "Faulted owned save wrote a binding");

                runtime.EndSave();
                var unbound = new Gsd2Runtime();
                Reject<InvalidOperationException>(() => unbound.BindSnapshot("owned-unbound-save"));
            }),
            ("ordinary opening saves require verified mirror protection before publishing canonical save data", () =>
            {
                var runtime = Start();
                var game = OldSrcBase.game_work;
                var projected = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                string before = Variables(projected) + Statics(projected);
                Gsd2RejectedSaveMirrorGuard.RejectEnsure = true;
                Reject<InvalidOperationException>(() => runtime.BeginSave());
                Check(
                    Gsd2RejectedSaveMirrorGuard.EnsureCalls == 1 &&
                    ReferenceEquals(game.chara_data, projected) &&
                    ReferenceEquals(game.c_teg_dat.name, names) &&
                    ReferenceEquals(game.arms_data, arms) &&
                    before == Variables(game.chara_data) + Statics(game.chara_data),
                    "Unprotected Opening save changed the world before refusal");
                Check(!File.Exists(BindingFile("unprotected-opening")), "Unprotected Opening save wrote a binding");
                Gsd2RejectedSaveMirrorGuard.RejectEnsure = false;

                runtime.BeginSave();
                Check(
                    runtime.BindSnapshot("guarded-opening-save"),
                    "Verified mirror guard did not admit a later Opening save");
                runtime.EndSave();
                Check(
                    Gsd2RejectedSaveMirrorGuard.EnsureCalls == 2 && ReferenceEquals(game.chara_data, projected),
                    "Ordinary save did not verify protection or restore exact published data");
            }),
            ("foreign ownership never touches native state or admits a campaign", () =>
            {
                bool allowed = false;
                long epoch = 7;
                Gsd2Runtime.SetExecutionOwnership(() => allowed, () => epoch);
                var runtime = new Gsd2Runtime();
                Gsd2Runtime.Current = runtime;
                OldSrcBase.RejectGameAccess = true;
                runtime.BeginNewGame();

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame(true);
                runtime.CancelPendingNewGame();
                runtime.PrepareLoad("foreign-json");
                runtime.CompleteLoad(false);

                runtime.BeginSave();
                runtime.EndSave();
                runtime.BindSnapshot("foreign-json");
                runtime.ObserveCampMap(new MACHICON());
                runtime.VerifyCampPlayer(new MACHICON());
                runtime.Tick();
                Check(
                    !runtime.OwnsExecution &&
                    !runtime.IsAdmitted &&
                    !runtime.TablesReady &&
                    !runtime.IsActive &&
                    !runtime.HoldNativeUpdate &&
                    runtime.FaultReason is null,
                    "Foreign engine was active, faulted, or held native update");
                Check(runtime.MapDisplayId(28) == 28 && !runtime.IsRole(28), "Foreign presentation projected an ID");
            }),
            ("host suspension retires managed state without foreign native reads or writes", () =>
            {
                bool allowed = true;
                long epoch = 10;
                Gsd2Runtime.SetExecutionOwnership(() => allowed, () => epoch);
                var runtime = Start("FixedChosen", 1, 7);
                Gsd2Graphics.IsReady = true;
                var game = OldSrcBase.game_work;
                var projected = game.chara_data;
                projected.c_varia_dat[7].now_hp = 19;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                string before = Variables(projected) + Statics(projected);
                Check(runtime.IsActive, "Ownership fixture not active");
                allowed = false;
                epoch++;
                OldSrcBase.RejectGameAccess = true;
                int suspends = Gsd2Graphics.SuspendCalls;
                runtime.SuspendExecution();
                runtime.SuspendExecution();
                runtime.Tick();
                Check(Gsd2Graphics.SuspendCalls == suspends + 1, "Suspension was not idempotent");
                Check(
                    !runtime.IsAdmitted &&
                    !runtime.TablesReady &&
                    !runtime.IsActive &&
                    !runtime.HoldNativeUpdate &&
                    runtime.Profile is null,
                    "Suspension retained active campaign");
                OldSrcBase.RejectGameAccess = false;
                Check(
                    ReferenceEquals(game.chara_data, projected) &&
                    ReferenceEquals(game.c_teg_dat.name, names) &&
                    ReferenceEquals(game.arms_data, arms) &&
                    before == Variables(game.chara_data) + Statics(game.chara_data),
                    "Suspension wrote outgoing native state");
                allowed = true;
                runtime.Tick();
                Check(!runtime.IsAdmitted, "Re-entry resurrected prior campaign");
                Check(runtime.ObserveOwnedBoundary() && !runtime.IsAdmitted, "Owned title boundary resurrected campaign");
                Check(
                    game.chara_data.Pointer != projected.Pointer &&
                    game.chara_data.ckd_info[7][0] == 7 &&
                    game.c_teg_dat.name[7] == 10007 &&
                    game.arms_data[7].name_1 == 20007 &&
                    game.chara_data.c_varia_dat[7].now_hp == 19,
                    "Owned re-entry did not remove matching old static projection while preserving earned state");
                OldSrcBase.game_work = Fixture(1, 7);
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame();
                Check(
                    runtime.IsAdmitted && runtime.ExecutionEpoch == epoch,
                    "Owned new game could not initialize a fresh epoch");
            }),
            ("epoch change invalidates admission before the next frame", () =>
            {
                bool allowed = true;
                long epoch = 20;
                Gsd2Runtime.SetExecutionOwnership(() => allowed, () => epoch);
                var runtime = Start();
                Gsd2Graphics.IsReady = true;
                long oldEpoch = runtime.ExecutionEpoch;
                Check(runtime.MatchesExecution(oldEpoch), "Owned epoch not accepted");
                epoch++;
                OldSrcBase.RejectGameAccess = true;
                Check(
                    !runtime.MatchesExecution(oldEpoch) && !runtime.IsAdmitted && !runtime.IsActive && !runtime.HoldNativeUpdate,
                    "Stale epoch remained admitted before Tick");

                runtime.ObserveNativeDataset();
                runtime.CompleteNativeNewGame();
                runtime.CompleteLoad(false);

                runtime.BeginSave();
                runtime.EndSave();
                runtime.Tick();
                Check(runtime.Profile is null && runtime.FaultReason is null, "Stale frame did not retire logically");

                OldSrcBase.RejectGameAccess = false;
                OldSrcBase.game_work = Fixture(1);
                var fresh = OldSrcBase.game_work;
                var data = fresh.chara_data;
                var names = fresh.c_teg_dat.name;
                var arms = fresh.arms_data;
                runtime.PrepareLoad("unknown-new-epoch");
                runtime.CompleteLoad(true);
                Check(
                    runtime.OwnsExecution && !runtime.IsAdmitted && runtime.ExecutionEpoch == epoch,
                    "Owned native unbound load inherited prior campaign");
                Check(
                    ReferenceEquals(fresh.chara_data, data) &&
                    ReferenceEquals(fresh.c_teg_dat.name, names) &&
                    ReferenceEquals(fresh.arms_data, arms),
                    "Owned re-entry wrote a different new native world");
            }),
            ("ownership loss during canonical save never restores foreign pointers", () =>
            {
                bool allowed = true;
                long epoch = 30;
                Gsd2Runtime.SetExecutionOwnership(() => allowed, () => epoch);
                var runtime = Start();

                runtime.BeginSave();
                var game = OldSrcBase.game_work;
                var canonical = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                allowed = false;
                epoch++;
                OldSrcBase.RejectGameAccess = true;
                runtime.SuspendExecution();
                runtime.EndSave();
                OldSrcBase.RejectGameAccess = false;
                Check(
                    ReferenceEquals(game.chara_data, canonical) &&
                    ReferenceEquals(game.c_teg_dat.name, names) &&
                    ReferenceEquals(game.arms_data, arms),
                    "Foreign save finalization restored projected pointers");
                Check(!runtime.IsAdmitted && !runtime.HoldNativeUpdate, "Suspended save retained campaign admission");
            }),
            ("ownership callbacks may synchronously suspend without recursive native access", () =>
            {
                bool suspendFromPredicate = false;
                long epoch = 40;
                Gsd2Runtime? active = null;
                Gsd2Runtime.SetExecutionOwnership(() =>
                {
                    if (suspendFromPredicate)
                        active?.SuspendExecution();
                    return true;
                }, () => epoch);
                active = Start();
                Gsd2Graphics.IsReady = true;
                suspendFromPredicate = true;
                OldSrcBase.RejectGameAccess = true;
                Check(
                    !active.OwnsExecution && !active.IsActive && !active.HoldNativeUpdate,
                    "Predicate-triggered suspension was ignored or recursive");
            }),
            ("retired campaign save protection survives re-entry until an explicit native campaign boundary", () =>
            {
                bool allowed = true;
                long epoch = 50;
                Gsd2Runtime.SetExecutionOwnership(() => allowed, () => epoch);
                var runtime = Start();
                allowed = false;
                epoch++;
                OldSrcBase.RejectGameAccess = true;
                runtime.SuspendExecution();
                runtime.SuspendExecution();
                Check(
                    runtime.Profile is null && runtime.HasAdmittedCampaignBeforeSuspend && runtime.HasCampaignSaveProtection,
                    "Suspension discarded the managed save-protection marker");
                allowed = true;
                OldSrcBase.RejectGameAccess = false;
                Check(
                    runtime.ObserveOwnedBoundary() && !runtime.IsAdmitted && runtime.HasCampaignSaveProtection,
                    "Re-entry silently readmitted or forgot the retired campaign");
                runtime.CancelPendingNewGame();
                Check(
                    !runtime.HasCampaignSaveProtection && !runtime.HasAdmittedCampaignBeforeSuspend,
                    "Native title cancellation retained a stale campaign marker");
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame();
                runtime.SuspendExecution();
                OldSrcBase.game_work = Fixture(1);
                runtime.PrepareLoad("explicit-native-unbound-save");
                runtime.CompleteLoad(true);
                Check(
                    !runtime.IsAdmitted && !runtime.HasCampaignSaveProtection,
                    "An explicit native unbound load retained prior campaign protection");
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame();
                runtime.SuspendExecution();
                OldSrcBase.game_work = Fixture(1);
                runtime.BeginNewGame();
                runtime.CompleteNativeNewGame();
                Check(
                    runtime.IsAdmitted && !runtime.HasAdmittedCampaignBeforeSuspend,
                    "Fresh New Game retained the old suspension marker");
                var native = new Gsd2Runtime();
                native.SuspendExecution();
                Check(!native.HasCampaignSaveProtection, "Vanilla native suspension invented a campaign marker");
            }),
            ("loaded-root router preserves one campaign across battle active-scene hops and revokes real game changes", () =>
            {
                var router = new ActiveGameRouter();
                var token = router.ObserveGameContext(ActiveGame.Gsd2, false, true);
                Gsd2Runtime.SetExecutionOwnership(() => router.CurrentGame == ActiveGame.Gsd2, () => router.Generation);
                int newGames = Gsd2Plugin.PluginLog.Lines.Count(line => line.StartsWith("NEW GSD2 campaign ", StringComparison.Ordinal));
                var runtime = Start();
                Gsd2Graphics.IsReady = true;
                var game = OldSrcBase.game_work;
                var profile = runtime.Profile;
                string fingerprint = profile.Fingerprint;
                int role = profile.Assignments.First(pair => pair.Key != pair.Value).Key;
                var projected = game.chara_data;
                var names = game.c_teg_dat.name;
                var arms = game.arms_data;
                projected.c_varia_dat[role].now_hp = 31;
                projected.c_varia_dat[role].exp = 12345;
                projected.c_varia_dat[role].bogu_eqp[0] = 234;
                string vars = Variables(projected);
                var fixedRows = Statics(projected);
                string weaponRows = Arms(game);
                string startPoint = runtime.ActiveStartPoint;
                foreach (string activeScene in new[]
                {
                    "GSD2",
                    "gsd2-hd-battle-bb00",
                    "gsd2-hd-battle-bb01",
                    "GSD2",
                    "gsd2-hd-battle-bb00",
                    "GSD2"
                }

                )
                {
                    // Host admission deliberately depends on selected mode and loaded roots;
                    // these active-scene labels are observations, never classifier inputs.
                    var next = router.ObserveGameContext(ActiveGame.Gsd2, false, true);
                    Check(
                        next == token && router.IsCurrent(token),
                        "Battle active scene changed the ownership generation: " + activeScene);
                    runtime.Tick();
                    runtime.CompleteNativeNewGame();
                    Check(
                        runtime.IsActive &&
                        ReferenceEquals(runtime.Profile, profile) &&
                        runtime.Profile.Fingerprint == fingerprint &&
                        runtime.ActiveStartPoint == startPoint,
                        "Battle hop lost its admitted profile or starting policy");
                    Check(
                        ReferenceEquals(game.chara_data, projected) &&
                        ReferenceEquals(game.c_teg_dat.name, names) &&
                        ReferenceEquals(game.arms_data, arms) &&
                        Variables(game.chara_data) == vars &&
                        Statics(game.chara_data) == fixedRows &&
                        Arms(game) == weaponRows,
                        "Battle hop reset starts, equipment, or earned progression");
                }

                Check(
                    Gsd2Plugin.PluginLog.Lines.Count(line => line.StartsWith("NEW GSD2 campaign ", StringComparison.Ordinal)) == newGames + 1,
                    "Battle hop created another New Game");

                runtime.BeginSave();
                Check(
                    runtime.BindSnapshot("battle-context-exact-native-save"),
                    "Stable battle context refused an owned binding");
                runtime.EndSave();
                Check(
                    File.Exists(BindingFile("battle-context-exact-native-save")) && Variables(game.chara_data) == vars,
                    "Stable context lost binding or earned state during save");

                runtime.BeginSave();
                long oldEpoch = runtime.ExecutionEpoch;
                router.ObserveGameContext(ActiveGame.Gsd1, true, true);
                OldSrcBase.RejectGameAccess = true;
                Check(
                    !router.IsCurrent(token) &&
                    !runtime.MatchesExecution(oldEpoch) &&
                    !runtime.BindSnapshot("foreign-old-scope-save"),
                    "Real mode change retained an old callback or save lease");
                runtime.SuspendExecution();
                runtime.EndSave();
                Check(
                    runtime.Profile is null && runtime.HasAdmittedCampaignBeforeSuspend && !runtime.IsActive,
                    "Real handoff did not retire the old campaign");
                Check(!File.Exists(BindingFile("foreign-old-scope-save")), "Foreign old scope wrote a binding");
                router.ObserveGameContext(ActiveGame.Gsd2, true, true);
                runtime.Tick();
                Check(
                    !runtime.IsAdmitted && runtime.HasCampaignSaveProtection,
                    "Returning mode automatically revived a stale campaign");
            }),
            ("record validation rejects malformed native dimensions before restore", () =>
            {
                var runtime = Start("FixedChosen", 1, 7);

                runtime.BeginSave();
                runtime.BindSnapshot("bad-fighter");
                runtime.EndSave();
                var path = BindingFile("bad-fighter");
                var node = JsonNode.Parse(File.ReadAllText(path))!;
                node["Fighters"]!["2"]!["MagicPoints"] = "AA==";
                File.WriteAllText(path, node.ToJsonString());
                Reject<InvalidOperationException>(() => new Gsd2Runtime().PrepareLoad("bad-fighter"));
                var record = Gsd2FighterRecord.Capture(Fixture().chara_data.c_varia_dat[2]);
                record.Level = 0;
                Reject<InvalidOperationException>(() => record.CreateNative());
            })
        };
        tests = tests.Concat(RiouWeaponChecks()).Concat(HeroCombatChecks()).Concat(EquipmentChecks()).Concat(EquipmentNativeChecks()).Concat(StoryRecruitChecks()).ToArray();
        int failed = 0;
        foreach (var test in tests)
        {
            try
            {
                ResetCampCollaborators();
                test.Run();
                Console.WriteLine("PASS " + test.Name);
            }
            catch (Exception exception)
            {
                failed++;
                Console.WriteLine("FAIL " + test.Name + ": " + exception.Message);
            }
            finally
            {
                C_VARIA_DAT.BeforeWeaponWrite = null;
                PARTY_ITEM.BeforeUseWrite = null;
                Il2CppStructArray<byte>.BeforeWrite = null;
                OldSrcBase.RejectGameAccess = false;
                Gsd2Runtime.SetExecutionOwnership(() => true, () => 0);
            }
        }

        Console.WriteLine($"{tests.Length - failed}/{tests.Length} actual-linked Suikoden II runtime checks passed.");
        if (failed != 0)
            throw new Exception(failed + " linked runtime regressions failed.");
    }
}
