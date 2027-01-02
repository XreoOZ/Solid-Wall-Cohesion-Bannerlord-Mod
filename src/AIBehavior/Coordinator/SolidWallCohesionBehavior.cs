using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using static SolidWallCohesion.FormationState;

namespace SolidWallCohesion
{
    public class SolidWallCohesionBehavior : MissionBehavior
    {
        private const float PostDeploymentDelay = 1.0f;
        private const float PlayerEngageInterval = 0.25f;
        private const float CohesionCheckInterval = 0.50f;
        private const float OddsCheckInterval = 1.00f;
        private const float WidthSyncInterval = 2.00f;

        private const float OverwhelmMoraleShock = 18.0f;

        private static ModSettings Cfg
        {
            get { return ModSettings.Instance; }
        }

        private static bool EnableMod { get { return Cfg == null || Cfg.EnableMod; } }
        private static bool EnableRegroupPullBack { get { return Cfg == null || Cfg.EnableRegroupPullBack; } }
        private static bool EnableWidthMatching { get { return Cfg == null || Cfg.EnableWidthMatching; } }
        private static bool EnableAIAutoShieldWall { get { return Cfg == null || Cfg.EnableAIAutoShieldWall; } }
        private static bool EnableOverwhelmRout { get { return Cfg == null || Cfg.EnableOverwhelmRout; } }
        private static bool EnableCombatSpacing { get { return Cfg == null || Cfg.EnableCombatSpacing; } }
        private static bool ShowMoraleBar { get { return Cfg != null && Cfg.ShowMoraleBar; } }
        private static bool PreferLongestWeaponReach { get { return Cfg == null || Cfg.PreferLongestMeleeWeapon; } }
        private static bool AggressiveShieldWallCombat { get { return Cfg == null || Cfg.AggressiveShieldWallCombat; } }
        private static bool EnableAntiChargeWall { get { return Cfg == null || Cfg.EnableAntiChargeWall; } }
        private static bool EnableOrganicWaveFrontline { get { return Cfg == null || Cfg.EnableOrganicWaveFrontline; } }
        private static float ChargeExhaustionMoraleShock { get { return Cfg != null ? Cfg.ChargeExhaustionMoraleShock : 1.0f; } }
        internal static bool EnableAIArcherAutoSkirmish { get { return Cfg == null || Cfg.EnableAIArcherAutoSkirmish; } }
        internal static bool EnableInfantryAutoSkirmish { get { return Cfg == null || Cfg.EnableInfantryAutoSkirmish; } }
        private static float SkirmishArcherInfantryDist { get { return Cfg != null ? Cfg.GetArcherInfantrySkirmishDist() : 35.0f; } }
        private static float SkirmishArcherCavalryDist { get { return Cfg != null ? Cfg.GetArcherCavalrySkirmishDist() : 60.0f; } }

        internal const byte WallStatusNeutral = 0;
        internal const byte WallStatusDisciplinedLine = 1;
        internal const byte WallStatusBracedShieldWall = 2;
        internal const byte WallStatusRecklessCharger = 3;

        private static float CloseCohesionRadius { get { return Cfg != null ? Cfg.CloseCohesionRadius : 3.0f; } }
        private static float SupportRadius { get { return Cfg != null ? Cfg.SupportRadius : 10.0f; } }
        private static float MaxRegimentDrift { get { return Cfg != null ? Cfg.MaxRegimentDrift : 18.0f; } }
        private static float WaveringMoraleFloor { get { return Cfg != null ? Cfg.WaveringMoraleFloor : 25.0f; } }
        private static float SolidWallMoraleBonus { get { return Cfg != null ? Cfg.SolidWallMoraleBonus : 2.0f; } }

        private static float FrontlineRadius { get { return Cfg != null ? Cfg.FrontlineRadius : 12.0f; } }
        private static int FrontlineOutnumberRatio { get { return Cfg != null ? Cfg.FrontlineOutnumberRatio : 2; } }
        private static int GlobalRoutRatio { get { return Cfg != null ? Cfg.GlobalRoutRatio : 3; } }
        private static float WidthMatchDepthFactor { get { return Cfg != null ? Cfg.WidthMatchDepthFactor : 0.40f; } }

