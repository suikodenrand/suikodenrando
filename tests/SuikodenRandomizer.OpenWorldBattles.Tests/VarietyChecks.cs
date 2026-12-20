using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan;

internal static partial class VarietyChecks
{
    private static readonly string[] Banks =
    [
        "va4_map_03_battle_01", "vb5g_map_01_battle_01", "vc3_map_29_battle_01", "vc6_map_13_battle_01",
        "vac_map_28_battle_01", "vs1_map_06_battle_01", "vs1_map_02_battle_01"
    ];

    private static readonly string[] Attackers =
    [
        "vac_map_28_battle_01_monster_data_00", "vc3_map_29_battle_01_monster_data_00",
        "vs1_map_02_battle_01_monster_data_01", "vb5g_map_01_battle_01_monster_data_00",
        "ve3_map_01_battle_00_monster_data_00", "ve3_map_01_battle_00_monster_data_01",
        "c_data_battle_00_monster_data_02", "e_data_battle_00_monster_data_01", "vh1_map_01_battle_00_monster_data_03"
    ];

    private static readonly short[] CastAnimation =
        [23, 2, 12, -30, 0, 0, 0, 0, -8, 21, 4, 7, 5, 4, 8, 5, 26, 0, 2, 4, 9, 5, 23, 3, 5, 0, 0, 0, 0, 0, -8, 21, 16, 0, 8, 0];

    private readonly record struct AttackProfile(int Controller, short Callback, byte Element, bool AllParty = true);

    // Native fixture records for unchanged controller and action-table checks.
    private static AttackProfile? NativeAttack(string actor) => actor switch
    {
        "vac_map_28_battle_01_monster_data_00" => new(58, 59, 1),
        "vc3_map_29_battle_01_monster_data_00" => new(398, 399, 1),
        "vs1_map_02_battle_01_monster_data_01" => new(1004, 1007, 2),
        "vb5g_map_01_battle_01_monster_data_00" => new(358, 359, 6),
        "ve3_map_01_battle_00_monster_data_00" => new(678, 681, 2),
        "ve3_map_01_battle_00_monster_data_01" => new(679, 682, 1),
        "c_data_battle_00_monster_data_02" => new(1066, 1067, 1, AllParty: false),
        "e_data_battle_00_monster_data_01" => new(1076, 1078, 6, AllParty: false),
        "vh1_map_01_battle_00_monster_data_03" => new(925, 926, 6, AllParty: false),
        _ => null
    };

    // Native slot 5 is a complete common cast animation, including the
    // callback request for slot 6. No donor sprite/animation table is copied.
    private static readonly short[] CommonCast =
        [23, 2, 12, -30, 0, 0, 0, 0, -8, 21, 4, 7, 5, 4, 8, 5, 26, 0, 2, 4, 9, 5, 23, 3, 5, 0, 0, 0, 0, 0, -8, 21, 16, 0, 8, 0];

    private static bool MatchesAttack(AttackProfile profile, int controller, short[] callbacks, short[] cast, short[] effect) =>
        controller == profile.Controller && callbacks.Length > 6 && callbacks[6] == profile.Callback &&
        callbacks[5] == 0 && cast.SequenceEqual(CommonCast) && effect.Length == 0;

    private static void Check(bool pass, string why)
    {
        if (!pass) throw new InvalidOperationException(why);
    }

    private static OpenWorldOptions Rules(EncounterVariety? variety, OpenWorldFeatures features = OpenWorldFeatures.None) =>
        new(features, OpenWorldRecruitmentMode.Roster, 2, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, variety);

