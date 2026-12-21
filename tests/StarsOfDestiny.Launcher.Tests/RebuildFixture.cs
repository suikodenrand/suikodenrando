using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;

// Native-shaped test checkpoints, independent of installed profiles or player saves.
internal static class RebuildFixture
{
    internal static string Slot(CampaignProfile profile, int slot)
    {
        string folder = Path.Combine(profile.Saves, "123", "gsd" + profile.Game);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "Data" + slot);
    }

    internal static NativeSaveDocument Write(CampaignProfile profile, int slot = 1)
    {
        string path = Slot(profile, slot);
        File.WriteAllText(path, profile.Game == 1 ? First() : Second());
        return NativeSaveDocument.Load(path);
    }

    private static string First()
    {
        int[] joined = new int[110];
        joined[1] = 1;
        return JsonSerializer.Serialize(new
        {
            playerName = "Test",
            playerCName = "Fixture",
            date_time_now = "2026/12/19 2:00:02",
            playTime = 800,
            member_flag = joined,
            storyFlagS = new int[5],
            tmpEventFlagS = new int[4],
            party_data = new
            {
                vil_no = 7,
                map_no = 2,
                area_no = 4,
                x = 55,
                y = 32,
                mochi_kin = 24560,
                player_kazu = 2,
                chara_code = new[] { 8, 2, 3, -1, -1, -1 },
                narabi = new[] { 0, 1, 2, 3, 4, 5 },
                b_chara = new[] { 8, 2, 3, -1, -1, -1 }
            },
            player_base = CombatCatalog.NormalCombatIds.Concat(new[] { CombatCatalog.TirId, CombatCatalog.TedId, CombatCatalog.OdessaId })
                .Distinct().Select(id => new
                {
                    chara_no = id,
                    level = id <= 2 || id == 8 ? 20 : 1,
                    exp = id <= 2 || id == 8 ? 370 : 0,
                    hp = 70,
                    max_hp = 100,
                    status = 0,
                    item_kazu = 1,
                    magic_point = new int[5],
                    noryoku = new int[6],
                    seicho_type = new int[7],
                    item = Enumerable.Range(0, 9).Select(index => new { item_id = index == 0 ? 100 + id : 0, soubi = 0, data = 0 }),
                    buki_data = new { buki_id = 1, level = id <= 2 || id == 8 ? 9 : 2, monsyo = new int[6] },
                    monsyo_data = (object?)null
                })
        });
    }

    private static string Second() => JsonSerializer.Serialize(new
    {
        date_time_now = "2026/12/19 2:00:02",
        game_data = new { bozu_name = "Fixture", area_no = 3, town_no = 5, map_no = 0 },
        party_data = new { party_cha_no = new[] { 1, 2, 0, 0, 0, 0, 0, 0 }, gold = 42123 },
        chara_flag = Enumerable.Range(0, 128).Select(id => id == 4 ? 16 : 0),
        chara_data = new
        {
            ckd_info = new int[84],
            c_kotei_dat = new int[84],
            c_varia_dat = Enumerable.Range(0, 84).Select(id => new
            {
                level = id == 1 ? 99 : id == 3 ? 24 : 1,
                exp = id == 3 ? 450 : 0,
                now_hp = 54,
                max_hp = 80,
                para = new int[7],
                mp = new int[4],
                buki_lv = id <= 3 ? 9 : 2,
                buki_mon = 0,
                bogu_eqp = new[] { id, 3, 4 },
                item_eqp = Enumerable.Range(1, 3).Select(i => new { item_no = i, use_cnt = i + 3 })
            })
        },
        event_flag = new[] { 7, 0, 1 }
    });
}
