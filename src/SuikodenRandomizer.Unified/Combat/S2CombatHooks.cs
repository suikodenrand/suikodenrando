extern alias GSD2;

using HarmonyLib;

namespace SuikodenRandomizer.Suikoden2Plugin.Combat;

// Installed under a separate Harmony owner. All observers are read-only,
// including the two sides of the existing XP and potch postfixes.
internal static class S2CombatHooks
{
    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleCharaInit))]
    internal static class Start
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleManager __instance)
            => S2BattleLog.Start(__instance);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleMakeInitialize))]
    internal static class Round
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Postfix(GSD2.BattleManager __instance, int __result)
        { if (__result == -1) S2BattleLog.Checkpoint(__instance, "round"); }
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.WinEnd))]
    internal static class Win
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleManager __instance)
            => S2BattleLog.Checkpoint(__instance, "win");
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.NotWinEnd))]
    internal static class Nonwin
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleManager __instance)
            => S2BattleLog.Checkpoint(__instance, "nonwin");
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.StorePlayerData))]
    internal static class Store
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleManager __instance)
            => S2BattleLog.Progress(__instance, "store");
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.battle_exit99))]
    internal static class RewardsComplete
    {
        // The game releases exit_work in this method.
        [HarmonyPrefix]
        internal static void Prefix(GSD2.BattleManager __instance)
            => S2BattleLog.Progress(__instance, "results");
    }

    [HarmonyPatch(typeof(GSD2.BATTLE_CHARA), nameof(GSD2.BATTLE_CHARA.BattleDamageDisp))]
    internal static class Popup
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BATTLE_CHARA __instance, ushort __0, int __1, bool __result)
            => S2BattleLog.Popup(__instance, __0, __1, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.BattleFree))]
    internal static class Free
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.BattleManager __instance)
            => S2BattleLog.Checkpoint(__instance, "free");
    }

    [HarmonyPatch(typeof(GSD2.BattleChapter), nameof(GSD2.BattleChapter.OnDestroy))]
    internal static class Destroy
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.BattleChapter __instance)
            => S2BattleLog.Destroy(__instance);
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.CalcMonsterDamage))]
    internal static class EnemyRoll
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, int __1, int __result)
            => S2BattleLog.Calculate(__instance, __0, __result, "enemy", __1);
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.CalcMonsterHangekiDamage))]
    internal static class Counter
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, int __result)
            => S2BattleLog.Calculate(__instance, __0, __result, "counter");
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.CalcPlayerDamage))]
    internal static class PlayerRoll
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __result)
            => S2BattleLog.Calculate(__instance, __0, __result, "player");
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCalcMagicDamage))]
    internal static class Spell
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, GSD2.MAGI_DATA __0, int __1, int __result)
            => S2BattleLog.Calculate(__instance, __1, __result, "spell", spell: __0);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCalcBouhatuDamage))]
    internal static class Backfire
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, GSD2.MAGI_DATA __0, int __1, int __result)
            => S2BattleLog.Calculate(__instance, __1, __result, "backfire", spell: __0);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCalcSpcDamage))]
    internal static class Special
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, GSD2.MAGI_DATA __0, int __1, int __result)
            => S2BattleLog.Calculate(__instance, __1, __result, "special", spell: __0);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerClacCombMagicDamage))]
    internal static class Combined
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __1, int __2, int __result)
            => S2BattleLog.Calculate(__instance, __1, __result, "combined", mode: __0, input: __2);
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.MonsterCriticalCheck))]
    internal static class EnemyCritical
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, bool __result)
            => S2BattleLog.Critical(__instance, __0, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerCriticalCheck))]
    internal static class PlayerCritical
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, bool __result)
            => S2BattleLog.Critical(__instance, __0, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.CalcMagicDamageAtrbHosei))]
    internal static class Affinity
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __1, int __result)
            => S2BattleLog.Affinity(__instance, __0, __1, __result);
    }

    [HarmonyPatch(typeof(GSD2.BattleMonsterCharacter), nameof(GSD2.BattleMonsterCharacter.MonsterHitCheck))]
    internal static class EnemyCheck
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattleMonsterCharacter __instance, int __0, bool __result)
            => S2BattleLog.HitCheck(__instance, __0, __result ? 1 : 0);
    }

    [HarmonyPatch(typeof(GSD2.BattlePlayerCharacter), nameof(GSD2.BattlePlayerCharacter.PlayerHitCheck))]
    internal static class PlayerCheck
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.BattlePlayerCharacter __instance, int __0, int __result)
            => S2BattleLog.HitCheck(__instance, __0, __result);
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.ReactionDataSetChara))]
    internal static class Playback
    {
        [HarmonyPostfix]
        internal static void Postfix(GSD2.PM_DATA __instance, int __0)
            => S2BattleLog.Playback(__instance, __0);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.calc_exp))]
    internal static class XpNative
    {
        [HarmonyPostfix, HarmonyPriority(Priority.First + 1)]
        internal static void Postfix(GSD2.BattleManager __instance, GSD2.BATTLE_WORK __0)
            => S2BattleLog.Rewards(__instance, __0, "native", true);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.calc_exp))]
    internal static class XpFinal
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last - 1)]
        internal static void Postfix(GSD2.BattleManager __instance, GSD2.BATTLE_WORK __0)
            => S2BattleLog.Rewards(__instance, __0, "final", true);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.get_monster_okane))]
    internal static class LootNative
    {
        [HarmonyPostfix, HarmonyPriority(Priority.First + 1)]
        internal static void Postfix(GSD2.BattleManager __instance, GSD2.BATTLE_WORK __0)
            => S2BattleLog.Rewards(__instance, __0, "native", false);
    }

    [HarmonyPatch(typeof(GSD2.BattleManager), nameof(GSD2.BattleManager.get_monster_okane))]
    internal static class LootFinal
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last - 1)]
        internal static void Postfix(GSD2.BattleManager __instance, GSD2.BATTLE_WORK __0)
            => S2BattleLog.Rewards(__instance, __0, "final", false);
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.DamageSetReActionData))]
    internal static class Hit
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.PM_DATA __instance, int __1, out S2BattleLog.Before? __state)
            => __state = S2BattleLog.Capture(__instance, __1);

        [HarmonyPostfix]
        internal static void Postfix(GSD2.ACTION_DATA __0, short __2, byte __3, byte __4, int __result, S2BattleLog.Before? __state)
            => S2BattleLog.Result(__state, __0, "HIT", __2, __result, __3, __4);
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.RecoverSetReActionData))]
    internal static class Heal
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.PM_DATA __instance, int __1, out S2BattleLog.Before? __state)
            => __state = S2BattleLog.Capture(__instance, __1);

        [HarmonyPostfix]
        internal static void Postfix(GSD2.ACTION_DATA __0, short __2, byte __3, int __result, S2BattleLog.Before? __state)
            => S2BattleLog.Result(__state, __0, "HEAL", __2, __result, __3);
    }

    [HarmonyPatch(typeof(GSD2.PM_DATA), nameof(GSD2.PM_DATA.DeadSetReactionData))]
    internal static class Death
    {
        [HarmonyPrefix]
        internal static void Prefix(GSD2.PM_DATA __instance, int __1, out S2BattleLog.Before? __state)
            => __state = S2BattleLog.Capture(__instance, __1);

        [HarmonyPostfix]
        internal static void Postfix(GSD2.ACTION_DATA __0, int __result, S2BattleLog.Before? __state)
            => S2BattleLog.Result(__state, __0, "DEATH", null, __result);
    }
}
