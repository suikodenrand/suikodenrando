using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static partial class S2CombatChecks
{
    private static void EarlyPower()
    {
        static int Power(ushort power, int from, int to, byte type = 1, ushort flags = 16, bool boss = false) =>
            ToranEncounterPlan.MovePower(power, from, to, boss, type, flags);

        Require(Power(188, 44, 4) == 29 && Power(185, 44, 4) == 29 &&
            Power(176, 36, 3) == 21 && Power(320, 36, 3, 2) == 25 &&
            Power(250, 51, 3) == 21 && Power(270, 51, 3) == 22 && Power(320, 51, 3) == 24,
            "Pass encounter powers or physical special classification changed.");
        Require(Power(320, 36, 3, 2, 1) == 13 && Power(0, 36, 3, 2) == 0 &&
            Power(25, 3, 3, 2) == 25 && Power(23, 3, 3) == 23 &&
            Power(320, 36, 3, 2, 17) == 25 && Power(310, 53, 3) == 24,
            "Real magic, zero, own-level move, mixed flags or Knight power.");
        Require(Power(340, 56, 25, boss: true) == 75 &&
            Power(320, 36, 3, 2, 16, true) == Power(320, 36, 3, 2, 1, true),
            "Boss rules changed for physical specials.");

        // A level increase must never reduce power at the end of the early curve.
        foreach (int from in new[] { 1, 2, 3, 4, 5, 7, 10, 12, 13, 14, 17, 36, 44, 51, 53, 58, 99 })
            foreach (ushort power in new ushort[] { 0, 1, 10, 20, 25, 40, 55, 74, 100, 185, 188, 260, 320, 740, 65535 })
                foreach (byte type in new byte[] { 1, 2 })
                {
                    int prior = 0;
                    for (int level = 1; level <= 99; level++)
                    {
                        int legacy = power == 0 ? 0 : Math.Clamp((power * level + from / 2) / from, 1,
                            type == 1 ? 7 * level + 4 : 4 * level + 1);
                        int actual = Power(power, from, level, type);
                        Require(actual >= prior && actual >= legacy && actual <= 7 * level + 4 &&
                            (level < 14 || actual == legacy) && Power(power, from, level, type, 1) == legacy,
                            "Physical progression, cap, legacy range or spell power.");
                        prior = actual;
                    }
                }
        Console.WriteLine("PASS S2 physical move growth, spell and boss controls, levels 1–99.");
    }

    private static BATTLE_DATA PassBank(string id, int row, sbyte[] codes, byte level, params (int Code, ushort Power)[] moves)
    {
        var party = new MONSTER_PARTY_DATA { monster_kazu = codes.Count(c => c != 0), monster_code = new(codes) };
        var bank = new BATTLE_DATA { id = id, monster_data = new(8), monster_party = Enumerable.Repeat(party, row + 1).ToArray() };
        bank.monster_data[1] = Monster(id + "_00", level, 35, 40, 1);
        foreach (var (code, power) in moves)
            bank.monster_data[code] = Monster($"{id}_{code - 1:D2}", level, 35, power, code);
        return bank;
    }

    private static void ReplayPass()
    {
        EarlyPower();
        var bees = PassBank("vb17_00", 2, [5, 5, 5, 0, 0, 0], 3, (5, 23));
        var trio = PassBank("vf07_00", 11, [2, 1, 3, 0, 0, 0], 36, (1, 180), (2, 176), (3, 185));
        for (int i = 1; i <= 3; i++)
        {
            var moves = trio.monster_data[i].attack_data;
            moves[0].attack_prob = 70;
            moves[1] = new() { attack_type = 2, attack_zokusei = 16, attack_prob = 30, attack = 320, tech = 170, attack_func_index = 614 + i };
            moves[2] = new() { attack_type = 2, attack_zokusei = 16, attack_prob = 0, attack = 270 };
        }
        Replay(bees, 2, "3", trio, 11, [21, 21, 22], 3);
        Replay(PassBank("vb17_00", 1, [2, 3, 2, 0, 0, 0], 4, (2, 40), (3, 40)), 1, "12",
            PassBank("vg15_00", 5, [6, 5, 6, 0, 0, 0], 44, (5, 185), (6, 188)), 5, [29, 29], 4);
        Replay(PassBank("vb17_00", 8, [7, 7, 7, 7, 7, 7], 3, (7, 20)), 8, "6",
            PassBank("vi06_00", 14, [4, 5, 4, 3, 6, 3], 51, (3, 250), (4, 260), (5, 270), (6, 320)), 14, [21, 21, 22, 24], 3);
        Console.WriteLine("PASS three S2 Pass formations, 12 slots, repeats, variants, native control and restoration.");
    }

    private static void Replay(BATTLE_DATA original, int row, string shape, BATTLE_DATA donor, int index, int[] expected, int level)
    {
        var chapter = new BattleChapter();
        var sys = OldSrcBase.game_work.sys_work = new();
        int rolls = OldSrcBase.Rolls;
        sys.yobi[0] = (byte)(row + 1);
        sys.battle_data = original;
        string seed = Enumerable.Range(1, 10000).Select(n => "pass/" + n).First(value =>
            Gsd2EncounterPlan.Regular(value, original.id, original.monster_data[1].id, row, shape, true) ==
            new Gsd2EncounterPlan.Formation(donor.id, index));
        var codes = donor.monster_party[index].monster_code.ToArray().Where(c => c > 0).Distinct().OrderBy(c => c).ToArray();
        var initial = codes.Select(c => donor.monster_data[c].attack_data[0].attack).ToArray();
        foreach (bool enabled in new[] { false, true })
        {
            Gsd2Runtime.Current = new()
            {
                IsAdmitted = true,
                CampaignSeed = seed,
                CampaignRules = OpenWorldOptions.ForStory(OpenWorldFeatures.Enemies, false, 4, 4,
                    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Original, false,
                    CampaignExtras.MixedFormations | (enabled ? CampaignExtras.EnemyVariants | CampaignExtras.WiderStats : CampaignExtras.None))
            };
            Require(!Gsd2StoryEncounters.Ready(chapter) && Addressables.LastKey.EndsWith(donor.id, StringComparison.Ordinal), "Wrong donor.");
            var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
            handle.Result = donor;
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
            Require(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.Ready(chapter), "Encounter retry failed.");
            var battle = sys.battle_data;
            Require(battle.monster_party[row].monster_code.ToArray().SequenceEqual(donor.monster_party[index].monster_code.ToArray()),
                "Formation assignment changed.");
            for (int i = 0; i < codes.Length; i++)
            {
                var actor = battle.monster_data[codes[i]];
                var source = donor.monster_data[codes[i]];
                var moves = actor.attack_data;
                Require(actor.id == source.id && actor.level == level && moves[0].attack == expected[i] &&
                    source.attack_data[0].attack == initial[i] && actor.attack_data != source.attack_data, "Power, identity or shared data changed.");
                if (donor.id == "vf07_00")
                    Require(moves[1].attack == 25 && moves[1].attack_zokusei == 16 && moves[1].tech == 170 &&
                        moves[1].attack_func_index == 614 + codes[i] && moves[1].attack_prob == 30 && moves[2].attack == 270 &&
                        source.attack_data[1].attack == 320, "Special properties or inactive attack changed.");
            }
            Gsd2StoryEncounters.Release(chapter);
            Require(handle.Released && sys.battle_data == original && OldSrcBase.Rolls == rolls, "Encounter ownership or RNG.");
        }

        Gsd2Runtime.Current = new()
        {
            IsAdmitted = true,
            CampaignSeed = seed,
            CampaignRules = OpenWorldOptions.ForStory(OpenWorldFeatures.None, false, 1, 1,
                EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Original, false)
        };
        Require(Gsd2StoryEncounters.Ready(chapter) && sys.battle_data == original && OldSrcBase.Rolls == rolls,
            "Original enemies must remain untouched.");
        Gsd2StoryEncounters.Release(chapter);
    }
}