    internal static void Run()
    {
        var bossOrders = new HashSet<string>();
        var guardianOrders = new HashSet<string>();
        for (int i = 0; i < 100000; i++)
        {
            string seed = "variety-" + i;
            var bosses = Banks.Select(bank => ExpandedBoss(seed, bank).Bank).ToArray();
            var guards = Enumerable.Range(1, 7).Select(stars => Guardian(seed, stars, true)).ToArray();
            Check(bosses.Distinct().Count() == 7 && bosses.Zip(Banks).All(p => p.First != p.Second) &&
                guards.Select(g => g.Bank).Distinct().Count() == 7 && guards.Select(g => g.Rgb).Distinct().Count() == 7,
                "A new boss or guardian order repeated or lost a form.");
            bossOrders.Add(string.Join("/", bosses));
            guardianOrders.Add(string.Join("/", guards.Select(g => g.Bank)));
            int style = FortressStyle(seed, 0);
            var optional = FortressGuardian(seed, 0, true);
            Check(optional.Color == guards[style - 1].Color && optional.Bank != guards[style - 1].Bank &&
                FortressGuardian(seed, style, true) == guards[style - 1], "Fortress ownership or form drift.");
        }
        Check(bossOrders.Count == 720 && guardianOrders.Count == 5040, "Not all compatible cycles and guardian permutations were reached.");
        foreach (var bank in new[] { "ve1_map_00_battle_01", "ve3_map_20_battle_01", "vf2_map_09_battle_01", "vzv_map_00_battle_00" })
            Check(!IsCompatibleBoss(bank, true) && SelectBoss(Rules(EncounterVariety.LegacyCombined, OpenWorldFeatures.Bosses), "seed", bank) is null,
                "A protected native formation entered the donor pool.");
        Check(SelectBoss(Rules(EncounterVariety.None, OpenWorldFeatures.Bosses), "seed", Banks[0]) == Boss("seed", Banks[0]) &&
            SelectBoss(Rules(EncounterVariety.LegacyCombined, OpenWorldFeatures.Bosses), "seed", Banks[5], modern: false) is null,
            "Legacy or non-Seven-Seals layouts changed.");

        CheckBossAdmission();
        CheckNativeAdapter();
        CheckCrimsonSoftlock();
        CheckClayDoll();
        CheckStrength();
        Console.WriteLine($"Expanded variety: all {bossOrders.Count} boss cycles and {guardianOrders.Count} guardian permutations (100,000 seeds), nine native attack records, native-only fallback and difficulty bounds passed.");
    }

    private static MONSTER_DATA_SO Actor(string id, ushort hp = 800)
    {
        var actor = new MONSTER_DATA_SO { id = id, hp = hp, level = 30, mochi_kin = 200, ArtAndAi = id };
        if (NativeAttack(id) is { } profile)
        {
            actor.monster_function_index = profile.Controller;
            actor.action_function_index = new(new short[] { 0, 0, 0, 0, 0, 0, profile.Callback, 0 });
            var table = Enumerable.Range(0, 8).Select(_ => new MONSTER_DATA_SO.ActionCommand()).ToArray();
            table[5].action_cmd = new(CastAnimation);
            actor.action_table = table;
        }
        return actor;
    }

    private static VIL_BATTLE_SO StockBoss(string bank)
    {
        var active = Actor(BossActorId(bank), 1500);
        byte code = (byte)BossActorCode(bank);
        return new()
        {
            id = bank,
            monster_data = BossDefinitions(bank, active),
            monster_party = new[] { new MONSTER_PARTY_DATA_SO
            {
                party_flg = -1073741824, monster_kazu = 1,
                monster_code = new byte[] { code, 0, 0, 0, 0, 0 }, item_no = 93
            } }
        };
    }

