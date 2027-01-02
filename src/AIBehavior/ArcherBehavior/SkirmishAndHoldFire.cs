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
    internal static class SkirmishAndHoldFireFeature
    {
        // =====================================================================
        internal static void InitializeDefaultSkirmishFormations(Mission mission, bool enableMod, ModSettings settings)
        {
            if (mission == null || !mission.IsFieldBattle || mission.Teams == null || !enableMod)
            {
                return;
            }

            bool initArchers = settings == null || settings.EnableAIArcherAutoSkirmish;
            bool initInfantry = settings == null || settings.EnableInfantryAutoSkirmish;
            if (!initArchers && !initInfantry)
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
                for (int i = 0; i < forms.Count; i++)
                {
                    Formation f = forms[i];
                    if (f != null &&
                        f.QuerySystem != null &&
                        f.QuerySystem.IsInfantryFormation &&
                        (InfantryRoleFormationFeature.HasRoleFormations(team) ||
                         InfantryRoleFormationFeature.IsProtectedDelegatedTeam(team)))
                    {
                        if (IsFormationSkirmishing(f))
                        {
                            SetFormationSkirmishing(f, false);
                        }
                        continue;
                    }

                    if (f == null ||
                        f.CountOfUnits < 5 ||
                        f.QuerySystem == null ||
                        InfantryRoleFormationFeature.IsRoleFormation(f) ||
                        AutoSkirmishInitialized.ContainsKey(f))
                    {
                        continue;
                    }

                    if (initArchers && f.QuerySystem.IsRangedFormation)
                    {
                        if (FormationHasRangedAmmo(f))
                        {
                            SetFormationSkirmishing(f, true);
                        }
                        else if (mission.IsDeploymentFinished)
                        {
                            AutoSkirmishInitialized[f] = 1;
                        }
                    }
                    else if (initInfantry && f.QuerySystem.IsInfantryFormation && f.IsAIControlled)
                    {
                        if (BehaviorSolidWallInfantry.HasThrownAmmoForSkirmishStart(f))
                        {
                            SetFormationSkirmishing(f, true);
                        }
                        else if (mission.IsDeploymentFinished)
                        {
                            AutoSkirmishInitialized[f] = 1;
                        }
                    }
                }
            }
        }

        internal static void UpdateSkirmishingFormations(
            Mission mission,
            bool isField,
            ModSettings settings,
            Dictionary<Formation, float> skirmishVolleyPauseUntil,
            Dictionary<Formation, WorldPosition> skirmishLastPos)
        {
            if (mission == null || mission.Scene == null || mission.Teams == null)
            {
                return;
            }

            if (isField)
            {
                InitializeDefaultSkirmishFormations(mission, settings == null || settings.EnableMod, settings);
            }

            float now = mission.CurrentTime;
            float archerInfDist = Math.Max(35.0f, settings != null ? settings.GetArcherInfantrySkirmishDist() : 35.0f);
            float archerCavDist = Math.Max(archerInfDist, settings != null ? settings.GetArcherCavalrySkirmishDist() : 60.0f);
            bool enableAIArcherAutoSkirmish = settings == null || settings.EnableAIArcherAutoSkirmish;
            bool enableInfantryAutoSkirmish = settings == null || settings.EnableInfantryAutoSkirmish;

            List<Formation> toRemove = null;
            HashSet<Formation> activeSet = new HashSet<Formation>();

            // 1. All active skirmishing formations (auto-initialized defaults + manual toggles)
            foreach (KeyValuePair<Formation, byte> kv in SkirmishingFormations)
            {
                Formation f = kv.Key;
                if (f == null || f.CountOfUnits <= 0 || f.Team == null || !f.Team.IsValid)
                {
                    if (toRemove == null) toRemove = new List<Formation>();
                    toRemove.Add(f);
                    continue;
                }

                if (InfantryRoleFormationFeature.IsRoleFormation(f))
                {
                    if (toRemove == null) toRemove = new List<Formation>();
                    toRemove.Add(f);
                    continue;
                }

                if (f.QuerySystem != null &&
                    f.QuerySystem.IsInfantryFormation &&
                    InfantryRoleFormationFeature.HasRoleFormations(f.Team))
                {
                    continue;
                }

                if (SkirmishStartedWithAmmo.ContainsKey(f))
                {
                    bool isArcher = f.QuerySystem != null &&
                                    (f.QuerySystem.IsRangedFormation || f.QuerySystem.IsRangedCavalryFormation);
                    bool outOfAmmo = isArcher ? !FormationHasRangedAmmo(f) : !BehaviorSolidWallInfantry.HasThrownAmmoRemaining(f);
                    if (outOfAmmo)
                    {
                        if (toRemove == null) toRemove = new List<Formation>();
                        toRemove.Add(f);
                        if (!f.IsAIControlled)
                        {
                            InformationManager.DisplayMessage(new InformationMessage("Out of projectiles - Skirmish OFF"));
                        }
                        continue;
                    }
                }

                activeSet.Add(f);
            }

            // 8-second safe-from-melee timeout: auto-re-enable Skirmish for AI/delegated formations not manually turned OFF
            if (isField && (enableAIArcherAutoSkirmish || enableInfantryAutoSkirmish))
            {
                var safeTeams = mission.Teams;
                for (int t = 0; t < safeTeams.Count; t++)
                {
                    Team team = safeTeams[t];
                    if (team == null || !team.IsValid || team.FormationsIncludingEmpty == null)
                    {
                        continue;
                    }
                    var forms = team.FormationsIncludingEmpty;
                    for (int i = 0; i < forms.Count; i++)
                    {
                        Formation f = forms[i];
                        if (f == null ||
                            !f.IsAIControlled ||
                            f.CountOfUnits < 5 ||
                            f.QuerySystem == null ||
                            (f.QuerySystem.IsInfantryFormation &&
                             (InfantryRoleFormationFeature.HasRoleFormations(team) ||
                              InfantryRoleFormationFeature.IsProtectedDelegatedTeam(team))) ||
                            InfantryRoleFormationFeature.IsRoleFormation(f) ||
                            IsFormationSkirmishing(f) ||
                            UserManuallyDisabledSkirmish.ContainsKey(f))
                        {
                            continue;
                        }

                        // Never hijack an explicit Charge, Retreat, or FallBack order mid-run!
                        MovementOrder.MovementOrderEnum curOrd = FormationFeatureHelpers.GetMovementOrderEnum(f);
                        if (curOrd == MovementOrder.MovementOrderEnum.Charge ||
                            curOrd == MovementOrder.MovementOrderEnum.ChargeToTarget ||
                            curOrd == MovementOrder.MovementOrderEnum.Retreat ||
                            curOrd == MovementOrder.MovementOrderEnum.FallBack)
                        {
                            continue;
                        }

                        bool eligible = (enableAIArcherAutoSkirmish && f.QuerySystem.IsRangedFormation && FormationHasRangedAmmo(f)) ||
                                        (enableInfantryAutoSkirmish && f.QuerySystem.IsInfantryFormation && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(f));
                        if (!eligible)
                        {
                            continue;
                        }

                        if (IsFormationEngagedInMelee(f, now))
                        {
                            LastFormationMeleeContactTime[f] = now;
                            continue;
                        }

                        float disabledAt = 0f;
                        SkirmishDisabledAtTime.TryGetValue(f, out disabledAt);
                        float lastBusy = Math.Max(GetLastFormationMeleeContactTime(f), disabledAt);
                        if ((now - lastBusy) >= 8.0f)
                        {
                            SetFormationSkirmishing(f, true);
                        }
                    }
                }
            }

            foreach (Formation form in activeSet)
            {
                // Auto-OFF on actual battle mode (engaged in melee — NOT merely being chased!)
                if (IsFormationEngagedInMelee(form, now))
                {
                    LastFormationMeleeContactTime[form] = now;
                    if (toRemove == null) toRemove = new List<Formation>();
                    toRemove.Add(form);
                    continue;
                }

                bool isArcherClass = form.QuerySystem != null &&
                                     (form.QuerySystem.IsRangedFormation || form.QuerySystem.IsRangedCavalryFormation) &&
                                     FormationHasBowsOrCrossbows(form);
                if (isArcherClass && IsArcherInScreenPassThrough(form))
                {
                    // Let UpdateTeamTacticalScenarios drive forward/retreat passage cleanly through infantry gaps!
                    skirmishVolleyPauseUntil.Remove(form);
                    continue;
                }
                float myInfSafe = archerInfDist;
                float myCavSafe = archerCavDist;

                Vec2 myCenter = form.CachedAveragePosition;

                // Infantry with Skirmish ON: HOLD & DEPLETE THROWABLES (NO backward kiting / ZERO maju-mundur!)
                // Only archers/crossbowmen keep the 100m/150m shoot-and-scoot kiting below.
                if (!isArcherClass)
                {
                    float closestEnemyDist = float.MaxValue;
                    var infTeams = mission.Teams;
                    for (int t = 0; t < infTeams.Count; t++)
                    {
                        Team other = infTeams[t];
                        if (other == null || !other.IsValid || !form.Team.IsEnemyOf(other) || other.FormationsIncludingEmpty == null)
                        {
                            continue;
                        }
                        var forms = other.FormationsIncludingEmpty;
                        for (int f = 0; f < forms.Count; f++)
                        {
                            Formation ef = forms[f];
                            if (ef == null || ef.CountOfUnits <= 0)
                            {
                                continue;
                            }
                            float edgeD = Math.Max(0f, myCenter.Distance(ef.CachedAveragePosition) - form.Depth * 0.5f - ef.Depth * 0.5f);
                            if (edgeD < closestEnemyDist)
                            {
                                closestEnemyDist = edgeD;
                            }
                        }
                    }

                    float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(form);
                    if (closestEnemyDist <= throwRange + 4.0f)
                    {
                        BehaviorSolidWallInfantry.ReleaseShieldForThrowers(form);
                    }
                    continue;
                }

                float closestRatio = float.MaxValue;
                Vec2 weightedEscape = Vec2.Zero;

                var teams = mission.Teams;
                for (int t = 0; t < teams.Count; t++)
                {
                    Team other = teams[t];
                    if (other == null || !other.IsValid || !form.Team.IsEnemyOf(other) || other.FormationsIncludingEmpty == null)
                    {
                        continue;
                    }

                    var forms = other.FormationsIncludingEmpty;
                    for (int f = 0; f < forms.Count; f++)
                    {
                        Formation ef = forms[f];
                        if (ef == null || ef.CountOfUnits <= 0 || ef.QuerySystem == null)
                        {
                            continue;
                        }

                        Vec2 fromEnemy = myCenter - ef.CachedAveragePosition;
                        float dSq = fromEnemy.LengthSquared;
                        if (dSq < 0.001f)
                        {
                            continue;
                        }

                        float d = (float)Math.Sqrt(dSq);
                        bool isMounted = ef.QuerySystem.IsCavalryFormation || ef.QuerySystem.IsRangedCavalryFormation;
                        float threatSafe = isMounted ? myCavSafe : myInfSafe;
                        float ratio = d / Math.Max(1.0f, threatSafe);

                        if (ratio < closestRatio)
                        {
                            closestRatio = ratio;
                        }

                        if (d <= threatSafe + 20.0f)
                        {
                            Vec2 dirAway = fromEnemy / d;
                            float threatWeight = (isMounted ? 1.5f : 1.0f) / Math.Max(4.0f, d);
                            weightedEscape += dirAway * threatWeight;
                        }
                    }
                }

                if (closestRatio >= float.MaxValue)
                {
                    continue;
                }

                if (!isArcherClass && closestRatio <= 2.6f)
                {
                    BehaviorSolidWallInfantry.ReleaseShieldForThrowers(form);
                }

                float panicEscapeDist = settings != null ? settings.GetArcherPanicEscapeDist() : 18.0f;
                float scootEscapeDist = settings != null ? settings.GetArcherScootEscapeDist() : 14.0f;

                // Ensure escape direction is valid
                Vec2 escapeDir;
                if (weightedEscape.LengthSquared > 0.0001f)
                {
                    escapeDir = weightedEscape.Normalized();
                }
                else
                {
                    escapeDir = -form.Direction;
                    if (escapeDir.LengthSquared < 0.001f) escapeDir = new Vec2(0f, -1f);
                    else escapeDir.Normalize();
                }

                // CASE 1: Dangerously close (< 80% of safeDist, e.g. < 80m inf / < 120m cav for archers) -> Sprint away immediately!
                if (closestRatio < 0.80f)
                {
                    skirmishVolleyPauseUntil.Remove(form);
                    WorldPosition escapeWp = FindBoundarySafeEscapePos(mission, mission.Scene, myCenter, escapeDir, panicEscapeDist);
                    if (escapeWp.IsValid && escapeWp.GetNavMesh() != UIntPtr.Zero)
                    {
                        form.SetMovementOrder(MovementOrder.MovementOrderMove(escapeWp));
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                        skirmishLastPos[form] = escapeWp;
                    }
                    continue;
                }

                // CASE 2: Outer kite band (80%..100% of safeDist) -> Shoot-and-scoot!
                if (closestRatio < 1.00f)
                {
                    float pauseUntil;
                    bool hasPause = skirmishVolleyPauseUntil.TryGetValue(form, out pauseUntil);
                    if (!hasPause)
                    {
                        // Pause briefly (2.0s) to loose a clean volley
                        skirmishVolleyPauseUntil[form] = now + 2.0f;
                        WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, myCenter, form);
                        if (holdWp.IsValid && holdWp.GetNavMesh() != UIntPtr.Zero)
                        {
                            form.SetMovementOrder(MovementOrder.MovementOrderMove(holdWp));
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                            skirmishLastPos[form] = holdWp;
                        }
                    }
                    else if (now >= pauseUntil)
                    {
                        // Volley window finished -> sprint back (22m archers / 9m infantry)!
                        skirmishVolleyPauseUntil.Remove(form);
                        WorldPosition escapeWp = FindBoundarySafeEscapePos(mission, mission.Scene, myCenter, escapeDir, scootEscapeDist);
                        if (escapeWp.IsValid && escapeWp.GetNavMesh() != UIntPtr.Zero)
                        {
                            form.SetMovementOrder(MovementOrder.MovementOrderMove(escapeWp));
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                            skirmishLastPos[form] = escapeWp;
                        }
                    }
                    continue;
                }

                // CASE 3: Safe (>= 108% of safeDist) -> Stop kiting and rain arrows nonstop!
                if (closestRatio >= 1.08f)
                {
                    skirmishVolleyPauseUntil.Remove(form);
                    WorldPosition lastWp;
                    if (skirmishLastPos.TryGetValue(form, out lastWp))
                    {
                        skirmishLastPos.Remove(form);
                        WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(mission.Scene, myCenter, form);
                        if (holdWp.IsValid && holdWp.GetNavMesh() != UIntPtr.Zero)
                        {
                            form.SetMovementOrder(MovementOrder.MovementOrderMove(holdWp));
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                        }
                    }
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    SetFormationSkirmishing(toRemove[i], false);
                    skirmishVolleyPauseUntil.Remove(toRemove[i]);
                    skirmishLastPos.Remove(toRemove[i]);
                }
            }
        }

        internal static bool FormationHasRangedAmmo(Formation form)
        {
            if (form == null)
            {
                return false;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int step = Math.Max(1, units.Count / 15);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a != null && a.IsActive() && a.IsHuman && a.Equipment != null &&
                    a.Equipment.ContainsNonConsumableRangedWeaponWithAmmo())
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool FormationHasBowsOrCrossbows(Formation form)
        {
            if (form == null)
            {
                return false;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int sampled = 0;
            int withBow = 0;
            int step = Math.Max(1, units.Count / 24);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.Equipment == null)
                {
                    continue;
                }
                sampled++;
                if (FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None)
                {
                    withBow++;
                }
            }
            return sampled > 0 && (withBow >= 2 || withBow * 100 >= sampled * 20);
        }

        private static WorldPosition FindBoundarySafeEscapePos(Mission mission, Scene scene, Vec2 origin, Vec2 escapeDir, float distance)
        {
            // Try straight back first, then slide along map edges (+40, -40, +85, -85 deg) so skirmishers never get cornered
            float[] anglesRad = new float[] { 0.0f, 0.6981317f, -0.6981317f, 1.4835298f, -1.4835298f };
            for (int i = 0; i < anglesRad.Length; i++)
            {
                float c = (float)Math.Cos(anglesRad[i]);
                float s = (float)Math.Sin(anglesRad[i]);
                Vec2 rot = new Vec2(escapeDir.x * c - escapeDir.y * s, escapeDir.x * s + escapeDir.y * c);
                Vec2 cand = origin + rot * distance;

                if (mission != null && mission.IsPositionInsideBoundaries(cand))
                {
                    float z = 0f;
                    scene.GetHeightAtPoint(cand, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                    WorldPosition wp = new WorldPosition(scene, new Vec3(cand.x, cand.y, z));
                    if (wp.IsValid && wp.GetNavMesh() != UIntPtr.Zero)
                    {
                        return wp;
                    }
                }
            }

            // Shorter fallback (10m) if jammed right in a map corner
            for (int i = 0; i < anglesRad.Length; i++)
            {
                float c = (float)Math.Cos(anglesRad[i]);
                float s = (float)Math.Sin(anglesRad[i]);
                Vec2 rot = new Vec2(escapeDir.x * c - escapeDir.y * s, escapeDir.x * s + escapeDir.y * c);
                Vec2 cand = origin + rot * 10.0f;

                if (mission != null && mission.IsPositionInsideBoundaries(cand))
                {
                    float z = 0f;
                    scene.GetHeightAtPoint(cand, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                    WorldPosition wp = new WorldPosition(scene, new Vec3(cand.x, cand.y, z));
                    if (wp.IsValid && wp.GetNavMesh() != UIntPtr.Zero)
                    {
                        return wp;
                    }
                }
            }

            return WorldPosition.Invalid;
        }

        internal static void UpdateHoldFireKeepBowsReady(Mission mission, MBList<Agent> nearbyBuffer)
        {
            if (mission == null)
            {
                return;
            }

            if (HoldFireAimFormations.Count == 0)
            {
                if (HoldFireSuppressedAgents.Count > 0 && mission.Agents != null)
                {
                    var allAgents = mission.Agents;
                    for (int i = 0; i < allAgents.Count; i++)
                    {
                        Agent a = allAgents[i];
                        if (a != null && a.Formation != null && FreeFireSalvoReleaseTime.ContainsKey(a.Formation))
                        {
                            continue;
                        }
                        ReleaseHoldFireSuppression(a);
                    }
                }
                return;
            }

            if (mission.Teams == null)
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
                    if (form == null || form.CountOfUnits <= 0)
                    {
                        continue;
                    }

                    if (!HoldFireAimFormations.ContainsKey(form))
                    {
                        if (HoldFireSuppressedAgents.Count > 0 && !FreeFireSalvoReleaseTime.ContainsKey(form))
                        {
                            ReleaseFormationHoldFireSuppression(form);
                        }
                        continue;
                    }

                    var units = form.UnitsWithoutLooseDetachedOnes;
                    if (units == null || units.Count == 0)
                    {
                        continue;
                    }

                    for (int u = 0; u < units.Count; u++)
                    {
                        Agent agent = units[u] as Agent;
                        if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent || agent.Equipment == null)
                        {
                            continue;
                        }

                        CommonAIComponent ai = agent.CommonAIComponent;
                        if (ai != null && (ai.IsRetreating || ai.IsPanicked))
                        {
                            ReleaseHoldFireSuppression(agent);
                            continue;
                        }

                        EquipmentIndex bowSlot = FindBowOrCrossbowSlotWithAmmo(agent);
                        if (bowSlot == EquipmentIndex.None)
                        {
                            ReleaseHoldFireSuppression(agent);
                            continue;
                        }

                        // Let archers pull melee if an active enemy is dangerously close (<= 6.5m)
                        nearbyBuffer.Clear();
                        mission.GetNearbyEnemyAgents(agent.Position.AsVec2, 6.5f, agent.Team, nearbyBuffer);
                        bool enemyInMeleeDanger = false;
                        for (int e = 0; e < nearbyBuffer.Count; e++)
                        {
                            Agent en = nearbyBuffer[e];
                            if (en != null && en.IsActive() && en.IsHuman)
                            {
                                enemyInMeleeDanger = true;
                                break;
                            }
                        }

                        if (enemyInMeleeDanger)
                        {
                            ReleaseHoldFireSuppression(agent);
                        }
                        else
                        {
                            // Suppress firing cleanly without fighting C++ weapon selection
                            // (FiringOrder stays FireAtWill so the bow stays naturally equipped!)
                            agent.SetAutomaticTargetSelection(false);
                            agent.InvalidateTargetAgent();
                            HoldFireSuppressedAgents.Add(agent.Index);

                            if (agent.GetPrimaryWieldedItemIndex() != bowSlot &&
                                agent.GetCurrentActionType(1) != Agent.ActionCodeType.EquipUnequip)
                            {
                                agent.TryToWieldWeaponInSlot(bowSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                            }
                        }
                    }
                }
            }
        }

        internal static EquipmentIndex FindBowOrCrossbowSlotWithAmmo(Agent agent)
        {
            EquipmentIndex bowSlot = EquipmentIndex.None;
            ItemObject.ItemTypeEnum neededAmmoType = ItemObject.ItemTypeEnum.Invalid;
            bool hasMatchingAmmo = false;

            for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = agent.Equipment[s];
                if (w.IsEmpty || w.Item == null)
                {
                    continue;
                }

                ItemObject.ItemTypeEnum t = w.Item.ItemType;
                if (t == ItemObject.ItemTypeEnum.Bow)
                {
                    bowSlot = s;
                    neededAmmoType = ItemObject.ItemTypeEnum.Arrows;
                }
                else if (t == ItemObject.ItemTypeEnum.Crossbow)
                {
                    bowSlot = s;
                    neededAmmoType = ItemObject.ItemTypeEnum.Bolts;
                }
            }

            if (bowSlot == EquipmentIndex.None)
            {
                return EquipmentIndex.None;
            }

            for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = agent.Equipment[s];
                if (!w.IsEmpty && w.Item != null && w.Item.ItemType == neededAmmoType && w.Amount > 0)
                {
                    hasMatchingAmmo = true;
                    break;
                }
            }

            return hasMatchingAmmo ? bowSlot : EquipmentIndex.None;
        }

    }
}
