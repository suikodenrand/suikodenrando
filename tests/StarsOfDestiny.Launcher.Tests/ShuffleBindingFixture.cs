using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SaveBindingEditor.Core;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using SuikodenRandomizer.Serialization;

internal static class ShuffleBindingFixture
{
    internal const string Seed = "f9f93352a2";
    private const string Build = BindingDocument.SupportedBuild;

    internal static string WriteBinding(CampaignProfile campaign, string id, bool? chests)
    {
        bool s1 = campaign.Game == 1;
        var profile = ShuffleProfiles.Create(s1 ? BindingGame.SuikodenI : BindingGame.SuikodenII, Seed, true);
        string root = Path.Combine(campaign.Config, "SuikodenRandomizer", s1 ? "avatar-shuffle" : "gsd2-campaigns");
        string FileAt(string directory) => Path.Combine(Directory.CreateDirectory(Path.Combine(root, directory)).FullName, id + ".json");
        string main = FileAt(s1 ? "save-bindings" : "");
        if (s1)
        {
            var native = (AvatarShuffleProfile)profile.NativeProfile;
            var state = AvatarShuffleCampaignState.CreateNew(native);
            state.ApplyNewGame(() => true);
            File.WriteAllText(main, AvatarShuffleBindingJson.Serialize(native, state, id, Build));
            File.WriteAllText(FileAt("joining-weapon-save-bindings"), JsonSerializer.Serialize(new
            {
                joiningWeaponVersion = 2,
                saveIdentity = id,
                gameBuildSha256 = Build,
                campaignFingerprint = profile.Fingerprint,
                seed = Seed,
                policy = "TirVariance",
                initializedFighters = Array.Empty<int>(),
                initializedRoles = Array.Empty<int>()
            }));
            if (chests.HasValue)
            {
                var chest = chests.Value ? TreasureShuffleProfile.Create(Seed) : null;
                File.WriteAllText(FileAt("treasure-save-bindings"), JsonSerializer.Serialize(new
                {
                    treasureBindingVersion = 1,
                    saveIdentity = id,
                    gameBuildSha256 = Build,
                    campaignFingerprint = profile.Fingerprint,
                    seed = Seed,
                    enabled = chests.Value,
                    treasureVersion = chests.Value ? TreasureShuffleProfile.CurrentVersion : (int?)null,
                    algorithm = chests.Value ? TreasureShuffleProfile.AlgorithmId : null,
                    catalogDigest = chest?.CatalogDigest,
                    profileFingerprint = chest?.Fingerprint,
                    assignments = chest?.Assignments.Select(p => new { locationId = p.Key, itemId = p.Value }).ToArray() ?? []
                }));
            }
        }
        else
        {
            File.WriteAllText(main, JsonSerializer.Serialize(new
            {
                Schema = 1,
                Initialized = true,
                Game = "GSD2",
                Mode = "Shuffle",
                SaveIdentity = id,
                Build,
                Seed,
                IncludeProtagonist = true,
                ProfileFingerprint = profile.Fingerprint,
                StartPoint = "ViktorCamp",
                JoiningWeaponLevel = "RiouVariance"
            }));
        }
        if (chests.HasValue)
            new StoryRandomizerRules(OpenWorldFeatures.Bosses, false, 1, 4, !s1 && chests.Value)
                .Store(root, id, profile.Fingerprint, Seed);
        return main;
    }
}
