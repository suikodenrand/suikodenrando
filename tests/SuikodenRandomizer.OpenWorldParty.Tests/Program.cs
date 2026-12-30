using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;

static void Check(bool valid, string text)
{
    if (!valid) throw new InvalidOperationException(text);
}

static void ShouldReject(Action action)
{
    try { action(); } catch (InvalidDataException) { return; }
    throw new InvalidOperationException("Expected the damaged or conflicting roster to be rejected.");
}

var directory = Directory.CreateTempSubdirectory("suikoden-open-party-").FullName;
ToranCampaign.BindingDirectory = directory;
try
{
    CampaignRecordChecks.CheckProfiles(directory);
    AvatarBindingChecks.Run();
    DialogueChecks.Run(directory);
    StoryRuneChecks.Run(directory);
    PayoutChecks.Run();
    RecruitLevelChecks.Run();
    const int tir = CombatCatalog.TirId;
    var run = ToranCampaign.Current = new();
    var game = OldSrcBase.game_work;
    int[] recruitRoles = [1, 2, 3, 4, 6, 10, 17];
    game.member_flag[tir] = 9;
    game.member_flag[35] = 9;
    Check(!ToranOpenParty.CanChoose(run, 35), "Story-granted membership bypassed the Open World recruitment site.");
    foreach (int role in recruitRoles)
    {
        Check(!ToranOpenParty.IsRecruited(run, role) && ToranOpenParty.Register(run, role), "A recruit was already available at start.");
        game.member_flag[role] = 9;
    }
    // The game can preload residents without adding them to formation.
    game.party_data.chara_code[4] = 1;
    game.player_data[4] = new() { chara_id = 1 };
    foreach (int role in recruitRoles.Take(5))
        Check(ToranOpenParty.TryExchange(run, role), "Failed to fill a party slot.");
    Check(!ToranOpenParty.TryExchange(run, 10) && !ToranOpenParty.TryExchange(run, 10, tir), "Full party displaced Tir.");
    // Use a formation whose resident slots differ from the visible order.
    game.party_data.narabi = [4, 0, 1, 5, 3, 2];
    int[] before = ToranOpenParty.ActiveRoles();
    P_player_c.FailNextAdd = true;
    Check(!ToranOpenParty.TryExchange(run, 10, 2) && ToranOpenParty.ActiveRoles().SequenceEqual(before), "Failed exchange corrupted formation.");
    Check(ToranOpenParty.TryExchange(run, 10, 2) && ToranOpenParty.CanChoose(run, 2), "The displaced fighter disappeared from reserve.");
    Check(ToranOpenParty.ActiveRoles().SequenceEqual(before.Select(role => role == 2 ? 10 : role)),
        "Replacing a fighter moved unrelated members or changed rows.");
    var work = G_cmd_c.command_work;
    var list = WindowManager.Instance.menuWindow.menuCommon.windowList;
    string[] stock = ["Items", "Rune", "Equip", "Formation", "Status", "Options", "Quit"];
    list.SetData(new(stock));
    bool Frame(uint press = 0, uint direction = 0)
    {
        OldSrcBase.sys_work.PadTrig = press;
        OldSrcBase.sys_work.PadRTrig = direction;
        return ToranPartyMenu.Run();
    }
    MathiuChecks.Connect();
    run.SealMask = 4;
    Check(Frame() && list.cellList[7].leftText.text == "Party" && list.m_enableCellNum == 8, "Overworld commands missing.");
    work.index = 6;
    Check(!Frame(direction: 0x4000) && list.Selected == 7 && !Frame(0x20), "Cannot enter Party from a controller.");
    MathiuChecks.Change(Frame, 10, add: false);
    MathiuChecks.Change(Frame, 17, add: true);
    Check(!Frame(0x40) && list.Selected == 7, "Closing Mathiu did not restore Party.");
    Check(game.party_data.player_kazu == 6 && !ToranOpenParty.ActiveRoles().Contains(10) && ToranOpenParty.ActiveRoles().Contains(17), "Reserve swap selected the wrong resident slot.");
    var menus = WindowManager.Instance.menuWindow;
    Check(menus.menuFormation.characterOPDList.Count == 0 && menus.menuFormation.Selection == (-1, -1) &&
        menus.menuFormationPartyList.Selection == (-1, -1) && menus.menuTopPartyList.Selection == (-1, -1),
        "A reused Formation window kept the old sprites or cursor.");
    menus.menuFormation.characterOPDList.Add(17);
    work.selected_player = 4;
    work.selected_player_data = work.player_data.First(member => member?.chara_id == 17);
    Check(!Frame(0x20), "Reopening Mathiu triggered the underlying command.");
    MathiuChecks.Change(Frame, 17, add: false);
    Check(!Frame(0x40) && list.Selected == 7, "Returning from the remove screen lost the Party row.");
    Check(game.party_data.narabi[5] == -1 && !menus.menuFormationPartyList.partyItemList[5] &&
        menus.menuFormation.characterOPDList.Count == 0 && work.selected_player_data == null && work.selected_player == 0 &&
        work.player_data.Take(5).Select(member => (int)member!.chara_id).SequenceEqual(ToranOpenParty.ActiveRoles()),
        "Removing a fighter left a stale slot or selected the wrong party member.");
    Check(game.party_data.player_kazu == 5 && work.player_kazu == 5 && work.player_data[5] == null, "Menu portraits retained a removed member.");
    Check(!Frame(0x20), "Reopening Mathiu triggered the underlying command.");
    MathiuChecks.Change(Frame, 2, add: true);
    Check(!Frame(0x40) && list.Selected == 7, "Returning from the add screen lost the Party row.");
    Check(menus.menuFormationPartyList.partyItemList.All(active => active) &&
        work.player_data.Select(member => (int)member!.chara_id).SequenceEqual(ToranOpenParty.ActiveRoles()),
        "Formation and command pages disagree after removing and re-adding a fighter.");
    Check(game.party_data.player_kazu == 6 && work.player_data[5]?.chara_id == 2, "Could not recall a displaced fighter.");
    Check(!Frame(direction: 0x4000) && work.index == 0,
        "Back/wrap failed to restore native commands.");
    ToranPartyMenu.Close();
    Check(stock.SequenceEqual(list.VisibleCells.Select(cell => cell.leftText.text)), "Closing the menu corrupted native labels.");
    // Story mode uses this same menu only once its saved chest has been opened.
    ToranCampaign.Current = null;
    var treasure = SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create("classic-key-item-test");
    AvatarRuntime.Current = new() { TreasureActive = true, TreasureProfile = treasure };
    var special = LiberationSealPlan.ExtraChest(treasure.Seed);
    Check(Frame() && list.m_enableCellNum == 7 && !AvatarKeyItems.Names(null).Any(), "A hidden reward was visible before opening its chest.");
    var chestEvent = new Event_c
    {
        eventWK = new() { flag1 = 0x20, eventPut = [8, (byte)special.FlagIndex, special.FlagMask, 6, 0, 6] },
        eventComTMP = new(special.Script.ToArray()),
        eventComTMPindex = special.ItemOperandOffset
    };
    Check(AvatarKeyItemChest.Prefix(chestEvent, out var claim) && claim?.Chest == special, "Original story chest grant was not admitted.");
    game.tmpEventFlagS[special.FlagIndex] |= special.FlagMask;
    AvatarKeyItemChest.Postfix(chestEvent, claim, true);
    Check(!AvatarKeyItems.ClassicAvailable && !AvatarKeyItems.Names(null).Any(), "A rejected full-bag grant revealed the key item.");
    chestEvent.eventKettei = 1;
    AvatarKeyItemChest.Postfix(chestEvent, claim, false);
    Check(!AvatarKeyItems.ClassicAvailable, "A skipped native grant revealed the keepsake.");
    game.tmpEventFlagS[special.FlagIndex] |= special.FlagMask;
    AvatarKeyItemChest.Postfix(chestEvent, claim, true);
    Check(AvatarKeyItems.Names(null).Single() == "10 arrows", "The native menu must list the keepsake once.");
    AvatarRuntime.Current.TreasureProfile = SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create(treasure.Seed);
    Check(AvatarKeyItems.ClassicAvailable, "Reload forgot the key item.");
    Check(Frame() && list.m_enableCellNum == 7 && AvatarKeyItems.Names(null).Contains("10 arrows"),
        "The collected reward must be in the inventory, outside the root command list.");
    ToranPartyMenu.Close();
    game.tmpEventFlagS[special.FlagIndex] &= (byte)~special.FlagMask;
    ToranCampaign.Current = run;
    // A saved location can hold a seal and the keepsake. One receipt replaces the inventory grant.
    string overlap = Enumerable.Range(0, 128).Select(i => "same-chest-" + i).First(seed =>
    {
        var chest = LiberationSealPlan.ExtraChest(seed);
        return new LiberationSealPlan(seed).Chests.Any(site => site.Bank == chest.FlagIndex && site.Mask == chest.FlagMask);
    });
    run.Seals = new(overlap);
    var sharedChest = LiberationSealPlan.ExtraChest(overlap);
    AvatarRuntime.Current.TreasureProfile = SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile.Create(overlap);
    chestEvent.eventWK.eventPut = [8, (byte)sharedChest.FlagIndex, sharedChest.FlagMask, 6, 0, 6];
    chestEvent.eventComTMP = new(sharedChest.Script.ToArray());
    chestEvent.eventComTMPindex = sharedChest.ItemOperandOffset;
    run.Notices.Clear();
    Check(!AvatarKeyItemChest.Prefix(chestEvent, out var sharedClaim) && sharedClaim == null,
        "An Open World key chest still ran the ordinary item grant.");
    AvatarKeyItemChest.Postfix(chestEvent, sharedClaim, false);
    var prize = run.Seals.Rewards(AvatarRuntime.Current.TreasureProfile).PartyItems(sharedChest);
    Check(prize != null && prize.Contains("-Star Seal and 10 arrows") && run.Notices.Single() == "Found " + prize + "." &&
        run.ArrowNotices.Single() == run.Notices.Single() &&
        AvatarKeyItems.ClassicAvailable && chestEvent.eventKettei == 1 &&
        run.CreditedChests.Single() == sharedChest.LocationId && chestEvent.eventComTMP[chestEvent.eventComTMPindex] == 0xfd &&
        chestEvent.eventComTMP.SequenceEqual(sharedChest.Script), "The chest failed to give its one Party Items receipt.");
    Check(AvatarKeyItemChest.Prefix(chestEvent, out _) && run.Notices.Count == 1 && run.ArrowNotices.Count == 1,
        "Receipt was replayed on command end.");
    VerifyWorldChests(run, game, chestEvent);
    run.Notices.Clear();
    game.tmpEventFlagS[sharedChest.FlagIndex] &= (byte)~sharedChest.FlagMask;
    AvatarRuntime.Current = null;

    // Original maps: service opcode 0x43, service 7 (save), parameter 255, script terminator.
    game.party_data.field_village_flag = 0;
    OldSrcBase.global_work.village_c.vil.eventData = [
        new() { eventDat = [new() { eventCom = [0x43, 8, 0, 0xfd] }] },
        new() { eventDat = [new() { eventCom = [5, 3, 0x43, 7, 255, 0xfd] }] }
    ];
    Check(Frame() && list.m_enableCellNum == 7 && !list.VisibleCells.Any(cell => cell.leftText.text == "Party"), "Ordinary town room unlocked formation.");
    game.party_data.map_no = 1;
    Check(Frame() && list.m_enableCellNum == 8, "A save-point room failed to unlock formation.");
    run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.FieldExchange);
    Check(Frame() && list.m_enableCellNum == 7 && !list.VisibleCells.Any(cell => cell.leftText.text == "Party"), "Field Exchange enabled reserve management.");
    run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke);

    var battle = BattleBase.battle_work;
    battle.player_kazu = 2;
    battle.pm_data = [new(), new() { dead_flg = 1 }, new()];
    battle.p_battle_data = [new(), new() { player_data = new() { chara_id = tir } }, new() { player_data = new() { chara_id = 2 } }];
    ToranOpenParty.Knockout(0); ToranOpenParty.Knockout(1); ToranOpenParty.Knockout(2);
    Check(run.Notices.Count == 0 && !ToranOpenParty.IsLost(tir), "Tir or an auto-revived fighter was lost.");
    battle.pm_data[2].dead_flg = 1;
    run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Roster);
    ToranOpenParty.Knockout(2);
    Check(!ToranOpenParty.IsLost(2), "A standard roster applied permadeath.");
    run.Options = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke);
    ToranOpenParty.Knockout(2); ToranOpenParty.Knockout(2);
    Check(run.Notices.Count == 1 && ToranOpenParty.ActiveRoles().Contains(2), "KO mutated a resident while the battle held it.");
    battle.pm_data[2].dead_flg = 0;
    ToranOpenParty.RemoveFallen();
    Check(!ToranOpenParty.ActiveRoles().Contains(2) && ToranOpenParty.ActiveRoles().Contains(tir), "Returning to field restored a fallen fighter.");

    const string identity = "slot-snapshot";
    ToranOpenParty.Save(run, identity); ToranOpenParty.Save(run, identity);
    var resumed = ToranCampaign.Current = new();
    ToranOpenParty.Restore(resumed, identity);
    Check(ToranOpenParty.IsLost(2) && !ToranOpenParty.Register(resumed, 2) && !ToranOpenParty.CanChoose(resumed, 2) &&
        !ToranOpenParty.TryExchange(resumed, 2) && ToranOpenParty.CanChoose(resumed, 17), "Reload recovered a lost recruit or lost a surviving reserve.");
    ShouldReject(() => ToranOpenParty.Restore(resumed, "missing"));
    ToranOpenParty.Register(resumed, 35);
    ShouldReject(() => ToranOpenParty.Save(resumed, identity));
    var path = Path.Combine(directory, identity + ".roster");
    var lines = File.ReadAllLines(path);
    lines[3] = "8";
    File.WriteAllLines(path, lines);
    ShouldReject(() => ToranOpenParty.Restore(resumed, identity));
    resumed.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("different-run", true);
    ShouldReject(() => ToranOpenParty.Restore(resumed, identity));

    WipeChecks.Run();
    PartyItemChecks.Run();
    WipeEventChecks.Run();
    MathiuChecks.Run();
    PartyCursorChecks.Run();
    StoryRosterChecks.Run();
    StoryRoster2Checks.Run();
    if (args is ["--travel-corpus", var corpus])
    {
        int matches = 0;
        var specialSites = KeySites().Select(c => (c.FlagIndex, c.FlagMask)).ToHashSet();
        foreach (string line in File.ReadLines(corpus))
        {
            using var json = JsonDocument.Parse(line);
            var code = json.RootElement.GetProperty("eventCom").EnumerateArray().Select(value => value.GetByte()).ToList();
            if (ToranSaveRooms.Contains(new() { eventDat = [new() { eventCom = code }] })) matches++;
            if (json.RootElement.GetProperty("flag1").GetInt32() != 32) continue;
            var put = json.RootElement.GetProperty("eventPut").EnumerateArray().Select(value => value.GetByte()).ToArray();
            if (put is [8, var bank, var mask, 6, 0, ..] && specialSites.Remove((bank, mask)))
                Check(S1TreasureCatalog.TryGetChest(bank, mask, out var native) && native.Script.SequenceEqual(code) &&
                    code[native.ItemOperandOffset + 14] == 0xfd, "The original key chest does not have the expected command end.");
        }
        Check(specialSites.Count == 0, "A special chest was missing from the original rooms.");
        Check(matches == 62, "Native event corpus no longer matches the reviewed 62 decoded save interactions.");
    }
    Console.WriteLine("Suikoden I and II story rosters and Open World party checks passed, including menus, required actors, recruitment rooms and saved losses.");
}
finally { Directory.Delete(directory, true); }