    private static void CheckNativeAdapter()
    {
        var previous = AvatarRuntime.Current;
        var oldRun = ToranCampaign.Current;
        var oldGame = OldSrcBase.game_work;
        var oldWork = BattleBase.battle_work;
        try
        {
            var runtime = AvatarRuntime.Current = new();
            var run = ToranCampaign.Current = new();
            var game = OldSrcBase.game_work = new();
            runtime.CampaignRules = Rules(EncounterVariety.LegacyCombined, OpenWorldFeatures.Bosses);
            // Find a reproducible seed where Sonya is both a donor and source.
            string seed = Enumerable.Range(0, 100).Select(i => "sonya-" + i)
                .First(s => ExpandedBoss(s, Banks[0]).Bank == Banks[6]);
            runtime.CampaignSeed = seed;
            foreach (string source in new[] { Banks[0], Banks[6] })
            {
                var stock = StockBoss(source);
                var stockActor = stock.monster_data[BossActorCode(source) - 1];
                stockActor.hp = 2345; stockActor.mochi_kin = 432;
                var owner = game.battle_data = new() { battle_ground = stock };
                Check(!ToranDiscoveryBattles.Ready(), "Expanded donor did not load.");
                string donorId = ExpandedBoss(seed, source).Bank;
                var native = StockBoss(donorId);
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
                handle.Result = native; handle.IsDone = true; handle.Status = AsyncOperationStatus.Succeeded;
                Check(ToranDiscoveryBattles.Ready(), "Expanded donor could not be prepared.");
                var changed = owner.battle_ground;
                int donorIndex = BossActorCode(donorId) - 1;
                var actor = changed.monster_data[donorIndex];
                Check(actor.id == BossActorId(donorId) && actor.hp == 2345 && actor.mochi_kin == 432 &&
                    changed.monster_party[0].monster_code[0] == donorIndex + 1 &&
                    changed.monster_party[0].item_no == 93 && ToranDiscoveryBattles.OriginalGround(owner) == stock,
                    "An active second actor lost its AI, local rewards or native victory identity.");
                ToranDiscoveryBattles.Release();
                Check(owner.battle_ground == stock && !stockActor.Destroyed && !native.Destroyed && handle.Released,
                    "Expanded swap leaked or mutated stock assets.");
            }

            runtime.CampaignRules = Rules(EncounterVariety.LegacyCombined);
            SealGuardians.Update();
            foreach (string bank in Banks)
            {
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + bank];
                handle.Result = StockBoss(bank); handle.IsDone = true; handle.Status = AsyncOperationStatus.Succeeded;
            }
            int stars = Enumerable.Range(1, 7).Single(s => Guardian(seed, s, true).Bank == Banks[6]);
            var driver = new Event_c();
            run.Keeper(stars, driver);
            var room = OldSrcBase.global_work.village_c.mapVillage;
            var sonya = room.opd_ext_patch![0];
            Check(sonya.id == Banks[6], "Sonya guardian was not dispatched.");
            game.battle_data = new() { battle_ground = sonya };
            SealGuardians.Begin();
            Check(ToranDiscoveryBattles.Ready(), "Guardian formation could not be prepared.");
            var view = new ActorView { anime_sp = { opd_data = sonya.monster_data[1].opd_data } };
            var unused = new ActorView { anime_sp = { opd_data = sonya.monster_data[0].opd_data } };
            BattleBase.battle_work = new() { b_chara = new[] { unused, view } };
            SealGuardians.Palette();
            Check(view.anime_sp.opd_sprite.Last != default && unused.anime_sp.opd_sprite.Last == default, "Sonya guardian colored the unused definition.");
            LiberationEncounters.Victory = true;
            SealGuardians.Reward();
            SealGuardians.Reward();
            Check(run.SealMask == 1 << (stars - 1), "Expanded guardian changed or duplicated the seal award.");
            ToranDiscoveryBattles.Release(); SealGuardians.End(); SealGuardians.Close();

            foreach (string id in Attackers)
            {
                var actor = Actor(id);
                var profile = NativeAttack(id)!.Value;
                string bank = id.Split("_monster_data_", StringSplitOptions.None)[0];
                bool boss = Banks.Any(b => BossActorId(b) == id);
                var stock = boss ? StockBoss(Banks.Single(b => BossActorId(b) == id)) :
                    new VIL_BATTLE_SO
                    {
                        id = bank,
                        monster_data = new[] { actor },
                        monster_party = new[] {
                        new MONSTER_PARTY_DATA_SO { monster_kazu = 1, monster_code = new byte[] { 1,0,0,0,0,0 } } }
                    };
                if (boss) actor = stock.monster_data[BossActorCode(stock.id) - 1];
                var owner = game.battle_data = new() { battle_ground = stock };
                var work = BattleBase.battle_work = new()
                {
                    player_kazu = 1,
                    battle_chara_no = 2,
                    b_chara = new[] { new ActorView(), new ActorView(), new ActorView { anime_sp = { opd_data = actor.opd_data } } },
                    pm_data = new[] { new PM_DATA(), new PM_DATA(), new PM_DATA { c_mokuhyo = 1 } }
                };
                // The saved option is still true, but the native controller,
                // cast script and slot-6 callback must not be changed or run by us.
                foreach (var variety in new EncounterVariety?[] { EncounterVariety.LegacyCombined, EncounterVariety.LegacyReserved, null })
                {
                    runtime.CampaignRules = Rules(variety);
                    var callbacks = actor.action_function_index;
                    var commands = actor.action_table;
                    for (int retry = 0; retry < 2; retry++)
                    {
                        Check(ToranDiscoveryBattles.Ready(), "Native-only battle failed to prepare.");
                        var active = owner.battle_ground.monster_data[BossActorCode(stock.id) - 1];
                        Check(active.monster_function_index == profile.Controller && active.action_function_index == callbacks &&
                            active.action_function_index[6] == profile.Callback && active.action_table == commands &&
                            MatchesAttack(profile, active.monster_function_index, callbacks.ToArray(), commands[5].action_cmd.ToArray(), commands[6].action_cmd.ToArray()),
                            "Legacy rules modified the native action contract.");
                        Check(NativeAttackFixture.Count == 0 && work.battle_chara_no == 2 && work.b_chara[2].action_work.step == 0,
                            "Encounter preparation ran or modified a native turn.");
                        ToranDiscoveryBattles.Release();
                        Check(owner.battle_ground == stock, "Native-only battle did not release its encounter.");
                    }
                }
                runtime.CampaignRules = Rules(EncounterVariety.LegacyCombined);
            }
        }
        finally
        {
            ToranDiscoveryBattles.Release(); SealGuardians.Close();
            LiberationEncounters.Victory = false;
            AvatarRuntime.Current = previous; ToranCampaign.Current = oldRun;
            OldSrcBase.game_work = oldGame; BattleBase.battle_work = oldWork;
            Addressables.Handles.Clear();
            Addressables.Count = 0;
        }
    }

    private static void CheckCrimsonSoftlock()
    {
        // Exact report: Crimson Seal 1, Ain Gide, row 0, third special cast.
        const string seed = "stars-of-destiny-v-1.0-coming-soon";
        const string bank = "vac_map_28_battle_01";
        var warden = Guardian(seed, 1, true);
        Check(warden.Bank == bank && warden.Color == "Crimson", "The reported guardian route changed.");
        Check(typeof(ToranDiscoveryBattles).Assembly.GetType("SuikodenRandomizer.AvatarPlugin.S1ElementalAttackPatch") is null,
            "The cross-actor native detour must not ship while qualification is incomplete.");
        var previous = AvatarRuntime.Current;
        var oldRun = ToranCampaign.Current;
        var oldGame = OldSrcBase.game_work;
        var oldWork = BattleBase.battle_work;
        try
        {
            var runtime = AvatarRuntime.Current = new() { CampaignSeed = seed, CampaignRules = Rules(EncounterVariety.LegacyCombined) };
            var run = ToranCampaign.Current = new();
            var game = OldSrcBase.game_work = new();
            SealGuardians.Update();
            foreach (string id in Banks)
            {
                var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + id];
                handle.Result = StockBoss(id); handle.IsDone = true; handle.Status = AsyncOperationStatus.Succeeded;
            }
            var stock = StockBoss(bank);
            var asset = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + bank];
            asset.Result = stock;
            var stockActor = stock.monster_data[0];
            var driver = new Event_c();
            for (int retry = 0; retry < 2; retry++)
            {
                run.Keeper(1, driver);
                Check(OldSrcBase.global_work.village_c.mapVillage.opd_ext_patch![0] == stock,
                    "The runtime safety change rerolled Crimson Seal 1.");
                var owner = game.battle_data = new() { battle_ground = stock };
                SealGuardians.Begin();
                Check(ToranDiscoveryBattles.Ready(), "Crimson guardian did not prepare.");
                var active = owner.battle_ground.monster_data[0];
                Check(active.id == stockActor.id && active.monster_function_index == 58 && active.action_function_index[6] == 59 &&
                    active.action_table == stockActor.action_table && ToranDiscoveryBattles.OriginalGround(owner) == stock &&
                    runtime.CampaignRules.Variety == EncounterVariety.LegacyCombined, "Existing attack-enabled rules changed the guardian's native controller or callback.");
                var work = BattleBase.battle_work = new()
                {
                    player_kazu = 1,
                    battle_chara_no = 2,
                    b_chara = new[] { new ActorView(), new ActorView(), new ActorView { anime_sp = { opd_data = active.opd_data } } }
                };
                // A managed stand-in for the native dispatch boundary. Test each
                // cast's exact slot ID, including third; the fixture callback is
                // not the real game state machine (binary metadata check separately
                // asserts there are zero mod calls or Harmony detours into it).
                for (int cast = 1; cast <= 3; cast++)
                {
                    Check(active.action_function_index[6] == 59 && active.monster_function_index == 58,
                        "A native Ain cast was rerouted.");
                    work.b_chara[2].action_work.step = 0;
                    foreach (ushort stage in new ushort[] { 0, 200, 1, 2, 99, 100 })
                    {
                        work.b_chara[2].action_work.step = stage;
                        Check(mf_ain_c.mf_ain_func(work, 2) == -1 && NativeAttackFixture.Called == "AinFire",
                            "The fixture native dispatcher selected the borrowed callback.");
                    }
                }
                LiberationEncounters.Victory = retry == 1;
                SealGuardians.Reward();
                SealGuardians.Reward();
                Check(run.SealMask == (retry == 1 ? 1 : 0), "Failed/retried Crimson guardian changed seal ownership.");
                ToranDiscoveryBattles.Release(); SealGuardians.End();
            }
            Check(runtime.CampaignRules.Variety == EncounterVariety.LegacyCombined, "Native-only safety rewrote the existing rule flag.");
        }
        finally
        {
            ToranDiscoveryBattles.Release(); SealGuardians.Close();
            LiberationEncounters.Victory = false;
            AvatarRuntime.Current = previous; ToranCampaign.Current = oldRun;
            OldSrcBase.game_work = oldGame; BattleBase.battle_work = oldWork;
            NativeAttackFixture.Count = 0; NativeAttackFixture.Called = null;
            Addressables.Handles.Clear(); Addressables.Count = 0;
        }
        Console.WriteLine("r52 Crimson Seal 1: third-cast regression; native controller 58 / callback 59 retained on failure and retry with legacy rules still bound; seal granted once only on fixture victory.");
    }

    internal static void AuditNative(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var records = doc.RootElement;
        JsonElement Bank(string id) => records.GetProperty("gsd1-classic-battle-" + id);
        JsonElement ActorRecord(string id) => Bank("monster_data-" + id);
        foreach (string bank in Banks)
        {
            int code = BossActorCode(bank);
            var stock = Bank(bank);
            AuditBossResources(records, stock, bank);
            var row = records.GetProperty(stock.GetProperty("monster_party")[0].GetString()!);
            var active = records.GetProperty(stock.GetProperty("monster_data")[code - 1].GetString()!);
            Check(row.GetProperty("party_flg").GetInt32() == -1073741824 && row.GetProperty("monster_kazu").GetInt32() == 1 &&
                row.GetProperty("data").GetProperty("function_index").EnumerateArray().All(v => v.GetInt32() == 0) &&
                row.GetProperty("monster_code").EnumerateArray().Select(v => v.GetInt32()).SequenceEqual(new[] { code, 0, 0, 0, 0, 0 }) &&
                active.GetProperty("id").GetString() == BossActorId(bank), "Native boss formation drift: " + bank);
        }
        var supported = records.EnumerateObject().Where(r => r.Name.StartsWith("gsd1-classic-battle-monster_data-", StringComparison.Ordinal))
            .Select(r => r.Value.GetProperty("id").GetString()!).Where(id => NativeAttack(id).HasValue).ToArray();
        Check(supported.Order().SequenceEqual(Attackers.Order()), "Native actor coverage drift.");
        foreach (string id in supported)
        {
            var native = ActorRecord(id);
            var table = native.GetProperty("action_table");
            short[] Codes(JsonElement value) => value.EnumerateArray().Select(v => v.GetInt16()).ToArray();
            var profile = NativeAttack(id)!.Value;
            Check(MatchesAttack(profile, native.GetProperty("monster_function_index").GetInt32(), Codes(native.GetProperty("action_function_index")),
                Codes(table[5].GetProperty("action_cmd")), Codes(table[6].GetProperty("action_cmd"))), "Native cast contract drift: " + id);
            ushort[] values = [native.GetProperty("hp").GetUInt16(), .. native.GetProperty("noryoku").EnumerateArray().Select(x => x.GetUInt16())];
            int level = native.GetProperty("level").GetInt32();
            bool boss = Banks.Any(b => BossActorId(b) == id);
            var defaults = boss ? EncounterDifficulty.Bosses : EncounterDifficulty.Enemies;
            foreach (int party in new[] { 1, 25, 50, 99 })
            {
                var roll = WorldStrength("audit-variety", id, level, values, difficulty: defaults, partyLevel: party);
                var limits = defaults.LevelsFor(party);
                Check(roll.Level >= limits.Minimum && roll.Level <= limits.Maximum && roll.Stats[5] <= 999, "Native corpus balance escaped bounds.");
            }
            Console.WriteLine($"{id}: controller {profile.Controller}, slot-6 callback {profile.Callback}, element {profile.Element}, {(profile.AllParty ? "party" : "single")} target, native Lv. {level}, MAG {values[5]}.");
        }
        Console.WriteLine($"Native corpus: {Banks.Length} exact solo formations, {supported.Length} exact cast definitions. No forced, phase or finale donor.");
    }

    private static void CheckStrength()
    {
        // Damage is based on recipient MAG minus victim MAG, not donor stats.
        // Difficulty and attack choice use independent domains.
        var ranges = new[] { new EncounterDifficulty(false, new(1, 1), new(65, 65), new(0, 0), new(0, 0)),
            EncounterDifficulty.Bosses, new EncounterDifficulty(false, new(99, 99), new(255, 255), new(0, 0), new(0, 0)) };
        foreach (string id in Attackers)
            foreach (var difficulty in ranges)
                foreach (int party in new[] { 1, 30, 99 })
                {
                    var varied = WorldStrength("variety", id, 60, [8000, 500, 80, 120, 130, 410, 90], 1, difficulty, party);
                    var limits = difficulty.LevelsFor(party);
                    Check(varied.Level >= limits.Minimum && varied.Level <= limits.Maximum &&
                        varied.Stats[0] is >= 1 and <= 30000 && varied.Stats.Skip(1).All(x => x is >= 1 and <= 999),
                        "Attack profile changed level or stat limits.");
                    int mag = varied.Stats[5];
                    foreach (int targetMag in new[] { 1, 100, 999 })
                    {
                        int difference = mag - targetMag;
                        int max = Math.Max(1, difference + (difference < 10 ? 1 : difference / 10));
                        Check(max <= 1098 && Math.Max(1, max / 2) <= max, "Native elemental damage range exceeded the caster's bounded MAG.");
                    }
                }
    }
}
