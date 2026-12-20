using SuikodenRandomizer.Unified;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed partial class AvatarRuntime
    {
        internal string? EvidenceId { get; private set; }
        partial void OpenRun(bool loading) => EvidenceId = RunRecorder.Open(1, loading);
        partial void EndRun() { RunRecorder.End(EvidenceId); EvidenceId = null; }
        partial void RecordRunFailure() => RunRecorder.Failed(EvidenceId);
        partial void IdentifyRun()
        {
            if (_fixedProfile != null) RunRecorder.Identify(EvidenceId, "Fixed roster", _fixedSeed);
            else if (State.Profile is { } profile)
                RunRecorder.Identify(EvidenceId, profile.IsOpenWorld ? "Seven Seals" : "Shuffle", profile.Seed);
        }
        partial void CaptureRunSettings()
        {
            if (_fixedProfile == null && State.Profile == null) return;
            bool chests = AvatarPlugin.ConfiguredTreasureEnabled && TreasureProfile != null;
            RunRecorder.Settings(EvidenceId, CampaignRules,
                $", hero={State.Profile?.IncludesTir == true}, chests={chests}" +
                (Discovery is { } world ? $", travel={world.Seals.Travel}, map={ToranOpenWorldConfiguration.FlightMap}" : ""));
        }
    }
}

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed partial class Gsd2Runtime
    {
        internal string? EvidenceId { get; private set; }
        partial void OpenRun(bool loading) => EvidenceId = RunRecorder.Open(2, loading);
        partial void EndRun() { RunRecorder.End(EvidenceId); EvidenceId = null; }
        partial void RecordRunFailure() => RunRecorder.Failed(EvidenceId);
        partial void IdentifyRun()
        {
            if (Profile != null) RunRecorder.Identify(EvidenceId, Profile.Mode, CampaignSeed);
        }
        partial void CaptureRunSettings()
        {
            if (Profile != null) RunRecorder.Settings(EvidenceId, CampaignRules,
                $", hero={Profile.IncludesProtagonist}, chests={ShuffleStoryChests}, start={ActiveStartPoint}");
        }
    }
}
