extern alias GSD2;

using System;
using System.Linq;
using System.IO;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal static partial class Gsd2Graphics
    {
        static partial void IncludeStoryGraphs(System.Collections.Generic.HashSet<int> required);
        internal static int Unavailable = 0;
        internal static GSD2.P_GRAPH_DATA? SceneGraph(int role) =>
            role == Unavailable ? null : new() { field_data = new() { opd_data = Gsd2Runtime.Current!.MapDisplayId(role) } };
    }

    internal sealed partial class Gsd2Runtime
    {
        internal static Gsd2Runtime? Current;
        internal byte EquippedRune;
        internal bool IsActive = true;
        internal Gsd2AvatarProfile Profile = Gsd2AvatarProfile.Create("native-story-roster", false);
        private static string BindingPath(string identity) => Path.Combine(ToranCampaign.BindingDirectory, identity + ".json");
        partial void ResetStoryRules();
        partial void BeginStoryRules();
        partial void SaveStoryRules(string identity);
        partial void RestoreStoryRules(string identity);
        static partial void RequireNoOrphanedStoryRules(string identity);
        internal void StartStory() { EquippedRune = 0; BeginStoryRules(); }
        internal void SaveStory(string identity) => SaveStoryRules(identity);
        internal void LoadStory(string identity) => RestoreStoryRules(identity);
        internal static void CheckUnbound(string identity) => RequireNoOrphanedStoryRules(identity);
        internal int MapDisplayId(int role) => Profile.GetDonor(role);
        internal void Trace(string text) { }
    }

    internal static class Gsd2Plugin
    {
        internal static StoryRandomizerRules StoryRules { get; set; } = StoryRandomizerRules.Original;
    }
}

