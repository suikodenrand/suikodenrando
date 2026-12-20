using System;
using UnityEngine;
using Tier = SuikodenRandomizer.AvatarPlugin.ToranEncounterPlan.Tier;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    // The native renderer forwards floating point colour to the material.
    // Modulate the original animation colour each draw, never our last tint.
    internal static Color Highlight(Color current, Tier rank, double seconds)
    {
        if (rank == Tier.Ordinary || current.a <= 0 ||
            Math.Abs(current.r - current.g) > 0.08f || Math.Abs(current.b - current.g) > 0.08f)
            return current; // Respect damage flashes and status colours.
        float wave = 0.5f + 0.5f * (float)Math.Sin(seconds * Math.PI);
        return rank switch
        {
            Tier.Veteran => new Color(current.r * (1.28f + 0.42f * wave), current.g * (0.68f + 0.25f * wave),
                current.b * (0.20f + 0.12f * wave), current.a),
            Tier.Elite => new Color(current.r * (0.94f + 0.36f * wave), current.g * (0.34f + 0.22f * wave),
                current.b * (1.37f + 0.43f * wave), current.a),
            _ => current
        };
    }
}
