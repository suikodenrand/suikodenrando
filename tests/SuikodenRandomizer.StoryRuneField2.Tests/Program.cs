using System;
using System.Linq;
using System.Reflection;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;
using static SuikodenRandomizer.Unified.S2RuneMaster;

var command = new DOUGUCON();
var party = OldSrcBase.game_work.party_data;
var fighter = OldSrcBase.game_work.chara_data.c_varia_dat[1];
var physical = fighter.mon_eqp;
var bag = party.party_item;
int checks = 0;
void Check(bool condition, string reason)
{
    checks++;
    if (!condition) throw new InvalidOperationException(reason);
}

void Setup(byte equipped = 0)
{
    S2RuneMaster.Reset();
    command = new DOUGUCON();
    StoryRuneSlots.Current = new StoryRuneSelection(2, equipped);
    physical[1] = 13;
    bag.Clear();
    for (int i = 0; i < 30; i++) bag.Add(new());
    bag[0] = new() { item_no = 1, use_cnt = 32 };
    bag[1] = new() { item_no = 3, use_cnt = 32 };
    bag[2] = new() { item_no = 1, use_cnt = 16 };
    party.gold = 2000;
}

void CheckOriginal()
{
    Check(ReferenceEquals(physical, fighter.mon_eqp) && physical.SequenceEqual(new byte[] { 5, 13, 7 }),
        "A shop callback leaked its right-hand view.");
}

MethodBase Callback(Type owner, string name) => owner.GetMethod(name)!;

void Choose(bool remove = false, bool castle = false)
{
    var owner = castle ? typeof(EventOverlayClass.hmonsyo) : typeof(monsyo);
    Shop.Prefix(command, Callback(owner, remove ? "SMDokofuinOk" : "SMSoudaredouOk"), out var previous);
    Shop.Finalizer(previous);
}

bool Begin(out Receipt? receipt, bool remove = false, bool castle = false)
{
    var owner = castle ? typeof(EventOverlayClass.hmonsyo) : typeof(monsyo);
    return Payment.Prefix(command, Callback(owner, remove ? "SMMaidoFuinCom" : "SMMaidoCom"), out receipt);
}

void Move(bool remove)
{
    byte old = fighter.mon_eqp[1];
    if (remove)
    {
        fighter.mon_eqp[1] = 0;
        int free = bag.FindIndex(x => x.item_no == 0);
        bag[free] = new() { item_no = old, use_cnt = 32 };
    }
    else
    {
        fighter.mon_eqp[1] = bag[command.dno].item_no;
        bag.RemoveAt(command.dno);
        bag.Add(old == 0 ? new() : new() { item_no = old, use_cnt = 32 });
    }
    party.gold -= (uint)command.ddat.kin;
}

int CheckRule(int hero, int id, int place, int result = 0)
{
    Compatibility.Postfix(hero, id, place, ref result);
    return result;
}

int CheckLock(int hero, int place)
{
    int result = -1;
    Lock.Postfix(hero, place, ref result);
    return result;
}

Check(Shop.Targets().Distinct().Count() == 19 && Payment.Targets().Distinct().Count() == 4 && Patches.Length == 4,
    "Town and HQ target lists, including shared IsHazusuOk.");
Setup(1);
Check(CheckLock(1, 7) < 0 && CheckRule(1, 18, 8) == 0, "Only the shop should see the custom position.");
Shop.Prefix(command, Callback(typeof(monsyo), "SMSoudaredouCom"), out var outer);
Check(!ReferenceEquals(fighter.mon_eqp, physical) && fighter.mon_eqp.SequenceEqual(new byte[] { 5, 1, 7 }),
    "Shop should see a detached hand between the existing head and left hand.");
Check(CheckLock(1, 7) == 0 && CheckLock(1, 6) < 0 && CheckLock(1, 8) < 0 && CheckLock(80, 7) < 0,
    "Only hero right hand can bypass the story flag.");
G2_SYS.Available = 0;
Check(CheckLock(1, 7) < 0, "Keep the unavailable-character lock.");
G2_SYS.Available = 1;
Check(CheckRule(1, 1, 7) < 0 && CheckRule(1, 1, 9) < 0 && CheckRule(1, 5, 8) < 0 &&
    CheckRule(1, 7, 8) < 0 && CheckRule(1, 1, 8) < 0, "Do not consume duplicates.");
Check(CheckRule(1, 3, 8, -1) < 0 && CheckRule(1, 0, 8) == 0 && CheckRule(4, 18, 8) == 0 &&
    CheckRule(1, 18, 7) == 0, "Leave native restrictions, empty probes and unrelated choices alone.");
