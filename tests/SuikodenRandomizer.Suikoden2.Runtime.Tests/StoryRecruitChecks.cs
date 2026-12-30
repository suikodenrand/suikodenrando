using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed partial class Gsd2Runtime
    {
        internal OpenWorldOptions CampaignRules { get; set; } = StoryRandomizerRules.Original.Options;
        internal StoryRandomizerRules HeroRules { get; set; } = StoryRandomizerRules.Original;
        partial void ReadHeroRules(ref StoryRandomizerRules rules) => rules = HeroRules;
        internal string CampaignSeed => Profile.Seed;
    }
}

internal static partial class Program
{
    private static GAME_WORK RecruitFixture()
    {
        var game = NativeEquipmentFixture();
        game.ovit_data.embl_data = new Il2CppReferenceArray<EMBL_DATA>(11);
        for (int id = 1; id <= 10; id++) game.ovit_data.embl_data[id] = new EMBL_DATA();
        game.ovit_data.dogu_data = new Il2CppReferenceArray<DOGU_DATA>(6);
        for (int id = 1; id <= 5; id++) game.ovit_data.dogu_data[id] = new DOGU_DATA { cnt = (byte)(id + 1) };
        foreach (int id in Gsd2CharacterCatalog.NormalCombatIds)
        {
            var definition = game.chara_data.c_kotei_dat[id];
            definition.soubi_kanou = 37;
            definition.soubi_henkou = 0x20;
            var row = game.chara_data.c_varia_dat[id];
            row.level = 10;
            row.mon_eqp[0] = 47; row.mon_eqp[1] = 0; row.mon_eqp[2] = 0;
            for (int slot = 0; slot < 3; slot++) definition.mon_kosu_type[slot] = 1;
            row.bogu_eqp[0] = 9; row.bogu_eqp[1] = 19; row.bogu_eqp[2] = 38;
            row.item_eqp[0].item_no = 1; row.item_eqp[0].use_cnt = 6;
            row.item_eqp[1].item_no = 45; row.item_eqp[1].use_cnt = 0x90;
            row.item_eqp[2].item_no = 99; row.item_eqp[2].use_cnt = 0x61;
        }
        return game;
    }

