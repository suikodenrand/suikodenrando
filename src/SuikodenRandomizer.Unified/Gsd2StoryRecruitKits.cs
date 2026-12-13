extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Suikoden2;

namespace SuikodenRandomizer.Suikoden2Plugin;

internal sealed partial class Gsd2Runtime
{
    partial void PrepareStoryRecruitRolls(GSD2.GAME_WORK game, GSD2.CHARA_DATA starts, ref Action<int, GSD2.C_VARIA_DAT>? initialize)
    {
        var rules = CampaignRules;
        bool donorGear = ActiveJoiningEquipment == "Donor" && rules.ShuffleRecruitEquipment;
        bool donorItems = ActiveJoiningEquipment == "Donor" && rules.ShuffleRecruitItems;
        if (!donorGear && !donorItems && !rules.ShuffleRecruitStats && !rules.ShuffleRecruitWeaponLevels && !rules.ShuffleRecruitRunes) return;

        string seed = CampaignSeed;
        var armor = donorGear ? Gsd2EquipmentBalance.ReadCatalog(game) : null;
        var stats = rules.ShuffleRecruitStats ? StartingStats(starts, seed) : null;
        if (rules.ShuffleRecruitWeaponLevels) ActiveJoiningWeaponLevel = "Donor";
        initialize = (donor, fighter) =>
        {
            if (stats is not null)
            {
                var source = starts.c_varia_dat[stats[donor]];
                int missingHp = Math.Max(0, fighter.max_hp - fighter.now_hp);
                fighter.now_hp = fighter.now_hp == 0 ? (ushort)0 : (ushort)Math.Max(1, source.max_hp - missingHp);
                fighter.max_hp = source.max_hp;
                fighter.para = Gsd2NativeData.Bytes(source.para);
                fighter.mp = Gsd2NativeData.Bytes(source.mp);
            }
            if (rules.ShuffleRecruitWeaponLevels && fighter.buki_lv is >= 1 and <= 16 && (starts.ckd_info[donor][1] & 15) != 6)
                fighter.buki_lv = (byte)(1 + new Gsd2RecruitRoll(seed, donor, "weapon").Next(16));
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

    private static Dictionary<int, int> StartingStats(GSD2.CHARA_DATA starts, string seed)
    {
        // Native imports may already have leveled individual fighters. Swap complete
        // stat profiles (including native MP charges) only within the same level.
        var assignments = new Dictionary<int, int>();
        foreach (var group in Gsd2CharacterCatalog.NormalCombatIds.GroupBy(id => starts.c_varia_dat[id].level))
        {
            var ids = group.ToArray();
            var shuffled = (int[])ids.Clone();
            var roll = new Gsd2RecruitRoll(seed, group.Key, "stat-profiles");
            for (int index = ids.Length - 1; index > 0; index--)
            {
                int other = roll.Next(index + 1);
                (shuffled[index], shuffled[other]) = (shuffled[other], shuffled[index]);
            }
            for (int index = 0; index < ids.Length; index++) assignments.Add(ids[index], shuffled[index]);
        }
        return assignments;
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
        var roll = new Gsd2RecruitRoll(CampaignSeed, donor, "items");
        bool replaced = false;
        int free = -1;
        for (int index = 0; index < equipment.Items.Length; index++)
        {
            if (equipment.ItemUses[index] >= 0x10) continue;
            byte item = equipment.Items[index];
            if (item is >= 1 and <= 5)
            {
                GiveSupply(index);
                replaced = true;
            }
            else if (free < 0 && item == 0 && equipment.ItemUses[index] == 0) free = index;
        }
        if (!replaced && free >= 0) GiveSupply(free);

        void GiveSupply(int slot)
        {
            byte id = (byte)(1 + roll.Next(5));
            equipment.Items[slot] = id;
            equipment.ItemUses[slot] = game.ovit_data.dogu_data[id].cnt;
        }
    }
}
