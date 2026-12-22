using System.Collections.Generic;
using SuikodenRandomizer.Core.Discovery;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;
using Strength = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Strength;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class SpoilerCatalog
{
    internal static string TierName(string name, Tier tier) => tier switch
    {
        Tier.Veteran => name + " · Veteran (amber)",
        Tier.Elite => name + " · Elite (violet)",
        _ => name
    };

    internal static string TraitName(string name, Tier tier, ToranEncounterPlan.Trait trait) =>
        TierName(trait.Kind == ToranEncounterPlan.Ability.None ? name : trait.Name + " " + name, tier);

    internal static Tier FirstTier(OpenWorldOptions rules, string seed, Bank bank, int row, string species, bool palace = false)
    {
        var group = bank.Formation(row);
        bool boss = !group.Regular && !palace;
        if (!rules.Variants(boss) || !group.Ordinary || boss && (row != 0 || !ToranEncounterPlan.IsCompatibleBoss(bank.Id, true)) ||
            rules.SevenSealsV12 && ToranEncounterPlan.IsTraining(bank.Id, row)) return Tier.Ordinary;
        return ToranEncounterPlan.Variant(seed, false, bank.Id, row, species);
    }

    internal static Strength TierStrength(OpenWorldOptions options, Strength basis, Tier tier, bool boss, bool late, bool second = false)
    {
        if (tier == Tier.Ordinary) return basis;
        ushort[] values = (ushort[])basis.Stats.Clone();
        values[0] = ToranEncounterPlan.VariantStat(values[0], tier, true,
            ToranEncounterPlan.HpLimit(options, boss, late ? 99 : 1, second));
        for (int i = 1; i < values.Length; i++)
            if (!(second ? i is 1 or 2 : ToranEncounterPlan.IsAttackAttribute(i - 1)))
                values[i] = ToranEncounterPlan.VariantStat(values[i], tier, false, 999);
        return new(basis.Level, values);
    }

    internal static IEnumerable<(bool Active, string Setting, string Details)> VariantSettings(OpenWorldOptions rules)
    {
        if (!rules.StoryProfiles && rules.Extras == CampaignExtras.None) yield break;
        static string On(bool enabled) => enabled ? "On" : "Off";
        yield return (rules.ShuffleRecruitGrowth, "Shuffle growth rates", On(rules.ShuffleRecruitGrowth));
        yield return (rules.IndependentRecruitStats, "Roll each starting stat", On(rules.IndependentRecruitStats));
        yield return (rules.ExpandedRecruitItems, "Wider starting item pool", On(rules.ExpandedRecruitItems));
        if (rules.StoryProfiles) yield return (rules.MoreBosses, "More boss opponents", On(rules.MoreBosses));
        yield return (rules.MixedFormations, "Mix formation types", On(rules.MixedFormations));
        yield return (rules.UsesProfileStats && rules.WiderStats, "Wider difficulty ranges", rules.UsesProfileStats ? On(rules.WiderStats) : "Inactive in Custom");
        yield return (rules.Variants(false), "Enemy variants", On(rules.Variants(false)));
        yield return (rules.Variants(true), "Boss variants", On(rules.Variants(true)));
        if (!rules.Variants(false) && !rules.Variants(true)) yield break;
        yield return (rules.VariantAbilities, "Variant Abilities", rules.VariantAbilities
            ? "One seeded ability per variant. Local levels 1–10, 11–20 and 21–35 cap offensive bonuses at 0%, 5% and 10%. Bosses use a separate set."
            : "Off");
        yield return (true, "Veteran · amber", "+25% HP, +10% non-attack traits, +25% XP contribution and +50% potch.");
        yield return (true, "Elite · violet", "+50% HP, +20% non-attack traits, +50% XP contribution and double potch." +
            (rules.LegacyEliteRecovery ? " In ordinary fights an injured elite can recover 10% HP once at half health or below." : ""));
        yield return (true, "Variant limits", "Native attack stats stay unchanged by the tier. HP and stat limits still apply. " +
            "Rare drop slots with a rate of 1–5 gain 50% for veterans or 100% for elites, rounded up. " +
            "Only credited enemies add XP after any ceiling. The selected reward multipliers still apply. " +
            "Suikoden I rounds veteran potch up to an even amount.");
        if (rules.Variants(true)) yield return (true, "Rare boss orbs",
            "Eligible veteran and elite bosses without a rare drop can gain an orb chance of about 2% or 4%. Guaranteed and scripted rewards stay unchanged.");
    }
}