    private static IEnumerable<(string Name, Action Run)> StoryRecruitChecks()
    {
        yield return ("Loading a bound Shuffle save 30 times preserves all 85 reference rows and their equipment", ReferenceLoadChecks);
        foreach (bool include in new[] { false, true })
            yield return ($"S2 seeded protagonist stats with Riou in cast={include} survive save and reload", () => CheckRiouStats(include));
        yield return ("S2 independent stat, growth and expanded pocket planners across 256 seeds", VariationPlannerChecks);
        foreach (string policy in new[] { "Donor", "MatchRole" })
            foreach (bool includeHero in new[] { false, true })
                foreach (var flags in new[] { CampaignExtras.ShuffleRecruitGrowth, CampaignExtras.IndependentRecruitStats,
                    CampaignExtras.ShuffleRecruitGrowth | CampaignExtras.IndependentRecruitStats })
                    yield return ($"S2 {policy}, include Riou={includeHero}, {flags} replay", () =>
                        RecruitVariationChecks(policy, includeHero, flags));
        foreach (string mode in new[] { "Shuffle", "FixedChosen", "FixedRandom" })
            foreach (string equipmentPolicy in new[] { "MatchRole", "Donor" })
                yield return ("S2 " + mode + "/" + equipmentPolicy + " seeded recruit kits preserve story and earned state", () =>
                {
                    Gsd2Plugin.JoiningEquipment = equipmentPolicy; Gsd2Plugin.JoiningWeaponLevel = "RiouVariance";
                    Gsd2Plugin.Mode = mode; Gsd2Plugin.Seed = "starting-kits"; Gsd2Plugin.Companions = "2,3,4,5,6";
                    Gsd2Plugin.IncludeProtagonist = false; Gsd2Plugin.StartPoint = "Opening";
                    var game = RecruitFixture();
                    var native = Gsd2NativeData.Characters(game.chara_data);
                    OldSrcBase.game_work = game;
                    var rules = new StoryRandomizerRules(OpenWorldFeatures.RecruitItems | OpenWorldFeatures.RecruitRunes |
                        OpenWorldFeatures.RecruitWeaponLevels | OpenWorldFeatures.RecruitStats | OpenWorldFeatures.RecruitEquipment,
                        false, 1, 1, false).Options;
                    var runtime = new Gsd2Runtime { CampaignRules = rules };
                    Gsd2Runtime.Current = runtime;
                    G2_SYS.RuneCheck = (entry, donor, rune, place) =>
                        place == 8 && rune == 4 && entry == game.ovit_data.embl_data[4] ? 0 : -1;
                    runtime.BeginNewGame(); runtime.ObserveNativeDataset(); runtime.CompleteNativeNewGame();
                    int role = mode == "Shuffle"
                        ? runtime.Profile.Assignments.First(pair => pair.Key != 26 && pair.Value != 26).Key : 7;
                    SetParty(game, 1, (byte)role); runtime.Tick();
                    int donor = runtime.MapDisplayId(role);
                    var fighter = game.chara_data.c_varia_dat[role];
                    var original = native.c_varia_dat[donor];
                    Check(runtime.FaultReason is null && fighter.level == original.level && fighter.exp == original.exp
                        && fighter.buki_mon == original.buki_mon && fighter.todome == original.todome, "Changed native story progression");
                    Check(fighter.mon_eqp.SequenceEqual(new byte[] { 47, 4, 0 }), "Changed personal or locked rune, or ignored rune shop legality");
                    Check(fighter.buki_lv == 1 + new Gsd2RecruitRoll(runtime.CampaignSeed, donor, "weapon").Next(16),
                        "Joining weapon policy overwrote seeded sharpening");
                    int supply = fighter.item_eqp[0].item_no;
                    Check(supply == 1 + new Gsd2RecruitRoll(runtime.CampaignSeed, donor, "items").Next(5)
                        && fighter.item_eqp[0].use_cnt == game.ovit_data.dogu_data[supply].cnt
                        && fighter.item_eqp[1].item_no == 45 && fighter.item_eqp[1].use_cnt == 0x90
                        && fighter.item_eqp[2].item_no == 99 && fighter.item_eqp[2].use_cnt == 0x61,
                        "Supply stack, fixed accessory or special item lost native encoding");
                    Check(fighter.max_hp - fighter.now_hp == 100 && Gsd2CharacterCatalog.NormalCombatIds.Any(id =>
                        native.c_varia_dat[id].para.SequenceEqual(fighter.para) && native.c_varia_dat[id].mp.SequenceEqual(fighter.mp)
                        && native.c_varia_dat[id].max_hp == fighter.max_hp), "Starting stat/MP profile or HP deficit changed");
                    var armorRoll = new Gsd2RecruitRoll(runtime.CampaignSeed, donor, "equipment");
                    armorRoll.Next(1);
                    Check(fighter.bogu_eqp[0] == 9 && fighter.bogu_eqp[1] == new[] { 19, 22 }[armorRoll.Next(2)] && fighter.bogu_eqp[2] == 38,
                        "Starting armor is incompatible with donor");
                    Check(game.chara_data.c_varia_dat[1].mon_eqp.SequenceEqual(native.c_varia_dat[1].mon_eqp)
                        && game.chara_data.c_varia_dat[80].buki_lv == native.c_varia_dat[80].buki_lv, "Modified Riou or story guest");

                    fighter.buki_lv = 16; fighter.bogu_eqp[1] = 19; fighter.item_eqp[0].use_cnt = 1; fighter.mon_eqp[1] = 2;
                    SetParty(game, 1); runtime.Tick(); SetParty(game, 1, (byte)role); runtime.Tick();
                    string snapshot = "story-kit-" + mode + "-" + equipmentPolicy;
                    runtime.BeginSave(); runtime.BindSnapshot(snapshot); var saved = Gsd2NativeData.Characters(game.chara_data); runtime.EndSave();
                    var loadedGame = RecruitFixture(); loadedGame.chara_data = saved;
                    SetParty(loadedGame, 1, (byte)role); OldSrcBase.game_work = loadedGame;
                    var loaded = new Gsd2Runtime { CampaignRules = rules }; loaded.PrepareLoad(snapshot); loaded.CompleteLoad(true); loaded.Tick();
                    fighter = loadedGame.chara_data.c_varia_dat[role];
                    Check(loaded.FaultReason is null && fighter.buki_lv == 16 && fighter.bogu_eqp[1] == 19
                        && fighter.item_eqp[0].use_cnt == 1 && fighter.mon_eqp[1] == 2, "Exchange or reload overwrote earned state");
                }
                );
        if (Environment.GetEnvironmentVariable("SRR_GSD2_RECRUIT_MASTERS") is { Length: > 0 } path)
        {
            yield return ("S2 retail starting armor and slot restrictions for all 78 fighters", () => CheckRetailArmor(path));
            yield return ("S2 retail stats, growth and expanded item sources across 256 seeds", () => RetailVariationChecks(path));
        }
    }

