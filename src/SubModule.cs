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
    public class SubModule : MBSubModuleBase
    {
        internal static readonly string DebugLogPath =
            System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "Modules", "SolidWallCohesion", "debug.log"));

        private static Harmony _harmony;

        internal static void Log(string msg)
        {
            try
            {
                File.AppendAllText(DebugLogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
            catch
            {
            }
        }

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            try
            {
                _harmony = new Harmony("com.xreooz.solidwallcohesion");
                _harmony.PatchAll(typeof(SubModule).Assembly);
            }
            catch (Exception ex)
            {
                Log("Harmony patch error: " + ex);
            }
        }

        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (mission != null && mission.CombatType == Mission.MissionCombatType.Combat)
            {
                mission.AddMissionBehavior(new SolidWallCohesionBehavior());
            }
        }
    }

    // =========================================================================
    // 1. PRESERVE PLAYER SPLIT REGIMENTS ON DELEGATE COMMAND (F6)
    // =========================================================================
    [HarmonyPatch(typeof(TacticComponent))]
    internal static class KeepSplitFormationsTacticPatches
    {
        internal static bool ShouldPreservePlayerFormations(Team team)
        {
            if (Mission.Current == null || Mission.Current.Mode != MissionMode.Battle || !Mission.Current.IsDeploymentFinished)
            {
                return false;
            }
            var cfg = ModSettings.Instance;
            if (cfg != null && (!cfg.EnableMod || !cfg.KeepSplitRegimentsOnDelegate))
            {
                return false;
            }
            return team != null && team.IsPlayerTeam;
        }

        [HarmonyPrefix]
        [HarmonyPatch("ConsolidateFormations")]
        private static bool ConsolidateFormationsPrefix(
            TacticComponent __instance,
            List<Formation> __0,
            ref List<Formation> __result)
        {
            if (__instance != null && ShouldPreservePlayerFormations(__instance.Team))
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
            if (__instance != null && ShouldPreservePlayerFormations(__instance.Team))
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
            if (__instance != null && ShouldPreservePlayerFormations(__instance.Team))
            {
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Formation))]
    internal static class PreventAITransferOnPlayerTeamPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("TransferUnitsAux")]
        private static bool TransferUnitsAuxPrefix(
            Formation __instance,
            bool __2)
        {
            if (!__2 &&
                __instance != null &&
                KeepSplitFormationsTacticPatches.ShouldPreservePlayerFormations(__instance.Team) &&
                Mission.Current != null &&
                Mission.Current.IsDeploymentFinished)
            {
                return false;
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch("TransferUnitsWithPriorityFunction")]
        private static bool TransferUnitsWithPriorityPrefix(Formation __instance)
        {
            if (__instance != null &&
                KeepSplitFormationsTacticPatches.ShouldPreservePlayerFormations(__instance.Team) &&
                Mission.Current != null &&
                Mission.Current.IsDeploymentFinished)
            {
                return false;
            }
            return true;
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

            return form != null &&
                   form.IsAIControlled &&
                   form.CountOfUnits >= 10 &&
                   form.QuerySystem != null &&
                   form.QuerySystem.IsInfantryFormation;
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

                bool forcePushUnderArchers = SolidWallCohesionBehavior.ShouldInfantryPushUnderArchers(form);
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
                SolidWallCohesionBehavior.OnFormationDelegatedToAI(__instance);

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

    // =========================================================================
    // 3. SHIELD WALL COMBAT INTENSITY & RANK 2/3 SPEAR THRUSTING (AFTER RBM!)
    // =========================================================================
    [HarmonyPatch(typeof(AgentStatCalculateModel))]
    internal static class AggressiveShieldWallStatsPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("SetAiRelatedProperties")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(
            Agent agent,
            AgentDrivenProperties agentDrivenProperties,
            WeaponComponentData equippedItem,
            WeaponComponentData secondaryItem)
        {
            try
            {
                if (agent == null || agentDrivenProperties == null || !agent.IsHuman || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || mission.Mode != MissionMode.Battle)
                {
                    return;
                }

                // Check live Wall Discipline status (v3.5.3 Anti-Charge Wall Superiority — ZERO boomerang!)
                bool antiChargeOn = cfg == null || cfg.EnableAntiChargeWall;
                byte wallStatus = antiChargeOn ? SolidWallCohesionBehavior.GetAgentWallStatus(agent.Index) : SolidWallCohesionBehavior.WallStatusNeutral;

                // Disorder penalty ONLY applies to reckless chargers ACTUALLY bogged down frontally against an intact braced wall!
                // Flankers, archer-chasers, mop-up chargers, and 2:1 overwhelming armies suffer ZERO penalty!
                if (antiChargeOn && SolidWallCohesionBehavior.IsAgentBoggedOnWall(agent.Index))
                {
                    agentDrivenProperties.AiDefendWithShieldDecisionChanceValue *= 0.85f;
                    agentDrivenProperties.AiAttackingShieldDefenseChance *= 0.85f;
                    agentDrivenProperties.AiParryDecisionChangeValue *= 0.85f;
                    agentDrivenProperties.AIAttackOnParryChance *= 0.85f;
                    return;
                }

                // Counter RBM's overly passive 0.15 attack / 1.00 shield-turtle stats so Rank 1/2/3 infantry actively strike!
                if (agentDrivenProperties.AIAttackOnDecideChance < 0.72f)
                {
                    agentDrivenProperties.AIAttackOnDecideChance = 0.72f;
                }
                if (agentDrivenProperties.AIDecideOnAttackChance < 0.78f)
                {
                    agentDrivenProperties.AIDecideOnAttackChance = 0.78f;
                }
                float minParryRiposte = (wallStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                         wallStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine) ? 0.78f : 0.65f;
                if (agentDrivenProperties.AIAttackOnParryChance < minParryRiposte)
                {
                    agentDrivenProperties.AIAttackOnParryChance = minParryRiposte;
                }
                if (agentDrivenProperties.AiDefendWithShieldDecisionChanceValue > 0.65f)
                {
                    agentDrivenProperties.AiDefendWithShieldDecisionChanceValue = 0.65f;
                }
                if (agentDrivenProperties.AiAttackingShieldDefenseChance > 0.62f)
                {
                    agentDrivenProperties.AiAttackingShieldDefenseChance = 0.62f;
                }
                if (agentDrivenProperties.AIHoldingReadyMaxDuration > 0.35f)
                {
                    agentDrivenProperties.AIHoldingReadyMaxDuration = 0.35f;
                }
                if (agentDrivenProperties.AiAttackCalculationMaxTimeFactor > 0.28f)
                {
                    agentDrivenProperties.AiAttackCalculationMaxTimeFactor = 0.28f;
                }
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(HumanAIComponent))]
    internal static class ShieldWallRankSpearAggressionPatch
    {
        private static readonly FieldInfo AgentField =
            typeof(AgentComponent).GetField("Agent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        [HarmonyPostfix]
        [HarmonyPatch("SetBehaviorValueSet")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HumanAIComponent __instance, HumanAIComponent.BehaviorValueSet behaviorValueSet)
        {
            try
            {
                if (__instance == null || AgentField == null)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                Agent agent = AgentField.GetValue(__instance) as Agent;
                ApplyShieldWallMeleeCurve(agent, __instance);
            }
            catch
            {
            }
        }

        internal static void ApplyShieldWallMeleeCurve(Agent agent, HumanAIComponent hac)
        {
            if (agent == null || hac == null || !agent.IsActive() || !agent.IsHuman || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
            {
                return;
            }

            Formation form = agent.Formation;
            if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
            {
                return;
            }

            // Do not override melee aggression during FallBack or Retreat so units disengage cleanly
            if (MovementOrderField != null)
            {
                object moVal = MovementOrderField.GetValue(form);
                if (moVal is MovementOrder)
                {
                    MovementOrder.MovementOrderEnum ord = ((MovementOrder)moVal).OrderEnum;
                    if (ord == MovementOrder.MovementOrderEnum.FallBack || ord == MovementOrder.MovementOrderEnum.Retreat)
                    {
                        return;
                    }
                }
            }

            // Orderly tactical withdrawal: prioritize stepping back cleanly in Shield Wall instead of staying glued in melee
            if (SolidWallCohesionBehavior.IsFormationWithdrawing(form))
            {
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 2.0f, 1.0f, 8.0f, 2.5f, 14.0f);
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 2.5f, 1.2f, 1.0f, 2.0f, 0.05f);
                hac.SyncBehaviorParamsIfNecessary();
                return;
            }

            ArrangementOrder.ArrangementOrderEnum arr = form.ArrangementOrder.OrderEnum;
            if (arr != ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                arr != ArrangementOrder.ArrangementOrderEnum.Line &&
                arr != ArrangementOrder.ArrangementOrderEnum.Square &&
                arr != ArrangementOrder.ArrangementOrderEnum.Circle)
            {
                return;
            }

            // Compute this soldier's actual melee reach so Rank 1, Rank 2 (long spear), and Rank 3 (pike)
            // all prioritize Melee aggressively when an enemy is within strike reach, while staying strictly in rank beyond it!
            float reachM = 1.15f;
            MissionWeapon wielded = agent.WieldedWeapon;
            if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsMeleeWeapon && wielded.CurrentUsageItem.WeaponLength > 0)
            {
                float realLen = wielded.CurrentUsageItem.GetRealWeaponLength();
                reachM = realLen > 0.05f ? realLen : (wielded.CurrentUsageItem.WeaponLength / 100.0f);
            }

            float tightReach = Math.Max(1.35f, Math.Min(2.35f, reachM + 0.35f));

            if (arr == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                arr == ArrangementOrder.ArrangementOrderEnum.Square ||
                arr == ArrangementOrder.ArrangementOrderEnum.Circle)
            {
                ModSettings cfg = ModSettings.Instance;
                bool organicWave = cfg == null || cfg.EnableOrganicWaveFrontline;
                if (organicWave)
                {
                    // Tight disciplined Shield Wall with subtle local conformance (ZERO Charge moshpit)
                    hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 0.85f, 0.70f, 9.5f, 1.65f, 18.0f);
                }
                else
                {
                    // Ultra-rigid ruler-straight Shield Wall
                    hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 1.20f, 0.45f, 11.0f, 1.25f, 20.0f);
                }
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 10.0f, tightReach, 2.5f, tightReach + 0.40f, 0.05f);
            }
            else
            {
                // Line formation: disciplined yet slightly looser melee conformance than Shield Wall
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 0.70f, 1.00f, 7.5f, 2.20f, 15.0f);
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 10.0f, tightReach + 0.25f, 4.0f, tightReach + 0.70f, 0.05f);
            }

            // Boost Ranged behavior for infantry carrying throwables when Fire at Will is ON
            // so Shield Wall's native ranged suppression never blocks throwing javelins/axes/pilums!
            if (form.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(agent) != EquipmentIndex.None)
            {
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Ranged, 0.0f, 3.5f, 8.5f, 22.0f, 6.0f);
            }

            // 3. Push the updated curves to native C++ agent immediately!
            hac.SyncBehaviorParamsIfNecessary();
        }
    }

    // Releases C++ EnforceShieldUsage straitjacket ONLY for Shield Wall soldiers actively in melee range
    // (mirrors what RBM already does for Charge <= 7m, while rear ranks & marching walls keep shields locked up against arrows!)
    [HarmonyPatch(typeof(Agent))]
    internal static class ReleaseShieldLockInMeleePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("UpdateFormationOrders")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Agent __instance)
        {
            try
            {
                if (__instance == null || !__instance.IsActive() || !__instance.IsHuman || __instance.HasMount || (__instance.IsRangedCached && !__instance.HasThrownCached))
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                Formation form = __instance.Formation;
                if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormationReadOnly)
                {
                    return;
                }

                bool inMelee = SolidWallCohesionBehavior.IsAgentInShieldWallMelee(__instance.Index);
                if (!inMelee)
                {
                    Agent target = __instance.GetTargetAgent();
                    if (target != null && target.IsActive() && target.IsHuman)
                    {
                        float maxCheck = 3.8f;
                        MissionWeapon w = __instance.WieldedWeapon;
                        if (!w.IsEmpty && w.CurrentUsageItem != null && w.CurrentUsageItem.IsMeleeWeapon && w.CurrentUsageItem.WeaponLength > 0)
                        {
                            float realLen = w.CurrentUsageItem.GetRealWeaponLength();
                            float lenM = realLen > 0.05f ? realLen : (w.CurrentUsageItem.WeaponLength / 100.0f);
                            maxCheck = Math.Max(2.2f, lenM + 1.4f);
                        }
                        if (__instance.Position.AsVec2.DistanceSquared(target.Position.AsVec2) <= maxCheck * maxCheck)
                        {
                            inMelee = true;
                        }
                    }
                }

                if (inMelee)
                {
                    __instance.EnforceShieldUsage(Agent.UsageDirection.None);
                }
                else if (form.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                         BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(__instance) != EquipmentIndex.None)
                {
                    bool releaseForThrow = SolidWallCohesionBehavior.IsFormationSkirmishing(form);
                    if (!releaseForThrow &&
                        form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly != null &&
                        form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly.Formation != null)
                    {
                        Formation ef = form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly.Formation;
                        float throwRange = SolidWallCohesionBehavior.GetCachedFormationThrowRange(form) + Math.Max(4.0f, ef.Depth * 0.5f + 4.0f);
                        Vec2 enemyPos = ef.CachedAveragePosition;
                        if (__instance.Position.AsVec2.DistanceSquared(enemyPos) <= throwRange * throwRange)
                        {
                            releaseForThrow = true;
                        }
                    }
                    if (releaseForThrow)
                    {
                        __instance.EnforceShieldUsage(Agent.UsageDirection.None);
                    }
                }
            }
            catch
            {
            }
        }
    }

    // =========================================================================
    // 3B. ANTI-CHARGE WALL SUPERIORITY (v3.5 - RUNS AFTER VANILLA & RBM DAMAGE!)
    //     Reckless frontal Charge (F1+F3) slamming into a braced wall suffers
    //     mitigated hits, recoil, deadly counter-strikes, knockback & morale shock.
    //     Genuine side/rear flanks bypass the frontal brace cleanly!
    // =========================================================================
    [HarmonyPatch(typeof(Mission), "RegisterBlow")]
    internal static class AntiChargeWallCombatPatch
    {
        private static readonly object RngLock = new object();
        private static readonly Random Rng = new Random();

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void Prefix(
            Mission __instance,
            Agent attacker,
            Agent victim,
            ref Blow b,
            ref AttackCollisionData collisionData,
            ref CombatLogData combatLogData)
        {
            try
            {
                if (__instance == null || !__instance.IsFieldBattle || !__instance.IsDeploymentFinished)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.EnableAntiChargeWall))
                {
                    return;
                }

                // Infantry melee blows only (never touches ranged arrows, javelins, fall damage, or cavalry)
                if (attacker == null || victim == null || attacker == victim ||
                    !attacker.IsHuman || !victim.IsHuman ||
                    attacker.HasMount || victim.HasMount ||
                    attacker.Team == null || victim.Team == null ||
                    attacker.Team.Side == victim.Team.Side ||
                    b.IsFallDamage || b.WeaponRecord.IsMissile || b.WeaponRecord.IsRanged)
                {
                    return;
                }

                byte atkStatus = SolidWallCohesionBehavior.GetAgentWallStatus(attacker.Index);
                byte vicStatus = SolidWallCohesionBehavior.GetAgentWallStatus(victim.Index);

                bool atkIsCharger = atkStatus == SolidWallCohesionBehavior.WallStatusRecklessCharger;
                bool vicIsCharger = vicStatus == SolidWallCohesionBehavior.WallStatusRecklessCharger;
                bool atkIsWall = atkStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                 atkStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine;
                bool vicIsWall = vicStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                 vicStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine;

                // CASE A: Reckless Charger attacking a Disciplined Wall
                if (atkIsCharger && vicIsWall)
                {
                    float braceScale = SolidWallCohesionBehavior.GetFormationWallBraceStrength(victim.Formation) * GetTroopDisciplineFactor(victim);
                    if (braceScale <= 0.05f)
                    {
                        return;
                    }

                    // Arc check: interior shoulder-supported soldiers are protected against side hits too (only rear is open);
                    // edge/isolated soldiers only frontally. Real flanking (hitting wall ends / rear) still bypasses!
                    if (!IsFrontalAttackAgainstWall(attacker, victim))
                    {
                        return;
                    }

                    // If blocked by the braced wall's shield -> weapon recoil scaled by brace strength
                    if (collisionData.AttackBlockedWithShield)
                    {
                        float recoil = 0.30f * braceScale;
                        if (b.AttackerStunPeriod < recoil)
                        {
                            b.AttackerStunPeriod = recoil;
                        }
                        return;
                    }

                    if (b.InflictedDamage > 0)
                    {
                        float redPct = cfg != null ? cfg.WallFrontalDamageReduction : 30;
                        if (vicStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall)
                        {
                            redPct += 5.0f; // Extra interlocked shield brace bonus
                        }
                        // Depth / pushing support from ranks directly behind (+5% each, max +10%)
                        redPct += 5.0f * SolidWallCohesionBehavior.GetAgentRearSupportCount(victim.Index);
                        redPct *= braceScale;
                        if (redPct > 55.0f) redPct = 55.0f;
                        if (redPct < 0.0f) redPct = 0.0f;

                        float mult = (100.0f - redPct) / 100.0f;
                        int newDmg = (int)Math.Round(b.InflictedDamage * mult);
                        if (newDmg < 1) newDmg = 1;

                        b.InflictedDamage = newDmg;
                        combatLogData.InflictedDamage = newDmg;

                        // Glancing hits off a strong intact wall do not interrupt the defender's own thrust!
                        if (braceScale >= 0.50f && newDmg <= 10)
                        {
                            b.BlowFlag |= BlowFlags.ShrugOff;
                            if (b.AttackerStunPeriod < 0.18f)
                            {
                                b.AttackerStunPeriod = 0.18f;
                            }
                        }
                    }
                    return;
                }

                // CASE B: Disciplined Wall striking a Reckless Charger rushing onto their blades/spears
                if (atkIsWall && vicIsCharger && !collisionData.AttackBlockedWithShield && b.InflictedDamage > 0)
                {
                    float braceScale = SolidWallCohesionBehavior.GetFormationWallBraceStrength(attacker.Formation) * GetTroopDisciplineFactor(attacker);
                    if (braceScale <= 0.05f)
                    {
                        return;
                    }

                    // Wall soldier must be facing the incoming charger frontally
                    if (!IsFrontalAttackAgainstWall(victim, attacker))
                    {
                        return;
                    }

                    bool isPolearm = b.WeaponRecord.WeaponClass == WeaponClass.OneHandedPolearm ||
                                     b.WeaponRecord.WeaponClass == WeaponClass.TwoHandedPolearm ||
                                     b.WeaponRecord.WeaponClass == WeaponClass.LowGripPolearm;

                    float bonusPct = cfg != null ? cfg.WallCounterDamageBonus : 30;
                    if (isPolearm)
                    {
                        bonusPct += 8.0f; // Spears/pikes counter reckless frontal charges!
                    }
                    bonusPct *= braceScale;
                    if (bonusPct < 0.0f) bonusPct = 0.0f;

                    float mult = (100.0f + bonusPct) / 100.0f;
                    int newDmg = (int)Math.Round(b.InflictedDamage * mult);
                    if (newDmg < b.InflictedDamage) newDmg = b.InflictedDamage;

                    b.InflictedDamage = newDmg;
                    combatLogData.InflictedDamage = newDmg;

                    // Physical Knockback & Stagger stops reckless chargers from shoving through an intact shield wall!
                    float kbBase = cfg != null ? cfg.WallKnockbackChance : 40;
                    if (isPolearm)
                    {
                        kbBase += 10.0f;
                    }
                    int kbChance = (int)Math.Round(kbBase * braceScale);
                    if (kbChance > 85) kbChance = 85;

                    if (newDmg >= 12 && kbChance > 0)
                    {
                        int roll;
                        lock (RngLock)
                        {
                            roll = Rng.Next(100);
                        }
                        if (roll < kbChance)
                        {
                            b.BlowFlag |= BlowFlags.KnockBack;
                            if (b.DefenderStunPeriod < 0.28f)
                            {
                                b.DefenderStunPeriod = 0.28f;
                            }
                        }
                    }

                    // Mild morale wear on reckless chargers taking solid counter-hits (floor 20 so casualties, not instant panic, cause routs)
                    if (victim.CommonAIComponent != null && !victim.IsMainAgent && newDmg >= 12 && victim.CommonAIComponent.Morale > 20.0f)
                    {
                        victim.CommonAIComponent.Morale = Math.Max(20.0f, victim.CommonAIComponent.Morale - (1.0f * braceScale));
                    }
                }
            }
            catch
            {
            }
        }

        private static float GetTroopDisciplineFactor(Agent wallAgent)
        {
            if (wallAgent == null || wallAgent.Character == null)
            {
                return 1.0f;
            }

            // Discipline scales the wall bonus by troop quality, but never cripples it:
            // equal-tier fights stay ~1.0, so "same quality, organised vs reckless" is decided by organisation.
            int level = wallAgent.Character.Level;
            if (level <= 6) return 0.88f;   // Tier 1 peasant levy
            if (level <= 11) return 0.94f;  // Tier 2 militia / footman
            if (level <= 16) return 1.00f;  // Tier 3 regular soldier
            if (level <= 21) return 1.05f;  // Tier 4 veteran
            if (level <= 26) return 1.10f;  // Tier 5 elite
            return 1.15f;                   // Tier 6 top elite / noble
        }

        private static bool IsFrontalAttackAgainstWall(Agent opponent, Agent wallAgent)
        {
            Vec2 toOpponent = opponent.Position.AsVec2 - wallAgent.Position.AsVec2;
            if (toOpponent.LengthSquared < 0.001f)
            {
                return true;
            }
            toOpponent.Normalize();

            Vec2 wallFacing = wallAgent.Formation != null && wallAgent.Formation.Direction.LengthSquared > 0.01f
                ? wallAgent.Formation.Direction.Normalized()
                : wallAgent.LookDirection.AsVec2.Normalized();

            // Interior (shoulder-supported) soldiers: protected up to ~110 deg each side (only rear open).
            // Edge / isolated soldiers: ~78 deg frontal arc, so genuine flanking of the wall ends still bypasses.
            float threshold = SolidWallCohesionBehavior.IsAgentInteriorWallSoldier(wallAgent.Index) ? -0.35f : 0.20f;
            return Vec2.DotProduct(wallFacing, toOpponent) >= threshold;
        }
    }

    // =========================================================================
    // 4. ORDER OF BATTLE NUMERIC INPUT (REPLACES SLIPPERY SLIDER)
    // =========================================================================
    [HarmonyPatch(typeof(OrderOfBattleFormationClassVM))]
    internal static class OrderOfBattleNumericInputPatch
    {
        private static bool _isInternalTextUpdate;

        [HarmonyPrefix]
        [HarmonyPatch("UpdateTroopCountText")]
        private static void UpdateTroopCountTextPrefix()
        {
            _isInternalTextUpdate = true;
        }

        [HarmonyPostfix]
        [HarmonyPatch("UpdateTroopCountText")]
        private static void UpdateTroopCountTextPostfix()
        {
            _isInternalTextUpdate = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch("set_TroopCountText")]
        private static void SetTroopCountTextPostfix(OrderOfBattleFormationClassVM __instance, string __0)
        {
            if (_isInternalTextUpdate || __instance == null || !__instance.IsAdjustable || __instance.IsLocked)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(__0) || Mission.Current == null || Mission.Current.PlayerTeam == null)
            {
                return;
            }

            string trimmed = __0.Trim();
            int slashIdx = trimmed.IndexOf('/');
            if (slashIdx >= 0)
            {
                trimmed = trimmed.Substring(0, slashIdx).Trim();
            }

            int desiredTroops;
            if (!int.TryParse(trimmed, out desiredTroops) || desiredTroops < 0)
            {
                return;
            }

            int totalClassTroops = CountPlayerTroopsOfClass(Mission.Current.PlayerTeam, __instance.Class);
            if (totalClassTroops <= 0)
            {
                return;
            }

            int newWeight = (int)Math.Round((desiredTroops * 100.0) / totalClassTroops);
            if (newWeight < 0) newWeight = 0;
            if (newWeight > 100) newWeight = 100;

            if (newWeight != __instance.Weight)
            {
                __instance.Weight = newWeight;
            }
        }

        private static int CountPlayerTroopsOfClass(Team playerTeam, FormationClass targetClass)
        {
            int count = 0;
            var formations = playerTeam.FormationsIncludingEmpty;
            if (formations == null)
            {
                return 0;
            }

            for (int i = 0; i < formations.Count; i++)
            {
                Formation f = formations[i];
                if (f != null && f.CountOfUnits > 0)
                {
                    if (targetClass == FormationClass.Infantry && f.QuerySystem != null && f.QuerySystem.IsInfantryFormation)
                    {
                        count += f.CountOfUnits;
                    }
                    else if (targetClass == FormationClass.Ranged && f.QuerySystem != null && f.QuerySystem.IsRangedFormation)
                    {
                        count += f.CountOfUnits;
                    }
                    else if (targetClass == FormationClass.Cavalry && f.QuerySystem != null && f.QuerySystem.IsCavalryFormation)
                    {
                        count += f.CountOfUnits;
                    }
                    else if (targetClass == FormationClass.HorseArcher && f.QuerySystem != null && f.QuerySystem.IsRangedCavalryFormation)
                    {
                        count += f.CountOfUnits;
                    }
                    else if (f.FormationIndex == targetClass)
                    {
                        count += f.CountOfUnits;
                    }
                }
            }
            return count;
        }
    }

    // =========================================================================
    // 5. TOGGLEABLE SKIRMISH BUTTON RIGHT NEXT TO "FIRE AT WILL"
    // =========================================================================
    internal sealed class ToggleSkirmishVisualOrder : VisualOrder
    {
        public ToggleSkirmishVisualOrder()
            : base("order_movement_skirmish")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            if (orderController == null)
            {
                return new TextObject("{=!}Skirmish", null);
            }
            OrderState st = GetActiveState(orderController);
            if (st == OrderState.Active)
            {
                return new TextObject("{=!}Skirmish On", null);
            }
            if (st == OrderState.PartiallyActive)
            {
                return new TextObject("{=!}Skirmish (Mixed)", null);
            }
            return new TextObject("{=!}Skirmish Off", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null || orderController.SelectedFormations.Count == 0)
            {
                return;
            }

            var selected = orderController.SelectedFormations;
            bool allOn = true;
            for (int i = 0; i < selected.Count; i++)
            {
                Formation f = selected[i];
                if (f != null && !SolidWallCohesionBehavior.IsFormationSkirmishing(f))
                {
                    allOn = false;
                    break;
                }
            }

            bool turningOn = !allOn;
            for (int i = 0; i < selected.Count; i++)
            {
                Formation f = selected[i];
                if (f != null)
                {
                    SolidWallCohesionBehavior.SetFormationSkirmishingManual(f, turningOn);
                }
            }

            InformationManager.DisplayMessage(new InformationMessage(turningOn ? "Skirmish Mode: ON" : "Skirmish Mode: OFF"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return SolidWallCohesionBehavior.IsFormationSkirmishing(formation);
        }
    }

    internal sealed class SkirmishVisualOrderSet : VisualOrderSet
    {
        private readonly ToggleSkirmishVisualOrder _order = new ToggleSkirmishVisualOrder();
        private bool _isInitializing;

        public SkirmishVisualOrderSet()
        {
            _isInitializing = true;
            AddOrder(_order);
            _isInitializing = false;
        }

        public override bool IsSoloOrder
        {
            get { return !_isInitializing; }
        }

        public override string StringId
        {
            get { return "order_toggle_skirmish"; }
        }

        public override string IconId
        {
            get { return "order_movement_skirmish"; }
        }

        public override TextObject GetName(OrderController orderController)
        {
            return _order.GetName(orderController);
        }
    }

    internal sealed class UseMeleeVisualOrder : VisualOrder
    {
        public UseMeleeVisualOrder()
            : base("order_toggle_fire_active")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Use Melee", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null) return;
            var sel = orderController.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null) SolidWallCohesionBehavior.SetFormationUseMelee(sel[i]);
            }
            InformationManager.DisplayMessage(new InformationMessage("Use Melee (Hold Fire)"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return formation != null &&
                   (SolidWallCohesionBehavior.IsFormationUseMelee(formation) ||
                    (formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire &&
                     !SolidWallCohesionBehavior.IsFormationHoldFireAim(formation)));
        }
    }

    internal sealed class VolleyHoldOrFireVisualOrder : VisualOrder
    {
        public VolleyHoldOrFireVisualOrder()
            : base("order_toggle_fire")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            if (orderController != null && GetActiveState(orderController) == OrderState.Active)
            {
                return new TextObject("{=!}FIRE!", null);
            }
            return new TextObject("{=!}Hold Fire", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null || orderController.SelectedFormations.Count == 0) return;
            var sel = orderController.SelectedFormations;
            bool allAiming = true;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null && !SolidWallCohesionBehavior.IsFormationHoldFireAim(sel[i]))
                {
                    allAiming = false;
                    break;
                }
            }

            if (allAiming)
            {
                for (int i = 0; i < sel.Count; i++)
                {
                    if (sel[i] != null) SolidWallCohesionBehavior.TriggerSynchronizedVolleyFire(sel[i]);
                }
                InformationManager.DisplayMessage(new InformationMessage("VOLLEY FIRE!"));
            }
            else
            {
                for (int i = 0; i < sel.Count; i++)
                {
                    if (sel[i] != null) SolidWallCohesionBehavior.SetFormationHoldFireAim(sel[i]);
                }
                InformationManager.DisplayMessage(new InformationMessage("Hold Fire (Bows Drawn)"));
            }
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return SolidWallCohesionBehavior.IsFormationHoldFireAim(formation);
        }
    }

    internal sealed class FireAtWillVisualOrder : VisualOrder
    {
        public FireAtWillVisualOrder()
            : base("order_toggle_fire")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Fire at Will", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null) return;
            var sel = orderController.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null) SolidWallCohesionBehavior.SetFormationFireAtWill(sel[i]);
            }
            InformationManager.DisplayMessage(new InformationMessage("Fire at Will"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return formation != null &&
                   formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                   !SolidWallCohesionBehavior.IsFormationHoldFireAim(formation) &&
                   !SolidWallCohesionBehavior.IsFormationInVolleyRelease(formation);
        }
    }

    internal sealed class FiringModesVisualOrderSet : VisualOrderSet
    {
        public FiringModesVisualOrderSet()
        {
            AddOrder(new UseMeleeVisualOrder());
            AddOrder(new VolleyHoldOrFireVisualOrder());
            AddOrder(new FireAtWillVisualOrder());
            AddOrder(new ReturnVisualOrder());
        }

        public override bool IsSoloOrder
        {
            get { return false; }
        }

        public override string StringId
        {
            get { return "order_type_firing"; }
        }

        public override string IconId
        {
            get { return "order_toggle_fire"; }
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Fire Orders", null);
        }
    }

    [HarmonyPatch(typeof(VisualOrderFactory), "GetOrders")]
    internal static class InjectSkirmishToggleOrderPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref MBReadOnlyList<VisualOrderSet> __result)
        {
            try
            {
                if (__result == null || __result.Count == 0)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.EnableSkirmishOrderButton))
                {
                    return;
                }

                if (Mission.Current == null || Mission.Current.CombatType != Mission.MissionCombatType.Combat)
                {
                    return;
                }

                int fireIdx = -1;
                for (int i = 0; i < __result.Count; i++)
                {
                    VisualOrderSet s = __result[i];
                    if (s == null)
                    {
                        continue;
                    }
                    if (s.StringId == "order_toggle_skirmish" || s.StringId == "order_type_firing")
                    {
                        return;
                    }
                    if (fireIdx < 0 && s.StringId != null && s.StringId.IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        fireIdx = i;
                    }
                }

                MBList<VisualOrderSet> newList = new MBList<VisualOrderSet>();
                for (int i = 0; i < __result.Count; i++)
                {
                    if (i == fireIdx)
                    {
                        newList.Add(new FiringModesVisualOrderSet());
                        newList.Add(new SkirmishVisualOrderSet());
                    }
                    else
                    {
                        newList.Add(__result[i]);
                    }
                }

                if (fireIdx < 0)
                {
                    newList.Add(new FiringModesVisualOrderSet());
                    newList.Add(new SkirmishVisualOrderSet());
                }

                __result = newList;
            }
            catch (Exception ex)
            {
                SubModule.Log("InjectSkirmishToggleOrderPatch error: " + ex);
            }
        }
    }
}
