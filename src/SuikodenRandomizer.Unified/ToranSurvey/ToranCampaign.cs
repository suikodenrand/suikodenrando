extern alias GSD1;

using HarmonyLib;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using System;
using System.IO;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class AvatarRuntime
{
    internal ToranSurveyCampaign? Survey { get; private set; }
    internal ToranCampaign? Discovery { get; private set; }
    partial void ResetSurvey() { Discovery?.ReleaseSoulEater(); Survey = null; Discovery = null; ResetStoryRules(); }

    partial void ConfigureDiscoveryShuffle(ref AvatarShuffleProfile? profile)
    {
        if (AvatarPlugin.StartToranDiscovery && ToranPrivateSlots.DiscoveryPlayer)
            profile = AvatarShuffleProfile.CreateOpenWorld(AvatarPlugin.ConfiguredSeed, ToranOpenWorldConfiguration.NewGame.ShuffleRecruits);
    }

    partial void ArmSurvey()
    {
        if (AvatarPlugin.StartToranDiscovery)
        {
            if (!ToranPrivateSlots.DiscoveryPlayer || Profile.IncludesTir)
                throw new InvalidOperationException("Open World requires its own campaign profile with Tir retained.");
            if (ToranOpenWorldConfiguration.IsLiberation)
                throw new InvalidOperationException("Archived Liberation profiles require r37. Select Seven Seals in this launcher.");
            Discovery = new ToranCampaign(this, true) { Options = ToranOpenWorldConfiguration.NewGame };
            return;
        }
        if (AvatarPlugin.StartToranSurvey)
        {
            if (Profile.IncludesTir || TreasureProfile is not null)
                throw new InvalidOperationException("Toran Survey uses the normal shuffle with Tir retained and original chests.");
            Survey = new ToranSurveyCampaign(this, true);
        }
    }

    partial void RestoreSurvey(string identity, GSD1.SaveDataManager.SaveData save)
    {
        if (ToranPrivateSlots.DiscoveryPlayer)
        {
            var plan = ToranDiscoveryPlan.Create(Profile.Seed);
            var progress = plan.Load(ToranCampaign.BindingDirectory, identity, Profile.Fingerprint,
                out int sealProgress, out bool originalChests, out var flightPosition, out bool liberation, out var travel,
                out bool islandFieldEntry, out bool sonyaDefeated, out var talisman, out var fortress)
                ?? throw new InvalidDataException("This private save is missing its discovery progress.");
            if (liberation || ToranOpenWorldConfiguration.IsLiberation)
                throw new InvalidDataException("Select the matching Open World campaign before loading this save.");
            var session = liberation ? ToranLiberationNativeSave.Restore(identity, Profile.Seed) : null;
            if (session is not null && progress.Won != session.Has("toran"))
                throw new InvalidDataException("The saved Toran guardian and Liberation ledger disagree.");
            if (progress.Flying && session is { AirshipAvailable: false })
                throw new InvalidDataException("This Liberation save is in flight without an unlocked airship.");
            Discovery = new ToranCampaign(this, false, progress.Mask, progress.Won, progress.Berth, sealProgress, originalChests, travel, talisman, fortress)
            {
                Options = ToranOpenWorldRulesBinding.Load(ToranCampaign.BindingDirectory, identity, Profile,
                    ToranOpenWorldConfiguration.NewGame.MatchRecruitLevelsToTir),
                Liberation = session,
                FlightPosition = flightPosition,
                IslandFieldEntry = islandFieldEntry
            };
            if (session is not null) Discovery.PreflightLiberation();
            ToranOpenParty.Restore(Discovery, identity);
            Discovery.Boss.SonyaDefeated = sonyaDefeated;
            Discovery.Boss.RestoreChamber(Discovery, save);
            if (progress.Flying) ToranDiscoveryAirship.RestoreFlight(Discovery);
            return;
        }
        var stored = ToranSurveyPlan.Load(ToranSurveyCampaign.BindingDirectory, identity, Profile.Fingerprint);
        if (stored is { } snapshot)
            Survey = new ToranSurveyCampaign(this, false, snapshot.Mask, snapshot.Reported);
    }

    partial void SaveSurvey(string identity)
    {
        if (Discovery is { } run)
        {
            if (run.Liberation is { } session)
            {
                if (session.Pending) throw new InvalidOperationException("Wait for the Liberation interaction to finish.");
                var call = AvatarSaveCall.Current ?? throw new InvalidOperationException("No active Liberation save transaction.");
                call.OpenWorldSnapshot = identity;
            }
            ToranOpenWorldRulesBinding.Store(ToranCampaign.BindingDirectory, identity, Profile, run.Options);
            ToranOpenParty.Save(run, identity);
            run.Save(identity);
        }
        if (Survey is { } survey) survey.Save(identity);
    }

    partial void CheckUnboundSurveyLoad()
    {
        if (ToranPrivateSlots.DiscoveryPlayer)
            throw new InvalidDataException("This private save is missing its randomizer campaign binding.");
    }
}

