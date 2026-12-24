using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Difficulty = SuikodenRandomizer.Core.Discovery.SevenSealsDifficulty;

internal static partial class S2CombatChecks
{
    private static OpenWorldOptions SecondRules(Difficulty difficulty, bool shuffle, CampaignExtras extras = default) =>
        OpenWorldOptions.ForStory(shuffle ? OpenWorldFeatures.Enemies : OpenWorldFeatures.None, false, 1, 1,
            EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, difficulty, false, extras);

    private static void CheckShuffleBalance()
    {
        // Greenhill Forest. Five level 15 allies and one level 32 leader, then three of each.
        ReplayGreenhill("2", 8, [1, 1, 1, 1, 4, 1], "we_01", 4, "wh_00", 13, [2, 2, 2, 2, 3, 2]);
        ReplayGreenhill("4", 10, [1, 1, 1, 4, 4, 4], "vc07_00", 8, "vg11_00", 7, [6, 5, 5, 5, 6, 6]);
        var local = ToranEncounterPlan.Layout([1, 1, 1, 1, 4, 1]);
        Require(Gsd2EncounterPlan.KeepsLevels(local, "6", _ => 15) &&
            Gsd2EncounterPlan.KeepsLevels(local, "1113", code => code == 4 ? (byte)32 : (byte)15) &&
            !Gsd2EncounterPlan.KeepsLevels(local, "6", code => code == 4 ? (byte)32 : (byte)15),
            "A safe mixed layout was lost or an unsafe merge accepted.");
        var rare = ToranEncounterPlan.Layout([4, 4, 4, 2, 1, 3]);
        static byte MatildaLevel(byte code) => code == 4 ? (byte)52 : (byte)50;
        for (int i = 1; i <= 100; i++)
        {
            var other = Gsd2EncounterPlan.BalancedRegular($"test-{i}", "wi_01", "wi_00_00", 7, rare, MatildaLevel);
            Require(other is { } pick && Gsd2EncounterPlan.KeepsLevels(rare,
                Gsd2EncounterPlan.RegularBanks.Single(b => b.Bank == pick.Bank).Shapes.Split(' ')[pick.Row], MatildaLevel),
                "The unique late Matilda layout needs a different grouping with the same levels.");
        }
        foreach (var profile in new[] { Difficulty.Original, Difficulty.Hard, Difficulty.Expert })
        {
            ReplaySecondOffense(profile, false);
            ReplaySecondOffense(profile, true);
        }
        CheckSecondCurves();
        Console.WriteLine("PASS S2 normal-route Shuffle. Greenhill level counts, early power limits, difficulty, magic, native controls and retries.");
    }

    private static void ReplayGreenhill(string seed, int row, sbyte[] codes, string oldBank, int oldRow,
        string bank, int index, sbyte[] incoming)
    {
        var chapter = new BattleChapter();
        var sys = OldSrcBase.game_work.sys_work = new();
        var original = sys.battle_data = PassBank("ve03_00", row, codes, 15, (1, 38), (4, 158));
        original.monster_data[4].level = 32;
        sys.yobi[0] = (byte)(row + 1);
        var donor = PassBank(bank, index, incoming, 33, incoming.Distinct().Select(c => ((int)c, (ushort)135)).ToArray());
        var shape = ToranEncounterPlan.Layout(codes.Select(x => (byte)x).ToArray()).Shape;
        var previous = Gsd2EncounterPlan.Regular(seed, original.id, original.monster_data[1].id, row, shape, true);
        Require(previous == new Gsd2EncounterPlan.Formation(oldBank, oldRow), "Unexpected original seed selection.");
        Gsd2Runtime.Current = new()
        {
            IsAdmitted = true,
            CampaignSeed = seed,
            CampaignRules = SecondRules(Difficulty.Expert, true, CampaignExtras.MixedFormations)
        };
        Require(!Gsd2StoryEncounters.Ready(chapter) && Addressables.LastKey.EndsWith(bank, StringComparison.Ordinal),
            "Greenhill did not request the safe donor.");
        var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
        handle.Result = donor;
        handle.IsDone = true;
        handle.Status = AsyncOperationStatus.Succeeded;
        Require(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.Ready(chapter), "Greenhill retry failed.");
        var battle = sys.battle_data;
        var actual = battle.monster_party[row].monster_code.ToArray().Select(code => battle.monster_data[code].level);
        Require(actual.Order().SequenceEqual(codes.Select(code => original.monster_data[code].level).Order()) &&
            battle.id == bank && donor.monster_data[incoming[0]].level == 33, "Level multiplicity or original data changed.");
        Gsd2StoryEncounters.Release(chapter);
        Require(handle.Released && sys.battle_data == original, "Greenhill retained a foreign bank.");
    }

