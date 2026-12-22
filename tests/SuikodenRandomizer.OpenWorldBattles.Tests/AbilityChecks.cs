using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Suikoden2Plugin;
using Ability = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Ability;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;
using Strike = SuikodenRandomizer.AvatarPlugin.VariantBattle.Strike;

internal static partial class Program
{
    private static void CheckVariantAbilities()
    {
        Check(OpenWorldOptions.ReadExtras(k => k == "VariantAbilities") == CampaignExtras.None,
            "A dormant preference changed a non-variant run.");
        var optOut = Profile(SevenSealsDifficulty.Original, OpenWorldOptions.ReadExtras(k => k == "EnemyVariants")).Options;
        Check(!optOut.LegacyEliteRecovery && !optOut.VariantAbilities && optOut.Variants(false), "Opt-out retained a special.");
        foreach (bool second in new[] { false, true })
        {
            var all = new HashSet<Ability>();
            foreach (var rank in new[] { Tier.Veteran, Tier.Elite })
                foreach (var level in new[] { 0, 1, 10, 11, 20, 21, 35, 36, 99 })
                    foreach (bool boss in new[] { false, true })
                        foreach (bool allies in new[] { false, true })
                            for (int i = 0; i < 128; i++)
                            {
                                var roll = ToranEncounterPlan.AbilityFor(true, rank, "seed" + i, second, "local", 2, "donor", level, boss, allies);
                                Check(roll == ToranEncounterPlan.AbilityFor(true, rank, "seed" + i, second, "local", 2, "donor", level, boss, allies)
                                    && !string.IsNullOrWhiteSpace(roll.Name), "Unstable or blank ability.");
                                all.Add(roll.Kind);
                                var caster = ToranEncounterPlan.AbilityFor(true, rank, "seed" + i, true, "local", 2, "donor", level, boss, allies, false);
                                Check(caster.Kind is not (Ability.Vengeful or Ability.Aggressive or Ability.Enraged or Ability.Vampiric or Ability.ChargedStrike),
                                    "A caster without a normal attack received a physical bonus.");
                                bool support = roll.Kind is Ability.Martyr or Ability.Guardian or Ability.Commander or Ability.Protective or Ability.Vengeful;
                                Check((rank == Tier.Veteran) == (roll.Kind < Ability.SecondWind), "Wrong rank pool.");
                                if (boss) Check(roll.Kind is Ability.Armored or Ability.SpellResistant or Ability.Adaptive or Ability.Enraged,
                                    "Unsafe boss ability.");
                                if (!allies) Check(!support, "Solo opponent rolled an ally ability.");
                                if (level <= 10) Check(!support && roll.Kind is not (Ability.Enraged or Ability.Aggressive), "Early offense or support.");
                                if (level <= 20) Check(roll.Kind is not (Ability.Thorns or Ability.Vampiric), "Early reflection or drain.");
                                if (level <= 35) Check(roll.Kind != Ability.ChargedStrike, "Early charge.");
                            }
            Check(all.Count == 18 && !all.Contains(Ability.None), "Not all 18 abilities can roll.");
            Check(ToranEncounterPlan.AbilityFor(false, Tier.Elite, "", second, "", 0, "", 99, false, true) == default &&
                ToranEncounterPlan.AbilityFor(true, Tier.Ordinary, "", second, "", 0, "", 99, false, true) == default,
                "Opt-out or ordinary enemies gained attacks.");
        }

        static VariantBattle Battle(Ability kind, int level = 50, int hp = 1000, Ability ally = Ability.None)
        {
            var b = new VariantBattle();
            b.Assign(1, new(kind, level, 123));
            b.Assign(2, new(ally, level, 456));
            Check(b.Begin((IntPtr)9, 1, 3, 1) &&
                b.Sync(0, (IntPtr)1, 0, 1000, 1000, 100, 999, false) &&
                b.Sync(1, (IntPtr)2, 1, hp, 1000, 100, hp - 1, false) &&
                b.Sync(2, (IntPtr)3, 2, 1000, 1000, 100, 999, false), "Slot binding failed.");
            return b;
        }
        static int StrikeAt(VariantBattle battle, int source, int target, Strike kind = Strike.Physical, int amount = 100)
        {
            battle.Roll(source, target, kind, amount);
            var hit = battle.Prepare(source, target, amount);
            battle.Commit(hit, hit.Requested, (_, _) => { });
            return hit == default ? amount : hit.Requested;
        }
        foreach (var (level, cap) in new[] { (10, 0), (11, 5), (20, 5), (21, 10), (35, 10), (36, 15) })
        {
            var b = Battle(Ability.Enraged, level, 299);
            Check(StrikeAt(b, 1, 0) == 100 + cap && StrikeAt(b, 0, 1) == 120 && b.Prepare(1, 0, 100) == default,
                "Enrage crossed an area gate or affected an unclassified move.");
            b.Roll(1, 0, Strike.Physical, 120);
            Check(b.Prepare(1, 0, 300) == default && b.Prepare(1, 0, 120) == default, "Stale roll boosted fixed damage.");
        }
        var armor = Battle(Ability.Armored, ally: Ability.SpellResistant);
        Check(StrikeAt(armor, 0, 1) == 85 && StrikeAt(armor, 0, 2, Strike.Magic) == 80 &&
            StrikeAt(armor, 0, 1, Strike.Magic) == 100 && StrikeAt(armor, 0, 2) == 100, "Resistance types crossed.");
        var adaptive = Battle(Ability.Adaptive);
        Check(StrikeAt(adaptive, 0, 1) == 100 && StrikeAt(adaptive, 0, 1) == 75 &&
            StrikeAt(adaptive, 0, 1, Strike.Magic) == 100 && StrikeAt(adaptive, 0, 1, Strike.Magic) == 75 &&
            adaptive.Begin((IntPtr)9, 1, 3, 2) && StrikeAt(adaptive, 0, 1, Strike.Magic) == 100, "Adaptive reset failed.");
        var aggressive = Battle(Ability.Aggressive);
        Check(StrikeAt(aggressive, 1, 0) == 110 && StrikeAt(aggressive, 0, 1) == 115 &&
            StrikeAt(aggressive, 1, 0, Strike.Magic) == 100, "Aggressive traded the wrong damage.");
        var protect = Battle(Ability.Protective);
        var guard = Battle(Ability.Guardian);
        Check(StrikeAt(protect, 0, 2) == 75 && StrikeAt(protect, 0, 2) == 100 && StrikeAt(guard, 0, 2) == 50 &&
            StrikeAt(guard, 0, 2) == 100 && guard.Begin((IntPtr)9, 1, 3, 2) && StrikeAt(guard, 0, 2) == 50,
            "Guardian or Protective repeated on the wrong schedule.");
        Check(StrikeAt(Battle(Ability.Commander), 0, 2) == 90, "Missing command defense.");
        var danger = Battle(Ability.Thorns, ally: Ability.Vampiric);
        int cost = 0, gains = 0;
        danger.Boundary((_, _) => { });
        danger.Sync(2, (IntPtr)3, 2, 600, 1000, 100, 599, false);
        for (int i = 0; i < 12; i++)
        {
            danger.Roll(0, 1, Strike.Physical, 100);
            var hit = danger.Prepare(0, 1, 100);
            danger.Commit(hit, 100, (index, amount) => cost += index == 0 ? amount : 10000);
            StrikeAt(danger, 2, 0);
        }
        Check(danger.Begin((IntPtr)9, 1, 3, 2), "New round rejected.");
        danger.Boundary((index, gain) => gains += index == 2 ? gain : 10000);
        danger.Sync(0, (IntPtr)1, 0, 1, 1000, 100, 999, false);
        danger.Roll(0, 1, Strike.Physical, 100);
        danger.Commit(danger.Prepare(0, 1, 100), 100, (_, amount) => cost += amount);
        Check(cost == 50 && gains == 50, "Reflection or drain exceeded the cap or killed a player.");
        var heals = Battle(Ability.Regenerating, hp: 300, ally: Ability.SecondWind);
        heals.Boundary((_, _) => { });
        heals.Sync(2, (IntPtr)3, 2, 500, 1000, 100, 499, false);
        gains = 0;
        for (int i = 2; i < 7; i++)
        {
            heals.Begin((IntPtr)9, 1, 3, i);
            heals.Boundary((_, gain) => gains += gain);
            heals.Boundary((_, gain) => gains += gain);
        }
        Check(gains == 190, "Recovery occurred twice, too often or missed its threshold.");
        var allyLoss = Battle(Ability.Vengeful, hp: 500, ally: Ability.Martyr);
        Check(StrikeAt(allyLoss, 1, 0) == 100, "Premature Vengeful.");
        allyLoss.Sync(2, (IntPtr)3, 2, 0, 1000, 100, 0, true);
        gains = 0;
        allyLoss.Boundary((slot, gain) => gains += slot == 1 ? gain : 10000);
        Check(gains == 100 && StrikeAt(allyLoss, 1, 0) == 110, "Martyr revived an actor or Vengeful failed.");
        var charge = Battle(Ability.ChargedStrike);
        Check(charge.Miss(1, 0, true) && charge.Name(1, (IntPtr)2)!.Contains("ready") &&
            charge.Begin((IntPtr)9, 1, 3, 2) && !charge.Miss(1, 0, true) && StrikeAt(charge, 1, 0) == 130 &&
            StrikeAt(charge, 1, 0) == 100 && !charge.Miss(1, 0, true), "Charge telegraph or one-hit limit failed.");
        var evade = Battle(Ability.QuickReflexes, ally: Ability.Stubborn);
        Check(Enumerable.Range(0, 2000).Count(_ => evade.Miss(0, 1, false)) is > 130 and < 275 &&
            Enumerable.Range(0, 2000).Count(_ => evade.Resist(2)) is > 890 and < 1110 && !evade.Resist(0),
            "Ailment or evasion stream failed.");
        Check(!evade.Begin((IntPtr)10, 1, 3, 2) && !evade.Sync(1, (IntPtr)77, 1, 800, 1000, 0, 0, false),
            "Stale ability followed a new battle or slot.");
        CheckAbilityHooks();
        Console.WriteLine("Variant Abilities passed for both engines, all 18 abilities, level gates, boss pools and native hit fixtures.");
    }
}
