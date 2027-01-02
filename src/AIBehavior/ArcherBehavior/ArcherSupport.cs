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
    internal static class ArcherSupportFeature
    {
        private static ItemObject.ItemTypeEnum FindBowOrCrossbowAmmoType(Agent agent)
        {
            if (agent == null || agent.Equipment == null)
            {
                return ItemObject.ItemTypeEnum.Invalid;
            }
            for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = agent.Equipment[s];
                if (w.IsEmpty || w.Item == null)
                {
                    continue;
                }
                if (w.Item.ItemType == ItemObject.ItemTypeEnum.Bow)
                {
                    return ItemObject.ItemTypeEnum.Arrows;
                }
                if (w.Item.ItemType == ItemObject.ItemTypeEnum.Crossbow)
                {
                    return ItemObject.ItemTypeEnum.Bolts;
                }
            }
            return ItemObject.ItemTypeEnum.Invalid;
        }

        private static bool IsEnemyWithinRadius(Mission mission, MBList<Agent> nearbyBuffer, Agent agent, float radius)
        {
            nearbyBuffer.Clear();
            mission.GetNearbyEnemyAgents(agent.Position.AsVec2, radius, agent.Team, nearbyBuffer);
            for (int e = 0; e < nearbyBuffer.Count; e++)
            {
                Agent en = nearbyBuffer[e];
                if (en != null && en.IsActive() && en.IsHuman)
                {
                    return true;
                }
            }
            return false;
        }

        internal static void UpdateSafeArcherScavenging(Mission mission, MBList<Agent> nearbyBuffer, float now)
        {
            if (mission == null || mission.Teams == null)
            {
                return;
            }

            // Abort any scavenging archers if enemies close within 22m or they already refilled ammo.
            // Track by start timestamp (12s timeout) so archers remain tracked even while WALKING
            // toward a pickup before IsUsingGameObject becomes true!
            if (ScavengingAgents.Count > 0 && mission.Agents != null)
            {
                Dictionary<int, float> stillScavenging = new Dictionary<int, float>();
                var allAgents = mission.Agents;
                for (int i = 0; i < allAgents.Count; i++)
                {
                    Agent a = allAgents[i];
                    if (a == null)
                    {
                        continue;
                    }
                    float startTime;
                    if (!ScavengingAgents.TryGetValue(a.Index, out startTime))
                    {
                        continue;
                    }
                    if (!a.IsActive() || !a.IsHuman || !a.IsAIControlled)
                    {
                        continue;
                    }
                    if (SkirmishAndHoldFireFeature.FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None || IsEnemyWithinRadius(mission, nearbyBuffer, a, 22.0f))
                    {
                        a.StopUsingGameObject(false, Agent.StopUsingGameObjectFlags.None);
                        continue;
                    }
                    if ((now - startTime) < 12.0f)
                    {
                        stillScavenging[a.Index] = startTime;
                    }
                }
                ScavengingAgents.Clear();
                foreach (KeyValuePair<int, float> kv in stillScavenging)
                {
                    ScavengingAgents[kv.Key] = kv.Value;
                }
            }

            List<Agent> candidates = null;
            var teams = mission.Teams;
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
                    if (form == null || form.CountOfUnits <= 0 || !form.IsAIControlled || form.QuerySystem == null || !form.QuerySystem.IsRangedFormation)
                    {
                        continue;
                    }

                    var units = form.UnitsWithoutLooseDetachedOnes;
                    if (units == null)
                    {
                        continue;
                    }

                    for (int u = 0; u < units.Count; u++)
                    {
                        Agent a = units[u] as Agent;
                        if (a == null || !a.IsActive() || !a.IsHuman || !a.IsAIControlled || a.IsMainAgent || a.Equipment == null || a.HumanAIComponent == null)
                        {
                            continue;
                        }
                        if (ScavengingAgents.ContainsKey(a.Index) || a.IsUsingGameObject)
                        {
                            continue;
                        }
                        CommonAIComponent ai = a.CommonAIComponent;
                        if (ai != null && (ai.IsRetreating || ai.IsPanicked))
                        {
                            continue;
                        }
                        if (FindBowOrCrossbowAmmoType(a) == ItemObject.ItemTypeEnum.Invalid || SkirmishAndHoldFireFeature.FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None)
                        {
                            continue;
                        }
                        if (IsEnemyWithinRadius(mission, nearbyBuffer, a, 22.0f))
                        {
                            continue;
                        }
                        if (candidates == null) candidates = new List<Agent>(16);
                        candidates.Add(a);
                        if (candidates.Count >= 12)
                        {
                            break;
                        }
                    }
                    if (candidates != null && candidates.Count >= 12)
                    {
                        break;
                    }
                }
                if (candidates != null && candidates.Count >= 12)
                {
                    break;
                }
            }

            if (candidates == null || candidates.Count == 0 || mission.ActiveMissionObjects == null)
            {
                return;
            }

            List<SpawnedItemEntity> ammoPickups = new List<SpawnedItemEntity>(32);
            var objs = mission.ActiveMissionObjects;
            for (int i = 0; i < objs.Count; i++)
            {
                SpawnedItemEntity sie = objs[i] as SpawnedItemEntity;
                if (sie == null || sie.IsDisabled || sie.IsDeactivated || sie.IsRemoved || sie.HasUser || sie.HasAIUser)
                {
                    continue;
                }
                MissionWeapon wc = sie.WeaponCopy;
                if (wc.IsEmpty || wc.Item == null || wc.Amount <= 0)
                {
                    continue;
                }
                ItemObject.ItemTypeEnum it = wc.Item.ItemType;
                if (it == ItemObject.ItemTypeEnum.Arrows || it == ItemObject.ItemTypeEnum.Bolts)
                {
                    ammoPickups.Add(sie);
                }
            }

            if (ammoPickups.Count == 0)
            {
                return;
            }

            HashSet<SpawnedItemEntity> claimed = new HashSet<SpawnedItemEntity>();
            for (int i = 0; i < candidates.Count; i++)
            {
                Agent archer = candidates[i];
                ItemObject.ItemTypeEnum needed = FindBowOrCrossbowAmmoType(archer);
                Vec2 pos = archer.Position.AsVec2;
                SpawnedItemEntity best = null;
                float bestDistSq = 28.0f * 28.0f;

                for (int p = 0; p < ammoPickups.Count; p++)
                {
                    SpawnedItemEntity sie = ammoPickups[p];
                    if (claimed.Contains(sie) || sie.WeaponCopy.Item.ItemType != needed || sie.GameEntityWithWorldPosition == null)
                    {
                        continue;
                    }
                    float dSq = pos.DistanceSquared(sie.GameEntityWithWorldPosition.AsVec2);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = sie;
                    }
                }

                if (best != null)
                {
                    claimed.Add(best);
                    ScavengingAgents[archer.Index] = now;
                    archer.HumanAIComponent.MoveToUsableGameObject(best, null, Agent.AIScriptedFrameFlags.None);
                }
            }
        }

        internal static void UpdateFreeFireSynchronizedSalvos(Mission mission, MBList<Agent> nearbyBuffer, float now)
        {
            if (mission == null || mission.Teams == null)
            {
                return;
            }

            var teams = mission.Teams;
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
                    if (form == null)
                    {
                        continue;
                    }

                    bool eligible = form.CountOfUnits >= 5 &&
                                    form.QuerySystem != null &&
                                    (form.QuerySystem.IsRangedFormation || form.QuerySystem.IsRangedCavalryFormation) &&
                                    SkirmishAndHoldFireFeature.FormationHasBowsOrCrossbows(form) &&
                                    form.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                                    !HoldFireAimFormations.ContainsKey(form) &&
                                    !UseMeleeFormations.ContainsKey(form) &&
                                    !VolleyFireReleaseUntil.ContainsKey(form) &&
                                    !IsArcherInScreenPassThrough(form);

                    if (!eligible)
                    {
                        if (FreeFireSalvoReleaseTime.ContainsKey(form) && !HoldFireAimFormations.ContainsKey(form))
                        {
                            ReleaseFormationHoldFireSuppression(form);
                        }
                        FreeFireSalvoReleaseTime.Remove(form);
                        FreeFireSalvoNextSyncTime.Remove(form);
                        continue;
                    }

                    float closestEnemyDist = float.MaxValue;
                    Vec2 myCenter = form.CachedAveragePosition;
                    for (int ot = 0; ot < teams.Count; ot++)
                    {
                        Team other = teams[ot];
                        if (other == null || !other.IsValid || !team.IsEnemyOf(other) || other.FormationsIncludingEmpty == null)
                        {
                            continue;
                        }
                        var enemyForms = other.FormationsIncludingEmpty;
                        for (int efIdx = 0; efIdx < enemyForms.Count; efIdx++)
                        {
                            Formation ef = enemyForms[efIdx];
                            if (ef == null || ef.CountOfUnits <= 0)
                            {
                                continue;
                            }
                            float edge = Math.Max(0f, myCenter.Distance(ef.CachedAveragePosition) - form.Depth * 0.5f - ef.Depth * 0.5f);
                            if (edge < closestEnemyDist)
                            {
                                closestEnemyDist = edge;
                            }
                        }
                    }

                    if (closestEnemyDist <= 25.0f || closestEnemyDist > 145.0f)
                    {
                        if (FreeFireSalvoReleaseTime.ContainsKey(form))
                        {
                            ReleaseFormationHoldFireSuppression(form);
                        }
                        FreeFireSalvoReleaseTime.Remove(form);
                        FreeFireSalvoNextSyncTime.Remove(form);
                        continue;
                    }

                    float releaseAt;
                    if (FreeFireSalvoReleaseTime.TryGetValue(form, out releaseAt))
                    {
                        if (now >= releaseAt)
                        {
                            ReleaseFormationHoldFireSuppression(form);
                            FreeFireSalvoReleaseTime.Remove(form);
                            FreeFireSalvoNextSyncTime[form] = now + 3.2f;
                        }
                        continue;
                    }

                    float nextSyncAt;
                    if (!FreeFireSalvoNextSyncTime.TryGetValue(form, out nextSyncAt))
                    {
                        FreeFireSalvoNextSyncTime[form] = now + 3.2f;
                        continue;
                    }

                    if (now >= nextSyncAt)
                    {
                        var units = form.UnitsWithoutLooseDetachedOnes;
                        if (units != null)
                        {
                            for (int u = 0; u < units.Count; u++)
                            {
                                Agent agent = units[u] as Agent;
                                if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent || agent.Equipment == null)
                                {
                                    continue;
                                }
                                if (SkirmishAndHoldFireFeature.FindBowOrCrossbowSlotWithAmmo(agent) == EquipmentIndex.None)
                                {
                                    continue;
                                }
                                if (IsEnemyWithinRadius(mission, nearbyBuffer, agent, 6.5f))
                                {
                                    continue;
                                }
                                agent.SetAutomaticTargetSelection(false);
                                agent.InvalidateTargetAgent();
                                HoldFireSuppressedAgents.Add(agent.Index);
                            }
                        }
                        FreeFireSalvoNextSyncTime.Remove(form);
                        FreeFireSalvoReleaseTime[form] = now + 0.85f;
                    }
                }
            }
        }


    }
}
