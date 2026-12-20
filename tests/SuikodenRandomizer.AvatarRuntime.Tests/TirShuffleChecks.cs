extern alias GSD1;

using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;

internal static partial class Program
{
    private static void CheckTirCombat(World world, int role, GSD1.PLAYER_BASE before, bool fresh)
    {
        int donor = world.Runtime.Profile.GetDonor(role);
        var expected = AvatarNativeData.CloneBase(before);
        if (role != donor)
        {
            expected.buki_data.buki_id = S1CombatTemplates.WeaponId(donor);
            expected.seicho_type = AvatarNativeData.CloneBytes(world.Originals[donor].seicho_type);
            if (fresh)
            {
                int hp = before.max_hp + S1CombatTemplates.MaximumHp(donor) - S1CombatTemplates.MaximumHp(role);
                expected.max_hp = (ushort)Math.Clamp(hp, 1, ushort.MaxValue);
                expected.hp = before.hp == 0 ? (ushort)0 : (ushort)Math.Clamp(hp - before.max_hp + before.hp, 1, expected.max_hp);
                for (int i = 0; i < 6; i++)
                {
                    int delta = S1CombatTemplates.Stat(donor, i) - S1CombatTemplates.Stat(role, i);
                    expected.noryoku[i] = (byte)Math.Clamp(before.noryoku[i] + delta, 0, byte.MaxValue);
                }
                GSD1.G_monsyo_h.calc_magic_point(expected);
            }
        }
        Check(AvatarNativeData.Fingerprint(world.Base(role)) == AvatarNativeData.Fingerprint(expected),
            $"Unexpected combat projection or lost story state for {role} -> {donor}, fresh={fresh}");
        Check(world.Runtime.ProxyFor(role)!.seicho_type.SequenceEqual(expected.seicho_type),
            "The growth rules on the proxy and the persistent fighter differ.");
    }

