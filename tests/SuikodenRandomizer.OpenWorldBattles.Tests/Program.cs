using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed class AvatarRuntime
    {
        public static AvatarRuntime? Current;
        internal sealed class RuneSlot { internal byte Equipped; }
        internal RuneSlot StoryRunes = new();
        internal Dictionary<int, int> Donors = new();
        internal int MapDisplayId(int id) => Donors.GetValueOrDefault(id, id);
        internal static string Folder = "";
        public bool IsAdmitted = true;
        public bool IsFixedRoster { get; set; }
        public ToranCampaign? Discovery => ToranCampaign.Current;
        public bool IsActive => true;
        public bool TreasureActive => true;
        public SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile TreasureProfile =>
            SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create(CampaignSeed);
        public string CampaignSeed = "TEO";
        public OpenWorldOptions CampaignRules = new(OpenWorldFeatures.None, experienceMultiplier: 1);
        internal int[] ActiveSlots = [];
        internal int[] ActiveResidentSlots() => ActiveSlots;
        public void Trace(string message) { }
    }
}

internal static partial class Program
{
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    private static MONSTER_DATA_SO Actor(string name, byte level, ushort hp, short gold)
    {
        var actor = new MONSTER_DATA_SO { id = name, ArtAndAi = name, level = level, hp = hp, mochi_kin = gold, item = new(new byte[] { level, 5, 0, 0, 0, 0 }) };
        for (int i = 0; i < 6; i++) actor.noryoku[i] = (ushort)(level * 2 + i);
        return actor;
    }

    private static MONSTER_PARTY_DATA_SO Party(string id, int flags, byte[] codes) => new()
    {
        id = id,
        monster_kazu = codes.Count(code => code != 0),
        party_flg = flags,
        monster_code = codes,
        item_no = 7
    };

    private static void CheckExperience(AvatarRuntime campaign)
    {
        void Award(int fighters, int[] before, params int[] expected)
        {
            BattleBase.battle_work = new() { player_kazu = fighters };
            BattleBase.exit_work = new() { exp = before };
            S1CampaignExperience.Postfix();
            var actual = BattleBase.exit_work.exp!;
            Check(actual.Count == expected.Length && expected.Select((n, i) => actual[i] == n).All(equal => equal),
                $"Unexpected battle XP for {fighters} fighters and {before.Length} awards.");
        }

        campaign.CampaignRules = new(experienceMultiplier: 3);
        Award(1, new[] { 71, 18, 92 }, 71, 54, 92);
        Award(6, new[] { 71, 12, 0, 10, 1, 45, int.MaxValue, 93 }, 71, 36, 0, 30, 3, 135, int.MaxValue, 93);
        Award(1, Array.Empty<int>());
        Award(6, new[] { 71, 12, 1, 4, 8, 5 }, 71, 12, 1, 4, 8, 5);
        Award(0, new[] { 71, 12 }, 71, 12);
        Award(7, new[] { 71, 1, 2, 3, 4, 5, 6, 7 }, 71, 1, 2, 3, 4, 5, 6, 7);
        BattleBase.battle_work = new() { player_kazu = 1 };
        BattleBase.exit_work = null;
        S1CampaignExperience.Postfix();
        BattleBase.exit_work = new();
        S1CampaignExperience.Postfix();
        BattleBase.battle_work = null;
        S1CampaignExperience.Postfix();
        campaign.CampaignRules = new(experienceMultiplier: 1);
        Award(1, new[] { 71, 12 }, 71, 12);
        AvatarRuntime.Current = null;
        campaign.CampaignRules = new(experienceMultiplier: 4);
        Award(1, new[] { 71, 12 }, 71, 12);
    }