        // Thread-safe caches read by MovementOrder.GetPositionAux (worker threads) and BehaviorSolidWallInfantry
        internal static readonly ConcurrentDictionary<Formation, float> UnderMissileFireUntil =
            new ConcurrentDictionary<Formation, float>();
        internal static readonly ConcurrentDictionary<int, byte> AgentsInShieldWallMelee =
            new ConcurrentDictionary<int, byte>();
        internal static readonly ConcurrentDictionary<Formation, float> LastFormationMeleeContactTime =
            new ConcurrentDictionary<Formation, float>();
        internal static readonly ConcurrentDictionary<Formation, float> LastFormationMeleeAttackTime =
            new ConcurrentDictionary<Formation, float>();
        internal static readonly ConcurrentDictionary<int, byte> AgentWallStatus =
            new ConcurrentDictionary<int, byte>();
        internal static readonly ConcurrentDictionary<int, byte> AgentsBoggedOnWall =
            new ConcurrentDictionary<int, byte>();
        // bit 0x80 = interior (shoulder-supported); low bits = rear supporter count (0..2)
        internal static readonly ConcurrentDictionary<int, byte> AgentWallSupport =
            new ConcurrentDictionary<int, byte>();
        internal static readonly ConcurrentDictionary<Formation, List<float>> FormationRecentKills =
            new ConcurrentDictionary<Formation, List<float>>();
        internal static readonly ConcurrentDictionary<Formation, List<float>> FormationRecentLosses =
            new ConcurrentDictionary<Formation, List<float>>();
        internal static readonly ConcurrentDictionary<Formation, byte> WithdrawingFormations =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, byte> SkirmishingFormations =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, byte> SkirmishStartedWithAmmo =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, byte> AutoSkirmishInitialized =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, byte> UserManuallyDisabledSkirmish =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, float> SkirmishDisabledAtTime =
            new ConcurrentDictionary<Formation, float>();
        internal static readonly ConcurrentDictionary<Formation, byte> HoldFireAimFormations =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Formation, float> VolleyFireReleaseUntil =
            new ConcurrentDictionary<Formation, float>();
        internal enum TeamTacticalScenario
        {
            None,
            ArcherVolleyDuel,
            InfantryPushUnderArchers,
            CounterChargeBrace,
            FlankAndPin,
            DefensiveAttrition
        }

        internal enum ArcherScreenPhase
        {
            None,
            PassThroughForward,
            VolleyInFront,
            PassThroughRetreat
        }

        internal static readonly ConcurrentDictionary<Formation, byte> UseMeleeFormations =
            new ConcurrentDictionary<Formation, byte>();
        internal static readonly ConcurrentDictionary<Team, TeamTacticalScenario> TeamScenarios =
            new ConcurrentDictionary<Team, TeamTacticalScenario>();
        internal static readonly ConcurrentDictionary<Team, ArcherScreenPhase> TeamArcherPhases =
            new ConcurrentDictionary<Team, ArcherScreenPhase>();
        internal static readonly Dictionary<Formation, float> ArcherVolleyHoldUntil =
            new Dictionary<Formation, float>();
        internal static readonly Dictionary<Team, float> VolleyStallSince =
            new Dictionary<Team, float>();
        internal static readonly Dictionary<Team, int> VolleyLastArcherAmmo =
            new Dictionary<Team, int>();
        internal static readonly Dictionary<Team, float> VolleyStallCooldownUntil =
            new Dictionary<Team, float>();
        internal static readonly Dictionary<Formation, float> FreeFireSalvoNextSyncTime =
            new Dictionary<Formation, float>();
        internal static readonly Dictionary<Formation, float> FreeFireSalvoReleaseTime =
            new Dictionary<Formation, float>();
        internal static readonly Dictionary<int, float> ScavengingAgents = new Dictionary<int, float>();
        internal static readonly HashSet<int> HoldFireSuppressedAgents = new HashSet<int>();
        internal static readonly object KillLossLock = new object();

        private float _postDeployTimer;
        private float _playerEngageTimer;
        private float _cohesionTimer;
        private float _oddsTimer;
        private float _widthSyncTimer;
        private float _skirmishTimer;
        private float _deploySkirmishInitTimer;
        private float _holdFireTimer;
        private float _rankSortTimer;
        private float _scenarioTimer;
        private float _scavengeTimer;
        private bool _hasLoggedError;
        private OrderController _subscribedOrderController;
        private readonly BattleWarcriesFeature _battleWarcries = new BattleWarcriesFeature();
        private readonly FormationManagementFeature _formationManagement = new FormationManagementFeature();

