using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using static SolidWallCohesion.SolidWallCohesionBehavior;

namespace SolidWallCohesion
{
    internal static class FormationState
    {
        internal static bool IsFormationUnderMissileThreat(Formation form, float now)
        {
            if (form == null)
            {
                return false;
            }
            float until;
            return UnderMissileFireUntil.TryGetValue(form, out until) && now <= until;
        }

        internal static bool IsAgentInShieldWallMelee(int agentIndex)
        {
            return AgentsInShieldWallMelee.ContainsKey(agentIndex);
        }

        internal static float GetLastFormationMeleeContactTime(Formation form)
        {
            if (form == null)
            {
                return -999f;
            }
            float t;
            return LastFormationMeleeContactTime.TryGetValue(form, out t) ? t : -999f;
        }

        internal static float GetLastFormationMeleeAttackTime(Formation form)
        {
            if (form == null)
            {
                return -999f;
            }
            float t;
            return LastFormationMeleeAttackTime.TryGetValue(form, out t) ? t : -999f;
        }

        internal static byte GetAgentWallStatus(int agentIndex)
        {
            byte status;
            return AgentWallStatus.TryGetValue(agentIndex, out status) ? status : WallStatusNeutral;
        }

        internal static bool IsAgentBoggedOnWall(int agentIndex)
        {
            return AgentsBoggedOnWall.ContainsKey(agentIndex);
        }

        internal static bool IsAgentInteriorWallSoldier(int agentIndex)
        {
            byte s;
            return AgentWallSupport.TryGetValue(agentIndex, out s) && (s & 0x80) != 0;
        }

        internal static int GetAgentRearSupportCount(int agentIndex)
        {
            byte s;
            return AgentWallSupport.TryGetValue(agentIndex, out s) ? (s & 0x7F) : 0;
        }

        internal static void SetFormationWithdrawing(Formation form, bool withdrawing)
        {
            if (form == null)
            {
                return;
            }
            if (withdrawing)
            {
                WithdrawingFormations[form] = 1;
            }
            else
            {
                byte ignored;
                WithdrawingFormations.TryRemove(form, out ignored);
            }
        }

        internal static bool IsFormationWithdrawing(Formation form)
        {
            return form != null && WithdrawingFormations.ContainsKey(form);
        }

        internal static void OnFormationDelegatedToAI(Formation form)
        {
            if (form == null || form.QuerySystem == null)
            {
                return;
            }
            byte ignoredManual;
            UserManuallyDisabledSkirmish.TryRemove(form, out ignoredManual);
            float ignoredTime;
            SkirmishDisabledAtTime.TryRemove(form, out ignoredTime);
            if ((EnableAIArcherAutoSkirmish && form.QuerySystem.IsRangedFormation && SkirmishAndHoldFireFeature.FormationHasRangedAmmo(form)) ||
                (EnableInfantryAutoSkirmish && form.QuerySystem.IsInfantryFormation && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(form)))
            {
                SetFormationSkirmishing(form, true);
            }
        }

        internal static void SetFormationSkirmishingManual(Formation form, bool enabled)
        {
            if (form == null)
            {
                return;
            }
            if (enabled)
            {
                byte ignored;
                UserManuallyDisabledSkirmish.TryRemove(form, out ignored);
            }
            else
            {
                UserManuallyDisabledSkirmish[form] = 1;
            }
            SetFormationSkirmishing(form, enabled);
        }

        internal static void SetFormationSkirmishing(Formation form, bool enabled)
        {
            if (form == null)
            {
                return;
            }
            AutoSkirmishInitialized[form] = 1;
            if (enabled)
            {
                float ignoredTime;
                SkirmishDisabledAtTime.TryRemove(form, out ignoredTime);
                SkirmishingFormations[form] = 1;
                bool isArcher = form.QuerySystem != null && (form.QuerySystem.IsRangedFormation || form.QuerySystem.IsRangedCavalryFormation);
                if ((isArcher && SkirmishAndHoldFireFeature.FormationHasRangedAmmo(form)) || (!isArcher && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(form)))
                {
                    SkirmishStartedWithAmmo[form] = 1;
                }
            }
            else
            {
                byte ignored;
                SkirmishingFormations.TryRemove(form, out ignored);
                SkirmishStartedWithAmmo.TryRemove(form, out ignored);
                if (Mission.Current != null)
                {
                    SkirmishDisabledAtTime[form] = Mission.Current.CurrentTime;
                }
            }
        }

        internal static bool IsFormationEngagedInMelee(Formation form, float now)
        {
            if (form == null)
            {
                return false;
            }
            return ((now - GetLastFormationMeleeContactTime(form)) <= 2.5f) ||
                   BehaviorSolidWallInfantry.HasActiveFrontlineContact(form, 2.2f);
        }

        internal static bool IsFormationSkirmishing(Formation form)
        {
            return form != null && SkirmishingFormations.ContainsKey(form);
        }