    private static void Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--s2-combat-example")
        {
            S2CombatChecks.Run(args[1], args[2]);
            return;
        }
        if (args.Length == 2 && args[0] == "--audit-variety")
        {
            VarietyChecks.AuditNative(args[1]);
            return;
        }
        if (args.Length is 2 or 3 && args[0] == "--compare-balance")
        {
            CompareBalance(args[1], args.Length == 3 ? args[2] : null);
            return;
        }
        CheckSharedExperience();
        CheckPalacePatrols();
        CheckRegionalCurve();
        CheckDifficulty();
        CheckShuffleDifficulty();
        CheckCampaignVariants();
        CheckEliteRecovery();
        CheckVariantAbilities();
        CheckDefeatRetry();
        var seed = "TEO";
        var levels = new HashSet<int>();
        for (int i = 0; i < 512; i++)
        {
            string key = "seals-" + i;
            var guards = Enumerable.Range(1, 7).Select(s => ToranEncounterPlan.Guardian(key, s)).ToArray();
            Check(guards.Select(g => g.Rgb).Distinct().Count() == 7 && guards.Select(g => g.Bank).Distinct().Count() == 5 &&
                guards.All(g => ToranEncounterPlan.IsShuffleBoss(g.Bank)), "Missing guardian color or unsafe boss.");
            var doll = ToranEncounterPlan.WorldStrength(key, "va4_map_03_battle_01_monster_data_00", 12, [300, 40, 21, 2, 17, 25, 20]);
            Check(doll.Level is >= 18 and <= 62 && (doll.Level < 45 || doll.Stats[0] > 2000), "Early boss kept a low HP budget.");
            levels.Add(doll.Level);
            var field = ToranEncounterPlan.WorldStrength(key, "a_data_battle_00_monster_data_00", 5, [18, 31, 5, 5, 16, 9, 12]);
            Check(field.Level is >= 2 and <= 8 && field.Stats.All(v => v > 0), "Opening field lost its training range.");
            for (int s = 1; s <= 7; s++)
            {
                string id = guards[s - 1].Bank + "_monster_data_00";
                var guard = ToranEncounterPlan.WorldStrength(key, id, 60, [8000, 500, 80, 120, 130, 410, 90], s);
                Check(guard.Level is >= 16 and <= 55 && guard.Stats[0] is > 0 and <= 30000, "Guardian strength out of range.");
            }
        }
        Check(levels.Count >= 43, "Boss levels still cluster by chapter.");
        string[] bosses = { "va4_map_03_battle_01", "vb5g_map_01_battle_01", "vc3_map_29_battle_01", "vc6_map_13_battle_01", "vac_map_28_battle_01" };
        for (int i = 0; i < 512; i++)
        {
            var destinations = bosses.Select(bank => ToranEncounterPlan.Boss(i.ToString(), bank).Bank).ToArray();
            Check(destinations.Distinct().Count() == bosses.Length && bosses.Zip(destinations).All(p => p.First != p.Second),
                "Each solo boss must move to a unique other location.");
        }
        Check(!ToranEncounterPlan.IsShuffleBoss("vzv_map_00_battle_00") && ToranEncounterPlan.IsStatBoss("vzv_map_00_battle_00") &&
            !ToranEncounterPlan.IsStatBoss("ve1_map_00_battle_01"), "Final boss identity and forced defeat must stay native.");
        for (int roll = 0; roll < 256; roll++)
            Check(ToranEncounterPlan.Stat(100, (byte)roll) is >= 80 and <= 120 && ToranEncounterPlan.Stat(0, (byte)roll) == 0,
                "Stat variation escaped its configured limits.");

