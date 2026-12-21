extern alias GSD1;
extern alias GSD2;

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;

int count = 0;
void Check(bool passed, string message)
{
    if (!passed) throw new InvalidOperationException(message);
    count++;
}

Check(!OrbInventory.HasStoryRune(0) && OrbInventory.Choices(0).Count == 0, "Unknown game");
GSD2.OldSrcBase.RejectGameAccess = true;
Check(!OrbInventory.HasStoryRune(1) && OrbInventory.Choices(1).Count == 0, "Missing game I");
var one = GSD1.OldSrcBase.game_work = new GSD1.GAME_WORK();
one.party_data.chara_code = [8, 2, 4];
one.party_data.narabi = [0, 2, 1];
one.party_data.player_kazu = 2;
foreach (int role in one.party_data.chara_code)
    one.player_data.Add(new GSD1.PLAYER_DATA { chara_id = role, player_base = new() { chara_no = role } });
var tir = one.player_data[0].player_base;
var guest = one.player_data[1].player_base;
var friend = one.player_data[2].player_base;
for (int i = 0; i < 34; i++) GSD1.G_monsyo_c_data.monsyo_data_table.Add(new());
for (int id = 8; id <= 26; id++)
    GSD1.G_monsyo_c_data.monsyo_data_table[id].type = (ushort)(id <= 13 ? 0x8001 : 2);
tir.item = [new() { item_id = 62 }, new() { item_id = 57 }, new() { item_id = 164 }, new() { item_id = 149 }];
tir.item_kazu = 4;
guest.item = [new() { item_id = 63 }];
guest.item_kazu = 1;
friend.item = [new() { item_id = 164 }, new() { item_id = 166, soubi = 1 }, new() { item_id = 169 }];
friend.item_kazu = 2;
Check(!OrbInventory.HasStoryRune(1) && OrbInventory.Choices(1).Count == 0, "Tir has not received Soul Eater");
tir.monsyo_data.monsyo_id = 1;
var first = OrbInventory.Choices(1);
Check(OrbInventory.HasStoryRune(1) && first.SequenceEqual(new OrbChoice[]
{
    new(8, 0, 62, 2, "Fire Rune"), new(8, 2, 164, 7, "Resurrection Rune"), new(8, 3, 149, 22, "Fortune Rune"), new(4, 0, 164, 7, "Resurrection Rune")
}), "Expected only active loose rune orbs within pocket count");
var choice = first[3];
var selection = new StoryRuneSelection(1);
Check(selection.TryChange(0, (byte)choice.Rune) &&
    selection.BattleRune(true) == 7, "S1 selection and cast");
Check(OrbInventory.TryResolve(1, choice with { Name = "" }, out var fresh) && fresh == choice, "Recover S1 name");
Check(!OrbInventory.IsAvailable(1, choice with { Owner = 2 }) &&
    !OrbInventory.IsAvailable(1, choice with { Slot = 2 }) &&
    !OrbInventory.IsAvailable(1, choice with { Item = 62 }) &&
    !OrbInventory.IsAvailable(1, choice with { Rune = 1 }), "Reject changed S1 addresses");
one.party_data.player_kazu = 1;
Check(selection.BattleRune(true) == 7, "Former orb holder leaving broke the equipped rune");
one.party_data.player_kazu = 2;
one.party_data.narabi[1] = 0;
Check(!OrbInventory.IsAvailable(1, choice), "Invalid staged party");
one.party_data.narabi[1] = 2;
friend.item[0].item_id = 63;
Check(!OrbInventory.IsAvailable(1, choice) && tir.monsyo_data.monsyo_id == 1, "Replaced S1 item");
foreach (var (rune, item) in GSD1.h_monsyo_c.OrbIds)
{
    friend.item[0].item_id = (ushort)item;
    Check(OrbInventory.TryResolve(1, new(4, 0, item, rune, ""), out var orb) && orb.Name.Length != 0, "S1 orb " + item);
}
friend.item[0].item_id = 164;
GSD1.h_monsyo_c.OrbIds[7] = 0;
Check(!OrbInventory.IsAvailable(1, choice), "Unavailable native mapping");
GSD1.h_monsyo_c.OrbIds[7] = 164;
GSD1.G_monsyo_c_data.monsyo_data_table[7].type = 0x8000;
Check(OrbInventory.IsAvailable(1, choice), "Personal restriction blocked the extra slot.");
one.player_data[0].monsyu_type = [7];
Check(OrbInventory.IsAvailable(1, choice), "Explicit S1 rune permission");
GSD1.G_monsyo_c_data.monsyo_data_table[7].type = 1;
Check(!OrbInventory.IsAvailable(1, choice), "Mismatched native S1 orb type");

