using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace SolidWallCohesion
{
    // =========================================================================
    // 3. SHIELD WALL COMBAT INTENSITY & RANK 2/3 SPEAR THRUSTING (AFTER RBM!)
    // =========================================================================
    [HarmonyPatch(typeof(AgentStatCalculateModel))]
    internal static class AggressiveShieldWallStatsPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("SetAiRelatedProperties")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(
            Agent agent,
            AgentDrivenProperties agentDrivenProperties,
            WeaponComponentData equippedItem,
            WeaponComponentData secondaryItem)
        {
            try
            {
                if (agent == null || agentDrivenProperties == null || !agent.IsHuman || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || mission.Mode != MissionMode.Battle)
                {
                    return;
                }

                // Check live Wall Discipline status (v3.5.3 Anti-Charge Wall Superiority — ZERO boomerang!)
                bool antiChargeOn = cfg == null || cfg.EnableAntiChargeWall;
                byte wallStatus = antiChargeOn ? FormationState.GetAgentWallStatus(agent.Index) : SolidWallCohesionBehavior.WallStatusNeutral;

                // Disorder penalty ONLY applies to reckless chargers ACTUALLY bogged down frontally against an intact braced wall!
                // Flankers, archer-chasers, mop-up chargers, and 2:1 overwhelming armies suffer ZERO penalty!
                if (antiChargeOn && FormationState.IsAgentBoggedOnWall(agent.Index))
                {
                    agentDrivenProperties.AiDefendWithShieldDecisionChanceValue *= 0.85f;
                    agentDrivenProperties.AiAttackingShieldDefenseChance *= 0.85f;
                    agentDrivenProperties.AiParryDecisionChangeValue *= 0.85f;
                    agentDrivenProperties.AIAttackOnParryChance *= 0.85f;
                    return;
                }

                // Counter RBM's overly passive 0.15 attack / 1.00 shield-turtle stats so Rank 1/2/3 infantry actively strike!
                if (agentDrivenProperties.AIAttackOnDecideChance < 0.72f)
                {
                    agentDrivenProperties.AIAttackOnDecideChance = 0.72f;
                }
                if (agentDrivenProperties.AIDecideOnAttackChance < 0.78f)
                {
                    agentDrivenProperties.AIDecideOnAttackChance = 0.78f;
                }
                float minParryRiposte = (wallStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                         wallStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine) ? 0.78f : 0.65f;
                if (agentDrivenProperties.AIAttackOnParryChance < minParryRiposte)
                {
                    agentDrivenProperties.AIAttackOnParryChance = minParryRiposte;
                }
                if (agentDrivenProperties.AiDefendWithShieldDecisionChanceValue > 0.65f)
                {
                    agentDrivenProperties.AiDefendWithShieldDecisionChanceValue = 0.65f;
                }
                if (agentDrivenProperties.AiAttackingShieldDefenseChance > 0.62f)
                {
                    agentDrivenProperties.AiAttackingShieldDefenseChance = 0.62f;
                }
                if (agentDrivenProperties.AIHoldingReadyMaxDuration > 0.35f)
                {
                    agentDrivenProperties.AIHoldingReadyMaxDuration = 0.35f;
                }
                if (agentDrivenProperties.AiAttackCalculationMaxTimeFactor > 0.28f)
                {
                    agentDrivenProperties.AiAttackCalculationMaxTimeFactor = 0.28f;
                }
            }
            catch
            {
            }
        }
    }

    [HarmonyPatch(typeof(HumanAIComponent))]
    internal static class ShieldWallRankSpearAggressionPatch
    {
        private static readonly FieldInfo AgentField =
            typeof(AgentComponent).GetField("Agent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        [HarmonyPostfix]
        [HarmonyPatch("SetBehaviorValueSet")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HumanAIComponent __instance, HumanAIComponent.BehaviorValueSet behaviorValueSet)
        {
            try
            {
                if (__instance == null || AgentField == null)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                Agent agent = AgentField.GetValue(__instance) as Agent;
                ApplyShieldWallMeleeCurve(agent, __instance);
            }
            catch
            {
            }
        }

        internal static void ApplyShieldWallMeleeCurve(Agent agent, HumanAIComponent hac)
        {
            if (agent == null || hac == null || !agent.IsActive() || !agent.IsHuman || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
            {
                return;
            }

            Formation form = agent.Formation;
            if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
            {
                return;
            }

            // Do not override melee aggression during FallBack or Retreat so units disengage cleanly
            if (MovementOrderField != null)
            {
                object moVal = MovementOrderField.GetValue(form);
                if (moVal is MovementOrder)
                {
                    MovementOrder.MovementOrderEnum ord = ((MovementOrder)moVal).OrderEnum;
                    if (ord == MovementOrder.MovementOrderEnum.FallBack || ord == MovementOrder.MovementOrderEnum.Retreat)
                    {
                        return;
                    }
                }
            }

            // Orderly tactical withdrawal: prioritize stepping back cleanly in Shield Wall instead of staying glued in melee
            if (FormationState.IsFormationWithdrawing(form))
            {
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 2.0f, 1.0f, 8.0f, 2.5f, 14.0f);
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 2.5f, 1.2f, 1.0f, 2.0f, 0.05f);
                hac.SyncBehaviorParamsIfNecessary();
                return;
            }

            ArrangementOrder.ArrangementOrderEnum arr = form.ArrangementOrder.OrderEnum;
            if (arr != ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                arr != ArrangementOrder.ArrangementOrderEnum.Line &&
                arr != ArrangementOrder.ArrangementOrderEnum.Square &&
                arr != ArrangementOrder.ArrangementOrderEnum.Circle)
            {
                return;
            }

            // Compute this soldier's actual melee reach so Rank 1, Rank 2 (long spear), and Rank 3 (pike)
            // all prioritize Melee aggressively when an enemy is within strike reach, while staying strictly in rank beyond it!
            float reachM = 1.15f;
            MissionWeapon wielded = agent.WieldedWeapon;
            if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsMeleeWeapon && wielded.CurrentUsageItem.WeaponLength > 0)
            {
                float realLen = wielded.CurrentUsageItem.GetRealWeaponLength();
                reachM = realLen > 0.05f ? realLen : (wielded.CurrentUsageItem.WeaponLength / 100.0f);
            }

            float tightReach = Math.Max(1.35f, reachM + 0.35f);

            if (arr == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                arr == ArrangementOrder.ArrangementOrderEnum.Square ||
                arr == ArrangementOrder.ArrangementOrderEnum.Circle)
            {
                ModSettings cfg = ModSettings.Instance;
                bool organicWave = cfg == null || cfg.EnableOrganicWaveFrontline;
                if (organicWave)
                {
                    // Tight disciplined Shield Wall with subtle local conformance (ZERO Charge moshpit)
                    hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 0.85f, 0.70f, 9.5f, 1.65f, 18.0f);
                }
                else
                {
                    // Ultra-rigid ruler-straight Shield Wall
                    hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 1.20f, 0.45f, 11.0f, 1.25f, 20.0f);
                }
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 10.0f, tightReach, 2.5f, tightReach + 0.40f, 0.05f);
            }
            else
            {
                // Line formation: disciplined yet slightly looser melee conformance than Shield Wall
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.GoToPos, 0.70f, 1.00f, 7.5f, 2.20f, 15.0f);
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Melee, 10.0f, tightReach + 0.25f, 4.0f, tightReach + 0.70f, 0.05f);
            }

            // Boost Ranged behavior for infantry carrying throwables when Fire at Will is ON
            // so Shield Wall's native ranged suppression never blocks throwing javelins/axes/pilums!
            if (form.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(agent) != EquipmentIndex.None)
            {
                hac.OverrideBehaviorParams(HumanAIComponent.AISimpleBehaviorKind.Ranged, 0.0f, 3.5f, 8.5f, 22.0f, 6.0f);
            }

            // 3. Push the updated curves to native C++ agent immediately!
            hac.SyncBehaviorParamsIfNecessary();
        }
    }

    // Releases C++ EnforceShieldUsage straitjacket ONLY for Shield Wall soldiers actively in melee range
    // (mirrors what RBM already does for Charge <= 7m, while rear ranks & marching walls keep shields locked up against arrows!)
    [HarmonyPatch(typeof(Agent))]
    internal static class ReleaseShieldLockInMeleePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch("UpdateFormationOrders")]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Agent __instance)
        {
            try
            {
                if (__instance == null || !__instance.IsActive() || !__instance.IsHuman || __instance.HasMount || (__instance.IsRangedCached && !__instance.HasThrownCached))
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.AggressiveShieldWallCombat))
                {
                    return;
                }

                Mission mission = Mission.Current;
                if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished)
                {
                    return;
                }

                Formation form = __instance.Formation;
                if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormationReadOnly)
                {
                    return;
                }

                bool inMelee = FormationState.IsAgentInShieldWallMelee(__instance.Index);
                if (!inMelee)
                {
                    Agent target = __instance.GetTargetAgent();
                    if (target != null && target.IsActive() && target.IsHuman)
                    {
                        float maxCheck = 3.8f;
                        MissionWeapon w = __instance.WieldedWeapon;
                        if (!w.IsEmpty && w.CurrentUsageItem != null && w.CurrentUsageItem.IsMeleeWeapon && w.CurrentUsageItem.WeaponLength > 0)
                        {
                            float realLen = w.CurrentUsageItem.GetRealWeaponLength();
                            float lenM = realLen > 0.05f ? realLen : (w.CurrentUsageItem.WeaponLength / 100.0f);
                            maxCheck = Math.Max(2.2f, lenM + 1.4f);
                        }
                        if (__instance.Position.AsVec2.DistanceSquared(target.Position.AsVec2) <= maxCheck * maxCheck)
                        {
                            inMelee = true;
                        }
                    }
                }

                if (inMelee)
                {
                    __instance.EnforceShieldUsage(Agent.UsageDirection.None);
                }
                else if (form.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                         BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(__instance) != EquipmentIndex.None)
                {
                    bool releaseForThrow = FormationState.IsFormationSkirmishing(form);
                    if (!releaseForThrow &&
                        form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly != null &&
                        form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly.Formation != null)
                    {
                        Formation ef = form.QuerySystem.ClosestSignificantlyLargeEnemyFormationReadOnly.Formation;
                        float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(form) + Math.Max(4.0f, ef.Depth * 0.5f + 4.0f);
                        Vec2 enemyPos = ef.CachedAveragePosition;
                        if (__instance.Position.AsVec2.DistanceSquared(enemyPos) <= throwRange * throwRange)
                        {
                            releaseForThrow = true;
                        }
                    }
                    if (releaseForThrow)
                    {
                        __instance.EnforceShieldUsage(Agent.UsageDirection.None);
                    }
                }
            }
            catch
            {
            }
        }
    }

    // =========================================================================
    // 3B. ANTI-CHARGE WALL SUPERIORITY (v3.5 - RUNS AFTER VANILLA & RBM DAMAGE!)
    //     Reckless frontal Charge (F1+F3) slamming into a braced wall suffers
    //     mitigated hits, recoil, deadly counter-strikes, knockback & morale shock.
    //     Genuine side/rear flanks bypass the frontal brace cleanly!
    // =========================================================================
    [HarmonyPatch(typeof(Mission), "RegisterBlow")]
    internal static class AntiChargeWallCombatPatch
    {
        private static readonly object RngLock = new object();
        private static readonly Random Rng = new Random();

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void Prefix(
            Mission __instance,
            Agent attacker,
            Agent victim,
            ref Blow b,
            ref AttackCollisionData collisionData,
            ref CombatLogData combatLogData)
        {
            try
            {
                if (__instance == null || !__instance.IsFieldBattle || !__instance.IsDeploymentFinished)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.EnableAntiChargeWall))
                {
                    return;
                }

                // Infantry melee blows only (never touches ranged arrows, javelins, fall damage, or cavalry)
                if (attacker == null || victim == null || attacker == victim ||
                    !attacker.IsHuman || !victim.IsHuman ||
                    attacker.HasMount || victim.HasMount ||
                    attacker.Team == null || victim.Team == null ||
                    attacker.Team.Side == victim.Team.Side ||
                    b.IsFallDamage || b.WeaponRecord.IsMissile || b.WeaponRecord.IsRanged)
                {
                    return;
                }

                if (IsAnchorInShieldWall(attacker.Formation) &&
                    IsAnchorInShieldWall(victim.Formation))
                {
                    return;
                }

                byte atkStatus = FormationState.GetAgentWallStatus(attacker.Index);
                byte vicStatus = FormationState.GetAgentWallStatus(victim.Index);

                bool atkIsCharger = atkStatus == SolidWallCohesionBehavior.WallStatusRecklessCharger;
                bool vicIsCharger = vicStatus == SolidWallCohesionBehavior.WallStatusRecklessCharger;
                bool atkIsWall = atkStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                 atkStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine;
                bool vicIsWall = vicStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall ||
                                 vicStatus == SolidWallCohesionBehavior.WallStatusDisciplinedLine;

                // CASE A: Reckless Charger attacking a Disciplined Wall
                if (atkIsCharger && vicIsWall)
                {
                    float braceScale = FormationState.GetFormationWallBraceStrength(victim.Formation) * GetTroopDisciplineFactor(victim);
                    if (braceScale <= 0.05f)
                    {
                        return;
                    }

                    // Arc check: interior shoulder-supported soldiers are protected against side hits too (only rear is open);
                    // edge/isolated soldiers only frontally. Real flanking (hitting wall ends / rear) still bypasses!
                    if (!IsFrontalAttackAgainstWall(attacker, victim))
                    {
                        return;
                    }

                    // If blocked by the braced wall's shield -> weapon recoil scaled by brace strength
                    if (collisionData.AttackBlockedWithShield)
                    {
                        float recoil = 0.30f * braceScale;
                        if (b.AttackerStunPeriod < recoil)
                        {
                            b.AttackerStunPeriod = recoil;
                        }
                        return;
                    }

                    if (b.InflictedDamage > 0)
                    {
                        float redPct = cfg != null ? cfg.WallFrontalDamageReduction : 30;
                        if (vicStatus == SolidWallCohesionBehavior.WallStatusBracedShieldWall)
                        {
                            redPct += 5.0f; // Extra interlocked shield brace bonus
                        }
                        // Depth / pushing support from ranks directly behind (+5% each, max +10%)
                        redPct += 5.0f * FormationState.GetAgentRearSupportCount(victim.Index);
                        redPct *= braceScale;
                        if (redPct > 55.0f) redPct = 55.0f;
                        if (redPct < 0.0f) redPct = 0.0f;

                        float mult = (100.0f - redPct) / 100.0f;
                        int newDmg = (int)Math.Round(b.InflictedDamage * mult);
                        if (newDmg < 1) newDmg = 1;

                        b.InflictedDamage = newDmg;
                        combatLogData.InflictedDamage = newDmg;

                        // Glancing hits off a strong intact wall do not interrupt the defender's own thrust!
                        if (braceScale >= 0.50f && newDmg <= 10)
                        {
                            b.BlowFlag |= BlowFlags.ShrugOff;
                            if (b.AttackerStunPeriod < 0.18f)
                            {
                                b.AttackerStunPeriod = 0.18f;
                            }
                        }
                    }
                    return;
                }

                // CASE B: Disciplined Wall striking a Reckless Charger rushing onto their blades/spears
                if (atkIsWall && vicIsCharger && !collisionData.AttackBlockedWithShield && b.InflictedDamage > 0)
                {
                    float braceScale = FormationState.GetFormationWallBraceStrength(attacker.Formation) * GetTroopDisciplineFactor(attacker);
                    if (braceScale <= 0.05f)
                    {
                        return;
                    }

                    // Wall soldier must be facing the incoming charger frontally
                    if (!IsFrontalAttackAgainstWall(victim, attacker))
                    {
                        return;
                    }

                    bool isPolearm = b.WeaponRecord.WeaponClass == WeaponClass.OneHandedPolearm ||
                                     b.WeaponRecord.WeaponClass == WeaponClass.TwoHandedPolearm ||
                                     b.WeaponRecord.WeaponClass == WeaponClass.LowGripPolearm;

                    float bonusPct = cfg != null ? cfg.WallCounterDamageBonus : 30;
                    if (isPolearm)
                    {
                        bonusPct += 8.0f; // Spears/pikes counter reckless frontal charges!
                    }
                    bonusPct *= braceScale;
                    if (bonusPct < 0.0f) bonusPct = 0.0f;

                    float mult = (100.0f + bonusPct) / 100.0f;
                    int newDmg = (int)Math.Round(b.InflictedDamage * mult);
                    if (newDmg < b.InflictedDamage) newDmg = b.InflictedDamage;

                    b.InflictedDamage = newDmg;
                    combatLogData.InflictedDamage = newDmg;

                    // Physical Knockback & Stagger stops reckless chargers from shoving through an intact shield wall!
                    float kbBase = cfg != null ? cfg.WallKnockbackChance : 40;
                    if (isPolearm)
                    {
                        kbBase += 10.0f;
                    }
                    int kbChance = (int)Math.Round(kbBase * braceScale);
                    if (kbChance > 85) kbChance = 85;

                    if (newDmg >= 12 && kbChance > 0)
                    {
                        int roll;
                        lock (RngLock)
                        {
                            roll = Rng.Next(100);
                        }
                        if (roll < kbChance)
                        {
                            b.BlowFlag |= BlowFlags.KnockBack;
                            if (b.DefenderStunPeriod < 0.28f)
                            {
                                b.DefenderStunPeriod = 0.28f;
                            }
                        }
                    }

                    // Mild morale wear on reckless chargers taking solid counter-hits (floor 20 so casualties, not instant panic, cause routs)
                    if (victim.CommonAIComponent != null && !victim.IsMainAgent && newDmg >= 12 && victim.CommonAIComponent.Morale > 20.0f)
                    {
                        victim.CommonAIComponent.Morale = Math.Max(20.0f, victim.CommonAIComponent.Morale - (1.0f * braceScale));
                    }
                }
            }
            catch
            {
            }
        }

        private static bool IsAnchorInShieldWall(Formation formation)
        {
            InfantryFormationRole role;
            return formation != null &&
                   InfantryRoleFormationFeature.TryGetDisplayRole(formation, out role) &&
                   role == InfantryFormationRole.Anchor &&
                   formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall;
        }

        private static float GetTroopDisciplineFactor(Agent wallAgent)
        {
            if (wallAgent == null || wallAgent.Character == null)
            {
                return 1.0f;
            }

            // Discipline scales the wall bonus by troop quality, but never cripples it:
            // equal-tier fights stay ~1.0, so "same quality, organised vs reckless" is decided by organisation.
            int level = wallAgent.Character.Level;
            if (level <= 6) return 0.88f;   // Tier 1 peasant levy
            if (level <= 11) return 0.94f;  // Tier 2 militia / footman
            if (level <= 16) return 1.00f;  // Tier 3 regular soldier
            if (level <= 21) return 1.05f;  // Tier 4 veteran
            if (level <= 26) return 1.10f;  // Tier 5 elite
            return 1.15f;                   // Tier 6 top elite / noble
        }

        private static bool IsFrontalAttackAgainstWall(Agent opponent, Agent wallAgent)
        {
            Vec2 toOpponent = opponent.Position.AsVec2 - wallAgent.Position.AsVec2;
            if (toOpponent.LengthSquared < 0.001f)
            {
                return true;
            }
            toOpponent.Normalize();

            Vec2 wallFacing = wallAgent.Formation != null && wallAgent.Formation.Direction.LengthSquared > 0.01f
                ? wallAgent.Formation.Direction.Normalized()
                : wallAgent.LookDirection.AsVec2.Normalized();

            // Interior (shoulder-supported) soldiers: protected up to ~110 deg each side (only rear open).
            // Edge / isolated soldiers: ~78 deg frontal arc, so genuine flanking of the wall ends still bypasses.
            float threshold = FormationState.IsAgentInteriorWallSoldier(wallAgent.Index) ? -0.35f : 0.20f;
            return Vec2.DotProduct(wallFacing, toOpponent) >= threshold;
        }
    }

}