for (int i = 1; i < 256; i++)
{
    bool allowed = i is 2 or 3 or 4 or 6 or 8 or 9 or 10 or 12 or 15 or 16;
    Check((CheckRule(1, i, 8) == 0) == allowed, "Unsupported, duplicate, or story orb accepted.");
}
command.dno = 1;
Choose();
Check(fighter.mon_eqp[1] == 1, "Nested OK closed the outer preview.");
Check(!Begin(out _), "Payment while a preview remains open must fail closed.");
Shop.Finalizer(outer);
CheckOriginal();

foreach (bool castle in new[] { false, true })
{
    Setup();
    if (castle) command.ddat.kin = 0;
    foreach (bool remove in new[] { false, false, true })
    {
        byte before = StoryRuneSlots.Current!.Equipped;
        byte expected = remove ? (byte)0 : bag[0].item_no;
        uint gold = party.gold;
        Choose(remove, castle);
        CheckOriginal();
        command.wtim = 2;
        Check(Begin(out var early, remove, castle) && early is null, "Non-commit frame must stay native.");
        command.wtim = 1;
        Check(Begin(out var receipt, remove, castle) && receipt != null, "Native checkout rejected.");
        Check(fighter.mon_eqp[1] == before, "Wrong old orb.");
        Move(remove);
        Payment.Finalizer(receipt, null);
        CheckOriginal();
        Check(StoryRuneSlots.Current.Equipped == expected && party.gold == gold - command.ddat.kin,
            "Did not equip/return orb or charge the actual fee.");
        Check(bag.Count(i => i.use_cnt == 32) == (remove ? 2 : 1) && bag.Single(i => i.use_cnt == 16).item_no == 1,
            "Wrong bag contents after a native move.");
        if (!remove)
        {
            bag.Reverse();
            Check(StoryRuneSlots.Current.BattleRune(true) == expected, "Rearranging a bag broke equipped magic.");
            bag.Reverse();
        }
    }
    Check(bag.Count(i => i.item_no == 1 && i.use_cnt == 32) == 1 &&
        bag.Count(i => i.item_no == 3 && i.use_cnt == 32) == 1, "Original orbs were not returned.");
}

Setup(1);
Choose(true);
foreach (var item in bag.Where(i => i.item_no == 0)) item.item_no = 12;
Check(!Begin(out _, true) && StoryRuneSlots.Current!.Equipped == 1 && party.gold == 2000, "Full bag removal.");
CheckOriginal();

foreach (var mutation in new Action[]
{
    () => party.gold = 0, () => command.ddat.kin++, () => bag[0].item_no = 9, () => bag[0].use_cnt = 16,
    () => command.dno = 1, () => command.pano = 0, () => command.pst.Clear(), () => command.by = 2,
    () => command = new DOUGUCON { Pointer = 72 }, () => StoryRuneSlots.Current = new StoryRuneSelection(2),
    () => StoryRuneSlots.Current = null, () => StoryRuneSlots.Current!.TryChange(0, 2),
    () => { S2RuneMaster.Reset(); StoryRuneSlots.Current = null; }
})
{
    Setup();
    Choose();
    mutation();
    Check(!Begin(out var receipt) && receipt is null && command.mstep == 2, "Stale checkout allowed.");
    CheckOriginal();
}

foreach (string problem in new[] { "missing", "duplicate", "fee", "failure", "store", "session", "cancel" })
{
    Setup(9);
    if (problem == "store") StoryRuneSlots.Current = new StoryRuneSelection(2, 9, _ => throw new InvalidOperationException());
    var starting = StoryRuneSlots.Current;
    var contents = bag.Select(i => (i.item_no, i.use_cnt)).ToArray();
    Choose();
    Check(Begin(out var receipt) && receipt != null, "Expected a valid checkout before rollback.");
    if (problem != "cancel") Move(false);
    if (problem == "missing") bag[^1].item_no = 0;
    if (problem == "duplicate") bag[4].item_no = 1;
    if (problem == "fee") party.gold--;
    if (problem == "session") StoryRuneSlots.Current = new StoryRuneSelection(2);
    Payment.Finalizer(receipt, problem == "failure" ? new InvalidOperationException() : null);
    Check(starting!.Equipped == 9 && party.gold == 2000 && bag.Select(i => (i.item_no, i.use_cnt)).SequenceEqual(contents),
        "Rejected transaction failed to restore inventory and payment.");
    CheckOriginal();
}