        internal float _allyAvgMorale = 100f;
        internal float _enemyAvgMorale = 100f;
        internal int _allyWaveringCount;
        internal int _enemyWaveringCount;
        internal int _allyWallCount;
        internal int _allyChargingIntoWallCount;
        internal int _enemyWallCount;
        internal int _enemyChargingIntoWallCount;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();
        private readonly HashSet<Formation> _playerEngagingFormations = new HashSet<Formation>();
        private readonly Dictionary<Formation, WorldPosition> _playerEngageLastPos = new Dictionary<Formation, WorldPosition>();
        private readonly Dictionary<Formation, float> _playerEngageHoldStart = new Dictionary<Formation, float>();
        private readonly HashSet<Formation> _playerClashAnchored = new HashSet<Formation>();
        private readonly Dictionary<Formation, float> _playerClashLastContact = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, float> _skirmishVolleyPauseUntil = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, WorldPosition> _skirmishLastPos = new Dictionary<Formation, WorldPosition>();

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
            InfantryRoleFormationFeature.InitializeTeams(Mission);
            InfantryRoleFormationFeature.Update(Mission);
            EnsureAllFormationsHaveSolidWallBehavior();
            CombatSpacingFeature.Refresh(Mission, PreferLongestWeaponReach);
            SkirmishAndHoldFireFeature.InitializeDefaultSkirmishFormations(Mission, EnableMod, Cfg);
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
        private void EnsureAllFormationsHaveSolidWallBehavior()
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }
            try
            {
                var teams = Mission.Teams;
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
                        AIInfantryBehaviorGuard.EnsureSolidWallBehaviorAdded(forms[f]);
                    }
                }
            }
            catch
            {
            }
        }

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

                    if (orderType == OrderType.AIControlOn &&
                        (InfantryRoleFormationFeature.IsRoleFormation(form) ||
                         (form.QuerySystem != null && form.QuerySystem.IsInfantryFormation)))
                    {
                        InfantryRoleFormationFeature.InitializeDelegatedTeam(form.Team);
                        EnsureAllFormationsHaveSolidWallBehavior();
                    }

                    if (orderType == OrderType.Advance &&
                        EnableCombatSpacing &&
                        Mission != null &&
                        Mission.IsFieldBattle &&
                        form.QuerySystem != null &&
                        form.QuerySystem.IsInfantryFormation &&
                        !FormationFeatureHelpers.IsLooseOrScatter(form))
                    {
                        _playerEngagingFormations.Add(form);
                        _playerClashAnchored.Remove(form);
                        _playerEngageLastPos.Remove(form);
                        if (EnableInfantryAutoSkirmish &&
                            form.Team != null &&
                            form.Team.IsPlayerTeam &&
                            InfantryRoleFormationFeature.HasRoleFormations(form.Team) &&
                            !InfantryRoleFormationFeature.IsRoleFormation(form) &&
                            form.QuerySystem != null &&
                            form.QuerySystem.IsInfantryFormation &&
                            BehaviorSolidWallInfantry.HasThrownAmmoForSkirmishStart(form))
                        {
                            SetFormationSkirmishing(form, true);
                        }
                        // Apply IMMEDIATELY on the exact same frame (0ms delay) so spamming Engage
                        // never lets Vanilla Advance creep forward into kissing range!
                        ApplySinglePlayerEngageWall(form);
                    }
                    else if (orderType == OrderType.Move ||
                             orderType == OrderType.MoveToLineSegment ||
                             orderType == OrderType.MoveToLineSegmentWithHorizontalLayout ||
                             orderType == OrderType.Charge ||
                             orderType == OrderType.ChargeWithTarget ||
                             orderType == OrderType.FallBack ||
                             orderType == OrderType.StandYourGround ||
                             orderType == OrderType.FollowMe ||
                             orderType == OrderType.Retreat ||
                             orderType == OrderType.AIControlOn ||
                             orderType == OrderType.ArrangementLoose ||
                             orderType == OrderType.ArrangementScatter)
                    {
                        _playerEngagingFormations.Remove(form);
                        _playerEngageLastPos.Remove(form);
                        _playerEngageHoldStart.Remove(form);
                        _playerClashAnchored.Remove(form);
                        _playerClashLastContact.Remove(form);
                    }

                    if (orderType == OrderType.Charge ||
                        orderType == OrderType.ChargeWithTarget ||
                        orderType == OrderType.FallBack ||
                        orderType == OrderType.Retreat)
                    {
                        SetFormationSkirmishing(form, false);
                        _skirmishVolleyPauseUntil.Remove(form);
                        _skirmishLastPos.Remove(form);
                    }
                    else if (orderType == OrderType.AIControlOn &&
                             !InfantryRoleFormationFeature.IsRoleFormation(form) &&
                             !IsFormationSkirmishing(form) &&
                             form.QuerySystem != null)
                    {
                        byte ignoredManual;
                        UserManuallyDisabledSkirmish.TryRemove(form, out ignoredManual);
                        if ((EnableAIArcherAutoSkirmish && form.QuerySystem.IsRangedFormation && SkirmishAndHoldFireFeature.FormationHasRangedAmmo(form)) ||
                            (EnableInfantryAutoSkirmish &&
                             !InfantryRoleFormationFeature.IsProtectedDelegatedTeam(form.Team) &&
                             form.QuerySystem.IsInfantryFormation &&
                             BehaviorSolidWallInfantry.HasThrownAmmoForSkirmishStart(form)))
                        {
                            SetFormationSkirmishing(form, true);
                        }
                    }

                    if (orderType == OrderType.FireAtWill)
                    {
                        SetFormationFireAtWill(form);
                    }

                    if (orderType == OrderType.FallBack)
                    {
                        // Keep shields pointed directly at the enemy while falling back
                        if (form.QuerySystem != null &&
                            form.QuerySystem.IsInfantryFormation &&
                            form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                        {
                            form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                        }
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
                        UnderMissileFireUntil[form] = Mission.CurrentTime + 8.0f;
                    }
                }
            }
            catch
            {
            }
        }

        public override void OnMeleeHit(Agent attacker, Agent victim, bool isCanceled, AttackCollisionData collisionData)
        {
            base.OnMeleeHit(attacker, victim, isCanceled, collisionData);
            if (isCanceled || !EnableMod || Mission == null || !Mission.IsDeploymentFinished)
            {
                return;
            }

            try
            {
                float now = Mission.CurrentTime;
                if (attacker != null && attacker.IsHuman && attacker.Formation != null)
                {
                    LastFormationMeleeContactTime[attacker.Formation] = now;
                    LastFormationMeleeAttackTime[attacker.Formation] = now;
                }
                if (victim != null && victim.IsHuman && victim.Formation != null)
                {
                    LastFormationMeleeContactTime[victim.Formation] = now;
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
                if (Mission != null && Mission.IsFieldBattle && Mission.IsDeploymentFinished && affectedAgent.IsHuman)
                {
                    float now = Mission.CurrentTime;
                    lock (KillLossLock)
                    {
                        if (affectedAgent.Formation != null)
                        {
                            List<float> losses = FormationRecentLosses.GetOrAdd(affectedAgent.Formation, delegate { return new List<float>(16); });
                            losses.Add(now);
                        }

                        if (affectorAgent != null &&
                            affectorAgent.IsHuman &&
                            affectorAgent.Formation != null &&
                            affectorAgent.Team != null &&
                            affectedAgent.Team != null &&
                            affectorAgent.Team.Side != affectedAgent.Team.Side)
                        {
                            List<float> kills = FormationRecentKills.GetOrAdd(affectorAgent.Formation, delegate { return new List<float>(16); });
                            kills.Add(now);
                        }
                    }
                }

                _battleWarcries.OnAgentRemoved(affectedAgent.Index);
                byte ignored;
                AgentsInShieldWallMelee.TryRemove(affectedAgent.Index, out ignored);
                AgentWallStatus.TryRemove(affectedAgent.Index, out ignored);
                AgentsBoggedOnWall.TryRemove(affectedAgent.Index, out ignored);
                AgentWallSupport.TryRemove(affectedAgent.Index, out ignored);
            }
        }

        private void ResetState()
        {
            _postDeployTimer = 0f;
            _playerEngageTimer = 0f;
            _cohesionTimer = 0f;
            _oddsTimer = 0f;
            _widthSyncTimer = 0f;
            _battleWarcries.Reset();
            _hasLoggedError = false;
            _nearbyBuffer.Clear();
            _formationAnchors.Clear();
            _formationManagement.Reset();
            _playerEngagingFormations.Clear();
            _playerEngageLastPos.Clear();
            _playerEngageHoldStart.Clear();
            _playerClashAnchored.Clear();
            _playerClashLastContact.Clear();
            _skirmishVolleyPauseUntil.Clear();
            _skirmishLastPos.Clear();
            AutoSkirmishInitialized.Clear();
            _skirmishTimer = 0f;
            _deploySkirmishInitTimer = 0f;
            _holdFireTimer = 0f;
            _rankSortTimer = 0f;
            _scenarioTimer = 0f;
            _scavengeTimer = 0f;
            CombatSpacingFeature.Reset();
            UnderMissileFireUntil.Clear();
            AgentsInShieldWallMelee.Clear();
            LastFormationMeleeContactTime.Clear();
            LastFormationMeleeAttackTime.Clear();
            AgentWallStatus.Clear();
            AgentsBoggedOnWall.Clear();
            AgentWallSupport.Clear();
            FormationAdvantageSystem.Clear();
            WithdrawingFormations.Clear();
            SkirmishingFormations.Clear();
            SkirmishStartedWithAmmo.Clear();
            UserManuallyDisabledSkirmish.Clear();
            SkirmishDisabledAtTime.Clear();
            HoldFireAimFormations.Clear();
            VolleyFireReleaseUntil.Clear();
            UseMeleeFormations.Clear();
            HoldFireSuppressedAgents.Clear();
            TeamScenarios.Clear();
            TeamArcherPhases.Clear();
            ArcherVolleyHoldUntil.Clear();
            VolleyStallSince.Clear();
            VolleyLastArcherAmmo.Clear();
            VolleyStallCooldownUntil.Clear();
            FreeFireSalvoNextSyncTime.Clear();
            FreeFireSalvoReleaseTime.Clear();
            ScavengingAgents.Clear();
            InfantryRoleFormationFeature.Reset();
            lock (KillLossLock)
            {
                FormationRecentKills.Clear();
                FormationRecentLosses.Clear();
            }
            _allyWallCount = 0;
            _allyChargingIntoWallCount = 0;
            _enemyWallCount = 0;
            _enemyChargingIntoWallCount = 0;
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);

            if (Mission == null || !EnableMod)
            {
                return;
            }

            if (Mission.Mode == MissionMode.Deployment && !Mission.IsDeploymentFinished)
            {
                if (Mission.IsFieldBattle)
                {
                    _deploySkirmishInitTimer += dt;
                    if (_deploySkirmishInitTimer >= 0.25f)
                    {
                        _deploySkirmishInitTimer = 0f;
                        SkirmishAndHoldFireFeature.InitializeDefaultSkirmishFormations(Mission, EnableMod, Cfg);
                    }
                }
                return;
            }

            if (Mission.Mode != MissionMode.Battle || !Mission.IsDeploymentFinished)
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
                if (isField)
                {
                    SkirmishAndHoldFireFeature.InitializeDefaultSkirmishFormations(Mission, EnableMod, Cfg);
                }
                _postDeployTimer += dt;
                return;
            }

            try
            {
                _playerEngageTimer += dt;
                if (_playerEngageTimer >= PlayerEngageInterval)
                {
                    _playerEngageTimer = 0f;
                    if (isField && EnableCombatSpacing && _playerEngagingFormations.Count > 0)
                    {
                        UpdatePlayerEngageWallSpacing();
                    }
                }

                _cohesionTimer += dt;
                if (_cohesionTimer >= CohesionCheckInterval)
                {
                    _cohesionTimer = 0f;
                    if (isField)
                    {
                        CombatSpacingFeature.Refresh(Mission, PreferLongestWeaponReach);
                    }
                    InfantryCohesionFeature.Update(this, Mission, isField, _nearbyBuffer, _formationAnchors, Cfg);
                }

                _oddsTimer += dt;
                if (_oddsTimer >= OddsCheckInterval)
                {
                    _oddsTimer = 0f;
                    if (isField && EnableOverwhelmRout)
                    {
                        OverwhelmRoutingFeature.Update(
                            Mission,
                            _nearbyBuffer,
                            _formationAnchors,
                            FrontlineRadius,
                            FrontlineOutnumberRatio,
                            WaveringMoraleFloor,
                            OverwhelmMoraleShock,
                            GlobalRoutRatio);
                    }
                }

                _widthSyncTimer += dt;
                if (_widthSyncTimer >= WidthSyncInterval)
                {
                    _widthSyncTimer = 0f;
                    if (isField)
                    {
                        _formationManagement.EnforceMinimumThreeRanks(Mission);
                        if (EnableWidthMatching)
                        {
                            _formationManagement.UpdateWidthMatching(Mission, WidthMatchDepthFactor);
                        }
                    }
                }

                _battleWarcries.Tick(dt, Mission, Cfg == null || Cfg.EnableBattleWarcries);

                _skirmishTimer += dt;
                if (_skirmishTimer >= 0.25f)
                {
                    _skirmishTimer = 0f;
                    InfantryRoleFormationFeature.Update(Mission);
                    if (SkirmishingFormations.Count > 0 || (isField && (EnableAIArcherAutoSkirmish || EnableInfantryAutoSkirmish)))
                    {
                        SkirmishAndHoldFireFeature.UpdateSkirmishingFormations(
                            Mission,
                            isField,
                            Cfg,
                            _skirmishVolleyPauseUntil,
                            _skirmishLastPos);
                    }

                    // Crisp 0.25s check for ArcherVolleyHoldUntil so synchronized volleys fire on time
                    // (instead of drifting up to +1.5s waiting for _scenarioTimer!)
                    if (isField && ArcherVolleyHoldUntil.Count > 0)
                    {
                        float nowVolley = Mission.CurrentTime;
                        List<Formation> readyToFire = null;
                        foreach (KeyValuePair<Formation, float> vk in ArcherVolleyHoldUntil)
                        {
                            if (vk.Key == null || vk.Key.CountOfUnits <= 0 || nowVolley >= vk.Value)
                            {
                                if (readyToFire == null) readyToFire = new List<Formation>();
                                readyToFire.Add(vk.Key);
                            }
                        }
                        if (readyToFire != null)
                        {
                            for (int ri = 0; ri < readyToFire.Count; ri++)
                            {
                                Formation rf = readyToFire[ri];
                                ArcherVolleyHoldUntil.Remove(rf);
                                if (rf != null && rf.CountOfUnits > 0 && rf.IsAIControlled && IsFormationHoldFireAim(rf))
                                {
                                    TriggerSynchronizedVolleyFire(rf);
                                }
                            }
                        }
                    }

                    if (isField)
                    {
                        ArcherSupportFeature.UpdateFreeFireSynchronizedSalvos(Mission, _nearbyBuffer, Mission.CurrentTime);
                    }
                }

                // Process synchronized volley timers & keep bows drawn every frame (ZERO sword-flicker!)
                if (VolleyFireReleaseUntil.Count > 0)
                {
                    float nowTime = Mission.CurrentTime;
                    List<Formation> finishVolley = null;
                    foreach (KeyValuePair<Formation, float> vk in VolleyFireReleaseUntil)
                    {
                        if (vk.Key == null || vk.Key.CountOfUnits <= 0 || nowTime >= vk.Value)
                        {
                            if (finishVolley == null) finishVolley = new List<Formation>();
                            finishVolley.Add(vk.Key);
                        }
                    }
                    if (finishVolley != null)
                    {
                        for (int vi = 0; vi < finishVolley.Count; vi++)
                        {
                            Formation vf = finishVolley[vi];
                            float ignoredTime;
                            VolleyFireReleaseUntil.TryRemove(vf, out ignoredTime);
                            if (vf != null && vf.CountOfUnits > 0)
                            {
                                if (vf.IsAIControlled)
                                {
                                    TeamTacticalScenario sc;
                                    if (vf.Team != null &&
                                        TeamScenarios.TryGetValue(vf.Team, out sc) &&
                                        (sc == TeamTacticalScenario.ArcherVolleyDuel || sc == TeamTacticalScenario.DefensiveAttrition))
                                    {
                                        SetFormationHoldFireAim(vf);
                                        ArcherVolleyHoldUntil[vf] = nowTime + 1.8f;
                                    }
                                    else
                                    {
                                        SetFormationFireAtWill(vf);
                                        ArcherVolleyHoldUntil.Remove(vf);
                                    }
                                }
                                else
                                {
                                    SetFormationHoldFireAim(vf);
                                }
                            }
                        }
                    }
                }

                if (HoldFireAimFormations.Count > 0 || HoldFireSuppressedAgents.Count > 0)
                {
                    _holdFireTimer += dt;
                    if (_holdFireTimer >= 0.20f)
                    {
                        _holdFireTimer = 0f;
                        SkirmishAndHoldFireFeature.UpdateHoldFireKeepBowsReady(Mission, _nearbyBuffer);
                    }
                }
                else
                {
                    _holdFireTimer = 0f;
                }

                if (isField)
                {
                    float nowTime = Mission.CurrentTime;
                    _rankSortTimer += dt;
                    if (_rankSortTimer >= 3.0f)
                    {
                        _rankSortTimer = 0f;
                        RankSortingFeature.Update(Mission, nowTime);
                    }

                    _scenarioTimer += dt;
                    if (_scenarioTimer >= 1.5f)
                    {
                        _scenarioTimer = 0f;
                        TeamTacticalScenariosFeature.Update(Mission, nowTime);
                    }

                    _scavengeTimer += dt;
                    if (_scavengeTimer >= 2.0f)
                    {
                        _scavengeTimer = 0f;
                        ArcherSupportFeature.UpdateSafeArcherScavenging(Mission, _nearbyBuffer, nowTime);
                    }
                }

                if (ShowMoraleBar)
                {
                    MoraleHudFeature.Draw(
                        _allyAvgMorale,
                        _allyWaveringCount,
                        _allyWallCount,
                        _allyChargingIntoWallCount,
                        _enemyAvgMorale,
                        _enemyWaveringCount,
                        _enemyWallCount,
                        _enemyChargingIntoWallCount,
                        EnableAntiChargeWall);
                }

                InfantryRoleHudFeature.Draw(Mission);
            }
            catch (Exception ex)
            {
                LogErrorOnce(ex);
            }
        }

        // =====================================================================
        // 0. PLAYER ENGAGE (F1-F4) CLAMP: PARALLEL WALL + TRUE FRONT GAP + 0ms HOLD
        //    (Zero MovementOrder struct Harmony patches -> 100% crash-safe on v1.5.8!)
        // =====================================================================
        private void UpdatePlayerEngageWallSpacing()
        {
            if (Mission == null || Mission.Scene == null || _playerEngagingFormations.Count == 0)
            {
                return;
            }

            List<Formation> toRemove = null;
            foreach (Formation form in _playerEngagingFormations)
            {
                if (form == null ||
                    form.CountOfUnits == 0 ||
                    form.IsAIControlled ||
                    form.QuerySystem == null ||
                    !form.QuerySystem.IsInfantryFormation ||
                    FormationFeatureHelpers.IsLooseOrScatter(form))
                {
                    if (toRemove == null) toRemove = new List<Formation>();
                    toRemove.Add(form);
                    continue;
                }

                ApplySinglePlayerEngageWall(form);
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    _playerEngagingFormations.Remove(toRemove[i]);
                    _playerEngageLastPos.Remove(toRemove[i]);
                    _playerEngageHoldStart.Remove(toRemove[i]);
                    _playerClashAnchored.Remove(toRemove[i]);
                    _playerClashLastContact.Remove(toRemove[i]);
                }
            }
        }

        private void ApplySinglePlayerEngageWall(Formation form)
        {
            if (Mission == null || Mission.Scene == null || form == null || form.CountOfUnits == 0)
            {
                return;
            }

            Formation enemy = form.TargetFormation;
            if (enemy == null || enemy.CountOfUnits <= 0)
            {
                enemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(form);
            }

            if (enemy == null || enemy.CountOfUnits <= 0)
            {
                return;
            }

            float now = Mission.CurrentTime;
            Vec2 myCenter = form.CachedAveragePosition;
            Vec2 enemyCenter = enemy.CachedAveragePosition;
            Vec2 toEnemy = enemyCenter - myCenter;
            float dist = toEnemy.Length;
            if (dist < 0.05f)
            {
                return;
            }

            Vec2 dir = toEnemy / dist;
            Vec2 wallFacing = BehaviorSolidWallInfantry.ComputeAcyclicWallFacing(form, enemy, dir, dist);
            float combatGap = CombatSpacingFeature.GetCachedFormationCombatGap(form);

            // Wing-aware corridor frontline gap (Left, Center, Right — ANTI-WING KISSING!)
            float leftGap, rightGap;
            float trueFrontGap = BehaviorSolidWallInfantry.MeasureWingAwareFrontGap(form, enemy, myCenter, enemyCenter, wallFacing, out leftGap, out rightGap);
            if (!_playerClashAnchored.Contains(form) && trueFrontGap > combatGap * 0.5f && trueFrontGap <= 18.0f)
            {
                float wingDiff = Math.Abs(leftGap - rightGap);
                if (wingDiff > 1.2f)
                {
                    Vec2 wRight = wallFacing.RightVec();
                    if (wRight.LengthSquared > 0.001f)
                    {
                        wRight.Normalize();
                        float tiltAngle = Math.Max(0f, Math.Min(0.14f, (wingDiff - 1.0f) * 0.04f));
                        Vec2 tiltDir = leftGap > rightGap ? wRight : (-wRight);
                        wallFacing = (wallFacing + tiltDir * tiltAngle).Normalized();
                    }
                }
            }

            if (IsFormationSkirmishing(form))
            {
                if (!BehaviorSolidWallInfantry.HasThrownAmmoRemaining(form) ||
                    IsFormationEngagedInMelee(form, now) ||
                    trueFrontGap <= 10.0f ||
                    (IsFormationCharging(enemy) && trueFrontGap <= 22.0f))
                {
                    SetFormationSkirmishing(form, false);
                }
                else
                {
                    float throwRange = CombatSpacingFeature.GetCachedFormationThrowRange(form);
                    if (trueFrontGap <= throwRange)
                    {
                        // Hold ground and deplete throwables (ZERO backpedal / ZERO maju-mundur!)
                        BehaviorSolidWallInfantry.ReleaseShieldForThrowers(form);
                        WorldPosition curLast;
                        bool hasCommitted = _playerEngageLastPos.TryGetValue(form, out curLast) && curLast.IsValid;
                        bool shouldPlant = !hasCommitted || Vec2.DotProduct(curLast.AsVec2 - myCenter, wallFacing) > 0.35f;
                        if (shouldPlant)
                        {
                            WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, myCenter, form);
                            if (holdWp.IsValid && holdWp.GetNavMesh() != UIntPtr.Zero)
                            {
                                form.SetMovementOrder(MovementOrder.MovementOrderMove(holdWp));
                                form.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(wallFacing));
                                _playerEngageLastPos[form] = holdWp;
                            }
                        }
                        return;
                    }
                }
            }

            // MELEE ANCHOR TRACKING FOR PLAYER ENGAGE:
            // Only freezes FACING (prevents X-crossing during clash) — NEVER dead-freezes forward movement
            // when only 2 soldiers touched in the center while the rest of the wall is still 2-3m away!
            bool recentMeleeHit = (now - GetLastFormationMeleeContactTime(form)) <= 2.5f;
            bool hasContact = recentMeleeHit && BehaviorSolidWallInfantry.HasActiveFrontlineContact(form, 1.65f);
            if (hasContact)
            {
                _playerClashLastContact[form] = now;
                _playerClashAnchored.Add(form);
            }
            else if (_playerClashAnchored.Contains(form))
            {
                float lastC;
                _playerClashLastContact.TryGetValue(form, out lastC);
                if ((now - lastC) >= 1.5f || trueFrontGap > combatGap + 0.85f)
                {
                    _playerClashAnchored.Remove(form);
                }
            }

            if (_playerClashAnchored.Contains(form) && form.Direction.IsValid && form.Direction.LengthSquared > 0.01f)
            {
                wallFacing = form.Direction.Normalized();
            }

            // Detect if the enemy is genuinely backing away (ignore knockback/shuffle jitter when already chest-to-chest!)
            float enemyAwaySpeed = Vec2.DotProduct(enemy.CachedCurrentVelocity, wallFacing);
            bool enemyBackingUp = enemyAwaySpeed > 0.45f && trueFrontGap > combatGap;

            Vec2 relVel = enemy.CachedCurrentVelocity - form.CachedCurrentVelocity;
            float closingSpeed = Math.Max(0f, -Vec2.DotProduct(relVel, wallFacing));
            float brakeMargin = enemyBackingUp ? 0f : Math.Max(0f, Math.Min(0.45f, closingSpeed * 0.16f));

            // Self-correcting Anti-Stalemate for Player Engage:
            // Start the no-hit timer as soon as the front lines enter the engagement band;
            // otherwise the hold condition can prevent the timer from ever starting.
            bool insideEngagementBand = trueFrontGap <= combatGap + 2.0f;
            if (insideEngagementBand)
            {
                if (!_playerEngageHoldStart.ContainsKey(form))
                {
                    _playerEngageHoldStart[form] = now;
                }
            }
            else
            {
                _playerEngageHoldStart.Remove(form);
            }

            float effectiveCombatGap = combatGap;
            float holdStart;
            if (_playerEngageHoldStart.TryGetValue(form, out holdStart) && insideEngagementBand)
            {
                float lastAttack = GetLastFormationMeleeAttackTime(form);
                float drySeconds = now - Math.Max(holdStart, lastAttack);
                if (drySeconds >= FormationAdvantageSystem.GetNoHitAdvanceDelay(form))
                {
                    effectiveCombatGap = 0.35f;
                }
            }

            float pushThreshold = effectiveCombatGap + Math.Max(0.15f, brakeMargin);

            // Hold ONLY when enemy is NOT backing away AND we are already inside melee strike reach
            if (!enemyBackingUp && trueFrontGap <= pushThreshold)
            {
                WorldPosition curLast;
                bool hadLast = _playerEngageLastPos.TryGetValue(form, out curLast);
                bool needPlant = !hadLast || !curLast.IsValid;
                if (!needPlant)
                {
                    float committedAhead = Vec2.DotProduct(curLast.AsVec2 - myCenter, wallFacing);
                    if (committedAhead > 0.35f)
                    {
                        needPlant = true;
                    }
                }

                if (needPlant)
                {
                    WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, myCenter, form);
                    if (holdWp.IsValid && holdWp.GetNavMesh() != UIntPtr.Zero)
                    {
                        form.SetMovementOrder(MovementOrder.MovementOrderMove(holdWp));
                        // During active melee clash with Organic Wave ON, avoid violently rotating the rigid rectangle
                        bool inClash = EnableOrganicWaveFrontline && (now - GetLastFormationMeleeContactTime(form)) <= 4.0f;
                        if (!inClash)
                        {
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(wallFacing));
                        }
                        _playerEngageLastPos[form] = holdWp;
                    }
                }
                else
                {
                    bool inClash = EnableOrganicWaveFrontline && (now - GetLastFormationMeleeContactTime(form)) <= 4.0f;
                    if (!inClash)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(wallFacing));
                    }
                }
                return;
            }

            bool isStalematePush = effectiveCombatGap < combatGap - 0.05f;
            float pursuitLead = enemyBackingUp ? Math.Min(5.0f, enemyAwaySpeed * 1.5f + 1.2f) : 0f;
            float advanceStep = Math.Max(0.40f, (trueFrontGap - effectiveCombatGap) + pursuitLead);

            // When far away (> 6m), keep waypoint well ahead so formation marches at full speed without premature deceleration
            if (trueFrontGap > 6.0f)
            {
                advanceStep = Math.Max(advanceStep, Math.Min(16.0f, trueFrontGap));
            }
            else if (trueFrontGap <= 5.0f && !enemyBackingUp)
            {
                // Steady Shield Wall press rank-by-rank (never surge past the enemy line like Charge!)
                advanceStep = Math.Min(1.2f, advanceStep);
            }

            Vec2 engageCenter = myCenter + wallFacing * advanceStep;

            WorldPosition lastWp;
            bool hasLast = _playerEngageLastPos.TryGetValue(form, out lastWp);
            if (hasLast && lastWp.IsValid && Vec2.DotProduct(engageCenter - lastWp.AsVec2, wallFacing) < -0.15f)
            {
                // Never pull an already-advanced Engage waypoint backward
                return;
            }
            float deadbandSq = (isStalematePush || enemyBackingUp) ? 0.16f : 1.00f;
            if (!hasLast || !lastWp.IsValid || lastWp.AsVec2.DistanceSquared(engageCenter) > deadbandSq)
            {
                WorldPosition newWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, engageCenter, form);
                if (newWp.IsValid && newWp.GetNavMesh() != UIntPtr.Zero)
                {
                    form.SetMovementOrder(MovementOrder.MovementOrderMove(newWp));
                    form.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(wallFacing));
                    _playerEngageLastPos[form] = newWp;
                }
            }
        }

        // =====================================================================
        // 1. THREAD-SAFE WEAPON-REACH GAP CACHE (MAIN THREAD -> USED BY ENGINE)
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
