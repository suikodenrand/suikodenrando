extern alias GSD1;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    // The native Finger of Death and Hell handlers both check SEISHITSU_BOSS
    // before removing a target. Only change battle-local copies of the actors.
    private const ushort NativeBossTrait = 0x4000;

    // One bit per active definition, not per position. Mt. Seifu shares its
    // table with soldiers and a scripted second Queen Ant scene (0x40000000).
    private static int MissingBossTraits(GSD1.VIL_BATTLE_SO bank, int row)
    {
        if (row != 0 || bank.monster_party[row] is not { party_flg: -1073741824, monster_code: { Count: 6 } positions } ||
            bank.monster_data is not { Count: > 0 and <= 32 } actors) return 0;

        int mask = 0;
        for (int i = 0; i < positions.Count; i++)
        {
            int index = positions[i] - 1;
            if ((uint)index >= actors.Count || actors[index] is not { } actor || (actor.seishitsu_flg & NativeBossTrait) != 0) continue;
            bool boss = bank.id switch
            {
                "va7_map_17_battle_01" => actor.id == "va7_map_17_battle_01_monster_data_00", // Queen Ant, never her soldiers
                "va7_map_24_battle_02" => actor.id is "va7_map_17_battle_01_monster_data_02" or "va7_map_17_battle_01_monster_data_03", // Varkas and Sydonia
                _ => ToranEncounterPlan.IsCompatibleBoss(bank.id, expanded: true) && actor.id == ToranEncounterPlan.BossActorId(bank.id)
            };
            if (boss) mask |= 1 << index;
        }
        return mask;
    }
}
