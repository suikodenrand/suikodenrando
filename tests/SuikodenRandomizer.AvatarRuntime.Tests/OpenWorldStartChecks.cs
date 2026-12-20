extern alias GSD1;

using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed partial class AvatarRuntime
    {
        internal AvatarShuffleProfile? NewWorldFixture { get; set; }
        internal object? DiscoveryFixture { get; private set; }
        partial void ConfigureDiscoveryShuffle(ref AvatarShuffleProfile? profile) => profile = NewWorldFixture;
        partial void ArmSurvey() { if (NewWorldFixture is not null) DiscoveryFixture = new object(); }
        partial void ResetSurvey() { DiscoveryFixture = null; CastleStart = null; }
    }
}

internal static partial class Program
{
    private static void RunOpenWorldStartChecks()
    {
        RunCastleStartChecks();
        Case("Returning to title releases the Open World campaign and a new game can start", () =>
        {
            var w = new World(false);
            w.Runtime.NewWorldFixture = AvatarShuffleProfile.CreateOpenWorld("restart after game over", true);
            var title = new GSD1.TitleChapter();
            int newGame = (int)GSD1.TitleChapter.State.DifficultyInit;
            GSD1.ChapterManager.GR1Instance!.activeChapter = title;
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, newGame);
            var first = w.Runtime.DiscoveryFixture;
            Check(first is not null && w.Runtime.IsAdmitted, "The first Open World campaign was not admitted.");

            GSD1.ChapterManager.GR1Instance!.activeChapter = new GSD1.Chapter();
            w.Runtime.Tick();
            GSD1.ChapterManager.GR1Instance!.activeChapter = title;
            w.Runtime.Tick();
            Check(w.Runtime.DiscoveryFixture is null && !w.Runtime.IsAdmitted && w.Runtime.FaultReason is null,
                "Returning to title retained the previous Open World campaign.");

            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, (int)GSD1.TitleChapter.State.MenuSelect);
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, newGame);
            Check(w.Runtime.IsAdmitted && w.Runtime.DiscoveryFixture is not null &&
                !ReferenceEquals(first, w.Runtime.DiscoveryFixture) && w.Runtime.FaultReason is null,
                "The next Open World campaign was not admitted cleanly.");
            GSD1.ChapterManager.GR1Instance!.activeChapter = new GSD1.Chapter();
            w.Ready();
        });
        Case("Gregminster preserves the native level-one Tir and his starting weapon", () =>
        {
            var w = FreshViktorWorld(false);
            var tir = w.Base(CombatCatalog.TirId);
            var stats = tir.noryoku.ToArray();
            var weapon = tir.buki_data.level;
            var hp = (tir.hp, tir.max_hp);
            ViktorStart.Apply(w.Game, openWorld: true);
            Check(tir.level == 1 && tir.exp == 0 && (tir.hp, tir.max_hp) == hp && tir.noryoku.SequenceEqual(stats) &&
                tir.buki_data.level == weapon && tir.monsyo_data?.monsyo_id == ViktorCheckpointData.SoulEaterRune,
                "Tir received checkpoint stats, equipment or experience.");
        });
        foreach (bool shuffled in new[] { true, false })
        {
            Case("The game rebuilds Tir and two seed-selected canonical residents with shuffle=" + shuffled, () =>
            {
                var w = new World(false);
                var profile = AvatarShuffleProfile.CreateOpenWorld("western gregminster", shuffled);
                var pair = profile.GetOpenWorldStartingRoles();
                w.Game.party_data.chara_code = [(short)CombatCatalog.TirId, (short)pair.First, (short)pair.Second, -1, -1, -1];
                w.Game.party_data.narabi = [0, 1, 2, -1, -1, -1];
                w.Game.party_data.player_kazu = 3;
                w.Game.player_data = [w.Originals[CombatCatalog.TirId], w.Originals[pair.First], w.Originals[pair.Second], null, null, null];
                w.Runtime.NewWorldFixture = profile;
                w.Runtime.BeginNewGame();
                w.Ready();
                Check(w.Game.player_data[1] == w.Runtime.ProxyFor(pair.First) && w.Game.player_data[2] == w.Runtime.ProxyFor(pair.Second) &&
                    w.Runtime.MapDisplayId(pair.First) == profile.GetDonor(pair.First) && w.Runtime.MapDisplayId(pair.Second) == profile.GetDonor(pair.Second) &&
                    w.Game.player_data[0] == w.Originals[CombatCatalog.TirId], "A starting companion failed to bind to their native resident.");
                var save = VarianceSave(w, shuffled ? '1' : '2');
                w.Runtime.WriteCampaignBinding(save, save.Identity);
                AvatarRuntime.Current = null;
                var menu = AvatarRuntime.ReadSavedMenu(save);
                Check(menu.Seed == profile.Seed && menu.Party[0] is null &&
                    menu.Party[1] == profile.GetDonor(pair.First) && menu.Party[2] == profile.GetDonor(pair.Second) &&
                    menu.Party[3] is null, "The title-screen list missed the saved Open World starters.");
            });
            Case("Legacy solo Tir initializes and restores the Gregminster fighter mapping with shuffle=" + shuffled, () =>
            {
                var w = new World(false);
                var tir = w.Originals[CombatCatalog.TirId];
                w.Game.party_data.chara_code = new List<short> { CombatCatalog.TirId, -1, -1, -1, -1, -1 };
                w.Game.party_data.narabi = new List<sbyte> { 0, -1, -1, -1, -1, -1 };
                w.Game.party_data.player_kazu = 1;
                w.Game.player_data = new List<GSD1.PLAYER_DATA?> { tir, null, null, null, null, null };
                w.Runtime.NewWorldFixture = AvatarShuffleProfile.CreateOpenWorld("gregminster", shuffled);
                w.Runtime.BeginNewGame();
                Check(w.Runtime.JoiningEquipmentPolicy == JoiningEquipmentPolicy.Donor &&
                    w.Runtime.JoiningWeaponPolicy == JoiningWeaponPolicy.Donor,
                    "A standard first-join adjustment can overwrite Open World starting traits.");
                tir.player_base = AvatarNativeData.CloneBase(w.Base(CombatCatalog.TirId));
                Check(!w.Runtime.StartingPartyBound(), "A stale Tir from another world admitted the campaign.");
                tir.player_base = w.Base(CombatCatalog.TirId);
                Check(w.Runtime.StartingPartyBound() && !w.Runtime.HasMappedPartyRole(), "Tir was treated as a mapped recruit.");
                w.Ready();
                Check(w.Game.player_data[0] == tir && w.Game.party_data.player_kazu == 1 &&
                    w.Runtime.ProxyFor(1) != null, "First recruit unavailable or Tir's party changed.");

                var savedProfile = w.Runtime.Profile;
                var save = VarianceSave(w, shuffled ? '3' : '4');
                var call = EnterSave();
                try
                {
                    Check(!call.NativePassthrough, "Solo Tir bypassed campaign save capture.");
                    InvokePatch(typeof(AvatarSaveCapturePatch), "Postfix", save, true);
                    Check(AvatarRuntime.ReadSavedMenu(save).Seed == savedProfile.Seed,
                        "The shared save menu could not read the saved Open World seed.");
                    Check(!call.BindingFailed && StorageAllowed() &&
                        AvatarBindingStore.Read(save.Identity)?.Profile?.Fingerprint == savedProfile.Fingerprint,
                        "Open World capture failed the storage guard or bound the wrong mapping.");
                }
                finally { ExitSave(call); }
                int copies = AvatarNativeData.CopyCalls;
                string originalLayout = w.Runtime.CanonicalLayoutFingerprint();
                w.Runtime.NewWorldFixture = AvatarShuffleProfile.CreateOpenWorld("changed launcher settings", !shuffled);
                object?[] load = { save, null };
                InvokePatch(typeof(AvatarSaveRestorePatch), "Prefix", load);
                Check(load[1] is not null && w.Runtime.Profile.Fingerprint == savedProfile.Fingerprint,
                    "Restoring read the current launcher profile instead of the saved one.");
                InvokePatch(typeof(AvatarSaveRestorePatch), "Postfix", true, load[1]);
                Check(w.Runtime.JoiningEquipmentPolicy == JoiningEquipmentPolicy.Donor &&
                    w.Runtime.JoiningWeaponPolicy == JoiningWeaponPolicy.Donor,
                    "Reloading re-enabled first-join gear or weapon adjustments.");
                Check(w.Runtime.FaultReason is null && w.Runtime.IsActive && !w.Runtime.TryPrepareUnboundNativeSave() &&
                    w.Runtime.Profile.ProfileId == savedProfile.ProfileId && w.Game.player_data[0] == tir &&
                    w.Runtime.CanonicalLayoutFingerprint() == originalLayout && AvatarNativeData.CopyCalls == copies,
                    "Reconstruction rerolled the campaign, changed the formation or copied donor stats twice.");
            });
        }
    }
}