internal sealed class ToranSurveyCampaign
{
    // Captured ordinary level-one HQ story state. Collection bytes start fresh.
    private static readonly (int Index, byte Value)[] FoundingFlags =
    {
        (0, 248), (1, 243), (2, 247), (3, 255), (4, 75), (5, 237), (6, 255),
        (7, 191), (8, 255), (9, 191), (10, 255), (11, 127), (12, 235), (20, 60),
        (24, 224), (29, 32), (35, 22), (37, 64), (39, 23), (46, 31), (47, 136)
    };
    private static readonly byte[] TirStats = { 67, 86, 67, 78, 69, 72 };
    internal static string BindingDirectory => Path.Combine(AvatarRuntime.Folder, "toran-survey-v1");
    internal static ToranSurveyCampaign? Current => AvatarRuntime.Current is { IsAdmitted: true } runtime ? runtime.Survey : null;
    internal readonly AvatarRuntime Runtime;
    internal readonly ToranSurveyPlan Plan;
    internal readonly ToranTravel Travel;
    internal int Mask { get; private set; }
    internal bool Reported { get; private set; }
    internal bool BoardOpen = true;
    internal string Message = "";
    private bool _armed, _awaitingSpawn, _prepareCompanions;

    internal ToranSurveyCampaign(AvatarRuntime runtime, bool newGame, int mask = 0, bool reported = false)
    {
        Runtime = runtime;
        Plan = ToranSurveyPlan.Create(runtime.Profile.Seed);
        Travel = new ToranTravel(this);
        _armed = newGame;
        Mask = mask;
        Reported = reported;
        Message = reported ? "Expedition complete." : "Choose Garan or Kaku for your first outing.";
        if (!newGame && !reported) Message = "Survey restored. Pick an expedition when ready.";
        Runtime.Trace("TORAN SURVEY " + (newGame ? "armed" : "restored") + "; seed=" + runtime.Profile.Seed + "; checks=" + mask);
    }

    internal void BeforeInit(int step)
    {
        if (!_armed || GSD1.ChapterManager.GetGameStepSeq(step) != 0) return;
        _armed = false;
        var game = GSD1.OldSrcBase.game_work ?? throw new InvalidOperationException("Fresh game state unavailable.");
        PrepareStartingParty(game);
        var party = game.party_data;
        party.area_no = 1;
        party.vil_no = 25;
        party.map_no = 0;
        party.x = 16;
        party.y = 43;
        party.field_village_flag = 0;
        party.party_ido_syudan = 0;
        _awaitingSpawn = _prepareCompanions = true;
        Runtime.Trace("TORAN SURVEY initialized level-1 HQ before native map reconstruction.");
    }

    internal static void PrepareStartingParty(GSD1.GAME_WORK game, bool openWorld = false)
    {
        ViktorStart.Apply(game, openWorld);
        var party = game.party_data;
        var tir = AvatarNativeData.FindBase(CombatCatalog.TirId);
        foreach (var (index, value) in FoundingFlags) game.tmpEventFlagS[index] = value;
        game.playerCName = "Toran";
        party.mochi_kin = 5000;
        if (openWorld)
        {
            GSD1.G_monsyo_h.calc_magic_point(tir);
            return;
        }
        foreach (int member in new[] { 27, 98, 99 }) game.member_flag[member] = 9;
        game.shiro_data.level = 1;
        tir.level = 18;
        tir.exp = 81;
        tir.hp = tir.max_hp = 199;
        tir.buki_data.level = 5;
        for (int i = 0; i < TirStats.Length; i++) tir.noryoku[i] = TirStats[i];
        GSD1.G_monsyo_h.calc_magic_point(tir);
    }

