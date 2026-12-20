using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;

const OpenWorldFeatures rolls = OpenWorldFeatures.RecruitRunes | OpenWorldFeatures.RecruitEquipment |
    OpenWorldFeatures.RecruitItems | OpenWorldFeatures.RecruitWeaponLevels;
var charges = new Dictionary<ushort, byte> { [25] = 6, [26] = 4, [71] = 4, [72] = 3, [73] = 1 };
foreach (var (id, uses) in charges) G_item_c_data.item_data_table[id] = new ITEM_DATA { type = 14, times = uses };
for (int id = 1; id < 34; id++)
    G_monsyo_c_data.monsyo_data_table[id] = new MONSYO_DATA { type = (ushort)(id == 13 ? 0x8001 : 1) };
void Armor(int id, byte mask, ushort type = 0) =>
    G_item_c_data.item_data_table[id] = new BOUGU_DATA { soubi_type = mask, type = type };
Armor(1, 1);
Armor(9, 4);
Armor(10, 4);
Armor(11, 8); // Different fighter class.
Armor(12, 4, 0x200); // Female-only.
Armor(22, 4); // A non-retail, unique piece.
Armor(27, 128);
Armor(28, 128);

static void Check(bool valid, string detail)
{
    if (!valid) throw new Exception(detail);
}
static PLAYER_BASE Fresh(params (ushort Id, byte Slot, byte Data)[] items)
{
    var actor = new PLAYER_BASE { item_kazu = checked((byte)items.Length) };
    for (int i = 0; i < 9; i++)
    {
        var item = i < items.Length ? items[i] : default;
        actor.item[i] = new PLAYER_ITEM { item_id = item.Id, soubi = item.Slot, data = item.Data };
    }
    return actor;
}
PLAYER_BASE Sample(string seed, OpenWorldFeatures features, int fighter = 0, bool reusableTalisman = false) =>
    Kit(seed, new OpenWorldOptions(features), fighter, reusableTalisman);
PLAYER_BASE Kit(string seed, OpenWorldOptions options, int fighter, bool reusableTalisman = false)
{
    var actor = Fresh((1, 0x81, 0), (9, 2, 0), (27, 5, 0), (25, 0, 2), (155, 0, 17));
    ToranRecruitLoadout.Apply(options, seed, fighter, new PLAYER_DATA { soubi_type = 133, sex = 0 }, actor, reusableTalisman);
    return actor;
}
string Pockets(PLAYER_BASE b) => string.Join(",", Enumerable.Range(0, 9).Select(i =>
    $"{b.item[i].item_id}.{b.item[i].soubi}.{b.item[i].data}"));
var weapons = new HashSet<byte>();
var storyKit = Fresh((9, 2, 0), (25, 0, 6));
storyKit.buki_data.level = 11;
var storyDonor = new PLAYER_DATA { soubi_type = 4 };
ToranRecruitLoadout.ApplyTraits(new OpenWorldOptions(OpenWorldFeatures.RecruitItems), "story", 14, storyDonor, storyKit, startWeaponAtOne: false);
Check(storyKit.buki_data.level == 11, "A story recruit rolled back to weapon level one with the option off.");
ToranRecruitLoadout.ApplyInventory(new OpenWorldOptions(OpenWorldFeatures.RecruitItems), "story", 14, storyDonor, storyKit);
Check(storyKit.item[0].item_id == 9 && charges.ContainsKey(storyKit.item[1].item_id), "Story supplies changed wearable equipment.");
ToranRecruitLoadout.ApplyTraits(new OpenWorldOptions(rolls), "story", 14, storyDonor, storyKit, startWeaponAtOne: false);
var comparable = Sample("story", rolls, 14);
Check(storyKit.buki_data.level == comparable.buki_data.level && storyKit.monsyo_data.monsyo_id == comparable.monsyo_data.monsyo_id,
    "The same recruit and seed produced a different story rune or weapon roll.");
var retired = Fresh((9, 2, 0), (73, 0, 1), (155, 0, 17));
ToranRecruitLoadout.ApplyInventory(new OpenWorldOptions(OpenWorldFeatures.None), "no-roll", 14, storyDonor, retired, true);
Check(retired.item_kazu == 3 && retired.item[0].item_id == 9 && retired.item[1].item_id == 72 &&
    retired.item[1].data == 3 && retired.item[2].item_id == 155 && retired.item[2].data == 17,
    "Retired talisman substitution modified unrelated items or ignored unshuffled inventory.");
var nativeLevel = Fresh((73, 0, 1), (155, 0, 17));
ToranRecruitLoadout.RemoveTalisman(nativeLevel);
Check(nativeLevel.item[0].item_id == 72 && nativeLevel.item[0].data == 3 && nativeLevel.item[1].item_id == 155,
    "Native-level recruit loadout did not substitute the consumable.");
