using System.IO;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Unified;
using SuikodenRandomizer.AvatarPlugin;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed partial class AvatarRuntime
    {
        internal StoryRuneSelection StoryRunes { get; private set; } = new(1);
        private static bool RequiresLossRecord => ProfileSaveDirectory.Profile is "s1/PermanentDeath" or "s1/Nuzlocke";
        private void BindRuneSlot()
        {
            var state = State;
            StoryRunes = new(1, state.EquippedRune, id => state.EquippedRune = id);
        }
        private StoryRandomizerRules _storyRules = StoryRandomizerRules.Original;
        internal OpenWorldOptions CampaignRules => Discovery?.Options ?? _storyRules.Options;
        internal string CampaignSeed => _fixedProfile is null ? Profile.Seed : _fixedSeed;
        private static bool StoryPlayer => !ToranPrivateSlots.DiscoveryPlayer && !ToranPrivateSlots.PrivatePlayer;
        private void ResetStoryRules() { _storyRules = StoryRandomizerRules.Original; ResetStoryRoster(); }
        partial void BeginStoryRules()
        {
            BindRuneSlot();
            if (!StoryPlayer) return;
            _storyRules = AvatarPlugin.StoryRules.ForParty(_fixedProfile is null && !Profile.IncludesTir, _fixedProfile is null);
            if (RequiresLossRecord && !_storyRules.PermanentLosses)
                throw new InvalidDataException("This profile requires Permanent Death. Apply your settings in the launcher and try again.");
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) StartStoryRoster();
        }
        partial void RestoreStoryRules(string identity)
        {
            BindRuneSlot();
            if (!StoryPlayer) return;
            _storyRules = StoryRandomizerRules.Load(Folder, identity, CampaignFingerprint, CampaignSeed, RequiresLossRecord);
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) LoadStoryRoster(identity);
        }
        partial void SaveStoryRules(string identity)
        {
            if (!StoryPlayer) return;
            _storyRules.Store(Folder, identity, CampaignFingerprint, CampaignSeed);
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) SaveStoryRoster(identity);
        }
        static partial void RequireNoOrphanedStoryRules(string identity)
        {
            if (StoryPlayer) StoryRandomizerRules.RequireUnbound(Folder, identity, RequiresLossRecord);
        }
    }
}

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed partial class Gsd2Runtime
    {
        internal StoryRuneSelection StoryRunes { get; private set; } = new(2);
        private static bool RequiresLossRecord => ProfileSaveDirectory.Profile is "s2/PermanentDeath" or "s2/Nuzlocke";
        private void BindRuneSlot()
        {
            StoryRunes = new(2, EquippedRune, id => EquippedRune = id);
        }
        private StoryRandomizerRules _storyRules = StoryRandomizerRules.Original;
        internal OpenWorldOptions CampaignRules => _storyRules.Options;
        internal bool ShuffleStoryChests => _storyRules.ShuffleChests;
        internal string CampaignSeed => Profile.Seed;
        private static string RulesFolder(string identity) => Path.GetDirectoryName(BindingPath(identity))!;
        partial void ResetStoryRules() { _storyRules = StoryRandomizerRules.Original; ResetStoryRoster(); }
        partial void BeginStoryRules()
        {
            BindRuneSlot();
            ResetStoryRules();
            bool shuffle = Profile.Mode == "Shuffle";
            _storyRules = Gsd2Plugin.StoryRules.ForParty(shuffle && !Profile.IncludesProtagonist, shuffle);
            if (RequiresLossRecord && !_storyRules.PermanentLosses)
                throw new InvalidDataException("This profile requires Permanent Death. Apply your settings in the launcher and try again.");
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) StartStoryRoster();
        }
        partial void RestoreStoryRules(string identity)
        {
            BindRuneSlot();
            _storyRules = StoryRandomizerRules.Load(RulesFolder(identity), identity, Profile.Fingerprint, Profile.Seed, RequiresLossRecord);
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) LoadStoryRoster(identity);
        }
        partial void SaveStoryRules(string identity)
        {
            _storyRules.Store(RulesFolder(identity), identity, Profile.Fingerprint, Profile.Seed);
            if (CampaignRules.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke) SaveStoryRoster(identity);
        }
        static partial void RequireNoOrphanedStoryRules(string identity)
        {
            StoryRandomizerRules.RequireUnbound(RulesFolder(identity), identity, RequiresLossRecord);
        }
    }
}