internal static class StoryRoster2Checks
{
    private static void Require(bool valid, string text)
    {
        if (!valid) throw new InvalidOperationException(text);
    }
    internal static void Run()
    {
        var run = Gsd2Runtime.Current = new();
        const string seed = "native-story-roster";
        void NewShuffle()
        {
            run.Profile = Gsd2AvatarProfile.Create(seed, Gsd2Plugin.StoryRules.IncludeHeroInNewShuffle(requested: true));
            run.StartStory();
        }
        NewShuffle();
        run.SaveStory("ordinary-s2");
        CampaignRecordChecks.CheckStatus(run.CampaignRules, permanent: false);
        Require(run.Profile.IncludesProtagonist && run.StoryRoster is null, "Ordinary Shuffle did not honor Include Riou or enabled permanent losses.");
        Gsd2Plugin.StoryRules = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!run.Profile.IncludesProtagonist && run.Profile.GetDonor(Gsd2CharacterCatalog.ProtagonistId) == Gsd2CharacterCatalog.ProtagonistId,
            "Permanent Death shuffled Riou.");
        CampaignRecordChecks.CheckStatus(run.CampaignRules, permanent: true);
        string lossFingerprint = run.Profile.Fingerprint;
        var game = GSD2.OldSrcBase.game_work = new();
        var battle = GSD2.BattleManager.Instance.battle_work;
        battle.player_kazu = 4;
        battle.pm_data = [new() { chara_id = 1, dead_flg = 1 }, new() { party_player_no = 1, chara_id = 2, dead_flg = 1 },
            new() { party_player_no = 2, chara_id = 3 }, new() { party_player_no = 3, chara_id = 80, dead_flg = 1 },
            new() { party_player_no = 1, chara_id = 5, dead_flg = 1 }];
        GSD2.G2_SYS.Recruits = [2, 3, 4, 5, 9];
        GSD2.G2_SYS.Locked = [2];
        Gsd2StoryParty.CaptureCasualties();
        Gsd2StoryParty.CaptureCasualties();
        Require(run.StoryRoster!.Lost.SequenceEqual([2]) && !Gsd2StoryParty.CanAdd(run, 9),
            "A protected actor, enemy or convoy member was treated as an available/dead fighter.");
        Gsd2StoryParty.RemoveFallen();
        Require(game.party_data.party_cha_no[1] == 0 && game.chara_data.c_varia_dat[2].now_hp == 0 &&
            Gsd2StoryParty.FallenNames().SequenceEqual([Gsd2CharacterCatalog.GetName(run.Profile.GetDonor(2))]),
            "A locked casualty was deployed, revived or displayed under its original name.");
        GSD2.G2_SYS.Locked.Clear(); Gsd2StoryParty.RemoveFallen();
        Require(game.party_data.party_cha_no[1] == 0 && !Gsd2StoryParty.CanAdd(run, 2) && Gsd2StoryParty.CanAdd(run, 4),
            "The casualty or native reserve filter failed.");
        void ForcedRejoin(bool lost)
        {
            var events = new GSD2.EVENTCON();
            var sys = GSD2.OldSrcBase.sys_work;
            var oldMap = sys.mcon;
            sys.mcon = new() { econ = events };
            int slot = GSD2.G2_SYS.G2_pamem_in(-1, 2, 0);
            Require(slot == 1, "Native forced party insertion failed.");
            var fighter = game.chara_data.c_varia_dat[2];
            foreach (ushort state in new ushort[] { 0x1000, 0x9000, 0x8000 })
            {
                events.syust = state;
                fighter.now_hp = 29;
                Gsd2StoryParty.RemoveFallen();
                Require(game.party_data.party_cha_no[slot] == (lost ? 0 : 2) && fighter.now_hp == (lost ? 0 : 29) && events.syust == state,
                    "An active event changed control state or kept a forced casualty in combat.");
                if (lost) Require(GSD2.G2_SYS.G2_pamem_in(8, 2, 0) == slot, "Failed to simulate scripted rejoin.");
            }
            GSD2.G2_SYS.Locked.Add(2);
            events.syust = 0;
            fighter.now_hp = 29;
            Gsd2StoryPartyBattleEntry.Prefix();
            GSD2.BattleManager.Instance.BattleCharaInit();
            int expected = lost ? 3 : 4;
            Require(battle.player_kazu == expected && GSD2.BattleManager.Instance.TotalCount == expected + 2 &&
                battle.pm_data.Count == expected && battle.pm_data.All(actor => actor.party_player_no < 6 &&
                    game.party_data.party_cha_no[actor.party_player_no] == actor.chara_id) &&
                battle.pm_data.Any(actor => actor.chara_id == 2) != lost, "A forced join corrupted the cached battle counts or slot map.");
            Require(game.party_data.party_cha_no[slot] == (lost ? 0 : 2) && fighter.now_hp == (lost ? 0 : 29) &&
                GSD2.G2_SYS.G2_cha_flag(4, 2) == 1 && GSD2.G2_SYS.G2_cha_flag(8, 2) == 0,
                "Required actor, lock or native recruitment flag changed at scene end.");
            GSD2.G2_SYS.Locked.Clear();
            events.syust = 0x400;
            fighter.now_hp = 29;
            Gsd2StoryParty.RemoveFallen();
            Require(game.party_data.party_cha_no[6] == 9 && game.chara_data.c_varia_dat[3].now_hp == 50,
                "Story cleanup damaged the convoy or a living fighter.");
            if (lost)
                Require(fighter.now_hp == 0 && game.party_data.party_cha_no[slot] == 0 && run.StoryRoster!.Lost.Contains(2) &&
                    !Gsd2StoryParty.CanAdd(run, 2), "A later forced appearance restored an unavailable casualty.");
            else
                Require(game.party_data.party_cha_no[slot] == 2 && fighter.now_hp == 29 && GSD2.G2_SYS.G2_pamem_out(slot) == 0,
                    "Ordinary Shuffle changed during casualty cleanup.");
            sys.mcon = oldMap;
        }
        ForcedRejoin(true);
        run.SaveStory("two");
        Gsd2Plugin.StoryRules = StoryRandomizerRules.Original;
        NewShuffle();
        run.LoadStory("ordinary-s2");
        Require(run.StoryRoster is null && Gsd2StoryParty.FallenNames().Length == 0, "An ordinary save acquired the loss roster.");
        ForcedRejoin(false);
        run.Profile = Gsd2AvatarProfile.Create(seed, false);
        Require(run.Profile.Fingerprint == lossFingerprint, "The fixed-Riou binding differs from legacy Nuzlocke.");
        CampaignRecordChecks.Check(2, "two", run.LoadStory, Gsd2Runtime.CheckUnbound);
        run.LoadStory("two");
        CampaignRecordChecks.CheckStatus(run.CampaignRules, permanent: true);
        Require(run.StoryRoster!.Lost.Contains(2), "Reload with Permanent Death off lost the saved casualty ledger.");
        ForcedRejoin(true);
        run.SaveStory("legacy-resaved-s2");
        Require(StoryRandomizerRules.Load(ToranCampaign.BindingDirectory, "legacy-resaved-s2", lossFingerprint, seed).PermanentLosses,
            "Saving a loaded Nuzlocke campaign used the current preference.");