    private static void ReplaySecondOffense(Difficulty difficulty, bool shuffle)
    {
        var sys = OldSrcBase.game_work.sys_work = new();
        var chapter = new BattleChapter();
        var original = sys.battle_data = PassBank("vb17_00", 2, [5, 5, 5, 0, 0, 0], 3, (5, 24));
        const string seed = "pass-power";
        var choice = Gsd2EncounterPlan.Regular(seed, original.id, original.monster_data[1].id, 2, "3")!.Value;
        var donor = PassBank(choice.Bank, choice.Row, [5, 5, 5, 0, 0, 0], 3, (5, 24));
        var actor = (shuffle ? donor : original).monster_data[5];
        actor.para = new(new ushort[] { 18, 12, 6, 7, 8, 9, 10 });
        actor.attack_data[0].attack_prob = 50;
        actor.attack_data[1] = new() { attack = 12, attack_prob = 30, attack_type = 2, attack_zokusei = 33, tech = 17 };
        actor.attack_data[2] = new() { attack = 24, attack_prob = 20, attack_type = 2, attack_zokusei = 16, kaisu = 3, status_prob = 20 };
        actor.attack_data[3] = new() { attack = 90, attack_prob = 0, attack_type = 1, attack_zokusei = 16 };
        var options = SecondRules(difficulty, shuffle);
        Gsd2Runtime.Current = new() { IsAdmitted = true, CampaignSeed = seed, CampaignRules = options };
        sys.yobi[0] = 3;
        if (shuffle)
        {
            Require(!Gsd2StoryEncounters.Ready(chapter), "Missing donor wait.");
            var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
            handle.Result = donor;
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
        }
        Require(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.Ready(chapter), "Power retry failed.");
        var selected = sys.battle_data.monster_data[5];
        var moves = selected.attack_data;
        var bonus = ToranEncounterPlan.EnemyBonuses(options, seed, actor.id, false, second: true);
        Require(selected.level == 3 && moves[0].attack == bonus.Increase(24, 3, true) &&
            selected.para[0] == bonus.Increase(18, 3, true) && selected.para[1] == bonus.Increase(12, 3, false) &&
            moves[1].attack == bonus.Increase(12, 3, false) && moves[1].tech == 17 &&
            moves[2].attack == bonus.Increase(24, 3, true, true) &&
            moves[2].kaisu == 3 && moves[2].status_prob == 20 && moves[3].attack == 90,
            "Attack profile changed the wrong field, skipped magic or compounded on retry.");
        if (difficulty != Difficulty.Original)
        {
            Require(moves[0].attack is >= 28 and <= 29 && moves[1].attack is >= 14 and <= 16 &&
                selected.para[1] == moves[1].attack && moves[2].attack is >= 28 and <= 29, "Early power limits.");
            var profile = shuffle
                ? ToranEncounterPlan.SpeciesStats(options, seed, actor.id, 3, 3, actor.hp, actor.para.ToArray(), true, false, null)
                : ToranEncounterPlan.SecondProfile(options, seed, actor.id, 3, actor.hp, actor.para.ToArray(), false, null).Stats;
            int factor = difficulty == Difficulty.Hard ? 110 : 120;
            int Expected(int i) => (profile[i] * factor + 50) / 100;
            Require(selected.hp == Expected(0) && Enumerable.Range(3, 5).All(i => selected.para[i - 1] == Expected(i)),
                "The second HP or non-attack bonus was skipped or applied twice on retry.");
        }
        else Require(moves[0].attack == 24 && moves[1].attack == 12 && (shuffle || sys.battle_data == original),
            "Original difficulty added offense.");
        Gsd2StoryEncounters.Release(chapter);
        Require(sys.battle_data == original && actor.attack_data[0].attack == 24 && actor.attack_data[1].attack == 12 &&
            actor.hp == 35 && actor.para.ToArray().SequenceEqual(new ushort[] { 18, 12, 6, 7, 8, 9, 10 }),
            "Difficulty persisted in native assets.");
    }