        var campaign = AvatarRuntime.Current = new AvatarRuntime();
        var game = OldSrcBase.game_work;
        var owner = game.battle_data;
        game.war_no = 1;
        var a = Actor("a_data_battle_00_monster_data_00", 4, 30, 12);
        var b = Actor("a_data_battle_00_monster_data_01", 6, 70, 33);
        var local = Party("a_data_battle_00_monster_party_01", 100, new byte[] { 2, 0, 1, 0, 0, 1 });
        var original = owner.battle_ground = new() { id = "a_data_battle_00", monster_data = new[] { a, b }, monster_party = new[] { local, local } };
        Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == original && Addressables.Count == 0, "Disabled options changed native combat.");

        campaign.CampaignRules = new(OpenWorldFeatures.Enemies);
        var planned = ToranEncounterPlan.Regular(seed, original.id, a.id, local.id, "12")!.Value;
        Check(!ToranDiscoveryBattles.Ready() && !ToranDiscoveryBattles.Ready() && Addressables.Count == 1 &&
            owner.battle_ground == original, "Waiting for donor data published partial combat state.");
        var c = Actor("rare", 59, 800, 1111);
        var d = Actor("guard", 55, 600, 2222);
        var incoming = Party("donor", 100, new byte[] { 0, 2, 1, 2, 0, 0 });
        incoming.item_no = 99;
        var donor = new VIL_BATTLE_SO
        {
            id = planned.Bank,
            hd_scene_name = "wrong backdrop",
            monster_data = new[] { c, d },
            monster_party = Enumerable.Repeat(incoming, planned.Row + 1).ToArray()
        };
        var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
        handle.IsDone = true;
        handle.Status = AsyncOperationStatus.Succeeded;
        handle.Result = donor;
        Check(ToranDiscoveryBattles.Ready(), "A ready donor failed to enter combat.");
        var active = owner.battle_ground;
        Check(active != original && active.hd_scene_name == original.hd_scene_name && active.monster_party[1].monster_kazu == 3 &&
            active.monster_party[1].item_no == 7, "Original encounter location, size or drop changed.");
        var single = active.monster_data[0];
        var repeated = active.monster_data[1];
        Check(single.ArtAndAi == c.ArtAndAi && single.level == b.level && single.hp == b.hp && single.mochi_kin == b.mochi_kin &&
            repeated.ArtAndAi == d.ArtAndAi && repeated.level == a.level && repeated.hp == a.hp && repeated.mochi_kin == a.mochi_kin &&
            single.item[0] == b.item[0] && repeated.item[0] == a.item[0] && repeated.noryoku[4] == a.noryoku[4],
            "An empty position or repeated species changed the local stats, XP level or rewards.");
        Check(ToranDiscoveryBattles.Ready() && active == owner.battle_ground && Addressables.Count == 1 &&
            ToranDiscoveryBattles.OriginalGround(owner) == original, "Retry reloaded an active donor or lost its authentic location.");
        ToranDiscoveryBattles.LeaveChapter(new BattleChapter());
        Check(owner.battle_ground == active && !handle.Released, "A previous chapter disposed the new battle's resources.");
        ToranDiscoveryBattles.LeaveChapter(ChapterManager.GR1Instance.activeChapter);
        Check(owner.battle_ground == original && active.Destroyed && repeated.Destroyed && handle.Released &&
            !donor.Destroyed && c.hp == 800 && d.mochi_kin == 2222, "Battle cleanup damaged native assets or leaked a lease.");

        campaign.CampaignRules = new(OpenWorldFeatures.EnemyStats);
        Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[0].ArtAndAi == a.ArtAndAi &&
            owner.battle_ground.monster_data[0].hp == ToranEncounterPlan.Stat(a.hp, ToranEncounterPlan.StatRoll(seed, a.id)[0]) &&
            owner.battle_ground.monster_data[0].noryoku != a.noryoku, "Stat-only variation changed identity or shared a native stat array.");
        ToranDiscoveryBattles.Release();

        campaign.CampaignRules = new(OpenWorldFeatures.Enemies);
        Check(!ToranDiscoveryBattles.Ready(), "Delayed donor was not requested.");
        UnityEngine.Time.realtimeSinceStartupAsDouble += 11;
        Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == original &&
            ((AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!).Released, "Load timeout did not recover to the original battle.");

        game.war_no = -1;
        var dragon = Actor("vb5g_map_01_battle_01_monster_data_00", 30, 3700, 2000);
        var dragonParty = Party("dragon", unchecked((int)0xc0000000), new byte[] { 1, 0, 0, 0, 0, 0 });
        var chamber = owner.battle_ground = new() { id = "vb5g_map_01_battle_01", monster_data = new[] { dragon }, monster_party = new[] { dragonParty } };
        campaign.CampaignRules = new(OpenWorldFeatures.Bosses | OpenWorldFeatures.BossStats);
        Check(!ToranDiscoveryBattles.Ready() && !ToranDiscoveryBattles.Ready(), "Invalid stock party index must use the original fallback.");
        var bossHandle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.LastHandle!;
        bossHandle.Result = new() { id = ToranEncounterPlan.Boss(seed, chamber.id).Bank, monster_data = new[] { c }, monster_party = new[] { dragonParty } };
        bossHandle.IsDone = true;
        bossHandle.Status = AsyncOperationStatus.Succeeded;
        Check(ToranDiscoveryBattles.Ready() && owner.battle_ground.monster_data[0].ArtAndAi == c.ArtAndAi &&
            ToranDiscoveryBattles.OriginalGround(owner)!.monster_data[0].id == dragon.id &&
            owner.battle_ground.monster_data[0].hp == ToranEncounterPlan.Stat(dragon.hp, ToranEncounterPlan.StatRoll(seed, dragon.id)[0]),
            "The shuffled boss lost its challenge tier or its original victory gate.");
        ToranDiscoveryBattles.Release();
        DropChecks.Run(campaign);
        CheckExperience(campaign);
        Gsd2RewardChecks.Run();
        Gsd2EncounterChecks.Run();
        CheckSecondBossAssets();
        Gsd2ChestChecks.Run(args);
        GuardianChecks.Run();
        NeclordBattleChecks.Run();
        VarietyChecks.Run();
        CheckNativeAttacks();
        CheckRegionalShuffle();
        S2CombatChecks.Run();
        Console.WriteLine("Passed 512 boss permutations and native adapter replays for sparse formations, retries, rewards, stats, loading, victory identity and native XP slots.");
    }
}