static TreasureChest[] KeySites() => LiberationSealPlan.EligibleChests
    .Concat(Enumerable.Range(0, 512).Select(i => LiberationSealPlan.ExtraChest("open-chest-" + i))).Distinct().ToArray();

static void VerifyWorldChests(ToranCampaign run, GAME_WORK game, Event_c driver)
{
    var previousFlags = game.tmpEventFlagS;
    var previousRuntime = AvatarRuntime.Current;
    var previousSeals = run.Seals;
    game.tmpEventFlagS = new(new byte[240]);
    try
    {
        var catalog = S1TreasureCatalog.Chests;
        var original = catalog.Select(chest => chest.OriginalItemId).Where(item => item != 25).Order().ToArray();
        var retained = original.Where(item => item is not (81 or >= 91 and <= 113 or 171 or 172 or 173))
            .Concat(new[] { 73, 166, 140, 144, 147, 72, 37, 76, 51, 77, 83, 26, 58, 59, 60, 61, 43, 53, 74, 75, 78, 79 }).Order().ToArray();
        var rolls = new System.Collections.Generic.HashSet<(int Mirror, int Vault)>();
        var seen = new System.Collections.Generic.HashSet<string>();
        var expected = KeySites();
        int seeds = 0;
        for (int i = 0; i < 2048 && (i < 256 || seen.Count < expected.Length); i++)
        {
            seeds++;
            string seed = "open-chest-" + i;
            run.Seals = new(seed);
            var profile = TreasureShuffleProfile.Create(seed);
            foreach (bool shuffle in new[] { false, true })
            {
                AvatarRuntime.Current = new() { TreasureActive = shuffle, TreasureProfile = shuffle ? profile : null };
                var legacy = run.Seals.Rewards(AvatarRuntime.Current.TreasureProfile, openWorld: false);
                Check(catalog.Select(legacy.InventoryItem).Where(id => id.HasValue && id.Value != 25)
                    .Select(id => id!.Value).Order().SequenceEqual(original), "Legacy treasure changed.");
                var plan = run.Seals.Rewards(AvatarRuntime.Current.TreasureProfile);
                var inventory = catalog.Select(plan.InventoryItem).Where(id => id.HasValue && id.Value != 25)
                    .Select(id => id!.Value).Append(plan.VaultReward).Order();
                Check(inventory.SequenceEqual(retained), "A unique reward was displaced or duplicated.");
                var mirror = catalog.Single(c => c.OriginalItemId == 81);
                if (shuffle) rolls.Add((plan.InventoryItem(mirror)!.Value, plan.VaultReward));
                else Check(plan.InventoryItem(mirror) == 73 && plan.VaultReward == 166, "Disabled shuffle rolled different replacements.");
                var special = catalog.Where(c => plan.PartyItems(c) != null).ToArray();
                var arrows = shuffle ? LiberationSealPlan.ExtraChest(seed) : null;
                Check(special.Count(c => plan.PartyItems(c)!.Contains("-Star Seal")) == 3 &&
                    special.Count(c => plan.PartyItems(c)!.Contains("10 arrows")) == (shuffle ? 1 : 0), "A key item vanished.");
                foreach (var chest in special)
                {
                    seen.Add(chest.LocationId);
                    driver.eventWK.eventPut = [8, (byte)chest.FlagIndex, chest.FlagMask, 6, 0, 6];
                    driver.eventComTMP = new(chest.Script.ToArray());
                    driver.eventComTMPindex = chest.ItemOperandOffset;
                    driver.eventKettei = 0;
                    game.tmpEventFlagS[chest.FlagIndex] = (byte)~chest.FlagMask;
                    run.Notices.Clear();
                    run.ArrowNotices.Clear();
                    Check(!AvatarKeyItemChest.Prefix(driver, out var claim) && claim == null &&
                        game.tmpEventFlagS[chest.FlagIndex] == 255 && driver.eventKettei == 1 &&
                        driver.eventComTMP[driver.eventComTMPindex] == 0xfd && run.Notices.Single() == "Found " + plan.PartyItems(chest) + ".",
                        "A chest opened an ordinary item screen, consumed bag space or missed its collection bit.");
                    Check(run.ArrowNotices.Count == (chest == arrows ? 1 : 0), "The pickup media marker used the wrong reward identity.");
                    driver.eventComTMPindex = chest.ItemOperandOffset;
                    driver.eventComTMP[chest.ItemOperandOffset] = 0;
                    Check(AvatarKeyItemChest.Prefix(driver, out _) && run.Notices.Count == 1, "A foreign script was mistaken for a key chest.");
                }
                var normal = catalog.First(c => plan.PartyItems(c) == null);
                driver.eventWK.eventPut = [8, (byte)normal.FlagIndex, normal.FlagMask, 6, 0, 6];
                driver.eventComTMP = new(normal.Script.ToArray());
                driver.eventComTMPindex = normal.ItemOperandOffset;
                Check(AvatarKeyItemChest.Prefix(driver, out var state) && state == null &&
                    driver.eventComTMPindex == normal.ItemOperandOffset, "An ordinary chest lost its native grant.");
            }
        }
        Check(seen.SetEquals(expected.Select(c => c.LocationId)), "Not all native key item sites were checked.");
        Check(rolls.Count > 100, "Mirror and vault rewards did not vary with the seed.");
        Console.WriteLine($"Verified 137 Open World chests over {seeds} seeds with shuffle on and off, including all {seen.Count} key chest sites and 22 replacements.");
    }
    finally
    {
        game.tmpEventFlagS = previousFlags;
        AvatarRuntime.Current = previousRuntime;
        run.Seals = previousSeals;
    }
}