var runes = new HashSet<byte>();
var supply = new HashSet<ushort>();
var armor = new HashSet<ushort>();
var allOptions = new OpenWorldOptions(rolls);
OpenWorldOptions Challenge(bool revised) => new(rolls, OpenWorldRecruitmentMode.Roster, 2, 1, true,
    EncounterDifficulty.ChallengeEnemies, EncounterDifficulty.ChallengeBosses, EncounterVariety.None,
    sevenSealsV7: true, sevenSealsV8: revised);
var challenge = Challenge(true);
var previousChallenge = Challenge(false);
foreach (int fighter in CombatCatalog.NormalCombatIds)
{
    for (int i = 0; i < 12; i++)
    {
        string seed = "fountain-" + i;
        var all = Sample(seed, rolls, fighter);
        // The same fresh loadout path initializes starters and future field recruits.
        var fresh = Kit(seed, challenge, fighter);
        Check(fresh.buki_data.level == 1 && fresh.buki_data.buki_id == all.buki_data.buki_id &&
            fresh.buki_data.monsyo.SequenceEqual(all.buki_data.monsyo) && Pockets(fresh) == Pockets(all) &&
            fresh.monsyo_data.monsyo_id == all.monsyo_data.monsyo_id &&
            Kit(seed, previousChallenge, fighter).buki_data.level == all.buki_data.level,
            "Challenge bypassed the level-one start or changed another recruit roll or legacy kit.");
        var replay = Sample(seed, rolls, fighter);
        var talisman = Sample(seed, rolls, fighter, reusableTalisman: true);
        Check(talisman.item_kazu == all.item_kazu && talisman.buki_data.level == all.buki_data.level &&
            talisman.monsyo_data.monsyo_id == all.monsyo_data.monsyo_id, "Talisman rules changed other seeded rolls.");
        for (int pocket = 0; pocket < all.item_kazu; pocket++)
        {
            var before = all.item[pocket];
            var after = talisman.item[pocket];
            Check(after.item_id == (before.item_id == 73 ? 72 : before.item_id) &&
                after.data == (before.item_id == 73 ? 3 : before.data) && before.soubi == after.soubi,
                "Talisman rules changed an unrelated pocket.");
        }
        Check(Pockets(replay) == Pockets(all) && replay.buki_data.level == all.buki_data.level &&
            replay.monsyo_data.monsyo_id == all.monsyo_data.monsyo_id, "The same seed did not reproduce the same recruit.");
        weapons.Add(all.buki_data.level);
        runes.Add(all.monsyo_data.monsyo_id);
        supply.Add(all.item[3].item_id);
        armor.Add(all.item[1].item_id);
        Check(all.item_kazu == 5 && all.item[0].item_id == 1 && all.item[0].soubi == 0x81 &&
            all.item[1].soubi == 2 && all.item[2].soubi == 5 && all.item[2].item_id is 27 or 28 &&
            all.item[3].soubi == 0 && all.item[3].data == charges[all.item[3].item_id] &&
            all.item[4].item_id == 155 && all.item[4].data == 17, "Locked gear, pocket slots, supply charges or quest goods changed.");
        Check(all.buki_data.buki_id == 17 && all.buki_data.monsyo.SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6 }),
            "The weapon identity or embedded rune pieces changed.");
        var onlyItems = Sample(seed, OpenWorldFeatures.RecruitItems, fighter);
        Check(onlyItems.item[3].item_id == all.item[3].item_id && onlyItems.item[1].item_id == 9 &&
            onlyItems.item[2].item_id == 27 && onlyItems.monsyo_data.monsyo_id == 3 && onlyItems.buki_data.level == 1,
            "Item toggle leaked into another category or lost determinism.");
        var onlyEquipment = Sample(seed, OpenWorldFeatures.RecruitEquipment, fighter);
        Check(onlyEquipment.item[1].item_id == all.item[1].item_id && onlyEquipment.item[2].item_id == all.item[2].item_id &&
            onlyEquipment.item[3].item_id == 25 && onlyEquipment.item[3].data == 2, "Equipment toggle modified supplies.");
        Check(Sample(seed, OpenWorldFeatures.RecruitRunes, fighter).monsyo_data.monsyo_id == all.monsyo_data.monsyo_id &&
            Sample(seed, OpenWorldFeatures.RecruitWeaponLevels, fighter).buki_data.level == all.buki_data.level,
            "Independent rune/weapon option changed its roll.");
    }
}
Check(armor.SetEquals(new ushort[] { 9, 10 }) && supply.SetEquals(charges.Keys) &&
    weapons.SetEquals(Enumerable.Range(1, 16).Select(i => (byte)i)) &&
    runes.SetEquals(Enumerable.Range(2, 30).Where(i => i is < 8 or > 13).Select(i => (byte)i)), "Incomplete or illegal roll pool.");
