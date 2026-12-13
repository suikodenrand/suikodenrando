extern alias GSD1;

using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class AvatarRuntime
{
    partial void ConfigureStoryWeaponPolicy(ref JoiningWeaponPolicy policy)
    {
        // A randomized starting level is already part of the fighter's fresh native
        // record. Persist the Donor policy so a later role assignment keeps that level.
        if (CampaignRules.ShuffleRecruitWeaponLevels) policy = JoiningWeaponPolicy.Donor;
    }

    partial void RollMatchedRecruitInventory(GSD1.PLAYER_DATA donor, GSD1.PLAYER_BASE target)
    {
        // MatchRole prepares the complete bag at first party entry, including fixed
        // roster assignments. Roll its selected fields after that preparation.
        var options = CampaignRules;
        bool talisman = Discovery?.Seals.ReusableTalisman == true;
        if (options.ShuffleRecruitItems || options.ShuffleRecruitEquipment || talisman)
            ToranRecruitLoadout.ApplyInventory(options, CampaignSeed, donor.chara_id, donor, target, talisman);
    }

    partial void PrepareStoryRecruitRolls(ref Action<GSD1.PLAYER_DATA, GSD1.PLAYER_BASE>? initialize)
    {
        var options = CampaignRules;
        bool donorInventory = JoiningEquipmentPolicy == JoiningEquipmentPolicy.Donor &&
            (options.ShuffleRecruitEquipment || options.ShuffleRecruitItems);
        if (!donorInventory && !options.ShuffleRecruitRunes && !options.ShuffleRecruitWeaponLevels && !options.ShuffleRecruitStats) return;
        string seed = CampaignSeed;
        var defaults = options.ShuffleRecruitStats ? ToranRecruitInitialization.ReadStartingFighters() : null;
        var stats = defaults is null ? null : OpenWorldRecruitStats.Assign(seed, true);
        initialize = (donor, target) =>
        {
            int id = donor.chara_id;
            if (!CombatCatalog.IsNormalCombat(id)) return;
            if (defaults is not null)
            {
                // Preserve level progression. Only substitute the level-one portion
                // of the fighter's stats; new-game native bases may already be leveled.
                var original = defaults[id];
                var rolled = defaults[stats![id]];
                int missingHp = Math.Max(0, target.max_hp - target.hp);
                target.max_hp = (ushort)Math.Clamp(target.max_hp - original.max_hp + rolled.max_hp, 1, ushort.MaxValue);
                target.hp = target.hp == 0 ? (ushort)0 : (ushort)Math.Max(1, target.max_hp - missingHp);
                for (int i = 0; i < 6; i++)
                    target.noryoku[i] = (byte)Math.Clamp(target.noryoku[i] - original.noryoku[i] + rolled.noryoku[i], 0, byte.MaxValue);
            }
            ToranRecruitLoadout.ApplyTraits(options, seed, id, donor, target, startWeaponAtOne: false);
            if (donorInventory) ToranRecruitLoadout.ApplyInventory(options, seed, id, donor, target);
            if (defaults is not null || options.ShuffleRecruitRunes) GSD1.G_monsyo_h.calc_magic_point(target);
        };
    }

    // For the native-level starting path, keep its original donor copy before
    // substituting the retired consumable. Never intercept a saved base replay.
    partial void SanitizeFreshOpenWorldInventory(GSD1.PLAYER_BASE target)
    {
        if (Discovery?.Seals.ReusableTalisman == true)
            ToranRecruitLoadout.RemoveTalisman(target);
    }

    partial void PrepareOpenWorldFighters(bool newGame, ref PrepareFighter? prepare)
    {
        if (Discovery is not { Options.LevelOneStart: true } run) return;
        if (!newGame)
        {
            // Rebuilt PLAYER_DATA presentations must use the saved fighter's growth.
            // The persistent base already contains earned levels, HP, MP and gear.
            prepare = (_, _, proxy) => proxy.seicho_type = AvatarNativeData.CloneBytes(proxy.player_base!.seicho_type);
            return;
        }

        var defaults = ToranRecruitInitialization.ReadStartingFighters();
        var stats = OpenWorldRecruitStats.Assign(Profile.Seed, run.Options.ShuffleRecruitStats);
        string seed = Profile.Seed;
        prepare = (donor, source, proxy) =>
        {
            int id = donor.chara_id;
            var kit = AvatarNativeData.CloneBase(source);
            ToranRecruitInitialization.SetLevelOne(kit, defaults[stats[id]], defaults[id]);
            ToranRecruitLoadout.Apply(run.Options, seed, id, donor, kit, run.Seals.ReusableTalisman);
            GSD1.G_monsyo_h.calc_magic_point(kit);
            AvatarNativeData.CopyBase(kit, proxy.player_base!);
            proxy.seicho_type = AvatarNativeData.CloneBytes(kit.seicho_type);
        };
    }
}

internal static class ToranRecruitInitialization
{
    internal static Dictionary<int, GSD1.PLAYER_BASE> ReadStartingFighters()
    {
        // Default_c constructs an independent GAME_WORK with the game's original
        // level-one records. A new campaign's live records may already be leveled.
        var defaults = new GSD1.Default_c().default_data.player_base;
        var fighters = new Dictionary<int, GSD1.PLAYER_BASE>();
        foreach (var entry in defaults)
        {
            if (entry is null || !CombatCatalog.IsNormalCombat(entry.chara_no)) continue;
            if (entry.level != 1 || entry.max_hp == 0 || entry.noryoku is not { Count: 6 } || entry.seicho_type is not { Length: 7 })
                throw new InvalidOperationException("Invalid level-one record for fighter " + entry.chara_no);
            fighters.Add(entry.chara_no, entry);
        }
        if (fighters.Count != CombatCatalog.NormalCombatIds.Count)
            throw new InvalidOperationException("Incomplete native level-one fighter table.");
        return fighters;
    }

    internal static void SetLevelOne(GSD1.PLAYER_BASE kit, GSD1.PLAYER_BASE stats, GSD1.PLAYER_BASE fighter)
    {
        kit.level = 1;
        kit.exp = 0;
        kit.hp = kit.max_hp = stats.max_hp;
        for (int i = 0; i < 6; i++) kit.noryoku[i] = stats.noryoku[i];
        kit.seicho_type = AvatarNativeData.CloneBytes(fighter.seicho_type);
        kit.status = 0;
    }
}