GSD2.OldSrcBase.RejectGameAccess = false;
Check(!OrbInventory.HasStoryRune(2) && OrbInventory.Choices(2).Count == 0, "Missing game II");
var two = GSD2.OldSrcBase.game_work = new GSD2.GAME_WORK();
var bag = two.party_data.party_item;
two.party_data.party_cha_no[2] = 1;
var riou = two.chara_data.c_varia_dat[1];
riou.level = 3;
var limits = two.chara_data.c_kotei_dat[1];
limits.soubi_henkou = 0x10; // Real right hand locked. Do not remove or temporarily clear.
byte[] elements = [0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 7, 6, 8, 0, 0, 7, 1, 5];
for (byte i = 0; i < 30; i++)
{
    two.ovit_data.embl_data.Add(new() { info = [0x70], magic_no = [i] });
    two.magi_data.Add(new() { atrb = i < elements.Length ? elements[i] : (byte)0 });
    bag.Add(new() { item_no = i, use_cnt = 0x20 });
}
bag[25] = new() { item_no = 1, use_cnt = 0x10 };
bag[26] = new() { item_no = 1, use_cnt = 6 };
bag[29] = new() { item_no = 2, use_cnt = 0x20 };
Check(!OrbInventory.HasStoryRune(2) && OrbInventory.Choices(2).Count == 0, "Riou has no Bright Shield");
riou.mon_eqp[1] = 14;
Check(!OrbInventory.HasStoryRune(2), "Black Sword isn't Bright Shield");
riou.mon_eqp[1] = 13;
var second = OrbInventory.Choices(2);
Check(OrbInventory.HasStoryRune(2) && second.Select(x => x.Rune).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 15, 16, 2 })
    && second.All(x => x.Name.Length > 0), "Wrong S2 casting orb set or inventory category");
var fire = new OrbChoice(0, 1, 1, 1, "Fire Rune");
Check(OrbInventory.IsAvailable(2, fire) && limits.soubi_henkou == 0x10 &&
    riou.mon_eqp[1] == 13, "Fire must coexist with locked Bright Shield");
var catalog = two.ovit_data.embl_data;
catalog[1].info[0] = 0x10;
Check(!OrbInventory.IsAvailable(2, fire), "Head-only spell offered to right hand");
catalog[1].info[0] = 0x70;
limits.mon_zoku_aisyo[0] = 0x03;
Check(!OrbInventory.IsAvailable(2, fire) && OrbInventory.IsAvailable(2, new(0, 3, 3, 3, "")),
    "Fire denied but Water allowed via projected affinity");
limits.mon_zoku_aisyo[0] = 0x30;
Check(OrbInventory.IsAvailable(2, fire) && !OrbInventory.IsAvailable(2, new(0, 3, 3, 3, "")),
    "Water denied but Fire allowed via projected affinity");
two.table_data.ms_table[9] = 1;
Check(!OrbInventory.IsAvailable(2, fire), "Personal restriction");
limits.monsyo_seigen[1] = 2;
Check(OrbInventory.IsAvailable(2, fire), "Personal permission");
catalog[1].magic_no[0] = 255;
Check(!OrbInventory.IsAvailable(2, fire), "Invalid spell pointer");
catalog[1].magic_no[0] = 1;
var rage = new OrbChoice(0, 29, 2, 2, "Rage Rune");
Check(OrbInventory.TryResolve(2, rage with { Name = "stale" }, out var resolved) && resolved == rage, "S2 end of bag");
var linked = new StoryRuneSelection(2);
Check(linked.TryChange(0, (byte)rage.Rune) && linked.BattleRune(true) == 2, "S2 cast");
Check(!OrbInventory.IsAvailable(2, rage with { Owner = 1 }) &&
    !OrbInventory.IsAvailable(2, rage with { Rune = 13 }), "Reject S2 forged address");
bag[29].use_cnt = 0x10;
Check(linked.BattleRune(true) == 2 && !OrbInventory.IsAvailable(2, rage), "Reused bag pocket changed the equipped rune");
bag[29].use_cnt = 0x20;
riou.mon_eqp[2] = 2;
Check(!OrbInventory.IsAvailable(2, rage), "Already attached to left hand");
riou.mon_eqp[2] = 0;
limits.mon_kosu_type[1] = 4;
Check(!OrbInventory.IsAvailable(2, rage), "Slot requires a higher level");
limits.mon_kosu_type[1] = 1;
two.party_data.party_cha_no[2] = 0;
Check(!OrbInventory.IsAvailable(2, rage), "Riou isn't in party");
two.party_data.party_cha_no[2] = 1;
limits.mon_zoku_aisyo[0] = 0;
Check(!OrbInventory.IsAvailable(2, rage), "Native rune restriction");
limits.mon_zoku_aisyo[0] = 0x04;
limits.mon_kosu_type[1] = 100;
Gsd2EquipmentRules.Unrestricted = true;
try
{
    Check(OrbInventory.IsAvailable(2, rage), "Rage denied despite the opt-in level and affinity override.");
    riou.mon_eqp[2] = 2;
    Check(!OrbInventory.IsAvailable(2, rage), "Duplicate Rage offered to the separate right hand.");
    riou.mon_eqp[2] = 0;
    catalog[2].info[0] = 0x80;
    Check(!OrbInventory.IsAvailable(2, rage), "A weapon-only orb was offered to the separate right hand.");
    catalog[2].info[0] = 0x70;
    Check(limits.mon_kosu_type[1] == 100 && limits.mon_zoku_aisyo[0] == 4 && limits.soubi_henkou == 0x10,
        "The override rewrote progression, affinity or fixed flags.");
}
finally { Gsd2EquipmentRules.Unrestricted = false; }
Check(!OrbInventory.IsAvailable(2, rage), "Turning off the override did not restore normal requirements.");
Check(riou.mon_eqp[1] == 13 && bag[29].use_cnt == 0x20 && bag[29].item_no == 2, "S2 inventory or story mutation");