    private static void CheckSecondCurves()
    {
        var hard = SecondRules(Difficulty.Hard, true);
        var expert = SecondRules(Difficulty.Expert, true);
        var original = SecondRules(Difficulty.Original, true);
        var strongest = new ToranEncounterPlan.EnemyBoost(40, 35, 20);
        for (int level = 1; level <= 3; level++)
            for (ushort power = 1; power <= 50; power++)
            {
                int boosted = strongest.Increase(power, level, true);
                Require(boosted >= power && boosted <= Math.Max(29, (int)power) &&
                    (power >= 30 || boosted - 16 + 8 < 22), "New early one-hit knockout or weakened native move.");
            }
        Require(strongest.Move(16, 2, 2, 16, true) == 22 && strongest.Move(6, 2, 2, 33, false) == 8 &&
            strongest.Move(29, 4, 1, 16, false) == 35 && strongest.Move(36, 5, 1, 16, false) == 41 &&
            strongest.Move(52, 5, 1, 16, false) == 52, "Early limits swallowed the increase or reduced stronger moves.");
        var permanent = OpenWorldOptions.ForStory(OpenWorldFeatures.Enemies, true, 1, 1,
            EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, Difficulty.Expert);
        Require(ToranEncounterPlan.EnemyBonuses(permanent, "seed", "a", false, second: true) == default,
            "Permanent Death picked up standard Shuffle bonuses.");
        ushort[] extremes = [0, 0, 0, 999, 5, 10, 30];
        Require(strongest.Apply(29999, extremes, 55) == 30000 &&
            extremes.SequenceEqual(new ushort[] { 0, 0, 0, 999, 6, 12, 36 }) &&
            strongest.Apply(0, new ushort[7], 1) == 0, "Native zeros or HP/stat limits changed.");
        foreach (string seed in Enumerable.Range(1, 256).Select(i => $"curve-{i}"))
        {
            var h = ToranEncounterPlan.EnemyBonuses(hard, seed, "a", false, second: true);
            var e = ToranEncounterPlan.EnemyBonuses(expert, seed, "a", false, second: true);
            Require(h is { Physical: >= 20 and <= 30, Magic: >= 15 and <= 25, Other: 10 } &&
                e is { Physical: >= 30 and <= 40, Magic: >= 25 and <= 35, Other: 20 } &&
                e.Physical == h.Physical + 10 && e.Magic == h.Magic + 10 &&
                e.Move(0, 10, 2, 33, false) == 0 && e.Move(45, 8, 2, 0, false) == 45 &&
                ToranEncounterPlan.EnemyBonuses(original, seed, "a", false, second: true) == default &&
                ToranEncounterPlan.EnemyBonuses(expert, seed, "a", true, second: true) == default &&
                ToranEncounterPlan.EnemyBonuses(SecondRules(Difficulty.Custom, true), seed, "a", false, second: true) == default,
                "Boss, Custom, Original, no-power control or offense range.");
            foreach (var boost in new[] { h, e })
            {
                ushort[] stats = [100, 100, 100, 100, 100, 100, 100];
                Require(boost.Apply(1000, stats, 40) == 1000 + 10 * boost.Other &&
                    stats[0] == boost.Move(100, 40, 1, 16, false) && stats[0] == 100 + boost.Physical &&
                    stats[1] == boost.Move(100, 40, 2, 33, false) && stats[1] == 100 + boost.Magic &&
                    stats.Skip(2).All(v => v == 100 + boost.Other), "Wrong power or HP and other stat multiplier.");
            }
            Require(ToranEncounterPlan.EnemyBonuses(SecondRules(Difficulty.Expert, true, CampaignExtras.WiderStats), seed, "a", false, second: true) == e,
                "Wider ranges changed the extra bonus.");
        }
        foreach (ushort hp in new ushort[] { 0, 1, 40, 220, 1700, ushort.MaxValue })
        {
            ushort[] prior = new ushort[8];
            for (int level = 1; level <= 99; level++)
            {
                var current = ToranEncounterPlan.SpeciesStats(original, "check", "actor", 58, level, hp,
                    [150, 50, 1, 400, 75, 61, 0], true, false, null);
                Require(current.Zip(prior).All(x => x.First >= x.Second) && current[7] == 0 &&
                    (hp != 0 || current[0] == 0) && (level != 3 || hp == 0 || current[0] is >= 17 and <= 61),
                    "Non-monotone durability, lost zero, or pass HP outlier.");
                prior = current;
            }
        }
    }
}
