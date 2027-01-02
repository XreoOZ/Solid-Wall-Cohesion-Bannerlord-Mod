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
    internal static class TeamTacticalScenariosFeature
    {
        internal static void Update(Mission mission, float now)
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

                try
                {
                    PreventEqualDefenderRetreatTacticPatch.EnsureEqualTeamNotStuckInRetreatTactic(team);
                }
                catch
                {
                }

                float allyRangedPower = 0f;
                float allyTotalPower = 0f;
                int allyArchersWithAmmo = 0;
                int allyArchersTotal = 0;

                float enemyRangedPower = 0f;
                float enemyTotalPower = 0f;
                float minInfEdgeGap = float.MaxValue;
                bool enemyChargingWithin55m = false;

                var allyForms = team.FormationsIncludingEmpty;
                for (int f = 0; f < allyForms.Count; f++)
                {
                    Formation af = allyForms[f];
                    if (af == null || af.CountOfUnits <= 0 || af.QuerySystem == null)
                    {
                        continue;
                    }
                    allyTotalPower += af.QuerySystem.FormationPower;
                    if (af.QuerySystem.IsRangedFormation)
                    {
                        allyRangedPower += af.QuerySystem.FormationPower;
                        var units = af.UnitsWithoutLooseDetachedOnes;
                        if (units != null && units.Count > 0)
                        {
                            int sampled = 0;
                            int withAmmo = 0;
                            int step = Math.Max(1, units.Count / 32);
                            for (int u = 0; u < units.Count; u += step)
                            {
                                Agent a = units[u] as Agent;
                                if (a == null || !a.IsActive() || !a.IsHuman)
                                {
                                    continue;
                                }
                                sampled++;
                                if (SkirmishAndHoldFireFeature.FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None)
                                {
                                    withAmmo++;
                                }
                            }
                            allyArchersTotal += af.CountOfUnits;
                            if (sampled > 0)
                            {
                                allyArchersWithAmmo += (withAmmo * af.CountOfUnits) / sampled;
                            }
                        }
                    }
                }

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
                        if (ef == null || ef.CountOfUnits <= 0 || ef.QuerySystem == null)
                        {
                            continue;
                        }
                        enemyTotalPower += ef.QuerySystem.FormationPower;
                        if (ef.QuerySystem.IsRangedFormation)
                        {
                            enemyRangedPower += ef.QuerySystem.FormationPower;
                        }

                        bool efCharging = ef.CountOfUnits >= 8 && IsFormationCharging(ef);
                        for (int afIdx = 0; afIdx < allyForms.Count; afIdx++)
                        {
                            Formation af = allyForms[afIdx];
                            if (af == null || af.CountOfUnits <= 0 || af.QuerySystem == null)
                            {
                                continue;
                            }
                            float centerD = af.CachedAveragePosition.Distance(ef.CachedAveragePosition);
                            if (efCharging && centerD <= 55.0f)
                            {
                                enemyChargingWithin55m = true;
                            }
                            if (af.QuerySystem.IsInfantryFormation && (ef.QuerySystem.IsInfantryFormation || ef.QuerySystem.IsCavalryFormation))
                            {
                                float edgeGap = Math.Max(0f, centerD - af.Depth * 0.5f - ef.Depth * 0.5f);
                                if (edgeGap < minInfEdgeGap)
                                {
                                    minInfEdgeGap = edgeGap;
                                }
                            }
                        }
                    }
                }

                float maxVolleyDist = (team.Side == BattleSideEnum.Attacker) ? 105.0f : 125.0f;
                float stallCooldownUntil = 0f;
                VolleyStallCooldownUntil.TryGetValue(team, out stallCooldownUntil);
                bool volleyOnStallCooldown = now < stallCooldownUntil;

                TeamTacticalScenario scenario;
                if (enemyChargingWithin55m || minInfEdgeGap <= 28.0f)
                {
                    scenario = TeamTacticalScenario.CounterChargeBrace;
                }
                else if (!volleyOnStallCooldown &&
                         allyArchersWithAmmo >= 8 &&
                         allyArchersWithAmmo * 100 >= Math.Max(1, allyArchersTotal) * 25 &&
                         minInfEdgeGap > 40.0f &&
                         minInfEdgeGap <= maxVolleyDist &&
                         (allyRangedPower >= enemyRangedPower * 0.85f || minInfEdgeGap > 65.0f))
                {
                    scenario = TeamTacticalScenario.ArcherVolleyDuel;
                }
                else if ((enemyRangedPower > allyRangedPower * 1.35f && enemyRangedPower > 15.0f) || allyArchersWithAmmo < 8)
                {
                    scenario = TeamTacticalScenario.InfantryPushUnderArchers;
                }
                else if (allyTotalPower < enemyTotalPower * 0.78f)
                {
                    scenario = TeamTacticalScenario.DefensiveAttrition;
                }
                else
                {
                    scenario = TeamTacticalScenario.FlankAndPin;
                }

                TeamScenarios[team] = scenario;

                // Find largest AI infantry & AI archer formations for front-line Volley screen & pass-through
                Formation mainInf = null;
                int mainInfCount = 0;
                Formation mainArchers = null;
                int mainArcherCount = 0;
                for (int f = 0; f < allyForms.Count; f++)
                {
                    Formation af = allyForms[f];
                    if (af == null || !af.IsAIControlled || af.CountOfUnits < 5 || af.QuerySystem == null)
                    {
                        continue;
                    }
                    if (af.QuerySystem.IsInfantryFormation && af.CountOfUnits > mainInfCount)
                    {
                        mainInfCount = af.CountOfUnits;
                        mainInf = af;
                    }
                    else if (af.QuerySystem.IsRangedFormation && af.CountOfUnits > mainArcherCount)
                    {
                        mainArcherCount = af.CountOfUnits;
                        mainArchers = af;
                    }
                }

                ArcherScreenPhase screenPhase = ArcherScreenPhase.None;
                if (mainInf != null && mainArchers != null && mission.Scene != null)
                {
                    Formation primaryEnemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(mainInf);
                    if (primaryEnemy != null && primaryEnemy.CountOfUnits > 0)
                    {
                        Vec2 infCenter = mainInf.CachedAveragePosition;
                        Vec2 toEnemy = primaryEnemy.CachedAveragePosition - infCenter;
                        float infToEnemyLen = toEnemy.Length;
                        if (infToEnemyLen > 0.05f)
                        {
                            Vec2 dirInfToEnemy = toEnemy / infToEnemyLen;
                            float archerAheadOfInf = Vec2.DotProduct(mainArchers.CachedAveragePosition - infCenter, dirInfToEnemy);

                            float archerClosestInfDist = float.MaxValue;
                            float archerClosestCavDist = float.MaxValue;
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
                                    if (ef == null || ef.CountOfUnits <= 0 || ef.QuerySystem == null)
                                    {
                                        continue;
                                    }
                                    float edgeD = Math.Max(0f, mainArchers.CachedAveragePosition.Distance(ef.CachedAveragePosition) - mainArchers.Depth * 0.5f - ef.Depth * 0.5f);
                                    if (ef.QuerySystem.IsCavalryFormation || ef.QuerySystem.IsRangedCavalryFormation)
                                    {
                                        if (edgeD < archerClosestCavDist) archerClosestCavDist = edgeD;
                                    }
                                    else if (ef.QuerySystem.IsInfantryFormation)
                                    {
                                        if (edgeD < archerClosestInfDist) archerClosestInfDist = edgeD;
                                    }
                                }
                            }

                            bool archerHasAmmo = SkirmishAndHoldFireFeature.FormationHasRangedAmmo(mainArchers);
                            bool archerThreatened = enemyChargingWithin55m || archerClosestInfDist <= 55.0f || archerClosestCavDist <= 85.0f;
                            bool earlyDeployEligible = !volleyOnStallCooldown &&
                                                       archerHasAmmo &&
                                                       !archerThreatened &&
                                                       allyArchersWithAmmo >= 8 &&
                                                       allyArchersWithAmmo * 100 >= Math.Max(1, allyArchersTotal) * 25 &&
                                                       allyRangedPower >= enemyRangedPower * 0.85f &&
                                                       minInfEdgeGap > maxVolleyDist &&
                                                       minInfEdgeGap <= 200.0f &&
                                                       scenario != TeamTacticalScenario.CounterChargeBrace;

                            if ((scenario == TeamTacticalScenario.ArcherVolleyDuel &&
                                 archerHasAmmo &&
                                 !archerThreatened &&
                                 minInfEdgeGap > 55.0f &&
                                 minInfEdgeGap <= maxVolleyDist) ||
                                earlyDeployEligible)
                            {
                                float maxAhead = Math.Max(0f, minInfEdgeGap - 45.0f);
                                float desiredAhead = Math.Min(16.0f, maxAhead);
                                Vec2 forwardPos = infCenter + dirInfToEnemy * desiredAhead;

                                if (archerAheadOfInf < 10.0f)
                                {
                                    screenPhase = ArcherScreenPhase.PassThroughForward;
                                    WorldPosition fwdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, forwardPos, mainArchers);
                                    if (fwdWp.IsValid && fwdWp.GetNavMesh() != UIntPtr.Zero)
                                    {
                                        if (mainArchers.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.Loose)
                                        {
                                            mainArchers.SetArrangementOrder(ArrangementOrder.ArrangementOrderLoose);
                                        }
                                        mainArchers.SetMovementOrder(MovementOrder.MovementOrderMove(fwdWp));
                                        mainArchers.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                                    }
                                }
                                else if (minInfEdgeGap > maxVolleyDist)
                                {
                                    // Early-deploy approach phase: keep archers pacing ahead of advancing infantry;
                                    // do NOT run the 12s hill-stall timer yet because we're still outside volley range.
                                    screenPhase = ArcherScreenPhase.VolleyInFront;
                                    VolleyStallSince.Remove(team);
                                    VolleyLastArcherAmmo.Remove(team);
                                    WorldPosition fwdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, forwardPos, mainArchers);
                                    if (fwdWp.IsValid && fwdWp.GetNavMesh() != UIntPtr.Zero)
                                    {
                                        if (mainArchers.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.Loose)
                                        {
                                            mainArchers.SetArrangementOrder(ArrangementOrder.ArrangementOrderLoose);
                                        }
                                        mainArchers.SetMovementOrder(MovementOrder.MovementOrderMove(fwdWp));
                                        mainArchers.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                                    }
                                }
                                else
                                {
                                    screenPhase = ArcherScreenPhase.VolleyInFront;
                                    int lastAmmo = allyArchersWithAmmo;
                                    bool hasLast = VolleyLastArcherAmmo.TryGetValue(team, out lastAmmo);
                                    bool isFiring = mainArchers.QuerySystem.MakingRangedAttackRatio > 0.005f ||
                                                    (hasLast && allyArchersWithAmmo < lastAmmo);
                                    if (isFiring || !VolleyStallSince.ContainsKey(team))
                                    {
                                        VolleyStallSince[team] = now;
                                        VolleyLastArcherAmmo[team] = allyArchersWithAmmo;
                                    }
                                    else if ((now - VolleyStallSince[team]) >= 12.0f)
                                    {
                                        // 12s hill-stall escape: blocked LOS or no shots -> pull archers back & advance!
                                        VolleyStallCooldownUntil[team] = now + 20.0f;
                                        VolleyStallSince.Remove(team);
                                        VolleyLastArcherAmmo.Remove(team);
                                        scenario = TeamTacticalScenario.FlankAndPin;
                                        TeamScenarios[team] = scenario;

                                        screenPhase = ArcherScreenPhase.PassThroughRetreat;
                                        if (IsFormationHoldFireAim(mainArchers) || ArcherVolleyHoldUntil.ContainsKey(mainArchers))
                                        {
                                            SetFormationFireAtWill(mainArchers);
                                        }
                                        ArcherVolleyHoldUntil.Remove(mainArchers);

                                        Vec2 stallRetPos = infCenter - dirInfToEnemy * 16.0f;
                                        WorldPosition stallRetWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, stallRetPos, mainArchers);
                                        if (stallRetWp.IsValid && stallRetWp.GetNavMesh() != UIntPtr.Zero)
                                        {
                                            mainArchers.SetMovementOrder(MovementOrder.MovementOrderMove(stallRetWp));
                                            mainArchers.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                                        }
                                    }
                                }
                            }
                            else if (archerAheadOfInf > -6.0f && (archerThreatened || !archerHasAmmo || (scenario != TeamTacticalScenario.ArcherVolleyDuel && !earlyDeployEligible)))
                            {
                                screenPhase = ArcherScreenPhase.PassThroughRetreat;
                                if (IsFormationHoldFireAim(mainArchers) || ArcherVolleyHoldUntil.ContainsKey(mainArchers))
                                {
                                    SetFormationFireAtWill(mainArchers);
                                }
                                ArcherVolleyHoldUntil.Remove(mainArchers);

                                Vec2 retreatPos = infCenter - dirInfToEnemy * 16.0f;
                                WorldPosition retWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, retreatPos, mainArchers);
                                if (retWp.IsValid && retWp.GetNavMesh() != UIntPtr.Zero)
                                {
                                    mainArchers.SetMovementOrder(MovementOrder.MovementOrderMove(retWp));
                                    mainArchers.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                                }
                            }
                        }
                    }
                }
                if (screenPhase != ArcherScreenPhase.VolleyInFront)
                {
                    VolleyStallSince.Remove(team);
                    VolleyLastArcherAmmo.Remove(team);
                }
                TeamArcherPhases[team] = screenPhase;

                bool allowVolleyHold = screenPhase != ArcherScreenPhase.PassThroughForward &&
                                       screenPhase != ArcherScreenPhase.PassThroughRetreat;

                // Apply synchronized volley cycles strictly to AI-controlled archer formations (Enemy AI + Delegate Command F6)
                for (int f = 0; f < allyForms.Count; f++)
                {
                    Formation form = allyForms[f];
                    if (form == null || form.CountOfUnits <= 0 || !form.IsAIControlled || form.QuerySystem == null || !form.QuerySystem.IsRangedFormation)
                    {
                        continue;
                    }

                    float closestEnemyDist = float.MaxValue;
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
                            float edge = Math.Max(0f, form.CachedAveragePosition.Distance(ef.CachedAveragePosition) - form.Depth * 0.5f - ef.Depth * 0.5f);
                            if (edge < closestEnemyDist)
                            {
                                closestEnemyDist = edge;
                            }
                        }
                    }

                    bool hasAmmo = SkirmishAndHoldFireFeature.FormationHasRangedAmmo(form);
                    bool volleyWindow = hasAmmo && allowVolleyHold &&
                        ((scenario == TeamTacticalScenario.ArcherVolleyDuel && closestEnemyDist >= 35.0f && closestEnemyDist <= 140.0f) ||
                         (scenario == TeamTacticalScenario.DefensiveAttrition && closestEnemyDist >= 45.0f && closestEnemyDist <= 140.0f));

                    if (volleyWindow)
                    {
                        if (IsFormationInVolleyRelease(form))
                        {
                            ArcherVolleyHoldUntil.Remove(form);
                        }
                        else if (!IsFormationHoldFireAim(form))
                        {
                            SetFormationHoldFireAim(form);
                            ArcherVolleyHoldUntil[form] = now + 1.8f;
                        }
                        else
                        {
                            float holdUntil;
                            if (!ArcherVolleyHoldUntil.TryGetValue(form, out holdUntil))
                            {
                                ArcherVolleyHoldUntil[form] = now + 1.8f;
                            }
                            else if (now >= holdUntil)
                            {
                                ArcherVolleyHoldUntil.Remove(form);
                                TriggerSynchronizedVolleyFire(form);
                            }
                        }
                    }
                    else if (!allowVolleyHold ||
                             scenario == TeamTacticalScenario.CounterChargeBrace ||
                             scenario == TeamTacticalScenario.InfantryPushUnderArchers ||
                             scenario == TeamTacticalScenario.FlankAndPin ||
                             !hasAmmo ||
                             closestEnemyDist <= 35.0f ||
                             closestEnemyDist > 145.0f)
                    {
                        if (IsFormationHoldFireAim(form) || ArcherVolleyHoldUntil.ContainsKey(form))
                        {
                            SetFormationFireAtWill(form);
                        }
                        ArcherVolleyHoldUntil.Remove(form);
                    }
                }
            }
        }


    }
}
