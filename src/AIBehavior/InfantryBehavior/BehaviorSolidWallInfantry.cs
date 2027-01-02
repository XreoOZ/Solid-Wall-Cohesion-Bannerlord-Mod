using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    /// <summary>
    /// Native Bannerlord BehaviorComponent for cohesive Shield Wall infantry.
    /// Runs organically inside Formation.AI (cooperating with Vanilla and RBM Tactics):
    /// 1. Main Regiment dynamically tracks enemy maneuvers (never stuck on a static scripted spot!).
    /// 2. Deployment-built Skirmisher and Flanker regiments follow an Anchor; Skirmishers evade close
    ///    threats to throw safely, while Flankers seek exposed enemy sides and regroup if power turns.
    /// 3. Holds in Line to volley javelins ONLY when a significant enemy formation is in front, in real
    ///    edge-to-edge range (9m-26m), with clear 3D terrain LOS.
    /// 4. Reforms neatly in Shield Wall (via native FormationIntegrityData) before contact.
    /// 5. Engages via MovementOrderMove positioned at weapon-reach distance IN FRONT OF the enemy
    ///    frontline (never walking through enemy lines, never charging chaotically, always moving as 1
    ///    cohesive regiment when the enemy maneuvers or falls back).
    /// </summary>
    public class BehaviorSolidWallInfantry : BehaviorComponent
    {
        private enum WallState
        {
            Approach,
            JavelinVolley,
            Reform,
            EngageLine,
            TacticalWithdraw
        }

        private const float VolleyEnterEdgeMin = 10.0f;
        private const float VolleyEnterEdgeMax = 34.0f;
        private const float VolleyAbortCloseEdge = 8.0f;
        private const float VolleyAbortFarEdge = 39.0f;
        private const float VolleyInactivityTimeout = 5.0f;
        private const float MaxReformWaitSeconds = 2.5f;
        private const float EngagePosDeadbandSq = 1.44f; // 1.2m anti-jitter hysteresis
        private const float WithdrawCooldownSeconds = 28.0f;
        private const float WithdrawMaxDurationSeconds = 6.5f;
        private const int MaxWithdrawalsPerBattle = 2;

        private WallState _state = WallState.Approach;
        private WorldPosition _holdPos = WorldPosition.Invalid;
        private WorldPosition _lastCommittedMovePos = WorldPosition.Invalid;
        private WorldPosition _withdrawTargetPos = WorldPosition.Invalid;
        private Vec2 _lastCommittedFacing = Vec2.Invalid;
        private float _stateStartTime;
        private float _engageHoldStartTime = -999f;
        private float _volleyLastActiveTime;
        private int _volleyLastAmmoCount;
        private bool _volleyCompleted;
        private bool _isHoldingShieldWall;
        private bool _clashAnchored;
        private float _clashAnchorLastContactTime = -999f;
        private float _withdrawStartTime = -999f;
        private float _lastWithdrawEndTime = -999f;
        private int _withdrawCount;
        private float _skirmishActiveSince = -999f;
        private int _skirmishLastAmmoCount = -1;
        private bool _yieldMovementToSkirmish;
        private bool _hasLoggedError;

        public BehaviorSolidWallInfantry(Formation formation)
            : base(formation)
        {
            BehaviorCoherence = 0.9f;
            CurrentOrder = MovementOrder.MovementOrderStop;
            CurrentFacingOrder = FacingOrder.FacingOrderLookAtEnemy;
        }

        private static ModSettings Cfg
        {
            get { return ModSettings.Instance; }
        }

        private static bool EnableMod { get { return Cfg == null || Cfg.EnableMod; } }
        private static bool AIInfantryAdvanceInsteadOfCharge { get { return Cfg == null || Cfg.AIInfantryAdvanceInsteadOfCharge; } }
        private static bool EnableAIAutoShieldWall { get { return Cfg == null || Cfg.EnableAIAutoShieldWall; } }
        private static bool EnableInfantryAutoSkirmish { get { return Cfg == null || Cfg.EnableInfantryAutoSkirmish; } }
        private static bool EnableCombatSpacing { get { return Cfg == null || Cfg.EnableCombatSpacing; } }
        private static float ShieldWallInfantryTriggerDist { get { return Cfg != null ? Cfg.ShieldWallInfantryTriggerDist : 50.0f; } }
        private static float ShieldWallRangedTriggerDist { get { return Cfg != null ? Cfg.ShieldWallRangedTriggerDist : 140.0f; } }
        private static bool EnableAntiWrapWidthBrace { get { return Cfg == null || Cfg.EnableAntiWrapWidthBrace; } }
        private static bool EnableOrganicWaveFrontline { get { return Cfg == null || Cfg.EnableOrganicWaveFrontline; } }
        private static bool EnableDisadvantageAntiBait { get { return Cfg == null || Cfg.EnableDisadvantageAntiBait; } }
        private static bool EnableTacticalWithdrawal { get { return Cfg == null || Cfg.EnableTacticalWithdrawal; } }

        public override TextObject GetBehaviorString()
        {
            return new TextObject("{=!}Advancing in disciplined Shield Wall.", null);
        }

        protected override void OnBehaviorActivatedAux()
        {
            _state = WallState.Approach;
            _holdPos = WorldPosition.Invalid;
            _lastCommittedMovePos = WorldPosition.Invalid;
            _withdrawTargetPos = WorldPosition.Invalid;
            _lastCommittedFacing = Vec2.Invalid;
            _engageHoldStartTime = -999f;
            _clashAnchored = false;
            _clashAnchorLastContactTime = -999f;
            _withdrawStartTime = -999f;
            _lastWithdrawEndTime = -999f;
            _withdrawCount = 0;
            _skirmishActiveSince = -999f;
            _skirmishLastAmmoCount = -1;
            _yieldMovementToSkirmish = false;
            FormationState.SetFormationWithdrawing(Formation, false);
            _stateStartTime = Mission.Current != null ? Mission.Current.CurrentTime : 0f;
            CalculateCurrentOrder();
            Formation.SetMovementOrder(CurrentOrder);
            Formation.SetFacingOrder(CurrentFacingOrder);
            Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        public override void ResetBehavior()
        {
            base.ResetBehavior();
            _state = WallState.Approach;
            _holdPos = WorldPosition.Invalid;
            _lastCommittedMovePos = WorldPosition.Invalid;
            _withdrawTargetPos = WorldPosition.Invalid;
            _lastCommittedFacing = Vec2.Invalid;
            _volleyCompleted = false;
            _isHoldingShieldWall = false;
            _clashAnchored = false;
            _clashAnchorLastContactTime = -999f;
            _withdrawStartTime = -999f;
            _lastWithdrawEndTime = -999f;
            _withdrawCount = 0;
            _skirmishActiveSince = -999f;
            _skirmishLastAmmoCount = -1;
            _yieldMovementToSkirmish = false;
            FormationState.SetFormationWithdrawing(Formation, false);
        }

        protected override float GetAiWeight()
        {
            if (!EnableMod || !AIInfantryAdvanceInsteadOfCharge)
            {
                return 0f;
            }
            if (Mission.Current == null || !Mission.Current.IsFieldBattle || !Mission.Current.IsDeploymentFinished)
            {
                return 0f;
            }
            bool isRoleFormation = InfantryRoleFormationFeature.IsRoleFormation(Formation);
            if (Formation == null ||
                !Formation.IsAIControlled ||
                Formation.CountOfUnits == 0 ||
                Formation.QuerySystem == null ||
                (!isRoleFormation && (Formation.CountOfUnits < 10 || !Formation.QuerySystem.IsInfantryFormation)))
            {
                return 0f;
            }
            if (!Formation.HasAnyEnemyFormationsThatIsNotEmpty())
            {
                return 0f;
            }
            return 1.5f;
        }

        public override void TickOccasionally()
        {
            if (Formation == null || !Formation.IsAIControlled || Formation.CountOfUnits == 0 || Mission.Current == null)
            {
                return;
            }

            try
            {
                _yieldMovementToSkirmish = false;
                CalculateCurrentOrder();

                if (_yieldMovementToSkirmish)
                {
                    if (Formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                    {
                        Formation.SetArrangementOrder(ArrangementOrder.ArrangementOrderLine);
                    }
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    ReleaseShieldForThrowers(Formation);
                    return;
                }

                Formation.SetMovementOrder(CurrentOrder);

                // Smooth facing updates (~8 deg threshold) so formations pivot naturally with player maneuvers without shuddering
                if (CurrentFacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection)
                {
                    Vec2 newDir = CurrentFacingOrder.GetDirection(Formation, null);
                    if (newDir.IsValid && newDir.LengthSquared > 0.01f)
                    {
                        newDir.Normalize();
                        if (!_lastCommittedFacing.IsValid || Vec2.DotProduct(_lastCommittedFacing, newDir) < 0.990f)
                        {
                            Formation.SetFacingOrder(CurrentFacingOrder);
                            _lastCommittedFacing = newDir;
                        }
                    }
                }
                else
                {
                    Formation.SetFacingOrder(CurrentFacingOrder);
                    _lastCommittedFacing = Vec2.Invalid;
                }

                // Arrangement control: Loose to open passage for archers passing forward/retreating,
                // Line for fast distant march, ShieldWall for combat / missile fire
                ArrangementOrder.ArrangementOrderEnum curArr = Formation.ArrangementOrder.OrderEnum;
                if (_state == WallState.JavelinVolley)
                {
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    ReleaseShieldForThrowers(Formation);
                }
                else if (FormationState.ShouldOpenPassageForArchers(Formation) &&
                         !_clashAnchored &&
                         !Formation.QuerySystem.IsUnderCavalryChargeFromFront)
                {
                    if (curArr != ArrangementOrder.ArrangementOrderEnum.Loose)
                    {
                        Formation.SetArrangementOrder(ArrangementOrder.ArrangementOrderLoose);
                    }
                }
                else if (_isHoldingShieldWall && EnableAIAutoShieldWall)
                {
                    if (curArr != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                    {
                        Formation.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                    }
                }
                else if (_state == WallState.Approach && !_isHoldingShieldWall)
                {
                    if (curArr == ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                    {
                        Formation.SetArrangementOrder(ArrangementOrder.ArrangementOrderLine);
                    }
                }

                // Enforce minimum 2 ranks deep on AI infantry + Anti-Wrap Width Brace against reckless charging mobs!
                EnforceMinimumTwoRanksAndAntiWrap(Formation, Mission.Current.CurrentTime);
            }
            catch (Exception ex)
            {
                if (!_hasLoggedError)
                {
                    _hasLoggedError = true;
                    SubModule.Log("BehaviorSolidWallInfantry.TickOccasionally error: " + ex);
                }
            }
        }

        private float _lastRankFixTime;

        private void EnforceMinimumTwoRanksAndAntiWrap(Formation form, float now)
        {
            if (form == null || !form.IsAIControlled || form.CountOfUnits < 10 || (now - _lastRankFixTime) < 2.5f)
            {
                return;
            }

            // NEVER reshuffle formation width mid-melee (reshuffling slots during clash causes sideways scissor crossing!)
            if (_clashAnchored || (now - FormationState.GetLastFormationMeleeContactTime(form)) <= 5.0f)
            {
                return;
            }

            ArrangementOrder.ArrangementOrderEnum arr = form.ArrangementOrder.OrderEnum;
            if (arr != ArrangementOrder.ArrangementOrderEnum.ShieldWall && arr != ArrangementOrder.ArrangementOrderEnum.Line)
            {
                return;
            }

            float maxTwoRankWidth = Math.Max(form.MinimumWidth, form.MaximumWidth * 0.48f);
            LineFormation line = form.Arrangement as LineFormation;
            bool tooThin = (line != null && line.RankCount < 2) || (form.Width > maxTwoRankWidth + 1.5f);

            if (tooThin)
            {
                form.SetFormOrder(FormOrder.FormOrderCustom(maxTwoRankWidth), true);
                _lastRankFixTime = now;
                return;
            }

            // Widen deep narrow cubes/blobs (> 4 ranks) into a proper 3-4 rank Shield Wall!
            bool isAdvantaged = FormationAdvantageSystem.IsAdvantaged(form);
            if (line != null &&
                form.CountOfUnits >= 30 &&
                ((isAdvantaged && line.RankCount > 2) || line.RankCount > 4))
            {
                float desiredLineWidth = isAdvantaged
                    ? maxTwoRankWidth
                    : Clamp(form.MaximumWidth * 0.30f, form.MinimumWidth, maxTwoRankWidth);
                if (desiredLineWidth > form.Width + 2.5f)
                {
                    form.SetFormOrder(FormOrder.FormOrderCustom(desiredLineWidth), true);
                    _lastRankFixTime = now;
                    return;
                }
            }

            // Anti-Wrap Width Brace: if an enemy infantry mob is recklessly Charging toward us within 45m,
            // smoothly widen our wall (always staying >= 2 ranks deep!) so they cannot wrap around both flanks!
            if (EnableAntiWrapWidthBrace)
            {
                Formation enemy = FindPrimaryEnemyFormation(form);
                if (enemy != null &&
                    enemy.CountOfUnits >= 10 &&
                    enemy.QuerySystem != null &&
                    enemy.QuerySystem.IsInfantryFormation &&
                    FormationState.IsFormationCharging(enemy))
                {
                    float distSq = form.CachedAveragePosition.DistanceSquared(enemy.CachedAveragePosition);
                    if (distSq <= 45.0f * 45.0f)
                    {
                        float desiredWidth = Clamp(enemy.Width * 0.95f, form.MinimumWidth, maxTwoRankWidth);
                        if (desiredWidth > form.Width + 3.0f)
                        {
                            form.SetFormOrder(FormOrder.FormOrderCustom(desiredWidth), true);
                            _lastRankFixTime = now;
                        }
                    }
                }
            }
        }

        protected override void CalculateCurrentOrder()
        {
            if (Formation == null || Formation.QuerySystem == null || Mission.Current == null || Mission.Current.Scene == null)
            {
                CurrentOrder = MovementOrder.MovementOrderStop;
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtEnemy;
                return;
            }

            if (InfantryRoleFormationFeature.IsRoleFormation(Formation))
            {
                CalculateRoleFormationOrder();
                return;
            }

            float now = Mission.Current.CurrentTime;
            Formation target = FindPrimaryEnemyFormation(Formation);
            if (target == null || target.CountOfUnits == 0)
            {
                CurrentOrder = MovementOrder.MovementOrderStop;
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtEnemy;
                _isHoldingShieldWall = false;
                return;
            }

            Vec2 myCenter = Formation.CachedAveragePosition;
            Vec2 enemyCenter = target.CachedAveragePosition;
            Vec2 toEnemy = enemyCenter - myCenter;
            float centerDist = toEnemy.Length;
            Vec2 dirToEnemy = centerDist > 0.01f ? (toEnemy / centerDist) : Formation.Direction;
            if (dirToEnemy.LengthSquared < 0.001f)
            {
                dirToEnemy = new Vec2(0f, 1f);
            }
            dirToEnemy.Normalize();

            float myHalfDepth = Clamp(Formation.Depth * 0.5f, 0.8f, 6.0f);
            float enemyHalfExtent = ComputeDirectionalHalfExtent(target, dirToEnemy);
            float edgeGap = Math.Max(0f, centerDist - myHalfDepth - enemyHalfExtent);

            // Brace immediately if cavalry is charging directly into our front
            if (Formation.QuerySystem.IsUnderCavalryChargeFromFront && edgeGap > 6.0f)
            {
                _isHoldingShieldWall = true;
                WorldPosition bracePos = MakeSafeWorldPosition(Mission.Current.Scene, myCenter, Formation);
                CurrentOrder = MovementOrder.MovementOrderMove(bracePos);
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                return;
            }

            float combatGap = CombatSpacingFeature.GetCachedFormationCombatGap(Formation);
            if (!EnableCombatSpacing)
            {
                combatGap = 1.15f;
            }

            bool underMissileThreat = FormationState.IsFormationUnderMissileThreat(Formation, now) ||
                                      Formation.QuerySystem.IsUnderRangedAttack ||
                                      Formation.QuerySystem.HasRecentlyTakenRangedDamage ||
                                      IsEnemyRangedWithin(Formation, ShieldWallRangedTriggerDist);
            bool withinInfantryTrigger = edgeGap <= ShieldWallInfantryTriggerDist;

            // SMART SCENARIO: ArcherVolleyDuel -> Screen allied archers BEFORE infantry auto-skirmish
            // so throwable-carrying infantry don't wander forward alone and leave archers exposed!
            if (_state != WallState.TacticalWithdraw &&
                TryApplyArcherScreenOrder(target, myCenter, dirToEnemy, edgeGap, centerDist))
            {
                return;
            }

            // =================================================================
            // INFANTRY AUTO-SKIRMISH (HOLD & THROW IN SHIELD WALL — 50% THRESHOLD!):
            // Requires >= 50% of sampled soldiers carrying throwables.
            // Keeps Shield Wall intact while throwing (ZERO flip-flop to Line!).
            // Immediately turns OFF on: <50% throwers, enemy Charging <= 22m, edgeGap <= 10m,
            // actual melee engagement, or 5.0s zero-throw timeout (breaks Inf-vs-Inf deadlock!).
            // Remaining throwers can STILL throw inside Shield Wall afterward!
            // =================================================================
            if (FormationState.IsFormationSkirmishing(Formation))
            {
                int skWithAmmo, skSampled, skTotalAmmo;
                CountThrownAmmo(Formation, out skWithAmmo, out skSampled, out skTotalAmmo);
                bool hasRemaining = skSampled > 0 && skWithAmmo > 0 && (skWithAmmo * 100 >= skSampled * 50);
                bool enemyChargingClose = FormationState.IsFormationCharging(target) && edgeGap <= 22.0f;
                if (!hasRemaining || enemyChargingClose || edgeGap <= 10.0f || FormationState.IsFormationEngagedInMelee(Formation, now))
                {
                    _skirmishActiveSince = -999f;
                    _skirmishLastAmmoCount = -1;
                    FormationState.SetFormationSkirmishing(Formation, false);
                }
                else
                {
                    float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(Formation);
                    // Break Infantry-vs-Infantry Skirmish deadlock: Attacker or advantaged side closes to 0.75 * throwRange
                    if (FormationState.IsFormationSkirmishing(target) &&
                        FormationAdvantageSystem.ShouldPressSkirmishDeadlock(Formation))
                    {
                        throwRange *= 0.75f;
                    }

                    if (edgeGap > throwRange)
                    {
                        _skirmishActiveSince = -999f;
                        _holdPos = WorldPosition.Invalid;
                        _isHoldingShieldWall = underMissileThreat || withinInfantryTrigger;
                        Vec2 approachFacing = ComputeAcyclicWallFacing(Formation, target, dirToEnemy, centerDist);
                        float legDist = 24.0f;
                        Vec2 engageCenter = ComputeEngagementCenter(enemyCenter, approachFacing, enemyHalfExtent, myHalfDepth, combatGap);
                        float distToEngage = myCenter.Distance(engageCenter);
                        Vec2 stepTarget2D = distToEngage > legDist ? (myCenter + dirToEnemy * legDist) : engageCenter;
                        WorldPosition stepWp = MakeSafeWorldPosition(Mission.Current.Scene, stepTarget2D, Formation);
                        CurrentOrder = MovementOrder.MovementOrderMove(stepWp);
                        CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                        return;
                    }

                    bool justEnteredBand = _skirmishActiveSince < 0f;
                    if (justEnteredBand || skTotalAmmo < _skirmishLastAmmoCount || Formation.QuerySystem.MakingRangedAttackRatio > 0.005f)
                    {
                        _skirmishActiveSince = now;
                        _skirmishLastAmmoCount = skTotalAmmo;
                    }

                    if ((now - _skirmishActiveSince) >= 5.0f)
                    {
                        _skirmishActiveSince = -999f;
                        _skirmishLastAmmoCount = -1;
                        FormationState.SetFormationSkirmishing(Formation, false);
                    }
                    else
                    {
                        // STAY IN SHIELD WALL while throwing — never flip-flop to Line!
                        _isHoldingShieldWall = underMissileThreat || withinInfantryTrigger || edgeGap <= 35.0f;
                        Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                        ReleaseShieldForThrowers(Formation);

                        if (justEnteredBand)
                        {
                            _holdPos = WorldPosition.Invalid;
                        }
                        WorldPosition holdWp = GetOrCreateHoldPosition(myCenter);
                        CurrentOrder = MovementOrder.MovementOrderMove(holdWp);
                        CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                        return;
                    }
                }

            }

            // =================================================================
            // ACTIVE ORDERLY TACTICAL WITHDRAWAL (runs BEFORE melee anchor lock!)
            // Pulls back ~16-20m in Shield Wall to safer/higher ground or nearby allies.
            // Strictly capped by duration, distance, cooldown, and max count per battle.
            // =================================================================
            if (_state == WallState.TacticalWithdraw)
            {
                _isHoldingShieldWall = true;
                FormationState.SetFormationWithdrawing(Formation, true);

                bool timedOut = (now - _withdrawStartTime) >= WithdrawMaxDurationSeconds;
                bool invalidTarget = !_withdrawTargetPos.IsValid;
                bool arrived = !invalidTarget && myCenter.DistanceSquared(_withdrawTargetPos.AsVec2) <= 12.25f;

                if (timedOut || invalidTarget || arrived)
                {
                    _lastWithdrawEndTime = now;
                    FormationState.SetFormationWithdrawing(Formation, false);
                    TransitionTo(WallState.Reform, now, myCenter);
                }
                else
                {
                    CurrentOrder = MovementOrder.MovementOrderMove(_withdrawTargetPos);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                    return;
                }
            }

            // =================================================================
            // MELEE ANCHOR LOCK (ELIMINATES SCISSOR-BLADE "X" CROSSING & 3.4m STARE-DOWN!):
            // Only anchor once melee hits have ACTUALLY landed (recentMeleeHit) AND soldiers are within 1.65m!
            // Unlocks cleanly when contact drops for >= 1.5s or gap widens past combatGap + 1.2m.
            // =================================================================
            bool recentMeleeHit = (now - FormationState.GetLastFormationMeleeContactTime(Formation)) <= 2.5f;
            bool hasPhysicalMeleeContact = recentMeleeHit && HasActiveFrontlineContact(Formation, 1.65f);
            if (hasPhysicalMeleeContact)
            {
                _clashAnchorLastContactTime = now;
                if (!_clashAnchored)
                {
                    _clashAnchored = true;
                    _state = WallState.EngageLine;
                    _isHoldingShieldWall = true;
                    _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, myCenter, Formation);
                    if (!_lastCommittedFacing.IsValid)
                    {
                        Vec2 curDir = Formation.Direction;
                        _lastCommittedFacing = (curDir.IsValid && curDir.LengthSquared > 0.01f) ? curDir.Normalized() : dirToEnemy;
                    }
                }
            }
            else if (_clashAnchored)
            {
                float sinceContact = now - _clashAnchorLastContactTime;
                if (sinceContact >= 1.5f || edgeGap > combatGap + 1.2f)
                {
                    _clashAnchored = false;
                }
            }

            // TACTICAL WITHDRAWAL RED-FLAG CHECK (kill-trade bleed or flanked + losing trades)
            if ((_clashAnchored || edgeGap <= 10.0f) &&
                EnableTacticalWithdrawal &&
                Formation.CountOfUnits >= 12 &&
                _withdrawCount < MaxWithdrawalsPerBattle &&
                (now - _lastWithdrawEndTime) >= WithdrawCooldownSeconds)
            {
                int recentKills;
                int recentLosses;
                FormationState.GetFormationRecentKillLoss(Formation, now, 15.0f, out recentKills, out recentLosses);

                Vec2 wallRefFacing = _lastCommittedFacing.IsValid
                    ? _lastCommittedFacing
                    : (Formation.Direction.LengthSquared > 0.01f ? Formation.Direction.Normalized() : dirToEnemy);
                bool isFlanked = IsBeingFlanked(Formation, myCenter, wallRefFacing);

                bool flankedRedFlag = isFlanked && recentLosses >= 8 && recentLosses >= Math.Max(1, recentKills) * 2.0f;
                bool bleedRedFlag = recentLosses >= 12 && recentLosses >= Math.Max(1, recentKills) * 2.5f;

                if (flankedRedFlag || bleedRedFlag)
                {
                    WorldPosition withdrawPos = PickSafeWithdrawPosition(Mission.Current.Scene, Formation, myCenter, dirToEnemy);
                    if (withdrawPos.IsValid && withdrawPos.AsVec2.DistanceSquared(myCenter) >= 64.0f)
                    {
                        _clashAnchored = false;
                        _withdrawCount++;
                        _withdrawStartTime = now;
                        _withdrawTargetPos = withdrawPos;
                        _state = WallState.TacticalWithdraw;
                        _isHoldingShieldWall = true;
                        FormationState.SetFormationWithdrawing(Formation, true);
                        CurrentOrder = MovementOrder.MovementOrderMove(_withdrawTargetPos);
                        CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                        return;
                    }
                }
            }

            // (Tactical withdrawal above runs before EngageLine; _clashAnchored now freezes FACING ONLY —
            //  never dead-freezes forward movement while the rest of the wall is still 2-3m away!)

            // =================================================================
            // MAIN REGIMENT DYNAMIC BEHAVIOR (ALWAYS TRACKS PLAYER MANEUVERS!)
            // =================================================================
            // Reset volley completion if enemy disengaged far and we still have plenty of thrown ammo
            if (_volleyCompleted && edgeGap > 48.0f)
            {
                int wAmmo, samp;
                CountThrownAmmo(Formation, out wAmmo, out samp);
                if (samp > 0 && wAmmo * 100 >= samp * 25)
                {
                    _volleyCompleted = false;
                }
            }

            // --- STATE 1: JAVELIN VOLLEY (ONLY REAL TARGET + CLEAR 3D LOS + EFFECTIVE RANGE) ---
            if (_state == WallState.JavelinVolley)
            {
                int withAmmo, sampled, totalAmmo;
                CountThrownAmmo(Formation, out withAmmo, out sampled, out totalAmmo);
                bool hasAmmo = sampled > 0 && (withAmmo * 100 >= sampled * 4);

                bool activelyThrowing = Formation.QuerySystem.MakingRangedAttackRatio > 0.005f || totalAmmo < _volleyLastAmmoCount;
                if (activelyThrowing)
                {
                    _volleyLastActiveTime = now;
                    _volleyLastAmmoCount = totalAmmo;
                }

                bool inactiveTooLong = (now - _volleyLastActiveTime) >= VolleyInactivityTimeout;
                bool hasLos = HasTerrainLineOfSight(Mission.Current.Scene, myCenter, enemyCenter);

                if (edgeGap <= VolleyAbortCloseEdge)
                {
                    _volleyCompleted = true;
                    TransitionTo(WallState.EngageLine, now, myCenter);
                }
                else if (!hasAmmo || inactiveTooLong || edgeGap > VolleyAbortFarEdge || !hasLos || !IsSignificantTarget(target))
                {
                    _volleyCompleted = true;
                    TransitionTo(WallState.Reform, now, myCenter);
                }
                else
                {
                    _isHoldingShieldWall = true;
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    ReleaseShieldForThrowers(Formation);
                    WorldPosition hold = GetOrCreateHoldPosition(myCenter);
                    CurrentOrder = MovementOrder.MovementOrderMove(hold);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                    return;
                }
            }

            // --- CHECK ENTRY INTO JAVELIN VOLLEY FROM APPROACH OR ENGAGE LINE ---
            if (!EnableInfantryAutoSkirmish &&
                (_state == WallState.Approach || _state == WallState.EngageLine) &&
                !_clashAnchored &&
                !_volleyCompleted &&
                IsSignificantTarget(target) &&
                edgeGap >= VolleyEnterEdgeMin &&
                edgeGap <= CombatSpacingFeature.GetCachedFormationThrowRange(Formation))
            {
                int withAmmo, sampled, totalAmmo;
                CountThrownAmmo(Formation, out withAmmo, out sampled, out totalAmmo);
                bool enoughAmmo = sampled > 0 && (withAmmo * 100 >= sampled * 8);

                if (enoughAmmo && HasTerrainLineOfSight(Mission.Current.Scene, myCenter, enemyCenter))
                {
                    TransitionTo(WallState.JavelinVolley, now, myCenter);
                    _volleyLastActiveTime = now;
                    _volleyLastAmmoCount = totalAmmo;
                    _isHoldingShieldWall = true;
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    ReleaseShieldForThrowers(Formation);
                    WorldPosition hold = GetOrCreateHoldPosition(myCenter);
                    CurrentOrder = MovementOrder.MovementOrderMove(hold);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                    return;
                }
            }

            // --- STATE 2: BRIEF REFORM BEFORE CONTACT ---
            if (_state == WallState.Reform)
            {
                _isHoldingShieldWall = true;
                float deviation = Formation.CachedFormationIntegrityData.DeviationOfPositionsExcludeFarAgents;
                bool settled = edgeGap <= 10.0f || edgeGap > 34.0f || deviation <= 2.8f || (now - _stateStartTime) >= MaxReformWaitSeconds;

                if (!settled)
                {
                    WorldPosition hold = GetOrCreateHoldPosition(myCenter);
                    CurrentOrder = MovementOrder.MovementOrderMove(hold);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                    return;
                }

                TransitionTo(WallState.EngageLine, now, myCenter);
            }

            // --- STATE 3: APPROACH (COHESIVE LEGS WHEN FAR) ---
            if (_state == WallState.Approach)
            {
                _isHoldingShieldWall = underMissileThreat || withinInfantryTrigger;
                Vec2 approachFacing = ComputeAcyclicWallFacing(Formation, target, dirToEnemy, centerDist);

                if (edgeGap <= 28.0f)
                {
                    float deviation = Formation.CachedFormationIntegrityData.DeviationOfPositionsExcludeFarAgents;
                    if (edgeGap > 12.0f && deviation > 3.4f)
                    {
                        TransitionTo(WallState.Reform, now, myCenter);
                        _isHoldingShieldWall = true;
                        WorldPosition hold = GetOrCreateHoldPosition(myCenter);
                        CurrentOrder = MovementOrder.MovementOrderMove(hold);
                        CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(approachFacing);
                        return;
                    }
                    TransitionTo(WallState.EngageLine, now, myCenter);
                }
                else
                {
                    float deviation = Formation.CachedFormationIntegrityData.DeviationOfPositionsExcludeFarAgents;
                    float legDist = deviation > 4.5f ? 10.0f : 26.0f;
                    Vec2 engageCenter = ComputeEngagementCenter(enemyCenter, approachFacing, enemyHalfExtent, myHalfDepth, combatGap);
                    float distToEngage = myCenter.Distance(engageCenter);
                    Vec2 stepTarget2D = distToEngage > legDist ? (myCenter + dirToEnemy * legDist) : engageCenter;

                    WorldPosition stepWp = MakeSafeWorldPosition(Mission.Current.Scene, stepTarget2D, Formation);
                    CurrentOrder = MovementOrder.MovementOrderMove(stepWp);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(approachFacing);
                    return;
                }
            }

            // --- STATE 4: ENGAGE LINE (LIVE DYNAMIC TRACKING, STOPS AT WEAPON REACH IN FRONT OF ENEMY!) ---
            _isHoldingShieldWall = underMissileThreat || withinInfantryTrigger || edgeGap <= 35.0f;

            // If enemy retreated far (> 32m), switch back to Approach so we march smoothly in cohesive legs after them!
            if (edgeGap > 32.0f)
            {
                TransitionTo(WallState.Approach, now, myCenter);
                Vec2 stepTarget2D = myCenter + dirToEnemy * 24.0f;
                WorldPosition stepWp = MakeSafeWorldPosition(Mission.Current.Scene, stepTarget2D, Formation);
                CurrentOrder = MovementOrder.MovementOrderMove(stepWp);
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(dirToEnemy);
                return;
            }

            // ACYCLIC PARALLEL WALL ALIGNMENT (ZERO MUTUAL-ROTATION "X" CROSSING!):
            // Only the subordinate/smaller/AI wall snaps parallel to the larger/player anchor wall,
            // preventing two walls from chasing each other's facing into an X!
            // While _clashAnchored, freeze wallFacing completely so contact never rotates the line into an X,
            // while still allowing the wall to creep forward until the entire front rank connects!
            Vec2 wallFacing = (_clashAnchored && _lastCommittedFacing.IsValid)
                ? _lastCommittedFacing
                : ComputeAcyclicWallFacing(Formation, target, dirToEnemy, centerDist);

            // WING-AWARE CORRIDOR FRONT PROJECTION (Left, Center, Right — ANTI-WING KISSING!):
            // Measures enemy gap across Center plus Left/Right wings (when Width >= 10m) and returns the minimum gap
            // so one wing never kisses/overlaps while the other stays far away.
            float leftGap, rightGap;
            float trueFrontGap = MeasureWingAwareFrontGap(Formation, target, myCenter, enemyCenter, wallFacing, out leftGap, out rightGap);
            if (!_clashAnchored && trueFrontGap > combatGap * 0.5f && trueFrontGap <= 18.0f)
            {
                float wingDiff = Math.Abs(leftGap - rightGap);
                if (wingDiff > 1.2f)
                {
                    Vec2 wRight = wallFacing.RightVec();
                    if (wRight.LengthSquared > 0.001f)
                    {
                        wRight.Normalize();
                        float tiltAngle = Clamp((wingDiff - 1.0f) * 0.04f, 0f, 0.14f);
                        // Rotate facing so the farther wing swings forward toward the enemy and the closer wing eases back
                        // (verified against Vec2.RightVec() = (y, -x): tilting facing toward +wRight pushes -wRight/left forward!)
                        Vec2 tiltDir = leftGap > rightGap ? wRight : (-wRight);
                        wallFacing = (wallFacing + tiltDir * tiltAngle).Normalized();
                    }
                }
            }

            Vec2 wallRight = wallFacing.RightVec();
            if (wallRight.LengthSquared > 0.001f)
            {
                wallRight.Normalize();
            }
            float lateralOffset = Vec2.DotProduct(enemyCenter - myCenter, wallRight);
            bool centerAligned = Math.Abs(lateralOffset) <= 1.2f;

            // Detect if the opposing formation is genuinely backing away (e.g. FallBack baiting or kiting)
            float enemyAwaySpeed = Vec2.DotProduct(target.CachedCurrentVelocity, wallFacing);
            bool atClearDisadvantage = EnableDisadvantageAntiBait &&
                                       FormationAdvantageSystem.IsClearlyDisadvantaged(Formation);
            bool takingActualMissileFire = FormationState.IsFormationUnderMissileThreat(Formation, now) ||
                                           Formation.QuerySystem.HasRecentlyTakenRangedDamage;

            // OUTNUMBERED / WEAKER AI ANTI-BAIT DISCIPLINE:
            // If we are at a clear power disadvantage (< 0.80x enemy power) and the superior enemy uses FallBack
            // to lure us forward, DO NOT blindly chase the bait! Hold ground in braced Shield Wall (unless forced by arrows).
            // Ratios from 0.80 to 1.00 are cautious/near parity, not a clear disadvantage; keep pressing.
            if (atClearDisadvantage && !takingActualMissileFire && enemyAwaySpeed > 0.35f && trueFrontGap >= 1.2f && trueFrontGap <= 30.0f)
            {
                _isHoldingShieldWall = true;
                if (!_lastCommittedMovePos.IsValid || _lastCommittedMovePos.AsVec2.DistanceSquared(myCenter) > 4.0f)
                {
                    _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, myCenter, Formation);
                }
                CurrentOrder = MovementOrder.MovementOrderMove(_lastCommittedMovePos);
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(wallFacing);
                return;
            }

            bool enemyBackingUp = !atClearDisadvantage && enemyAwaySpeed > 0.45f && trueFrontGap > combatGap;

            Vec2 relVel = target.CachedCurrentVelocity - Formation.CachedCurrentVelocity;
            float closingSpeed = Math.Max(0f, -Vec2.DotProduct(relVel, wallFacing));
            float brakeMargin = enemyBackingUp ? 0f : Clamp(closingSpeed * 0.16f, 0f, 0.45f);

            // SELF-CORRECTING ANTI-STALEMATE PRESSURE (fixes short-weapon vs long-spear deadlocks!):
            // Tracks when THIS formation actually LANDED melee hits (NOT when enemy long spears poked us!).
            // If standing face-to-face without landing a hit, press sooner when equal or stronger
            // so short-weapon soldiers close the gap and fight back.
            float effectiveCombatGap = combatGap;
            if (_engageHoldStartTime > 0f && trueFrontGap <= combatGap + 2.0f)
            {
                float lastAttack = FormationState.GetLastFormationMeleeAttackTime(Formation);
                float drySeconds = now - Math.Max(_engageHoldStartTime, lastAttack);
                float stalemateDelay = FormationAdvantageSystem.GetNoHitAdvanceDelay(Formation);
                if (drySeconds >= stalemateDelay)
                {
                    effectiveCombatGap = 0.35f;
                }
            }

            // Hysteresis gate:
            //  - Stand your ground (NEVER give in / backpedal) while trueFrontGap <= effectiveCombatGap + 0.15m (and enemy isn't retreating)
            //  - Advance forward cleanly whenever space opens up, enemy backs away, or anti-stalemate closes the gap
            float pushThreshold = effectiveCombatGap + Math.Max(0.15f, brakeMargin);
            if (!enemyBackingUp && trueFrontGap <= pushThreshold && centerAligned)
            {
                bool justEnteredHold = _engageHoldStartTime < 0f;
                if (justEnteredHold)
                {
                    _engageHoldStartTime = now;
                }
                // Hold current ground firmly — NEVER give in / ratchet backward on small pushback or casualties!
                if (!_lastCommittedMovePos.IsValid)
                {
                    _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, myCenter, Formation);
                }
                else
                {
                    float committedAhead = Vec2.DotProduct(_lastCommittedMovePos.AsVec2 - myCenter, wallFacing);
                    if ((justEnteredHold && committedAhead > 0.35f) || committedAhead > 2.2f)
                    {
                        _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, myCenter, Formation);
                    }
                }
                CurrentOrder = MovementOrder.MovementOrderMove(_lastCommittedMovePos);
                // When blades are locked in active clash with Organic Wave ON, freeze rigid rectangle rotation
                // so wings naturally curve/wave around contact instead of twisting the whole line into an X!
                bool inActiveClash = EnableOrganicWaveFrontline &&
                                     (now - FormationState.GetLastFormationMeleeContactTime(Formation)) <= 4.0f;
                if (inActiveClash && _lastCommittedFacing.IsValid)
                {
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(_lastCommittedFacing);
                }
                else
                {
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(wallFacing);
                }
                return;
            }

            // Real open space exists ahead, enemy backing up, or anti-stalemate closing -> advance cleanly along wallFacing!
            float pursuitLead = enemyBackingUp ? Math.Min(4.5f, enemyAwaySpeed * 1.4f + 1.0f) : 0f;
            float advanceStep = Math.Max(0.45f, (trueFrontGap - effectiveCombatGap) + pursuitLead);
            if (trueFrontGap <= 5.0f && !enemyBackingUp)
            {
                advanceStep = Math.Min(1.2f, advanceStep);
            }
            float lateralStep = Clamp(lateralOffset, -1.2f, 1.2f);
            if (!centerAligned && trueFrontGap <= pushThreshold)
            {
                advanceStep = 0f;
            }
            Vec2 finalEngage2D = myCenter + wallFacing * advanceStep + wallRight * lateralStep;
            bool isStalematePush = effectiveCombatGap < combatGap - 0.05f;
            if (isStalematePush || enemyBackingUp || !centerAligned)
            {
                // Bypass the deadband so anti-stalemate, pursuit, and lateral line alignment respond immediately.
                _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, finalEngage2D, Formation);
                CurrentOrder = MovementOrder.MovementOrderMove(_lastCommittedMovePos);
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(wallFacing);
            }
            else
            {
                _engageHoldStartTime = -999f;
                CommitMoveWithDeadband(finalEngage2D, wallFacing);
            }
        }

        private void CalculateRoleFormationOrder()
        {
            float now = Mission.Current.CurrentTime;
            InfantryFormationRole role = InfantryRoleFormationFeature.GetRole(Formation);
            Formation anchor = InfantryRoleFormationFeature.GetAnchor(Formation);
            Formation enemy = FindPrimaryEnemyFormation(Formation);
            if (enemy == null || enemy.CountOfUnits <= 0)
            {
                CurrentOrder = MovementOrder.MovementOrderStop;
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtEnemy;
                _isHoldingShieldWall = role == InfantryFormationRole.Flanker;
                return;
            }

            Vec2 myCenter = Formation.CachedAveragePosition;
            Vec2 enemyCenter = enemy.CachedAveragePosition;
            Vec2 toEnemy = enemyCenter - myCenter;
            float distance = toEnemy.Length;
            Vec2 direction = distance > 0.01f ? toEnemy / distance : Formation.Direction;
            if (direction.LengthSquared < 0.001f)
            {
                direction = new Vec2(0f, 1f);
            }
            direction.Normalize();

            float combatGap = EnableCombatSpacing
                ? CombatSpacingFeature.GetCachedFormationCombatGap(Formation)
                : 1.15f;
            float myHalfDepth = Clamp(Formation.Depth * 0.5f, 0.8f, 6.0f);
            float enemyHalfExtent = ComputeDirectionalHalfExtent(enemy, direction);
            float edgeGap = Math.Max(0f, distance - myHalfDepth - enemyHalfExtent);
            bool underMissileThreat = FormationState.IsFormationUnderMissileThreat(Formation, now) ||
                                      Formation.QuerySystem.IsUnderRangedAttack ||
                                      Formation.QuerySystem.HasRecentlyTakenRangedDamage;

            if (anchor == null || anchor.CountOfUnits == 0 ||
                FormationAdvantageSystem.GetRoleAllocationPowerRatio(Mission.Current, anchor) < FormationAdvantageSystem.AdvantageThreshold ||
                FormationState.IsFormationWithdrawing(anchor))
            {
                Vec2 anchorCenter = anchor != null && anchor.CountOfUnits > 0 ? anchor.CachedAveragePosition : myCenter;
                Vec2 anchorToEnemy = enemyCenter - anchorCenter;
                Vec2 anchorDirection = anchorToEnemy.LengthSquared > 0.01f ? anchorToEnemy.Normalized() : direction;
                Vec2 anchorRight = anchorDirection.RightVec();
                int safeSide = InfantryRoleFormationFeature.GetSideSign(Formation);
                float regroupOffset = anchor != null
                    ? Math.Max(5f, anchor.Width * 0.5f + Formation.Width * 0.5f + 2.0f)
                    : 5f;
                Vec2 regroupPosition = anchorCenter + anchorRight * (safeSide * regroupOffset) - anchorDirection * 2.0f;
                _state = WallState.EngageLine;
                _isHoldingShieldWall = role == InfantryFormationRole.Flanker || underMissileThreat;
                CommitMoveWithDeadband(regroupPosition, anchorDirection);
                return;
            }

            if (role == InfantryFormationRole.Skirmisher)
            {
                ReleaseShieldForThrowers(Formation);
                _isHoldingShieldWall = false;

                if (!BehaviorSolidWallInfantry.HasAnyThrownAmmoRemaining(Formation))
                {
                    Vec2 anchorCenter = anchor.CachedAveragePosition;
                    Vec2 regroupDirection = (enemyCenter - anchorCenter).LengthSquared > 0.01f
                        ? (enemyCenter - anchorCenter).Normalized()
                        : direction;
                    Vec2 regroupSide = regroupDirection.RightVec();
                    Vec2 regroupPosition = anchorCenter +
                                           regroupSide * (InfantryRoleFormationFeature.GetSideSign(Formation) *
                                                          Math.Max(5f, anchor.Width * 0.5f + Formation.Width * 0.5f)) -
                                           regroupDirection * 2.0f;
                    _state = WallState.EngageLine;
                    CommitMoveWithDeadband(regroupPosition, regroupDirection);
                    return;
                }

                Vec2 enemyForward = enemy.Direction;
                if (!enemyForward.IsValid || enemyForward.LengthSquared < 0.01f)
                {
                    enemyForward = direction;
                }
                else
                {
                    enemyForward.Normalize();
                }

                Vec2 enemyRight = enemyForward.RightVec();
                int sideSign = InfantryRoleFormationFeature.GetSideSign(Formation);
                float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(Formation);
                float enemySideOffset = enemy.Width * 0.5f + myHalfDepth + Math.Max(4f, throwRange * 0.90f);
                Vec2 skirmishPosition = enemyCenter +
                                        enemyRight * (sideSign * enemySideOffset) -
                                        enemyForward * Math.Max(1f, enemy.Depth * 0.20f);

                float safeThreatGap = Math.Max(12f, throwRange * 0.70f);
                Formation nearbyThreat = FindNearestEnemyFormation(Formation, Math.Max(40f, safeThreatGap + 25f));
                if (nearbyThreat != null)
                {
                    Vec2 threatDirection = nearbyThreat.CachedAveragePosition - myCenter;
                    float threatDistance = threatDirection.Length;
                    if (threatDistance > 0.01f)
                    {
                        threatDirection /= threatDistance;
                    }
                    else
                    {
                        threatDirection = direction;
                    }
                    float threatGap = Math.Max(0f, threatDistance - myHalfDepth -
                        ComputeDirectionalHalfExtent(nearbyThreat, threatDirection));
                    if (threatGap <= safeThreatGap)
                    {
                        Formation.SetFiringOrder(FiringOrder.FiringOrderHoldYourFire);
                        Vec2 anchorCenter = anchor.CachedAveragePosition;
                        Vec2 anchorDirection = (enemyCenter - anchorCenter).LengthSquared > 0.01f
                            ? (enemyCenter - anchorCenter).Normalized()
                            : direction;
                        Vec2 retreatPosition = anchorCenter - anchorDirection *
                            (anchor.Depth * 0.5f + Formation.Depth * 0.5f + 6.0f);
                        _state = WallState.Approach;
                        CommitMoveWithDeadband(retreatPosition, (nearbyThreat.CachedAveragePosition - retreatPosition).Normalized());
                        return;
                    }
                }

                float rangeGap = Math.Max(0f, myCenter.Distance(enemyCenter) - myHalfDepth - enemyHalfExtent);
                if (rangeGap > throwRange * 0.85f)
                {
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    _state = WallState.Approach;
                    CommitMoveWithDeadband(skirmishPosition, (enemyCenter - skirmishPosition).Normalized());
                }
                else
                {
                    Formation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    _state = WallState.JavelinVolley;
                    WorldPosition holdPosition = MakeSafeWorldPosition(Mission.Current.Scene, skirmishPosition, Formation);
                    CurrentOrder = MovementOrder.MovementOrderMove(holdPosition);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection((enemyCenter - myCenter).Normalized());
                }
                return;
            }

            Formation enemyAnchor = FindEnemyAnchorFormation(anchor);
            if (enemyAnchor == null || !HasActiveFrontlineContactBetween(anchor, enemyAnchor, 3.4f))
            {
                Vec2 anchorCenter = anchor.CachedAveragePosition;
                Vec2 anchorDirection = enemyAnchor != null
                    ? enemyAnchor.CachedAveragePosition - anchorCenter
                    : enemyCenter - anchorCenter;
                if (anchorDirection.LengthSquared > 0.01f)
                {
                    anchorDirection.Normalize();
                }
                else
                {
                    anchorDirection = direction;
                }

                Vec2 anchorRight = anchorDirection.RightVec();
                float wingOffset = anchor.Width * 0.5f + Formation.Width * 0.5f + Math.Max(2f, combatGap);
                Vec2 wingPosition = anchorCenter +
                                    anchorRight * (InfantryRoleFormationFeature.GetSideSign(Formation) * wingOffset) -
                                    anchorDirection * Math.Max(1f, anchor.Depth * 0.15f);
                _state = WallState.EngageLine;
                _isHoldingShieldWall = true;
                CommitMoveWithDeadband(wingPosition, anchorDirection);
                return;
            }

            Formation flankTarget = FindDynamicFlankTarget(anchor, enemyAnchor);
            if (flankTarget == null)
            {
                flankTarget = enemyAnchor;
            }

            Vec2 flankEnemyCenter = flankTarget.CachedAveragePosition;
            Vec2 enemyDirection = flankTarget.Direction;
            Vec2 toTarget = flankEnemyCenter - anchor.CachedAveragePosition;
            if (!enemyDirection.IsValid || enemyDirection.LengthSquared < 0.01f)
            {
                enemyDirection = toTarget.LengthSquared > 0.01f ? toTarget.Normalized() : direction;
            }
            else
            {
                enemyDirection.Normalize();
            }

            Vec2 enemyRightDirection = enemyDirection.RightVec();
            Vec2 towardOurFlanker = myCenter - flankEnemyCenter;
            int flankSide = Vec2.DotProduct(towardOurFlanker, enemyRightDirection) >= 0f ? 1 : -1;
            float flankDistance = flankTarget.Width * 0.5f + Formation.Width * 0.5f + Math.Max(2f, combatGap);
            Vec2 flankPosition = flankEnemyCenter +
                                 enemyRightDirection * (flankSide * flankDistance) -
                                 enemyDirection * Math.Max(1f, flankTarget.Depth * 0.20f);
            float flankGap = Math.Max(0f, myCenter.Distance(flankEnemyCenter) - myHalfDepth -
                ComputeDirectionalHalfExtent(flankTarget, direction));

            _state = flankGap <= 18f ? WallState.EngageLine : WallState.Approach;
            _isHoldingShieldWall = underMissileThreat || flankGap <= 12f;
            Vec2 flankFacing = (flankEnemyCenter - flankPosition).LengthSquared > 0.01f
                ? (flankEnemyCenter - flankPosition).Normalized()
                : direction;
            CommitMoveWithDeadband(flankPosition, flankFacing);
        }

        private static Formation FindNearestEnemyFormation(Formation formation, float maxDistance)
        {
            if (formation == null || formation.Team == null || Mission.Current == null || Mission.Current.Teams == null)
            {
                return null;
            }

            Formation nearest = null;
            float nearestDistanceSquared = maxDistance * maxDistance;
            var teams = Mission.Current.Teams;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || !formation.Team.IsEnemyOf(team) || team.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var forms = team.FormationsIncludingEmpty;
                for (int i = 0; i < forms.Count; i++)
                {
                    Formation enemy = forms[i];
                    if (enemy == null || enemy.CountOfUnits == 0)
                    {
                        continue;
                    }

                    float distanceSquared = formation.CachedAveragePosition.DistanceSquared(enemy.CachedAveragePosition);
                    if (distanceSquared < nearestDistanceSquared)
                    {
                        nearestDistanceSquared = distanceSquared;
                        nearest = enemy;
                    }
                }
            }

            return nearest;
        }

        private static Formation FindDynamicFlankTarget(Formation anchor, Formation fallback)
        {
            if (anchor == null || anchor.Team == null || Mission.Current == null || Mission.Current.Teams == null)
            {
                return fallback;
            }

            Formation best = fallback;
            float bestScore = float.MaxValue;
            var teams = Mission.Current.Teams;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || !anchor.Team.IsEnemyOf(team) || team.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var forms = team.FormationsIncludingEmpty;
                for (int i = 0; i < forms.Count; i++)
                {
                    Formation candidate = forms[i];
                    if (candidate == null || candidate.CountOfUnits == 0 || candidate.QuerySystem == null)
                    {
                        continue;
                    }

                    float score = anchor.CachedAveragePosition.Distance(candidate.CachedAveragePosition);
                    if (candidate.QuerySystem.IsRangedFormation)
                    {
                        score -= 8f;
                    }
                    if (candidate.TargetFormation == anchor)
                    {
                        score -= 10f;
                    }

                    float nearestSupport = float.MaxValue;
                    var enemyForms = team.FormationsIncludingEmpty;
                    for (int j = 0; j < enemyForms.Count; j++)
                    {
                        Formation support = enemyForms[j];
                        if (support != null && support != candidate && support.CountOfUnits > 0 &&
                            support.QuerySystem != null && support.QuerySystem.IsInfantryFormation)
                        {
                            nearestSupport = Math.Min(nearestSupport,
                                candidate.CachedAveragePosition.Distance(support.CachedAveragePosition));
                        }
                    }
                    if (nearestSupport > 25f)
                    {
                        score -= 6f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }
            }

            return best;
        }

        private static Formation FindEnemyAnchorFormation(Formation anchor)
        {
            if (anchor == null || anchor.Team == null || Mission.Current == null || Mission.Current.Teams == null)
            {
                return null;
            }

            Formation registeredAnchor = null;
            Formation largestInfantry = null;
            float registeredDistance = float.MaxValue;
            float infantryDistance = float.MaxValue;
            var teams = Mission.Current.Teams;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || !anchor.Team.IsEnemyOf(team) || team.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var forms = team.FormationsIncludingEmpty;
                for (int i = 0; i < forms.Count; i++)
                {
                    Formation candidate = forms[i];
                    if (candidate == null || candidate.CountOfUnits < 5 || candidate.QuerySystem == null)
                    {
                        continue;
                    }

                    bool isRegisteredRole = InfantryRoleFormationFeature.IsRoleFormation(candidate);
                    if (isRegisteredRole && InfantryRoleFormationFeature.GetRole(candidate) != InfantryFormationRole.Anchor)
                    {
                        continue;
                    }

                    bool isInfantryAnchor = candidate.QuerySystem.IsInfantryFormation ||
                                            (isRegisteredRole &&
                                             InfantryRoleFormationFeature.GetRole(candidate) == InfantryFormationRole.Anchor);
                    if (!isInfantryAnchor)
                    {
                        continue;
                    }

                    float distance = anchor.CachedAveragePosition.Distance(candidate.CachedAveragePosition);
                    if (isRegisteredRole)
                    {
                        if (registeredAnchor == null || candidate.CountOfUnits > registeredAnchor.CountOfUnits ||
                            (candidate.CountOfUnits == registeredAnchor.CountOfUnits && distance < registeredDistance))
                        {
                            registeredAnchor = candidate;
                            registeredDistance = distance;
                        }
                    }
                    else if (largestInfantry == null || candidate.CountOfUnits > largestInfantry.CountOfUnits ||
                             (candidate.CountOfUnits == largestInfantry.CountOfUnits && distance < infantryDistance))
                    {
                        largestInfantry = candidate;
                        infantryDistance = distance;
                    }
                }
            }

            return registeredAnchor ?? largestInfantry;
        }

        private bool TryApplyArcherScreenOrder(Formation target, Vec2 myCenter, Vec2 dirToEnemy, float edgeGap, float centerDist)
        {
            SolidWallCohesionBehavior.ArcherScreenPhase phase = FormationState.GetTeamArcherPhase(Formation.Team);
            bool activePassOrVolley = phase == SolidWallCohesionBehavior.ArcherScreenPhase.PassThroughForward ||
                                      phase == SolidWallCohesionBehavior.ArcherScreenPhase.VolleyInFront ||
                                      phase == SolidWallCohesionBehavior.ArcherScreenPhase.PassThroughRetreat;

            if (activePassOrVolley && edgeGap > 18.0f && edgeGap <= 125.0f && !Formation.QuerySystem.IsUnderCavalryChargeFromFront)
            {
                Vec2 screenFacing = ComputeAcyclicWallFacing(Formation, target, dirToEnemy, centerDist);
                _isHoldingShieldWall = true;
                WorldPosition holdWp = GetOrCreateHoldPosition(myCenter);
                CurrentOrder = MovementOrder.MovementOrderMove(holdWp);
                CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(screenFacing);
                return true;
            }

            if (edgeGap <= 36.0f ||
                edgeGap > 135.0f ||
                FormationState.IsFormationCharging(target) ||
                !FormationState.ShouldInfantryScreenForArchers(Formation))
            {
                return false;
            }

            Formation bestArchers = null;
            int bestArcherCount = 0;
            if (Formation.Team != null && Formation.Team.FormationsIncludingEmpty != null)
            {
                var teamForms = Formation.Team.FormationsIncludingEmpty;
                for (int tf = 0; tf < teamForms.Count; tf++)
                {
                    Formation af = teamForms[tf];
                    if (af != null && af.CountOfUnits >= 5 && af.QuerySystem != null && af.QuerySystem.IsRangedFormation)
                    {
                        if (af.CountOfUnits > bestArcherCount)
                        {
                            bestArcherCount = af.CountOfUnits;
                            bestArchers = af;
                        }
                    }
                }
            }

            Vec2 approachFacing = ComputeAcyclicWallFacing(Formation, target, dirToEnemy, centerDist);
            _isHoldingShieldWall = true;
            Vec2 screenTarget = myCenter;
            if (bestArchers != null)
            {
                Vec2 archerCenter = bestArchers.CachedAveragePosition;
                float aheadOfArchers = Vec2.DotProduct(myCenter - archerCenter, dirToEnemy);
                if (aheadOfArchers < 14.0f)
                {
                    float stepForward = Math.Min(16.0f, 16.0f - aheadOfArchers);
                    screenTarget = myCenter + dirToEnemy * stepForward;
                    _holdPos = WorldPosition.Invalid;
                    WorldPosition screenWp = MakeSafeWorldPosition(Mission.Current.Scene, screenTarget, Formation);
                    CurrentOrder = MovementOrder.MovementOrderMove(screenWp);
                    CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(approachFacing);
                    return true;
                }
            }

            WorldPosition holdScreenWp = GetOrCreateHoldPosition(screenTarget);
            CurrentOrder = MovementOrder.MovementOrderMove(holdScreenWp);
            CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(approachFacing);
            return true;
        }

        internal static bool HasActiveFrontlineContact(Formation form, float contactRadius)
        {
            if (form == null || form.Team == null || Mission.Current == null)
            {
                return false;
            }

            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int sampled = 0;
            int inContact = 0;
            int step = Math.Max(1, units.Count / 20);
            MBList<Agent> buf = new MBList<Agent>();

            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount)
                {
                    continue;
                }

                sampled++;
                buf.Clear();
                Mission.Current.GetNearbyEnemyAgents(a.Position.AsVec2, contactRadius, form.Team, buf);
                for (int j = 0; j < buf.Count; j++)
                {
                    Agent en = buf[j];
                    if (en != null && en.IsActive() && en.IsHuman && !en.HasMount)
                    {
                        inContact++;
                        break;
                    }
                }
            }

            // At least 2 sampled units (or >= 10% of sampled frontline) physically within 3.4m of enemy infantry
            return sampled > 0 && (inContact >= 2 || (inContact * 100 >= sampled * 10));
        }

        private static bool HasActiveFrontlineContactBetween(Formation friendly, Formation enemyFormation, float contactRadius)
        {
            if (friendly == null || friendly.Team == null || enemyFormation == null || Mission.Current == null)
            {
                return false;
            }

            var units = friendly.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int sampled = 0;
            int inContact = 0;
            int step = Math.Max(1, units.Count / 20);
            MBList<Agent> nearbyEnemies = new MBList<Agent>();
            for (int i = 0; i < units.Count; i += step)
            {
                Agent agent = units[i] as Agent;
                if (agent == null || !agent.IsActive() || !agent.IsHuman || agent.HasMount)
                {
                    continue;
                }

                sampled++;
                nearbyEnemies.Clear();
                Mission.Current.GetNearbyEnemyAgents(agent.Position.AsVec2, contactRadius, friendly.Team, nearbyEnemies);
                for (int j = 0; j < nearbyEnemies.Count; j++)
                {
                    Agent enemy = nearbyEnemies[j];
                    if (enemy != null && enemy.IsActive() && enemy.IsHuman && !enemy.HasMount &&
                        enemy.Formation == enemyFormation)
                    {
                        inContact++;
                        break;
                    }
                }
            }

            return sampled > 0 && (inContact >= 2 || inContact * 100 >= sampled * 10);
        }

        private void CommitMoveWithDeadband(Vec2 desiredPos2D, Vec2 desiredFacing)
        {
            if (!_lastCommittedMovePos.IsValid ||
                _lastCommittedMovePos.AsVec2.DistanceSquared(desiredPos2D) > EngagePosDeadbandSq)
            {
                _lastCommittedMovePos = MakeSafeWorldPosition(Mission.Current.Scene, desiredPos2D, Formation);
            }

            CurrentOrder = MovementOrder.MovementOrderMove(_lastCommittedMovePos);
            CurrentFacingOrder = FacingOrder.FacingOrderLookAtDirection(desiredFacing);
        }

        private void TransitionTo(WallState newState, float now, Vec2 currentPos2D)
        {
            _state = newState;
            _stateStartTime = now;
            if (newState == WallState.JavelinVolley || newState == WallState.Reform)
            {
                _holdPos = MakeSafeWorldPosition(Mission.Current.Scene, currentPos2D, Formation);
            }
            else
            {
                _holdPos = WorldPosition.Invalid;
            }
        }

        private WorldPosition GetOrCreateHoldPosition(Vec2 currentPos2D)
        {
            if (!_holdPos.IsValid || _holdPos.GetNavMesh() == UIntPtr.Zero)
            {
                _holdPos = MakeSafeWorldPosition(Mission.Current.Scene, currentPos2D, Formation);
            }
            return _holdPos;
        }

        internal static float ComputeDirectionalHalfExtent(Formation form, Vec2 approachDir)
        {
            if (form == null)
            {
                return 1.5f;
            }
            float halfDepth = Clamp(form.Depth * 0.5f, 0.8f, 6.0f);
            Vec2 fDir = form.Direction;
            if (!fDir.IsValid || fDir.LengthSquared < 0.01f)
            {
                return halfDepth;
            }
            fDir.Normalize();
            float align = Math.Abs(Vec2.DotProduct(fDir, approachDir));
            float halfWidth = Clamp(form.Width * 0.5f, 1.0f, 8.0f);
            float extent = align * halfDepth + (1.0f - align) * halfWidth;
            return Clamp(extent, 0.8f, 6.0f);
        }

        /// <summary>
        /// Acyclic parallel wall facing that eliminates the mutual-rotation "X" crossing bug!
        /// - A player-controlled formation keeps its own drawn wall orientation (if facing the enemy) or dirToEnemy,
        ///   NEVER twisting wildly to chase an angled smaller AI wall.
        /// - An AI formation (or the smaller formation in AI-vs-AI) aligns cleanly parallel to -enemy.Direction
        ///   when confronting an opposing wall head-on (&lt;= 46m).
        /// </summary>
        internal static Vec2 ComputeAcyclicWallFacing(Formation myForm, Formation enemy, Vec2 dirToEnemy, float centerDist)
        {
            if (myForm == null || enemy == null || enemy.CountOfUnits < 8)
            {
                return dirToEnemy;
            }

            // Player-commanded formations act as the geometric anchor: preserve their own line facing
            // if it roughly faces the enemy (dot > 0.65), otherwise face dirToEnemy cleanly.
            if (!myForm.IsAIControlled)
            {
                Vec2 myDir = myForm.Direction;
                if (myDir.IsValid && myDir.LengthSquared > 0.01f)
                {
                    myDir.Normalize();
                    if (Vec2.DotProduct(myDir, dirToEnemy) >= 0.65f)
                    {
                        return myDir;
                    }
                }
                return dirToEnemy;
            }

            // AI formation: snap parallel to -enemyFacing when confronting a player wall OR a larger/equal AI wall
            bool enemyIsAnchor = !enemy.IsAIControlled ||
                                 enemy.CountOfUnits > myForm.CountOfUnits ||
                                 (enemy.CountOfUnits == myForm.CountOfUnits && enemy.Team != null && enemy.Team.Side == BattleSideEnum.Attacker);

            if (enemyIsAnchor && centerDist <= 48.0f)
            {
                Vec2 enemyFacing = enemy.Direction;
                if (enemyFacing.IsValid && enemyFacing.LengthSquared > 0.01f)
                {
                    enemyFacing.Normalize();
                    // Wide tolerance (0.45 -> ~63 deg) so a smaller AI wall always aligns parallel to a wide player line!
                    if (Vec2.DotProduct(-enemyFacing, dirToEnemy) > 0.45f)
                    {
                        return -enemyFacing;
                    }
                }
            }

            return dirToEnemy;
        }

        /// <summary>
        /// Measures the 88th-percentile front-rank distance from form.CachedAveragePosition along `axis`,
        /// filtered strictly to soldiers inside the lateral corridor centered on `corridorOrigin`.
        /// Prevents wide 300-man flank wings from distorting frontline distance against a 150-man wall!
        /// </summary>
        internal static bool TryMeasureCorridorFrontProjection(Formation form, Vec2 corridorOrigin, Vec2 axis, float corridorHalfWidth, out float projection)
        {
            projection = 1.0f;
            if (form == null)
            {
                return false;
            }

            Vec2 center = form.CachedAveragePosition;
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            Vec2 rightVec = axis.RightVec();
            if (rightVec.LengthSquared > 0.001f)
            {
                rightVec.Normalize();
            }

            List<float> corridorProjs = new List<float>(32);
            int step = Math.Max(1, units.Count / 64);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount)
                {
                    continue;
                }

                Vec2 pos = a.Position.AsVec2;
                float latDist = Math.Abs(Vec2.DotProduct(pos - corridorOrigin, rightVec));
                if (latDist <= corridorHalfWidth)
                {
                    corridorProjs.Add(Vec2.DotProduct(pos - center, axis));
                }
            }

            if (corridorProjs.Count < 2)
            {
                return false;
            }

            corridorProjs.Sort();
            int p65 = (int)(corridorProjs.Count * 0.65f);
            if (p65 < 0) p65 = 0;
            if (p65 >= corridorProjs.Count) p65 = corridorProjs.Count - 1;
            projection = Clamp(corridorProjs[p65], -15.0f, 15.0f);
            return true;
        }

        internal static float MeasureWingAwareFrontGap(
            Formation me,
            Formation enemy,
            Vec2 myCenter,
            Vec2 enemyCenter,
            Vec2 wallFacing,
            out float leftGap,
            out float rightGap)
        {
            float centerNormalDist = Vec2.DotProduct(enemyCenter - myCenter, wallFacing);
            float centerHalfW = Math.Max(10.0f, Math.Min(me.Width, enemy.Width) * 0.5f + 5.0f);
            float myCenterProj = MeasureCorridorFrontProjection(me, myCenter, wallFacing, centerHalfW);
            float enemyCenterProj = MeasureCorridorFrontProjection(enemy, myCenter, -wallFacing, centerHalfW);
            float centerGap = centerNormalDist - myCenterProj - enemyCenterProj;

            leftGap = centerGap;
            rightGap = centerGap;

            if (me.Width >= 10.0f)
            {
                Vec2 wallRight = wallFacing.RightVec();
                if (wallRight.LengthSquared > 0.001f)
                {
                    wallRight.Normalize();
                    float wingOffset = Clamp(me.Width * 0.35f, 4.0f, 18.0f);
                    float bandHalf = Math.Max(4.0f, me.Width * 0.22f);

                    Vec2 leftOrigin = myCenter - wallRight * wingOffset;
                    float myLeftProj, enemyLeftProj;
                    if (TryMeasureCorridorFrontProjection(me, leftOrigin, wallFacing, bandHalf, out myLeftProj) &&
                        TryMeasureCorridorFrontProjection(enemy, leftOrigin, -wallFacing, bandHalf, out enemyLeftProj))
                    {
                        leftGap = centerNormalDist - myLeftProj - enemyLeftProj;
                    }

                    Vec2 rightOrigin = myCenter + wallRight * wingOffset;
                    float myRightProj, enemyRightProj;
                    if (TryMeasureCorridorFrontProjection(me, rightOrigin, wallFacing, bandHalf, out myRightProj) &&
                        TryMeasureCorridorFrontProjection(enemy, rightOrigin, -wallFacing, bandHalf, out enemyRightProj))
                    {
                        rightGap = centerNormalDist - myRightProj - enemyRightProj;
                    }
                }
            }

            return Math.Min(centerGap, Math.Min(leftGap, rightGap));
        }

        internal static float MeasureCorridorFrontProjection(Formation form, Vec2 corridorOrigin, Vec2 axis, float corridorHalfWidth)
        {
            if (form == null)
            {
                return 1.0f;
            }

            Vec2 center = form.CachedAveragePosition;
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return Clamp(form.Depth * 0.5f, 0.8f, 6.0f);
            }

            Vec2 rightVec = axis.RightVec();
            if (rightVec.LengthSquared > 0.001f)
            {
                rightVec.Normalize();
            }

            List<float> corridorProjs = new List<float>(32);
            List<float> fallbackProjs = new List<float>(32);
            int step = Math.Max(1, units.Count / 48);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount)
                {
                    continue;
                }

                Vec2 pos = a.Position.AsVec2;
                float proj = Vec2.DotProduct(pos - center, axis);
                fallbackProjs.Add(proj);

                float latDist = Math.Abs(Vec2.DotProduct(pos - corridorOrigin, rightVec));
                if (latDist <= corridorHalfWidth)
                {
                    corridorProjs.Add(proj);
                }
            }

            List<float> active = corridorProjs.Count >= 4 ? corridorProjs : fallbackProjs;
            if (active.Count == 0)
            {
                return Clamp(form.Depth * 0.5f, 0.8f, 6.0f);
            }

            active.Sort();
            int p65 = (int)(active.Count * 0.65f);
            if (p65 < 0) p65 = 0;
            if (p65 >= active.Count) p65 = active.Count - 1;
            return Clamp(active[p65], 0.4f, 6.5f);
        }

        internal static Vec2 ComputeEngagementCenter(
            Vec2 enemyCenter,
            Vec2 dirFromUsToEnemy,
            float enemyHalfDepth,
            float myHalfDepth,
            float combatGap)
        {
            float totalOffset = enemyHalfDepth + myHalfDepth + combatGap;
            return enemyCenter - dirFromUsToEnemy * totalOffset;
        }

        internal static Formation FindPrimaryEnemyFormation(Formation myForm)
        {
            if (myForm == null || myForm.Team == null || Mission.Current == null)
            {
                return null;
            }

            Vec2 myPos = myForm.CachedAveragePosition;

            // Prefer closest significant enemy foot formation (>= 5 units) so lone scouts don't distract the wall
            Formation bestFoot = null;
            float bestFootDistSq = float.MaxValue;
            Formation bestAny = null;
            float bestAnyDistSq = float.MaxValue;

            var teams = Mission.Current.Teams;
            if (teams != null)
            {
                for (int t = 0; t < teams.Count; t++)
                {
                    Team other = teams[t];
                    if (other == null || !other.IsValid || !myForm.Team.IsEnemyOf(other))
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
                        if (ef == null || ef.CountOfUnits <= 0 || ef.QuerySystem == null)
                        {
                            continue;
                        }

                        float dSq = myPos.DistanceSquared(ef.CachedAveragePosition);
                        if (dSq < bestAnyDistSq)
                        {
                            bestAnyDistSq = dSq;
                            bestAny = ef;
                        }

                        bool isFoot = ef.QuerySystem.IsInfantryFormation || ef.QuerySystem.IsRangedFormation;
                        if (isFoot && ef.CountOfUnits >= 5 && dSq < bestFootDistSq)
                        {
                            bestFootDistSq = dSq;
                            bestFoot = ef;
                        }
                    }
                }
            }

            if (bestFoot != null)
            {
                return bestFoot;
            }

            if (myForm.QuerySystem != null &&
                myForm.QuerySystem.ClosestSignificantlyLargeEnemyFormation != null &&
                myForm.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation != null &&
                myForm.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation.CountOfUnits > 0)
            {
                return myForm.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation;
            }

            return bestAny;
        }

        private static bool IsSignificantTarget(Formation target)
        {
            if (target == null || target.CountOfUnits <= 0)
            {
                return false;
            }
            if (target.CountOfUnits >= 5)
            {
                return true;
            }
            return target.Team != null && target.Team.ActiveAgents != null && target.Team.ActiveAgents.Count <= 10;
        }

        private static bool HasTerrainLineOfSight(Scene scene, Vec2 from2D, Vec2 to2D)
        {
            if (scene == null)
            {
                return true;
            }

            try
            {
                float dist2D = from2D.Distance(to2D);
                if (dist2D <= 5.0f)
                {
                    return true;
                }

                float zFrom = 0f;
                float zTo = 0f;
                scene.GetHeightAtPoint(from2D, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref zFrom);
                scene.GetHeightAtPoint(to2D, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref zTo);

                Vec3 eyeFrom = new Vec3(from2D.x, from2D.y, zFrom + 1.65f);
                Vec3 eyeTo = new Vec3(to2D.x, to2D.y, zTo + 1.65f);

                float hitDist;
                BodyFlags exclude = BodyFlags.CommonFlagsThatDoNotBlockRay | BodyFlags.AgentOnly | BodyFlags.Ragdoll | BodyFlags.DroppedItem | BodyFlags.Moveable;
                bool hit = scene.RayCastForClosestEntityOrTerrain(eyeFrom, eyeTo, out hitDist, 0.05f, exclude);
                if (hit && hitDist < dist2D - 3.5f)
                {
                    return false;
                }
                return true;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsEnemyRangedWithin(Formation form, float range)
        {
            if (form == null || form.Team == null || Mission.Current == null)
            {
                return false;
            }

            Vec2 myPos = form.CachedAveragePosition;
            float rangeSq = range * range;
            var teams = Mission.Current.Teams;
            if (teams == null)
            {
                return false;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team other = teams[t];
                if (other == null || !other.IsValid || !form.Team.IsEnemyOf(other))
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
                    if (ef != null && ef.CountOfUnits >= 5 && ef.QuerySystem != null &&
                        (ef.QuerySystem.IsRangedFormation || ef.QuerySystem.IsRangedCavalryFormation))
                    {
                        if (myPos.DistanceSquared(ef.CachedAveragePosition) <= rangeSq)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static void CountThrownAmmo(Formation form, out int withAmmo, out int sampled)
        {
            int ignoredTotal;
            CountThrownAmmo(form, out withAmmo, out sampled, out ignoredTotal);
        }

        internal static bool HasThrownAmmoForSkirmishStart(Formation form)
        {
            if (form == null)
            {
                return false;
            }
            int withAmmo, sampled, totalAmmo;
            CountThrownAmmo(form, out withAmmo, out sampled, out totalAmmo);
            return sampled > 0 && withAmmo > 0 && withAmmo * 100 >= sampled * 50;
        }

        internal static bool HasThrownAmmoRemaining(Formation form)
        {
            if (form == null)
            {
                return false;
            }
            int withAmmo, sampled, totalAmmo;
            CountThrownAmmo(form, out withAmmo, out sampled, out totalAmmo);
            return sampled > 0 && withAmmo > 0 && withAmmo * 100 >= sampled * 50;
        }

        internal static bool HasAnyThrownAmmoRemaining(Formation form)
        {
            var units = form != null ? form.UnitsWithoutLooseDetachedOnes : null;
            if (units == null)
            {
                return false;
            }

            for (int i = 0; i < units.Count; i++)
            {
                Agent agent = units[i] as Agent;
                if (agent != null && agent.IsActive() && agent.IsHuman && CountUnitThrownAmmo(agent) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void CountThrownAmmo(Formation form, out int withAmmo, out int sampled, out int totalAmmo)
        {
            withAmmo = 0;
            sampled = 0;
            totalAmmo = 0;
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return;
            }

            int step = Math.Max(1, units.Count / 20);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a != null && a.IsActive() && a.IsHuman && a.Equipment != null)
                {
                    sampled++;
                    int unitThrown = CountUnitThrownAmmo(a);
                    if (unitThrown > 0)
                    {
                        withAmmo++;
                        totalAmmo += unitThrown;
                    }
                }
            }
        }

        private static bool IsThrownWeapon(MissionWeapon w)
        {
            if (w.IsEmpty || w.Amount <= 0)
            {
                return false;
            }
            if (w.Item != null && w.Item.ItemType == ItemObject.ItemTypeEnum.Thrown)
            {
                return true;
            }
            return w.CurrentUsageItem != null && w.CurrentUsageItem.IsConsumable &&
                   (w.CurrentUsageItem.WeaponClass == WeaponClass.Javelin ||
                    w.CurrentUsageItem.WeaponClass == WeaponClass.ThrowingAxe ||
                    w.CurrentUsageItem.WeaponClass == WeaponClass.ThrowingKnife ||
                    w.CurrentUsageItem.WeaponClass == WeaponClass.Stone);
        }

        internal static float ComputeFormationDynamicThrowRange(Formation form)
        {
            if (form == null)
            {
                return 18.0f;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return 18.0f;
            }

            List<float> ranges = new List<float>(24);
            int step = Math.Max(1, units.Count / 24);
            for (int i = 0; i < units.Count; i += step)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.Equipment == null)
                {
                    continue;
                }

                float bestSpeed = 0f;
                for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
                {
                    MissionWeapon w = a.Equipment[s];
                    if (!IsThrownWeapon(w))
                    {
                        continue;
                    }
                    int spd = 0;
                    if (w.CurrentUsageItem != null && w.CurrentUsageItem.IsConsumable && w.CurrentUsageItem.IsRangedWeapon && w.CurrentUsageItem.MissileSpeed > 0)
                    {
                        spd = w.CurrentUsageItem.MissileSpeed;
                    }
                    else if (w.Item != null && w.Item.Weapons != null)
                    {
                        for (int wi = 0; wi < w.Item.Weapons.Count; wi++)
                        {
                            WeaponComponentData wcd = w.Item.Weapons[wi];
                            if (wcd != null && wcd.IsConsumable && wcd.IsRangedWeapon && wcd.MissileSpeed > spd)
                            {
                                spd = wcd.MissileSpeed;
                            }
                        }
                    }
                    if (spd <= 0)
                    {
                        spd = 22;
                    }
                    if (spd > bestSpeed)
                    {
                        bestSpeed = spd;
                    }
                }

                if (bestSpeed > 0f)
                {
                    ranges.Add(Clamp(bestSpeed * 0.85f, 12.0f, 30.0f));
                }
            }

            if (ranges.Count == 0)
            {
                return 18.0f;
            }

            ranges.Sort();
            return ranges[ranges.Count / 2];
        }

        internal static int CountUnitThrownAmmo(Agent a)
        {
            if (a == null || a.Equipment == null)
            {
                return 0;
            }
            int sum = 0;
            for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = a.Equipment[s];
                if (IsThrownWeapon(w))
                {
                    sum += w.Amount;
                }
            }
            return sum;
        }

        internal static EquipmentIndex FindThrownWeaponSlotWithAmmo(Agent a)
        {
            if (a == null || a.Equipment == null)
            {
                return EquipmentIndex.None;
            }
            for (EquipmentIndex s = EquipmentIndex.Weapon0; s <= EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = a.Equipment[s];
                if (IsThrownWeapon(w))
                {
                    return s;
                }
            }
            return EquipmentIndex.None;
        }

        internal static void ReleaseShieldForThrowers(Formation form)
        {
            if (form == null || form.FiringOrder.OrderEnum != FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill)
            {
                return;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return;
            }
            for (int i = 0; i < units.Count; i++)
            {
                Agent a = units[i] as Agent;
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount || a.Equipment == null)
                {
                    continue;
                }
                EquipmentIndex thrownSlot = FindThrownWeaponSlotWithAmmo(a);
                if (thrownSlot == EquipmentIndex.None)
                {
                    continue;
                }
                a.EnforceShieldUsage(Agent.UsageDirection.None);
                if (a.GetPrimaryWieldedItemIndex() != thrownSlot)
                {
                    Agent.ActionCodeType act = a.GetCurrentActionType(1);
                    if (act == Agent.ActionCodeType.Idle ||
                        act == Agent.ActionCodeType.Guard ||
                        act == Agent.ActionCodeType.Other)
                    {
                        Agent tgt = a.GetTargetAgent();
                        bool inCloseMelee = tgt != null && tgt.IsActive() && a.Position.AsVec2.DistanceSquared(tgt.Position.AsVec2) <= 20.25f;
                        if (!inCloseMelee)
                        {
                            a.TryToWieldWeaponInSlot(thrownSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                        }
                    }
                }
            }
        }

        private static bool IsBeingFlanked(Formation form, Vec2 myCenter, Vec2 wallFacing)
        {
            if (form == null || form.Team == null || Mission.Current == null || Mission.Current.Teams == null)
            {
                return false;
            }

            float maxDistSq = 24.0f * 24.0f;
            var teams = Mission.Current.Teams;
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
                    if (ef == null || ef.CountOfUnits < 8)
                    {
                        continue;
                    }

                    Vec2 toEf = ef.CachedAveragePosition - myCenter;
                    float dSq = toEf.LengthSquared;
                    if (dSq > 0.01f && dSq <= maxDistSq)
                    {
                        toEf.Normalize();
                        if (Vec2.DotProduct(wallFacing, toEf) < 0.25f)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static WorldPosition PickSafeWithdrawPosition(Scene scene, Formation form, Vec2 myCenter, Vec2 dirToEnemy)
        {
            if (scene == null || form == null || Mission.Current == null)
            {
                return WorldPosition.Invalid;
            }

            Vec2 backDir = -dirToEnemy;
            if (backDir.LengthSquared < 0.001f)
            {
                return WorldPosition.Invalid;
            }
            backDir.Normalize();

            // 1. Prefer pulling back 18m toward a healthy allied infantry/ranged formation behind us
            if (form.Team != null && form.Team.FormationsIncludingEmpty != null)
            {
                Formation bestAlly = null;
                float bestAllyDistSq = float.MaxValue;
                var forms = form.Team.FormationsIncludingEmpty;
                for (int f = 0; f < forms.Count; f++)
                {
                    Formation af = forms[f];
                    if (af == null || af == form || af.CountOfUnits < 15 || af.QuerySystem == null)
                    {
                        continue;
                    }
                    if (!af.QuerySystem.IsInfantryFormation && !af.QuerySystem.IsRangedFormation)
                    {
                        continue;
                    }

                    Vec2 toAlly = af.CachedAveragePosition - myCenter;
                    float dSq = toAlly.LengthSquared;
                    if (dSq >= 18.0f * 18.0f && dSq <= 65.0f * 65.0f)
                    {
                        Vec2 dirAlly = toAlly.Normalized();
                        if (Vec2.DotProduct(backDir, dirAlly) > 0.35f && dSq < bestAllyDistSq)
                        {
                            bestAllyDistSq = dSq;
                            bestAlly = af;
                        }
                    }
                }

                if (bestAlly != null)
                {
                    Vec2 stepDir = (bestAlly.CachedAveragePosition - myCenter).Normalized();
                    Vec2 cand = myCenter + stepDir * 18.0f;
                    if (Mission.Current.IsPositionInsideBoundaries(cand))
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
            }

            // 2. Otherwise sample 3 directions behind us (0 deg, +25 deg, -25 deg) at 18m and pick highest terrain z (high ground!)
            float[] anglesRad = new float[] { 0.0f, 0.4363323f, -0.4363323f };
            WorldPosition bestWp = WorldPosition.Invalid;
            float bestZ = float.MinValue;

            for (int i = 0; i < anglesRad.Length; i++)
            {
                float c = (float)Math.Cos(anglesRad[i]);
                float s = (float)Math.Sin(anglesRad[i]);
                Vec2 rotDir = new Vec2(backDir.x * c - backDir.y * s, backDir.x * s + backDir.y * c);
                Vec2 cand = myCenter + rotDir * 18.0f;

                if (!Mission.Current.IsPositionInsideBoundaries(cand))
                {
                    continue;
                }

                float z = 0f;
                scene.GetHeightAtPoint(cand, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                WorldPosition wp = new WorldPosition(scene, new Vec3(cand.x, cand.y, z));
                if (wp.IsValid && wp.GetNavMesh() != UIntPtr.Zero && z > bestZ)
                {
                    bestZ = z;
                    bestWp = wp;
                }
            }

            return bestWp;
        }

        internal static WorldPosition MakeSafeWorldPosition(Scene scene, Vec2 target2D, Formation fallbackForm)
        {
            if (scene != null && Mission.Current != null && Mission.Current.IsPositionInsideBoundaries(target2D))
            {
                float z = 0f;
                scene.GetHeightAtPoint(target2D, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                WorldPosition wp = new WorldPosition(scene, new Vec3(target2D.x, target2D.y, z));
                if (wp.IsValid && wp.GetNavMesh() != UIntPtr.Zero)
                {
                    return wp;
                }
            }

            if (scene != null && fallbackForm != null)
            {
                Vec2 mid = (fallbackForm.CachedAveragePosition + target2D) * 0.5f;
                if (Mission.Current != null && Mission.Current.IsPositionInsideBoundaries(mid))
                {
                    float z = 0f;
                    scene.GetHeightAtPoint(mid, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                    WorldPosition wpMid = new WorldPosition(scene, new Vec3(mid.x, mid.y, z));
                    if (wpMid.IsValid && wpMid.GetNavMesh() != UIntPtr.Zero)
                    {
                        return wpMid;
                    }
                }
                return fallbackForm.CachedMedianPosition;
            }

            return WorldPosition.Invalid;
        }

        private static float Clamp(float val, float min, float max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }
}
