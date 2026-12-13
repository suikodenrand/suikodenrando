using System.IO;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class AvatarRuntime
{
    internal ToranOpenParty.PartySession? StoryRoster { get; private set; }
    private static string StoryRosterDirectory => Path.Combine(Folder, "story-rosters");
    private bool UsesStoryRoster => !ToranPrivateSlots.DiscoveryPlayer && !IsFixedRoster &&
        CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke;

    internal void ResetStoryRoster() => StoryRoster = null;

    internal void StartStoryRoster() => StoryRoster = UsesStoryRoster ? new(this, new ToranRosterRecord(), null) : null;

    internal void LoadStoryRoster(string identity)
    {
        StoryRoster = null;
        if (!UsesStoryRoster) return;
        var ledger = ToranRosterRecord.Read(StoryRosterDirectory, identity, Profile.Fingerprint)
            ?? throw new InvalidDataException("The permanent-loss record for this story save is missing.");
        StoryRoster = new(this, ledger, null);
    }

    internal void SaveStoryRoster(string identity) => StoryRoster?.Record.Write(StoryRosterDirectory, identity, Profile.Fingerprint);
}
