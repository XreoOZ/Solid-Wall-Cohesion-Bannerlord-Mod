using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using static SolidWallCohesion.SolidWallCohesionBehavior;
using static SolidWallCohesion.FormationState;

namespace SolidWallCohesion
{
    internal static class InfantryCohesionFeature
    {
        // =====================================================================
        internal static void Update(
            SolidWallCohesionBehavior coordinator,
            Mission mission,
            bool isField,
            MBList<Agent> nearbyBuffer,
            Dictionary<Formation, Agent> formationAnchors,
            ModSettings settings)
        {
            bool enableAntiChargeWall = settings == null || settings.EnableAntiChargeWall;
            bool aggressiveShieldWallCombat = settings == null || settings.AggressiveShieldWallCombat;
            bool enableRegroupPullBack = settings == null || settings.EnableRegroupPullBack;
            float chargeExhaustionMoraleShock = settings != null ? settings.ChargeExhaustionMoraleShock : 1.0f;
            float waveringMoraleFloor = settings != null ? settings.WaveringMoraleFloor : 25.0f;
            float solidWallMoraleBonus = settings != null ? settings.SolidWallMoraleBonus : 2.0f;
            float maxRegimentDrift = settings != null ? settings.MaxRegimentDrift : 18.0f;
            float closeCohesionRadius = settings != null ? settings.CloseCohesionRadius : 3.0f;
            float supportRadius = settings != null ? settings.SupportRadius : 10.0f;

            var agents = mission != null ? mission.Agents : null;
            if (agents == null)
            {
                return;
            }

            ComputeFormationMainClusters(mission, nearbyBuffer, formationAnchors, supportRadius);
            if (isField)
            {
                RefreshFormationWallBraceStrength(mission, enableAntiChargeWall);
            }

            float allySum = 0f;
            int allyTotal = 0;
            int allyWavering = 0;
            int allyWall = 0;
            int allyChargeWarn = 0;
            float enemySum = 0f;
            int enemyTotal = 0;
            int enemyWavering = 0;
            int enemyWall = 0;
            int enemyChargeWarn = 0;

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!InfantryFeatureHelpers.IsEligibleInfantry(agent))
                {
                    continue;
                }

                Formation formation = agent.Formation;
                CommonAIComponent ai = agent.CommonAIComponent;

                int closeAllies;
                int supportAllies;
                AnalyzeNearbyAllies(mission, nearbyBuffer, agent, closeCohesionRadius, supportRadius, out closeAllies, out supportAllies);

                Agent anchorAgent = null;
                formationAnchors.TryGetValue(formation, out anchorAgent);
                float distToRegiment = 0f;
                bool hasValidAnchor = anchorAgent != null && anchorAgent != agent && anchorAgent.IsActive();
                if (hasValidAnchor)
                {
                    distToRegiment = agent.Position.AsVec2.Distance(anchorAgent.Position.AsVec2);
                }

                bool isLooseOrScatter = FormationFeatureHelpers.IsLooseOrScatter(formation);
                float effectiveMaxDrift = Math.Max(maxRegimentDrift, formation.Width * 0.65f + 10.0f);
                bool farFromRegiment = hasValidAnchor && distToRegiment > effectiveMaxDrift && formation.CountOfUnits > 5;

                MovementOrder.MovementOrderEnum curOrderEnum = FormationFeatureHelpers.GetMovementOrderEnum(formation);
                bool isChargingOrder = curOrderEnum == MovementOrder.MovementOrderEnum.Charge ||
                                       curOrderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget;
                bool isRetreatingOrder = curOrderEnum == MovementOrder.MovementOrderEnum.FallBack ||
                                         curOrderEnum == MovementOrder.MovementOrderEnum.Retreat;

