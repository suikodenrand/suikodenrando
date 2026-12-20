extern alias GSD1;

using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranSurveyCampaign
{
    // Captured ordinary level-one HQ story state. Collection bytes start fresh.
    private static readonly (int Index, byte Value)[] FoundingFlags =
    {
        (0, 248), (1, 243), (2, 247), (3, 255), (4, 75), (5, 237), (6, 255),
        (7, 191), (8, 255), (9, 191), (10, 255), (11, 127), (12, 235), (20, 60),
        (24, 224), (29, 32), (35, 22), (37, 64), (39, 23), (46, 31), (47, 136)
    };
    private static readonly byte[] TirStats = { 67, 86, 67, 78, 69, 72 };

    internal static void PrepareStartingParty(GSD1.GAME_WORK game, bool openWorld = false, bool story = false)
    {
        ViktorStart.Apply(game, openWorld);
        var party = game.party_data;
        var tir = AvatarNativeData.FindBase(CombatCatalog.TirId);
        foreach (var (index, value) in FoundingFlags) game.tmpEventFlagS[index] = value;
        game.playerCName = "Toran";
        party.mochi_kin = 5000;
        if (openWorld)
        {
            GSD1.G_monsyo_h.calc_magic_point(tir);
            return;
        }
        game.member_flag[27] = 9; // Mathiu
        if (!story) game.member_flag[98] = game.member_flag[99] = 9;
        game.shiro_data.level = 1;
        tir.level = 18;
        tir.exp = 81;
        tir.hp = tir.max_hp = 199;
        tir.buki_data.level = 5;
        for (int i = 0; i < TirStats.Length; i++) tir.noryoku[i] = TirStats[i];
        GSD1.G_monsyo_h.calc_magic_point(tir);
    }
}