        internal static void ReleaseHoldFireSuppression(Agent agent)
        {
            if (agent != null && agent.IsActive() && HoldFireSuppressedAgents.Remove(agent.Index))
            {
                agent.SetAutomaticTargetSelection(true);
            }
        }

        internal static void ReleaseFormationHoldFireSuppression(Formation form)
        {
            if (form == null)
            {
                return;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null)
            {
                return;
            }
            for (int i = 0; i < units.Count; i++)
            {
                ReleaseHoldFireSuppression(units[i] as Agent);
            }
        }

        internal static void SetFormationUseMelee(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            UseMeleeFormations[form] = 1;
            ReleaseFormationHoldFireSuppression(form);
            form.SetFiringOrder(FiringOrder.FiringOrderHoldYourFire);
        }

        internal static void SetFormationHoldFireAim(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            UseMeleeFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            HoldFireAimFormations[form] = 1;
            // Keep FiringOrder as FireAtWill so native C++ naturally holds the bow equipped
            // without ever fighting for melee every tick!
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static void TriggerSynchronizedVolleyFire(Formation form)
        {
            if (form == null)
            {
                return;
            }
            if (!form.IsAIControlled)
            {
                // Manual player Hold Fire -> FIRE! releases suppression together and stays in Fire at Will
                SetFormationFireAtWill(form);
                return;
            }
            byte ignoredB;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            UseMeleeFormations.TryRemove(form, out ignoredB);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            ReleaseFormationHoldFireSuppression(form);
            float now = Mission.Current != null ? Mission.Current.CurrentTime : 0f;
            VolleyFireReleaseUntil[form] = now + 3.0f;
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static void SetFormationFireAtWill(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            UseMeleeFormations.TryRemove(form, out ignoredB);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            ReleaseFormationHoldFireSuppression(form);
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static bool IsFormationHoldFireAim(Formation form)
        {
            return form != null && HoldFireAimFormations.ContainsKey(form);
        }

        internal static bool IsFormationUseMelee(Formation form)
        {
            return form != null && UseMeleeFormations.ContainsKey(form);
        }

        internal static bool IsFormationInVolleyRelease(Formation form)
        {
            return form != null && VolleyFireReleaseUntil.ContainsKey(form);
        }

        internal static bool ShouldInfantryScreenForArchers(Formation form)
        {
            if (form == null || !form.IsAIControlled || form.Team == null)
            {
                return false;
            }
            TeamTacticalScenario sc;
            return TeamScenarios.TryGetValue(form.Team, out sc) && sc == TeamTacticalScenario.ArcherVolleyDuel;
        }

        internal static bool ShouldInfantryPushUnderArchers(Formation form)
        {
            if (form == null || !form.IsAIControlled || form.Team == null)
            {
                return false;
            }
            TeamTacticalScenario sc;
            return TeamScenarios.TryGetValue(form.Team, out sc) && sc == TeamTacticalScenario.InfantryPushUnderArchers;
        }

        internal static ArcherScreenPhase GetTeamArcherPhase(Team team)
        {
            if (team == null)
            {
                return ArcherScreenPhase.None;
            }
            ArcherScreenPhase phase;
            return TeamArcherPhases.TryGetValue(team, out phase) ? phase : ArcherScreenPhase.None;
        }

        internal static bool IsArcherInScreenPassThrough(Formation archerForm)
        {
            if (archerForm == null || !archerForm.IsAIControlled || archerForm.Team == null)
            {
                return false;
            }
            ArcherScreenPhase phase = GetTeamArcherPhase(archerForm.Team);
            return phase == ArcherScreenPhase.PassThroughForward || phase == ArcherScreenPhase.PassThroughRetreat;
        }

        internal static bool ShouldOpenPassageForArchers(Formation infForm)
        {
            if (infForm == null || !infForm.IsAIControlled || infForm.Team == null ||
                infForm.QuerySystem == null || !infForm.QuerySystem.IsInfantryFormation ||
                Mission.Current == null)
            {
                return false;
            }

            ArcherScreenPhase phase = GetTeamArcherPhase(infForm.Team);
            if (phase != ArcherScreenPhase.PassThroughForward && phase != ArcherScreenPhase.PassThroughRetreat)
            {
                return false;
            }

            if (infForm.QuerySystem.IsUnderCavalryChargeFromFront ||
                (Mission.Current.CurrentTime - GetLastFormationMeleeContactTime(infForm)) <= 5.0f)
            {
                return false;
            }

            Formation primaryEnemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(infForm);
            if (primaryEnemy == null || primaryEnemy.CountOfUnits <= 0)
            {
                return false;
            }

            Vec2 infCenter = infForm.CachedAveragePosition;
            Vec2 toEnemy = primaryEnemy.CachedAveragePosition - infCenter;
            float dist = toEnemy.Length;
            if (dist < 0.05f)
            {
                return false;
            }

            float closestEnemyEdge = Math.Max(0f, dist - infForm.Depth * 0.5f - primaryEnemy.Depth * 0.5f);
            // Emergency guard: NEVER open Loose passage if an enemy is within 18m of infantry!
            if (closestEnemyEdge <= 18.0f)
            {
                return false;
            }

            Vec2 dirInfToEnemy = toEnemy / dist;
            var forms = infForm.Team.FormationsIncludingEmpty;
            if (forms == null)
            {
                return false;
            }

            for (int i = 0; i < forms.Count; i++)
            {
                Formation af = forms[i];
                if (af == null || !af.IsAIControlled || af.CountOfUnits < 5 || af.QuerySystem == null || !af.QuerySystem.IsRangedFormation)
                {
                    continue;
                }
                float archerAhead = Vec2.DotProduct(af.CachedAveragePosition - infCenter, dirInfToEnemy);
                if (archerAhead > -6.0f && archerAhead < 10.0f)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void GetFormationRecentKillLoss(Formation form, float now, float windowSeconds, out int kills, out int losses)
        {
            kills = 0;
            losses = 0;
            if (form == null)
            {
                return;
            }

            float cutoff = now - windowSeconds;
            lock (KillLossLock)
            {
                List<float> kList;
                if (FormationRecentKills.TryGetValue(form, out kList) && kList != null)
                {
                    PruneTimestamps(kList, cutoff);
                    kills = kList.Count;
                }

                List<float> lList;
                if (FormationRecentLosses.TryGetValue(form, out lList) && lList != null)
                {
                    PruneTimestamps(lList, cutoff);
                    losses = lList.Count;
                }
            }
        }

        private static void PruneTimestamps(List<float> list, float cutoff)
        {
            int removeCount = 0;
            while (removeCount < list.Count && list[removeCount] < cutoff)
            {
                removeCount++;
            }
            if (removeCount > 0)
            {
                list.RemoveRange(0, removeCount);
            }
        }

        internal static byte ComputeWallSupport(Mission mission, MBList<Agent> nearbyBuffer, Agent agent, Formation formation)
        {
            Vec2 pos = agent.Position.AsVec2;
            Vec2 facing = formation.Direction;
            if (!facing.IsValid || facing.LengthSquared < 0.01f)
            {
                facing = agent.LookDirection.AsVec2;
            }
            facing.Normalize();
            Vec2 right = facing.RightVec();

            int shoulders = 0;
            int rear = 0;
            nearbyBuffer.Clear();
            mission.GetNearbyAllyAgents(pos, 3.0f, agent.Team, nearbyBuffer);
            for (int i = 0; i < nearbyBuffer.Count; i++)
            {
                Agent o = nearbyBuffer[i];
                if (o == null || o == agent || !o.IsActive() || !o.IsHuman || o.HasMount || o.Formation != formation)
                {
                    continue;
                }
                Vec2 d = o.Position.AsVec2 - pos;
                float fwd = Vec2.DotProduct(d, facing);
                float lat = Math.Abs(Vec2.DotProduct(d, right));
                if (Math.Abs(fwd) <= 1.0f && lat <= 2.4f)
                {
                    shoulders++;
                }
                else if (fwd < -0.6f && fwd >= -2.8f && lat <= 1.4f)
                {
                    rear++;
                }
            }

            byte result = (byte)Math.Min(2, rear);
            if (shoulders >= 2)
            {
                result |= 0x80;
            }
            return result;
        }

        internal static float GetFormationWallBraceStrength(Formation form)
        {
            if (form == null)
            {
                return 0f;
            }
            float val;
            return FormationWallBraceStrength.TryGetValue(form, out val) ? val : 0f;
        }

        /// <summary>
        /// Returns local FriendlyMeleePower / EnemyMeleePower for this formation (width-aware for 20v20 up to 1000-man battles).
        /// >= 1.0 means this formation has equal or superior power; &lt; 0.80 means clear tactical disadvantage.
        /// </summary>
        internal static float GetFormationPowerAdvantageRatio(Formation form)
        {
            if (form == null)
            {
                return 1.0f;
            }
            float val;
            return FormationAllyToEnemyPowerRatio.TryGetValue(form, out val) ? val : 1.0f;
        }

        internal static bool TryGetFormationPowerAdvantageRatio(Formation form, out float ratio)
        {
            if (form == null)
            {
                ratio = 0f;
                return false;
            }
            return FormationAllyToEnemyPowerRatio.TryGetValue(form, out ratio);
        }

        internal static bool IsFormationCharging(Formation form)
        {
            MovementOrder.MovementOrderEnum ord = FormationFeatureHelpers.GetMovementOrderEnum(form);
            return ord == MovementOrder.MovementOrderEnum.Charge ||
                   ord == MovementOrder.MovementOrderEnum.ChargeToTarget;
        }


    }
}
