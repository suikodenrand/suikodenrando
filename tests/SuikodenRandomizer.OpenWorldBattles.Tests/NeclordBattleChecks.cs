using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;

internal static class NeclordBattleChecks
{
    private static void Check(bool pass, string detail)
    {
        if (!pass) throw new InvalidOperationException(detail);
    }

    internal static void Run()
    {
        const string bankId = "ve3_map_20_battle_01";
        var current = AvatarRuntime.Current;
        var discovery = ToranCampaign.Current;
        var game = OldSrcBase.game_work;
        var battle = game.battle_data;
        int row = game.war_no;
        try
        {
            ToranDiscoveryBattles.Release();
            var runtime = AvatarRuntime.Current = new AvatarRuntime();
            var run = ToranCampaign.Current = new ToranCampaign();
            var original = new MONSTER_DATA_SO { id = bankId + "_monster_data_00", hp = 7500, level = 55, mochi_kin = 10000, seishitsu_flg = 0xc004, ArtAndAi = "Neclord AI" };
            var formation = new MONSTER_PARTY_DATA_SO { monster_kazu = 1, party_flg = -1073741824, monster_code = new byte[] { 1, 0, 0, 0, 0, 0 } };
            formation.data.function_index[0] = 684;
            var stock = new VIL_BATTLE_SO { id = bankId, monster_party = new[] { formation }, monster_data = new[] { original } };
            game.war_no = 0;
            var owner = game.battle_data = new() { battle_ground = stock };

            // Pending identifies the restored encounter, not every access to this bank.
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == stock, "An unrequested Neclord encounter changed.");
            run.Boss.NeclordPending = true;
            foreach (var switches in new[] { OpenWorldFeatures.None, OpenWorldFeatures.Bosses | OpenWorldFeatures.BossStats })
            {
                runtime.CampaignRules = new(switches);
                Check(ToranDiscoveryBattles.Ready(), "Restored Neclord did not initialize.");
                var edited = owner.battle_ground;
                var boss = edited.monster_data[0];
                Check(edited != stock && boss != original && boss.seishitsu_flg == 0x4004 && original.seishitsu_flg == 0xc004 &&
                    edited.monster_party[0] == formation && formation.data.function_index[0] == 684 && boss.ArtAndAi == original.ArtAndAi && boss.mochi_kin == original.mochi_kin,
                    "Neclord's post-opening trait, native callbacks or asset ownership changed incorrectly.");
                if (switches == OpenWorldFeatures.None) Check(boss.hp == original.hp && boss.level == original.level, "The compatibility trait changed disabled stats.");
                else
                {
                    var expected = ToranEncounterPlan.WorldStrength(runtime.CampaignSeed, original.id, original.level, [original.hp, .. original.noryoku.ToArray()], 0);
                    Check(boss.hp == expected.Stats[0] && boss.level == expected.Level, "The compatibility trait changed the seeded boss stat roll.");
                }
                Check(ToranDiscoveryBattles.OriginalGround(owner) == stock && ToranDiscoveryBattles.Ready() && owner.battle_ground == edited,
                    "The restored Neclord encounter lost its original bank or recreated its private copy.");
                ToranDiscoveryBattles.Release();
                Check(owner.battle_ground == stock && edited.Destroyed && boss.Destroyed && !original.Destroyed && !formation.Destroyed, "Neclord's temporary battle copy was not isolated and released.");
            }
            runtime.CampaignRules = new(OpenWorldFeatures.None);
            formation.data.function_index[0] = 0;
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == stock, "An unknown callback was treated as the original Neclord cast gate.");
            formation.data.function_index[0] = 684;
            stock.id = "ve1_map_00_battle_01";
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == stock, "The scripted Warriors' Village encounter changed.");
            stock.id = bankId;
            run.Liberation = new object();
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == stock, "The archived Liberation mode changed.");
            run.Liberation = null;
            ToranCampaign.Current = null;
            Check(ToranDiscoveryBattles.Ready() && owner.battle_ground == stock, "Story mode changed Neclord's original defense.");
        }
        finally
        {
            ToranDiscoveryBattles.Release();
            AvatarRuntime.Current = current;
            ToranCampaign.Current = discovery;
            game.battle_data = battle;
            game.war_no = row;
        }
        Console.WriteLine("Neclord battle copy: optional Viktor opening trait, original callback and AI, seed parity, cleanup and mode isolation passed.");
    }
}