    private static void CheckRetailArmor(string path)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(path));
        var tables = data.RootElement.GetProperty("data");
        var characters = tables.GetProperty("all_data_table");
        var game = RecruitFixture();
        var armor = tables.GetProperty("ovit_data").GetProperty("bogu_data");
        game.ovit_data.bogu_data = new Il2CppReferenceArray<BOGU_DATA>(armor.GetArrayLength());
        foreach (int id in Enumerable.Range(0, armor.GetArrayLength()))
        {
            var item = armor[id]; var flags = item.GetProperty("info");
            var record = ArmorData(flags[0].GetInt32(), flags[1].GetInt32(), item.GetProperty("def_val").GetInt32(), item.GetProperty("botch").GetInt32());
            Copy(item.GetProperty("atrb"), record.atrb); Copy(item.GetProperty("set_status"), record.set_status); Copy(item.GetProperty("blk_status"), record.blk_status);
            for (int index = 0; index < record.bonus.Count; index++) record.bonus[index] = (sbyte)item.GetProperty("bonus")[index].GetInt32();
            game.ovit_data.bogu_data[id] = record;
        }
        var catalog = Gsd2EquipmentBalance.ReadCatalog(game);
        int changed = 0;
        foreach (int id in Gsd2CharacterCatalog.NormalCombatIds)
        {
            var definition = characters.GetProperty("c_kotei_dat")[id];
            var native = game.chara_data.c_kotei_dat[id];
            native.soubi_kanou = definition.GetProperty("soubi_kanou").GetByte();
            native.soubi_henkou = definition.GetProperty("soubi_henkou").GetByte();
            game.chara_data.ckd_info[id][1] = characters.GetProperty("_serialized_ckd_info")[id].GetProperty("data")[1].GetByte();
            var gear = characters.GetProperty("c_varia_dat")[id];
            var original = new Gsd2EquipmentSnapshot
            {
                Armor = gear.GetProperty("bogu_eqp").EnumerateArray().Select(value => value.GetByte()).ToArray(),
                Items = gear.GetProperty("item_eqp").EnumerateArray().Select(item => item.GetProperty("item_no").GetByte()).ToArray(),
                ItemUses = gear.GetProperty("item_eqp").EnumerateArray().Select(item => item.GetProperty("use_cnt").GetByte()).ToArray()
            };
            var plan = Gsd2EquipmentBalance.Plan(game, game.chara_data, id, id, original,
                new Gsd2RecruitRoll("native-armor", id, "equipment").Next, catalog, donorStart: true);
            Check(plan.TransferToBag.Length == 0 && plan.ItemUses.SequenceEqual(original.ItemUses), "Altered native equipment flags or bag");
            for (int slot = 0; slot < 3; slot++)
                if ((native.soubi_henkou & (1 << slot)) != 0) Check(plan.Armor[slot] == original.Armor[slot], "Altered fixed armor");
            if (!original.Same(plan)) changed++;
        }
        Check(changed >= 30, "Too few native equipment loadouts varied");

        static void Copy(JsonElement values, Il2CppStructArray<byte> target)
        {
            for (int index = 0; index < target.Count; index++) target[index] = values[index].GetByte();
        }
    }
}
