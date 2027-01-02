using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace SolidWallCohesion
{
    internal static class PreventEqualDefenderRetreatTacticPatch
    {
        internal static bool IsDefensiveRetreatTactic(TacticComponent tactic)
        {
            return tactic is TacticDefensiveEngagement ||
                   tactic is TacticDefensiveLine ||
                   tactic is TacticDefensiveRing ||
                   tactic is TacticHoldChokePoint ||
                   tactic is TacticCoordinatedRetreat;
        }

        internal static bool IsTeamEqualOrAdvantaged(Team team)
        {
            if (Mission.Current == null || !Mission.Current.IsFieldBattle || team == null || !team.IsValid || Mission.Current.Teams == null)
            {
                return false;
            }

            float allyPower = 0f;
            float enemyPower = 0f;
            var teams = Mission.Current.Teams;
            for (int t = 0; t < teams.Count; t++)
            {
                Team other = teams[t];
                if (other == null || !other.IsValid || other.FormationsIncludingEmpty == null)
                {
                    continue;
                }
                bool isAlly = other == team || !team.IsEnemyOf(other);
                var forms = other.FormationsIncludingEmpty;
                for (int f = 0; f < forms.Count; f++)
                {
                    Formation form = forms[f];
                    if (form == null || form.CountOfUnits <= 0 || form.QuerySystem == null)
                    {
                        continue;
                    }
                    if (isAlly)
                    {
                        allyPower += form.QuerySystem.FormationPower;
                    }
                    else
                    {
                        enemyPower += form.QuerySystem.FormationPower;
                    }
                }
            }

            return enemyPower > 0.01f && allyPower >= enemyPower * 0.80f;
        }

        internal static readonly PropertyInfo TeamAICurrentTacticProp =
            typeof(TeamAIComponent).GetProperty("CurrentTactic", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        internal static void EnsureEqualTeamNotStuckInRetreatTactic(Team team)
        {
            if (team == null || !team.IsValid || team.TeamAI == null || TeamAICurrentTacticProp == null)
            {
                return;
            }
            if (!IsTeamEqualOrAdvantaged(team))
            {
                return;
            }
            TacticComponent curTactic = TeamAICurrentTacticProp.GetValue(team.TeamAI, null) as TacticComponent;
            if (curTactic == null || IsDefensiveRetreatTactic(curTactic))
            {
                // ResetTactic(false) clears CurrentTactic = null BEFORE choosing, bypassing RBMAI.Tactics+TacticDwell.Prefix!
                team.TeamAI.ResetTactic(false);
            }
        }

        internal static void SuppressRetreatTacticIfNotOutnumbered(TacticComponent tactic, ref float weight)
        {
            try
            {
                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && !cfg.EnableMod)
                {
                    return;
                }
                if (tactic != null && IsTeamEqualOrAdvantaged(tactic.Team))
                {
                    weight = 0f;
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("PreventEqualDefenderRetreatTacticPatch error: " + ex);
            }
        }
    }

    // Priority -100 ensures this ALWAYS runs AFTER RBMAI.TacticSelection+TacticWeightPatch (Priority 0 / Last)!
    [HarmonyPatch(typeof(TacticDefensiveEngagement), "GetTacticWeight")]
    internal static class TacticDefensiveEngagementWeightPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(-100)]
        private static void Postfix(TacticDefensiveEngagement __instance, ref float __result)
        {
            PreventEqualDefenderRetreatTacticPatch.SuppressRetreatTacticIfNotOutnumbered(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(TacticDefensiveLine), "GetTacticWeight")]
    internal static class TacticDefensiveLineWeightPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(-100)]
        private static void Postfix(TacticDefensiveLine __instance, ref float __result)
        {
            PreventEqualDefenderRetreatTacticPatch.SuppressRetreatTacticIfNotOutnumbered(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(TacticDefensiveRing), "GetTacticWeight")]
    internal static class TacticDefensiveRingWeightPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(-100)]
        private static void Postfix(TacticDefensiveRing __instance, ref float __result)
        {
            PreventEqualDefenderRetreatTacticPatch.SuppressRetreatTacticIfNotOutnumbered(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(TacticHoldChokePoint), "GetTacticWeight")]
    internal static class TacticHoldChokePointWeightPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(-100)]
        private static void Postfix(TacticHoldChokePoint __instance, ref float __result)
        {
            PreventEqualDefenderRetreatTacticPatch.SuppressRetreatTacticIfNotOutnumbered(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(TacticCoordinatedRetreat), "GetTacticWeight")]
    internal static class TacticCoordinatedRetreatWeightPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(-100)]
        private static void Postfix(TacticCoordinatedRetreat __instance, ref float __result)
        {
            PreventEqualDefenderRetreatTacticPatch.SuppressRetreatTacticIfNotOutnumbered(__instance, ref __result);
        }
    }

    [HarmonyPatch(typeof(Formation), "SetControlledByAI")]
    internal static class DelegateCommandSyncPatch
    {
        private static bool _isSyncingTeamAI;

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Formation __instance, bool isControlledByAI)
        {
            try
            {
                if (!isControlledByAI || __instance == null || __instance.CountOfUnits < 5)
                {
                    return;
                }
                if (Mission.Current == null || !Mission.Current.IsFieldBattle || !Mission.Current.IsDeploymentFinished)
                {
                    return;
                }

                AIInfantryBehaviorGuard.EnsureSolidWallBehaviorAdded(__instance);
                FormationState.OnFormationDelegatedToAI(__instance);

                if (!_isSyncingTeamAI && __instance.Team != null && __instance.Team.TeamAI != null)
                {
                    _isSyncingTeamAI = true;
                    try
                    {
                        PreventEqualDefenderRetreatTacticPatch.EnsureEqualTeamNotStuckInRetreatTactic(__instance.Team);
                        if (PreventEqualDefenderRetreatTacticPatch.TeamAICurrentTacticProp != null &&
                            PreventEqualDefenderRetreatTacticPatch.TeamAICurrentTacticProp.GetValue(__instance.Team.TeamAI, null) == null)
                        {
                            __instance.Team.TeamAI.ResetTactic(false);
                        }
                        __instance.Team.TeamAI.TickOccasionally();
                    }
                    finally
                    {
                        _isSyncingTeamAI = false;
                    }
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("DelegateCommandSyncPatch error: " + ex);
            }
        }
    }

    // Priority.Last Postfix runs AFTER RBM's OverrideBehaviorCharge.PostfixGetAiWeight!
    [HarmonyPatch(typeof(BehaviorCharge))]
    internal static class PreventInfantryBehaviorChargePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("GetAiWeight")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BehaviorCharge __instance, ref float __result)
        {
            try
            {
                if (__instance != null && AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(__instance.Formation))
                {
                    __result = 0f;
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("BehaviorCharge.GetAiWeight Postfix error: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(BehaviorTacticalCharge))]
    internal static class PreventInfantryTacticalChargePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("GetAiWeight")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BehaviorTacticalCharge __instance, ref float __result)
        {
            try
            {
                if (__instance != null && AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(__instance.Formation))
                {
                    __result = 0f;
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("BehaviorTacticalCharge.GetAiWeight Postfix error: " + ex);
            }
        }
    }

    // Prevent healthy AI infantry formations from endlessly kiting/giving ground via BehaviorPullBack when player Engages!
    [HarmonyPatch(typeof(BehaviorPullBack))]
    internal static class PreventInfantryPullBackKitePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("GetAiWeight")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BehaviorPullBack __instance, ref float __result)
        {
            try
            {
                if (__instance != null && AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(__instance.Formation))
                {
                    __result = 0f;
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("BehaviorPullBack.GetAiWeight Postfix error: " + ex);
            }
        }
    }

}
