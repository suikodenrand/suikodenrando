extern alias GSD2;

using System;
using System.Collections.Generic;
using SuikodenRandomizer.AvatarPlugin;

namespace SuikodenRandomizer.Suikoden2Plugin.Combat;

internal sealed partial class S2BattleLog
{
    internal static void Rewards(GSD2.BattleManager manager, GSD2.BATTLE_WORK supplied, string stage, bool experience) =>
        Record((log, work) =>
        {
            if (work.exit_work is not { } exit) return;
            log.Scan(work, stage);
            if (!experience)
            {
                log.Write("LOOT", new
                {
                    stage,
                    potch = exit.monster_okane,
                    item = exit.monster_item?.item_no,
                    usage = exit.monster_item?.use_cnt,
                    defeated = work.dead_monster
                });
                return;
            }
            if (exit.exp is not { } xp) return;
            var awards = new List<object>();
            for (int i = 0; i < Math.Min(log._players, xp.Count); i++)
            {
                var member = work.c_varia_dat is { } members && i < members.Count ? members[i] : null;
                var credits = new List<object>();
                if (stage == "native" && work.dead_monster_data is { } defeated && work.monster_data is { } enemies)
                {
                    for (int d = 0; d < Math.Min((int)work.dead_monster, defeated.Count); d++)
                    {
                        if (defeated[d] is not { } dead || dead.chara_id >= enemies.Count ||
                            enemies[dead.chara_id] is not { } foe) continue;
                        int? amount = null;
                        if (member is { level: > 0 } && manager.exp_table is { Count: >= 30 } table)
                            amount = table[ToranEncounterPlan.TableIndex(foe.level, member.level)];
                        credits.Add(new
                        {
                            code = dead.chara_id,
                            foe.id,
                            foe.level,
                            table = amount,
                            tier = Gsd2StoryEncounters.RewardTier(dead.chara_id, foe).ToString()
                        });
                    }
                }
                awards.Add(new
                {
                    slot = log.Slot(i),
                    level = member?.level,
                    xp = member?.exp,
                    award = xp[i],
                    credits
                });
            }
            log.Write("XP", new { stage, survivors = exit.nokori_player_kazu, defeated = work.dead_monster, awards });
        }, manager, supplied);

    internal static void Progress(GSD2.BattleManager manager, string stage) => Record((log, work) =>
    {
        log.Scan(work, stage);
        if (work.c_varia_dat is not { } members) return;
        for (int i = 0; i < Math.Min(log._players, members.Count); i++)
        {
            if (members[i] is not { } member) continue;
            var exit = stage == "results" ? work.exit_work : null;
            log.Write("PROGRESS", new
            {
                slot = log.Slot(i),
                stage,
                level = member.level,
                xp = member.exp,
                hp = member.now_hp,
                oldLevel = exit?.org_level is { } ol && i < ol.Count ? (int?)ol[i] : null,
                newLevel = exit?.new_level is { } nl && i < nl.Count ? (int?)nl[i] : null,
                oldXp = exit?.org_exp is { } ox && i < ox.Count ? (int?)ox[i] : null,
                newXp = exit?.new_exp is { } nx && i < nx.Count ? (int?)nx[i] : null,
                max = member.max_hp,
                mp = Bytes(member.mp),
                stats = Bytes(member.para)
            });
        }
    }, manager);
}