                // Classify agent's live Wall Discipline status for v3.5 Anti-Charge Wall Superiority
                // Strictly require tight shoulder-to-shoulder formation even during clash so swarming troops lose the bonus!
                byte wallStatus = WallStatusNeutral;
                if (isField && enableAntiChargeWall)
                {
                    if (isChargingOrder)
                    {
                        wallStatus = WallStatusRecklessCharger;
                    }
                    else if (!isRetreatingOrder &&
                             !isLooseOrScatter &&
                             !farFromRegiment &&
                             formation.CountOfUnits >= 10 &&
                             closeAllies >= 2 &&
                             supportAllies >= 5)
                    {
                        ArrangementOrder.ArrangementOrderEnum arrEnum = formation.ArrangementOrder.OrderEnum;
                        if (arrEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                            arrEnum == ArrangementOrder.ArrangementOrderEnum.Square ||
                            arrEnum == ArrangementOrder.ArrangementOrderEnum.Circle)
                        {
                            wallStatus = WallStatusBracedShieldWall;
                        }
                        else if (arrEnum == ArrangementOrder.ArrangementOrderEnum.Line)
                        {
                            wallStatus = WallStatusDisciplinedLine;
                        }
                    }
                }
                AgentWallStatus[agent.Index] = wallStatus;

                // Mutual-support snapshot for wall soldiers:
                //  - interior (>= 2 shoulder neighbours within 2.4m) -> protected against side hits too (only rear is open)
                //  - rear supporters (same-formation allies directly behind within 2.8m) -> pushing depth bonus
                if (wallStatus == WallStatusBracedShieldWall || wallStatus == WallStatusDisciplinedLine)
                {
                    AgentWallSupport[agent.Index] = FormationState.ComputeWallSupport(mission, nearbyBuffer, agent, formation);
                }
                else
                {
                    byte ignoredSup;
                    AgentWallSupport.TryRemove(agent.Index, out ignoredSup);
                }

                bool isPlayerSide = agent.Team != null && (agent.Team.IsPlayerTeam || agent.Team.IsPlayerAlly);
                if (wallStatus == WallStatusBracedShieldWall || wallStatus == WallStatusDisciplinedLine)
                {
                    if (isPlayerSide) allyWall++;
                    else enemyWall++;
                }

                // Track whether a Reckless Charger is ACTUALLY bogged down frontally against an intact braced wall
                // (flankers, mop-up chargers, and 2:1 overwhelming armies are NEVER marked bogged -> ZERO boomerang!)
                bool wasBogged = AgentsBoggedOnWall.ContainsKey(agent.Index);
                bool isBogged = false;
                if (isField && enableAntiChargeWall && wallStatus == WallStatusRecklessCharger)
                {
                    int nearbyEnemyWallDefenders = CountNearbyEnemyWallDefenders(mission, nearbyBuffer, agent, 5.5f);
                    if (nearbyEnemyWallDefenders >= 3)
                    {
                        isBogged = true;
                        AgentsBoggedOnWall[agent.Index] = 1;

                        if (isPlayerSide) allyChargeWarn++;
                        else enemyChargeWarn++;

                        if (ai != null && chargeExhaustionMoraleShock > 0.01f && ai.Morale > waveringMoraleFloor)
                        {
                            float shock = chargeExhaustionMoraleShock;
                            if (closeAllies <= 1)
                            {
                                shock *= 1.25f;
                            }
                            ai.Morale = Math.Max(waveringMoraleFloor, ai.Morale - shock);
                        }
                    }
                    else
                    {
                        byte ignored;
                        AgentsBoggedOnWall.TryRemove(agent.Index, out ignored);
                    }
                }
                else if (wasBogged)
                {
                    byte ignored;
                    AgentsBoggedOnWall.TryRemove(agent.Index, out ignored);
                }

                if (wasBogged != isBogged)
                {
                    try
                    {
                        agent.UpdateAgentProperties();
                    }
                    catch
                    {
                    }
                }