        var map = new GSD2.MACHICON { ano = 2, vno = 4, mno = 3, memtyp = 1, comcon = new() };
        Gsd2StoryPartyMenu.Begin(map.comcon);
        bool Frame(uint buttons)
        {
            UnityEngine.Time.frameCount++;
            GSD2.OldSrcBase.sys_work.pad_trg = buttons;
            return Gsd2StoryPartyMenu.Frame(map);
        }
        Require(Frame(GSD2.g2_pad_h.P1_SELECT), "The roster opened in an ordinary town room.");
        Gsd2RosterRooms.NoteSave(map);
        Require(!Frame(GSD2.g2_pad_h.P1_SELECT), "Could not open the roster at a save point.");
        Require(!Gsd2StoryPartyMenu.Frame(map), "A second native tick consumed the same toggle twice.");
        Require(!Frame(GSD2.g2_pad_h.P1_OK) && !game.party_data.party_cha_no.Contains((byte)3), "Could not remove a living fighter.");
        Require(!Frame(GSD2.g2_pad_h.P1_DOWN) && !Frame(GSD2.g2_pad_h.P1_OK) && !Frame(0),
            "Native controller selection or party loading failed.");
        Require(game.party_data.party_cha_no.Take(6).Count(role => role is > 1 and < 80) == 1 &&
            !game.party_data.party_cha_no.Contains((byte)2) && game.party_data.party_cha_no[6] == 9, "Lost role recalled or convoy slot changed.");
        Require(!Frame(GSD2.g2_pad_h.P1_CANCEL) && Frame(0), "Closing the roster failed to restore native formation control.");
        map.mno++;
        map.mdat = new() { name = "wk" };
        Require(Gsd2RosterRooms.Allows(map), "World map asset was rejected.");
        map.mdat.name = "vk01";
        Require(!Gsd2RosterRooms.Allows(map), "A neighboring ordinary room was admitted.");
        map.mdat.name = "vb14"; map.mno = 2;
        Require(Gsd2RosterRooms.Allows(map), "Original inn did not allow roster changes on the first visit.");
        map.mno = 1;
        Require(!Gsd2RosterRooms.Allows(map), "A neighboring inn room was admitted.");
        map.mdat.name = "vc13"; map.mno = 6;
        Require(Gsd2RosterRooms.Allows(map), "A standalone save point did not allow roster changes on first visit.");
        run.StartStoryRoster();
        Require(run.StoryRoster!.Lost.Count == 0, "A second S2 campaign inherited losses.");
        CheckJourneys(run);
        CheckScenes(run);
        Gsd2Runtime.Current = null;
    }

    private static void CheckScenes(Gsd2Runtime run)
    {
        var oldGame = GSD2.OldSrcBase.game_work;
        var oldRecruits = GSD2.G2_SYS.Recruits;
        try
        {
            // Three mandatory actors fall before a scripted pass battle. Keep
            // Jowy with the group and Apple in the native guest slot.
            var game = GSD2.OldSrcBase.game_work = new();
            var party = game.party_data.party_cha_no = [1, 19, 20, 21, 8, 80, 85, 0];
            game.event_flag[164] = 12;
            GSD2.G2_SYS.Recruits = [19, 20, 21, 8, 9, 10, 11];
            run.StartStoryRoster();
            var battle = GSD2.BattleManager.Instance.battle_work;
            battle.pm_data = party.Take(6).Select((role, slot) => new GSD2.PM_DATA
            {
                chara_id = role,
                party_player_no = (byte)slot,
                dead_flg = (byte)(role is 19 or 20 or 21 ? 1 : 0)
            }).ToList();
            battle.player_kazu = 6;
            Gsd2StoryParty.CaptureCasualties();
            var raised = battle.pm_data[1];
            raised.hp = raised.disp_hp = 28;
            raised.dead_flg = 0;
            var survivor = battle.pm_data[4];
            survivor.hp = 17;
            var enemy = new GSD2.PM_DATA { chara_id = 19, party_player_no = 1, hp = 32 };
            battle.pm_data.Add(enemy);
            Gsd2StoryPartyRevivalGuard.Postfix(new());
            Require(raised.hp == 0 && raised.dead_flg == 1 && raised.disp_hp == 0 && raised.disp_dead_flg == 1 &&
                survivor.hp == 17 && enemy.hp == 32, "Revival protection missed a fallen actor or affected another actor.");
            Gsd2StoryPartyBattleExit.Prefix();
            foreach (var id in new[] { 19, 20, 21 }) game.chara_data.c_varia_dat[id].now_hp = 1;
            Gsd2StoryPartyBattleExit.Postfix();
            Require(party.Take(6).All(role => role > 0) && run.StoryRoster!.Lost.Count == 3 &&
                run.StoryRoster.Lost.All(role => game.chara_data.c_varia_dat[role].now_hp == 0),
                "Native end-of-battle healing restored a casualty or changed slots before results.");
            Gsd2StoryPartyBattleComplete.Postfix();
            foreach (var id in new[] { 9, 10, 11 })
                Require(Gsd2StoryParty.CanAdd(run, id) && GSD2.G2_SYS.G2_pamem_in(8, id, 1) is >= 0 and < 6,
                    "A living reserve could not take a vacated slot.");
            byte[] full = [1, 9, 10, 11, 8, 80, 85, 0];
            var names = Gsd2StoryParty.FallenNames();
            Require(party.SequenceEqual(full) && names.Length == 3 && run.StoryRoster!.Lost.All(role =>
                !Gsd2StoryParty.CanAdd(run, role) && !Gsd2StoryParty.CanRemove(role)),
                "Full party, guest or non-selectable Fallen roster failed.");

            // Preserve all native flags and positional constraints including a
            // coincidental 16,1 byte pair and the living Jowy membership test.
            byte[] form = [3, 164, 8, 4, 164, 16, 1, 36, 52, 2, 72, 73, 16, 1, 20, 16, 1, 80, 16, 1, 19, 16, 1, 21, 9, 1, 255, 254];
            var command = new byte[129];
            new byte[] { 33, 4, 80, 19, 20, 21 }.CopyTo(command, 9);
            var original = new GSD2.EVENT_WK { etyp = 1, eventForm = form, eventCom = command };
            var events = GSD2.MachiLoader.Scene("vb08", 4);
            void CheckPass()
            {
                var current = original;
                Gsd2StoryPartyGate.Prefix(events, ref current);
                Require(!ReferenceEquals(current, original) && current.eventForm.SequenceEqual(form.Take(12)
                    .Concat(form.Skip(15).Take(3)).Concat(form.Skip(24))) &&
                    original.eventForm.SequenceEqual(form) && ReferenceEquals(current.eventCom, original.eventCom),
                    "A pass gate modified the original, a flag, coordinate, living actor or command.");
                events.coml[0] = new() { cmdIdx = 10, command = command.ToList() };
                int result = -1;
                Require(!Gsd2StoryPartyScene.Prefix(events, 0, 0, ref result) && result == 0 &&
                    events.coml[0].compos == 1 && events.coml[0].cmdIdx == 9 && events.pnin == 8 &&
                    events.ehuman.Skip(1).Take(5).Select(actor => (int)actor.fpno).SequenceEqual([80, 19, 20, 21, 85]) &&
                    events.ehuman.Skip(2).Take(3).All(actor => Equals(actor.opd, run.MapDisplayId(actor.fpno))) &&
                    Gsd2StoryPartyScene.Prefix(events, 0, 0, ref result), "Scene cast, projected donor, anchor or native motion handoff failed.");
                Gsd2StoryPartyBattleEntry.Prefix();
                GSD2.BattleManager.Instance.BattleCharaInit();
                Require(battle.player_kazu == 6 && GSD2.BattleManager.Instance.TotalCount == 8 &&
                    battle.pm_data.Select(actor => actor.chara_id).SequenceEqual(full.Take(6)),
                    "Scene-only actors or an escort entered the battle counts.");
                Require(game.party_data.party_cha_no.SequenceEqual(full) && game.event_flag[164] == 12 &&
                    Gsd2StoryParty.FallenNames().SequenceEqual(names), "A scene or battle displaced a fighter or guest, changed flags or revived a casualty.");
            }
            CheckPass();
            run.SaveStory("s2-six-guest");
            run.ResetStoryRoster();
            game.party_data.party_cha_no = full.ToList();
            run.LoadStory("s2-six-guest");
            CheckPass();

            void ExpectNative(string reason)
            {
                var current = original;
                events.coml[0] = new() { cmdIdx = 10, command = command.ToList() };
                int result = -1;
                Gsd2StoryPartyGate.Prefix(events, ref current);
                Require(ReferenceEquals(current, original) && Gsd2StoryPartyScene.Prefix(events, 0, 0, ref result) &&
                    result == -1 && events.coml[0].compos == 0 && game.party_data.party_cha_no.SequenceEqual(full), reason);
            }
            var controller = events.mcon;
            events.mcon = null;
            ExpectNative("A missing map controller changed a story gate.");
            events.mcon = new() { ano = 99, vno = 99, mno = 4 };
            ExpectNative("A failed town lookup interrupted native event processing.");
            events.mcon = controller;
            events.mno = 7;
            ExpectNative("A neighboring scene inherited a membership or cast exception.");
            events.mno = 4;
            Gsd2Graphics.Unavailable = 20;
            ExpectNative("An unprepared graphic allowed a partial scene override.");
            Gsd2Graphics.Unavailable = 0;
            game.event_flag[164] |= 64;
            game.event_flag[4] = 1;
            ExpectNative("Dismissed performers were staged on the return journey.");
            game.event_flag[4] = 0;
            run.ResetStoryRoster();
            ExpectNative("Ordinary Shuffle acquired a scene override.");
            CheckLaterScenes(run);
            Console.WriteLine("S2 Fallen passed six living, three losses, Jowy, guest Apple, pass gate, staging, battle entry, reload and inactive guards.");
        }
        finally
        {
            Gsd2Graphics.Unavailable = 0;
            GSD2.OldSrcBase.game_work = oldGame;
            GSD2.G2_SYS.Recruits = oldRecruits;
        }
    }

    private static void CheckLaterScenes(Gsd2Runtime run)
    {
        var game = GSD2.OldSrcBase.game_work;
        byte[] full = [1, 9, 10, 11, 8, 80, 85, 124];
        game.party_data.party_cha_no = full.ToList();
        run.StartStoryRoster();
        foreach (int role in new[] { 3, 45, 36, 18, 37, 38 })
        {
            run.StoryRoster!.Register(role);
            run.StoryRoster.Lose(role);
        }

        // An immediate post-battle actor setup must advance past the cast
        // instead of resuming opcode 33's multi-frame animation.
        var after = GSD2.MachiLoader.Scene("vg15", 4, town: 3);
        byte[] arrival = new byte[76];
        new byte[] { 46, 63, 3, 3, 45, 36, 2 }.CopyTo(arrival, 0);
        after.coml[0] = new() { cmdIdx = 2, command = arrival.ToList() };
        int result = -1;
        Require(Gsd2StoryPartyScene.Prefix(after, 0, 0, ref result) &&
            !Gsd2StoryPartyInitialScene.Prefix(after, 0) && after.coml[0].cmdIdx == 6 &&
            after.coml[0].compos == 0 && after.ehuman.Skip(1).Take(3).Select(actor => (int)actor.fpno).SequenceEqual([3, 45, 36]) &&
            Gsd2StoryPartyInitialScene.Prefix(after, 0), "The post-battle arrival replayed or advanced to the wrong command.");

        // Two commands have the same room, length and offset. Respect the
        // captain the script has already chosen. Do not pick a replacement.
        var boat = GSD2.MachiLoader.Scene("vk22", 0, town: 4);
        var dock = GSD2.MachiLoader.Scene("vk10", 0, 10, 9);
        int lookups = GSD2.MachiLoader.Lookups;
        var unrelated = new GSD2.EVENT_WK { etyp = 1, eventForm = [255, 254], eventCom = new byte[190] };
        var unchanged = unrelated;
        Gsd2StoryPartyGate.Prefix(dock, ref unchanged);
        Require(ReferenceEquals(unchanged, unrelated) && GSD2.MachiLoader.Lookups == lookups,
            "A same-size dock command with a different opcode accessed the map or changed an event.");
        foreach (byte id in new byte[] { 37, 38, 18 })
        {
            byte[] command = new byte[48];
            new byte[] { 33, 1, id }.CopyTo(command, 8);
            Require(Gsd2StoryScene.Find(dock, command) == null, "A post-choice command matched the pre-choice dock.");
            boat.coml[0] = new() { cmdIdx = 9, command = command.ToList() };
            bool native = Gsd2StoryPartyScene.Prefix(boat, 0, 0, ref result);
            Require(id == 18 ? native : !native && boat.ehuman[1].fpno == id, "Captain branches or an unknown cast were conflated.");
        }

        var overlay = GSD2.MachiLoader.Scene("ve07", 1, town: 5);
        byte[] form = [3, 174, 32, 4, 174, 64, 4, 175, 1, 1, 158, 162, 2, 140, 141, 9, 1, 16, 1, 18, 16, 1, 124, 255, 254];
        byte[] choice = new byte[385];
        new byte[] { 9, 174, 64, 9, 175, 1 }.CopyTo(choice, 363);
        var original = new GSD2.EVENT_WK { etyp = 1, eventForm = form, eventCom = choice };
        var gate = original;
        Gsd2StoryPartyGate.Prefix(overlay, ref gate);
        Require(gate.eventForm.SequenceEqual(form.Take(17).Concat(form.Skip(20))) &&
            original.eventForm.SequenceEqual(form) && ReferenceEquals(gate.eventCom, original.eventCom),
            "The overlay lost Pilika's presence requirement or a native outcome.");
        gate = original;
        original.eventCom[363] = 8;
        Gsd2StoryPartyGate.Prefix(overlay, ref gate);
        Require(ReferenceEquals(gate, original), "An unrecognized overlay received a gate exception.");
        original.eventCom[363] = 9;
        run.ResetStoryRoster();
        after.coml[0].cmdIdx = 2;
        Gsd2StoryPartyGate.Prefix(overlay, ref gate);
        Require(ReferenceEquals(gate, original) && Gsd2StoryPartyInitialScene.Prefix(after, 0) &&
            game.party_data.party_cha_no.SequenceEqual(full), "Disabled Permanent Death changed a gate, cast or escort.");
        CheckCaptainReturn(run);
    }

    private static void CheckProjectedActor(Gsd2Runtime run, GSD2.EVENTCON scene, int anchor, int role)
    {
        var actor = scene.ehuman[anchor];
        int donor = run.MapDisplayId(role);
        Require(actor.SourceSlot == -1 && actor.Anchor == anchor && actor.otyp == 1 && actor.disp == 0 &&
            actor.InitialRole == role && actor.fpno == role && Equals(actor.InitialField, donor) &&
            Equals(actor.opd, donor), $"Scene actor {role} borrowed a party slot or initialized with the wrong art. Expected {donor}, got {actor.InitialField}.");
    }

    private static void CheckCaptainReturn(Gsd2Runtime run)
    {
        var game = GSD2.OldSrcBase.game_work;
        var events = GSD2.MachiLoader.Scene("vk10", 0, 10, 9);
        byte[] form = [3, 113, 64, 4, 113, 128, 1, 10, 14, 2, 10, 20, 16, 1, 37, 255, 254];
        var command = new byte[141];
        new byte[] { 33, 1, 37 }.CopyTo(command, 11);
        new byte[] { 62, 0, 37, 112, 6, 1, 2, 37, 0, 88, 0, 70, 0, 0, 36, 4 }.CopyTo(command, 88);
        new byte[] { 70, 0, 0 }.CopyTo(command, 113);
        new byte[] { 9, 113, 128, 255, 254 }.CopyTo(command, 132);
        var original = new GSD2.EVENT_WK { etyp = 1, eventForm = form, eventCom = command };
        var party = game.party_data.party_cha_no = [1, 0, 0, 0, 0, 0, 0, 0];
        var flags = game.event_flag;
        flags[113] = 112;
        game.chara_data.c_varia_dat[37].now_hp = game.chara_data.c_varia_dat[38].now_hp = 0;
        void Native(string reason)
        {
            var candidate = original;
            Gsd2StoryPartyGate.Prefix(events, ref candidate);
            Require(ReferenceEquals(candidate, original), reason);
        }
        Native("Permanent Death off acquired a captain.");
        foreach (int role in new[] { 37, 38 })
        {
            run.StartStoryRoster();
            Native("Ordinary KO enabled the captain fallback.");
            run.StoryRoster!.Register(role);
            run.StoryRoster.Lose(role);
            Native("A living captain in reserve was bypassed.");
        }
        run.StoryRoster!.Register(37);
        run.StoryRoster.Lose(37);
        run.SaveStory("two-fallen-captains");
        run.ResetStoryRoster();
        run.LoadStory("two-fallen-captains");
        Gsd2Graphics.Unavailable = 37;
        Native("A missing story sprite admitted a scene.");
        Gsd2Graphics.Unavailable = 0;
        foreach (var index in new[] { 113, 114, 148 })
        {
            var before = flags[index];
            flags[index] = index == 114 ? (byte)1 : (byte)128;
            Native("An already completed captain branch repeated.");
            flags[index] = before;
        }
        original.eventForm[7]++;
        Native("A different trigger zone was accepted.");
        original.eventForm[7]--;
        foreach (int i in new[] { 13, 90, 95, 97, 99, 134 })
        {
            original.eventCom[i]++;
            Native("An unrecognized dock command was accepted.");
            original.eventCom[i]--;
        }
        party[6] = 37;
        Native("Existing captain membership was bypassed.");
        party[6] = 85;
        party[7] = 124;
        Native("Unrelated full Convoy would lose an escort.");

        foreach (byte[] slots in new byte[][] {
            [1, 0, 0, 0, 0, 0, 0, 0], [1, 16, 18, 19, 20, 21, 85, 0], [1, 16, 18, 19, 20, 21, 88, 124] })
        {
            game.party_data.party_cha_no = slots.ToList();
            var candidate = original;
            Gsd2StoryPartyGate.Prefix(events, ref candidate);
            Require(!ReferenceEquals(candidate, original) && candidate.eventForm.SequenceEqual(form.Take(12).Concat(form.Skip(15))) &&
                original.eventForm.SequenceEqual(form) && ReferenceEquals(original.eventCom, candidate.eventCom),
                "A dock scene dropped a flag or position requirement.");
            events.coml[0] = new() { cmdIdx = 12, command = original.eventCom };
            int result = -1;
            Require(!Gsd2StoryPartyScene.Prefix(events, 0, 0, ref result) && result == 0 &&
                events.ehuman[1].fpno == 37 && Equals(events.ehuman[1].opd, run.MapDisplayId(37)) &&
                events.coml[0].compos == 1 && events.coml[0].cmdIdx == 11 &&
                Gsd2StoryPartyScene.Prefix(events, 0, 0, ref result), "Captain staging did not hand back native motion.");
            CheckProjectedActor(run, events, 1, 37);
            byte[] join = slots.Contains((byte)88) ? [] : [112, 4, 1, 1, 88, 0, 70, 0, 0];
            Require(events.coml[0].command.SequenceEqual(command.Take(91).Concat(join).Concat(command.Skip(102))) &&
                original.eventCom.SequenceEqual(command), "The scene rejoined a casualty, lost Fitcher or modified the shared script.");
            Gsd2StoryPartyBattleEntry.Prefix();
            GSD2.BattleManager.Instance.BattleCharaInit();
            Require(game.party_data.party_cha_no.SequenceEqual(slots) && flags[113] == 112 && flags[148] == 0 &&
                GSD2.BattleManager.Instance.battle_work.player_kazu == slots.Take(6).Count(id => id != 0) &&
                new[] { 37, 38 }.All(id => run.StoryRoster!.Lost.Contains(id) && !Gsd2StoryParty.CanAdd(run, id) &&
                    game.chara_data.c_varia_dat[id].now_hp == 0), "Scene-only captain affected progression, escort or battle.");
        }
        Require(run.MapDisplayId(37) == 57 && run.MapDisplayId(38) == 11, "Captain seed controls changed.");
        foreach (byte role in new byte[] { 37, 38 })
        {
            foreach (bool arrival in new[] { false, true })
            {
                game.party_data.party_cha_no = [16, 1, 18, 19, 20, 21, 85, 88];
                var before = game.party_data.party_cha_no.ToArray();
                var scene = GSD2.MachiLoader.Scene(arrival ? "vh02" : "vk22", 0);
                byte[] stage = new byte[arrival ? (role == 37 ? 112 : 103) : 48];
                byte[] prefix = arrival ? [33, 2, 88, role] : [33, 1, role];
                prefix.CopyTo(stage, 8);
                scene.coml[0] = new() { cmdIdx = 9, command = stage };
                int result = -1;
                Require(!Gsd2StoryPartyScene.Prefix(scene, 0, 0, ref result), "Lost the captain on the voyage.");
                CheckProjectedActor(run, scene, arrival ? 2 : 1, role);
                Require(scene.ehuman.Skip(1).Take(7).Any(h => h.fpno == 88 && h.SourceSlot == 7) &&
                    scene.ehuman.Skip(1).Take(7).Any(h => h.fpno == 85 && h.SourceSlot == 6) &&
                    scene.ehuman.Skip(1).All(h => h.SourceSlot != 1) && game.party_data.party_cha_no.SequenceEqual(before),
                    "Fitcher, the other escort or the hero was replaced.");
            }
        }
        run.ResetStoryRoster();
        Console.WriteLine("S2 both-fallen captain passed selection guards, scene-only role, native Fitcher request, battle and reload.");
        Console.WriteLine("S2 captain actors initialized with donor artwork in the hall, crossing and arrival. Living escorts retained native slots.");
    }

    private static void CheckJourneys(Gsd2Runtime run)
    {
        var previous = GSD2.OldSrcBase.game_work;
        var previousSystem = GSD2.OldSrcBase.sys_work;
        var recruits = GSD2.G2_SYS.Recruits;
        try
        {
            GSD2.OldSrcBase.sys_work = new();
            GSD2.G2_SYS.Recruits = [19, 20, 21, 22, 28, 7];
            foreach (var (offset, start, release, finish, party) in new (int, int, int, int, byte[])[]
            {
                (162, 2, 162, 4, [28, 22]),
                (164, 4, 4, 1, [19, 20, 21])
            })
            {
                var game = GSD2.OldSrcBase.game_work = new();
                var slots = game.party_data.party_cha_no = [1, 0, 0, 0, 7, 0, 9, 0];
                for (int slot = 0; slot < party.Length; slot++) slots[slot + 1] = party[slot];
                var other = offset == 162 ? 19 : 28;
                run.StartStoryRoster();
                for (int bits = 0; bits < 256; bits++)
                {
                    game.event_flag[offset] = (byte)bits;
                    bool protectedNow = (bits & start) != 0 && (offset != release || (bits & finish) == 0);
                    Require(party.All(id => Gsd2StoryParty.CanRemove(id) != protectedNow) &&
                        Gsd2StoryParty.CanRemove(other) && Gsd2StoryParty.CanRemove(7),
                        "A quest protected the wrong role or flag combination.");
                }
                game.event_flag[offset] = (byte)(start | 0x80);
                var original = game.event_flag.ToArray();
                var battle = GSD2.BattleManager.Instance.battle_work;
                battle.pm_data = slots.Take(6).Select((role, index) =>
                    new GSD2.PM_DATA { chara_id = role, party_player_no = (byte)index, dead_flg = (byte)(role == 1 ? 0 : 1) })
                    .Where(actor => actor.chara_id != 0).ToList();
                battle.player_kazu = battle.pm_data.Count;
                Gsd2StoryParty.CaptureCasualties();
                Gsd2StoryParty.RemoveFallen();
                Require(!slots.Contains((byte)7) && slots[6] == 9 && party.All(id => !slots.Contains(id) &&
                    game.chara_data.c_varia_dat[id].now_hp == 0 && run.StoryRoster!.Lost.Contains(id)),
                    "Trip cleanup blocked a combat slot or changed Convoy.");
                string identity = "quest-return-" + offset;
                run.SaveStory(identity);
                run.ResetStoryRoster();
                Require(party.All(id => Gsd2StoryParty.CanRemove(id)), "Ordinary Shuffle inherited the trip restriction.");
                run.LoadStory(identity);
                // A legacy save can still have its zero-HP story stand-ins.
                foreach (var id in party)
                {
                    GSD2.G2_SYS.G2_pamem_in(8, id, 0);
                    game.chara_data.c_varia_dat[id].now_hp = 40;
                }
                slots[5] = 5;
                game.chara_data.c_varia_dat[5].now_hp = 0;
                Gsd2StoryParty.RemoveFallen();
                Require(slots[5] == 5 && !run.StoryRoster!.Lost.Contains(5) &&
                    party.All(id => !slots.Contains(id) && game.chara_data.c_varia_dat[id].now_hp == 0 &&
                    !Gsd2StoryParty.CanAdd(run, id)) && game.event_flag.SequenceEqual(original),
                    "Reload or a scripted heal changed a journey's flags, roster, or casualty state.");
                if (offset == 164)
                {
                    game.event_flag[4] = 1;
                    Gsd2StoryParty.RemoveFallen();
                    Require(party.All(id => Gsd2StoryParty.RequiredForJourney(id)), "The reused prologue bit ended a trip before the pass battle.");
                    game.event_flag[4] = 0;
                    game.event_flag[164] |= 64;
                    Gsd2StoryParty.RemoveFallen();
                    Require(party.All(id => Gsd2StoryParty.RequiredForJourney(id)), "The pass victory removed the performers before the Kyaro entrance.");
                }
                game.event_flag[release] |= (byte)finish;
                Gsd2StoryParty.RemoveFallen();
                Require(party.All(id => !slots.Contains(id) && !Gsd2StoryParty.CanAdd(run, id) && run.StoryRoster!.Lost.Contains(id))
                    && slots[0] == 1 && slots[6] == 9, "Quest completion left a casualty eligible or modified the convoy.");
            }
            Console.WriteLine("S2 story journeys passed for Gengen, Tuta and the three performers, including loss, trip flags, reload, transit and release.");
        }
        finally
        {
            GSD2.OldSrcBase.game_work = previous;
            GSD2.OldSrcBase.sys_work = previousSystem;
            GSD2.G2_SYS.Recruits = recruits;
        }
    }
}

namespace UnityEngine.InputSystem
{
    public class Key { public bool wasPressedThisFrame; }
    public class Keyboard { public static Keyboard? current; public Key rKey = new(); }
}
namespace UnityEngine
{
    public struct Rect(float x, float y, float width, float height)
    {
        public float x = x, y = y, width = width, height = height;
    }
    public struct Color { public Color(float r, float g, float b, float a) { } public static Color white => new(); }
    public static class Time { public static int frameCount = 26; public static double realtimeSinceStartupAsDouble; }
    public static class Screen { public static int width => 1280; public static int height => 720; }
    public static class Texture2D { public static object whiteTexture => new(); }
    public static class GUIContent { public static string Temp(string text) => text; }
    public class GUIStyle
    {
        public int fontSize;
        public bool wordWrap;
        public class State { public Color textColor; }
        public State normal = new();
        public float CalcHeight(string text, int width) => 20;
    }
    public static class GUI
    {
        public static Color color;
        public static void DrawTexture(Rect box, object texture) { }
        public static void Label(Rect box, string text, GUIStyle style) { }
    }
}