// Optional read-only check against the owner's local export. No game data in CI.
if (args is [string file])
{
    var bytes = File.ReadAllBytes(file);
    Check(Convert.ToHexString(SHA256.HashData(bytes)) == "43CB75999ACA77029D70E43B80AD02D7B421CF8F8B505C2A3B968F68827B399D",
        "Expected the supported S2 gamedata.json");
    using var json = JsonDocument.Parse(bytes);
    var game = json.RootElement.GetProperty("data");
    var rows = game.GetProperty("all_data_table");
    var actor = rows.GetProperty("c_varia_dat")[1];
    var definition = rows.GetProperty("c_kotei_dat")[1];
    var party = game.GetProperty("party_data");
    riou.level = actor.GetProperty("level").GetByte();
    riou.mon_eqp = ReadField(actor, "mon_eqp");
    limits.soubi_henkou = definition.GetProperty("soubi_henkou").GetByte();
    limits.mon_kosu_type = ReadField(definition, "mon_kosu_type");
    limits.mon_zoku_aisyo = ReadField(definition, "mon_zoku_aisyo");
    limits.monsyo_seigen = ReadField(definition, "monsyo_seigen");
    two.party_data.party_cha_no = ReadField(party, "party_cha_no");
    two.table_data.ms_table = ReadField(game.GetProperty("table_data"), "ms_table");
    two.magi_data = game.GetProperty("magi_data_table").EnumerateArray()
        .Select(x => new GSD2.MAGI_DATA { atrb = x.GetProperty("atrb").GetByte() }).ToList();
    two.ovit_data.embl_data = game.GetProperty("ovit_data").GetProperty("embl_data").EnumerateArray()
        .Select(x => new GSD2.EMBL_DATA { info = ReadField(x, "info"), magic_no = ReadField(x, "magic_no") }).ToList();
    two.party_data.party_item = party.GetProperty("party_item").EnumerateArray()
        .Select(x => new GSD2.PARTY_ITEM { item_no = x.GetProperty("item_no").GetByte(), use_cnt = x.GetProperty("use_cnt").GetByte() }).ToList();
    Check(!OrbInventory.HasStoryRune(2), "Stock new game is before Bright Shield");
    // Simulate only story acquisition/lock and carrying one loose orb in the first free pocket.
    riou.mon_eqp[1] = 13;
    limits.soubi_henkou |= 0x10;
    Check(OrbInventory.HasStoryRune(2) && OrbInventory.Choices(2).Count == 0, "Stock supplies do not enable spells");
    var slot = two.party_data.party_item.FindIndex(x => x.item_no == 0 && x.use_cnt == 0);
    foreach (byte rune in new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 15, 16 })
    {
        two.party_data.party_item[slot] = new() { item_no = rune, use_cnt = 0x20 };
        Check(OrbInventory.IsAvailable(2, new(0, slot, rune, rune, "")), "Exported stock spell eligibility " + rune);
    }
    Console.WriteLine($"S2 exported definitions, level {riou.level}, bag slot {slot}, 13 supported orbs passed.");

    // Reproduce Riou with Chuchura's projected affinities and Riou's slot levels.
    // Match the observed level and compare both spell elements against the table.
    riou.level = 99;
    limits.mon_zoku_aisyo = ReadField(rows.GetProperty("c_kotei_dat")[79], "mon_zoku_aisyo");
    bool Available(byte id)
    {
        two.party_data.party_item[slot] = new() { item_no = id, use_cnt = 0x20 };
        return OrbInventory.IsAvailable(2, new(0, slot, id, id, ""));
    }
    Check(!Available(2) && Available(3), "Expected Fire 0 to refuse Rage and Water 4 to accept Water.");
    Gsd2EquipmentRules.Unrestricted = true;
    try
    {
        Check(Available(2) && Available(3) && !Available(11) && !Available(13) && !Available(14),
            "The override did not distinguish ordinary spells from story runes.");
        Check(limits.mon_zoku_aisyo.SequenceEqual(new byte[] { 4, 0, 0, 0 }) && riou.mon_eqp[1] == 13,
            "The override changed projected affinities or Bright Shield.");
    }
    finally { Gsd2EquipmentRules.Unrestricted = false; }
    Check(!Available(2) && Available(3), "The projected refusal was lost on opt-out.");
    Console.WriteLine("Riou / Chuchura level 99: Rage denied, accepted, denied. Water accepted throughout. Bright Shield intact.");

    static System.Collections.Generic.List<byte> ReadField(JsonElement data, string key) =>
        data.GetProperty(key).EnumerateArray().Select(v => v.GetByte()).ToList();
}
Console.WriteLine($"{count} story rune inventory checks passed.");
S1RuneMasterTests.Run();
S1FieldRuneTests.Run();