                // Solid Wall Morale Bonus (only for non-charging cohesive soldiers!)
                if (ai != null)
                {
                    if (!isChargingOrder && !farFromRegiment && supportAllies >= 5 && (isLooseOrScatter || closeAllies >= 1))
                    {
                        float maxBoostedMorale = Math.Max(ai.InitialMorale * 1.25f, 100f);
                        if (ai.Morale < maxBoostedMorale)
                        {
                            ai.Morale = Math.Min(maxBoostedMorale, ai.Morale + solidWallMoraleBonus);
                        }
                    }

                    if (isPlayerSide)
                    {
                        allySum += ai.Morale;
                        allyTotal++;
                        if (ai.Morale <= waveringMoraleFloor + 5f)
                        {
                            allyWavering++;
                        }
                    }
                    else
                    {
                        enemySum += ai.Morale;
                        enemyTotal++;
                        if (ai.Morale <= waveringMoraleFloor + 5f)
                        {
                            enemyWavering++;
                        }
                    }
                }

                if (!isField || isLooseOrScatter)
                {
                    continue;
                }

                // Keep Rank 1/2/3 melee aggression curve synced AND release C++ EnforceShieldUsage lock
                // ONLY for soldiers with an enemy in front within weapon reach (rear ranks still keep shields raised against arrows!)
                if (aggressiveShieldWallCombat)
                {
                    if (agent.HumanAIComponent != null)
                    {
                        ShieldWallRankSpearAggressionPatch.ApplyShieldWallMeleeCurve(agent, agent.HumanAIComponent);
                    }

                    MovementOrder.MovementOrderEnum ordCheck = FormationFeatureHelpers.GetMovementOrderEnum(formation);
                    bool canMeleeRelease = ordCheck != MovementOrder.MovementOrderEnum.FallBack &&
                                           ordCheck != MovementOrder.MovementOrderEnum.Retreat;
                    if (canMeleeRelease)
                    {
                        float meleeCheckRadius = 2.4f;
                        MissionWeapon curW = agent.WieldedWeapon;
                        if (!curW.IsEmpty && curW.CurrentUsageItem != null && curW.CurrentUsageItem.IsMeleeWeapon && curW.CurrentUsageItem.WeaponLength > 0)
                        {
                            meleeCheckRadius = Math.Max(2.2f, (curW.CurrentUsageItem.WeaponLength / 100.0f) + 1.35f);
                        }

                        nearbyBuffer.Clear();
                        mission.GetNearbyEnemyAgents(agent.Position.AsVec2, meleeCheckRadius, agent.Team, nearbyBuffer);
                        bool hasFrontMeleeEnemy = false;
                        for (int e = 0; e < nearbyBuffer.Count; e++)
                        {
                            Agent en = nearbyBuffer[e];
                            if (en != null && en.IsActive() && en.IsHuman)
                            {
                                hasFrontMeleeEnemy = true;
                                break;
                            }
                        }

                        if (hasFrontMeleeEnemy)
                        {
                            AgentsInShieldWallMelee[agent.Index] = 1;
                            agent.EnforceShieldUsage(Agent.UsageDirection.None);
                        }
                        else
                        {
                            byte ignored;
                            AgentsInShieldWallMelee.TryRemove(agent.Index, out ignored);

                            if (formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                                formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                                formation.QuerySystem != null &&
                                formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation != null &&
                                formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation != null)
                            {
                                Formation closeEnemy = formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation;
                                float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(formation) + Math.Max(4.0f, closeEnemy.Depth * 0.5f + 4.0f);
                                Vec2 closeEnemyPos = closeEnemy.CachedAveragePosition;
                                if (agent.Position.AsVec2.DistanceSquared(closeEnemyPos) <= throwRange * throwRange)
                                {
                                    EquipmentIndex thrownSlot = BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(agent);
                                    if (thrownSlot != EquipmentIndex.None)
                                    {
                                        agent.EnforceShieldUsage(Agent.UsageDirection.None);
                                        if (agent.GetPrimaryWieldedItemIndex() != thrownSlot)
                                        {
                                            Agent.ActionCodeType act = agent.GetCurrentActionType(1);
                                            if (act == Agent.ActionCodeType.Idle ||
                                                act == Agent.ActionCodeType.Guard ||
                                                act == Agent.ActionCodeType.Other)
                                            {
                                                Agent tgt = agent.GetTargetAgent();
                                                bool inCloseMelee = tgt != null && tgt.IsActive() && agent.Position.AsVec2.DistanceSquared(tgt.Position.AsVec2) <= 20.25f;
                                                if (!inCloseMelee)
                                                {
                                                    agent.TryToWieldWeaponInSlot(thrownSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        byte ignored;
                        AgentsInShieldWallMelee.TryRemove(agent.Index, out ignored);
                    }
                }

                if (!enableRegroupPullBack)
                {
                    continue;
                }

                // Surgical Anti-Bait: drop melee target lock ONLY if enemy is far (> 4.5m) or soldier drifted far from regiment.
                // NEVER disable SetAutomaticTargetSelection and NEVER freeze via SetScriptedPositionAndDirection!
                MovementOrder.MovementOrderEnum orderEnum = FormationFeatureHelpers.GetMovementOrderEnum(formation);
                if (orderEnum == MovementOrder.MovementOrderEnum.Charge ||
                    orderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget ||
                    orderEnum == MovementOrder.MovementOrderEnum.FallBack)
                {
                    continue;
                }

                MissionWeapon wielded = agent.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsRangedWeapon)
                {
                    continue;
                }

                Agent currentTarget = agent.GetTargetAgent();
                if (currentTarget != null && currentTarget.IsActive())
                {
                    float targetDistSq = agent.Position.AsVec2.DistanceSquared(currentTarget.Position.AsVec2);
                    ArrangementOrder.ArrangementOrderEnum arrEnum = formation.ArrangementOrder.OrderEnum;
                    float maxLeashSq = (arrEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                                        arrEnum == ArrangementOrder.ArrangementOrderEnum.Square ||
                                        arrEnum == ArrangementOrder.ArrangementOrderEnum.Circle)
                        ? 6.25f   // Strict 2.5m leash for Shield Wall / Square / Circle
                        : 11.56f; // 3.4m leash for Line
                    if (farFromRegiment || targetDistSq > maxLeashSq)
                    {
                        agent.InvalidateTargetAgent();
                    }
                }
            }

            coordinator._allyAvgMorale = allyTotal > 0 ? (allySum / allyTotal) : 0f;
            coordinator._allyWaveringCount = allyWavering;
            coordinator._allyWallCount = allyWall;
            coordinator._allyChargingIntoWallCount = allyChargeWarn;
            coordinator._enemyAvgMorale = enemyTotal > 0 ? (enemySum / enemyTotal) : 0f;
            coordinator._enemyWaveringCount = enemyWavering;
            coordinator._enemyWallCount = enemyWall;
            coordinator._enemyChargingIntoWallCount = enemyChargeWarn;
        }

        private static int CountNearbyEnemyWallDefenders(Mission mission, MBList<Agent> nearbyBuffer, Agent charger, float radius)
        {
            if (charger == null || charger.Team == null)
            {
                return 0;
            }

            Vec2 pos = charger.Position.AsVec2;
            nearbyBuffer.Clear();
            mission.GetNearbyEnemyAgents(pos, radius, charger.Team, nearbyBuffer);

            int count = 0;
            for (int i = 0; i < nearbyBuffer.Count; i++)
            {
                Agent enemy = nearbyBuffer[i];
                if (enemy == null || !enemy.IsActive() || !enemy.IsHuman || enemy.HasMount)
                {
                    continue;
                }

                byte st = GetAgentWallStatus(enemy.Index);
                if ((st == WallStatusBracedShieldWall || st == WallStatusDisciplinedLine) &&
                    GetFormationWallBraceStrength(enemy.Formation) >= 0.20f)
                {
                    // Check if charger is in front of this defender's wall (flankers from rear do NOT suffer frontal wall shock!)
                    Vec2 wallDir = enemy.Formation != null && enemy.Formation.Direction.LengthSquared > 0.01f
                        ? enemy.Formation.Direction.Normalized()
                        : enemy.LookDirection.AsVec2.Normalized();
                    Vec2 toCharger = pos - enemy.Position.AsVec2;
                    if (toCharger.LengthSquared > 0.01f)
                    {
                        toCharger.Normalize();
                        float arc = IsAgentInteriorWallSoldier(enemy.Index) ? -0.35f : 0.15f;
                        if (Vec2.DotProduct(wallDir, toCharger) >= arc)
                        {
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        private static void RefreshFormationWallBraceStrength(Mission mission, bool enableAntiChargeWall)
        {
            var teams = mission != null ? mission.Teams : null;
            if (teams == null)
            {
                return;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var forms = team.FormationsIncludingEmpty;
                for (int f = 0; f < forms.Count; f++)
                {
                    Formation form = forms[f];
                    if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    int myCount = form.CountOfUnits;

                    // 1. Thin-wall size scaling: 10..19 men scales gently; 20+ men = full depth
                    float sizeScale = myCount < 10 ? 0f : (myCount >= 20 ? 1.0f : Math.Max(0.25f, (myCount - 6.0f) / 14.0f));

                    // 2. Width-Aware Power-Weighted Scaling (Count x Troop Quality / Level via FormationMeleeFightingPower):
                    //    Dynamically expands scan radius by formation widths so it works seamlessly from 20v20 up to 500v500+ grand battles!
                    Vec2 myPos = form.CachedAveragePosition;
                    float myW = Math.Max(0f, form.Width);
                    float friendlyPower = 0f;
                    float enemyPower = 0f;

                    for (int ot = 0; ot < teams.Count; ot++)
                    {
                        Team otherTeam = teams[ot];
                        if (otherTeam == null || !otherTeam.IsValid || otherTeam.FormationsIncludingEmpty == null)
                        {
                            continue;
                        }

                        bool isAlly = otherTeam.Side == team.Side;
                        float baseDist = isAlly ? 35.0f : 48.0f;
                        var oForms = otherTeam.FormationsIncludingEmpty;
                        for (int of = 0; of < oForms.Count; of++)
                        {
                            Formation oform = oForms[of];
                            if (oform == null || oform.CountOfUnits <= 0 || oform.QuerySystem == null || !oform.QuerySystem.IsInfantryFormation)
                            {
                                continue;
                            }
                            float dynDist = baseDist + (myW + Math.Max(0f, oform.Width)) * 0.35f;
                            if (myPos.DistanceSquared(oform.CachedAveragePosition) <= dynDist * dynDist)
                            {
                                float fp = oform.QuerySystem.FormationMeleeFightingPower;
                                if (fp <= 0.1f) fp = oform.QuerySystem.FormationPower;
                                if (fp <= 0.1f) fp = oform.CountOfUnits;

                                if (isAlly) friendlyPower += fp;
                                else enemyPower += fp;
                            }
                        }
                    }

                    float ownPower = form.QuerySystem.FormationMeleeFightingPower;
                    if (ownPower <= 0.1f) ownPower = form.QuerySystem.FormationPower;
                    if (ownPower <= 0.1f) ownPower = myCount;
                    if (friendlyPower < ownPower) friendlyPower = ownPower;

                    // Store Ally/Enemy advantage ratio for AI anti-bait hesitation (e.g. < 0.80 = outnumbered/weaker)
                    FormationAllyToEnemyPowerRatio[form] = enemyPower > 0.1f ? (friendlyPower / enemyPower) : 2.0f;

                    float powerRatio = enemyPower / Math.Max(1.0f, friendlyPower);

                    float pressureScale;
                    if (powerRatio <= 1.25f)
                    {
                        pressureScale = 1.0f;
                    }
                    else if (powerRatio >= 2.75f)
                    {
                        pressureScale = 0.25f;
                    }
                    else
                    {
                        // Smooth linear taper from 1.00 (at 1.25x power) down to 0.25 (at 2.75x power)
                        pressureScale = 1.0f - 0.75f * ((powerRatio - 1.25f) / 1.50f);
                    }

                    FormationWallBraceStrength[form] = enableAntiChargeWall ? (sizeScale * pressureScale) : 0f;
                }
            }
        }

        private static void ComputeFormationMainClusters(
            Mission mission,
            MBList<Agent> nearbyBuffer,
            Dictionary<Formation, Agent> formationAnchors,
            float supportRadius)
        {
            formationAnchors.Clear();
            var teams = mission != null ? mission.Teams : null;
            if (teams == null)
            {
                return;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid)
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
                    Formation form = formations[f];
                    if (form == null ||
                        form.CountOfUnits <= 1 ||
                        form.QuerySystem == null ||
                        !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    Agent bestAnchor = FindDensestClusterAgent(mission, nearbyBuffer, form, supportRadius);
                    if (bestAnchor != null)
                    {
                        formationAnchors[form] = bestAnchor;
                    }
                }
            }
        }

        private static Agent FindDensestClusterAgent(Mission mission, MBList<Agent> nearbyBuffer, Formation formation, float supportRadius)
        {
            var units = formation.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return null;
            }

            int total = units.Count;
            int step = Math.Max(1, total / 24);
            Agent bestAgent = null;
            int bestNeighbors = -1;

            for (int i = 0; i < total; i += step)
            {
                Agent cand = units[i] as Agent;
                if (cand == null || !cand.IsActive() || !cand.IsHuman || cand.HasMount)
                {
                    continue;
                }

                CommonAIComponent cAi = cand.CommonAIComponent;
                if (cAi != null && (cAi.IsRetreating || cAi.IsPanicked))
                {
                    continue;
                }

                int sameRegimentNeighbors = 0;
                nearbyBuffer.Clear();
                mission.GetNearbyAllyAgents(cand.Position.AsVec2, supportRadius, cand.Team, nearbyBuffer);
                for (int j = 0; j < nearbyBuffer.Count; j++)
                {
                    Agent other = nearbyBuffer[j];
                    if (other != null && other != cand && other.IsActive() && other.Formation == formation)
                    {
                        sameRegimentNeighbors++;
                    }
                }

                if (sameRegimentNeighbors > bestNeighbors)
                {
                    bestNeighbors = sameRegimentNeighbors;
                    bestAgent = cand;
                }
            }

            return bestAgent;
        }

        private static void AnalyzeNearbyAllies(
            Mission mission,
            MBList<Agent> nearbyBuffer,
            Agent agent,
            float closeCohesionRadius,
            float supportRadius,
            out int closeAllies,
            out int supportAllies)
        {
            closeAllies = 0;
            supportAllies = 0;

            Vec2 pos = agent.Position.AsVec2;
            float closeSq = closeCohesionRadius * closeCohesionRadius;

            nearbyBuffer.Clear();
            mission.GetNearbyAllyAgents(pos, supportRadius, agent.Team, nearbyBuffer);

            for (int i = 0; i < nearbyBuffer.Count; i++)
            {
                Agent other = nearbyBuffer[i];
                if (other != null && other != agent && other.IsActive() && other.IsHuman && !other.HasMount)
                {
                    CommonAIComponent otherAi = other.CommonAIComponent;
                    if (otherAi == null || (!otherAi.IsRetreating && !otherAi.IsPanicked))
                    {
                        supportAllies++;
                        if (pos.DistanceSquared(other.Position.AsVec2) <= closeSq)
                        {
                            closeAllies++;
                        }
                    }
                }
            }
        }

        // =====================================================================
        // 4. FRONTLINE OVERWHELM (25M SUPPORT ZONE) & GLOBAL ROUT

    }
}
