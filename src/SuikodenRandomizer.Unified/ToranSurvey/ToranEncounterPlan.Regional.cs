using System;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    // The source slot supplies the role even if its appearance and AI were shuffled.
    // No inventory, recruit quality or seed-specific party strength enters this curve.
    private readonly record struct RegionalCurve(bool NearVanilla, int Seals, bool NativeAttacks)
    {
        private const string Field = "a_data_battle_00";
        private const string Finale = "vzv_map_00_battle_00";

        internal EncounterRange StaticLevels(string bank, int oldLevel, int stars, EncounterRange limits)
        {
            // Use progress, never the randomly assigned seal number. Match the
            // compressed six-share route, including bosses above their local mobs.
            int anchor = stars != 0 ? 7 + 2 * Math.Clamp(Seals, 0, 6) : bank switch
            {
                Field => 2,
                "va4_map_03_battle_01" => 6,
                "vb5g_map_01_battle_01" => 8,
                // Great Forest's level-five Holly Boy shares level-20 formations.
                "vb6_map_01_battle_00" => 9,
                "vc3_map_29_battle_01" => 12,
                "vc6_map_13_battle_01" => 13,
                "ve3_map_20_battle_01" => 19,
                "vf2_map_09_battle_01" => 20,
                "vs1_map_02_battle_01" => 23,
                "vac_map_28_battle_01" => 25,
                Finale => 29,
                _ => Math.Max(2, (oldLevel * 43 + 50) / 100)
            };
            if (bank == Field && stars == 0) return limits.Limit(anchor, anchor + 1);
            if (stars == 0 && !IsStatBoss(bank) && oldLevel >= 20)
                anchor += Math.Clamp((limits.Maximum - 65) / 10, -1, 1);
            return limits.Limit(anchor - 2, anchor + 2);
        }

        internal ushort Stat(string bank, int stars, bool boss, int index, int original, int oldLevel,
            int level, int percent, ushort normalized)
        {
            if (normalized == 0 || bank == Finale || index is not (0 or 1 or 4)) return normalized;
            if (boss)
            {
                // A short opener and the Crystal Core break up the long solo fights.
                // A seal boss takes its role from progress, even if it looks like Clay Doll.
                if (stars == 0 && bank == "va4_map_03_battle_01")
                    return Adjust(normalized, index switch { 0 => 70, 1 => 84, _ => 100 }, index);
                int weight = stars != 0 ? 35 + 10 * Math.Clamp(Seals, 0, 6) : bank switch
                {
                    "vf2_map_09_battle_01" => 35,
                    "vb5g_map_01_battle_01" => 65,
                    "vc6_map_13_battle_01" or "ve3_map_20_battle_01" => 100,
                    _ => 80
                };
                int bonus = index switch { 0 => NearVanilla ? 135 : 100, 1 => NearVanilla ? 40 : 33, _ => 10 };
                return Adjust(normalized, 100 + weight * bonus / 100, index);
            }

            if (bank == Field && level <= 8)
            {
                // A five-member story party can weather native STR 30, 48 and 65.
                // Compress that spread for the three fresh level-one fighters, then
                // progressively recover it. Preserve the faster swarms and heavier boar.
                int gain = Math.Max(0, level - 2);
                int target = index switch
                {
                    0 => original + 3 * gain,
                    1 => (original <= 30 ? 23 : 25) + 3 * gain + (original - 30) * (24 + 7 * gain) / 100,
                    _ => original + gain
                };
                int mix = index == 1 ? 100 : NearVanilla ? 85 : 55;
                if (level > 5) mix = mix * (9 - level) / 4;
                return (ushort)((mix * Adjust(target, percent, index) + (100 - mix) * normalized + 50) / 100);
            }

            // Ordinary route pressure rises on the first southern field, Dwarf
            // Trail, the western field and Moravia. The lake, Qlon and the dragon
            // valleys give shorter breathers. Preserve species differences within a bank.
            int pressure = bank switch
            {
                "va4_map_01_battle_00" or "vb5_map_14_battle_00" or "ve2_map_00_battle_00" or
                    "g_data_battle_00" or "vf1_map_01_battle_00" or "vf2_map_00_battle_00" => 0,
                "b_data_battle_00" or "vb3_map_05_battle_02" or
                    "vc1_map_00_battle_00" or "d_data_battle_00" or "vh1_map_01_battle_00" => 2,
                _ => 1
            };
            // Repeated four- and five-fighter patrols already put more attacks
            // on the field. Keep their native speed advantage within the old band.
            int boost = bank == "vad_map_00_battle_00" ? (index == 1 ? 9 : 0) : index switch
            {
                0 => 2 * pressure,
                1 => 5 + 9 * pressure,
                _ => 5 * pressure
            };
            if (NearVanilla)
            {
                int reference = index switch
                {
                    0 => 10 * oldLevel,
                    1 => 7 * oldLevel,
                    _ => 12 + 2 * oldLevel
                };
                boost += Math.Clamp(100 * original / Math.Max(1, reference) - 100, -45, 45) / 3;
            }
            return Adjust(normalized, 100 + boost, index);
        }

        private static ushort Adjust(int value, int percent, int index) =>
            (ushort)Math.Clamp((value * percent + 50) / 100, 1, index == 0 ? EncounterDifficulty.BaseHpLimit : 999);
    }
}
