using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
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

        [HarmonyPrefix]
        [HarmonyPatch("ManageFormationCounts", new Type[] { })]
        private static bool ManageFormationCountsNoArgsPrefix(TacticComponent __instance)
        {
            if (__instance != null && ShouldPreservePlayerFormations(__instance.Team))
            {
                return false;
            }
            return true;
        }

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

        [HarmonyPrefix]
        [HarmonyPatch("AssignTacticFormations1121")]
        private static bool AssignTacticFormations1121Prefix(TacticComponent __instance)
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

        [HarmonyPrefix]
        [HarmonyPatch("FindBestBehavior")]
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(FormationAI __instance)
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

                    // Pure chaotic charge / flank-charge behaviors are NEVER allowed for Shield Wall infantry
                    if (name == "BehaviorCharge" ||
                        name == "BehaviorTacticalCharge" ||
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

                    // Defensive / positional / retreat behaviors (respect RBM defensive tactics!)
                    if (name == "BehaviorDefend" ||
                        name == "BehaviorHoldHighGround" ||
                        name == "BehaviorRetreat" ||
                        name == "BehaviorPullBack" ||
                        name == "BehaviorRegroup" ||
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

                // Respect RBM / Vanilla defensive tactics when the commander genuinely chose to Defend / Hold Choke / Retreat
                bool tacticWantsDefense = maxDefendWeight > 0.5f && maxDefendWeight >= maxOffenseWeight;
                if (tacticWantsDefense)
                {
                    solidWall.WeightFactor = 0f;
                }
                else
                {
                    // Commander wants to advance / engage / attack -> BehaviorSolidWallInfantry cleanly takes ownership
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
                            name == "RBMBehaviorForwardSkirmish" ||
                            name == "RBMBehaviorReact" ||
                            name == "RBMBehaviorReservePlug")
                        {
                            b.WeightFactor = 0f;
                        }
                    }

                    solidWall.WeightFactor = Math.Max(3.0f, maxAnyWeight * 2.0f);
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("FormationAI.FindBestBehavior Prefix error: " + ex);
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

    // =========================================================================
    // 3. FIX ENGAGE (MovementOrderAdvance) WALKING THROUGH ENEMY LINES (THREAD-SAFE!)
    // =========================================================================
    [HarmonyPatch(typeof(MovementOrder))]
    internal static class ClampInfantryEngagePositionPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("GetPositionAux")]
        [HarmonyPriority(Priority.Last)]
        private static void GetPositionAuxPostfix(
            ref MovementOrder __instance,
            ref WorldPosition __result,
            Formation f)
        {
            try
            {
                if (__instance.OrderEnum != MovementOrder.MovementOrderEnum.Advance)
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.EnableCombatSpacing))
                {
                    return;
                }

                if (f == null || f.CountOfUnits < 5 || f.QuerySystem == null || !f.QuerySystem.IsInfantryFormationReadOnly)
                {
                    return;
                }

                ArrangementOrder.ArrangementOrderEnum arr = f.ArrangementOrder.OrderEnum;
                if (arr == ArrangementOrder.ArrangementOrderEnum.Loose || arr == ArrangementOrder.ArrangementOrderEnum.Scatter)
                {
                    return;
                }

                // Thread-safe enemy target lookup
                Formation enemy = f.TargetFormation;
                if (enemy == null || enemy.CountOfUnits <= 0)
                {
                    FormationQuerySystem closest = f.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly;
                    if (closest != null)
                    {
                        enemy = closest.Formation;
                    }
                }

                if (enemy == null || enemy.CountOfUnits <= 0)
                {
                    return;
                }

                Vec2 myCenter = f.CachedAveragePosition;
                Vec2 enemyCenter = enemy.CachedAveragePosition;
                if (!myCenter.IsValid || !enemyCenter.IsValid)
                {
                    return;
                }

                Vec2 toEnemy = enemyCenter - myCenter;
                float centerDist = toEnemy.Length;
                if (centerDist < 0.05f)
                {
                    return;
                }

                Vec2 dir = toEnemy / centerDist;
                float myHalfDepth = f.Depth * 0.5f;
                if (myHalfDepth < 0.8f) myHalfDepth = 0.8f;
                else if (myHalfDepth > 6.0f) myHalfDepth = 6.0f;

                float enemyHalfExtent = BehaviorSolidWallInfantry.ComputeDirectionalHalfExtent(enemy, dir);
                float combatGap = SolidWallCohesionBehavior.GetCachedFormationCombatGap(f);

                // Stop cleanly at weapon-reach distance IN FRONT of the enemy frontline (never walk through!)
                Vec2 engageCenter = enemyCenter - dir * (enemyHalfExtent + myHalfDepth + combatGap);

                if (__result.IsValid)
                {
                    Vec2 resPos = __result.AsVec2;
                    // Only clamp if Vanilla/RBM Advance would walk PAST engageCenter into/through the enemy line
                    if (Vec2.DotProduct(resPos - engageCenter, dir) > 0f)
                    {
                        if (mission.IsPositionInsideBoundaries(engageCenter))
                        {
                            WorldPosition clamped = __result;
                            clamped.SetVec2MT(engageCenter);
                            if (clamped.IsValid && clamped.GetNavMeshMT() != UIntPtr.Zero)
                            {
                                __result = clamped;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("GetSubstituteOrder")]
        [HarmonyPriority(Priority.Last)]
        private static void GetSubstituteOrderPostfix(
            ref MovementOrder __instance,
            ref MovementOrder __result,
            Formation formation)
        {
            try
            {
                if (__instance.OrderEnum != MovementOrder.MovementOrderEnum.Advance || formation == null)
                {
                    return;
                }

                if (__result.OrderEnum != MovementOrder.MovementOrderEnum.Charge &&
                    __result.OrderEnum != MovementOrder.MovementOrderEnum.ChargeToTarget)
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && !cfg.EnableMod)
                {
                    return;
                }

                if (formation.QuerySystem == null || !formation.QuerySystem.IsInfantryFormationReadOnly)
                {
                    return;
                }

                bool blockForAI = formation.IsAIControlled && (cfg == null || cfg.AIInfantryAdvanceInsteadOfCharge);
                bool blockForShieldWall = formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                                          (cfg == null || cfg.ShieldWallStayStill);

                if (blockForAI || blockForShieldWall)
                {
                    __result = MovementOrder.MovementOrderStop;
                }
            }
            catch
            {
            }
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
}
