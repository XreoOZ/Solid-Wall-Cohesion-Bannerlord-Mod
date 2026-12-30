using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace SolidWallCohesion
{
    public class SubModule : MBSubModuleBase
    {
        internal static readonly string DebugLogPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Modules", "SolidWallCohesion", "debug.log");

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
            Log("UNSTABLE: all runtime Harmony patches disabled for crash isolation");
        }

        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
        }
    }

    [HarmonyPatch(typeof(TacticComponent))]
    internal static class KeepSplitFormationsTacticPatches
    {
        internal static bool ShouldPreservePlayerFormations(Team team)
        {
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

    [HarmonyPatch(typeof(Formation))]
    internal static class PreventAIChaoticChargePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("SetMovementOrder")]
        private static void SetMovementOrderPrefix(Formation __instance, ref MovementOrder __0)
        {
            var cfg = ModSettings.Instance;
            if (cfg != null && (!cfg.EnableMod || !cfg.AIInfantryAdvanceInsteadOfCharge))
            {
                return;
            }

            if (__instance == null ||
                __instance.CountOfUnits < 10 ||
                __instance.QuerySystem == null ||
                !__instance.QuerySystem.IsInfantryFormation ||
                Mission.Current == null ||
                !Mission.Current.IsFieldBattle)
            {
                return;
            }

            if (__0.OrderEnum == MovementOrder.MovementOrderEnum.FallBack)
            {
                __instance.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                return;
            }

            if (__instance.IsAIControlled &&
                (__0.OrderEnum == MovementOrder.MovementOrderEnum.Charge ||
                 __0.OrderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget))
            {
                if (!HasInfantryAdvantage(__instance))
                {
                    __0 = __instance.Team != null &&
                        __instance.Team.IsPlayerTeam
                        ? MovementOrder.MovementOrderAdvance
                        : MovementOrder.MovementOrderRetreat;
                }
            }
        }

        private static bool HasInfantryAdvantage(Formation formation)
        {
            if (formation == null || formation.Team == null || Mission.Current == null)
            {
                return false;
            }

            Vec2 position = formation.QuerySystem != null
                ? formation.QuerySystem.AverageAllyPosition
                : formation.CurrentPosition;
            int ownCount = formation.CountOfUnits;
            int enemyCount = 0;
            var teams = Mission.Current.Teams;
            if (teams == null)
            {
                return false;
            }

            for (int i = 0; i < teams.Count; i++)
            {
                Team team = teams[i];
                if (team == null || !team.IsValid || team.Side == formation.Team.Side)
                {
                    continue;
                }
                var formations = team.FormationsIncludingEmpty;
                if (formations == null)
                {
                    continue;
                }

                for (int f = 0; f < formations.Count; f++)
                {
                    Formation enemyFormation = formations[f];
                    if (enemyFormation == null ||
                        enemyFormation.CountOfUnits <= 0 ||
                        enemyFormation.QuerySystem == null ||
                        !enemyFormation.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    Vec2 enemyPosition = enemyFormation.QuerySystem.AverageAllyPosition;
                    if (position.DistanceSquared(enemyPosition) <= 625f)
                    {
                        enemyCount += enemyFormation.CountOfUnits;
                    }
                }
            }

            return ownCount >= 10 && enemyCount > 0 && ownCount >= enemyCount * 1.15f;
        }
    }

    [HarmonyPatch(typeof(OrderOfBattleFormationClassVM))]
    internal static class OrderOfBattleNumericInputPatch
    {
        private static bool _isInternalTextUpdate;
        private static readonly FieldInfo BelongedItemField =
            typeof(OrderOfBattleFormationClassVM).GetField("BelongedFormationItem", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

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

            // Parse leading integer typed by user (e.g. "60" or "60 / 299" -> 60)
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
