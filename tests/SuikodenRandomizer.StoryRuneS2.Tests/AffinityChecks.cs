using System;
using System.Linq;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;

internal static class AffinityChecks
{
    internal static void Run(BattlePlayerCharacter hero, BattlePlayerCharacter guest, Action<bool, string> check,
        Action<byte, sbyte, Action> cast)
    {
        var roster = OldSrcBase.game_work.chara_data;
        var previous = roster.c_kotei_dat;
        var definitions = roster.c_kotei_dat = new(84);
        var donor = definitions[hero.chara_id] = new C_KOTEI_DAT { mon_zoku_aisyo = new(4) };
        donor.mon_zoku_aisyo[0] = 0x04; // Chuchura. Only Water is nonzero.
        var other = definitions[guest.chara_id] = new C_KOTEI_DAT { mon_zoku_aisyo = new(4) };
        var initial = Gsd2EquipmentRules.Unrestricted;
        try
        {
            foreach (bool enabled in new[] { false, true, false })
            {
                Gsd2EquipmentRules.Unrestricted = enabled;
                void Hit(int attribute, int power, int defense, int expected)
                {
                    int adjusted = Power(hero, attribute, power);
                    check(140 - defense + adjusted == expected, $"Unexpected damage for attribute {attribute}, unlock {enabled}.");
                }

                cast(2, 3, () => Hit(1, 900, 46, enabled ? 994 : 94)); // Rage, Final Flame
                cast(8, 2, () => Hit(4, 800, 46, enabled ? 894 : 94)); // Mother Earth, Earthquake
                cast(13, 1, () => Hit(8, 130, 57, enabled ? 213 : 83)); // Bright Shield, Shining Light
                check(Power(hero, 2, 100) == 80 && Power(hero, 2, 1) == 0, "Weak affinity or rounding changed.");
                check(donor.mon_zoku_aisyo.SequenceEqual(new byte[] { 4, 0, 0, 0 }), "Donor affinities changed.");
            }

            // This hero is in battle slot zero. The roster ID, not the slot, identifies the caster.
            Gsd2EquipmentRules.Unrestricted = true;
            int[] expectedPower = { 100, 140, 120, 100, 80, 120 };
            for (int attr = 1; attr <= 8; attr++)
            {
                int index = (attr - 1) / 2;
                for (int grade = 0; grade < expectedPower.Length; grade++)
                {
                    other.mon_zoku_aisyo[index] = (byte)((attr & 1) == 1 ? grade << 4 | 4 : 0x40 | grade);
                    check(Power(guest, attr, 100) == expectedPower[grade], $"Changed grade {grade} on attribute {attr}.");
                    check(Power(guest, (attr & 1) == 1 ? attr + 1 : attr - 1, 100) == 80, "Adjacent affinity changed.");
                }
            }

            // Keep nonstandard results, invalid attributes, and actors outside the roster untouched.
            check(Apply(hero, 1, 900, 121) == 121 && Apply(hero, 1, 900, -1) == -1, "An existing result was replaced.");
            check(Apply(hero, 0, 10, 0) == 0 && Apply(hero, 9, 10, 0) == 0, "Invalid element changed.");
            check(Apply(hero, 1, -1, 0) == 0 && Apply(hero, 1, 0, 0) == 0, "Nonpositive power changed.");
            foreach (byte id in new byte[] { 0, 84, 255 })
                check(Apply(new BattlePlayerCharacter { chara_id = id }, 1, 900, 0) == 0, "Invalid actor changed.");

            // Repeat after switching the table used by the same live caster.
            var replacement = definitions[hero.chara_id] = new C_KOTEI_DAT { mon_zoku_aisyo = new(4) };
            replacement.mon_zoku_aisyo[0] = 0x14;
            check(Power(hero, 1, 900) == 1260, "Stale affinity survived a donor change.");
            definitions[hero.chara_id] = donor;
            check(Power(hero, 1, 900) == 900, "The new zero affinity was missed.");
        }
        finally
        {
            Gsd2EquipmentRules.Unrestricted = initial;
            roster.c_kotei_dat = previous;
        }
    }

    private static int Power(BattlePlayerCharacter actor, int attribute, int power) =>
        Apply(actor, attribute, power, actor.CalcMagicDamageAtrbHosei(attribute, power));

    private static int Apply(BattlePlayerCharacter actor, int attribute, int power, int result)
    {
        S2RuneAffinity.Postfix(actor, attribute, power, ref result);
        return result;
    }
}
