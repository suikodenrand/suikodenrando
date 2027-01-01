using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

internal static class Gsd2EncounterChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static MONSTER_PARTY_DATA Formation(int code, int count, uint flags = 0)
    {
        var positions = new sbyte[6];
        for (int i = 0; i < count; i++) positions[(i + 1) % 6] = (sbyte)code;
        return new() { monster_kazu = count, party_flg = flags, item_no = 27, monster_code = new(positions) };
    }

    internal static void Run()
    {
        const string seed = "Dunan";
        int compatible = 0, original = 0;
        foreach (var entry in Gsd2EncounterPlan.RegularBanks)
        {
            var shapes = entry.Shapes.Split(' ');
            for (int i = 0; i < shapes.Length; i++)
            {
                string shape = shapes[i];
                if (shape == "-") continue;
                var donor = Gsd2EncounterPlan.Regular(seed, entry.Bank, entry.FirstMonster, i, shape);
                var canSwap = Gsd2EncounterPlan.RegularBanks.Any(other => other.FirstMonster != entry.FirstMonster &&
                    other.Shapes.Split(' ').Contains(shape));
                Require(canSwap == donor.HasValue, "Missed a cross-region donor or replaced a unique formation.");
                if (donor is not { } selected) { original++; continue; }
                var target = Gsd2EncounterPlan.RegularBanks.Single(other => other.Bank == selected.Bank);
                Require(target.Shapes.Split(' ')[selected.Row] == shape && target.FirstMonster != entry.FirstMonster &&
                    donor == Gsd2EncounterPlan.Regular(seed, entry.Bank, entry.FirstMonster, i, shape), "Shape or seed mismatch.");
                compatible++;
            }
        }
        Require(compatible + original == 770 && compatible > 750, "Incomplete original encounter catalog.");
        foreach (int i in Enumerable.Range(0, 128))
        {
            var banks = Gsd2EncounterPlan.BossBanks;
            var replacements = banks.Select(id => Gsd2EncounterPlan.Boss("bosses/" + i, id)).ToArray();
            Require(replacements.All(x => x.Row == 0) && replacements.Select(x => x.Bank).Distinct().Count() == banks.Length &&
                Enumerable.Range(0, banks.Length).All(j => replacements[j].Bank != banks[j]), "Boss permutation repeated an identity.");
        }
        Require(!Gsd2EncounterPlan.IsShuffleBoss("boss_lus1") && !Gsd2EncounterPlan.IsStatBoss("boss_lus1") &&
            !Gsd2EncounterPlan.IsRegularBank("eb_va05") && !Gsd2EncounterPlan.IsShuffleBoss("boss_las") &&
            Gsd2EncounterPlan.IsStatBoss("boss_las"), "Special story battle classification changed.");

        var run = Gsd2Runtime.Current = new() { IsAdmitted = true, CampaignSeed = seed };
        var sys = OldSrcBase.game_work.sys_work = new();
        var chapter = new BattleChapter();
        var a = new MONSTER_DATA { id = "va11_00_00", hp = 300, level = 12, mochi_kin = 75, para = new(new ushort[] { 0, 110 }) };
        var b = new MONSTER_DATA { id = "foreign", hp = 90, level = 3, mochi_kin = 19, para = new(new ushort[] { 7, 11 }) };
        var row = Formation(1, 3);
        var bank = new BATTLE_DATA { id = "va11_00", monster_data = new[] { null!, a }, monster_party = new[] { row, row } };
        sys.battle_data = bank;
        OldSrcBase.NextRow = 1;
        int rolls = OldSrcBase.Rolls;
        Require(Gsd2StoryEncounters.Ready(chapter) && OldSrcBase.Rolls == rolls && Gsd2StoryEncounters.SupplyRow() is null,
            "Vanilla S2 encounter consumed a random roll.");
        run.CampaignRules = new(OpenWorldFeatures.Enemies | OpenWorldFeatures.EnemyStats);
        Require(!Gsd2StoryEncounters.Ready(chapter) && !Gsd2StoryEncounters.Ready(chapter) && OldSrcBase.Rolls == rolls + 1 &&
            sys.battle_data == bank && sys.yobi[0] == 0, "Donor loads changed the world or rolled more than once.");
        var picked = Gsd2EncounterPlan.Regular(seed, bank.id, a.id, 1, "3")!.Value;
        var incoming = Formation(2, 3);
        incoming.item_no = 9;
        var loaded = new BATTLE_DATA
        {
            id = picked.Bank,
            monster_data = new[] { null!, a, b },
            monster_party = Enumerable.Repeat(incoming, picked.Row + 1).ToArray()
        };
        var handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
        Require(Addressables.LastKey == "gsd2-classic-battle-battle-" + picked.Bank, "Incorrect native battle address.");
        handle.IsDone = true;
        handle.Status = AsyncOperationStatus.Succeeded;
        handle.Result = loaded;
        Require(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.Ready(chapter) && OldSrcBase.Rolls == rolls + 1, "Prepared battle rerolled.");
        var edited = sys.battle_data!;
        var actor = edited.monster_data[2];
        Require(edited != bank && edited.monster_party.Count == 2 && edited.monster_data[0] is null &&
            edited.monster_party[1].item_no == 27 && edited.monster_party[1].monster_code[1] == 2 &&
            edited.battle_field_data == bank.battle_field_data && actor.id == b.id && actor.level == a.level &&
            actor.mochi_kin == a.mochi_kin && actor.item_data == a.item_data &&
            actor.hp == ToranEncounterPlan.Stat(a.hp, Gsd2EncounterPlan.Stats(seed, a.id)[0]) && actor.para[0] == 0 &&
            a.hp == 300 && b.hp == 90 && incoming.item_no == 9, "S2 donor changed source assets, lineup, rewards or balance.");
        Require(Gsd2StoryEncounters.SupplyRow() == sys && sys.yobi[0] == 2, "Native random row lost its one-based index.");
        Require(Gsd2StoryEncounters.RewardKey(2, actor) == b.id, "Legacy rarity roll changed on a saved seed.");
        sys.yobi[0] = 0;
        Gsd2StoryEncounters.Release(new BattleChapter());
        Require(!handle.Released && !actor.Destroyed, "An unrelated chapter tore down the encounter.");
        Gsd2StoryEncounters.Release(chapter);
        Require(sys.battle_data == bank && actor.Destroyed && handle.Released, "S2 scene left an encounter override alive.");

        run.CampaignRules = new StoryRandomizerRules(OpenWorldFeatures.Enemies | OpenWorldFeatures.DropRarity, false, 1, 1, false,
            EncounterDifficulty.StoryEnemies, EncounterDifficulty.StoryBosses, SevenSealsDifficulty.Original).Options;
        sys.yobi[0] = 2;
        Require(!Gsd2StoryEncounters.Ready(chapter), "New campaign skipped a regular donor.");
        handle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.LastHandle!;
        handle.IsDone = true;
        handle.Result = loaded;
        handle.Status = AsyncOperationStatus.Succeeded;
        Require(Gsd2StoryEncounters.Ready(chapter), "New campaign did not finish preparing a regular donor.");
        var replacement = sys.battle_data!.monster_data[2];
        Require(replacement.id == b.id && Gsd2StoryEncounters.RewardKey(2, replacement) == a.id &&
            Gsd2StoryEncounters.RewardKey(1, replacement) == b.id &&
            Gsd2StoryEncounters.RewardKey(2, new() { id = "unrelated" }) == "unrelated",
            "New campaign rarity should stay with the original reward slot.");
        Gsd2StoryEncounters.Release(chapter);
        Require(Gsd2StoryEncounters.RewardKey(2, b) == b.id && sys.battle_data == bank, "Local reward key survived battle exit.");

        run.CampaignRules = new(OpenWorldFeatures.Bosses);
        bank = sys.battle_data = Program.BossFixture("boss_rat");
        a = bank.monster_data[1];
        sys.yobi[0] = 1;
        rolls = OldSrcBase.Rolls;
        Require(!Gsd2StoryEncounters.Ready(chapter), "Boss address was skipped.");
        loaded = Program.BossFixture(Gsd2EncounterPlan.Boss(seed, bank.id).Bank);
        var bossHandle = (AsyncOperationHandle<BATTLE_DATA>)Addressables.Handles["gsd2-classic-battle-battle-" + loaded.id];
        var resource = Program.BossResource(loaded.id);
        var art = (AsyncOperationHandle<OPD_RES2>)Addressables.Handles["gsd2-classic-boss_res-" + resource];
        art.Result = new() { name = resource };
        foreach (string slot in Program.BossSlots(loaded.id)) art.Result.opd_tbl.Add(new() { name = slot });
        art.IsDone = true;
        art.Status = AsyncOperationStatus.Succeeded;
        Require(!Gsd2StoryEncounters.Ready(chapter), "S2 started before its boss definition arrived.");
        bossHandle.Result = loaded;
        bossHandle.IsDone = true;
        bossHandle.Status = AsyncOperationStatus.Succeeded;
        Require(Gsd2StoryEncounters.Ready(chapter) && Gsd2StoryEncounters.SupplyRow() is null &&
            OldSrcBase.Rolls == rolls && sys.yobi[0] == 1 && sys.battle_data!.battle_field_data.id == loaded.battle_field_data.id &&
            sys.battle_data.battle_field_data.hd_field_id == bank.battle_field_data.hd_field_id &&
            sys.battle_data.monster_data[1].hp == a.hp, "Boss lost its field, source difficulty or explicit story row.");
        Gsd2StoryEncounters.Release(chapter);
        Require(art.Released && bossHandle.Released, "S2 released only one of its boss assets.");

        run.CampaignRules = new(OpenWorldFeatures.Bosses | OpenWorldFeatures.BossStats);
        Require(!Gsd2StoryEncounters.Ready(chapter), "Unavailable boss did not start a load.");
        var timed = (AsyncOperationHandle<BATTLE_DATA>)Addressables.Handles["gsd2-classic-battle-battle-" + loaded.id];
        UnityEngine.Time.realtimeSinceStartupAsDouble += 11;
        Require(Gsd2StoryEncounters.Ready(chapter) && sys.battle_data!.id == bank.id &&
            sys.battle_data.battle_field_data == bank.battle_field_data &&
            sys.battle_data.monster_data[1].hp == ToranEncounterPlan.Stat(a.hp, Gsd2EncounterPlan.Stats(seed, a.id)[0]),
            "Timeout lost the original boss or the independent stat setting.");
        Gsd2StoryEncounters.Release(chapter);
        Require(timed.Released && sys.battle_data == bank, "Timeout leaked the donor handle.");
        bank.id = "boss_lus1";
        Require(Gsd2StoryEncounters.Ready(chapter) && sys.battle_data == bank && Gsd2StoryEncounters.SupplyRow() is null,
            "Forced story battle changed.");
        Gsd2Runtime.Current = null;
        Console.WriteLine($"Passed S2 encounter replays, 128 boss permutations and all 770 formation slots ({compatible} cross-region replacements).");
    }
}
