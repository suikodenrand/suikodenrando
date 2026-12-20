extern alias GSD1;

using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;

internal static partial class Program
{
    private static void RunCastleStartChecks()
    {
        Case("Castle start runs once, levels the actual donors, preserves gear and leaves the founding events open", () =>
        {
            GSD1.Default_c.Build = StartingTemplates;
            try
            {
                foreach (string seed in new[] { "Toran", "agilen-080", "130", "Fallen", "HQ-05", "HQ-06" })
                {
                    var w = FreshViktorWorld(false);
                    AvatarPlugin.ConfiguredSeed = seed;
                    AvatarPlugin.ConfiguredJoiningWeaponLevel = "TirVariance";
                    AvatarPlugin.ConfiguredJoiningEquipment = "MatchRole";
                    var table = Enumerable.Repeat<GSD1.ITEM_DATA?>(null, 68).ToList();
                    table[2] = new GSD1.BOUGU_DATA { type = 128, soubi_type = 3 };
                    table[3] = new GSD1.BOUGU_DATA { type = 128, soubi_type = 2 };
                    table[12] = new GSD1.BOUGU_DATA { type = 160, soubi_type = 12 };
                    table[13] = new GSD1.BOUGU_DATA { type = 160, soubi_type = 56 };
                    table[25] = new GSD1.ITEM_DATA();
                    table[28] = new GSD1.BOUGU_DATA { type = 224, soubi_type = 128 };
                    table[67] = new GSD1.BOUGU_DATA { type = 192, soubi_type = 64 };
                    GSD1.G_item_c_data.item_data_table = table;
                    GSD1.G_monsyo_c_data.monsyo_data_table[1].mahou_kazu = 4;
                    w.Game.playerName = "QA";
                    w.Game.difficulty = 2;
                    w.Runtime.BeginNewGame();
                    var start = w.Runtime.CastleStart = new ToranStoryStart();
                    int replacement = w.Runtime.Profile.GetDonor(2);
                    w.Originals[replacement].soubi_type = 0x45;
                    w.Base(replacement).level = 58;
                    w.Base(replacement).buki_data.buki_id = 77;
                    w.Originals[w.Runtime.Profile.GetDonor(1)].soubi_type = 0;
                    start.BeforeInit(w.Runtime, 1);
                    Check(!start.Applied && w.Game.party_data.player_kazu == 1, "Applied outside the first step.");
                    start.BeforeInit(w.Runtime, 0);
                    start.BeforeInit(w.Runtime, 0);
                    var p = w.Game.party_data;
                    Check((p.area_no, p.vil_no, p.map_no, p.x, p.y) == (1, 6, 4, 60, 9) &&
                        p.mochi_kin == 5000 && p.player_kazu == 6 && p.chara_code.SequenceEqual(new short[] { 8, 2, 1, 35, 3, 32 }),
                        "The native post-naming destination, funds or expedition changed.");
                    Check(w.Game.playerCName == "Toran" && w.Game.shiro_data.level == 1 &&
                        w.Game.playerName == "QA" && w.Game.difficulty == 2 &&
                        (w.Game.tmpEventFlagS[12] & 0xc0) == 0xc0 && (w.Game.tmpEventFlagS[35] & 6) == 0 &&
                        new[] { 38, 27, 3, 32, 35 }.All(id => w.Game.member_flag[id] == 9) &&
                        new[] { 26, 98, 99 }.All(id => w.Game.member_flag[id] == 0),
                        "Naming, scripted joins or membership is in the wrong phase.");
                    w.Game.player_data = p.chara_code.Select(id => (GSD1.PLAYER_DATA?)w.Originals[id]).ToList();
                    w.Ready();
                    start.Spawn(w.Runtime, 60, 9);
                    Check(start.Arrived && start.Prepared && w.Base(8).monsyo_data!.monsyo_id == 1 &&
                        GSD1.G_monsyo_c_data.monsyo_data_table[1].mahou_kazu == 1 && w.Base(8).magic_point[1] > 0 &&
                        (w.Game.tmpEventFlagS[29] & 32) != 0 &&
                        p.chara_code.All(id => w.Base(id).level == 18 && w.Base(id).buki_data.level == 5 &&
                            w.Base(id).max_hp == w.Base(id).hp && w.Base(id).hp > 0 &&
                            w.Base(id).item.Take(w.Base(id).item_kazu).Any(i => i.item_id == 25 && i.data == 6)) &&
                        w.Base(38).level == 8 && w.Base(38).buki_data.level == 3, "The expedition was not ready for HQ.");
                    Check(w.Base(2).max_hp == 20 + replacement + 17 * (2 + w.Originals[replacement].seicho_type[0]) &&
                        w.Base(2).buki_data.buki_id == 77 && w.Base(2).item[0].item_id == 2 &&
                        w.Base(2).item[1].item_id == 12 && w.Base(2).item[2].item_id == 67 &&
                        w.Base(1).item_kazu == 1, "The kit ignored native growth, weapon identity or equipment restrictions.");
                    // Model PDEL and the two native PADDs. An earned upgrade, a
                    // consumed item and a newly gained level must all survive.
                    SetVarianceParty(w, 8);
                    w.Ready();
                    SetVarianceParty(w, 8, 2, 35, 1);
                    w.Ready();
                    w.Base(2).buki_data.level = 7;
                    w.Base(2).level = 19;
                    w.Base(2).item[3].data = 2;
                    GSD1.G_monsyo_c_data.monsyo_data_table[1].mahou_kazu = 2;
                    var save = VarianceSave(w, 'c');
                    WriteEquipmentCampaign(w, save);
                    w.Runtime.PrepareLoad(save);
                    w.Ready();
                    SetVarianceParty(w, 8, 2, 35, 1, 3, 32);
                    w.Ready();
                    Check(w.Runtime.CastleStart is null && w.Base(2).buki_data.level == 7 && w.Base(2).level == 19 &&
                        GSD1.G_monsyo_c_data.monsyo_data_table[1].mahou_kazu == 2 &&
                        w.Base(2).item[3].data == 2 && w.Base(32).buki_data.level == 5 && w.Base(3).level == 18,
                        "A reload, exchange or first join reset a founder.");
                }
            }
            finally { GSD1.Default_c.Build = null; }
        });
    }
}