    private static void RunTirShuffleChecks()
    {
        Case("Cancelling a pending name screen retires only the screen preview until the next admission", () =>
        {
            var world = new World(false);
            var title = new GSD1.TitleChapter();
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, (int)GSD1.TitleChapter.State.DifficultyInit);
            var state = world.Runtime.State;
            Check(world.Runtime.IsAdmitted && !world.Runtime.ScreenPreviewDismissed && !world.Runtime.IsActive,
                "Missing pending preview");
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, (int)GSD1.TitleChapter.State.MenuSelect);
            Check(world.Runtime.ScreenPreviewDismissed && ReferenceEquals(state, world.Runtime.State) && !state.IsInitialized,
                "Cancellation mutated the campaign or kept the preview");
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", title, (int)GSD1.TitleChapter.State.DifficultyInit);
            Check(!world.Runtime.ScreenPreviewDismissed && world.Runtime.IsAdmitted && !ReferenceEquals(state, world.Runtime.State),
                "Next new campaign could not show its preview");
        });

        Case("Tir opt-in projects two independent avatars without copying their canonical loadouts", () =>
        {
            const int tir = CombatCatalog.TirId;
            var world = new World(false);
            world.StageOpening();
            AvatarPlugin.ConfiguredIncludeTir = true;
            world.Runtime.BeginNewGame();
            var profile = world.Runtime.Profile;
            int heroDonor = profile.GetDonor(tir);
            int tirRole = profile.Assignments.Single(pair => pair.Value == tir).Key;
            Check(heroDonor != tir && tirRole != tir, "Seed requires a non-self Tir mapping.");
            world.Game.playerName = "Chosen Hero";
            world.Base(tir).monsyo_data!.monsyo_id = ViktorCheckpointData.SoulEaterRune;
            world.Base(tir).Items = new[] { 245, 246, 247 };
            var heroBefore = AvatarNativeData.CloneBase(world.Base(tir));
            var otherBefore = AvatarNativeData.CloneBase(world.Base(tirRole));
            string layout = world.Runtime.CanonicalLayoutFingerprint();

            world.Ready();
            var heroProxy = world.Runtime.ProxyFor(tir);
            var otherProxy = world.Runtime.ProxyFor(tirRole);
            Check(heroProxy?.chara_id == tir && heroProxy.chara_name == world.Originals[tir].chara_name
                && heroProxy.player_base == world.Base(tir) && heroProxy.field_data == world.Originals[heroDonor].field_data
                && heroProxy.battle_data == world.Originals[heroDonor].battle_data, "Hero proxy lost native identity or donor avatar.");
            Check(otherProxy?.chara_id == tirRole && otherProxy.player_base == world.Base(tirRole)
                && otherProxy.field_data == world.Originals[tir].field_data, "Tir donor role has wrong identity or visuals.");
            CheckTirCombat(world, tir, heroBefore, true);
            CheckTirCombat(world, tirRole, otherBefore, true);
            string heroBase = AvatarNativeData.Fingerprint(world.Base(tir));
            string otherBase = AvatarNativeData.Fingerprint(world.Base(tirRole));
            Check(layout == world.Runtime.CanonicalLayoutFingerprint() && world.Game.playerName == "Chosen Hero",
                "Canonical membership or chosen hero name changed.");

            var save = new GSD1.SaveDataManager.SaveData { Identity = new string('d', 64) };
            world.Runtime.WriteCampaignBinding(save, save.Identity);
            InvokePatch(typeof(AvatarNewGamePatch), "Prefix", new GSD1.TitleChapter(), (int)GSD1.TitleChapter.State.MenuInit);
            Check(world.Runtime.ScreenPreviewDismissed, "Menu left the previous assignment visible");
            AvatarPlugin.ConfiguredIncludeTir = false;
            world.Runtime.PrepareLoad(save);
            Check(!world.Runtime.ScreenPreviewDismissed && world.Runtime.IsAdmitted && world.Runtime.Profile.Fingerprint == profile.Fingerprint,
                "Load did not expose the saved assignment before field initialization");
            world.Ready();
            Check(world.Runtime.Profile.IncludesTir && world.Runtime.Profile.Fingerprint == profile.Fingerprint,
                "Loading used the current config instead of the bound Tir profile.");
            Check(heroBase == AvatarNativeData.Fingerprint(world.Base(tir))
                && otherBase == AvatarNativeData.Fingerprint(world.Base(tirRole)), "Reload changed protected progression.");
        });

        foreach (string seed in new[] { "4cfbebf860", "87", "23" })
        {
            Case("Tir combat templates on new game, legacy load and repeated reconstruction " + seed, () =>
            {
                var w = new World(false);
                w.StageOpening();
                AvatarPlugin.ConfiguredIncludeTir = true;
                AvatarPlugin.ConfiguredSeed = seed;
                w.Runtime.BeginNewGame();
                var profile = w.Runtime.Profile;
                int reverse = profile.Assignments.Single(p => p.Value == 8).Key;
                var pair = new[] { 8, reverse }.Distinct().ToArray();
                Check(seed switch
                {
                    "4cfbebf860" => profile.GetDonor(8) == 59 && reverse == 21,
                    "87" => profile.GetDonor(8) == 25 && reverse == 25,
                    _ => profile.GetDonor(8) == 8 && reverse == 8
                }, "Fixture no longer covers the selected permutation");
                foreach (int id in profile.RoleIds)
                {
                    var row = w.Base(id);
                    row.max_hp = (ushort)(S1CombatTemplates.MaximumHp(id) + 23);
                    row.hp = (ushort)(row.max_hp - 5);
                    row.buki_data.buki_id = S1CombatTemplates.WeaponId(id);
                    row.buki_data.level = 7;
                    for (int i = 0; i < 6; i++) row.noryoku[i] = (byte)(S1CombatTemplates.Stat(id, i) + 8);
                }
                w.Base(8).monsyo_data!.monsyo_id = ViktorCheckpointData.SoulEaterRune;
                var before = pair.ToDictionary(id => id, id => AvatarNativeData.CloneBase(w.Base(id)));
                w.Ready();
                foreach (int id in pair)
                {
                    CheckTirCombat(w, id, before[id], true);
                    int donor = profile.GetDonor(id);
                    Check(w.Base(id).max_hp == S1CombatTemplates.MaximumHp(donor) + 23 &&
                        Enumerable.Range(0, 6).All(i => w.Base(id).noryoku[i] == S1CombatTemplates.Stat(donor, i) + 8),
                        "Level-one transfer lost existing gains");
                }
                if (seed == "4cfbebf860")
                    Check(w.Base(8).buki_data.buki_id == 67 && w.Base(21).buki_data.buki_id == 1,
                        "Expected Hellion's weapon for the hero and Tir's for Humphrey");
                foreach (int id in pair)
                {
                    // Simulate a pre-transfer save. Both subjects still have
                    // the weapons and growth rows of their original roles.
                    var row = w.Base(id);
                    row.buki_data.buki_id = S1CombatTemplates.WeaponId(id);
                    row.seicho_type = AvatarNativeData.CloneBytes(w.Originals[id].seicho_type);
                    row.buki_data.level = (byte)(id == 8 ? 12 : 16);
                    row.level = 51; row.exp = 917; row.hp = 0; row.status = 5;
                    row.noryoku[3] = 211; row.magic_point[2] = 1;
                    row.monsyo_data!.monsyo_level = 3; row.monsyo_data!.monsyo_exp = 83;
                    before[id] = AvatarNativeData.CloneBase(row);
                }
                var save = new GSD1.SaveDataManager.SaveData { Identity = new string('c', 64) };
                w.Runtime.WriteCampaignBinding(save, save.Identity);
                w.Runtime.WriteJoiningWeaponBinding(save.Identity);
                AvatarPlugin.ConfiguredSeed = "ignored";
                AvatarPlugin.ConfiguredIncludeTir = false;
                for (int pass = 0; pass < 2; pass++)
                {
                    w.Runtime.PrepareLoad(save);
                    w.Ready();
                    foreach (int id in pair) CheckTirCombat(w, id, before[id], false);
                    w.Cache[8] = w.Originals[8];
                    w.Ready();
                    foreach (int id in pair) CheckTirCombat(w, id, before[id], false);
                }
            });
        }

        Case("Failure after the Tir exchange rolls both story slots back", () =>
        {
            var w = new World(false);
            w.StageOpening();
            AvatarPlugin.ConfiguredIncludeTir = true;
            AvatarPlugin.ConfiguredSeed = "4cfbebf860";
            w.Runtime.BeginNewGame();
            var before = w.Runtime.Profile.RoleIds.ToDictionary(id => id, id => AvatarNativeData.Fingerprint(w.Base(id)));
            AvatarNativeData.FailCopyRoleOnce = 68;
            Check(!w.Runtime.EnsureProxy("failure after Tir", true), "Failed transaction committed");
            foreach (int id in before.Keys)
                Check(AvatarNativeData.Fingerprint(w.Base(id)) == before[id] && w.Cache[id] == w.Originals[id],
                    "Failed projection changed the original role " + id);
        });

        Case("An existing 75-role save remains Tir-free with opt-in selected", () =>
        {
            var world = new World();
            world.Ready();
            var save = new GSD1.SaveDataManager.SaveData { Identity = new string('e', 64) };
            world.Runtime.WriteCampaignBinding(save, save.Identity);
            AvatarPlugin.ConfiguredIncludeTir = true;
            world.Runtime.PrepareLoad(save);
            world.Ready();
            Check(!world.Runtime.Profile.IncludesTir && world.Runtime.ProxyFor(CombatCatalog.TirId) is null,
                "A legacy campaign adopted the current Tir preference.");
        });
    }
}
