namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    // Each field describes the multiplicities of the enemy species in one formation.
    // A dash marks a scripted formation. Equivalent dungeon floors share one donor bank.
    private static readonly (string Bank, string Shapes)[] RegularBanks =
    {
        ("a_data_battle_00", "1 3 6 2 1 1 2 13 12"),
        ("b_data_battle_00", "13 2 6 1 6 2 13 123"),
        ("c_data_battle_00", "2 3 13 13 112 23 23 122"),
        ("d_data_battle_00", "1 2 3 1 2 3 1 2 3 13 13 13"),
        ("e_data_battle_00", "13 1 2 1 2 3 1 2 13 13 23"),
        ("f_data_battle_00", "1 2 3 1 2 2 4 113"),
        ("g_data_battle_00", "1 2 3 2 3 12 1 1 2"),
        ("h_data_battle_00", "1 2 3 1 2 3 1 2 13 13 23 23"),
        ("va4_map_01_battle_00", "4 6 23 2 4 6 23 2 3"),
        ("va7_map_00_battle_00", "6 2 12 2 2"),
        ("va8_map_00_battle_00", "6 2 3 3 1"),
        ("vad_map_00_battle_00", "1 2 3 2 1 2 3 13 13 13 112"),
        ("vb3_map_13_battle_00", "1 12 33"),
        ("vb5_map_14_battle_00", "2 3 2 3 1 13 13"),
        ("vb6_map_01_battle_00", "1 3 33 2 12 15 33 6"),
        ("vb6_map_06_battle_02", "6"),
        ("vc1_map_00_battle_00", "23 1 2 3 1 2 3 1 2 3 13 13 23 113"),
        ("vc3_map_01_battle_00", "1 2 3 1 2 3 1 2 3 2 3 13 23 33"),
        ("vc6_map_02_battle_00", "3 1 13 2 3 3 112 113 2 3"),
        ("vd5_map_01_battle_00", "11 13 1 3 23 1 3 13"),
        ("vd6_map_00_battle_00", "2 2 3 6 1 13"),
        ("ve2_map_00_battle_00", "1 2 3 1 2 3 11 12 13 13 23"),
        ("ve3_map_01_battle_00", "1 1 2 1 2 3 13 13 113"),
        ("vf1_map_01_battle_00", "1 1 2 3 11 13 23"),
        ("vf2_map_00_battle_00", "1 2 3 1 2 3 1 1 12 12 12 12"),
        ("vg2_map_00_battle_00", "- 2 3 4 2 4 22"),
        ("vh1_map_01_battle_00", "13 23 15 1 2 1 2 1 2 113 13 13 23 23 122 123"),
        ("vs1_map_02_battle_00", "4 2 3 2 3 4 -"),
        ("z_data_battle_00", "13 1 2 3 1 2 3 1 2 3 13 23 23"),
    };

    // Single combatant, regular victory and no custom formation callbacks.
    // Transforms, multipart bosses and forced story outcomes retain their actors.
    private static readonly string[] BossBanks =
    {
        "va4_map_03_battle_01", // Clay Doll
        "vb5g_map_01_battle_01", // Zombie Dragon
        "vc3_map_29_battle_01", // Gigantes
        "vc6_map_13_battle_01", // Dragon (Pannu Yakuta)
        "vac_map_28_battle_01", // Ain Gide
    };
}
