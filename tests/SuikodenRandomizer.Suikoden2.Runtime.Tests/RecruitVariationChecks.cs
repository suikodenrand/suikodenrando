using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Program
{
    private static void CheckRiouStats(bool include)
    {
        Gsd2Plugin.JoiningEquipment = "Donor";
        Gsd2Plugin.JoiningWeaponLevel = "MatchRole";
        Gsd2Plugin.Mode = "Shuffle";
        Gsd2Plugin.Seed = "210286ce6";
        Gsd2Plugin.IncludeProtagonist = include;
        Gsd2Plugin.StartPoint = "Opening";
        var rules = new StoryRandomizerRules(OpenWorldFeatures.None, false, 1, 1, false,
            EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, SevenSealsDifficulty.Original,
            extras: CampaignExtras.IndependentRecruitStats | CampaignExtras.ShuffleRecruitGrowth, shuffleHeroStats: true);
        var game = OldSrcBase.game_work = RecruitFixture();
        var native = Gsd2NativeData.Characters(game.chara_data);
        var run = Gsd2Runtime.Current = new Gsd2Runtime { CampaignRules = rules.Options, HeroRules = rules };
        run.BeginNewGame();
        run.ObserveNativeDataset();
        run.CompleteNativeNewGame();
        foreach (int role in include ? new[] { 1, 44 } : new[] { 1 })
        {
            int donor = run.Profile.GetDonor(role);
            var plan = HeroStatPlan.Create(rules, run.Profile.Seed, 2, role, donor, Gsd2CharacterCatalog.NormalCombatIds)!;
            var member = game.chara_data.c_varia_dat[role];
            var before = native.c_varia_dat[role];
            Check(member.level == before.level && member.exp == before.exp && member.buki_lv == before.buki_lv &&
                member.bogu_eqp.SequenceEqual(before.bogu_eqp) && member.mon_eqp.SequenceEqual(before.mon_eqp) &&
                member.max_hp == Math.Clamp(before.max_hp + Gsd2CombatTemplates.HpChange(role, plan.Starts[0]), 1, 999) &&
                game.chara_data.c_kotei_dat[role].seicyo_type.SequenceEqual(native.c_kotei_dat[plan.Growth].seicyo_type) &&
                Enumerable.Range(0, 7).All(i => member.para[i] == Math.Clamp(before.para[i] +
                    Gsd2CombatTemplates.StatChange(role, plan.Starts[i + 1], i), 1, 255)), "Incorrect Riou stats or equipment.");
        }
        game.chara_data.c_varia_dat[1].para[0] = 211;
        game.chara_data.c_varia_dat[1].now_hp = 0;
        string stats = Variables(game.chara_data), projected = Statics(game.chara_data), key = "riou-stats-" + include;
        run.BeginSave();
        Check(Statics(game.chara_data) == Statics(native), "A hero template was baked into the save.");
        run.BindSnapshot(key);
        var saved = Gsd2NativeData.Characters(game.chara_data);
        run.EndSave();
        var restored = OldSrcBase.game_work = RecruitFixture();
        restored.chara_data = saved;
        var loaded = Gsd2Runtime.Current = new Gsd2Runtime { CampaignRules = rules.Options, HeroRules = rules };
        loaded.PrepareLoad(key);
        loaded.CompleteLoad(true);
        loaded.Tick();
        Check(loaded.FaultReason == null && Variables(restored.chara_data) == stats && Statics(restored.chara_data) == projected,
            "Loading lost Riou growth or rerolled saved stats.");
    }

    private static void VariationPlannerChecks()
    {
        var ids = Gsd2CharacterCatalog.NormalCombatIds;
        var distinct = new HashSet<byte>();
        foreach (int i in Enumerable.Range(0, 256))
        {
            string seed = "s2-roll-" + i;
            var growth = RecruitVariation.Growth(seed, 2, ids);
            var stats = RecruitVariation.Independent(seed, 2, ids, id => 1 + id % 2);
            var replay = RecruitVariation.Independent(seed, 2, ids.Reverse().ToArray(), id => 1 + id % 2);
            Check(growth.Values.Order().SequenceEqual(ids), "Growth omitted a fighter.");
            for (int column = 0; column < 8; column++)
                Check(ids.Select(id => stats[id][column]).Order().SequenceEqual(ids) &&
                    ids.All(id => stats[id][column] % 2 == id % 2 && stats[id][column] == replay[id][column]),
                    "Independent columns lost fighters, crossed levels or depended on enumeration order.");
            var original = new Gsd2RecruitRoll(seed, 2, "items");
            byte[] before = [1, 2, 5];
            byte[] uses = [1, 2, 3];
            var legacy = Gsd2RecruitRoll.SupplyPlan(seed, 2, before, uses, false, 3);
            Check(legacy.All(id => id == 1 + original.Next(5)), "A previous supply roll changed.");
            byte[] expanded = Gsd2RecruitRoll.SupplyPlan(seed, 2, before, uses, true, 2);
            distinct.Add(expanded[2]);
            Check(expanded[0] == 0 && expanded[1] == 0 && expanded[2] is >= 1 and <= 20 &&
                expanded[2] == Gsd2RecruitRoll.Supply(seed, 2, 0, true), "Ignored a fixed accessory, count or rolling order.");
            Check(Gsd2RecruitRoll.SupplyPlan(seed, 2, [1, 12, 21], [0x90, 0x10, 1], true, 0).All(x => x == 0) &&
                Gsd2RecruitRoll.SupplyPlan(seed, 2, [0, 30, 0], [0, 1, 0], true, 1).SequenceEqual(new byte[] { 0, 0, expanded[2] }),
                "A full kit, equipment, stat booster, special item or locked pocket was modified.");
        }
        Check(distinct.Count == 20, "Not all native supply IDs are reachable.");
    }

    private static void RecruitVariationChecks(string policy, bool includeHero, CampaignExtras flags)
    {
        Gsd2Plugin.JoiningEquipment = policy;
        Gsd2Plugin.JoiningWeaponLevel = "MatchRole";
        Gsd2Plugin.Mode = "Shuffle";
        Gsd2Plugin.Seed = "more-recruit-variety";
        Gsd2Plugin.IncludeProtagonist = includeHero;
        Gsd2Plugin.StartPoint = "Opening";
        var game = RecruitFixture();
        game.ovit_data.dogu_data = new Il2CppReferenceArray<DOGU_DATA>(21);
        for (int id = 1; id <= 20; id++) game.ovit_data.dogu_data[id] = new DOGU_DATA { cnt = (byte)(id % 6 + 1) };
        int knockedOut = 17;
        game.chara_data.c_varia_dat[knockedOut].now_hp = 0;
        var native = Gsd2NativeData.Characters(game.chara_data);
        OldSrcBase.game_work = game;
        var features = OpenWorldFeatures.RecruitItems;
        if (flags.HasFlag(CampaignExtras.IndependentRecruitStats)) features |= OpenWorldFeatures.RecruitStats;
        var rules = new OpenWorldOptions(features,
            OpenWorldRecruitmentMode.Roster, 1, 1, true, EncounterDifficulty.Enemies, EncounterDifficulty.Bosses,
            EncounterVariety.None, sevenSealsV12: true, extras: flags | CampaignExtras.ExpandedRecruitItems);
        var run = Gsd2Runtime.Current = new Gsd2Runtime { CampaignRules = rules };
        run.BeginNewGame();
        run.ObserveNativeDataset();
        run.CompleteNativeNewGame();
        var ids = Gsd2CharacterCatalog.NormalCombatIds;
        var columns = RecruitVariation.Independent(run.CampaignSeed, 2, ids, _ => 10);
        var growth = RecruitVariation.Growth(run.CampaignSeed, 2, ids);
        foreach (var (role, id) in run.Profile.Assignments)
        {
            var member = game.chara_data.c_varia_dat[role];
            var fixedRow = game.chara_data.c_kotei_dat[role];
            if (role == 1 || id == 1 || role >= 80)
            {
                int template = role >= 80 ? role : id;
                Check(fixedRow.seicyo_type.SequenceEqual(native.c_kotei_dat[template].seicyo_type) &&
                    Enumerable.Range(0, 7).All(stat => member.para[stat] == (role == template
                        ? native.c_varia_dat[role].para[stat]
                        : Math.Clamp(native.c_varia_dat[role].para[stat] + Gsd2CombatTemplates.StatChange(role, template, stat), 1, 255))),
                    "A hero exchange or story guest received extra stat rolls.");
                continue;
            }
            var source = rules.IndependentRecruitStats ? columns[id] : Enumerable.Repeat(id, 8).ToArray();
            Check(member.level == 10 && member.exp == native.c_varia_dat[id].exp &&
                member.max_hp == native.c_varia_dat[source[0]].max_hp &&
                (id == knockedOut ? member.now_hp == 0 : member.max_hp - member.now_hp == 100) &&
                Enumerable.Range(0, 7).All(i => member.para[i] == native.c_varia_dat[source[i + 1]].para[i]) &&
                member.mp.SequenceEqual(native.c_varia_dat[source[2]].mp), "S2 attributes or MP used the wrong source.");
            Check(fixedRow.seicyo_type.SequenceEqual(native.c_kotei_dat[rules.ShuffleRecruitGrowth ? growth[id] : id].seicyo_type) &&
                fixedRow.monsyo_seigen.SequenceEqual(native.c_kotei_dat[id].monsyo_seigen),
                "Growth was coupled to stats or replaced native rune eligibility.");
        }
        var joined = run.Profile.Assignments.First(p => p.Key is > 1 and < 80 && p.Value is > 1 and < 80 && p.Value != 26);
        SetParty(game, 1, (byte)joined.Key);
        run.Tick();
        var fighter = game.chara_data.c_varia_dat[joined.Key];
        byte supply = Gsd2RecruitRoll.Supply(run.CampaignSeed, joined.Value, 0, true);
        Check(fighter.item_eqp[0].item_no == supply && fighter.item_eqp[0].use_cnt == game.ovit_data.dogu_data[supply].cnt &&
            fighter.item_eqp[1].use_cnt == 0x90 && fighter.item_eqp[2].use_cnt == 0x61, "Recruit supplies changed protected gear or charges.");
        fighter.level = 45;
        fighter.para[1] = 103;
        fighter.item_eqp[0].use_cnt = 1;
        fighter.now_hp = 0;
        string stats = Variables(game.chara_data);
        string projected = Statics(game.chara_data);
        string identity = "s2-variety-" + policy + "-" + includeHero + "-" + (int)flags;
        run.BeginSave();
        Check(Statics(game.chara_data) == Statics(native), "A projected growth row entered the native save.");
        run.BindSnapshot(identity);
        var saved = Gsd2NativeData.Characters(game.chara_data);
        run.EndSave();
        var restored = RecruitFixture();
        restored.chara_data = saved;
        restored.ovit_data = game.ovit_data;
        SetParty(restored, 1, (byte)joined.Key);
        OldSrcBase.game_work = restored;
        var reloaded = Gsd2Runtime.Current = new Gsd2Runtime { CampaignRules = rules };
        reloaded.PrepareLoad(identity);
        reloaded.CompleteLoad(true);
        reloaded.Tick();
        Check(reloaded.FaultReason is null && Variables(restored.chara_data) == stats && Statics(restored.chara_data) == projected,
            "Loading rerolled growth, earned attributes, KO or consumed supplies.");
    }

    private static void RetailVariationChecks(string path)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(path));
        var tables = data.RootElement.GetProperty("data");
        var original = tables.GetProperty("all_data_table");
        var rows = original.GetProperty("c_varia_dat");
        var fixedRows = original.GetProperty("c_kotei_dat");
        var catalog = tables.GetProperty("ovit_data").GetProperty("dogu_data");
        var ids = Gsd2CharacterCatalog.NormalCombatIds;
        Check(ids.All(id => fixedRows[id].GetProperty("seicyo_type").GetArrayLength() == 4 &&
            rows[id].GetProperty("level").GetByte() == 1), "Unsupported native growth or starting-level records.");
        for (int i = 0; i < 256; i++)
        {
            string seed = "retail-" + i;
            var sources = RecruitVariation.Independent(seed, 2, ids);
            foreach (int id in ids)
            {
                int hp = rows[sources[id][0]].GetProperty("max_hp").GetInt32();
                Check(id is 68 or 69 ? hp is 200 or 240 : Gsd2CharacterCatalog.GetSlotCost(id) == 2
                    ? hp is 50 or 70 : hp is >= 6 and <= 30, "An exceptional HP record escaped its native group.");
                var pocket = rows[id].GetProperty("item_eqp");
                byte[] items = pocket.EnumerateArray().Select(item => item.GetProperty("item_no").GetByte()).ToArray();
                byte[] uses = pocket.EnumerateArray().Select(item => item.GetProperty("use_cnt").GetByte()).ToArray();
                int locks = fixedRows[id].GetProperty("soubi_henkou").GetByte() >> 6;
                var plan = Gsd2RecruitRoll.SupplyPlan(seed, id, items, uses, true, locks);
                for (int slot = 0; slot < 3; slot++)
                    if (plan[slot] != 0)
                        Check(slot >= locks && uses[slot] < 16 && items[slot] <= 20 &&
                            catalog[plan[slot]].GetProperty("cnt").GetByte() is > 0 and < 16,
                            "A native pocket was protected or the native charge count was invalid.");
            }
        }
    }
}
