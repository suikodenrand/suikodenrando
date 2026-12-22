using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    internal enum Ability
    {
        None, Armored, SpellResistant, QuickReflexes, Stubborn, Regenerating, Protective, Vengeful, Aggressive,
        SecondWind, Adaptive, Unyielding, Commander, Guardian, Martyr, Enraged, Thorns, Vampiric, ChargedStrike
    }

    internal readonly record struct Trait(Ability Kind, int Level, uint Seed)
    {
        internal string Name => Kind switch
        {
            Ability.None => "",
            Ability.SpellResistant => "Spell Resistant",
            Ability.QuickReflexes => "Quick Reflexes",
            Ability.SecondWind => "Second Wind",
            Ability.ChargedStrike => "Charged Strike",
            _ => Kind.ToString()
        };

        internal int OffensiveLimit => Level switch { <= 10 => 0, <= 20 => 5, <= 35 => 10, _ => 30 };
    }

    internal static bool NormalPhysical(byte type, byte probability, ushort attack, ushort flags) =>
        type == 1 && probability > 0 && attack > 0 && (flags & 0x10) != 0;

    // A separate stream keeps the existing formation, rank and rewards stable.
    // The local formation sets the gate even with a late donor or custom scaling.
    internal static Trait AbilityFor(bool enabled, Tier rank, string seed, bool second, string bank,
        int row, string species, int localLevel, bool boss, bool allies, bool physical = true)
    {
        if (!enabled || rank == Tier.Ordinary) return default;
        int level = localLevel is >= 1 and <= 99 ? localLevel : 1;
        Span<Ability> pool = stackalloc Ability[10];
        int count = 0;
        if (rank == Tier.Veteran)
        {
            pool[count++] = Ability.Armored;
            pool[count++] = Ability.SpellResistant;
            if (!boss)
            {
                pool[count++] = Ability.QuickReflexes;
                pool[count++] = Ability.Stubborn;
                pool[count++] = Ability.Regenerating;
                if (level > 10 && allies)
                {
                    pool[count++] = Ability.Protective;
                    if (physical) pool[count++] = Ability.Vengeful;
                }
                if (level > 10 && physical) pool[count++] = Ability.Aggressive;
            }
        }
        else
        {
            pool[count++] = Ability.Adaptive;
            if (level > 10 && physical) pool[count++] = Ability.Enraged;
            if (!boss)
            {
                pool[count++] = Ability.SecondWind;
                pool[count++] = Ability.Unyielding;
                if (level > 10 && allies)
                {
                    pool[count++] = Ability.Commander;
                    pool[count++] = Ability.Guardian;
                    pool[count++] = Ability.Martyr;
                }
                if (level > 20)
                {
                    pool[count++] = Ability.Thorns;
                    if (physical) pool[count++] = Ability.Vampiric;
                }
                if (level > 35 && physical) pool[count++] = Ability.ChargedStrike;
            }
        }
        var roll = Digest(seed, second ? "s2-abilities-v1" : "s1-abilities-v1",
            FormattableString.Invariant($"{bank}/{row}/{species}"));
        uint chanceSeed = (uint)(roll[1] | roll[2] << 8 | roll[3] << 16 | roll[4] << 24);
        return new(pool[roll[0] % count], level, chanceSeed);
    }
}
