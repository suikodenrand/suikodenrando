using System;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;

internal static class RecruitLevelChecks
{
    internal static void Run()
    {
        var original = OldSrcBase.game_work;
        try
        {
            foreach (bool shuffle in new[] { true, false })
            {
                var run = new ToranCampaign();
                var game = OldSrcBase.game_work = new();
                run.Runtime.Profile = AvatarShuffleProfile.CreateOpenWorld("join-level", shuffle);
                int role = run.Runtime.Profile.RoleIds.First(id => !shuffle || run.Runtime.MapDisplayId(id) != id);
                var tir = game.player_base[CombatCatalog.TirId];
                var fighter = game.player_base[role];
                fighter.level = 1;
                fighter.hp = fighter.max_hp;
                fighter.exp = 0;
                tir.level = 27;
                tir.exp = 888;
                var others = game.player_base.Where(p => p != fighter).Select(AvatarNativeData.Fingerprint).ToArray();
                ToranOpenParty.MatchRecruitLevel(run, role);
                if (fighter.level != 27 || fighter.exp != 0 || fighter.max_hp != 204 || fighter.hp != fighter.max_hp ||
                    fighter.magic_point[1] != 27 || !others.SequenceEqual(game.player_base.Where(p => p != fighter).Select(AvatarNativeData.Fingerprint)))
                    throw new InvalidOperationException("Matching a reserve to Tir did not grow the correct role independently.");

                tir.level = 99;
                BattleBase.FailGrowthFor = role;
                string snapshot = AvatarNativeData.Fingerprint(fighter);
                ToranOpenParty.MatchRecruitLevel(run, role);
                if (AvatarNativeData.Fingerprint(fighter) != snapshot)
                    throw new InvalidOperationException("A failed recruit level-up left partial growth.");
                BattleBase.FailGrowthFor = -1;
                ToranOpenParty.MatchRecruitLevel(run, role);
                if (fighter.level != 99 || fighter.magic_point[1] != 99)
                    throw new InvalidOperationException("Level 99 did not reach the native cap.");
                tir.level = 5;
                fighter.hp = 12;
                fighter.magic_point[1] = 0;
                snapshot = AvatarNativeData.Fingerprint(fighter);
                ToranOpenParty.MatchRecruitLevel(run, role);
                if (AvatarNativeData.Fingerprint(fighter) != snapshot)
                    throw new InvalidOperationException("A higher-level fighter was demoted or refilled.");
            }
        }
        finally
        {
            OldSrcBase.game_work = original;
            BattleBase.FailGrowthFor = -1;
        }
        Console.WriteLine("Recruit growth passed for shuffled and original roles, reserves, HP, MP, the level cap and rollback.");
    }
}
