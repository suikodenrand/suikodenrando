using System;
using System.Reflection;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// Suikoden Fix installs four independent victory postfixes. Preserve each one's
// native behavior unless the currently admitted campaign owns that reward.
internal static class CampaignFixRewards
{
    internal static void Install(ManualLogSource log)
    {
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(OpenWorldFixBackups.FixGuid, out var fix) || fix.Instance is null) return;
        var assembly = fix.Instance.GetType().Assembly;
        var harmony = new Harmony(UnifiedPlugin.PluginGuid + ".fixRewards");
        try
        {
            Gate("ExperienceMultiplierPatch", "GSD1_CalcExperience", nameof(AllowS1Experience));
            Gate("MoneyMultiplierPatch", "GSD1_GetMonsterMoney", nameof(AllowS1Potch));
            Gate("ExperienceMultiplierPatch", "GSD2_CalcExperience", nameof(AllowS2Experience));
            Gate("MoneyMultiplierPatch", "GSD2_GetMonsterMoney", nameof(AllowS2Potch));
        }
        catch (Exception error) { log.LogWarning("Could not configure Suikoden Fix reward compatibility: " + error.Message); }

        void Gate(string type, string method, string condition)
        {
            var target = assembly.GetType("Suikoden_Fix.Patches." + type)?.GetMethod(method,
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (target is not null) harmony.Patch(target, prefix: new HarmonyMethod(typeof(CampaignFixRewards), condition));
        }
    }

    private static bool AllowS1Experience() => AvatarRuntime.Current is not { IsAdmitted: true } run || run.CampaignRules.ExperienceMultiplier == 1;
    private static bool AllowS1Potch() => AvatarRuntime.Current is not { IsAdmitted: true } run || run.CampaignRules.PotchMultiplier == 1;
    private static bool AllowS2Experience() => Gsd2Runtime.Current is not { IsAdmitted: true } run || run.CampaignRules.ExperienceMultiplier == 1;
    private static bool AllowS2Potch() => Gsd2Runtime.Current is not { IsAdmitted: true } run || run.CampaignRules.PotchMultiplier == 1;
}
