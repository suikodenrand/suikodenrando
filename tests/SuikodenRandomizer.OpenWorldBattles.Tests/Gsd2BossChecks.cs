using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.OpenWorld;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class Program
{
    private const string Wolf = Gsd2EncounterPlan.AdditionalBoss;
    private const string Harpy = "boss_hap1";
    private const string Rat = "boss_rat";

    private const string Dor = "boss_dor";
    private const string Gol = "boss_gol";
    private const string Ryo = "boss_ryo";

    internal static string[] BossSlots(string id) => id switch
    {
        Harpy => ["boss_res_gol_00", "boss_res_dor_00", "boss_res_hap_02"],
        Rat => ["boss_res_imo1_01", "boss_res_gol_00"],
        Dor => ["boss_res_dor_00", "boss_res_dor_01"],
        Gol => ["boss_res_gol_00", "boss_res_gol_01", "boss_res_gol_00", "boss_res_dor_00"],
        Ryo => ["boss_res_ryo_00", "boss_ryo_00", "boss_res_ryo_02", "boss_res_ryo_03"],
        Wolf => [],
        _ => throw new ArgumentException(id)
    };

    internal static string BossResource(string id) => id == Harpy ? "hap" : id[5..];
    private static byte VictoryGift(string bank) => bank switch { Rat => 97, Ryo => 68, _ => 0 };

    internal static BATTLE_DATA BossFixture(string id)
    {
        // Retail solo rows. Short placeholder action bodies exercise bounds
        // and controller slots, not rendering or execution of native effects.
        (int start, int count, int slot, int callback, int extra, int level, int potch, int hp) = id switch
        {
            Wolf => (1283, 13, 11, 1287, -1, 49, 1000, 3500),
            Harpy => (1295, 14, 10, 1300, 13, 45, 4000, 7400),
            Dor => (1262, 12, -1, 0, -1, 56, 10000, 8900),
            Gol => (1269, 11, 10, 1275, -1, 55, 5000, 7500),
            Ryo => (1483, 10, -1, 0, -1, 25, 400, 2500),
            Rat => (1467, 12, 10, 1471, 11, 40, 2000, 5200),
            _ => throw new ArgumentException(id)
        };
        var party = new MONSTER_PARTY_DATA
        {
            id = id + "_00",
            monster_kazu = 1,
            party_flg = 0x10000000,
            item_no = start,
            monster_id = new(new sbyte[] { 1, 0, 0, 0, 0, 0 }),
            monster_code = new(new sbyte[] { 0, 1, 0, 0, 0, 0 }),
            data = new()
            {
                battle_start_func_index = start,
                battle_end_func_index = start + (id == Ryo ? 3 : 1),
                battle_main_func_index = id switch { Gol => 1271, Dor => 1264, Ryo => 1487, _ => 0 },
                phase_start_func_index = id == Ryo ? 1484 : 0,
                phase_end_func_index = id == Ryo ? 1485 : 0
            }
        };
        party.data.monster_position[3] = id switch { Harpy or Wolf => -60, Gol => -32, Ryo => 32, _ => 0 };
        static MONSTER_ATTACK_DATA Attack(byte chance, int logic = 0, int display = 0) =>
            new() { attack_prob = chance, attack_func_index = logic, attack_disp_func_index = display };
        var actor = new MONSTER_DATA
        {
            id = id + "_00",
            opd_data = new() { name = id + "_00" },
            level = (byte)level,
            mochi_kin = (ushort)potch,
            hp = (ushort)hp,
            para = new(new ushort[] { (ushort)start, 126, 66, 102, 101, 163, 107 }),
            tokitama_data = (byte)(id is Wolf or Dor ? 138 : 0),
            tokitama_prob = (byte)(id is Wolf or Dor ? 10 : 0),
            item_data = new PARTY_ITEM[] { new() { item_no = VictoryGift(id), use_cnt = 32 }, new(), new() },
            item_prob = new(new byte[] { (byte)(VictoryGift(id) == 0 ? 0 : 255), 0, 0 }),
            attack_data = id switch
            {
                Wolf => new[] { Attack(50), Attack(30, 1285), Attack(20, 1286), Attack(0) },
                Harpy => new[] { Attack(50), Attack(30, 0, 1297), Attack(15, 1298), Attack(5, 1299) },
                Dor => new[] { Attack(30, 0, 1265), Attack(40, 0, 1266), Attack(30, 1267), Attack(0) },
                Gol => new[] { Attack(40, 0, 1272), Attack(25, 1273), Attack(35, 1274), Attack(0) },
                Ryo => new[] { Attack(50, 0, 1488), Attack(20, 0, 1489), Attack(30, 0, 1490), Attack(0) },
                _ => new[] { Attack(55), Attack(25, 0, 1469), Attack(20, 0, 1470), Attack(0) }
            },
            action_table_kazu = count
        };
        for (int i = 0; i < count; i++)
        {
            int overlay = i == slot ? callback : i == extra ? callback + 1 : 0;
            int length = overlay == 0 ? 1 : 0;
            actor.action_table.Add(new()
            {
                overlay_func_index = overlay,
                action_num = length,
                action = new(id == Rat && i == 7 ? length + 2 : length)
            });
        }
        return new()
        {
            id = id,
            monster_party_num = 1,
            is_battle_field_data = true,
            // Distinct synthetic scene keys and field markers catch bank/scene mixups.
            battle_field_data = new() { name = id, id = id, hd_field_id = "hd_" + id, battle_field_type = (uint)start },
            monster_party = new[] { party },
            monster_data = new[] { null!, actor }
        };
    }

    private static void CheckSecondBossAssets()
    {
        static bool Enter(BattleChapter chapter, int state = 0)
        {
            var start = new BattleChapter._Start_d__12 { __4__this = chapter, __1__state = state, __2__current = new() };
            bool wait = false;
            bool native = Gsd2StoryEncounterStart.Prefix(start, ref wait);
            Check(native != wait && (native || start.__2__current is null), "S2 boss did not yield its pending load.");
            return native;
        }
        static OPD_DATA? Override(int slot)
        {
            var original = OverlayFunctionBase.GetBossOPD(slot);
            var result = original;
            bool native = Gsd2StoryBossEffects.Prefix(slot, ref result);
            Check(native == (result == original), "S2 boss effect override did not respect native ownership.");
            return native ? null : result;
        }
        static void Complete<T>(AsyncOperationHandle<T> handle, T result)
        {
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
            handle.Result = result;
        }
        var game = OldSrcBase.game_work = new();
        var sys = game.sys_work;
        var run = Gsd2Runtime.Current = new() { IsAdmitted = true };
        const OpenWorldFeatures features = OpenWorldFeatures.Bosses | OpenWorldFeatures.EnemyDrops | OpenWorldFeatures.DropRarity;
        sys.yobi[0] = 1;
        var originalPairs = from a in Gsd2EncounterPlan.BossBanks
                            from b in Gsd2EncounterPlan.BossBanks
                            where a != b
                            select (a, b);
        Check(originalPairs.Count() == 20, "The retail five-boss cycle was changed.");
        foreach (var (source, target) in originalPairs.Concat(new[] { (Wolf, Harpy), (Wolf, Rat), (Harpy, Wolf), (Rat, Wolf) }))
        {
            bool wolf = source == Wolf || target == Wolf;
            run.CampaignSeed = Enumerable.Range(0, 500).Select(i => "boss-scope-" + i)
                .First(seed => Gsd2EncounterPlan.Boss(seed, source, wolf).Bank == target);
            string[] failures = ["pass", "custom", "custom-stats", "asset", "wrong-bank", "row", "code", "controller", "attack", "end",
                "action", "short", "art", "timeout", "cancel", "replace", "field", "no-actor", "wrong-actor"];
            if (target != Wolf) failures = [.. failures, "pack", "missing", "slot", "order", "late", "invalid", "empty-pack"];
            if (!wolf) failures = [.. failures, "legacy-stats"];
            foreach (string test in failures)
            {
                bool legacyStats = test == "legacy-stats";
                run.CampaignRules = wolf ? Profile(SevenSealsDifficulty.Original, CampaignExtras.MoreBosses, features: features).Options :
                    new(features | (legacyStats ? OpenWorldFeatures.BossStats : OpenWorldFeatures.None));
                var original = sys.battle_data = BossFixture(source);
                var donor = BossFixture(target);
                bool custom = test is "custom" or "custom-stats";
                if (custom)
                {
                    run.CampaignRules = Profile(SevenSealsDifficulty.Custom, wolf ? CampaignExtras.MoreBosses : CampaignExtras.None,
                        features: features | (test == "custom-stats" ? OpenWorldFeatures.BossStats : OpenWorldFeatures.None)).Options;
                    var moves = donor.monster_data[1].attack_data;
                    moves[0].attack = 120;
                    moves[0].attack_type = 1;
                    moves[0].attack_zokusei = 0x10;
                    moves[1].attack = 80;
                    moves[1].attack_type = 2;
                    moves[1].attack_zokusei = 0x20;
                }
                var sourceField = original.battle_field_data;
                var donorField = donor.battle_field_data;
                int donorEnd = donor.monster_party[0].data.battle_end_func_index;
                int storyEnd = original.monster_party[0].data.battle_end_func_index;
                if (legacyStats)
                {
                    // Synthetic chance item to verify the old donor-keyed rarity roll.
                    original.monster_data[1].item_data[1] = new() { item_no = 2, use_cnt = 2 };
                    original.monster_data[1].item_prob[1] = 12;
                }
                var chapter = new BattleChapter();
                Addressables.Handles.Clear();
                Check(!Enter(chapter) && sys.battle_data == original && Override(0) is null &&
                    Addressables.Handles.Count == (target == Wolf ? 1 : 2), "S2 graphics were changed before load.");
                var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.Handles["gsd2-classic-battle-battle-" + target];
                string pack = BossResource(target);
                var effects = target != Wolf ? (AsyncOperationHandle<OPD_RES2>)Addressables.Handles["gsd2-classic-boss_res-" + pack] : null;
                var art = new OPD_RES2 { name = pack };
                string[] names = BossSlots(target);
                foreach (string name in names) if (test != "missing" || name != names[^1])
                    art.opd_tbl.Add(test == "slot" ? null! : new() { name = test == "order" ? names[^1] : name });
                if (test == "cancel")
                {
                    Gsd2StoryEncounterExit.Postfix(chapter);
                    Check(handle.Released && effects?.Released != false && sys.battle_data == original &&
                        Override(0) is null, "Cancelled S2 boss leaked graphics.");
                    continue;
                }
                if (test != "timeout") Complete(handle, donor);
                if (effects is not null && test != "late")
                {
                    if (test == "pass") Check(!Enter(chapter) && sys.battle_data == original,
                        "S2 did not wait for donor boss effects.");
                    Complete(effects, art);
                }
                switch (test)
                {
                    case "asset": handle.Status = AsyncOperationStatus.Failed; break;
                    case "wrong-bank": donor.id = "boss_sie1"; break;
                    case "row": original.monster_party[0].monster_id[0] = 0; break;
                    case "code": donor.monster_party[0].monster_code[1] = 2; break;
                    case "controller": original.monster_party[0].data.phase_end_func_index = 12; break;
                    case "end": donor.monster_party[0].data.battle_end_func_index = 12; break;
                    case "attack": donor.monster_data[1].attack_data[1].attack_func_index = 88; break;
                    case "action": donor.monster_data[1].action_table[9].overlay_func_index = 77; break;
                    case "short": donor.monster_data[1].action_table[2].action_num = 5; break;
                    case "art": donor.monster_data[1].opd_data = null!; break;
                    case "wrong-actor": donor.monster_data[1].opd_data.name = "boss_hap2_00"; break;
                    case "no-actor": donor.monster_data[1] = null!; break;
                    case "field": donor.battle_field_data = null!; break;
                    case "timeout" or "late": UnityEngine.Time.realtimeSinceStartupAsDouble += 11; break;
                    case "pack": effects!.Status = AsyncOperationStatus.Failed; break;
                    case "empty-pack": effects!.Result = null; break;
                    case "invalid": effects!.Released = true; break;
                }
                Check(Enter(chapter), "S2 boss stayed pending after a terminal result.");
                if (!custom && test is not ("pass" or "replace" or "legacy-stats"))
                {
                    Check(sys.battle_data == original && handle.Released && effects?.Released != false &&
                        Override(0) is null && Enter(chapter) && sys.battle_data == original,
                        $"S2 boss {source} -> {target} did not fall back cleanly on {test}.");
                    Gsd2StoryEncounterExit.Postfix(chapter);
                    continue;
                }
                var applied = sys.battle_data!;
                var field = applied.battle_field_data;
                Check(applied.is_battle_field_data && !field.Destroyed && field.hd_field_id == "hd_" + source &&
                    (wolf ? field == sourceField : field != sourceField && field != donorField &&
                        field.id == target && field.name == target && field.battle_field_type == donorField.battle_field_type) &&
                    original.battle_field_data == sourceField && sourceField.hd_field_id == "hd_" + source &&
                    donor.battle_field_data == donorField && donorField.hd_field_id == "hd_" + target,
                    $"S2 lost the preloaded HD field or changed shared field data on {source} -> {target}.");
                var actor = applied.monster_data[1];
                var local = original.monster_data[1];
                var incoming = donor.monster_data[1];
                if (custom)
                {
                    var moves = actor.attack_data;
                    Check(moves[0].attack == ToranEncounterPlan.MovePower(120, incoming.level, actor.level, true, 1, 0x10) &&
                        moves[1].attack == ToranEncounterPlan.MovePower(80, incoming.level, actor.level, true, 2, 0x20) &&
                        moves[2].attack == 0 && incoming.attack_data[0].attack == 120 && incoming.attack_data[1].attack == 80 &&
                        actor.item_data == local.item_data && actor.mochi_kin == local.mochi_kin &&
                        (test == "custom-stats" || actor.level == local.level && actor.hp == local.hp && actor.para.ToArray().SequenceEqual(local.para.ToArray())),
                        $"S2 {test} lost boss move scaling, Custom stats or donor ownership on {source} -> {target}.");
                    Gsd2StoryEncounterExit.Postfix(chapter);
                    Check(sys.battle_data == original && actor.Destroyed && handle.Released && effects?.Released != false,
                        "S2 Custom boss data outlived the battle.");
                    continue;
                }
                var row = applied.monster_party[0];
                var controller = (wolf ? original : donor).monster_party[0].data;
                var rolls = Gsd2EncounterPlan.Stats(run.CampaignSeed, local.id);
                Check(row.data.battle_end_func_index == storyEnd && donorEnd != storyEnd &&
                    donor.monster_party[0].data.battle_end_func_index == donorEnd &&
                    original.monster_party[0].data.battle_end_func_index == storyEnd &&
                    row.data.battle_start_func_index == controller.battle_start_func_index &&
                    row.data.battle_main_func_index == controller.battle_main_func_index &&
                    row.data.phase_start_func_index == controller.phase_start_func_index &&
                    row.data.phase_end_func_index == controller.phase_end_func_index &&
                    row.data.monster_position[3] == controller.monster_position[3] &&
                    (wolf || row.data != controller && row.data.monster_position != controller.monster_position),
                    $"S2 transplanted a script end or lost battle choreography on {source} -> {target}.");
                Check(applied != donor && applied != original && actor != incoming && actor.id == incoming.id &&
                    actor.opd_data == incoming.opd_data && actor.action_table == incoming.action_table &&
                    actor.attack_data == incoming.attack_data && actor.tokitama_data == incoming.tokitama_data &&
                    actor.tokitama_prob == incoming.tokitama_prob && row.item_no == original.monster_party[0].item_no &&
                    actor.para[0] == (wolf ? ToranEncounterPlan.MovePower(incoming.para[0], incoming.level, local.level, true, 1, 0x10) : legacyStats ? ToranEncounterPlan.Stat(local.para[0], rolls[1]) : local.para[0]) &&
                    (wolf || actor.hp == (legacyStats ? ToranEncounterPlan.Stat(local.hp, rolls[0]) : local.hp)) &&
                    applied.monster_data[0] is null &&
                    actor.level == local.level && actor.mochi_kin == local.mochi_kin &&
                    actor.item_data == local.item_data && actor.item_prob == local.item_prob &&
                    Gsd2StoryEncounters.RewardKey(1, actor) == (wolf ? local.id : actor.id) && Gsd2StoryEncounters.RewardKey(0, actor) == actor.id,
                    $"S2 changed an ownership boundary on {source} -> {target}.");
                Gsd2CampaignVictoryRewards.Prefix(new BATTLE_WORK { monster_data = applied.monster_data }, out var drops);
                Check(actor.item_data[0].item_no == VictoryGift(source) &&
                    actor.item_prob[0] == (VictoryGift(source) == 0 ? 0 : 255), "S2 changed a guaranteed boss reward.");
                if (legacyStats)
                {
                    var planned = new Gsd2DropPlan(run.CampaignSeed).Roll(incoming.id, 1, 2, 2, 12, true, true);
                    Check(actor.item_data[1].item_no == planned.Item && actor.item_data[1].use_cnt == planned.Usage &&
                        actor.item_prob[1] == planned.Rate, "S2 rerolled a legacy boss drop or rate.");
                }
                Gsd2CampaignVictoryRewards.Finalizer(drops);
                Check(actor.item_data == local.item_data && actor.item_prob == local.item_prob, "S2 reward arrays leaked.");
                Gsd2StoryEncounterExit.Postfix(new());
                Check(!handle.Released && effects?.Released != true && !field.Destroyed && Override(-1) is null && Override(names.Length) is null,
                    "S2 closed the wrong boss or replaced an unknown effect.");
                for (int i = 0; i < names.Length; i++)
                    Check(Override(i) == art.opd_tbl[i], "Wrong S2 boss animation slot.");
                run.IsAdmitted = false;
                Check(Override(0) is null && Gsd2StoryEncounters.RewardKey(1, actor) == actor.id,
                    "S2 kept overrides after campaign deactivation.");
                run.IsAdmitted = true;
                var expected = test == "replace" ? sys.battle_data = BossFixture(source) : original;
                if (test == "replace") Check(Override(0) is null, "S2 touched a replacement bank.");
                Gsd2StoryEncounterExit.Postfix(chapter);
                Check(sys.battle_data == expected && handle.Released && effects?.Released != false &&
                    field.Destroyed == !wolf && !sourceField.Destroyed && !donorField.Destroyed &&
                    actor.Destroyed && applied.Destroyed && row.Destroyed && !local.Destroyed && !incoming.Destroyed &&
                    !art.Destroyed && Override(0) is null, "S2 boss copies, handles or effects outlived their scene.");
            }
        }
        run.CampaignSeed = "19";
        foreach (var extras in new[] { CampaignExtras.None, CampaignExtras.MoreBosses })
        {
            var original = sys.battle_data = BossFixture(Ryo);
            var chapter = new BattleChapter();
            Addressables.Handles.Clear();
            run.CampaignRules = Profile(SevenSealsDifficulty.Custom, extras,
                features: OpenWorldFeatures.Bosses | OpenWorldFeatures.BossStats).Options;
            Check(run.CampaignRules.MoreBosses == (extras == CampaignExtras.MoreBosses) &&
                Enter(chapter, state: 1) && sys.battle_data == original && Addressables.Handles.Count == 0,
                $"Seed 19 changed boss pool or intercepted a resumed coroutine with {extras}.");
            run.IsAdmitted = false;
            Check(Enter(chapter) && sys.battle_data == original && Addressables.Handles.Count == 0,
                "Unadmitted Sindar battle requested a donor.");
            run.IsAdmitted = true;
            Check(!Enter(chapter) && sys.battle_data == original, "Seed 19 skipped the Sindar boss load.");
            var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.Handles["gsd2-classic-battle-battle-boss_dor"];
            var effects = (AsyncOperationHandle<OPD_RES2>)Addressables.Handles["gsd2-classic-boss_res-dor"];
            var donor = BossFixture(Dor);
            var nativeMoves = donor.monster_data[1].attack_data;
            ushort[] powers = [600, 220, 350, 0];
            ushort[] flags = [16, 33, 161];
            for (int i = 0; i < flags.Length; i++)
            {
                nativeMoves[i].attack = powers[i];
                nativeMoves[i].attack_type = 2;
                nativeMoves[i].attack_zokusei = flags[i];
            }
            nativeMoves[2].kaisu = 2;
            nativeMoves[2].tech = 107;
            var art = new OPD_RES2 { name = "dor" };
            foreach (string name in BossSlots(Dor)) art.opd_tbl.Add(new() { name = name });
            Complete(handle, donor);
            Complete(effects, art);
            Check(Enter(chapter) && sys.battle_data!.id == Dor && sys.battle_data.battle_field_data.hd_field_id == "hd_" + Ryo &&
                sys.battle_data.monster_party[0].data.battle_end_func_index == 1486 && Override(0) == art.opd_tbl[0],
                $"Seed 19 lost Bone Dragon, the Sindar scene or the story end with {extras}.");
            var dragon = sys.battle_data!.monster_data[1];
            Check(dragon.level == 25 && dragon.hp == 2500 &&
                dragon.attack_data.ToArray().Select(m => m.attack).SequenceEqual(new ushort[] { 90, 50, 50, 0 }) &&
                dragon.attack_data[0] is { attack_type: 2, attack_zokusei: 16, attack_disp_func_index: 1265 } &&
                nativeMoves.ToArray().Select(m => m.attack).SequenceEqual(powers) &&
                dragon.attack_data[2] is { attack_func_index: 1267, tech: 107, kaisu: 2, attack_zokusei: 161, attack_prob: 30 } &&
                Enter(chapter, state: 1) && sys.battle_data.monster_data[1] == dragon && dragon.attack_data[2].attack == 50,
                "Seed 19 must scale Bone Dragon's moves exactly once without changing the native asset or script.");
            Gsd2StoryEncounterExit.Postfix(chapter);
            Check(sys.battle_data == original && handle.Released && effects.Released && Override(0) is null,
                "Seed 19 did not restore the Sindar encounter.");
            run.CampaignRules = Profile(SevenSealsDifficulty.Custom, extras).Options;
            int before = Addressables.Count;
            Check(Enter(chapter) && sys.battle_data == original && Addressables.Count == before,
                "Sindar battle requested a donor with boss shuffle off.");
        }
        run.CampaignRules = Profile(SevenSealsDifficulty.Custom, features: OpenWorldFeatures.Bosses).Options;
        var native = sys.battle_data = BossFixture(Wolf);
        int requested = Addressables.Count;
        Check(Enter(new()) && sys.battle_data == native && requested == Addressables.Count && Override(0) is null,
            "S2 requested a boss pack with expanded bosses off.");
        Gsd2StoryEncounters.Release();
        Gsd2Runtime.Current = null;
        Console.WriteLine("Passed 20 legacy and four Golden Wolf directed S2 exchanges, Custom boss moves with and without stat rolls, seed 19 in both pools, HD fields, donor art, story end, drops, rollback and cleanup.");
    }
}
