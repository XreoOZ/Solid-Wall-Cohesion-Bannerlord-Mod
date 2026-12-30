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
                if (agent == null || agentDrivenProperties == null || !agent.IsHuman || agent.HasMount || agent.IsRangedCached)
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

                // Counter RBM's overly passive 0.15 attack / 1.00 shield-turtle stats so Rank 1/2/3 infantry actively strike!
                if (agentDrivenProperties.AIAttackOnDecideChance < 0.72f)
                {
                    agentDrivenProperties.AIAttackOnDecideChance = 0.72f;
                }
                if (agentDrivenProperties.AIDecideOnAttackChance < 0.78f)
                {
                    agentDrivenProperties.AIDecideOnAttackChance = 0.78f;
                }
                if (agentDrivenProperties.AIAttackOnParryChance < 0.65f)
                {
                    agentDrivenProperties.AIAttackOnParryChance = 0.65f;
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
            if (agent == null || hac == null || !agent.IsActive() || !agent.IsHuman || agent.HasMount || agent.IsRangedCached)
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
                reachM = wielded.CurrentUsageItem.WeaponLength / 100.0f;
            }

            float innerReach = Math.Max(1.85f, reachM + 0.65f);
            float outerCutoff = innerReach + 0.85f;

            // 1. Lower GoToPos near own slot (0m..1.5m -> 0.5..4.5) so attacks are NEVER canceled by 30cm slot micro-adjusts,
            //    while ramping sharply to 12.0 beyond 3.5m so marching and anti-drift cohesion stay rock-solid!
            hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 0.5f, 1.5f, 4.5f, 3.5f, 12.0f);

            // 2. Full Charge-level Melee priority (10.0 -> 8.0) inside weapon reach so Rank 1, Rank 2 spears, and Rank 3 pikes
            //    all strike aggressively, dropping to 0.05 beyond outerCutoff so nobody breaks ranks to chase!
            hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 10.0f, innerReach, 8.0f, outerCutoff, 0.05f);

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
                if (__instance == null || !__instance.IsActive() || !__instance.IsHuman || __instance.HasMount || __instance.IsRangedCached)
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
                            maxCheck = Math.Max(2.2f, (w.CurrentUsageItem.WeaponLength / 100.0f) + 1.4f);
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
