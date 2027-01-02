using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal static class OverwhelmRoutingFeature
    {
        internal static void Update(
            Mission mission,
            MBList<Agent> nearbyBuffer,
            IDictionary<Formation, Agent> formationAnchors,
            float frontlineRadius,
            int frontlineMinEnemies,
            int frontlineOutnumberRatio,
            float waveringMoraleFloor,
            float overwhelmMoraleShock,
            int globalRoutMaxAllies,
            int globalRoutRatio)
        {
            if (mission == null)
            {
                return;
            }

            var agents = mission.Agents;
            if (agents != null)
            {
                float frontlineSq = frontlineRadius * frontlineRadius;
                float supportZoneRadius = Math.Max(frontlineRadius * 2.0f, 25.0f);

                for (int i = 0; i < agents.Count; i++)
                {
                    Agent agent = agents[i];
                    if (!InfantryFeatureHelpers.IsEligibleInfantry(agent))
                    {
                        continue;
                    }

                    int localAllies = 1;
                    int supportZoneAllies = 1;
                    int localEnemies = 0;
                    Vec2 pos = agent.Position.AsVec2;

                    nearbyBuffer.Clear();
                    mission.GetNearbyAgents(pos, supportZoneRadius, nearbyBuffer);

                    for (int j = 0; j < nearbyBuffer.Count; j++)
                    {
                        Agent other = nearbyBuffer[j];
                        if (other != null && other != agent && other.IsActive() && other.IsHuman)
                        {
                            CommonAIComponent otherAi = other.CommonAIComponent;
                            if (otherAi == null || (!otherAi.IsRetreating && !otherAi.IsPanicked))
                            {
                                float dSq = pos.DistanceSquared(other.Position.AsVec2);
                                if (other.Team == agent.Team)
                                {
                                    supportZoneAllies++;
                                    if (dSq <= frontlineSq)
                                    {
                                        localAllies++;
                                    }
                                }
                                else if (other.Team != null && agent.Team != null && other.Team.Side != agent.Team.Side)
                                {
                                    if (dSq <= frontlineSq)
                                    {
                                        localEnemies++;
                                    }
                                }
                            }
                        }
                    }

                    if (localEnemies >= frontlineMinEnemies &&
                        localEnemies >= localAllies * frontlineOutnumberRatio &&
                        localEnemies >= supportZoneAllies * frontlineOutnumberRatio)
                    {
                        CommonAIComponent ai = agent.CommonAIComponent;
                        if (ai != null)
                        {
                            Formation fallbackRegiment = FindHealthyAllyInfantryFormation(agent, agent.Formation, formationAnchors);
                            if (fallbackRegiment != null)
                            {
                                ai.Morale = Math.Max(waveringMoraleFloor, ai.Morale - overwhelmMoraleShock * 0.5f);
                                agent.Formation = fallbackRegiment;
                            }
                            else
                            {
                                ai.Morale = Math.Max(0f, ai.Morale - overwhelmMoraleShock);
                                if (ai.Morale <= 0f)
                                {
                                    if (ai.CanPanic())
                                    {
                                        ai.Panic();
                                    }
                                    else
                                    {
                                        ai.Retreat(false);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            int attackerCount = 0;
            int defenderCount = 0;
            var teams = mission.Teams;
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

                int activeCount = GlobalRoutFeature.CountActiveNonRetreating(team);
                if (team.Side == BattleSideEnum.Attacker)
                {
                    attackerCount += activeCount;
                }
                else if (team.Side == BattleSideEnum.Defender)
                {
                    defenderCount += activeCount;
                }
            }

            if (attackerCount > 0 && attackerCount <= globalRoutMaxAllies && defenderCount >= 20 && defenderCount >= attackerCount * globalRoutRatio)
            {
                GlobalRoutFeature.RoutSide(mission, BattleSideEnum.Attacker);
            }
            else if (defenderCount > 0 && defenderCount <= globalRoutMaxAllies && attackerCount >= 20 && attackerCount >= defenderCount * globalRoutRatio)
            {
                GlobalRoutFeature.RoutSide(mission, BattleSideEnum.Defender);
            }
        }

        private static Formation FindHealthyAllyInfantryFormation(
            Agent agent,
            Formation currentFormation,
            IDictionary<Formation, Agent> formationAnchors)
        {
            if (agent == null || agent.Team == null || !agent.Team.IsValid)
            {
                return null;
            }

            var formations = agent.Team.FormationsIncludingEmpty;
            if (formations == null)
            {
                return null;
            }

            Formation bestForm = null;
            int bestCount = 10;
            for (int i = 0; i < formations.Count; i++)
            {
                Formation formation = formations[i];
                if (formation != null &&
                    formation != currentFormation &&
                    formation.CountOfUnits > bestCount &&
                    formation.QuerySystem != null &&
                    formation.QuerySystem.IsInfantryFormation &&
                    formationAnchors.ContainsKey(formation))
                {
                    bestCount = formation.CountOfUnits;
                    bestForm = formation;
                }
            }

            return bestForm;
        }
    }
}
