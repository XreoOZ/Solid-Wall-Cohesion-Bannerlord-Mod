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
    // =========================================================================
    // 1. PRESERVE PLAYER SPLIT REGIMENTS ON DELEGATE COMMAND (F6)
    // =========================================================================
    [HarmonyPatch(typeof(TacticComponent))]
    internal static class KeepSplitFormationsTacticPatches
    {
        internal static bool ShouldPreserveSplitFormations(Team team)
        {
            if (Mission.Current == null || Mission.Current.Mode != MissionMode.Battle || !Mission.Current.IsDeploymentFinished)
            {
                return false;
            }
            var cfg = ModSettings.Instance;
            if (cfg != null && !cfg.EnableMod)
            {
                return false;
            }
            if (team == null)
            {
                return false;
            }

            return InfantryRoleFormationFeature.HasRoleFormations(team) ||
                   InfantryRoleFormationFeature.IsProtectedDelegatedTeam(team) ||
                   (team.IsPlayerTeam && (cfg == null || cfg.KeepSplitRegimentsOnDelegate));
        }

        [HarmonyPrefix]
        [HarmonyPatch("ConsolidateFormations")]
        private static bool ConsolidateFormationsPrefix(
            TacticComponent __instance,
            List<Formation> __0,
            ref List<Formation> __result)
        {
            if (__instance != null && ShouldPreserveSplitFormations(__instance.Team))
            {
                __result = __0;
                return false;
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch("SplitFormationClassIntoGivenNumber")]
        private static bool SplitFormationClassPrefix(TacticComponent __instance)
        {
            if (__instance != null && ShouldPreserveSplitFormations(__instance.Team))
            {
                return false;
            }
            return true;
        }

        // Note: Parameterless ManageFormationCounts() and AssignTacticFormations1121() MUST run so
        // TacticComponent binds _mainInfantry, _archers, _leftCavalry, _rightCavalry, and _rangedCavalry;
        // actual splitting/merging/transfers are already blocked by ManageFormationCounts(int,int,int,int),
        // SplitFormationClassIntoGivenNumber, ConsolidateFormations, and PreventAITransferOnPlayerTeamPatch.
        [HarmonyPrefix]
        [HarmonyPatch("ManageFormationCounts", new Type[] { typeof(int), typeof(int), typeof(int), typeof(int) })]
        private static bool ManageFormationCountsArgsPrefix(TacticComponent __instance)
        {
            if (__instance != null && ShouldPreserveSplitFormations(__instance.Team))
            {
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Formation))]
    internal static class PreventAITransferOnPlayerTeamPatch
    {
        private static bool ShouldBlockFormationTransfer(Formation source, Formation destination)
        {
            if (InfantryRoleFormationFeature.IsInternalRoleTransfer ||
                source == null ||
                Mission.Current == null ||
                !Mission.Current.IsDeploymentFinished)
            {
                return false;
            }

            bool preserveTeam = IsRoleOrDelegatedTeam(source.Team) ||
                                (destination != null && IsRoleOrDelegatedTeam(destination.Team));
            if (!preserveTeam)
            {
                return false;
            }

            return IsInfantryOrRoleFormation(source) || IsInfantryOrRoleFormation(destination);
        }

        private static bool IsRoleOrDelegatedTeam(Team team)
        {
            return team != null &&
                   (InfantryRoleFormationFeature.HasRoleFormations(team) ||
                    InfantryRoleFormationFeature.IsProtectedDelegatedTeam(team));
        }

        private static bool IsInfantryOrRoleFormation(Formation formation)
        {
            return formation != null &&
                   (InfantryRoleFormationFeature.IsRoleFormation(formation) ||
                    (formation.QuerySystem != null && formation.QuerySystem.IsInfantryFormation));
        }

        [HarmonyPrefix]
        [HarmonyPatch("TransferUnits")]
        private static bool TransferUnitsPrefix(Formation __instance, Formation __0)
        {
            return !ShouldBlockFormationTransfer(__instance, __0);
        }

        [HarmonyPrefix]
        [HarmonyPatch("TransferUnitsAux")]
        private static bool TransferUnitsAuxPrefix(Formation __instance, Formation __0)
        {
            return !ShouldBlockFormationTransfer(__instance, __0);
        }

        [HarmonyPrefix]
        [HarmonyPatch("TransferUnitsWithPriorityFunction")]
        private static bool TransferUnitsWithPriorityPrefix(Formation __instance, Formation __0)
        {
            return !ShouldBlockFormationTransfer(__instance, __0);
        }
    }

    // =========================================================================
    // 2. NATIVE BEHAVIOR REGISTRATION & FORMATION AI INTEGRATION (RBM-SAFE!)
    // =========================================================================
    internal static class AIInfantryBehaviorGuard
    {
        internal static bool ShouldUseSolidWallBehavior(Formation form)
        {
            if (Mission.Current == null ||
                Mission.Current.Mode != MissionMode.Battle ||
                !Mission.Current.IsDeploymentFinished ||
                !Mission.Current.IsFieldBattle)
            {
                return false;
            }

            var cfg = ModSettings.Instance;
            if (cfg != null && (!cfg.EnableMod || !cfg.AIInfantryAdvanceInsteadOfCharge))
            {
                return false;
            }

            bool isRoleFormation = InfantryRoleFormationFeature.IsRoleFormation(form);
            return form != null &&
                   form.IsAIControlled &&
                   form.CountOfUnits > 0 &&
                   form.QuerySystem != null &&
                   (isRoleFormation || form.QuerySystem.IsInfantryFormation);
        }

        internal static void EnsureSolidWallBehaviorAdded(Formation form)
        {
            if (form == null || form.AI == null)
            {
                return;
            }

            if (form.AI.GetBehavior<BehaviorSolidWallInfantry>() == null)
            {
                form.AI.AddAiBehavior(new BehaviorSolidWallInfantry(form));
            }
        }
    }

    [HarmonyPatch(typeof(TeamAIGeneral))]
    internal static class RegisterSolidWallBehaviorPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("OnUnitAddedToFormationForTheFirstTime")]
        private static void Postfix(Formation formation)
        {
            try
            {
                AIInfantryBehaviorGuard.EnsureSolidWallBehaviorAdded(formation);
            }
            catch (Exception ex)
            {
                SubModule.Log("RegisterSolidWallBehaviorPatch error: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(FormationAI))]
    internal static class FormationAIFindBestBehaviorPatch
    {
        private static readonly FieldInfo FormationField =
            typeof(FormationAI).GetField("_formation", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BehaviorsField =
            typeof(FormationAI).GetField("_behaviors", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SpecialBehaviorDataField =
            typeof(FormationAI).GetField("_specialBehaviorData", BindingFlags.Instance | BindingFlags.NonPublic);

        [HarmonyPrefix]
        [HarmonyPatch("FindBestBehavior")]
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(FormationAI __instance)
        {
            ApplySolidWallWeights(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch("TickOccasionally")]
        [HarmonyPriority(Priority.Last)]
        private static void TickOccasionallyPrefix(FormationAI __instance)
        {
            try
            {
                if (__instance == null || FormationField == null)
                {
                    return;
                }
                Formation form = FormationField.GetValue(__instance) as Formation;
                if (AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(form) && form.HasAnyEnemyFormationsThatIsNotEmpty())
                {
                    ClearSpecialBehaviors(__instance);
                    ApplySolidWallWeights(__instance);
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("FormationAI.TickOccasionally Prefix error: " + ex);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("PreprocessBehaviors")]
        [HarmonyPriority(Priority.Last)]
        private static void PreprocessBehaviorsPostfix(FormationAI __instance)
        {
            try
            {
                if (__instance == null || FormationField == null)
                {
                    return;
                }
                Formation form = FormationField.GetValue(__instance) as Formation;
                if (AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(form))
                {
                    ClearSpecialBehaviors(__instance);
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("FormationAI.PreprocessBehaviors Postfix error: " + ex);
            }
        }

        private static void ClearSpecialBehaviors(FormationAI ai)
        {
            if (ai == null || SpecialBehaviorDataField == null)
            {
                return;
            }
            System.Collections.IList specialList = SpecialBehaviorDataField.GetValue(ai) as System.Collections.IList;
            if (specialList != null && specialList.Count > 0)
            {
                specialList.Clear();
            }
        }

        internal static void ApplySolidWallWeights(FormationAI __instance)
        {
            try
            {
                if (__instance == null || FormationField == null || BehaviorsField == null)
                {
                    return;
                }

                Formation form = FormationField.GetValue(__instance) as Formation;
                if (!AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(form) || !form.HasAnyEnemyFormationsThatIsNotEmpty())
                {
                    return;
                }

                AIInfantryBehaviorGuard.EnsureSolidWallBehaviorAdded(form);

                List<BehaviorComponent> behaviors = BehaviorsField.GetValue(__instance) as List<BehaviorComponent>;
                if (behaviors == null || behaviors.Count == 0)
                {
                    return;
                }

                BehaviorSolidWallInfantry solidWall = null;
                float maxDefendWeight = 0f;
                float maxOffenseWeight = 0f;
                float maxAnyWeight = 0f;

                for (int i = 0; i < behaviors.Count; i++)
                {
                    BehaviorComponent b = behaviors[i];
                    if (b == null)
                    {
                        continue;
                    }

                    if (b is BehaviorSolidWallInfantry)
                    {
                        solidWall = (BehaviorSolidWallInfantry)b;
                        continue;
                    }

                    float w = b.WeightFactor;
                    if (w > maxAnyWeight)
                    {
                        maxAnyWeight = w;
                    }

                    string name = b.GetType().Name;

                    // Pure chaotic charge / flank-charge / backpedaling-kite behaviors are NEVER allowed for Shield Wall infantry
                    if (name == "BehaviorCharge" ||
                        name == "BehaviorTacticalCharge" ||
                        name == "BehaviorPullBack" ||
                        name == "BehaviorSkirmishLine" ||
                        name == "BehaviorScreenedSkirmish" ||
                        name == "BehaviorVanguard" ||
                        name == "RBMBehaviorInfantryAttackFlank" ||
                        name == "RBMBehaviorEmbolon")
                    {
                        if (w > maxOffenseWeight)
                        {
                            maxOffenseWeight = w;
                        }
                        b.WeightFactor = 0f;
                        continue;
                    }

                    // Offensive / engagement / skirmish behaviors handled cleanly by BehaviorSolidWallInfantry
                    if (name == "BehaviorAdvance" ||
                        name == "BehaviorCautiousAdvance" ||
                        name == "RBMBehaviorForwardSkirmish" ||
                        name == "RBMBehaviorReact" ||
                        name == "RBMBehaviorReservePlug")
                    {
                        if (w > maxOffenseWeight)
                        {
                            maxOffenseWeight = w;
                        }
                        continue;
                    }

                    // Genuine defensive / positional / retreat behaviors (excluding PullBack/Regroup which caused endless backpedaling!)
                    if (name == "BehaviorDefend" ||
                        name == "BehaviorHoldHighGround" ||
                        name == "BehaviorRetreat" ||
                        name == "RBMBehaviorHoldChoke" ||
                        name == "RBMBehaviorHedgehog" ||
                        name == "RBMBehaviorHoldPosition")
                    {
                        if (w > maxDefendWeight)
                        {
                            maxDefendWeight = w;
                        }
                    }
                }

                if (solidWall == null)
                {
                    return;
                }

                // Respect RBM / Vanilla defensive tactics while enemy is still far (> 22m),
                // BUT once an opposing formation closes within 22m, BehaviorSolidWallInfantry takes over
                // to stand its ground and engage cleanly — NEVER giving in / backpedaling endlessly!
                bool enemyCloseToEngage = false;
                Formation closestEnemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(form);
                if (closestEnemy != null && closestEnemy.CountOfUnits > 0)
                {
                    float distSq = form.CachedAveragePosition.DistanceSquared(closestEnemy.CachedAveragePosition);
                    float engageTakeoverRange = 22.0f + Math.Max(0f, form.Depth * 0.5f) + Math.Max(0f, closestEnemy.Depth * 0.5f);
                    if (distSq <= engageTakeoverRange * engageTakeoverRange)
                    {
                        enemyCloseToEngage = true;
                    }
                }

                bool isFullRetreat = false;
                for (int i = 0; i < behaviors.Count; i++)
                {
                    BehaviorComponent b = behaviors[i];
                    if (b != null && b.GetType().Name == "BehaviorRetreat" && b.WeightFactor > 0.5f)
                    {
                        isFullRetreat = true;
                        break;
                    }
                }

                bool forcePushUnderArchers = FormationState.ShouldInfantryPushUnderArchers(form);
                bool equalOrAdvantaged = PreventEqualDefenderRetreatTacticPatch.IsTeamEqualOrAdvantaged(form.Team);
                bool tacticWantsDefense = !enemyCloseToEngage && !forcePushUnderArchers && !equalOrAdvantaged && maxDefendWeight > 0.5f && maxDefendWeight >= maxOffenseWeight;
                if (tacticWantsDefense || isFullRetreat)
                {
                    solidWall.WeightFactor = 0f;
                }
                else
                {
                    // Commander wants to attack OR enemy closed within 22m -> BehaviorSolidWallInfantry cleanly takes ownership!
                    for (int i = 0; i < behaviors.Count; i++)
                    {
                        BehaviorComponent b = behaviors[i];
                        if (b == null || b == solidWall)
                        {
                            continue;
                        }

                        string name = b.GetType().Name;
                        if (name == "BehaviorAdvance" ||
                            name == "BehaviorCautiousAdvance" ||
                            name == "BehaviorDefend" ||
                            name == "BehaviorHoldHighGround" ||
                            name == "BehaviorRegroup" ||
                            name == "BehaviorProtectFlank" ||
                            name == "RBMBehaviorForwardSkirmish" ||
                            name == "RBMBehaviorReact" ||
                            name == "RBMBehaviorReservePlug" ||
                            name == "RBMBehaviorHoldPosition" ||
                            name == "RBMBehaviorHoldChoke")
                        {
                            b.WeightFactor = 0f;
                        }
                    }

                    solidWall.WeightFactor = Math.Max(3.0f, maxAnyWeight * 2.0f);

                    // Clear Bannerlord's Sergeant AI (_specialBehaviorData) so delegated player formations
                    // NEVER have BehaviorSolidWallInfantry overwritten by vanilla BehaviorCharge/BehaviorAdvance!
                    ClearSpecialBehaviors(__instance);
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("FormationAI.FindBestBehavior Prefix error: " + ex);
            }
        }
    }

}
