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
            Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "Modules", "SolidWallCohesion", "debug.log"));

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

    [HarmonyPatch(typeof(BehaviorCharge))]
    internal static class PreventInfantryBehaviorChargePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("GetAiWeight")]
        private static bool GetAiWeightPrefix(BehaviorCharge __instance, ref float __result)
        {
            try
            {
                if (Mission.Current == null ||
                    Mission.Current.Mode != MissionMode.Battle ||
                    !Mission.Current.IsDeploymentFinished ||
                    !Mission.Current.IsFieldBattle)
                {
                    return true;
                }

                var cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AIInfantryAdvanceInsteadOfCharge))
                {
                    return true;
                }

                Formation form = __instance != null ? __instance.Formation : null;
                if (form != null &&
                    form.IsAIControlled &&
                    form.CountOfUnits >= 10 &&
                    form.QuerySystem != null &&
                    form.QuerySystem.IsInfantryFormation)
                {
                    __result = 0f;
                    return false;
                }
            }
            catch (Exception ex)
            {
                SubModule.Log("BehaviorCharge.GetAiWeight error: " + ex);
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(BehaviorCharge), "GetAiWeight")]
    internal static class DisableAIInfantryChargeBehaviorPatch
    {
        [HarmonyPostfix]
        private static void GetAiWeightPostfix(BehaviorCharge __instance, ref float __result)
        {
            try
            {
                if (Mission.Current == null ||
                    Mission.Current.Mode != MissionMode.Battle ||
                    !Mission.Current.IsDeploymentFinished ||
                    !Mission.Current.IsFieldBattle)
                {
                    return;
                }

                var cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AIInfantryAdvanceInsteadOfCharge))
                {
                    return;
                }

                Formation f = __instance != null ? __instance.Formation : null;
                if (f != null &&
                    f.IsAIControlled &&
                    f.CountOfUnits >= 10 &&
                    f.QuerySystem != null &&
                    f.QuerySystem.IsInfantryFormation)
                {
                    __result = 0f;
                }
            }
            catch
            {
            }
        }
    }

    internal static class ProjectileHoldHelper
    {
        internal static readonly HashSet<Formation> HoldingForProjectiles = new HashSet<Formation>();

        internal static bool ShouldHoldForProjectiles(Formation formation)
        {
            if (formation == null || formation.Team == null || formation.QuerySystem == null || Mission.Current == null)
            {
                return false;
            }

            Vec2 myPos = formation.QuerySystem.AverageAllyPosition;
            float closestEnemyDist = GetClosestEnemyFormationDistance(formation.Team.Side, myPos);
            if (closestEnemyDist <= 12.0f || closestEnemyDist > 150.0f)
            {
                return false;
            }

            // 1. Cek proyektil lempar (javelin / throwing axe) di formasi infanteri ini sendiri (jarak 12m - 48m)
            // Wajib STAY sampai habis (< 5% yang tersisa)!
            if (closestEnemyDist <= 48.0f && HasSignificantThrownAmmo(formation))
            {
                return true;
            }

            // 2. Cek panah / bolt di formasi Archer / Horse Archer tim ini (jarak 30m - 145m)
            if (closestEnemyDist > 30.0f && closestEnemyDist <= 145.0f && TeamHasSignificantRangedAmmo(formation.Team))
            {
                return true;
            }

            return false;
        }

        private static float GetClosestEnemyFormationDistance(BattleSideEnum mySide, Vec2 myPos)
        {
            float bestDistSq = float.MaxValue;
            var teams = Mission.Current.Teams;
            if (teams == null)
            {
                return float.MaxValue;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team other = teams[t];
                if (other == null || !other.IsValid || other.Side == mySide)
                {
                    continue;
                }

                var forms = other.FormationsIncludingEmpty;
                if (forms == null)
                {
                    continue;
                }

                for (int f = 0; f < forms.Count; f++)
                {
                    Formation ef = forms[f];
                    if (ef != null && ef.CountOfUnits > 0 && ef.QuerySystem != null)
                    {
                        float dSq = myPos.DistanceSquared(ef.QuerySystem.AverageAllyPosition);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                        }
                    }
                }
            }

            return bestDistSq < float.MaxValue ? (float)Math.Sqrt(bestDistSq) : float.MaxValue;
        }

        private static bool HasSignificantThrownAmmo(Formation formation)
        {
            var units = formation.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int totalSampled = 0;
            int withThrown = 0;
            int step = Math.Max(1, units.Count / 20);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a != null && a.IsActive() && a.IsHuman && a.Equipment != null)
                {
                    totalSampled++;
                    if (a.Equipment.ContainsThrownWeapon())
                    {
                        withThrown++;
                    }
                }
            }

            return totalSampled > 0 && (withThrown * 100 >= totalSampled * 5);
        }

        private static bool TeamHasSignificantRangedAmmo(Team team)
        {
            var forms = team.FormationsIncludingEmpty;
            if (forms == null)
            {
                return false;
            }

            int totalRangedSampled = 0;
            int withAmmo = 0;
            for (int f = 0; f < forms.Count; f++)
            {
                Formation rf = forms[f];
                if (rf == null || rf.CountOfUnits < 5 || rf.QuerySystem == null)
                {
                    continue;
                }

                if (!rf.QuerySystem.IsRangedFormation && !rf.QuerySystem.IsRangedCavalryFormation)
                {
                    continue;
                }

                var units = rf.UnitsWithoutLooseDetachedOnes;
                if (units == null || units.Count == 0)
                {
                    continue;
                }

                int step = Math.Max(1, units.Count / 15);
                for (int i = 0; i < units.Count; i += step)
                {
                    Agent a = units[i] as Agent;
                    if (a != null && a.IsActive() && a.IsHuman && a.Equipment != null)
                    {
                        totalRangedSampled++;
                        if (a.Equipment.ContainsNonConsumableRangedWeaponWithAmmo())
                        {
                            withAmmo++;
                        }
                    }
                }
            }

            return totalRangedSampled > 0 && (withAmmo * 100 >= totalRangedSampled * 15);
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
