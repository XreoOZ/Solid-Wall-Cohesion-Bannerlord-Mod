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
    internal static class CombatSpacingFeature
    {
        private const float MajorityReachCoverage = 0.80f;
        private const float EngagementGapInset = 1.50f;

        private static readonly ConcurrentDictionary<Formation, float> CachedCombatGaps =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> CachedFormationThrowRanges =
            new ConcurrentDictionary<Formation, float>();

        internal static float GetCachedFormationCombatGap(Formation form)
        {
            float cached;
            float measured = form != null && CachedCombatGaps.TryGetValue(form, out cached) ? cached : 0.90f;
            return Math.Max(0.10f, measured - EngagementGapInset);
        }

        internal static float GetCachedFormationThrowRange(Formation form)
        {
            float cached;
            return form != null && CachedFormationThrowRanges.TryGetValue(form, out cached) ? cached : 18.0f;
        }

        internal static void Reset()
        {
            CachedCombatGaps.Clear();
            CachedFormationThrowRanges.Clear();
        }

        internal static void Refresh(Mission mission, bool preferLongestWeaponReach)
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
                    if (form == null || form.CountOfUnits <= 0 || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    // Keep FallBack formations facing the enemy cleanly
                    if (FormationFeatureHelpers.GetMovementOrderEnum(form) == MovementOrder.MovementOrderEnum.FallBack)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                    }

                    float gap = ComputeFormationWeaponGapMainThread(form, preferLongestWeaponReach);
                    CachedCombatGaps[form] = gap;
                    CachedFormationThrowRanges[form] = BehaviorSolidWallInfantry.ComputeFormationDynamicThrowRange(form);
                }
            }
        }

        private static float ComputeFormationWeaponGapMainThread(Formation form, bool preferLongestWeaponReach)
        {
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return 0.90f;
            }

            // Prefer sampling active infantrymen in Rank 0-1 (front line only!) so back-rank shieldless/short-melee
            // troops sorted to the rear never pull the entire Shield Wall into kissing range.
            // Falls back to all sampled units if fewer than 3 front-rank soldiers are found.
            LineFormation line = form.Arrangement as LineFormation;
            bool filterFrontRanks = line != null && line.RankCount >= 2;
            List<float> frontDists = new List<float>(48);
            List<float> allDists = new List<float>(64);
            int step = Math.Max(1, units.Count / 64);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount)
                {
                    continue;
                }

                float effectiveDist = preferLongestWeaponReach
                    ? GetLongestMeleeAttackReachMeters(a)
                    : GetCurrentlyWieldedMeleeAttackReachMeters(a);

                if (effectiveDist < 0.50f) effectiveDist = 0.50f;
                allDists.Add(effectiveDist);

                if (filterFrontRanks && ((IFormationUnit)a).FormationRankIndex <= 1)
                {
                    frontDists.Add(effectiveDist);
                }
            }

            List<float> strikeDists = (filterFrontRanks && frontDists.Count >= 3) ? frontDists : allDists;
            if (strikeDists.Count == 0)
            {
                return 0.90f;
            }

            strikeDists.Sort();
            // Use reach met by at least 80% of the sample, so a few reach outliers do not set the line's spacing.
            int majorityReachIndex = (int)Math.Floor((1.0f - MajorityReachCoverage) * strikeDists.Count);
            if (majorityReachIndex < 0) majorityReachIndex = 0;
            if (majorityReachIndex >= strikeDists.Count) majorityReachIndex = strikeDists.Count - 1;
            return strikeDists[majorityReachIndex];
        }

        private static float GetCurrentlyWieldedMeleeAttackReachMeters(Agent agent)
        {
            MissionWeapon wielded = agent.WieldedWeapon;
            if (!wielded.IsEmpty && wielded.CurrentUsageItem != null &&
                wielded.CurrentUsageItem.IsMeleeWeapon &&
                !wielded.CurrentUsageItem.IsShield &&
                !wielded.CurrentUsageItem.IsRangedWeapon &&
                wielded.CurrentUsageItem.WeaponLength > 0)
            {
                return GetEffectiveMeleeAttackReachMeters(wielded.CurrentUsageItem);
            }

            return GetLongestMeleeAttackReachMeters(agent);
        }

        private static float GetLongestMeleeAttackReachMeters(Agent agent)
        {
            if (agent == null)
            {
                return 0.95f;
            }

            float bestLen = 0f;
            if (agent.Equipment != null)
            {
                for (int s = (int)EquipmentIndex.Weapon0; s <= (int)EquipmentIndex.Weapon3; s++)
                {
                    MissionWeapon w = agent.Equipment[(EquipmentIndex)s];
                    if (w.IsEmpty || w.Item == null || w.CurrentUsageItem == null)
                    {
                        continue;
                    }
                    if (InfantryFeatureHelpers.IsRangedThrowableOrBannerItem(w.Item))
                    {
                        continue;
                    }
                    WeaponComponentData wd = w.CurrentUsageItem;
                    if (wd.IsMeleeWeapon && !wd.IsShield && !wd.IsRangedWeapon && wd.WeaponLength > 0)
                    {
                        float effectiveReach = GetEffectiveMeleeAttackReachMeters(wd);
                        if (effectiveReach > bestLen)
                        {
                            bestLen = effectiveReach;
                        }
                    }
                }
            }

            if (bestLen > 0f)
            {
                return bestLen;
            }

            return 0.95f;
        }

        private static float GetEffectiveMeleeAttackReachMeters(WeaponComponentData weapon)
        {
            float realLen = weapon.GetRealWeaponLength();
            if (realLen <= 0.05f)
            {
                realLen = weapon.WeaponLength / 100.0f;
            }

            return weapon.SweetSpotReach > 0.25f && weapon.SweetSpotReach <= realLen
                ? weapon.SweetSpotReach
                : realLen * 0.75f;
        }

    }
}
