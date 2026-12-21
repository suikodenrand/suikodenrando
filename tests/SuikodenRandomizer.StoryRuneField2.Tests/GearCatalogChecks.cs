using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;

// Optional check against the supported local Suikoden II definitions.
// Only the test doubles see this data. Leave both the table and saves alone.
internal static class GearCatalogChecks
{
    internal static void Run(string file)
    {
        var bytes = File.ReadAllBytes(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != "43CB75999ACA77029D70E43B80AD02D7B421CF8F8B505C2A3B968F68827B399D")
            throw new InvalidDataException("Unsupported Suikoden II game data.");
        using var json = JsonDocument.Parse(bytes);
        var game = json.RootElement.GetProperty("data");
        var actors = game.GetProperty("all_data_table");
        var definitions = actors.GetProperty("c_kotei_dat");
        var original = actors.GetProperty("c_varia_dat");
        var items = game.GetProperty("ovit_data");
        var saved = OldSrcBase.game_work;
        var check = G2_SYS.SlotCheck;
        bool enabled = Gsd2EquipmentRules.Unrestricted;
        try
        {
            var work = OldSrcBase.game_work = new GAME_WORK();
            var table = work.ovit_data;
            static byte[] Read(JsonElement row, string key) => row.GetProperty(key).EnumerateArray().Select(v => v.GetByte()).ToArray();
            table.bogu_data = items.GetProperty("bogu_data").EnumerateArray().Select(b =>
                new BOGU_DATA { info = new(Read(b, "info")) }).ToList();
            table.embl_data = items.GetProperty("embl_data").EnumerateArray().Select(e => new EMBL_DATA
            {
                name = e.GetProperty("name").GetInt32(),
                info = new(Read(e, "info")),
                magic_no = new(Read(e, "magic_no"))
            }).ToList();
            var party = work.chara_data;
            party.c_varia_dat = original.EnumerateArray().Select(c => new C_VARIA_DAT
            {
                mon_eqp = new(Read(c, "mon_eqp")),
                buki_mon = c.GetProperty("buki_mon").GetByte()
            }).ToList();
            work.arms_data = game.GetProperty("arms_data").EnumerateArray().Select(w => new ARMS_DATA
            {
                info = new(Read(w, "info")),
                mon_no = w.GetProperty("mon_no").GetByte()
            }).ToList();
            party.c_kotei_dat = definitions.EnumerateArray().Select(c => new C_KOTEI_DAT { soubi_henkou = c.GetProperty("soubi_henkou").GetByte() }).ToList();
            if (party.c_varia_dat.Count != 85 || work.arms_data.Count != 84 ||
                table.bogu_data.Count != 105 || table.embl_data.Count != 112)
                throw new Exception("Incomplete catalog.");

            // Model only the fixed-bit branch. Other availability checks run
            // separately in the transaction tests and are not exercised here.
            Gsd2EquipmentRules.Unrestricted = true;
            G2_SYS.SlotCheck = (role, place) =>
            {
                var entry = party.c_kotei_dat[role];
                byte initial = entry.soubi_henkou;
                S2EquipmentMenuLocks.Prefix(role, place, out var state);
                try
                {
                    int flags = entry.soubi_henkou;
                    bool locked = place switch
                    {
                        < 3 => (flags & (1 << place)) != 0,
                        < 6 => (flags >> 6) >= place - 2,
                        _ => (flags & (8 << (place - 6))) != 0
                    };
                    return locked ? -1 : 0;
                }
                finally
                {
                    S2EquipmentMenuLocks.Restore(state);
                    if (entry.soubi_henkou != initial) throw new Exception("A temporary lock edit escaped the check.");
                }
            };
            int checks = 0, shields = 0, fixedRunes = 0, weaponLocks = 0, fixedWeapons = 0;
            for (int role = 1; role < work.arms_data.Count; role++)
            {
                var worn = party.c_varia_dat[role].mon_eqp;
                for (int slot = 1; slot <= 6; slot++)
                {
                    int open = -1;
                    S2ArmorSlots.Postfix(role, slot, ref open);
                    if (open != 0 || G2_SYS.G2_eqp_chk(role, slot - 1) != 0) throw new Exception($"Armor lock {role}/{slot}");
                    for (int id = 1; id < table.bogu_data.Count; id++)
                    {
                        int category = id switch { <= 12 or 85 => 1, <= 37 or 86 => 2, <= 44 or 87 => 3, <= 84 => 4, _ => 0 };
                        int result = -1;
                        S2Wearability.Postfix(null, new() { bogu_data = table.bogu_data[id] }, role, slot, ref result);
                        if ((result == 0) != (Math.Min(slot, 4) == category)) throw new Exception($"Armor {id} on {role}/{slot}");
                        if (id == 38 && result == 0) shields++;
                        checks++;
                    }
                }
                for (int place = 7; place <= 9; place++)
                {
                    int index = place - 7;
                    bool story = worn[index] is 11 or 13 or 14;
                    if ((G2_SYS.G2_eqp_chk(role, place - 1) == -1) != story) throw new Exception($"Fixed rune {role}/{place}");
                    if (worn[index] > 0 && !story && (party.c_kotei_dat[role].soubi_henkou & (8 << index)) != 0) fixedRunes++;
                    for (int id = 0; id < table.embl_data.Count; id++)
                    {
                        bool valid = id is 0 or >= 1 and <= 10 or 12 or >= 15 and <= 31 or >= 39 and <= 54 or >= 62 and <= 89;
                        int result = -1;
                        S2OrbEligibility.Postfix(id == 0 ? null : new() { embl_data = table.embl_data[id] }, role, id, place, ref result);
                        if ((result == 0) != (!story && valid && (id == 0 || !worn.Contains((byte)id))))
                            throw new Exception($"Rune {id} on {role}/{place}");
                        checks++;
                    }
                }
                if (!worn.SequenceEqual(Read(original[role], "mon_eqp"))) throw new Exception($"Rune changed on {role}.");
                var bits = work.arms_data[role].info;
                byte flags = bits[0], source = party.c_varia_dat[role].buki_mon;
                if ((flags & 0x40) != 0)
                {
                    weaponLocks++;
                    if (source > 0) fixedWeapons++;
                }
                Gsd2EquipmentRules.Unrestricted = false;
                S2EquipmentMenuLocks.Prefix(role, 9, out var normal);
                if (bits[0] != flags) throw new Exception("The standard option opened a weapon rune.");
                S2EquipmentMenuLocks.Restore(normal);
                Gsd2EquipmentRules.Unrestricted = true;
                S2EquipmentMenuLocks.Prefix(role, 9, out var removal);
                if (bits[0] != (flags & ~0x40)) throw new Exception($"Weapon removal on {role}.");
                S2EquipmentMenuLocks.Restore(removal);
                for (int id = 1; id < table.embl_data.Count; id++)
                {
                    bool compatible = id <= 10 || id is >= 92 and <= 103;
                    var orb = new UNI_DATA { embl_data = table.embl_data[id] };
                    S2OrbEligibility.Prefix(orb, role, id, 10, out var attach);
                    if (bits[0] != (compatible ? flags & ~0x40 : flags)) throw new Exception($"Weapon {role}, rune {id}.");
                    S2OrbEligibility.Restore(attach);
                    if (bits[0] != flags || party.c_varia_dat[role].buki_mon != source)
                        throw new Exception($"Weapon state was not restored for {role}.");
                    checks++;
                }
            }
            if (shields != 83 || fixedRunes != 29 || weaponLocks != 18 || fixedWeapons != 7)
                throw new Exception("Missing shield, body or weapon rune coverage.");
            int denied = -1;
            S2ArmorSlots.Postfix(84, 3, ref denied);
            S2OrbEligibility.Postfix(null, 84, 0, 7, ref denied);
            if (denied != -1) throw new Exception("The unused roster sentinel received equipment slots.");
            Console.WriteLine($"S2 shipped tables passed {checks} managed eligibility attempts across 83 character records. " +
                $"Wooden Shield allowed on {shields}, {fixedRunes} fixed body runes and {fixedWeapons} starting weapon runes unlocked " +
                $"across {weaponLocks} locked weapon slots. Soul Eater and Black Sword protected.");
        }
        finally
        {
            Gsd2EquipmentRules.Unrestricted = enabled;
            G2_SYS.SlotCheck = check;
            OldSrcBase.game_work = saved;
        }
    }
}