Setup();
command.pano = 0;
Choose();
Check(Begin(out var other) && other is null, "Other role payment changed.");
command.pano = 1;
command.by = 2;
Choose();
Check(Begin(out var left) && left is null, "Left hand payment changed.");
command.by = 1;
physical[1] = 0;
Choose();
Check(Begin(out var earlyGame) && earlyGame is null, "Pre-Bright Shield hand changed.");
Setup();
StoryRuneSlots.Current = null;
Choose();
Check(Begin(out var inactive) && inactive is null, "Non-shuffle shop changed.");
CheckOriginal();

// Replay the low affinity refusal with the same native merchant callbacks
// that own the detached right hand, including confirmation and delayed payment.
var catalog = OldSrcBase.game_work.ovit_data;
var data = OldSrcBase.game_work.chara_data;
data.c_varia_dat.Add(new() { Pointer = 14, mon_eqp = new([0, 0, 0]) });
data.c_kotei_dat.Add(new());
G2_SYS.SlotCheck = (role, place) => role == 1 && place == 7 ? CheckLock(role, place) : 0;
int Admit(int role, int rune, int place, bool unlocked, bool reverse = false)
{
    int result = -1;
    var item = rune > 0 && rune < catalog.embl_data.Count ? new UNI_DATA { embl_data = catalog.embl_data[rune] } : null;
    if (reverse) Compatibility.Postfix(role, rune, place, ref result);
    if (unlocked) S2OrbEligibility.Postfix(item, role, rune, place, ref result);
    if (!reverse) Compatibility.Postfix(role, rune, place, ref result);
    return result;
}
foreach (bool castle in new[] { false, true })
{
    Setup();
    bag[0].item_no = 2;
    command.ddat.kin = 100;
    var owner = castle ? typeof(EventOverlayClass.hmonsyo) : typeof(monsyo);
    Shop.Prefix(command, Callback(owner, "SMSouchk2"), out var hand);
    foreach (bool reverse in new[] { false, true })
    {
        Check(Admit(1, 2, 8, false, reverse) == -1 && Admit(1, 2, 8, true, reverse) == 0,
            "Rage should only bypass the native Fire refusal when unlocked.");
        Check(Admit(1, 5, 8, true, reverse) == -1 && Admit(1, 7, 8, true, reverse) == -1 &&
            Admit(1, 13, 8, true, reverse) == -1 && Admit(1, 14, 8, true, reverse) == -1,
            "Duplicate or story orb reached the ordinary hand.");
    }
    G2_SYS.Available = 0;
    Check(Admit(1, 2, 8, true) < 0, "Unavailable hero was accidentally admitted.");
    G2_SYS.Available = 1;
    Shop.Finalizer(hand);
    Check(Admit(1, 2, 8, true) < 0, "Physical Bright Shield was unlocked outside the shop.");
    Choose(false, castle);
    Check(Begin(out var receipt, false, castle) && receipt != null, "Rage checkout rejected.");
    Move(false);
    Payment.Finalizer(receipt, null);
    CheckOriginal();
    Check(StoryRuneSlots.Current?.Equipped == 2 && party.gold == 1900 && !bag.Any(i => i.use_cnt == 32 && i.item_no == 2),
        "Rage did not cost exactly one orb and one fee.");
    Choose(true, castle);
    Check(Begin(out receipt, true, castle) && receipt != null, "Rage removal rejected.");
    Move(true);
    Payment.Finalizer(receipt, null);
    CheckOriginal();
    Check(StoryRuneSlots.Current?.Equipped == 0 && party.gold == 1800 && bag.Count(i => i.use_cnt == 32 && i.item_no == 2) == 1,
        "Rage removal did not return exactly one orb.");
}
var ordinary = data.c_varia_dat[2];
foreach (int place in new[] { 7, 8, 9 })
{
    Check(Admit(2, 0, place, true) == 0 && Admit(2, 2, place, true) == 0, "Ordinary body slot stayed locked.");
    foreach (byte story in new byte[] { 11, 13, 14 })
    {
        Check(Admit(2, story, place, true) < 0, "A story orb could be transferred.");
        ordinary.mon_eqp[place - 7] = story;
        Check(Admit(2, 2, place, true) < 0, "A story rune could be overwritten.");
        int accepted = 0;
        S2OrbEligibility.Postfix(null, 2, story, place, ref accepted);
        Check(accepted == 0, "A successful story grant was vetoed.");
        ordinary.mon_eqp[place - 7] = 0;
    }
}
catalog.embl_data[2].info[0] = 0x80;
Check(Admit(2, 2, 7, true) < 0, "Weapon-only orb reached the head.");
catalog.embl_data[2].info[0] = 0x70;
Check(Admit(2, 2, 10, true) < 0 && Admit(2, 2, 6, true) < 0 && Admit(2, 256, 8, true) < 0 &&
    Admit(-1, 2, 8, true) < 0 && Admit(3, 2, 7, true) < 0, "Invalid slot, role or orb was accepted.");
