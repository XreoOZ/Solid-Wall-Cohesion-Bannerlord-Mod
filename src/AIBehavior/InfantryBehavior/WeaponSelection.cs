using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal sealed class WeaponSelectionFeature
    {
        private readonly Dictionary<int, float> _lastSwitchTime = new Dictionary<int, float>();
        private readonly MBList<Agent> _nearbyEnemies = new MBList<Agent>();

        public void Update(Mission mission, bool aggressiveShieldWallCombat)
        {
            var agents = mission.Agents;
            if (agents == null)
            {
                return;
            }

            float now = mission.CurrentTime;
            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!InfantryFeatureHelpers.IsEligibleInfantry(agent) || agent.Equipment == null)
                {
                    continue;
                }

                // Never interrupt an active attack, thrust, block, throw, or equip animation!
                Agent.ActionCodeType upperAction = agent.GetCurrentActionType(1);
                if (upperAction != Agent.ActionCodeType.Idle &&
                    upperAction != Agent.ActionCodeType.Guard &&
                    upperAction != Agent.ActionCodeType.Other)
                {
                    continue;
                }

                // Never interrupt a soldier holding a ranged/thrown weapon or banner
                MissionWeapon wielded = agent.WieldedWeapon;
                if (wielded.IsEmpty || wielded.Item == null || wielded.CurrentUsageItem == null)
                {
                    continue;
                }
                if (InfantryFeatureHelpers.IsRangedThrowableOrBannerItem(wielded.Item) || wielded.CurrentUsageItem.IsRangedWeapon || wielded.CurrentUsageItem.IsShield)
                {
                    continue;
                }

                // Collect all pure melee weapons carried by this soldier (handles 2 spears, spear+sword, pike+spear+sword, etc.)
                int meleeCount = 0;
                EquipmentIndex currentSlot = agent.GetPrimaryWieldedItemIndex();
                float curRealLen = wielded.CurrentUsageItem.GetRealWeaponLength();
                float currentLenM = curRealLen > 0.05f ? curRealLen : (wielded.CurrentUsageItem.WeaponLength / 100.0f);
                bool currentIsPolearm = wielded.CurrentUsageItem.IsPolearm || currentLenM >= 1.50f;
                bool carriesPolearm = currentIsPolearm;

                for (int s = (int)EquipmentIndex.Weapon0; s <= (int)EquipmentIndex.Weapon3; s++)
                {
                    MissionWeapon w = agent.Equipment[(EquipmentIndex)s];
                    if (!w.IsEmpty && w.Item != null && w.CurrentUsageItem != null &&
                        !InfantryFeatureHelpers.IsRangedThrowableOrBannerItem(w.Item) &&
                        w.CurrentUsageItem.IsMeleeWeapon && !w.CurrentUsageItem.IsShield && !w.CurrentUsageItem.IsRangedWeapon &&
                        w.CurrentUsageItem.WeaponLength > 0)
                    {
                        meleeCount++;
                        float wRealLen = w.CurrentUsageItem.GetRealWeaponLength();
                        float wLenM = wRealLen > 0.05f ? wRealLen : (w.CurrentUsageItem.WeaponLength / 100.0f);
                        if (w.CurrentUsageItem.IsPolearm || wLenM >= 1.50f)
                        {
                            carriesPolearm = true;
                        }
                    }
                }

                if (meleeCount < 2)
                {
                    continue;
                }

                Vec2 pos = agent.Position.AsVec2;
                _nearbyEnemies.Clear();
                mission.GetNearbyEnemyAgents(pos, 12.0f, agent.Team, _nearbyEnemies);

                float closestDistSq = float.MaxValue;
                for (int j = 0; j < _nearbyEnemies.Count; j++)
                {
                    Agent enemy = _nearbyEnemies[j];
                    if (enemy != null && enemy.IsActive() && enemy.IsHuman)
                    {
                        float dSq = pos.DistanceSquared(enemy.Position.AsVec2);
                        if (dSq < closestDistSq)
                        {
                            closestDistSq = dSq;
                        }
                    }
                }

                if (closestDistSq >= float.MaxValue)
                {
                    continue;
                }

                float dist = (float)Math.Sqrt(closestDistSq);

                // Compute current weapon comfort band
                float curMinComfort = currentIsPolearm ? (currentLenM * 0.55f) : 0.0f;
                float curMaxReach = currentLenM + 0.35f;
                bool jammedPolearm = currentIsPolearm && dist < curMinComfort;
                bool wantApproachingSpear = dist > 5.5f && !currentIsPolearm && carriesPolearm;
                bool wantSpearInBand = !currentIsPolearm && carriesPolearm && dist >= 1.15f;

                // Fast cooldown (1.2s) when jammed too close with a spear so troops draw short sidearm immediately;
                // normal cooldown (4.0s) otherwise to prevent swap oscillation.
                float requiredCooldown = jammedPolearm ? 1.2f : 4.0f;
                float lastSwitch;
                if (_lastSwitchTime.TryGetValue(agent.Index, out lastSwitch) && (now - lastSwitch) < requiredCooldown)
                {
                    continue;
                }

                // Skip swap if current weapon already fits cleanly AND we don't prefer switching to a carried spear
                if (!jammedPolearm && !wantApproachingSpear && !wantSpearInBand &&
                    dist >= (curMinComfort - 0.18f) && dist <= (curMaxReach + 0.18f))
                {
                    continue;
                }

                // Prefer spear/polearm when approaching or at effective spear range;
                // fallback immediately to the SHORTEST usable non-polearm weapon when too close to deal spear damage!
                EquipmentIndex bestSlot = EquipmentIndex.None;
                float bestScore = -999f;

                for (int s = (int)EquipmentIndex.Weapon0; s <= (int)EquipmentIndex.Weapon3; s++)
                {
                    EquipmentIndex slot = (EquipmentIndex)s;
                    MissionWeapon w = agent.Equipment[slot];
                    if (w.IsEmpty || w.Item == null || w.CurrentUsageItem == null || InfantryFeatureHelpers.IsRangedThrowableOrBannerItem(w.Item))
                    {
                        continue;
                    }
                    WeaponComponentData wd = w.CurrentUsageItem;
                    if (!wd.IsMeleeWeapon || wd.IsShield || wd.IsRangedWeapon || wd.WeaponLength <= 0)
                    {
                        continue;
                    }

                    float realLen = wd.GetRealWeaponLength();
                    float lenM = realLen > 0.05f ? realLen : (wd.WeaponLength / 100.0f);
                    bool isPolearm = wd.IsPolearm || lenM >= 1.50f;
                    float minComfort = isPolearm ? (lenM * 0.55f) : 0.0f;
                    float maxReach = lenM + 0.35f;

                    float score;
                    if (dist > 5.5f)
                    {
                        // Approaching: strictly prefer drawing spear/polearm before contact!
                        score = isPolearm ? (120.0f + lenM) : (100.0f - lenM);
                    }
                    else if ((jammedPolearm || dist < 1.15f) && !isPolearm && dist <= maxReach)
                    {
                        // Too close for spear to deal damage -> fallback to SHORTEST usable melee sidearm!
                        score = 110.0f - lenM;
                    }
                    else if (dist >= minComfort && dist <= maxReach)
                    {
                        // Effective damage range: strictly prefer polearm/spear over sidearm!
                        score = isPolearm ? (120.0f + lenM) : (100.0f + lenM);
                    }
                    else if (dist < minComfort)
                    {
                        // Crowded (too long for close distance) -> penalize heavily
                        score = 50.0f - (minComfort - dist) * 40.0f;
                    }
                    else
                    {
                        // Too short for enemy distance -> prefer whichever reaches closest
                        score = 50.0f - (dist - maxReach) * 30.0f;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSlot = slot;
                    }
                }

                if (bestSlot != EquipmentIndex.None && bestSlot != currentSlot)
                {
                    agent.TryToWieldWeaponInSlot(bestSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                    _lastSwitchTime[agent.Index] = now;
                }

                // Keep Rank 1/2/3 melee aggression curve synced with current weapon reach
                if (aggressiveShieldWallCombat && agent.HumanAIComponent != null)
                {
                    ShieldWallRankSpearAggressionPatch.ApplyShieldWallMeleeCurve(agent, agent.HumanAIComponent);
                }
            }
        }

        public void OnAgentRemoved(int agentIndex)
        {
            _lastSwitchTime.Remove(agentIndex);
        }

        public void Reset()
        {
            _lastSwitchTime.Clear();
        }

    }
}
