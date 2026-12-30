using System;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    public class SolidWallCohesionBehavior : MissionBehavior
    {
        private const float PostDeploymentDelay = 1.5f;
        private const float FastControlInterval = 0.10f;
        private const float CohesionCheckInterval = 0.50f;
        private const float WeaponSwitchInterval = 0.60f;
        private const float OddsCheckInterval = 1.00f;
        private const float WidthSyncInterval = 2.00f;

        private const float OverwhelmMoraleShock = 18.0f;
        private const float ProjectileInactivityTimeout = 3.5f;

        private static ModSettings Cfg
        {
            get { return ModSettings.Instance; }
        }

        private static bool EnableMod { get { return Cfg == null || Cfg.EnableMod; } }
        private static bool EnableRegroupPullBack { get { return Cfg == null || Cfg.EnableRegroupPullBack; } }
        private static bool EnableWidthMatching { get { return Cfg != null && Cfg.EnableWidthMatching; } }
        private static bool EnableAIAutoShieldWall { get { return Cfg == null || Cfg.EnableAIAutoShieldWall; } }
        private static bool EnableOverwhelmRout { get { return Cfg == null || Cfg.EnableOverwhelmRout; } }
        private static bool EnableCombatSpacing { get { return Cfg == null || Cfg.EnableCombatSpacing; } }
        private static bool ShowMoraleBar { get { return Cfg == null || Cfg.ShowMoraleBar; } }
        private static bool ShieldWallStayStill { get { return Cfg == null || Cfg.ShieldWallStayStill; } }
        private static bool AIInfantryAdvanceInsteadOfCharge { get { return Cfg == null || Cfg.AIInfantryAdvanceInsteadOfCharge; } }
        private static bool AIDepleteProjectilesFirst { get { return Cfg == null || Cfg.AIDepleteProjectilesFirst; } }
        private static bool PreferLongestMeleeWeapon { get { return Cfg == null || Cfg.PreferLongestMeleeWeapon; } }

        private static float CloseCohesionRadius { get { return Cfg != null ? Cfg.CloseCohesionRadius : 3.0f; } }
        private static float SupportRadius { get { return Cfg != null ? Cfg.SupportRadius : 10.0f; } }
        private static float MaxRegimentDrift { get { return Cfg != null ? Cfg.MaxRegimentDrift : 18.0f; } }
        private static float WaveringMoraleFloor { get { return Cfg != null ? Cfg.WaveringMoraleFloor : 25.0f; } }
        private static float SolidWallMoraleBonus { get { return Cfg != null ? Cfg.SolidWallMoraleBonus : 2.0f; } }

        private static float FrontlineRadius { get { return Cfg != null ? Cfg.FrontlineRadius : 12.0f; } }
        private static int FrontlineOutnumberRatio { get { return Cfg != null ? Cfg.FrontlineOutnumberRatio : 4; } }
        private static int FrontlineMinEnemies { get { return Cfg != null ? Cfg.FrontlineMinEnemies : 12; } }
        private static int GlobalRoutMaxAllies { get { return Cfg != null ? Cfg.GlobalRoutMaxAllies : 15; } }
        private static int GlobalRoutRatio { get { return Cfg != null ? Cfg.GlobalRoutRatio : 4; } }
        private static float WidthMatchDepthFactor { get { return Cfg != null ? Cfg.WidthMatchDepthFactor : 0.40f; } }
        private static float MinCombatSpacing { get { return Cfg != null ? Cfg.MinCombatSpacing : 2.5f; } }
        private static float ShieldWallInfantryTriggerDist { get { return Cfg != null ? Cfg.ShieldWallInfantryTriggerDist : 50.0f; } }
        private static float ShieldWallRangedTriggerDist { get { return Cfg != null ? Cfg.ShieldWallRangedTriggerDist : 140.0f; } }

        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        private float _postDeployTimer;
        private float _fastTimer;
        private float _cohesionTimer;
        private float _weaponSwitchTimer;
        private float _oddsTimer;
        private float _widthSyncTimer;
        private bool _hasLoggedError;
        private OrderController _subscribedOrderController;

        private float _allyAvgMorale = 100f;
        private float _enemyAvgMorale = 100f;
        private int _allyWaveringCount;
        private int _enemyWaveringCount;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly HashSet<int> _scriptedAgents = new HashSet<int>();
        private readonly HashSet<int> _targetDisabledAgents = new HashSet<int>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();
        private readonly Dictionary<Formation, WorldPosition> _projectileHoldPositions = new Dictionary<Formation, WorldPosition>();
        private readonly Dictionary<Formation, float> _projectileLastActiveTime = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, int> _projectileLastThrownCount = new Dictionary<Formation, int>();
        private readonly HashSet<Formation> _projectileHoldCompleted = new HashSet<Formation>();
        private readonly Dictionary<Formation, float> _underMissileFireUntil = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, float> _lastWidthChangeTime = new Dictionary<Formation, float>();
        private readonly Dictionary<int, float> _lastWeaponSwitchTime = new Dictionary<int, float>();

        public override MissionBehaviorType BehaviorType
        {
            get { return MissionBehaviorType.Other; }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            ResetState();
        }

        public override void OnDeploymentFinished()
        {
            base.OnDeploymentFinished();
            TrySubscribeOrderController();
        }

        public override void OnRemoveBehavior()
        {
            base.OnRemoveBehavior();
            UnsubscribeOrderController();
            ResetState();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            UnsubscribeOrderController();
            ResetState();
        }

        // =====================================================================
        // EVENT-DRIVEN HOOKS (0ms REACTION, ZERO POLLING LATENCY)
        // =====================================================================
        private void TrySubscribeOrderController()
        {
            try
            {
                if (_subscribedOrderController != null || Mission == null || Mission.PlayerTeam == null)
                {
                    return;
                }
                OrderController oc = Mission.PlayerTeam.PlayerOrderController;
                if (oc != null)
                {
                    oc.OnOrderIssued += OnPlayerOrderIssued;
                    _subscribedOrderController = oc;
                }
            }
            catch
            {
            }
        }

        private void UnsubscribeOrderController()
        {
            try
            {
                if (_subscribedOrderController != null)
                {
                    _subscribedOrderController.OnOrderIssued -= OnPlayerOrderIssued;
                    _subscribedOrderController = null;
                }
            }
            catch
            {
            }
        }

        private void OnPlayerOrderIssued(
            OrderType orderType,
            MBReadOnlyList<Formation> appliedFormations,
            OrderController orderController,
            params object[] delegateParams)
        {
            if (appliedFormations == null || !EnableMod)
            {
                return;
            }

            try
            {
                for (int f = 0; f < appliedFormations.Count; f++)
                {
                    Formation form = appliedFormations[f];
                    if (form == null)
                    {
                        continue;
                    }

                    // Instant release on Move/FallBack/Charge/Loose/Scatter so player formations react on the exact same frame
                    var units = form.UnitsWithoutLooseDetachedOnes;
                    if (units != null)
                    {
                        for (int i = 0; i < units.Count; i++)
                        {
                            Agent a = units[i] as Agent;
                            if (a != null)
                            {
                                ReleaseScriptedIfNeeded(a);
                                if (orderType == OrderType.Charge || orderType == OrderType.ChargeWithTarget ||
                                    orderType == OrderType.ArrangementLoose || orderType == OrderType.ArrangementScatter)
                                {
                                    RestoreTargetSelectionIfNeeded(a);
                                }
                            }
                        }
                    }

                    if (orderType == OrderType.FallBack)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                    }
                }
            }
            catch (Exception ex)
            {
                LogErrorOnce(ex);
            }
        }

        public override void OnMissileHit(Agent attacker, Agent victim, bool isCanceled, AttackCollisionData collisionData)
        {
            base.OnMissileHit(attacker, victim, isCanceled, collisionData);
            if (isCanceled || !EnableMod || !EnableAIAutoShieldWall || Mission == null || !Mission.IsDeploymentFinished)
            {
                return;
            }

            try
            {
                if (victim != null && victim.IsActive() && victim.IsHuman && victim.Formation != null)
                {
                    Formation form = victim.Formation;
                    if (form.IsAIControlled && form.QuerySystem != null && form.QuerySystem.IsInfantryFormation)
                    {
                        // Organically flag this AI infantry formation as taking missile fire -> raises Shield Wall immediately
                        _underMissileFireUntil[form] = Mission.CurrentTime + 8.0f;
                    }
                }
            }
            catch
            {
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (affectedAgent != null)
            {
                int idx = affectedAgent.Index;
                _scriptedAgents.Remove(idx);
                _targetDisabledAgents.Remove(idx);
                _lastWeaponSwitchTime.Remove(idx);
            }
        }

        private void ResetState()
        {
            _postDeployTimer = 0f;
            _fastTimer = 0f;
            _cohesionTimer = 0f;
            _weaponSwitchTimer = 0f;
            _oddsTimer = 0f;
            _widthSyncTimer = 0f;
            _hasLoggedError = false;
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _targetDisabledAgents.Clear();
            _formationAnchors.Clear();
            _projectileHoldPositions.Clear();
            _projectileLastActiveTime.Clear();
            _projectileLastThrownCount.Clear();
            _projectileHoldCompleted.Clear();
            _underMissileFireUntil.Clear();
            _lastWidthChangeTime.Clear();
            _lastWeaponSwitchTime.Clear();
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);

            if (Mission == null || Mission.Mode != MissionMode.Battle || !Mission.IsDeploymentFinished || !EnableMod)
            {
                return;
            }

            bool isField = Mission.IsFieldBattle;
            bool isSiege = Mission.IsSiegeBattle;
            if (!isField && !isSiege)
            {
                return;
            }

            if (_subscribedOrderController == null)
            {
                TrySubscribeOrderController();
            }

            if (_postDeployTimer < PostDeploymentDelay)
            {
                _postDeployTimer += dt;
                return;
            }

            try
            {
                _fastTimer += dt;
                if (_fastTimer >= FastControlInterval)
                {
                    _fastTimer = 0f;
                    if (isField)
                    {
                        EnforceAIInfantryDisciplineAndProjectiles();
                        if (EnableCombatSpacing)
                        {
                            UpdateCombatSpacingTick();
                        }
                    }
                }

                _cohesionTimer += dt;
                if (_cohesionTimer >= CohesionCheckInterval)
                {
                    _cohesionTimer = 0f;
                    UpdateInfantryCohesionAndMorale(isField);
                }

                _weaponSwitchTimer += dt;
                if (_weaponSwitchTimer >= WeaponSwitchInterval)
                {
                    _weaponSwitchTimer = 0f;
                    if (isField && PreferLongestMeleeWeapon)
                    {
                        UpdateSmartMeleeWeaponSelection();
                    }
                }

                _oddsTimer += dt;
                if (_oddsTimer >= OddsCheckInterval)
                {
                    _oddsTimer = 0f;
                    if (isField && EnableOverwhelmRout)
                    {
                        UpdateFrontlineAndGlobalOdds();
                    }
                }

                _widthSyncTimer += dt;
                if (_widthSyncTimer >= WidthSyncInterval)
                {
                    _widthSyncTimer = 0f;
                    if (isField && EnableWidthMatching)
                    {
                        UpdateFormationWidthMatching();
                    }
                }

                if (ShowMoraleBar)
                {
                    DrawMoraleBarHud();
                }
            }
            catch (Exception ex)
            {
                LogErrorOnce(ex);
            }
        }

        // =====================================================================
        // 1. REAL-TIME STATE MACHINE: PROJECTILE PHASE & SHIELD WALL DISCIPLINE
        // =====================================================================
        private void EnforceAIInfantryDisciplineAndProjectiles()
        {
            var teams = Mission.Teams;
            if (teams == null || Mission.Scene == null)
            {
                return;
            }

            float now = Mission.CurrentTime;

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid)
                {
                    continue;
                }

                var forms = team.FormationsIncludingEmpty;
                if (forms == null)
                {
                    continue;
                }

                for (int f = 0; f < forms.Count; f++)
                {
                    Formation form = forms[f];
                    if (form == null ||
                        form.CountOfUnits < 10 ||
                        form.QuerySystem == null ||
                        !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    MovementOrder.MovementOrderEnum orderEnum = GetMovementOrderEnum(form);

                    if (orderEnum == MovementOrder.MovementOrderEnum.FallBack)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                        ClearProjectileHold(form);
                        continue;
                    }

                    if (!form.IsAIControlled)
                    {
                        continue;
                    }

                    // A. Real-Time Projectile Phase (no rigid 30s timer — driven by live throwing activity + enemy distance!)
                    bool inProjectileHold = false;
                    if (AIDepleteProjectilesFirst && !_projectileHoldCompleted.Contains(form))
                    {
                        bool currentlyHolding = _projectileHoldPositions.ContainsKey(form);
                        int thrownUnitsCount;
                        int sampledCount;
                        CountThrownAmmo(form, out thrownUnitsCount, out sampledCount);

                        Vec2 myPos = form.QuerySystem.AverageAllyPosition;
                        float closestEnemyDist = GetClosestEnemyDistance(form.Team.Side, myPos);

                        // Exit immediately if enemy rushes in (<= 14m) or moves out of throwing range (> 38m)
                        bool inEffectiveRange = closestEnemyDist > 14.0f && closestEnemyDist <= 36.0f;
                        int minPct = currentlyHolding ? 4 : 12;
                        bool hasAmmo = sampledCount > 0 && (thrownUnitsCount * 100 >= sampledCount * minPct);

                        bool inactiveTooLong = false;
                        if (currentlyHolding)
                        {
                            int prevCount;
                            _projectileLastThrownCount.TryGetValue(form, out prevCount);

                            // Active if engine reports throwing/ranged attack OR ammo count actually dropped
                            bool isActivelyThrowing = form.QuerySystem.MakingRangedAttackRatio > 0.01f || thrownUnitsCount < prevCount;
                            if (isActivelyThrowing)
                            {
                                _projectileLastActiveTime[form] = now;
                                _projectileLastThrownCount[form] = thrownUnitsCount;
                            }
                            else
                            {
                                float lastActive;
                                _projectileLastActiveTime.TryGetValue(form, out lastActive);
                                if (now - lastActive >= ProjectileInactivityTimeout)
                                {
                                    inactiveTooLong = true;
                                }
                            }
                        }

                        if (inEffectiveRange && hasAmmo && !inactiveTooLong)
                        {
                            inProjectileHold = true;
                            WorldPosition holdPos;
                            if (!currentlyHolding)
                            {
                                float z = 0f;
                                Mission.Scene.GetHeightAtPoint(myPos, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                                holdPos = new WorldPosition(Mission.Scene, new Vec3(myPos.x, myPos.y, z));
                                if (!IsValidNavPos(holdPos))
                                {
                                    holdPos = form.CreateNewOrderWorldPosition(WorldPosition.WorldPositionEnforcedCache.NavMeshVec3);
                                }
                                _projectileHoldPositions[form] = holdPos;
                                _projectileLastActiveTime[form] = now;
                                _projectileLastThrownCount[form] = thrownUnitsCount;
                            }
                            else
                            {
                                holdPos = _projectileHoldPositions[form];
                            }

                            // Use Line so all ranks actually throw accurately (ShieldWall blocks throwing!)
                            if (form.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                            {
                                form.SetArrangementOrder(ArrangementOrder.ArrangementOrderLine);
                            }

                            if (IsValidNavPos(holdPos))
                            {
                                form.SetMovementOrder(MovementOrder.MovementOrderMove(holdPos));
                            }
                            else
                            {
                                form.SetMovementOrder(MovementOrder.MovementOrderStop);
                            }
                            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                            continue;
                        }
                        else if (currentlyHolding)
                        {
                            // Throwing done (ammo empty, enemy rushed <= 14m, or blocked/inactive for 3.5s) -> ShieldWall + Advance!
                            ClearProjectileHold(form);
                            _projectileHoldCompleted.Add(form);
                            form.SetMovementOrder(MovementOrder.MovementOrderAdvance);
                            if (EnableAIAutoShieldWall && form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                            {
                                form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                            }
                            continue;
                        }
                    }

                    // B. Event-driven + proximity Shield Wall (raises immediately on missile hits or when closing in)
                    if (!inProjectileHold && EnableAIAutoShieldWall && ShouldHoldShieldWallNow(form, now))
                    {
                        if (form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                        {
                            form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                        }
                    }

                    // C. Fallback safeguard: if any mod still forces Charge on AI infantry, convert to Advance + ShieldWall
                    bool isCharge = orderEnum == MovementOrder.MovementOrderEnum.Charge ||
                                    orderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget;
                    if (isCharge && AIInfantryAdvanceInsteadOfCharge)
                    {
                        form.SetMovementOrder(MovementOrder.MovementOrderAdvance);
                        if (EnableAIAutoShieldWall && form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                        {
                            form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                        }
                    }
                }
            }
        }

        private void ClearProjectileHold(Formation form)
        {
            _projectileHoldPositions.Remove(form);
            _projectileLastActiveTime.Remove(form);
            _projectileLastThrownCount.Remove(form);
        }

        private float GetClosestEnemyDistance(BattleSideEnum mySide, Vec2 myPos)
        {
            float bestDistSq = float.MaxValue;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return float.MaxValue;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team other = teams[t];
                if (other == null || !other.IsValid || other.Side == mySide)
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
                    if (ef != null && ef.CountOfUnits > 0 && ef.QuerySystem != null)
                    {
                        float dSq = myPos.DistanceSquared(ef.QuerySystem.AverageAllyPosition);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                        }
                    }
                }
            }

            return bestDistSq < float.MaxValue ? (float)Math.Sqrt(bestDistSq) : float.MaxValue;
        }

        private void CountThrownAmmo(Formation form, out int withAmmo, out int sampled)
        {
            withAmmo = 0;
            sampled = 0;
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
                    if (a.Equipment.ContainsThrownWeapon())
                    {
                        withAmmo++;
                    }
                }
            }
        }

        // =====================================================================
        // 2. WEAPON-REACH & FRONT-SECTOR COMBAT SPACING (NO FLANK SPINNING!)
        // =====================================================================
        private void UpdateCombatSpacingTick()
        {
            if (Mission == null || Mission.Scene == null)
            {
                return;
            }

            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            float maxSliderSpacing = MinCombatSpacing;

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
                    continue;
                }

                Formation form = agent.Formation;
                if (IsLooseOrScatter(form) || _projectileHoldPositions.ContainsKey(form))
                {
                    ReleaseScriptedIfNeeded(agent);
                    continue;
                }

                MovementOrder.MovementOrderEnum orderEnum = GetMovementOrderEnum(form);
                bool isAdvancingOrCharging =
                    orderEnum == MovementOrder.MovementOrderEnum.Advance ||
                    orderEnum == MovementOrder.MovementOrderEnum.Charge ||
                    orderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget;

                bool isShieldWallHold = ShieldWallStayStill &&
                    form.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                    orderEnum != MovementOrder.MovementOrderEnum.FallBack &&
                    (!form.OrderPositionIsValid || form.QuerySystem.AverageAllyPosition.DistanceSquared(form.OrderPosition) <= 16.0f);

                if (!isAdvancingOrCharging && !isShieldWallHold)
                {
                    ReleaseScriptedIfNeeded(agent);
                    continue;
                }

                if (!agent.CanBeAssignedForScriptedMovement())
                {
                    continue;
                }

                // Front-rank leash: prevent front rank from getting dragged > 2.5m ahead of formation slots during enemy FallBack
                if (EnableRegroupPullBack &&
                    orderEnum != MovementOrder.MovementOrderEnum.Charge &&
                    orderEnum != MovementOrder.MovementOrderEnum.ChargeToTarget &&
                    form.OrderPositionIsValid)
                {
                    WorldPosition slotPos = form.GetOrderPositionOfUnit(agent);
                    if (slotPos.IsValid && agent.Position.AsVec2.DistanceSquared(slotPos.AsVec2) > 6.25f)
                    {
                        ReleaseScriptedIfNeeded(agent);
                        if (!_targetDisabledAgents.Contains(agent.Index))
                        {
                            agent.SetAutomaticTargetSelection(false);
                            _targetDisabledAgents.Add(agent.Index);
                        }
                        if (agent.GetTargetAgent() != null)
                        {
                            agent.InvalidateTargetAgent();
                        }
                        continue;
                    }
                }

                float weaponReach = GetWieldedMeleeReachMeters(agent);
                float desiredSpacing;
                if (weaponReach >= 1.50f)
                {
                    desiredSpacing = Math.Min(maxSliderSpacing, weaponReach + 0.35f);
                    if (desiredSpacing < 1.55f) desiredSpacing = 1.55f;
                }
                else
                {
                    desiredSpacing = Math.Min(1.25f, Math.Max(0.95f, weaponReach + 0.20f));
                }

                float releaseDist = desiredSpacing + 0.30f;
                Vec2 pos = agent.Position.AsVec2;
                Vec2 formDir = form.Direction;
                if (formDir.LengthSquared < 0.001f)
                {
                    formDir = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                }
                formDir.Normalize();

                _nearbyBuffer.Clear();
                Mission.GetNearbyEnemyAgents(pos, releaseDist, agent.Team, _nearbyBuffer);

                Agent closestFrontEnemy = null;
                float bestDistSq = releaseDist * releaseDist;
                for (int j = 0; j < _nearbyBuffer.Count; j++)
                {
                    Agent enemy = _nearbyBuffer[j];
                    if (enemy != null && enemy.IsActive() && enemy.IsHuman && !enemy.HasMount)
                    {
                        CommonAIComponent eAi = enemy.CommonAIComponent;
                        if (eAi == null || (!eAi.IsRetreating && !eAi.IsPanicked))
                        {
                            Vec2 delta = enemy.Position.AsVec2 - pos;
                            float dSq = delta.LengthSquared;
                            if (dSq < bestDistSq && dSq > 0.001f)
                            {
                                // Only hold spacing against enemies in front sector (dot > 0.20) so flankers don't spin the wall 180°
                                float invLen = 1.0f / (float)Math.Sqrt(dSq);
                                float dot = (delta.x * invLen) * formDir.x + (delta.y * invLen) * formDir.y;
                                if (dot > 0.20f)
                                {
                                    bestDistSq = dSq;
                                    closestFrontEnemy = enemy;
                                }
                            }
                        }
                    }
                }

                if (closestFrontEnemy == null)
                {
                    ReleaseScriptedIfNeeded(agent);
                    continue;
                }

                Vec2 toEnemy = closestFrontEnemy.Position.AsVec2 - pos;
                if (toEnemy.LengthSquared < 0.001f)
                {
                    toEnemy = formDir;
                }
                toEnemy.Normalize();
                float faceAngle = toEnemy.RotationInRadians;

                WorldPosition holdPos = agent.GetWorldPosition();
                if (IsValidNavPos(holdPos))
                {
                    agent.SetScriptedPositionAndDirection(ref holdPos, faceAngle, false, Agent.AIScriptedFrameFlags.DoNotRun);
                    _scriptedAgents.Add(agent.Index);
                }
            }
        }

        private float GetWieldedMeleeReachMeters(Agent agent)
        {
            if (agent != null)
            {
                MissionWeapon w = agent.WieldedWeapon;
                if (!w.IsEmpty && w.CurrentUsageItem != null && w.CurrentUsageItem.IsMeleeWeapon && w.CurrentUsageItem.WeaponLength > 0)
                {
                    return w.CurrentUsageItem.WeaponLength / 100.0f;
                }
            }
            return 1.0f;
        }

        // =====================================================================
        // 2B. SMART SPEAR/SWORD SWITCHING (HYSTERESIS + 4s COOLDOWN)
        // =====================================================================
        private void UpdateSmartMeleeWeaponSelection()
        {
            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            float now = Mission.CurrentTime;
            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent) || agent.Equipment == null)
                {
                    continue;
                }

                if (_projectileHoldPositions.ContainsKey(agent.Formation))
                {
                    continue;
                }

                MissionWeapon wielded = agent.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsRangedWeapon)
                {
                    continue;
                }

                float lastSwitch;
                if (_lastWeaponSwitchTime.TryGetValue(agent.Index, out lastSwitch) && (now - lastSwitch) < 4.0f)
                {
                    continue;
                }

                EquipmentIndex longestSlot = EquipmentIndex.None;
                int longestLen = 0;
                EquipmentIndex shortSlot = EquipmentIndex.None;
                int shortLen = int.MaxValue;

                for (int s = (int)EquipmentIndex.Weapon0; s <= (int)EquipmentIndex.Weapon3; s++)
                {
                    EquipmentIndex slot = (EquipmentIndex)s;
                    MissionWeapon w = agent.Equipment[slot];
                    if (w.IsEmpty || w.Item == null || w.CurrentUsageItem == null)
                    {
                        continue;
                    }
                    if (!w.CurrentUsageItem.IsMeleeWeapon || w.CurrentUsageItem.IsShield || w.CurrentUsageItem.IsRangedWeapon)
                    {
                        continue;
                    }

                    int len = w.CurrentUsageItem.WeaponLength;
                    if (len > longestLen)
                    {
                        longestLen = len;
                        longestSlot = slot;
                    }
                    if (len > 0 && len < shortLen)
                    {
                        shortLen = len;
                        shortSlot = slot;
                    }
                }

                if (longestSlot == EquipmentIndex.None || shortSlot == EquipmentIndex.None || longestSlot == shortSlot || (longestLen - shortLen) < 30)
                {
                    continue;
                }

                Vec2 pos = agent.Position.AsVec2;
                _nearbyBuffer.Clear();
                Mission.GetNearbyEnemyAgents(pos, 5.0f, agent.Team, _nearbyBuffer);

                float closestDistSq = float.MaxValue;
                for (int j = 0; j < _nearbyBuffer.Count; j++)
                {
                    Agent enemy = _nearbyBuffer[j];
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
                EquipmentIndex currentSlot = agent.GetPrimaryWieldedItemIndex();

                if (dist >= 1.8f && currentSlot != longestSlot)
                {
                    agent.TryToWieldWeaponInSlot(longestSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                    _lastWeaponSwitchTime[agent.Index] = now;
                }
                else if (dist < 1.35f && currentSlot == longestSlot)
                {
                    agent.TryToWieldWeaponInSlot(shortSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                    _lastWeaponSwitchTime[agent.Index] = now;
                }
            }
        }

        // =====================================================================
        // 3. COHESION, ANTI-RAMBO & MORALE SCALING
        // =====================================================================
        private void UpdateInfantryCohesionAndMorale(bool isField)
        {
            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            ComputeFormationMainClusters();

            float allySum = 0f;
            int allyTotal = 0;
            int allyWavering = 0;
            float enemySum = 0f;
            int enemyTotal = 0;
            int enemyWavering = 0;

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
                    ReleaseScriptedIfNeeded(agent);
                    RestoreTargetSelectionIfNeeded(agent);
                    continue;
                }

                Formation formation = agent.Formation;
                CommonAIComponent ai = agent.CommonAIComponent;

                int closeAllies;
                int supportAllies;
                AnalyzeNearbyAllies(agent, out closeAllies, out supportAllies);

                Agent anchorAgent = null;
                _formationAnchors.TryGetValue(formation, out anchorAgent);
                float distToRegiment = 0f;
                bool hasValidAnchor = anchorAgent != null && anchorAgent != agent && anchorAgent.IsActive();
                if (hasValidAnchor)
                {
                    distToRegiment = agent.Position.AsVec2.Distance(anchorAgent.Position.AsVec2);
                }

                bool isLooseOrScatter = IsLooseOrScatter(formation);
                float effectiveMaxDrift = Math.Max(MaxRegimentDrift, formation.Width * 0.65f + 10.0f);
                bool farFromRegiment = hasValidAnchor && distToRegiment > effectiveMaxDrift && formation.CountOfUnits > 5;
                bool isCharging = IsFormationCharging(formation);
                bool isolatedFromWall = !isLooseOrScatter && (closeAllies == 0 || supportAllies <= 1);

                if (ai != null)
                {
                    if (!farFromRegiment && supportAllies >= 5 && (isLooseOrScatter || closeAllies >= 1))
                    {
                        float maxBoostedMorale = Math.Max(ai.InitialMorale * 1.25f, 100f);
                        if (ai.Morale < maxBoostedMorale)
                        {
                            ai.Morale = Math.Min(maxBoostedMorale, ai.Morale + SolidWallMoraleBonus);
                        }
                    }

                    bool isPlayerSide = agent.Team != null && (agent.Team.IsPlayerTeam || agent.Team.IsPlayerAlly);
                    if (isPlayerSide)
                    {
                        allySum += ai.Morale;
                        allyTotal++;
                        if (ai.Morale <= WaveringMoraleFloor + 5f)
                        {
                            allyWavering++;
                        }
                    }
                    else
                    {
                        enemySum += ai.Morale;
                        enemyTotal++;
                        if (ai.Morale <= WaveringMoraleFloor + 5f)
                        {
                            enemyWavering++;
                        }
                    }
                }

                if (!isField)
                {
                    continue;
                }

                bool holdFormationLine = false;
                bool targetTooFar = false;
                if (!isLooseOrScatter && !isCharging && EnableRegroupPullBack && !_projectileHoldPositions.ContainsKey(formation))
                {
                    bool driftedFromSlot = false;
                    if (formation.OrderPositionIsValid)
                    {
                        WorldPosition slotPos = formation.GetOrderPositionOfUnit(agent);
                        if (slotPos.IsValid && agent.Position.AsVec2.DistanceSquared(slotPos.AsVec2) > 2.25f)
                        {
                            driftedFromSlot = true;
                        }
                    }

                    Agent currentTarget = agent.GetTargetAgent();
                    if (currentTarget != null && currentTarget.IsActive())
                    {
                        if (agent.Position.AsVec2.DistanceSquared(currentTarget.Position.AsVec2) > 9.0f)
                        {
                            targetTooFar = true;
                        }
                    }

                    holdFormationLine = isolatedFromWall || farFromRegiment || driftedFromSlot;
                }

                if (holdFormationLine)
                {
                    if (!_targetDisabledAgents.Contains(agent.Index))
                    {
                        agent.SetAutomaticTargetSelection(false);
                        _targetDisabledAgents.Add(agent.Index);
                    }
                    if (agent.GetTargetAgent() != null)
                    {
                        agent.InvalidateTargetAgent();
                    }
                }
                else
                {
                    if (targetTooFar && agent.GetTargetAgent() != null)
                    {
                        agent.InvalidateTargetAgent();
                    }
                    RestoreTargetSelectionIfNeeded(agent);
                }

                if (isLooseOrScatter || !EnableCombatSpacing)
                {
                    ReleaseScriptedIfNeeded(agent);
                }
            }

            _allyAvgMorale = allyTotal > 0 ? (allySum / allyTotal) : 0f;
            _allyWaveringCount = allyWavering;
            _enemyAvgMorale = enemyTotal > 0 ? (enemySum / enemyTotal) : 0f;
            _enemyWaveringCount = enemyWavering;
        }

        private void ComputeFormationMainClusters()
        {
            _formationAnchors.Clear();
            var teams = Mission.Teams;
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

                    Agent bestAnchor = FindDensestClusterAgent(form);
                    if (bestAnchor != null)
                    {
                        _formationAnchors[form] = bestAnchor;
                    }
                }
            }
        }

        private Agent FindDensestClusterAgent(Formation formation)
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
                _nearbyBuffer.Clear();
                Mission.GetNearbyAllyAgents(cand.Position.AsVec2, SupportRadius, cand.Team, _nearbyBuffer);
                for (int j = 0; j < _nearbyBuffer.Count; j++)
                {
                    Agent other = _nearbyBuffer[j];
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

        private void AnalyzeNearbyAllies(Agent agent, out int closeAllies, out int supportAllies)
        {
            closeAllies = 0;
            supportAllies = 0;

            Vec2 pos = agent.Position.AsVec2;
            float closeSq = CloseCohesionRadius * CloseCohesionRadius;

            _nearbyBuffer.Clear();
            Mission.GetNearbyAllyAgents(pos, SupportRadius, agent.Team, _nearbyBuffer);

            for (int i = 0; i < _nearbyBuffer.Count; i++)
            {
                Agent other = _nearbyBuffer[i];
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
        // =====================================================================
        private void UpdateFrontlineAndGlobalOdds()
        {
            var agents = Mission.Agents;
            if (agents != null)
            {
                float frontlineSq = FrontlineRadius * FrontlineRadius;
                float supportZoneRadius = Math.Max(FrontlineRadius * 2.0f, 25.0f);

                for (int i = 0; i < agents.Count; i++)
                {
                    Agent agent = agents[i];
                    if (!IsEligibleInfantry(agent))
                    {
                        continue;
                    }

                    int localAllies = 1;
                    int supportZoneAllies = 1;
                    int localEnemies = 0;
                    Vec2 pos = agent.Position.AsVec2;

                    _nearbyBuffer.Clear();
                    Mission.GetNearbyAgents(pos, supportZoneRadius, _nearbyBuffer);

                    for (int j = 0; j < _nearbyBuffer.Count; j++)
                    {
                        Agent other = _nearbyBuffer[j];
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

                    if (localEnemies >= FrontlineMinEnemies &&
                        localEnemies >= localAllies * FrontlineOutnumberRatio &&
                        localEnemies >= supportZoneAllies * FrontlineOutnumberRatio)
                    {
                        CommonAIComponent ai = agent.CommonAIComponent;
                        if (ai != null)
                        {
                            Formation fallbackRegiment = FindHealthyAllyInfantryFormation(agent, agent.Formation);
                            if (fallbackRegiment != null)
                            {
                                ai.Morale = Math.Max(WaveringMoraleFloor, ai.Morale - OverwhelmMoraleShock * 0.5f);
                                agent.Formation = fallbackRegiment;
                                ReleaseScriptedIfNeeded(agent);
                            }
                            else
                            {
                                ai.Morale = Math.Max(0f, ai.Morale - OverwhelmMoraleShock);
                                if (ai.Morale <= 0f)
                                {
                                    ReleaseScriptedIfNeeded(agent);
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
            var teams = Mission.Teams;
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

                int activeCount = CountActiveNonRetreating(team);
                if (team.Side == BattleSideEnum.Attacker)
                {
                    attackerCount += activeCount;
                }
                else if (team.Side == BattleSideEnum.Defender)
                {
                    defenderCount += activeCount;
                }
            }

            if (attackerCount > 0 && attackerCount <= GlobalRoutMaxAllies && defenderCount >= 20 && defenderCount >= attackerCount * GlobalRoutRatio)
            {
                RoutSide(BattleSideEnum.Attacker);
            }
            else if (defenderCount > 0 && defenderCount <= GlobalRoutMaxAllies && attackerCount >= 20 && attackerCount >= defenderCount * GlobalRoutRatio)
            {
                RoutSide(BattleSideEnum.Defender);
            }
        }

        private Formation FindHealthyAllyInfantryFormation(Agent agent, Formation currentFormation)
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
                Formation f = formations[i];
                if (f != null &&
                    f != currentFormation &&
                    f.CountOfUnits > bestCount &&
                    f.QuerySystem != null &&
                    f.QuerySystem.IsInfantryFormation &&
                    _formationAnchors.ContainsKey(f))
                {
                    bestCount = f.CountOfUnits;
                    bestForm = f;
                }
            }

            return bestForm;
        }

        // =====================================================================
        // 5. OPTIONAL WIDTH MATCHING & EVENT+PROXIMITY SHIELDWALL CHECK
        // =====================================================================
        private void UpdateFormationWidthMatching()
        {
            var teams = Mission.Teams;
            if (teams == null)
            {
                return;
            }

            float now = Mission.CurrentTime;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid)
                {
                    continue;
                }

                int opposingCount;
                float opposingInfantryWidth = GetLargestOpposingInfantryWidth(team.Side, out opposingCount);
                if (opposingInfantryWidth <= 0f)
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
                        !form.IsAIControlled ||
                        form.CountOfUnits < 10 ||
                        form.QuerySystem == null ||
                        !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    if (form.CountOfUnits > opposingCount * 1.10f && form.Width >= opposingInfantryWidth)
                    {
                        continue;
                    }

                    if (form.CountOfUnits < opposingCount * 0.55f)
                    {
                        continue;
                    }

                    float minW = form.MinimumWidth;
                    float maxSafeW = Math.Max(minW, form.MaximumWidth * WidthMatchDepthFactor);
                    float targetW = opposingInfantryWidth;
                    if (targetW < minW) targetW = minW;
                    else if (targetW > maxSafeW) targetW = maxSafeW;

                    float lastWChange;
                    _lastWidthChangeTime.TryGetValue(form, out lastWChange);
                    if (now - lastWChange >= 6.0f && Math.Abs(form.Width - targetW) > 5.0f)
                    {
                        form.SetFormOrder(FormOrder.FormOrderCustom(targetW), true);
                        _lastWidthChangeTime[form] = now;
                    }
                }
            }
        }

        private bool ShouldHoldShieldWallNow(Formation form, float now)
        {
            if (form == null || form.Team == null || form.QuerySystem == null)
            {
                return false;
            }

            // Event-driven: raised immediately if actually taking missile hits
            float underFireUntil;
            if (_underMissileFireUntil.TryGetValue(form, out underFireUntil) && now <= underFireUntil)
            {
                return true;
            }

            Vec2 myPos = form.QuerySystem.AverageAllyPosition;
            float infDistSq = ShieldWallInfantryTriggerDist * ShieldWallInfantryTriggerDist;
            float rangedDistSq = ShieldWallRangedTriggerDist * ShieldWallRangedTriggerDist;

            var teams = Mission.Teams;
            if (teams == null)
            {
                return false;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team enemyTeam = teams[t];
                if (enemyTeam == null || !enemyTeam.IsValid || enemyTeam.Side == form.Team.Side)
                {
                    continue;
                }

                var enemyForms = enemyTeam.FormationsIncludingEmpty;
                if (enemyForms == null)
                {
                    continue;
                }

                for (int f = 0; f < enemyForms.Count; f++)
                {
                    Formation ef = enemyForms[f];
                    if (ef == null || ef.CountOfUnits <= 0 || ef.QuerySystem == null)
                    {
                        continue;
                    }

                    float dSq = myPos.DistanceSquared(ef.QuerySystem.AverageAllyPosition);
                    if (ef.QuerySystem.IsRangedFormation || ef.QuerySystem.IsRangedCavalryFormation)
                    {
                        if (dSq <= rangedDistSq)
                        {
                            return true;
                        }
                    }
                    else if (ef.QuerySystem.IsInfantryFormation)
                    {
                        if (dSq <= infDistSq)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private float GetLargestOpposingInfantryWidth(BattleSideEnum mySide, out int bestCount)
        {
            var teams = Mission.Teams;
            float bestWidth = 0f;
            bestCount = 0;

            for (int t = 0; t < teams.Count; t++)
            {
                Team other = teams[t];
                if (other == null || !other.IsValid || other.Side == mySide)
                {
                    continue;
                }

                var formations = other.FormationsIncludingEmpty;
                if (formations == null)
                {
                    continue;
                }

                for (int f = 0; f < formations.Count; f++)
                {
                    Formation form = formations[f];
                    if (form != null &&
                        form.CountOfUnits > bestCount &&
                        form.QuerySystem != null &&
                        form.QuerySystem.IsInfantryFormation &&
                        form.Width > 0f)
                    {
                        bestCount = form.CountOfUnits;
                        bestWidth = form.Width;
                    }
                }
            }

            return bestWidth;
        }

        private void DrawMoraleBarHud()
        {
            try
            {
                Imgui.BeginMainThreadScope();
                Imgui.Begin("Infantry Morale (SolidWall)");
                float allyNorm = Math.Max(0f, Math.Min(1f, _allyAvgMorale / 100f));
                float enemyNorm = Math.Max(0f, Math.Min(1f, _enemyAvgMorale / 100f));
                Imgui.Text(string.Format("Allies: {0:F0}% | Wavering: {1}", _allyAvgMorale, _allyWaveringCount));
                Imgui.ProgressBar(allyNorm);
                Imgui.Text(string.Format("Enemies: {0:F0}% | Wavering: {1}", _enemyAvgMorale, _enemyWaveringCount));
                Imgui.ProgressBar(enemyNorm);
                Imgui.End();
                Imgui.EndMainThreadScope();
            }
            catch
            {
            }
        }

        private int CountActiveNonRetreating(Team team)
        {
            int count = 0;
            var activeAgents = team.ActiveAgents;
            if (activeAgents == null)
            {
                return 0;
            }

            for (int i = 0; i < activeAgents.Count; i++)
            {
                Agent a = activeAgents[i];
                if (a != null && a.IsActive() && a.IsHuman)
                {
                    CommonAIComponent ai = a.CommonAIComponent;
                    if (ai == null || (!ai.IsRetreating && !ai.IsPanicked))
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private void RoutSide(BattleSideEnum side)
        {
            var teams = Mission.Teams;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side != side)
                {
                    continue;
                }

                var activeAgents = team.ActiveAgents;
                if (activeAgents == null)
                {
                    continue;
                }

                for (int i = 0; i < activeAgents.Count; i++)
                {
                    Agent a = activeAgents[i];
                    if (a != null && a.IsActive() && a.IsHuman && a.IsAIControlled && !a.IsMainAgent)
                    {
                        ReleaseScriptedIfNeeded(a);
                        CommonAIComponent ai = a.CommonAIComponent;
                        if (ai != null && !ai.IsRetreating && !ai.IsPanicked)
                        {
                            ai.Morale = 0f;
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

        private MovementOrder.MovementOrderEnum GetMovementOrderEnum(Formation formation)
        {
            if (formation == null || MovementOrderField == null)
            {
                return MovementOrder.MovementOrderEnum.Invalid;
            }
            object val = MovementOrderField.GetValue(formation);
            if (!(val is MovementOrder))
            {
                return MovementOrder.MovementOrderEnum.Invalid;
            }
            return ((MovementOrder)val).OrderEnum;
        }

        private bool IsLooseOrScatter(Formation formation)
        {
            if (formation == null)
            {
                return false;
            }
            var arr = formation.ArrangementOrder.OrderEnum;
            return arr == ArrangementOrder.ArrangementOrderEnum.Loose ||
                   arr == ArrangementOrder.ArrangementOrderEnum.Scatter;
        }

        private bool IsFormationCharging(Formation formation)
        {
            var e = GetMovementOrderEnum(formation);
            return e == MovementOrder.MovementOrderEnum.Charge ||
                   e == MovementOrder.MovementOrderEnum.ChargeToTarget;
        }

        private bool IsEligibleInfantry(Agent agent)
        {
            if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent)
            {
                return false;
            }

            if (agent.Team == null || !agent.Team.IsValid || agent.HasMount || agent.IsRangedCached)
            {
                return false;
            }

            if (agent.IsDetachedFromFormation || agent.IsUsingGameObject)
            {
                return false;
            }

            CommonAIComponent ai = agent.CommonAIComponent;
            if (ai == null || ai.IsRetreating || ai.IsPanicked)
            {
                return false;
            }

            Formation formation = agent.Formation;
            if (formation == null || formation.QuerySystem == null || !formation.QuerySystem.IsInfantryFormation)
            {
                return false;
            }

            return true;
        }

        private bool IsValidNavPos(WorldPosition pos)
        {
            return pos.IsValid && pos.GetNavMesh() != UIntPtr.Zero;
        }

        private void ReleaseScriptedIfNeeded(Agent agent)
        {
            if (agent != null && _scriptedAgents.Contains(agent.Index))
            {
                _scriptedAgents.Remove(agent.Index);
                if (agent.IsActive() && agent.IsAIControlled)
                {
                    agent.SetScriptedFlags(Agent.AIScriptedFrameFlags.None);
                    agent.DisableScriptedMovement();
                }
            }
        }

        private void RestoreTargetSelectionIfNeeded(Agent agent)
        {
            if (agent != null && _targetDisabledAgents.Contains(agent.Index))
            {
                _targetDisabledAgents.Remove(agent.Index);
                if (agent.IsActive() && agent.IsAIControlled)
                {
                    agent.SetAutomaticTargetSelection(true);
                }
            }
        }

        private void LogErrorOnce(Exception ex)
        {
            if (_hasLoggedError)
            {
                return;
            }
            _hasLoggedError = true;
            SubModule.Log("ERROR: " + ex);
        }
    }
}
