using System;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranEncounterPlan
{
    // Native row 0 of each bank is a one-combatant, ordinary-victory
    // formation with seven zero formation callbacks. Sonya uses actor code 2;
    // Shell Venus uses code 1 of their shared definition array.
    private static readonly string[] ExpandedBossBanks =
        [.. BossBanks, "vs1_map_06_battle_01", "vs1_map_02_battle_01"];

    internal static bool IsCompatibleBoss(string bank, bool expanded) =>
        Array.IndexOf(expanded ? ExpandedBossBanks : BossBanks, bank) >= 0;

    internal static int BossActorCode(string bank) => bank == "vs1_map_02_battle_01" ? 2 : 1;

    internal static string BossActorId(string bank) => bank switch
    {
        "vs1_map_06_battle_01" => "vs1_map_02_battle_01_monster_data_00",
        "vs1_map_02_battle_01" => "vs1_map_02_battle_01_monster_data_01",
        _ => bank + "_monster_data_00"
    };

    private static string[] ExpandedOrder(string seed, string domain, bool noFixedPoints)
    {
        var order = (string[])ExpandedBossBanks.Clone();
        var roll = Digest(seed, domain, "");
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = roll[i] % (noFixedPoints ? i : i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        return order;
    }

    internal static Encounter ExpandedBoss(string seed, string source) =>
        new(ExpandedOrder(seed, "expanded-bosses-v6", noFixedPoints: true)[Array.IndexOf(ExpandedBossBanks, source)], 0);

    private static Warden ExpandedGuardian(string seed, int stars)
    {
        var order = ExpandedOrder(seed, "seal-guardians-v6", noFixedPoints: false);
        return new(order[stars - 1], Colors[stars - 1].Name, Colors[stars - 1].Rgb);
    }

    internal static Warden FortressGuardian(string seed, int seal, bool expanded = false)
    {
        int style = FortressStyle(seed, seal);
        var guardian = Guardian(seed, style, expanded);
        if (!expanded || seal != 0) return guardian;
        // An optional eighth fight must reuse a form. Use a separate seed
        // stream, never the same form/color combination as a seal warden.
        int offset = 1 + Digest(seed, "fortress-form-v6", "")[0] % (ExpandedBossBanks.Length - 1);
        var other = ExpandedGuardian(seed, 1 + (style - 1 + offset) % ExpandedBossBanks.Length);
        return new(other.Bank, guardian.Color, guardian.Rgb);
    }
}
