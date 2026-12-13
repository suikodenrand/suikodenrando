extern alias GSD1;

using System;
using System.IO;
using SuikodenRandomizer.Core.Discovery;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal static string BindingDirectory => Path.Combine(AvatarRuntime.Folder, "toran-discovery-v2");
    internal static ToranCampaign? Current => AvatarRuntime.Current is { IsAdmitted: true } runtime ? runtime.Discovery : null;
    internal AvatarRuntime Runtime { get; }
    internal ToranDiscoveryBoss Boss { get; } = new();
    internal ToranDiscoveryPlan Plan { get; }
    internal ToranWorldSites.RecruitSite[] RecruitSites { get; }
    internal ToranWorldSites.Keeper[] KeeperSites { get; }
    internal ToranWorldSites.Local[] LocalSites { get; }
    internal int Mask { get; private set; }
    internal Session? Liberation { get; set; }
    internal void PreflightLiberation()
    {
        if (Liberation is not null) LiberationChests.Update(this);
    }
    private bool _guardian;
    internal bool BossDefeated => Liberation?.Has("toran") ?? _guardian;
    internal string RuinsGuardian => Options.ShuffleBosses ? "guardian of the Toran ruins" : "Zombie Dragon";
    internal bool AwaitingStart { get; private set; }
    private ToranAirshipBerth _berth;
    internal bool HasTravelKey(string item)
    {
        if (!Seals.TravelKeys.TryGetValue(item, out var chest)) return true;
        var flags = GSD1.OldSrcBase.game_work?.tmpEventFlagS;
        return flags != null && chest.FlagIndex < flags.Count && (flags[chest.FlagIndex] & chest.FlagMask) != 0;
    }
    internal bool HasBoat => Liberation?.CheckGate("ferry").Allowed ?? (HasTravelKey(SealJourney.Pass) && HasTravelKey(SealJourney.Boat));
    internal ToranAirshipBerth? ParkedAirship => Liberation is { AirshipAvailable: false } ||
        Seals.Travel == SealTravel.Progressive && (!HasBoat || !HasTravelKey(SealJourney.Flight)) ? null : _berth;
    internal EscapeTalismanState? Talisman { get; set; }
    internal bool TalismanRestoring { get; set; }
    internal EscapeRegion TalismanRegion { get; set; }
    internal bool IslandFieldEntry { get; set; }
    internal (int X, int Y)? FlightPosition { get; set; }
    internal bool HasAirship => ParkedAirship.HasValue;
    private bool _newGame;

    internal ToranCampaign(AvatarRuntime runtime, bool newGame, int mask = 0, bool won = false, ToranAirshipBerth? berth = null,
        int sealProgress = 0, bool originalChests = false, SealTravel travel = SealTravel.Legacy, EscapeTalismanState? talisman = null,
        ToranDiscoveryPlan.FortressProgress fortress = default)
    {
        Runtime = runtime;
        ToranDialogueText.LoadProfile(BepInEx.Paths.BepInExRootPath, message => runtime.Trace(message));
        Plan = ToranDiscoveryPlan.Create(runtime.Profile.Seed);
        Talisman = newGame && !ToranOpenWorldConfiguration.IsLiberation ? new EscapeTalismanState(widePlacement: true) : talisman;
        TalismanRestoring = !newGame;
        bool newSevenSeals = newGame && !ToranOpenWorldConfiguration.IsLiberation;
        Seals = new LiberationSealPlan(runtime.Profile.Seed, originalChests,
            newSevenSeals ? ToranOpenWorldConfiguration.Travel : travel, Talisman != null, newSevenSeals || fortress.Layout, Talisman?.WidePlacement == true);
        RecruitSites = ToranWorldSites.PlanRecruits(runtime.Profile.Seed, Seals.FortressLayout);
        FortressDefeated = fortress.Defeated;
        if (fortress.Layout && Seals.FortressSeal is > 0 and var stars &&
            fortress.Defeated != LiberationSealPlan.Has(sealProgress, stars))
            throw new InvalidDataException("The saved fortress victory and seal disagree.");
        if (newGame && ToranOpenWorldConfiguration.IsLiberation)
        {
            Liberation = new Session(LiberationGenerator.Create(runtime.Profile.Seed,
                ToranOpenWorldConfiguration.Opening, ToranOpenWorldConfiguration.Flight), Guid.NewGuid().ToString("N"),
                ToranOpenWorldConfiguration.PannuEnabled);
            Runtime.Trace("LIBERATION " + Liberation.Data.Fingerprint + " new campaign " + Liberation.CampaignId);
        }
        KeeperSites = ToranOpenWorldConfiguration.IsLiberation ? Array.Empty<ToranWorldSites.Keeper>()
            : ToranWorldSites.PlanKeepers(runtime.Profile.Seed, Seals, RecruitSites);
        LocalSites = ToranWorldSites.PlanLocals(runtime.Profile.Seed, Seals, RecruitSites, KeeperSites);
        _sealProgress = sealProgress;
        Mask = mask;
        _guardian = won;
        _berth = berth ?? (Seals.Travel == SealTravel.Progressive ? new ToranAirshipBerth(1, 68, 32)
            : Liberation?.Data.Flight == "earned" ? new ToranAirshipBerth(5, 64, 38)
            : Liberation?.Data.Start == "toran" ? new ToranAirshipBerth(1, 68, 32) : ToranAirshipBerths.Gregminster);
        _newGame = newGame;
        Runtime.Trace("TORAN DISCOVERY " + (newGame ? "armed" : "restored") + " seed=" + runtime.Profile.Seed + " checks=" + mask + " won=" + won);
    }

    internal void BeforeInit(int step)
    {
        if (!_newGame || GSD1.ChapterManager.GetGameStepSeq(step) != 0) return;
        _newGame = false;
        var game = GSD1.OldSrcBase.game_work ?? throw new InvalidOperationException("Fresh game state unavailable.");
        ToranSurveyCampaign.PrepareStartingParty(game, openWorld: true);
        ToranDiscoveryWorld.SetStartingParty(this, game, Runtime.Profile.GetOpenWorldStartingRoles());
        SyncSoulEater(game);
        ToranDiscoveryWorld.SetStart(game.party_data, Liberation?.Data.Start == "toran");
        AwaitingStart = true;
        Runtime.Trace("TORAN DISCOVERY prepared opening " + (Liberation?.Data.Start ?? "Gregminster fountain") + ".");
    }

    internal void ConfirmStart()
    {
        if (!AwaitingStart) return;
        AwaitingStart = false;
        Runtime.Trace("TORAN DISCOVERY first native Gregminster fountain spawn confirmed.");
    }

    internal void Save(string identity)
    {
        if (_newGame || AwaitingStart) throw new InvalidOperationException("The Gregminster start is still initializing.");
        bool flying = ToranDiscoveryAirship.IsFlying(this);
        bool islandFieldEntry = !flying && IslandFieldEntry && Liberation is null &&
            GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0, area_no: 0, vil_no: 3 };
        Plan.Store(BindingDirectory, identity, Runtime.Profile.Fingerprint, Mask, BossDefeated,
            flying, _berth, _sealProgress, Seals.OriginalChests, flying ? FlightPosition : null, Liberation is not null, Seals.Travel,
            islandFieldEntry: islandFieldEntry, sonyaDefeated: Boss.SonyaDefeated, talisman: Talisman,
            fortress: new(Seals.FortressLayout, FortressDefeated));
    }

    internal void Credit(int check)
    {
        if ((uint)check >= 10 || ToranDiscoveryPlan.Has(Mask, check)) return;
        Mask |= 1 << check;
        Runtime.Trace("TORAN DISCOVERY native check=" + check + " checks=" + Mask);
    }

    internal void ParkAirship(ToranAirshipBerth berth)
    {
        if (!HasAirship || !ToranLandingTerrain.IsOpenAt(berth.Area, berth.X, berth.Y))
            throw new InvalidOperationException("Cannot park the airship on this terrain.");
        _berth = berth;
        FlightPosition = null;
    }

    internal void CompleteBoss()
    {
        if (BossDefeated) return;
        _guardian = true;
        Notify($"The {RuinsGuardian} has fallen. You have cleared the Toran ruins!");
        Runtime.Trace("TORAN DISCOVERY VICTORY seed=" + Runtime.Profile.Seed + " checks=" + Mask);
    }
}
