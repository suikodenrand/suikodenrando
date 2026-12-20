using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Program
{
    private static IEnumerable<(string Name, Action Run)> HeroCombatChecks()
    {
        yield return ("S2 Gabocha and reverse Mukumuku exchange retain both story identities across old saves", HeroCampaignCheck);
        yield return ("S2 Rune Master equipment survives native snapshots and rejects conflicts", RuneMasterBindingCheck);
        yield return ("S2 natural lead keeps earned sharpening for late joins and self/fixed controls stay native", HeroControls);
        if (Environment.GetEnvironmentVariable("SRR_GSD2_RECRUIT_MASTERS") is { Length: > 0 } path)
            yield return ("S2 every legal protagonist donor and reverse role with retail weapon tables", () => HeroRetail(path));
    }

    private static void RuneMasterBindingCheck()
    {
        const string before = "previous-rune-build", after = "worn-rune";
        var run = Start("Shuffle", 1);
        var game = OldSrcBase.game_work;
        game.chara_data.c_varia_dat[1].mon_eqp[1] = 13;
        run.BeginSave();
        Check(run.BindSnapshot(before), "Could not create legacy binding.");
        var saved = Gsd2NativeData.Characters(game.chara_data);
        run.EndSave();
        var path = BindingFile(before);
        string json = File.ReadAllText(path);
        Check(!json.Contains("EquippedRune"), "Empty slot changed existing bindings.");
        foreach (string bad in new[] { "\"EquippedRune\":13", "\"EquippedRune\":14", "\"equippedRune\":1", "\"EquippedRune\":1,\"EquippedRune\":2" })
        {
            File.WriteAllText(path, json.Insert(1, bad + ","));
            Reject<InvalidDataException>(() => Gsd2Runtime.ReadSavedSeed(before));
        }
        File.WriteAllText(path, json.Insert(1, "\"EquippedRune\":16,"));
        game = OldSrcBase.game_work = Fixture(1);
        game.chara_data = saved;
        run = Gsd2Runtime.Current = new Gsd2Runtime();
        run.PrepareLoad(before); run.CompleteLoad(true);
        Check(run.EquippedRune == 16 && game.chara_data.c_varia_dat[1].mon_eqp[1] == 13, "Lost shop or story rune.");
        run.BeginSave();
        Check(run.BindSnapshot(after) && run.BindSnapshot(after), "Equipped binding was not repeatable.");
        run.EndSave();
        Check(JsonDocument.Parse(File.ReadAllText(BindingFile(after))).RootElement.GetProperty("EquippedRune").GetByte() == 16,
            "Saving dropped equipment.");
        File.WriteAllText(path, json);
        run.PrepareLoad(before); run.CompleteLoad(true);
        Check(run.EquippedRune == 0, "Legacy binding inherited a rune.");
        run.BeginSave();
        Reject<InvalidDataException>(() => run.BindSnapshot(after));
        run.EndSave();
    }

    private static void HeroCampaignCheck()
    {
        var run = RiouPending("4cfbebf860", include: true);
        var g = OldSrcBase.game_work;
        var before = g.chara_data;
        var arms = g.arms_data;
        Check(run.Profile.GetDonor(1) == 29 && run.Profile.GetDonor(48) == 1, "Retail seed changed.");
        before.ckd_info[1][1] = 51;
        before.ckd_info[29][1] = 37;
        before.ckd_info[48][1] = 6;
        arms[1].info[0] = 25;
        arms[29].info[0] = 39;
        var hero = before.c_varia_dat[1];
        hero.level = 1;
        hero.max_hp = 24;
        hero.now_hp = 21;
        hero.buki_lv = 5;
        hero.mon_eqp[0] = 47;
        var animal = before.c_varia_dat[48];
        animal.level = 1;
        animal.buki_lv = 0;
        animal.now_hp = 0;
        animal.max_hp = 13;
        run.CompleteNativeNewGame();
        Check(g.chara_data.c_varia_dat[1].max_hp == 16 && g.chara_data.c_varia_dat[1].now_hp == 13 &&
            g.chara_data.c_varia_dat[48].max_hp == 24 && g.chara_data.c_varia_dat[48].now_hp == 0, "HP contribution, damage or KO lost.");
        void AssertProjection()
        {
            foreach (var (role, donor) in new[] { (1, 29), (48, 1) })
            {
                var a = g.arms_data[role];
                var original = before.c_kotei_dat[role];
                var projected = g.chara_data.c_kotei_dat[role];
                Check(run.MapDisplayId(role) == donor && a.name_1 == arms[donor].name_1 &&
                    a.name_2 == arms[donor].name_2 && a.name_3 == arms[donor].name_3 &&
                    a.info.SequenceEqual(arms[donor].info) && g.chara_data.ckd_info[role].SequenceEqual(before.ckd_info[donor]),
                    "Weapon, range or attack class did not follow the actor.");
                Check(projected.seicyo_type.SequenceEqual(before.c_kotei_dat[donor].seicyo_type) &&
                    projected.mon_zoku_aisyo.SequenceEqual(before.c_kotei_dat[donor].mon_zoku_aisyo) &&
                    projected.mon_kosu_type.SequenceEqual(original.mon_kosu_type) && projected.monsyo_seigen.SequenceEqual(original.monsyo_seigen) &&
                    projected.soubi_henkou == original.soubi_henkou && projected.soubi_kanou == original.soubi_kanou, "Growth or role locks incorrect.");
            }
            Check(g.chara_data.c_varia_dat[1].mon_eqp[0] == 47 && g.c_teg_dat.name[1] == 10001, "Story rune or player name replaced.");
        }
        AssertProjection();
        Check(g.chara_data.c_varia_dat[48].buki_lv == 1 && animal.buki_lv == 0, "Newly armed actor has invalid level or changed source.");
        for (int pass = 0; pass < 2; pass++)
        {
            string identity = "hero-exchange-" + pass;
            run.BeginSave();
            Check(g.arms_data[1].name_1 == arms[1].name_1 && g.chara_data.ckd_info[48][1] == 6, "Saved projected tables.");
            var saved = Gsd2NativeData.Characters(g.chara_data);
            Check(run.BindSnapshot(identity), "Save binding refused.");
            run.EndSave();
            AssertProjection();
            // First load is a previous build's canonical animal slot. The
            // second is an upgraded role with sharpening and a weapon rune.
            var old = saved.c_varia_dat[48];
            old.buki_lv = pass == 0 ? (byte)0 : (byte)14;
            old.buki_mon = 7;
            var earned = saved.c_varia_dat[1];
            earned.exp = 735; earned.level = 38; earned.para[2] = 155;
            earned.buki_lv = 12; earned.max_hp = 413; earned.now_hp = 179;
            earned.mp[0] = 0x25; earned.item_eqp[2].use_cnt = 1;
            var expected = Gsd2NativeData.Characters(saved);
            if (pass == 0) expected.c_varia_dat[48].buki_lv = 1;
            g = OldSrcBase.game_work = Fixture(1);
            g.arms_data = Gsd2NativeData.Arms(arms);
            g.chara_data = saved;
            Gsd2Plugin.IncludeProtagonist = false;
            run = Gsd2Runtime.Current = new Gsd2Runtime();
            run.PrepareLoad(identity); run.CompleteLoad(true); run.Tick();
            AssertProjection();
            Check(Variables(g.chara_data) == Variables(expected) && old.buki_lv == (pass == 0 ? 0 : 14),
                "Loading replayed a starting roll, mutated the input or lost earned progress.");
        }
    }

    private static void HeroControls()
    {
        var run = RiouPending("23471", include: true);
        var g = OldSrcBase.game_work;
        Check(run.Profile.GetDonor(1) == 1, "Expected a self roll.");
        var keep = Gsd2FighterRecord.Capture(g.chara_data.c_varia_dat[1]);
        run.CompleteNativeNewGame();
        Check(JsonSerializer.Serialize(keep) == JsonSerializer.Serialize(Gsd2FighterRecord.Capture(g.chara_data.c_varia_dat[1])), "Self roll changed.");
        string seed = Enumerable.Range(1, 2000).Select(i => i.ToString(CultureInfo.InvariantCulture))
            .First(s => Gsd2AvatarProfile.Create(s, true).GetDonor(1) == 26);
        run = RiouPending(seed, include: true);
        g = OldSrcBase.game_work;
        g.chara_data.c_varia_dat[1].buki_lv = 11;
        run.CompleteNativeNewGame();
        int ordinary = ArmedRoles(run)[0];
        SetParty(g, 1, (byte)ordinary); run.Tick();
        Check((g.chara_data.ckd_info[1][1] & 15) == 6 && g.chara_data.c_varia_dat[1].buki_lv == 11 &&
            g.chara_data.c_varia_dat[ordinary].buki_lv == ExpectedRiou(run, ordinary, 11), "Natural weapon lost the late join reference.");
        run.BeginSave();
        Check((g.chara_data.ckd_info[1][1] & 15) != 6 && g.chara_data.c_varia_dat[1].buki_lv == 11, "Masked sharpening lost on save.");
        run.EndSave();
        run = RiouPending("6765", include: true);
        g = OldSrcBase.game_work;
        run.CompleteNativeNewGame();
        Check(g.arms_data[1].name_1 == 20018 && g.arms_data[18].name_1 == 20001, "Direct exchange collapsed into a repeated lookup.");
    }

    private static void HeroRetail(string path)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(path));
        var tables = data.RootElement.GetProperty("data");
        var original = tables.GetProperty("all_data_table");
        var baseRows = original.GetProperty("c_varia_dat");
        var arms = tables.GetProperty("arms_data");
        var metadata = original.GetProperty("_serialized_ckd_info");
        var leads = new HashSet<int>();
        var reverse = new HashSet<int>();
        int total = 0;
        for (int n = 1; n <= 2000 && (leads.Count < 75 || reverse.Count < 75); n++)
        {
            string seed = n.ToString(CultureInfo.InvariantCulture);
            var profile = Gsd2AvatarProfile.Create(seed, true);
            int lead = profile.GetDonor(1), other = profile.Assignments.Single(p => p.Value == 1).Key;
            if (!leads.Add(lead) & !reverse.Add(other)) continue;
            total++;
            var run = RiouPending(seed, include: true);
            var g = OldSrcBase.game_work;
            var start = g.chara_data;
            var weapons = g.arms_data;
            for (int id = 1; id <= 79; id++)
            {
                var raw = baseRows[id];
                var row = start.c_varia_dat[id];
                row.level = 1;
                row.max_hp = row.now_hp = raw.GetProperty("max_hp").GetUInt16();
                row.buki_lv = raw.GetProperty("buki_lv").GetByte();
                for (int k = 0; k < 7; k++) row.para[k] = raw.GetProperty("para")[k].GetByte();
                var weapon = arms[id];
                weapons[id].name_1 = weapon.GetProperty("name_1").GetInt32();
                for (int k = 0; k < 2; k++)
                {
                    weapons[id].info[k] = weapon.GetProperty("info")[k].GetByte();
                    start.ckd_info[id][k] = metadata[id].GetProperty("data")[k].GetByte();
                }
            }
            run.CompleteNativeNewGame();
            foreach (int role in new[] { 1, other })
            {
                int id = profile.GetDonor(role);
                var member = g.chara_data.c_varia_dat[role];
                Check(member.max_hp == start.c_varia_dat[id].max_hp && member.para.SequenceEqual(start.c_varia_dat[id].para) &&
                    g.chara_data.ckd_info[role].SequenceEqual(start.ckd_info[id]) && g.arms_data[role].info.SequenceEqual(weapons[id].info) &&
                    g.arms_data[role].name_1 == weapons[id].name_1 && member.buki_lv is >= 1 and <= 16,
                    "Invalid retail template on seed " + seed + " role " + role);
            }
        }
        Check(leads.Count == 75 && reverse.Count == 75, "Retail hero coverage incomplete.");
        Console.WriteLine($"S2 retail hero projection: {total} seeds, {leads.Count} leads, {reverse.Count} reverse roles.");
    }
}