int Wear(int role, int place, byte mask, bool nullCatalog = false)
{
    int result = -1;
    S2Wearability.Postfix(nullCatalog ? null : catalog, new UNI_DATA { bogu_data = new() { info = [0, mask] } }, role, place, ref result);
    return result;
}
for (int place = 0; place <= 7; place++)
{
    int result = -1;
    S2ArmorSlots.Postfix(2, place, ref result);
    Check((result == 0) == (place is >= 1 and <= 6), "Armor slot bounds.");
    foreach (byte flags in new byte[] { 0, 1, 2, 4, 8 })
        Check((Wear(2, place, flags) == 0) == (place is >= 1 and <= 6 && flags == (1 << Math.Min(place - 1, 3))),
            "Armor type mismatch.");
}
catalog.bogu_data[1].info = [0, 0x18];
ordinary.item_eqp[0] = new() { item_no = 1, use_cnt = 0x10 };
ordinary.item_eqp[1] = new() { item_no = 1, use_cnt = 0x90 };
Check(Wear(2, 6, 0x18) == -1 && Wear(2, 4, 0x18) == 0 && Wear(2, 6, 0x28) == 0, "Accessory replacement limits.");
Check(Wear(2, 6, 0x18, true) == -1 && Wear(2, 4, 0x18, true) == 0 && Wear(2, 6, 0x28, true) == 0,
    "Optimize must use the active armor table when no catalog argument is supplied.");
ordinary.item_eqp[1].use_cnt = 1;
Check(Wear(2, 6, 0x18) == 0 && Wear(0, 1, 1) == -1, "A supply counted as armor or an empty actor was admitted.");

// The two blacksmith screens query the same weapon flag with different slot indices.
var arms = OldSrcBase.game_work.arms_data;
arms.AddRange([new(), new(), new() { info = new([0x59, 9]) }]);
var flag = arms[2].info;
ordinary.buki_mon = 99;
var replacement = new UNI_DATA { embl_data = new() { info = [0, 7] } };
S2EquipmentMenuLocks.Prefix(2, 9, out var fixedWeapon);
Check(flag[0] == 0x59, "The limited option opened a weapon.");
S2EquipmentMenuLocks.Restore(fixedWeapon);
Gsd2EquipmentRules.Unrestricted = true;
try
{
    S2EquipmentMenuLocks.Prefix(2, 9, out var removal);
    Check(flag[0] == 0x19 && flag[1] == 9 && ordinary.buki_mon == 99, "Weapon removal changed the item or weapon type.");
    S2OrbEligibility.Prefix(replacement, 2, 99, 10, out var nested);
    S2OrbEligibility.Restore(nested);
    Check(flag[0] == 0x19, "Nested weapon check closed the outer transaction.");
    S2EquipmentMenuLocks.Restore(removal);
    Check(flag[0] == 0x59, "The weapon stayed unlocked between transactions.");
    S2OrbEligibility.Prefix(replacement, 2, 99, 10, out var change);
    Check(flag[0] == 0x19, "The weapon remained locked during attachment.");
    S2OrbEligibility.Restore(change);
    foreach (int unsupported in new[] { 0, 11, 13, 14, 15, 45, 104, 255 })
    {
        S2OrbEligibility.Prefix(replacement, 2, unsupported, 10, out var denied);
        Check(flag[0] == 0x59, "A story, body or unused orb opened the weapon slot.");
        S2OrbEligibility.Restore(denied);
    }
    ordinary.buki_mon = 11;
    S2EquipmentMenuLocks.Prefix(2, 9, out var protectedWeapon);
    Check(flag[0] == 0x59, "A nonstandard weapon carrying a story rune was unlocked.");
    S2EquipmentMenuLocks.Restore(protectedWeapon);
}
finally
{
    Gsd2EquipmentRules.Unrestricted = false;
    arms.Clear();
}
G2_SYS.SlotCheck = null;
data.c_varia_dat.RemoveAt(2);
data.c_kotei_dat.RemoveAt(2);
Console.WriteLine($"Suikoden II native Rune Master checks passed ({checks} assertions).");
FieldMenuChecks.Run();
if (args is [string table]) GearCatalogChecks.Run(table);
