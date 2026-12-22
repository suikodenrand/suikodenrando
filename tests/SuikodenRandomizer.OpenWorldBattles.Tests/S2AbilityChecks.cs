using System;
using SuikodenRandomizer.Suikoden2Plugin;
using Ability = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Ability;
using S2 = SuikodenRandomizer.Suikoden2Plugin.Gsd2StoryEncounters;

internal static partial class Program
{
    private static void CheckSecondEffects(Ability kind, BattleManager manager, BATTLE_WORK work,
        BattlePlayerCharacter player, BattleMonsterCharacter foe, MONSTER_ATTACK_DATA move)
    {
        var monster = work.monster_data![1];
        var other = work.pm_data[2];
        var ordinary = work.pm_data[4];
        void Boundary(bool checkGuards = false)
        {
            work.battle_kaisuu++;
            if (checkGuards) CheckRecoveryGuards(manager, work, player, foe);
            S2EliteRecovery.Postfix(manager, -1);
            S2EliteRecovery.Postfix(manager, -1);
        }

        // Run the live adapter on both sides of the native elemental adjustment.
        // An S2 enemy's disp_hp can remain at its original value for several rounds.
        int Hit(int target, short amount, byte element = 0, bool magic = false, bool raw = false, int roll = 0)
        {
            PM_DATA source = target == 0 ? foe : player;
            if (!raw)
            {
                if (source == foe) S2.EnemyAttack.Postfix(foe, target, 0, amount);
                else if (magic) S2.Spell.Postfix(player, target, amount);
                else S2.Physical.Postfix(player, target, roll > 0 ? roll : amount);
            }
            S2.VariantHit.Prefix(source, target, ref amount, element, out var state);
            var victim = work.pm_data[target];
            int actual = amount;
            if (target != 0 && (element & 128) == 0)
            {
                var data = work.monster_data[victim.chara_id];
                actual = (data.seishitsu_flg & 256) != 0 ? 0 : data.aisyo[element & 15] switch
                {
                    1 => amount * 2,
                    2 => amount / 2,
                    3 => 0,
                    _ => amount
                };
            }
            victim.hp = Math.Max(0, victim.hp - actual);
            S2.VariantHit.Postfix(target, state, true);
            return actual;
        }

        switch (kind)
        {
            case Ability.Armored:
                Check(foe.hp == 80 && Hit(1, 44) == 37 && Hit(1, 41) == 34 && foe.hp == 9,
                    "Armored failed against neutral physical hits with status resistance 3.");
                Check(Hit(2, 117, roll: 39) == 99 && Hit(3, 20, magic: true) == 20 && Hit(4, 20) == 20,
                    "Armored critical, spell or ordinary target.");
                monster.aisyo[0] = 3;
                Check(Hit(3, 20) == 0 && Hit(3, 20, 128) == 17, "S2 elemental immunity or bypass.");
                monster.seishitsu_flg = 256;
                Check(Hit(3, 20) == 0, "S2 full immunity.");
                monster.seishitsu_flg = 0;
                monster.aisyo[0] = 0;
                Check(Hit(3, 20, raw: true) == 20, "An immune hit left a physical roll for a raw effect.");
                break;
            case Ability.SpellResistant:
                Check(Hit(1, 100, 10, true) == 80 && Hit(1, 100) == 100, "Spell Resistant used the status table.");
                monster.aisyo[5] = 1;
                monster.aisyo[6] = 2;
                Check(Hit(1, 100, 5, true) == 160 && Hit(1, 100, 6, true) == 40, "S2 weakness or half resistance applied twice.");
                S2.Combined.Postfix(player, 1, 100);
                Check(Hit(1, 100, 4, raw: true) == 80, "Combined spell bypassed Spell Resistant.");
                break;
            case Ability.QuickReflexes:
                int misses = 0;
                for (int i = 0; i < 128; i++)
                {
                    int hit = 1;
                    S2.Accuracy.Postfix(player, 1, ref hit);
                    if (hit == 0) misses++;
                }
                Check(misses is > 0 and < 128, "Quick Reflexes never or always dodged.");
                break;
            case Ability.Stubborn:
                int resisted = 0;
                for (int i = 0; i < 64; i++)
                    if (!S2.Ailment.Prefix(foe, 1)) resisted++;
                Check(resisted is > 0 and < 64 && S2.Ailment.Prefix(foe, 2) && S2.Ailment.Prefix(player, 1),
                    "Stubborn did not limit itself to eligible enemies and ailments.");
                break;
            case Ability.Regenerating:
                work.pm_data[3].hp = 0;
                foreach (int expected in new[] { 30, 26, 22, 17 })
                {
                    foe.disp_hp = 34;
                    Hit(1, 5, raw: true);
                    Boundary(checkGuards: expected == 30);
                    Check(foe.hp == expected && other.hp == 34 && work.pm_data[3].hp == 0,
                        $"Regenerating expected {expected} HP with a stale display, got {foe.hp}.");
                    if (expected != 17) Check(foe.disp_hp == expected, "S2 recovery left the display stale.");
                }
                break;
            case Ability.Protective:
            case Ability.Guardian:
                other.hp = work.pm_data[3].hp = 0;
                int covered = kind == Ability.Guardian ? 50 : 25;
                Check(Hit(4, 100) == 100 - covered && foe.hp == foe.max_hp - covered && Hit(4, 100) == 100,
                    $"{kind} did not pay once for an ally.");
                Boundary();
                Check(Hit(4, 100) == (kind == Ability.Guardian ? 50 : 100), $"{kind} reset at the wrong time.");
                break;
            case Ability.Vengeful:
                Check(Hit(0, 100) == 100, "Vengeful started before a loss.");
                other.hp = 0;
                Check(Hit(0, 100) == 105, "Vengeful failed to respond to a loss.");
                break;
            case Ability.Aggressive:
                Check(Hit(1, 100) == 115 && Hit(0, 100) == 105 && Hit(0, 100, raw: true) == 100,
                    "Aggressive vulnerability, area cap or raw hit changed.");
                move.attack_type = 2;
                Check(Hit(0, 100) == 100, "Aggressive boosted a special.");
                break;
            case Ability.SecondWind:
                foe.hp = 600;
                other.hp = other.disp_hp = 700;
                Boundary();
                Boundary();
                Check(foe.hp == 750 && foe.disp_hp == 750 && other.hp == 850, "Second Wind recovery missed or repeated.");
                break;
            case Ability.Adaptive:
                Check(Hit(1, 100) == 100 && Hit(1, 100) == 75 && Hit(2, 100) == 100 &&
                    Hit(1, 100, 5, true) == 100 && Hit(1, 100, 5, true) == 75, "Adaptive type or actor mismatch.");
                Boundary();
                Check(Hit(1, 100, 5, true) == 100, "Adaptive persisted into another round.");
                break;
            case Ability.Unyielding:
                Check(Hit(1, 1800) == 1499 && Hit(1, 50) == 50 && Hit(2, 1800) == 1499, "Unyielding failed.");
                break;
            case Ability.Commander:
                ordinary.calc_para[2] = 50;
                Check(Hit(4, 100) == 95 && Hit(4, 100, magic: true) == 100, "Commander did not protect an ally exactly once.");
                foe.hp = other.hp = work.pm_data[3].hp = 0;
                Check(Hit(4, 100) == 100, "Commander buff survived the last Commander.");
                break;
            case Ability.Martyr:
                foe.hp = 0;
                other.hp = ordinary.hp = 500;
                Boundary();
                Boundary();
                Check(foe.hp == 0 && other.hp == 650 && ordinary.hp == 600, "Martyr skipped, revived or paid twice.");
                break;
            case Ability.Enraged:
                foe.hp = 400;
                Check(Hit(1, 100) == 120 && Hit(0, 100) == 105, "Enraged vulnerability or area cap failed.");
                break;
            case Ability.Thorns:
                player.hp = 850;
                Hit(1, 900);
                Check(player.hp == 800 && player.disp_hp == 950, "Thorns lost pending player damage or exceeded the cap.");
                break;
            case Ability.Vampiric:
                foe.hp = 500;
                Hit(0, 500);
                Boundary();
                Boundary();
                Check(foe.hp == 575 && foe.disp_hp == 575, "Vampiric skipped or exceeded the round cap.");
                break;
            case Ability.ChargedStrike:
                bool success = true;
                S2.Charge.Postfix(foe, 0, move, ref success);
                Check(!success && S2.AbilityName(1, foe.Pointer, monster)!.Contains("ready"), "S2 charge missing.");
                Boundary();
                Check(Hit(0, 100) == 130 && Hit(0, 100) == 100, "S2 charge repeated.");
                break;
            default:
                throw new InvalidOperationException("Missing S2 ability check for " + kind);
        }
    }

    private static void CheckRecoveryGuards(BattleManager manager, BATTLE_WORK work, PM_DATA player, PM_DATA foe)
    {
        // All of these visits are ineligible. The real boundary for this same
        // round must still pay once when the last pending action is gone.
        S2EliteRecovery.Postfix(manager, 0);
        work.battle_phase_no = 3;
        S2EliteRecovery.Postfix(manager, -1);
        work.battle_phase_no = 4;
        work.action_top = new();
        S2EliteRecovery.Postfix(manager, -1);
        work.action_top = null;
        work.action_sp = new();
        S2EliteRecovery.Postfix(manager, -1);
        work.action_sp = null;
        work.flg_table![2] = true;
        S2EliteRecovery.Postfix(manager, -1);
        work.flg_table[2] = false;
        work.monster_party_index++;
        S2EliteRecovery.Postfix(manager, -1);
        work.monster_party_index--;
        player.hp = 0;
        S2EliteRecovery.Postfix(manager, -1);
        player.hp = player.max_hp;
        Check(foe.hp == 29 && foe.disp_hp == 34, "S2 healed early, during playback, after defeat or in another formation.");
    }
}
