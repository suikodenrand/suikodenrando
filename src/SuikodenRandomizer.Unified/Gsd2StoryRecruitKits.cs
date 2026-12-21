extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal sealed partial class Gsd2Runtime
{
    partial void ReadHeroRules(ref StoryRandomizerRules rules);

    partial void PrepareHeroStats(int role, int donor, ref (IReadOnlyList<int> Starts, int Growth)? plan)
    {
        var rules = StoryRandomizerRules.Original;
        ReadHeroRules(ref rules);
        if (HeroStatPlan.Create(rules, Profile.Seed, 2, role, donor, Gsd2CharacterCatalog.NormalCombatIds) is { } sources)
            plan = (sources.Starts, sources.Growth);
    }

    partial void PrepareStoryGrowth(ref IReadOnlyDictionary<int, int>? growth)
    {
        if (CampaignRules.ShuffleRecruitGrowth)
            growth = RecruitVariation.Growth(CampaignSeed, 2, Gsd2CharacterCatalog.NormalCombatIds);
    }

    partial void PrepareStoryRecruitRolls(GSD2.GAME_WORK game, GSD2.CHARA_DATA starts, ref Action<int, GSD2.C_VARIA_DAT>? initialize)
    {
        var rules = CampaignRules;
        bool donorGear = ActiveJoiningEquipment == "Donor" && rules.ShuffleRecruitEquipment;
        bool donorItems = ActiveJoiningEquipment == "Donor" && rules.ShuffleRecruitItems;
        if (!donorGear && !donorItems && !rules.ShuffleRecruitStats && !rules.ShuffleRecruitWeaponLevels && !rules.ShuffleRecruitRunes) return;

        string seed = CampaignSeed;
        var armor = donorGear ? Gsd2EquipmentBalance.ReadCatalog(game) : null;
        var independent = rules.ShuffleRecruitStats && rules.IndependentRecruitStats
            ? RecruitVariation.Independent(seed, 2, Gsd2CharacterCatalog.NormalCombatIds, id => starts.c_varia_dat[id].level) : null;
        var stats = rules.ShuffleRecruitStats && independent is null
            ? Gsd2RecruitRoll.StartingStats(seed, id => starts.c_varia_dat[id].level) : null;
        if (rules.ShuffleRecruitWeaponLevels) ActiveJoiningWeaponLevel = "Donor";
        initialize = (donor, fighter) =>
        {
            if (rules.ShuffleRecruitStats)
            {
                var sources = independent?[donor];
                var source = starts.c_varia_dat[sources?[0] ?? stats![donor]];
                int missingHp = Math.Max(0, fighter.max_hp - fighter.now_hp);
                fighter.now_hp = fighter.now_hp == 0 ? (ushort)0 : (ushort)Math.Max(1, source.max_hp - missingHp);
                fighter.max_hp = source.max_hp;
                fighter.para = Gsd2NativeData.Bytes(source.para);
                if (sources is not null)
                    for (int i = 0; i < 7; i++) fighter.para[i] = starts.c_varia_dat[sources[i + 1]].para[i];
                // Keep native MP charges with their MAG source (para[1]).
                fighter.mp = Gsd2NativeData.Bytes(sources is null ? source.mp : starts.c_varia_dat[sources[2]].mp);
            }
            if (rules.ShuffleRecruitWeaponLevels && fighter.buki_lv is >= 1 and <= 16 && (starts.ckd_info[donor][1] & 15) != 6)
                fighter.buki_lv = (byte)(Gsd2RecruitRoll.WeaponLevel(seed, donor));
            if (rules.ShuffleRecruitRunes)
                RollStartingRunes(game, starts.c_kotei_dat[donor], donor, fighter, new Gsd2RecruitRoll(seed, donor, "runes"));
            if (!donorGear && !donorItems) return;
            var kit = Gsd2EquipmentSnapshot.Capture(fighter);
            if (donorGear)
                kit = Gsd2EquipmentBalance.Plan(game, starts, donor, donor, kit,
                    new Gsd2RecruitRoll(seed, donor, "equipment").Next, armor, donorStart: true);
            if (donorItems) RollFirstSupplies(game, starts, donor, kit);
            kit.Apply(fighter);
        };
    }

    private static void RollStartingRunes(GSD2.GAME_WORK game, GSD2.C_KOTEI_DAT definition, int donor,
        GSD2.C_VARIA_DAT fighter, Gsd2RecruitRoll roll)
    {
        var catalog = game.ovit_data.embl_data;
        for (int slot = 0; slot < 3; slot++)
        {
            // Native head, right and left hand slots unlock at their own levels.
            // Preserve personal, story and weapon runes and fixed body slots.
            if (fighter.level < definition.mon_kosu_type[slot] || (definition.soubi_henkou & (8 << slot)) != 0
                || fighter.mon_eqp[slot] > 10) continue;
            var candidates = new List<byte>(10);
            for (byte id = 1; id <= 10; id++)
            {
                if (fighter.mon_eqp.Contains(id) || GSD2.G2_SYS.G2_embl_seigen(catalog[id], donor, id, 7 + slot) < 0) continue;
                candidates.Add(id);
            }
            if (candidates.Count != 0) fighter.mon_eqp[slot] = candidates[roll.Next(candidates.Count)];
        }
    }

    partial void PrepareFirstEquipmentRoll(int donor, ref Func<int, int>? roll)
    {
        if (CampaignRules.ShuffleRecruitEquipment) roll = new Gsd2RecruitRoll(CampaignSeed, donor, "equipment").Next;
    }

    partial void RollFirstSupplies(GSD2.GAME_WORK game, GSD2.CHARA_DATA baseline, int donor, Gsd2EquipmentSnapshot equipment)
    {
        if (!CampaignRules.ShuffleRecruitItems || (baseline.ckd_info[donor][1] & 15) == 6) return;
        var planned = Gsd2RecruitRoll.SupplyPlan(CampaignSeed, donor, equipment.Items, equipment.ItemUses,
            CampaignRules.ExpandedRecruitItems, baseline.c_kotei_dat[donor].soubi_henkou >> 6);
        for (int slot = 0; slot < planned.Length; slot++)
        {
            byte id = planned[slot];
            if (id == 0) continue;
            byte uses = game.ovit_data.dogu_data[id].cnt;
            if (uses is 0 or >= 0x10)
                throw new InvalidOperationException("Invalid native charge count for recruit supply " + id + ".");
            equipment.Items[slot] = id;
            equipment.ItemUses[slot] = uses;
        }
    }
}