    internal void Spawn(int x, int y)
    {
        var p = GSD1.OldSrcBase.game_work.party_data;
        if (_awaitingSpawn)
        {
            if (p.area_no != 1 || p.vil_no != 25 || p.map_no != 0 || x != 16 || y != 43 || p.player_kazu != 3)
                throw new InvalidOperationException("First controllable map did not reconstruct the Toran HQ start.");
            _awaitingSpawn = false;
            Message = "Welcome to Toran. Choose Garan or Kaku.";
            Runtime.Trace("TORAN SURVEY native HQ spawn verified.");
        }
        Travel.Arrived(p);
    }

    internal void PrepareCompanions()
    {
        if (!_prepareCompanions || _awaitingSpawn || !Runtime.IsActive) return;
        if (PrepareFieldCompanions(Runtime)) _prepareCompanions = false;
    }

    internal static bool PrepareFieldCompanions(AvatarRuntime runtime)
    {
        foreach (int role in new[] { 2, 1 })
        {
            var fighter = runtime.ProxyFor(role)?.player_base;
            if (fighter is null || fighter.Pointer != AvatarNativeData.FindBase(role).Pointer) return false;
        }
        foreach (int role in new[] { 2, 1 })
        {
            var fighter = AvatarNativeData.FindBase(role);
            for (int level = fighter.level; level < 18; level++) GSD1.BattleBase.g1_level_up(fighter);
            GSD1.G_monsyo_h.calc_magic_point(fighter);
            fighter.hp = fighter.max_hp;
        }
        return true;
    }

    internal void Save(string identity)
    {
        PrepareCompanions();
        if (_armed || _awaitingSpawn || _prepareCompanions)
            throw new InvalidOperationException("Toran start is still initializing. Save again at the inn.");
        ToranSurveyPlan.Store(BindingDirectory, identity, Runtime.Profile.Fingerprint, Mask, Reported);
    }

    internal void Credit(int check)
    {
        if (!Plan.Admits(check, Mask) || ToranSurveyPlan.Has(Mask, check)) return;
        Mask |= 1 << check;
        Message = ToranTravel.RewardNames[check] + " completed.";
        if (check == Plan.ForestRecruit) Message += " Forest pass earned.";
        if (check == Plan.MountainRecruit) Message += " Mountain pass earned.";
        if (ToranSurveyPlan.CanReport(Mask, true) && !Reported) Message += " Report at Toran.";
        Runtime.Trace("TORAN SURVEY " + Message + " checks=" + Mask);
    }

    internal void Report()
    {
        var game = GSD1.OldSrcBase.game_work;
        var party = game.party_data;
        if (Reported) { Message = "Expedition complete."; return; }
        if (!ToranSurveyPlan.CanReport(Mask, party.area_no == 1 && party.vil_no == 25))
        {
            Message = "Complete one forest and one mountain activity, then report at Toran.";
            return;
        }
        // The castle name participates in the stock save identity, distinguishing a report
        // filed in the same second and location as an earlier pre-report save.
        game.playerCName = "New Toran";
        Reported = true;
        BoardOpen = true;
        Message = "Expedition complete! Toran has accepted your report.";
        Runtime.Trace("TORAN SURVEY VICTORY seed=" + Runtime.Profile.Seed + "; checks=" + Mask);
    }
}

[HarmonyPatch(typeof(GSD1.GameInit), "LoadPlayerData")]
internal static class ToranPlayerInitPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    internal static void Prefix(int __0)
    {
        if (ToranCampaign.Current is { } discovery)
        {
            try { discovery.BeforeInit(__0); }
            catch (Exception e) { discovery.Runtime.Fail("Discovery start failed: " + e.Message); }
            return;
        }
        if (ToranSurveyCampaign.Current is not { } survey) return;
        try { survey.BeforeInit(__0); }
        catch (Exception e) { survey.Runtime.Fail("Toran start failed: " + e.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.GameInit), "LoadMapData")]
internal static class ToranMapInitPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(int __0) => ToranPlayerInitPatch.Prefix(__0);
}

[HarmonyPatch(typeof(GSD1.Village_c), "InitPlayer")]
internal static class ToranSpawnPatch
{
    [HarmonyPostfix]
    private static void Postfix(int __0, int __1)
    {
        if (ToranSurveyCampaign.Current is not { } survey) return;
        try { survey.Spawn(__0, __1); }
        catch (Exception e) { survey.Runtime.Fail("Toran arrival failed: " + e.Message); }
    }
}