var expandedItems = new OpenWorldOptions(OpenWorldFeatures.RecruitItems, OpenWorldRecruitmentMode.Roster, 1, 1, true,
    EncounterDifficulty.Enemies, EncounterDifficulty.Bosses, EncounterVariety.None,
    sevenSealsV12: true, extras: CampaignExtras.ExpandedRecruitItems);
var expandedIds = new HashSet<ushort>();
foreach (int i in Enumerable.Range(0, 512))
{
    string seed = "loose-piece-" + i;
    var bag = Fresh((9, 0x82, 0), (25, 0, 6), (155, 0, 7));
    var preview = JoiningEquipmentNative.Capture(bag);
    ToranRecruitRolls.Supplies(seed, 14, preview, id => charges.GetValueOrDefault(id), expanded: true);
    ToranRecruitLoadout.ApplyInventory(expandedItems, seed, 14, storyDonor, bag);
    ushort id = bag.item[1].item_id;
    expandedIds.Add(id);
    Check(preview.Same(JoiningEquipmentNative.Capture(bag)) && bag.item_kazu == 3 && bag.item[0].soubi == 0x82 &&
        bag.item[1].data == charges.GetValueOrDefault(id) && bag.item[2].item_id == 155 && bag.item[2].data == 7,
        "Expanded supplies changed protected goods, count or charges, or disagreed with preview.");
    var empty = Fresh((9, 2, 0));
    ToranRecruitLoadout.ApplyInventory(expandedItems, seed, 14, storyDonor, empty, reusableTalisman: true);
    Check(empty.item_kazu == 2 && empty.item[1].item_id == (id == 73 ? 72 : id), "Added an invalid or retired supply.");
    var packed = Fresh(Enumerable.Repeat(((ushort)155, (byte)0, (byte)7), 9).ToArray());
    string unchanged = Pockets(packed);
    ToranRecruitLoadout.ApplyInventory(expandedItems, seed, 14, storyDonor, packed);
    Check(unchanged == Pockets(packed), "A full bag lost an item.");
}
Check(expandedIds.SetEquals(charges.Keys.Concat(new ushort[] { 57, 58, 59, 60, 61 })), "Expanded S1 supply pool is incomplete.");
var allowedDonor = new PLAYER_DATA { monsyu_type = new byte[] { 13, 0, 0, 0, 0, 0, 0, 0 } };
bool sawCompatibleRune = false;
for (int i = 0; i < 256 && !sawCompatibleRune; i++)
{
    var actor = Fresh();
    ToranRecruitLoadout.Apply(allOptions, i.ToString(), 14, allowedDonor, actor);
    sawCompatibleRune = actor.monsyo_data.monsyo_id == 13;
}
Check(sawCompatibleRune, "A compatible restricted rune was excluded from its fighter.");
var noSupplies = Fresh((9, 2, 0));
ToranRecruitLoadout.Apply(allOptions, "empty", 1, new PLAYER_DATA { soubi_type = 4 }, noSupplies);
Check(noSupplies.item_kazu == 2 && charges.ContainsKey(noSupplies.item[1].item_id), "A fighter with no items never received a supply.");
var full = Fresh(Enumerable.Repeat(((ushort)155, (byte)0, (byte)5), 9).ToArray());
var original = Pockets(full);
ToranRecruitLoadout.Apply(allOptions, "full", 1, new PLAYER_DATA { soubi_type = 4 }, full);
Check(full.item_kazu == 9 && original == Pockets(full), "A full inventory lost a quest item.");
var held = Fresh();
held.buki_data.level = 0;
held.monsyo_data.monsyo_id = 8;
held.monsyo_data.monsyo_level = 1;
ToranRecruitLoadout.Apply(allOptions, "bound", 1, new PLAYER_DATA(), held);
Check(held.buki_data.level == 0 && held.monsyo_data.monsyo_id == 8 && held.monsyo_data.monsyo_level == 1,
    "A bound personal rune or nonsharpenable weapon was replaced.");
held.monsyo_data.monsyo_id = 32;
held.monsyo_data.monsyo_level = 0;
ToranRecruitLoadout.Apply(allOptions, "unsealable", 1, new PLAYER_DATA(), held);
Check(held.monsyo_data.monsyo_id == 32, "Unsealable rune was replaced.");
foreach (var (fighter, options) in new[] { (CombatCatalog.TirId, allOptions), (1, OpenWorldOptions.Legacy) })
{
    var untouched = Fresh();
    untouched.monsyo_data.monsyo_id = 1;
    ToranRecruitLoadout.Apply(options, "legacy", fighter, new PLAYER_DATA(), untouched);
    Check(untouched.item_kazu == 0 && untouched.buki_data.level == 4 && untouched.monsyo_data.monsyo_id == 1,
        "Tir or an older seed received a recruit kit.");
}
Console.WriteLine("Recruit kits passed for all 75 fighters, independent toggles, legal gear, native stack charges and weapon levels 1-16.");
