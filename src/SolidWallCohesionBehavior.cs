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
    public class SolidWallCohesionBehavior : MissionBehavior
    {
        private const float PostDeploymentDelay = 1.0f;
        private const float PlayerEngageInterval = 0.25f;
        private const float CohesionCheckInterval = 0.50f;
        private const float WeaponSwitchInterval = 0.60f;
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
        private static bool PreferLongestMeleeWeapon { get { return Cfg == null || Cfg.PreferLongestMeleeWeapon; } }
        private static bool AggressiveShieldWallCombat { get { return Cfg == null || Cfg.AggressiveShieldWallCombat; } }
        private static bool EnableBattleWarcries { get { return Cfg == null || Cfg.EnableBattleWarcries; } }
        private static bool EnableAntiChargeWall { get { return Cfg == null || Cfg.EnableAntiChargeWall; } }
        private static bool EnableOrganicWaveFrontline { get { return Cfg == null || Cfg.EnableOrganicWaveFrontline; } }
        private static float ChargeExhaustionMoraleShock { get { return Cfg != null ? Cfg.ChargeExhaustionMoraleShock : 1.0f; } }
        private static bool EnableAIArcherAutoSkirmish { get { return Cfg == null || Cfg.EnableAIArcherAutoSkirmish; } }
        private static bool EnableInfantryAutoSkirmish { get { return Cfg == null || Cfg.EnableInfantryAutoSkirmish; } }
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
        private static int FrontlineOutnumberRatio { get { return Cfg != null ? Cfg.FrontlineOutnumberRatio : 4; } }
        private static int FrontlineMinEnemies { get { return Cfg != null ? Cfg.FrontlineMinEnemies : 12; } }
        private static int GlobalRoutMaxAllies { get { return Cfg != null ? Cfg.GlobalRoutMaxAllies : 15; } }
        private static int GlobalRoutRatio { get { return Cfg != null ? Cfg.GlobalRoutRatio : 4; } }
        private static float WidthMatchDepthFactor { get { return Cfg != null ? Cfg.WidthMatchDepthFactor : 0.40f; } }

        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        // Thread-safe caches read by MovementOrder.GetPositionAux (worker threads) and BehaviorSolidWallInfantry
        private static readonly ConcurrentDictionary<Formation, float> CachedCombatGaps =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> CachedFormationThrowRanges =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> UnderMissileFireUntil =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<int, byte> AgentsInShieldWallMelee =
            new ConcurrentDictionary<int, byte>();
        private static readonly ConcurrentDictionary<Formation, float> LastFormationMeleeContactTime =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> LastFormationMeleeAttackTime =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<int, byte> AgentWallStatus =
            new ConcurrentDictionary<int, byte>();
        private static readonly ConcurrentDictionary<int, byte> AgentsBoggedOnWall =
            new ConcurrentDictionary<int, byte>();
        private static readonly ConcurrentDictionary<Formation, float> FormationWallBraceStrength =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> FormationAllyToEnemyPowerRatio =
            new ConcurrentDictionary<Formation, float>();
        // bit 0x80 = interior (shoulder-supported); low bits = rear supporter count (0..2)
        private static readonly ConcurrentDictionary<int, byte> AgentWallSupport =
            new ConcurrentDictionary<int, byte>();
        private static readonly ConcurrentDictionary<Formation, List<float>> FormationRecentKills =
            new ConcurrentDictionary<Formation, List<float>>();
        private static readonly ConcurrentDictionary<Formation, List<float>> FormationRecentLosses =
            new ConcurrentDictionary<Formation, List<float>>();
        private static readonly ConcurrentDictionary<Formation, byte> WithdrawingFormations =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, byte> SkirmishingFormations =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, byte> SkirmishStartedWithAmmo =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, byte> AutoSkirmishInitialized =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, byte> UserManuallyDisabledSkirmish =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, float> SkirmishDisabledAtTime =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, byte> HoldFireAimFormations =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Formation, float> VolleyFireReleaseUntil =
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

        private static readonly ConcurrentDictionary<Formation, byte> UseMeleeFormations =
            new ConcurrentDictionary<Formation, byte>();
        private static readonly ConcurrentDictionary<Team, TeamTacticalScenario> TeamScenarios =
            new ConcurrentDictionary<Team, TeamTacticalScenario>();
        private static readonly ConcurrentDictionary<Team, ArcherScreenPhase> TeamArcherPhases =
            new ConcurrentDictionary<Team, ArcherScreenPhase>();
        private static readonly Dictionary<Formation, float> ArcherVolleyHoldUntil =
            new Dictionary<Formation, float>();
        private static readonly Dictionary<Team, float> VolleyStallSince =
            new Dictionary<Team, float>();
        private static readonly Dictionary<Team, int> VolleyLastArcherAmmo =
            new Dictionary<Team, int>();
        private static readonly Dictionary<Team, float> VolleyStallCooldownUntil =
            new Dictionary<Team, float>();
        private static readonly Dictionary<Formation, float> FreeFireSalvoNextSyncTime =
            new Dictionary<Formation, float>();
        private static readonly Dictionary<Formation, float> FreeFireSalvoReleaseTime =
            new Dictionary<Formation, float>();
        private static readonly Dictionary<int, float> ScavengingAgents = new Dictionary<int, float>();
        private static readonly HashSet<int> HoldFireSuppressedAgents = new HashSet<int>();
        private static readonly object KillLossLock = new object();

        private float _postDeployTimer;
        private float _playerEngageTimer;
        private float _cohesionTimer;
        private float _weaponSwitchTimer;
        private float _oddsTimer;
        private float _widthSyncTimer;
        private float _warcryTimer;
        private float _skirmishTimer;
        private float _deploySkirmishInitTimer;
        private float _holdFireTimer;
        private float _rankSortTimer;
        private float _scenarioTimer;
        private float _scavengeTimer;
        private float _nextWarcryInterval = 1.6f;
        private bool _hasLoggedError;
        private OrderController _subscribedOrderController;

        private float _allyAvgMorale = 100f;
        private float _enemyAvgMorale = 100f;
        private int _allyWaveringCount;
        private int _enemyWaveringCount;
        private int _allyWallCount;
        private int _allyChargingIntoWallCount;
        private int _enemyWallCount;
        private int _enemyChargingIntoWallCount;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();
        private readonly Dictionary<Formation, float> _lastWidthChangeTime = new Dictionary<Formation, float>();
        private readonly Dictionary<int, float> _lastWeaponSwitchTime = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _lastAgentWarcryTime = new Dictionary<int, float>();
        private readonly HashSet<Formation> _formationClashRoared = new HashSet<Formation>();
        private readonly HashSet<Formation> _playerEngagingFormations = new HashSet<Formation>();
        private readonly Dictionary<Formation, WorldPosition> _playerEngageLastPos = new Dictionary<Formation, WorldPosition>();
        private readonly Dictionary<Formation, float> _playerEngageHoldStart = new Dictionary<Formation, float>();
        private readonly HashSet<Formation> _playerClashAnchored = new HashSet<Formation>();
        private readonly Dictionary<Formation, float> _playerClashLastContact = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, float> _skirmishVolleyPauseUntil = new Dictionary<Formation, float>();
        private readonly Dictionary<Formation, WorldPosition> _skirmishLastPos = new Dictionary<Formation, WorldPosition>();
        private readonly Random _warcryRng = new Random();

        public override MissionBehaviorType BehaviorType
        {
            get { return MissionBehaviorType.Other; }
        }

        internal static float GetCachedFormationCombatGap(Formation form)
        {
            if (form != null)
            {
                float cached;
                if (CachedCombatGaps.TryGetValue(form, out cached))
                {
                    return cached;
                }
            }
            return 0.90f;
        }

        internal static float GetCachedFormationThrowRange(Formation form)
        {
            if (form != null)
            {
                float cached;
                if (CachedFormationThrowRanges.TryGetValue(form, out cached))
                {
                    return cached;
                }
            }
            return 18.0f;
        }

        internal static bool IsFormationUnderMissileThreat(Formation form, float now)
        {
            if (form == null)
            {
                return false;
            }
            float until;
            return UnderMissileFireUntil.TryGetValue(form, out until) && now <= until;
        }

        internal static bool IsAgentInShieldWallMelee(int agentIndex)
        {
            return AgentsInShieldWallMelee.ContainsKey(agentIndex);
        }

        internal static float GetLastFormationMeleeContactTime(Formation form)
        {
            if (form == null)
            {
                return -999f;
            }
            float t;
            return LastFormationMeleeContactTime.TryGetValue(form, out t) ? t : -999f;
        }

        internal static float GetLastFormationMeleeAttackTime(Formation form)
        {
            if (form == null)
            {
                return -999f;
            }
            float t;
            return LastFormationMeleeAttackTime.TryGetValue(form, out t) ? t : -999f;
        }

        internal static byte GetAgentWallStatus(int agentIndex)
        {
            byte status;
            return AgentWallStatus.TryGetValue(agentIndex, out status) ? status : WallStatusNeutral;
        }

        internal static bool IsAgentBoggedOnWall(int agentIndex)
        {
            return AgentsBoggedOnWall.ContainsKey(agentIndex);
        }

        internal static bool IsAgentInteriorWallSoldier(int agentIndex)
        {
            byte s;
            return AgentWallSupport.TryGetValue(agentIndex, out s) && (s & 0x80) != 0;
        }

        internal static int GetAgentRearSupportCount(int agentIndex)
        {
            byte s;
            return AgentWallSupport.TryGetValue(agentIndex, out s) ? (s & 0x7F) : 0;
        }

        internal static void SetFormationWithdrawing(Formation form, bool withdrawing)
        {
            if (form == null)
            {
                return;
            }
            if (withdrawing)
            {
                WithdrawingFormations[form] = 1;
            }
            else
            {
                byte ignored;
                WithdrawingFormations.TryRemove(form, out ignored);
            }
        }

        internal static bool IsFormationWithdrawing(Formation form)
        {
            return form != null && WithdrawingFormations.ContainsKey(form);
        }

        internal static void OnFormationDelegatedToAI(Formation form)
        {
            if (form == null || form.QuerySystem == null)
            {
                return;
            }
            byte ignoredManual;
            UserManuallyDisabledSkirmish.TryRemove(form, out ignoredManual);
            float ignoredTime;
            SkirmishDisabledAtTime.TryRemove(form, out ignoredTime);
            if ((EnableAIArcherAutoSkirmish && form.QuerySystem.IsRangedFormation && FormationHasRangedAmmo(form)) ||
                (EnableInfantryAutoSkirmish && form.QuerySystem.IsInfantryFormation && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(form)))
            {
                SetFormationSkirmishing(form, true);
            }
        }

        internal static void SetFormationSkirmishingManual(Formation form, bool enabled)
        {
            if (form == null)
            {
                return;
            }
            if (enabled)
            {
                byte ignored;
                UserManuallyDisabledSkirmish.TryRemove(form, out ignored);
            }
            else
            {
                UserManuallyDisabledSkirmish[form] = 1;
            }
            SetFormationSkirmishing(form, enabled);
        }

        internal static void SetFormationSkirmishing(Formation form, bool enabled)
        {
            if (form == null)
            {
                return;
            }
            AutoSkirmishInitialized[form] = 1;
            if (enabled)
            {
                float ignoredTime;
                SkirmishDisabledAtTime.TryRemove(form, out ignoredTime);
                SkirmishingFormations[form] = 1;
                bool isArcher = form.QuerySystem != null && (form.QuerySystem.IsRangedFormation || form.QuerySystem.IsRangedCavalryFormation);
                if ((isArcher && FormationHasRangedAmmo(form)) || (!isArcher && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(form)))
                {
                    SkirmishStartedWithAmmo[form] = 1;
                }
            }
            else
            {
                byte ignored;
                SkirmishingFormations.TryRemove(form, out ignored);
                SkirmishStartedWithAmmo.TryRemove(form, out ignored);
                if (Mission.Current != null)
                {
                    SkirmishDisabledAtTime[form] = Mission.Current.CurrentTime;
                }
            }
        }

        internal static bool IsFormationEngagedInMelee(Formation form, float now)
        {
            if (form == null)
            {
                return false;
            }
            return ((now - GetLastFormationMeleeContactTime(form)) <= 2.5f) ||
                   BehaviorSolidWallInfantry.HasActiveFrontlineContact(form, 2.2f);
        }

        internal static bool IsFormationSkirmishing(Formation form)
        {
            return form != null && SkirmishingFormations.ContainsKey(form);
        }

        private static void ReleaseHoldFireSuppression(Agent agent)
        {
            if (agent != null && agent.IsActive() && HoldFireSuppressedAgents.Remove(agent.Index))
            {
                agent.SetAutomaticTargetSelection(true);
            }
        }

        private static void ReleaseFormationHoldFireSuppression(Formation form)
        {
            if (form == null)
            {
                return;
            }
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null)
            {
                return;
            }
            for (int i = 0; i < units.Count; i++)
            {
                ReleaseHoldFireSuppression(units[i] as Agent);
            }
        }

        internal static void SetFormationUseMelee(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            UseMeleeFormations[form] = 1;
            ReleaseFormationHoldFireSuppression(form);
            form.SetFiringOrder(FiringOrder.FiringOrderHoldYourFire);
        }

        internal static void SetFormationHoldFireAim(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            UseMeleeFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            HoldFireAimFormations[form] = 1;
            // Keep FiringOrder as FireAtWill so native C++ naturally holds the bow equipped
            // without ever fighting for melee every tick!
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static void TriggerSynchronizedVolleyFire(Formation form)
        {
            if (form == null)
            {
                return;
            }
            if (!form.IsAIControlled)
            {
                // Manual player Hold Fire -> FIRE! releases suppression together and stays in Fire at Will
                SetFormationFireAtWill(form);
                return;
            }
            byte ignoredB;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            UseMeleeFormations.TryRemove(form, out ignoredB);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            ReleaseFormationHoldFireSuppression(form);
            float now = Mission.Current != null ? Mission.Current.CurrentTime : 0f;
            VolleyFireReleaseUntil[form] = now + 3.0f;
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static void SetFormationFireAtWill(Formation form)
        {
            if (form == null)
            {
                return;
            }
            byte ignoredB;
            float ignoredF;
            HoldFireAimFormations.TryRemove(form, out ignoredB);
            VolleyFireReleaseUntil.TryRemove(form, out ignoredF);
            UseMeleeFormations.TryRemove(form, out ignoredB);
            FreeFireSalvoNextSyncTime.Remove(form);
            FreeFireSalvoReleaseTime.Remove(form);
            ReleaseFormationHoldFireSuppression(form);
            form.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
        }

        internal static bool IsFormationHoldFireAim(Formation form)
        {
            return form != null && HoldFireAimFormations.ContainsKey(form);
        }

        internal static bool IsFormationUseMelee(Formation form)
        {
            return form != null && UseMeleeFormations.ContainsKey(form);
        }

        internal static bool IsFormationInVolleyRelease(Formation form)
        {
            return form != null && VolleyFireReleaseUntil.ContainsKey(form);
        }

        internal static bool ShouldInfantryScreenForArchers(Formation form)
        {
            if (form == null || !form.IsAIControlled || form.Team == null)
            {
                return false;
            }
            TeamTacticalScenario sc;
            return TeamScenarios.TryGetValue(form.Team, out sc) && sc == TeamTacticalScenario.ArcherVolleyDuel;
        }

        internal static bool ShouldInfantryPushUnderArchers(Formation form)
        {
            if (form == null || !form.IsAIControlled || form.Team == null)
            {
                return false;
            }
            TeamTacticalScenario sc;
            return TeamScenarios.TryGetValue(form.Team, out sc) && sc == TeamTacticalScenario.InfantryPushUnderArchers;
        }

        internal static ArcherScreenPhase GetTeamArcherPhase(Team team)
        {
            if (team == null)
            {
                return ArcherScreenPhase.None;
            }
            ArcherScreenPhase phase;
            return TeamArcherPhases.TryGetValue(team, out phase) ? phase : ArcherScreenPhase.None;
        }

        internal static bool IsArcherInScreenPassThrough(Formation archerForm)
        {
            if (archerForm == null || !archerForm.IsAIControlled || archerForm.Team == null)
            {
                return false;
            }
            ArcherScreenPhase phase = GetTeamArcherPhase(archerForm.Team);
            return phase == ArcherScreenPhase.PassThroughForward || phase == ArcherScreenPhase.PassThroughRetreat;
        }

        internal static bool ShouldOpenPassageForArchers(Formation infForm)
        {
            if (infForm == null || !infForm.IsAIControlled || infForm.Team == null ||
                infForm.QuerySystem == null || !infForm.QuerySystem.IsInfantryFormation ||
                Mission.Current == null)
            {
                return false;
            }

            ArcherScreenPhase phase = GetTeamArcherPhase(infForm.Team);
            if (phase != ArcherScreenPhase.PassThroughForward && phase != ArcherScreenPhase.PassThroughRetreat)
            {
                return false;
            }

            if (infForm.QuerySystem.IsUnderCavalryChargeFromFront ||
                (Mission.Current.CurrentTime - GetLastFormationMeleeContactTime(infForm)) <= 5.0f)
            {
                return false;
            }

            Formation primaryEnemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(infForm);
            if (primaryEnemy == null || primaryEnemy.CountOfUnits <= 0)
            {
                return false;
            }

            Vec2 infCenter = infForm.CachedAveragePosition;
            Vec2 toEnemy = primaryEnemy.CachedAveragePosition - infCenter;
            float dist = toEnemy.Length;
            if (dist < 0.05f)
            {
                return false;
            }

            float closestEnemyEdge = Math.Max(0f, dist - infForm.Depth * 0.5f - primaryEnemy.Depth * 0.5f);
            // Emergency guard: NEVER open Loose passage if an enemy is within 18m of infantry!
            if (closestEnemyEdge <= 18.0f)
            {
                return false;
            }

            Vec2 dirInfToEnemy = toEnemy / dist;
            var forms = infForm.Team.FormationsIncludingEmpty;
            if (forms == null)
            {
                return false;
            }

            for (int i = 0; i < forms.Count; i++)
            {
                Formation af = forms[i];
                if (af == null || !af.IsAIControlled || af.CountOfUnits < 5 || af.QuerySystem == null || !af.QuerySystem.IsRangedFormation)
                {
                    continue;
                }
                float archerAhead = Vec2.DotProduct(af.CachedAveragePosition - infCenter, dirInfToEnemy);
                if (archerAhead > -6.0f && archerAhead < 10.0f)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void GetFormationRecentKillLoss(Formation form, float now, float windowSeconds, out int kills, out int losses)
        {
            kills = 0;
            losses = 0;
            if (form == null)
            {
                return;
            }

            float cutoff = now - windowSeconds;
            lock (KillLossLock)
            {
                List<float> kList;
                if (FormationRecentKills.TryGetValue(form, out kList) && kList != null)
                {
                    PruneTimestamps(kList, cutoff);
                    kills = kList.Count;
                }

                List<float> lList;
                if (FormationRecentLosses.TryGetValue(form, out lList) && lList != null)
                {
                    PruneTimestamps(lList, cutoff);
                    losses = lList.Count;
                }
            }
        }

        private static void PruneTimestamps(List<float> list, float cutoff)
        {
            int removeCount = 0;
            while (removeCount < list.Count && list[removeCount] < cutoff)
            {
                removeCount++;
            }
            if (removeCount > 0)
            {
                list.RemoveRange(0, removeCount);
            }
        }

        private byte ComputeWallSupport(Agent agent, Formation formation)
        {
            Vec2 pos = agent.Position.AsVec2;
            Vec2 facing = formation.Direction;
            if (!facing.IsValid || facing.LengthSquared < 0.01f)
            {
                facing = agent.LookDirection.AsVec2;
            }
            facing.Normalize();
            Vec2 right = facing.RightVec();

            int shoulders = 0;
            int rear = 0;
            _nearbyBuffer.Clear();
            Mission.GetNearbyAllyAgents(pos, 3.0f, agent.Team, _nearbyBuffer);
            for (int i = 0; i < _nearbyBuffer.Count; i++)
            {
                Agent o = _nearbyBuffer[i];
                if (o == null || o == agent || !o.IsActive() || !o.IsHuman || o.HasMount || o.Formation != formation)
                {
                    continue;
                }
                Vec2 d = o.Position.AsVec2 - pos;
                float fwd = Vec2.DotProduct(d, facing);
                float lat = Math.Abs(Vec2.DotProduct(d, right));
                if (Math.Abs(fwd) <= 1.0f && lat <= 2.4f)
                {
                    shoulders++;
                }
                else if (fwd < -0.6f && fwd >= -2.8f && lat <= 1.4f)
                {
                    rear++;
                }
            }

            byte result = (byte)Math.Min(2, rear);
            if (shoulders >= 2)
            {
                result |= 0x80;
            }
            return result;
        }

        internal static float GetFormationWallBraceStrength(Formation form)
        {
            if (form == null)
            {
                return 0f;
            }
            float val;
            return FormationWallBraceStrength.TryGetValue(form, out val) ? val : 0f;
        }

        /// <summary>
        /// Returns local FriendlyMeleePower / EnemyMeleePower for this formation (width-aware for 20v20 up to 1000-man battles).
        /// >= 1.0 means this formation has equal or superior power; &lt; 0.80 means clear tactical disadvantage.
        /// </summary>
        internal static float GetFormationPowerAdvantageRatio(Formation form)
        {
            if (form == null)
            {
                return 1.0f;
            }
            float val;
            return FormationAllyToEnemyPowerRatio.TryGetValue(form, out val) ? val : 1.0f;
        }

        internal static bool IsFormationCharging(Formation form)
        {
            if (form == null || MovementOrderField == null)
            {
                return false;
            }
            object val = MovementOrderField.GetValue(form);
            if (!(val is MovementOrder))
            {
                return false;
            }
            MovementOrder.MovementOrderEnum ord = ((MovementOrder)val).OrderEnum;
            return ord == MovementOrder.MovementOrderEnum.Charge ||
                   ord == MovementOrder.MovementOrderEnum.ChargeToTarget;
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
            EnsureAllFormationsHaveSolidWallBehavior();
            RefreshFormationCombatGapCache();
            InitializeDefaultSkirmishFormations();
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

                    if (orderType == OrderType.Advance &&
                        EnableCombatSpacing &&
                        Mission != null &&
                        Mission.IsFieldBattle &&
                        form.QuerySystem != null &&
                        form.QuerySystem.IsInfantryFormation &&
                        !IsLooseOrScatter(form))
                    {
                        _playerEngagingFormations.Add(form);
                        _playerClashAnchored.Remove(form);
                        _playerEngageLastPos.Remove(form);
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
                        orderType == OrderType.Retreat)
                    {
                        SetFormationSkirmishing(form, false);
                        _skirmishVolleyPauseUntil.Remove(form);
                        _skirmishLastPos.Remove(form);
                    }
                    else if (orderType == OrderType.AIControlOn && !IsFormationSkirmishing(form) && form.QuerySystem != null)
                    {
                        byte ignoredManual;
                        UserManuallyDisabledSkirmish.TryRemove(form, out ignoredManual);
                        if ((EnableAIArcherAutoSkirmish && form.QuerySystem.IsRangedFormation && FormationHasRangedAmmo(form)) ||
                            (EnableInfantryAutoSkirmish && form.QuerySystem.IsInfantryFormation && BehaviorSolidWallInfantry.HasThrownAmmoForSkirmishStart(form)))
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

                _lastWeaponSwitchTime.Remove(affectedAgent.Index);
                _lastAgentWarcryTime.Remove(affectedAgent.Index);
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
            _weaponSwitchTimer = 0f;
            _oddsTimer = 0f;
            _widthSyncTimer = 0f;
            _warcryTimer = 0f;
            _nextWarcryInterval = 1.6f;
            _hasLoggedError = false;
            _nearbyBuffer.Clear();
            _formationAnchors.Clear();
            _lastWidthChangeTime.Clear();
            _lastWeaponSwitchTime.Clear();
            _lastAgentWarcryTime.Clear();
            _formationClashRoared.Clear();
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
            CachedCombatGaps.Clear();
            CachedFormationThrowRanges.Clear();
            UnderMissileFireUntil.Clear();
            AgentsInShieldWallMelee.Clear();
            LastFormationMeleeContactTime.Clear();
            LastFormationMeleeAttackTime.Clear();
            AgentWallStatus.Clear();
            AgentsBoggedOnWall.Clear();
            AgentWallSupport.Clear();
            FormationWallBraceStrength.Clear();
            FormationAllyToEnemyPowerRatio.Clear();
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
                        InitializeDefaultSkirmishFormations();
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
                    InitializeDefaultSkirmishFormations();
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
                        RefreshFormationCombatGapCache();
                    }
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
                    if (isField)
                    {
                        EnforceMinimumTwoRanksAllAIInfantry();
                        if (EnableWidthMatching)
                        {
                            UpdateFormationWidthMatching();
                        }
                    }
                }

                _warcryTimer += dt;
                if (_warcryTimer >= _nextWarcryInterval)
                {
                    _warcryTimer = 0f;
                    _nextWarcryInterval = 1.3f + (float)_warcryRng.NextDouble() * 1.4f;
                    if (EnableBattleWarcries)
                    {
                        UpdateBattleWarcries();
                    }
                }

                _skirmishTimer += dt;
                if (_skirmishTimer >= 0.25f)
                {
                    _skirmishTimer = 0f;
                    if (SkirmishingFormations.Count > 0 || (isField && (EnableAIArcherAutoSkirmish || EnableInfantryAutoSkirmish)))
                    {
                        UpdateSkirmishingFormations(isField);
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
                        UpdateFreeFireSynchronizedSalvos(Mission.CurrentTime);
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
                        UpdateHoldFireKeepBowsReady();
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
                        UpdateInfantryRankSorting(nowTime);
                    }

                    _scenarioTimer += dt;
                    if (_scenarioTimer >= 1.5f)
                    {
                        _scenarioTimer = 0f;
                        UpdateTeamTacticalScenarios(nowTime);
                    }

                    _scavengeTimer += dt;
                    if (_scavengeTimer >= 2.0f)
                    {
                        _scavengeTimer = 0f;
                        UpdateSafeArcherScavenging(nowTime);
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
                    IsLooseOrScatter(form))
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
            float combatGap = GetCachedFormationCombatGap(form);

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
                    float throwRange = GetCachedFormationThrowRange(form);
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
            // Tracks when OUR soldiers actually LANDED melee hits (NOT when enemy long spears poked us!).
            // If standing face-to-face for >= 1.2s without landing a hit, press closer down to 0.35m!
            float effectiveCombatGap = combatGap;
            float holdStart;
            if (_playerEngageHoldStart.TryGetValue(form, out holdStart) && holdStart > 0f && trueFrontGap <= combatGap + 2.0f)
            {
                float lastAttack = GetLastFormationMeleeAttackTime(form);
                float drySeconds = now - Math.Max(holdStart, lastAttack);
                if (drySeconds >= 1.2f)
                {
                    float tighten = (drySeconds - 1.0f) * 0.35f;
                    effectiveCombatGap = Math.Max(0.35f, combatGap - tighten);
                }
            }

            float pushThreshold = effectiveCombatGap + Math.Max(0.15f, brakeMargin);

            // Hold ONLY when enemy is NOT backing away AND we are already inside melee strike reach
            if (!enemyBackingUp && trueFrontGap <= pushThreshold)
            {
                bool justEnteredHold = !_playerEngageHoldStart.ContainsKey(form);
                if (justEnteredHold)
                {
                    _playerEngageHoldStart[form] = now;
                }

                WorldPosition curLast;
                bool hadLast = _playerEngageLastPos.TryGetValue(form, out curLast);
                bool needPlant = !hadLast || !curLast.IsValid;
                if (!needPlant)
                {
                    float committedAhead = Vec2.DotProduct(curLast.AsVec2 - myCenter, wallFacing);
                    if ((justEnteredHold && committedAhead > 0.35f) || committedAhead > 2.2f)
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

            if (!isStalematePush && !enemyBackingUp)
            {
                _playerEngageHoldStart.Remove(form);
            }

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
        // =====================================================================
        private void RefreshFormationCombatGapCache()
        {
            var teams = Mission.Teams;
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
                    if (GetMovementOrderEnum(form) == MovementOrder.MovementOrderEnum.FallBack)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                    }

                    float gap = ComputeFormationWeaponGapMainThread(form);
                    CachedCombatGaps[form] = gap;
                    CachedFormationThrowRanges[form] = BehaviorSolidWallInfantry.ComputeFormationDynamicThrowRange(form);
                }
            }
        }

        private static float ComputeFormationWeaponGapMainThread(Formation form)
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

                float effectiveDist = 0f;
                MissionWeapon wielded = a.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null &&
                    wielded.CurrentUsageItem.IsMeleeWeapon &&
                    !wielded.CurrentUsageItem.IsShield &&
                    !wielded.CurrentUsageItem.IsRangedWeapon &&
                    wielded.CurrentUsageItem.WeaponLength > 0)
                {
                    WeaponComponentData wd = wielded.CurrentUsageItem;
                    float realLen = wd.GetRealWeaponLength();
                    if (realLen <= 0.05f) realLen = wd.WeaponLength / 100.0f;
                    effectiveDist = (wd.SweetSpotReach > 0.25f && wd.SweetSpotReach <= realLen) ? wd.SweetSpotReach : (realLen * 0.75f);
                }
                else
                {
                    float realLen = GetLongestPureMeleeReachMeters(a);
                    effectiveDist = realLen * 0.75f;
                }

                if (effectiveDist < 0.50f) effectiveDist = 0.50f;
                if (effectiveDist > 2.50f) effectiveDist = 2.50f;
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
            int p20Index = (int)(strikeDists.Count * 0.20f);
            if (p20Index < 0) p20Index = 0;
            if (p20Index >= strikeDists.Count) p20Index = strikeDists.Count - 1;
            return strikeDists[p20Index];
        }

        private static float GetLongestPureMeleeReachMeters(Agent agent)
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
                    if (IsRangedThrowableOrBannerItem(w.Item))
                    {
                        continue;
                    }
                    WeaponComponentData wd = w.CurrentUsageItem;
                    if (wd.IsMeleeWeapon && !wd.IsShield && !wd.IsRangedWeapon && wd.WeaponLength > 0)
                    {
                        float realLen = wd.GetRealWeaponLength();
                        if (realLen <= 0.05f) realLen = wd.WeaponLength / 100.0f;
                        if (realLen > bestLen)
                        {
                            bestLen = realLen;
                        }
                    }
                }
            }

            if (bestLen > 0f)
            {
                return bestLen;
            }

            MissionWeapon wielded = agent.WieldedWeapon;
            if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsMeleeWeapon && wielded.CurrentUsageItem.WeaponLength > 0)
            {
                float realLen = wielded.CurrentUsageItem.GetRealWeaponLength();
                return realLen > 0.05f ? realLen : (wielded.CurrentUsageItem.WeaponLength / 100.0f);
            }

            return 0.95f;
        }

        // =====================================================================
        // 2. DISTANCE-ADAPTIVE MULTI-WEAPON SWITCHING (NO LOOP, NO MID-ANIMATION!)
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
                if (IsRangedThrowableOrBannerItem(wielded.Item) || wielded.CurrentUsageItem.IsRangedWeapon || wielded.CurrentUsageItem.IsShield)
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
                        !IsRangedThrowableOrBannerItem(w.Item) &&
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
                _nearbyBuffer.Clear();
                Mission.GetNearbyEnemyAgents(pos, 12.0f, agent.Team, _nearbyBuffer);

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
                if (_lastWeaponSwitchTime.TryGetValue(agent.Index, out lastSwitch) && (now - lastSwitch) < requiredCooldown)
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
                    if (w.IsEmpty || w.Item == null || w.CurrentUsageItem == null || IsRangedThrowableOrBannerItem(w.Item))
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
                    _lastWeaponSwitchTime[agent.Index] = now;
                }

                // Keep Rank 1/2/3 melee aggression curve synced with current weapon reach
                if (AggressiveShieldWallCombat && agent.HumanAIComponent != null)
                {
                    ShieldWallRankSpearAggressionPatch.ApplyShieldWallMeleeCurve(agent, agent.HumanAIComponent);
                }
            }
        }

        private static bool IsRangedThrowableOrBannerItem(ItemObject item)
        {
            if (item == null || item.Weapons == null)
            {
                return false;
            }
            for (int i = 0; i < item.Weapons.Count; i++)
            {
                WeaponComponentData wd = item.Weapons[i];
                if (wd == null)
                {
                    continue;
                }
                if (wd.IsRangedWeapon || wd.IsConsumable || wd.IsAmmo ||
                    wd.WeaponClass == WeaponClass.Banner ||
                    wd.WeaponClass == WeaponClass.Javelin ||
                    wd.WeaponClass == WeaponClass.ThrowingAxe ||
                    wd.WeaponClass == WeaponClass.ThrowingKnife)
                {
                    return true;
                }
            }
            return false;
        }

        // =====================================================================
        // 3. COHESION, SURGICAL ANTI-BAIT (NO TARGET LOCKOUT!) & MORALE SCALING
        // =====================================================================
        private void UpdateInfantryCohesionAndMorale(bool isField)
        {
            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            ComputeFormationMainClusters();
            if (isField)
            {
                RefreshFormationWallBraceStrength();
            }

            float allySum = 0f;
            int allyTotal = 0;
            int allyWavering = 0;
            int allyWall = 0;
            int allyChargeWarn = 0;
            float enemySum = 0f;
            int enemyTotal = 0;
            int enemyWavering = 0;
            int enemyWall = 0;
            int enemyChargeWarn = 0;

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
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

                MovementOrder.MovementOrderEnum curOrderEnum = GetMovementOrderEnum(formation);
                bool isChargingOrder = curOrderEnum == MovementOrder.MovementOrderEnum.Charge ||
                                       curOrderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget;
                bool isRetreatingOrder = curOrderEnum == MovementOrder.MovementOrderEnum.FallBack ||
                                         curOrderEnum == MovementOrder.MovementOrderEnum.Retreat;

                // Classify agent's live Wall Discipline status for v3.5 Anti-Charge Wall Superiority
                // Strictly require tight shoulder-to-shoulder formation even during clash so swarming troops lose the bonus!
                byte wallStatus = WallStatusNeutral;
                if (isField && EnableAntiChargeWall)
                {
                    if (isChargingOrder)
                    {
                        wallStatus = WallStatusRecklessCharger;
                    }
                    else if (!isRetreatingOrder &&
                             !isLooseOrScatter &&
                             !farFromRegiment &&
                             formation.CountOfUnits >= 10 &&
                             closeAllies >= 2 &&
                             supportAllies >= 5)
                    {
                        ArrangementOrder.ArrangementOrderEnum arrEnum = formation.ArrangementOrder.OrderEnum;
                        if (arrEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                            arrEnum == ArrangementOrder.ArrangementOrderEnum.Square ||
                            arrEnum == ArrangementOrder.ArrangementOrderEnum.Circle)
                        {
                            wallStatus = WallStatusBracedShieldWall;
                        }
                        else if (arrEnum == ArrangementOrder.ArrangementOrderEnum.Line)
                        {
                            wallStatus = WallStatusDisciplinedLine;
                        }
                    }
                }
                AgentWallStatus[agent.Index] = wallStatus;

                // Mutual-support snapshot for wall soldiers:
                //  - interior (>= 2 shoulder neighbours within 2.4m) -> protected against side hits too (only rear is open)
                //  - rear supporters (same-formation allies directly behind within 2.8m) -> pushing depth bonus
                if (wallStatus == WallStatusBracedShieldWall || wallStatus == WallStatusDisciplinedLine)
                {
                    AgentWallSupport[agent.Index] = ComputeWallSupport(agent, formation);
                }
                else
                {
                    byte ignoredSup;
                    AgentWallSupport.TryRemove(agent.Index, out ignoredSup);
                }

                bool isPlayerSide = agent.Team != null && (agent.Team.IsPlayerTeam || agent.Team.IsPlayerAlly);
                if (wallStatus == WallStatusBracedShieldWall || wallStatus == WallStatusDisciplinedLine)
                {
                    if (isPlayerSide) allyWall++;
                    else enemyWall++;
                }

                // Track whether a Reckless Charger is ACTUALLY bogged down frontally against an intact braced wall
                // (flankers, mop-up chargers, and 2:1 overwhelming armies are NEVER marked bogged -> ZERO boomerang!)
                bool wasBogged = AgentsBoggedOnWall.ContainsKey(agent.Index);
                bool isBogged = false;
                if (isField && EnableAntiChargeWall && wallStatus == WallStatusRecklessCharger)
                {
                    int nearbyEnemyWallDefenders = CountNearbyEnemyWallDefenders(agent, 5.5f);
                    if (nearbyEnemyWallDefenders >= 3)
                    {
                        isBogged = true;
                        AgentsBoggedOnWall[agent.Index] = 1;

                        if (isPlayerSide) allyChargeWarn++;
                        else enemyChargeWarn++;

                        if (ai != null && ChargeExhaustionMoraleShock > 0.01f && ai.Morale > WaveringMoraleFloor)
                        {
                            float shock = ChargeExhaustionMoraleShock;
                            if (closeAllies <= 1)
                            {
                                shock *= 1.25f;
                            }
                            ai.Morale = Math.Max(WaveringMoraleFloor, ai.Morale - shock);
                        }
                    }
                    else
                    {
                        byte ignored;
                        AgentsBoggedOnWall.TryRemove(agent.Index, out ignored);
                    }
                }
                else if (wasBogged)
                {
                    byte ignored;
                    AgentsBoggedOnWall.TryRemove(agent.Index, out ignored);
                }

                if (wasBogged != isBogged)
                {
                    try
                    {
                        agent.UpdateAgentProperties();
                    }
                    catch
                    {
                    }
                }

                // Solid Wall Morale Bonus (only for non-charging cohesive soldiers!)
                if (ai != null)
                {
                    if (!isChargingOrder && !farFromRegiment && supportAllies >= 5 && (isLooseOrScatter || closeAllies >= 1))
                    {
                        float maxBoostedMorale = Math.Max(ai.InitialMorale * 1.25f, 100f);
                        if (ai.Morale < maxBoostedMorale)
                        {
                            ai.Morale = Math.Min(maxBoostedMorale, ai.Morale + SolidWallMoraleBonus);
                        }
                    }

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

                if (!isField || isLooseOrScatter)
                {
                    continue;
                }

                // Keep Rank 1/2/3 melee aggression curve synced AND release C++ EnforceShieldUsage lock
                // ONLY for soldiers with an enemy in front within weapon reach (rear ranks still keep shields raised against arrows!)
                if (AggressiveShieldWallCombat)
                {
                    if (agent.HumanAIComponent != null)
                    {
                        ShieldWallRankSpearAggressionPatch.ApplyShieldWallMeleeCurve(agent, agent.HumanAIComponent);
                    }

                    MovementOrder.MovementOrderEnum ordCheck = GetMovementOrderEnum(formation);
                    bool canMeleeRelease = ordCheck != MovementOrder.MovementOrderEnum.FallBack &&
                                           ordCheck != MovementOrder.MovementOrderEnum.Retreat;
                    if (canMeleeRelease)
                    {
                        float meleeCheckRadius = 2.4f;
                        MissionWeapon curW = agent.WieldedWeapon;
                        if (!curW.IsEmpty && curW.CurrentUsageItem != null && curW.CurrentUsageItem.IsMeleeWeapon && curW.CurrentUsageItem.WeaponLength > 0)
                        {
                            meleeCheckRadius = Math.Max(2.2f, (curW.CurrentUsageItem.WeaponLength / 100.0f) + 1.35f);
                        }

                        _nearbyBuffer.Clear();
                        Mission.GetNearbyEnemyAgents(agent.Position.AsVec2, meleeCheckRadius, agent.Team, _nearbyBuffer);
                        bool hasFrontMeleeEnemy = false;
                        for (int e = 0; e < _nearbyBuffer.Count; e++)
                        {
                            Agent en = _nearbyBuffer[e];
                            if (en != null && en.IsActive() && en.IsHuman)
                            {
                                hasFrontMeleeEnemy = true;
                                break;
                            }
                        }

                        if (hasFrontMeleeEnemy)
                        {
                            AgentsInShieldWallMelee[agent.Index] = 1;
                            agent.EnforceShieldUsage(Agent.UsageDirection.None);
                        }
                        else
                        {
                            byte ignored;
                            AgentsInShieldWallMelee.TryRemove(agent.Index, out ignored);

                            if (formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                                formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                                formation.QuerySystem != null &&
                                formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation != null &&
                                formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation != null)
                            {
                                Formation closeEnemy = formation.QuerySystem.ClosestSignificantlyLargeEnemyFormation.Formation;
                                float throwRange = GetCachedFormationThrowRange(formation) + Math.Max(4.0f, closeEnemy.Depth * 0.5f + 4.0f);
                                Vec2 closeEnemyPos = closeEnemy.CachedAveragePosition;
                                if (agent.Position.AsVec2.DistanceSquared(closeEnemyPos) <= throwRange * throwRange)
                                {
                                    EquipmentIndex thrownSlot = BehaviorSolidWallInfantry.FindThrownWeaponSlotWithAmmo(agent);
                                    if (thrownSlot != EquipmentIndex.None)
                                    {
                                        agent.EnforceShieldUsage(Agent.UsageDirection.None);
                                        if (agent.GetPrimaryWieldedItemIndex() != thrownSlot)
                                        {
                                            Agent.ActionCodeType act = agent.GetCurrentActionType(1);
                                            if (act == Agent.ActionCodeType.Idle ||
                                                act == Agent.ActionCodeType.Guard ||
                                                act == Agent.ActionCodeType.Other)
                                            {
                                                Agent tgt = agent.GetTargetAgent();
                                                bool inCloseMelee = tgt != null && tgt.IsActive() && agent.Position.AsVec2.DistanceSquared(tgt.Position.AsVec2) <= 20.25f;
                                                if (!inCloseMelee)
                                                {
                                                    agent.TryToWieldWeaponInSlot(thrownSlot, Agent.WeaponWieldActionType.WithAnimation, false);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        byte ignored;
                        AgentsInShieldWallMelee.TryRemove(agent.Index, out ignored);
                    }
                }

                if (!EnableRegroupPullBack)
                {
                    continue;
                }

                // Surgical Anti-Bait: drop melee target lock ONLY if enemy is far (> 4.5m) or soldier drifted far from regiment.
                // NEVER disable SetAutomaticTargetSelection and NEVER freeze via SetScriptedPositionAndDirection!
                MovementOrder.MovementOrderEnum orderEnum = GetMovementOrderEnum(formation);
                if (orderEnum == MovementOrder.MovementOrderEnum.Charge ||
                    orderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget ||
                    orderEnum == MovementOrder.MovementOrderEnum.FallBack)
                {
                    continue;
                }

                MissionWeapon wielded = agent.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsRangedWeapon)
                {
                    continue;
                }

                Agent currentTarget = agent.GetTargetAgent();
                if (currentTarget != null && currentTarget.IsActive())
                {
                    float targetDistSq = agent.Position.AsVec2.DistanceSquared(currentTarget.Position.AsVec2);
                    ArrangementOrder.ArrangementOrderEnum arrEnum = formation.ArrangementOrder.OrderEnum;
                    float maxLeashSq = (arrEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall ||
                                        arrEnum == ArrangementOrder.ArrangementOrderEnum.Square ||
                                        arrEnum == ArrangementOrder.ArrangementOrderEnum.Circle)
                        ? 6.25f   // Strict 2.5m leash for Shield Wall / Square / Circle
                        : 11.56f; // 3.4m leash for Line
                    if (farFromRegiment || targetDistSq > maxLeashSq)
                    {
                        agent.InvalidateTargetAgent();
                    }
                }
            }

            _allyAvgMorale = allyTotal > 0 ? (allySum / allyTotal) : 0f;
            _allyWaveringCount = allyWavering;
            _allyWallCount = allyWall;
            _allyChargingIntoWallCount = allyChargeWarn;
            _enemyAvgMorale = enemyTotal > 0 ? (enemySum / enemyTotal) : 0f;
            _enemyWaveringCount = enemyWavering;
            _enemyWallCount = enemyWall;
            _enemyChargingIntoWallCount = enemyChargeWarn;
        }

        private int CountNearbyEnemyWallDefenders(Agent charger, float radius)
        {
            if (charger == null || charger.Team == null)
            {
                return 0;
            }

            Vec2 pos = charger.Position.AsVec2;
            _nearbyBuffer.Clear();
            Mission.GetNearbyEnemyAgents(pos, radius, charger.Team, _nearbyBuffer);

            int count = 0;
            for (int i = 0; i < _nearbyBuffer.Count; i++)
            {
                Agent enemy = _nearbyBuffer[i];
                if (enemy == null || !enemy.IsActive() || !enemy.IsHuman || enemy.HasMount)
                {
                    continue;
                }

                byte st = GetAgentWallStatus(enemy.Index);
                if ((st == WallStatusBracedShieldWall || st == WallStatusDisciplinedLine) &&
                    GetFormationWallBraceStrength(enemy.Formation) >= 0.20f)
                {
                    // Check if charger is in front of this defender's wall (flankers from rear do NOT suffer frontal wall shock!)
                    Vec2 wallDir = enemy.Formation != null && enemy.Formation.Direction.LengthSquared > 0.01f
                        ? enemy.Formation.Direction.Normalized()
                        : enemy.LookDirection.AsVec2.Normalized();
                    Vec2 toCharger = pos - enemy.Position.AsVec2;
                    if (toCharger.LengthSquared > 0.01f)
                    {
                        toCharger.Normalize();
                        float arc = IsAgentInteriorWallSoldier(enemy.Index) ? -0.35f : 0.15f;
                        if (Vec2.DotProduct(wallDir, toCharger) >= arc)
                        {
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        private void RefreshFormationWallBraceStrength()
        {
            var teams = Mission.Teams;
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
                    if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    int myCount = form.CountOfUnits;

                    // 1. Thin-wall size scaling: 10..19 men scales gently; 20+ men = full depth
                    float sizeScale = myCount < 10 ? 0f : (myCount >= 20 ? 1.0f : Math.Max(0.25f, (myCount - 6.0f) / 14.0f));

                    // 2. Width-Aware Power-Weighted Scaling (Count x Troop Quality / Level via FormationMeleeFightingPower):
                    //    Dynamically expands scan radius by formation widths so it works seamlessly from 20v20 up to 500v500+ grand battles!
                    Vec2 myPos = form.CachedAveragePosition;
                    float myW = Math.Max(0f, form.Width);
                    float friendlyPower = 0f;
                    float enemyPower = 0f;

                    for (int ot = 0; ot < teams.Count; ot++)
                    {
                        Team otherTeam = teams[ot];
                        if (otherTeam == null || !otherTeam.IsValid || otherTeam.FormationsIncludingEmpty == null)
                        {
                            continue;
                        }

                        bool isAlly = otherTeam.Side == team.Side;
                        float baseDist = isAlly ? 35.0f : 48.0f;
                        var oForms = otherTeam.FormationsIncludingEmpty;
                        for (int of = 0; of < oForms.Count; of++)
                        {
                            Formation oform = oForms[of];
                            if (oform == null || oform.CountOfUnits <= 0 || oform.QuerySystem == null || !oform.QuerySystem.IsInfantryFormation)
                            {
                                continue;
                            }
                            float dynDist = baseDist + (myW + Math.Max(0f, oform.Width)) * 0.35f;
                            if (myPos.DistanceSquared(oform.CachedAveragePosition) <= dynDist * dynDist)
                            {
                                float fp = oform.QuerySystem.FormationMeleeFightingPower;
                                if (fp <= 0.1f) fp = oform.QuerySystem.FormationPower;
                                if (fp <= 0.1f) fp = oform.CountOfUnits;

                                if (isAlly) friendlyPower += fp;
                                else enemyPower += fp;
                            }
                        }
                    }

                    float ownPower = form.QuerySystem.FormationMeleeFightingPower;
                    if (ownPower <= 0.1f) ownPower = form.QuerySystem.FormationPower;
                    if (ownPower <= 0.1f) ownPower = myCount;
                    if (friendlyPower < ownPower) friendlyPower = ownPower;

                    // Store Ally/Enemy advantage ratio for AI anti-bait hesitation (e.g. < 0.80 = outnumbered/weaker)
                    FormationAllyToEnemyPowerRatio[form] = enemyPower > 0.1f ? (friendlyPower / enemyPower) : 2.0f;

                    float powerRatio = enemyPower / Math.Max(1.0f, friendlyPower);

                    float pressureScale;
                    if (powerRatio <= 1.25f)
                    {
                        pressureScale = 1.0f;
                    }
                    else if (powerRatio >= 2.75f)
                    {
                        pressureScale = 0.25f;
                    }
                    else
                    {
                        // Smooth linear taper from 1.00 (at 1.25x power) down to 0.25 (at 2.75x power)
                        pressureScale = 1.0f - 0.75f * ((powerRatio - 1.25f) / 1.50f);
                    }

                    FormationWallBraceStrength[form] = EnableAntiChargeWall ? (sizeScale * pressureScale) : 0f;
                }
            }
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
                            }
                            else
                            {
                                ai.Morale = Math.Max(0f, ai.Morale - OverwhelmMoraleShock);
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
        // 5B. BUILT-IN BATTLE WARCRIES & SHIELD-WALL CLASH SHOUTS
        // =====================================================================
        private void UpdateBattleWarcries()
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }

            float now = Mission.CurrentTime;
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
                    Formation form = forms[f];
                    if (form == null || form.CountOfUnits < 8 || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    Formation enemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(form);
                    if (enemy == null || enemy.CountOfUnits == 0)
                    {
                        continue;
                    }

                    Vec2 myCenter = form.CachedAveragePosition;
                    Vec2 enemyCenter = enemy.CachedAveragePosition;
                    Vec2 toEnemy = enemyCenter - myCenter;
                    float dist = toEnemy.Length;
                    if (dist <= 0.05f)
                    {
                        continue;
                    }

                    Vec2 dir = toEnemy / dist;
                    float myHalf = Math.Max(0.8f, Math.Min(6.0f, form.Depth * 0.5f));
                    float enemyHalf = BehaviorSolidWallInfantry.ComputeDirectionalHalfExtent(enemy, dir);
                    float edgeGap = Math.Max(0f, dist - myHalf - enemyHalf);

                    // 1. Big initial warcry wave when closing into clash (<= 20m)
                    if (edgeGap <= 20.0f && !_formationClashRoared.Contains(form))
                    {
                        _formationClashRoared.Add(form);
                        TriggerFormationWarcries(form, 6 + _warcryRng.Next(5), now, true);
                        continue;
                    }

                    // Reset clash roar if disengaged far (> 45m)
                    if (edgeGap > 45.0f && _formationClashRoared.Contains(form))
                    {
                        _formationClashRoared.Remove(form);
                        continue;
                    }

                    // 2. Continuous organic battle shouts & roars while two walls face off / fight (<= 11m)
                    if (edgeGap <= 11.0f)
                    {
                        int speakers = 2 + _warcryRng.Next(4); // 2-5 staggered shouts per wall
                        TriggerFormationWarcries(form, speakers, now, false);
                    }
                }
            }
        }

        private void TriggerFormationWarcries(Formation form, int maxSpeakers, float now, bool isOpeningRoar)
        {
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return;
            }

            int total = units.Count;
            int spoken = 0;
            int attempts = Math.Min(total, maxSpeakers * 5);

            for (int a = 0; a < attempts && spoken < maxSpeakers; a++)
            {
                int idx = _warcryRng.Next(total);
                Agent agent = units[idx] as Agent;
                if (agent == null || !agent.IsActive() || !agent.IsHuman || agent.IsMainAgent)
                {
                    continue;
                }

                CommonAIComponent ai = agent.CommonAIComponent;
                if (ai != null && (ai.IsRetreating || ai.IsPanicked))
                {
                    continue;
                }

                float lastCry;
                if (_lastAgentWarcryTime.TryGetValue(agent.Index, out lastCry) && (now - lastCry) < 7.5f)
                {
                    continue;
                }

                SkinVoiceManager.SkinVoiceType voice;
                if (isOpeningRoar)
                {
                    voice = _warcryRng.Next(100) < 75 ? SkinVoiceManager.VoiceType.Yell : SkinVoiceManager.VoiceType.Charge;
                }
                else
                {
                    int roll = _warcryRng.Next(100);
                    if (roll < 50) voice = SkinVoiceManager.VoiceType.Yell;
                    else if (roll < 68) voice = SkinVoiceManager.VoiceType.MpAttack;
                    else if (roll < 82) voice = SkinVoiceManager.VoiceType.Charge;
                    else if (roll < 92 && SkinVoiceManager.VoiceType.MpBarks != null && SkinVoiceManager.VoiceType.MpBarks.Length > 0)
                        voice = SkinVoiceManager.VoiceType.MpBarks[_warcryRng.Next(SkinVoiceManager.VoiceType.MpBarks.Length)];
                    else voice = SkinVoiceManager.VoiceType.Grunt;
                }

                agent.MakeVoice(voice, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
                _lastAgentWarcryTime[agent.Index] = now;
                spoken++;
            }
        }

        // =====================================================================
        // 5. MINIMUM 2-RANK GUARD, OPTIONAL WIDTH MATCHING & LIVE MORALE BAR HUD
        // =====================================================================
        private void EnforceMinimumTwoRanksAllAIInfantry()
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
                if (team == null || !team.IsValid || team.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var formations = team.FormationsIncludingEmpty;
                for (int f = 0; f < formations.Count; f++)
                {
                    Formation form = formations[f];
                    if (form == null ||
                        !form.IsAIControlled ||
                        form.CountOfUnits < 10 ||
                        form.QuerySystem == null ||
                        !form.QuerySystem.IsInfantryFormation ||
                        (now - GetLastFormationMeleeContactTime(form)) <= 5.0f)
                    {
                        continue;
                    }

                    // NEVER reshuffle formation width during active melee clash (prevents sideways scissor crossing!)

                    ArrangementOrder.ArrangementOrderEnum arr = form.ArrangementOrder.OrderEnum;
                    if (arr != ArrangementOrder.ArrangementOrderEnum.ShieldWall && arr != ArrangementOrder.ArrangementOrderEnum.Line)
                    {
                        continue;
                    }

                    float maxTwoRankWidth = Math.Max(form.MinimumWidth, form.MaximumWidth * 0.48f);
                    LineFormation line = form.Arrangement as LineFormation;
                    bool tooThin = (line != null && line.RankCount < 2) || (form.Width > maxTwoRankWidth + 1.5f);

                    if (tooThin)
                    {
                        float lastWChange;
                        _lastWidthChangeTime.TryGetValue(form, out lastWChange);
                        if (now - lastWChange >= 2.5f)
                        {
                            form.SetFormOrder(FormOrder.FormOrderCustom(maxTwoRankWidth), true);
                            _lastWidthChangeTime[form] = now;
                        }
                    }
                }
            }
        }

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
                        !form.QuerySystem.IsInfantryFormation ||
                        (now - GetLastFormationMeleeContactTime(form)) <= 5.0f)
                    {
                        continue;
                    }

                    // NEVER reshuffle formation width during active melee clash (prevents sideways scissor crossing!)

                    if (form.CountOfUnits > opposingCount * 1.10f && form.Width >= opposingInfantryWidth)
                    {
                        continue;
                    }

                    if (form.CountOfUnits < opposingCount * 0.55f)
                    {
                        continue;
                    }

                    float minW = form.MinimumWidth;
                    float twoRankCap = Math.Max(minW, form.MaximumWidth * 0.48f);
                    float maxSafeW = Math.Min(twoRankCap, Math.Max(minW, form.MaximumWidth * WidthMatchDepthFactor));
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
                if (EnableAntiChargeWall)
                {
                    if (_allyChargingIntoWallCount > 0)
                    {
                        Imgui.Text(string.Format("  [!] CHARGING WALL: {0} bogged down", _allyChargingIntoWallCount));
                    }
                    else if (_allyWallCount >= 10)
                    {
                        Imgui.Text(string.Format("  [WALL BRACED: {0} men]", _allyWallCount));
                    }
                }
                Imgui.Text(string.Format("Enemies: {0:F0}% | Wavering: {1}", _enemyAvgMorale, _enemyWaveringCount));
                Imgui.ProgressBar(enemyNorm);
                if (EnableAntiChargeWall)
                {
                    if (_enemyChargingIntoWallCount > 0)
                    {
                        Imgui.Text(string.Format("  [!] CHARGING WALL: {0} bogged down", _enemyChargingIntoWallCount));
                    }
                    else if (_enemyWallCount >= 10)
                    {
                        Imgui.Text(string.Format("  [WALL BRACED: {0} men]", _enemyWallCount));
                    }
                }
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

        private bool IsEligibleInfantry(Agent agent)
        {
            if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent)
            {
                return false;
            }

            if (agent.Team == null || !agent.Team.IsValid || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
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

        // =====================================================================
        // 6. ACTIVE SKIRMISH SHOOT-AND-SCOOT & HOLD-FIRE KEEP BOWS READY
        // =====================================================================
        private void InitializeDefaultSkirmishFormations()
        {
            if (Mission == null || !Mission.IsFieldBattle || Mission.Teams == null || !EnableMod)
            {
                return;
            }

            bool initArchers = EnableAIArcherAutoSkirmish;
            bool initInfantry = EnableInfantryAutoSkirmish;
            if (!initArchers && !initInfantry)
            {
                return;
            }

            var teams = Mission.Teams;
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
                    if (f == null || f.CountOfUnits < 5 || f.QuerySystem == null || AutoSkirmishInitialized.ContainsKey(f))
                    {
                        continue;
                    }

                    if (initArchers && f.QuerySystem.IsRangedFormation)
                    {
                        if (FormationHasRangedAmmo(f))
                        {
                            SetFormationSkirmishing(f, true);
                        }
                        else if (Mission.IsDeploymentFinished)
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
                        else if (Mission.IsDeploymentFinished)
                        {
                            AutoSkirmishInitialized[f] = 1;
                        }
                    }
                }
            }
        }

        private void UpdateSkirmishingFormations(bool isField)
        {
            if (Mission == null || Mission.Scene == null || Mission.Teams == null)
            {
                return;
            }

            if (isField)
            {
                InitializeDefaultSkirmishFormations();
            }

            float now = Mission.CurrentTime;
            float archerInfDist = Math.Max(35.0f, SkirmishArcherInfantryDist);
            float archerCavDist = Math.Max(archerInfDist, SkirmishArcherCavalryDist);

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
            if (isField && (EnableAIArcherAutoSkirmish || EnableInfantryAutoSkirmish))
            {
                var safeTeams = Mission.Teams;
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
                            IsFormationSkirmishing(f) ||
                            UserManuallyDisabledSkirmish.ContainsKey(f))
                        {
                            continue;
                        }

                        // Never hijack an explicit Charge, Retreat, or FallBack order mid-run!
                        MovementOrder.MovementOrderEnum curOrd = GetMovementOrderEnum(f);
                        if (curOrd == MovementOrder.MovementOrderEnum.Charge ||
                            curOrd == MovementOrder.MovementOrderEnum.ChargeToTarget ||
                            curOrd == MovementOrder.MovementOrderEnum.Retreat ||
                            curOrd == MovementOrder.MovementOrderEnum.FallBack)
                        {
                            continue;
                        }

                        bool eligible = (EnableAIArcherAutoSkirmish && f.QuerySystem.IsRangedFormation && FormationHasRangedAmmo(f)) ||
                                        (EnableInfantryAutoSkirmish && f.QuerySystem.IsInfantryFormation && BehaviorSolidWallInfantry.HasThrownAmmoRemaining(f));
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
                    _skirmishVolleyPauseUntil.Remove(form);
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
                    var infTeams = Mission.Teams;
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

                    float throwRange = GetCachedFormationThrowRange(form);
                    if (closestEnemyDist <= throwRange + 4.0f)
                    {
                        BehaviorSolidWallInfantry.ReleaseShieldForThrowers(form);
                    }
                    continue;
                }

                float closestRatio = float.MaxValue;
                Vec2 weightedEscape = Vec2.Zero;

                var teams = Mission.Teams;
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

                float panicEscapeDist = Cfg != null ? Cfg.GetArcherPanicEscapeDist() : 18.0f;
                float scootEscapeDist = Cfg != null ? Cfg.GetArcherScootEscapeDist() : 14.0f;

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
                    _skirmishVolleyPauseUntil.Remove(form);
                    WorldPosition escapeWp = FindBoundarySafeEscapePos(Mission.Scene, myCenter, escapeDir, panicEscapeDist);
                    if (escapeWp.IsValid && escapeWp.GetNavMesh() != UIntPtr.Zero)
                    {
                        form.SetMovementOrder(MovementOrder.MovementOrderMove(escapeWp));
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                        _skirmishLastPos[form] = escapeWp;
                    }
                    continue;
                }

                // CASE 2: Outer kite band (80%..100% of safeDist) -> Shoot-and-scoot!
                if (closestRatio < 1.00f)
                {
                    float pauseUntil;
                    bool hasPause = _skirmishVolleyPauseUntil.TryGetValue(form, out pauseUntil);
                    if (!hasPause)
                    {
                        // Pause briefly (2.0s) to loose a clean volley
                        _skirmishVolleyPauseUntil[form] = now + 2.0f;
                        WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, myCenter, form);
                        if (holdWp.IsValid && holdWp.GetNavMesh() != UIntPtr.Zero)
                        {
                            form.SetMovementOrder(MovementOrder.MovementOrderMove(holdWp));
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                            _skirmishLastPos[form] = holdWp;
                        }
                    }
                    else if (now >= pauseUntil)
                    {
                        // Volley window finished -> sprint back (22m archers / 9m infantry)!
                        _skirmishVolleyPauseUntil.Remove(form);
                        WorldPosition escapeWp = FindBoundarySafeEscapePos(Mission.Scene, myCenter, escapeDir, scootEscapeDist);
                        if (escapeWp.IsValid && escapeWp.GetNavMesh() != UIntPtr.Zero)
                        {
                            form.SetMovementOrder(MovementOrder.MovementOrderMove(escapeWp));
                            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                            _skirmishLastPos[form] = escapeWp;
                        }
                    }
                    continue;
                }

                // CASE 3: Safe (>= 108% of safeDist) -> Stop kiting and rain arrows nonstop!
                if (closestRatio >= 1.08f)
                {
                    _skirmishVolleyPauseUntil.Remove(form);
                    WorldPosition lastWp;
                    if (_skirmishLastPos.TryGetValue(form, out lastWp))
                    {
                        _skirmishLastPos.Remove(form);
                        WorldPosition holdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, myCenter, form);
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
                    _skirmishVolleyPauseUntil.Remove(toRemove[i]);
                    _skirmishLastPos.Remove(toRemove[i]);
                }
            }
        }

        private static bool FormationHasRangedAmmo(Formation form)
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

        private static bool FormationHasBowsOrCrossbows(Formation form)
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

        private static WorldPosition FindBoundarySafeEscapePos(Scene scene, Vec2 origin, Vec2 escapeDir, float distance)
        {
            // Try straight back first, then slide along map edges (+40, -40, +85, -85 deg) so skirmishers never get cornered
            float[] anglesRad = new float[] { 0.0f, 0.6981317f, -0.6981317f, 1.4835298f, -1.4835298f };
            for (int i = 0; i < anglesRad.Length; i++)
            {
                float c = (float)Math.Cos(anglesRad[i]);
                float s = (float)Math.Sin(anglesRad[i]);
                Vec2 rot = new Vec2(escapeDir.x * c - escapeDir.y * s, escapeDir.x * s + escapeDir.y * c);
                Vec2 cand = origin + rot * distance;

                if (Mission.Current != null && Mission.Current.IsPositionInsideBoundaries(cand))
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

                if (Mission.Current != null && Mission.Current.IsPositionInsideBoundaries(cand))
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

        private void UpdateHoldFireKeepBowsReady()
        {
            if (Mission == null)
            {
                return;
            }

            if (HoldFireAimFormations.Count == 0)
            {
                if (HoldFireSuppressedAgents.Count > 0 && Mission.Agents != null)
                {
                    var allAgents = Mission.Agents;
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

            if (Mission.Teams == null)
            {
                return;
            }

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
                        _nearbyBuffer.Clear();
                        Mission.GetNearbyEnemyAgents(agent.Position.AsVec2, 6.5f, agent.Team, _nearbyBuffer);
                        bool enemyInMeleeDanger = false;
                        for (int e = 0; e < _nearbyBuffer.Count; e++)
                        {
                            Agent en = _nearbyBuffer[e];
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

        private static int GetFrontRankPriority(Agent a)
        {
            if (a == null || a.Equipment == null)
            {
                return 0;
            }

            bool hasShield = false;
            bool hasPolearm = false;
            for (int s = (int)EquipmentIndex.Weapon0; s <= (int)EquipmentIndex.Weapon3; s++)
            {
                MissionWeapon w = a.Equipment[(EquipmentIndex)s];
                if (w.IsEmpty || w.Item == null)
                {
                    continue;
                }
                if (w.Item.ItemType == ItemObject.ItemTypeEnum.Shield ||
                    (w.CurrentUsageItem != null && w.CurrentUsageItem.IsShield))
                {
                    hasShield = true;
                    continue;
                }
                if (!IsRangedThrowableOrBannerItem(w.Item) &&
                    w.CurrentUsageItem != null &&
                    w.CurrentUsageItem.IsMeleeWeapon &&
                    !w.CurrentUsageItem.IsRangedWeapon &&
                    w.CurrentUsageItem.WeaponLength > 0)
                {
                    float realLen = w.CurrentUsageItem.GetRealWeaponLength();
                    if (realLen <= 0.05f) realLen = w.CurrentUsageItem.WeaponLength / 100.0f;
                    if (w.CurrentUsageItem.IsPolearm || realLen >= 1.50f)
                    {
                        hasPolearm = true;
                    }
                }
            }

            if (hasShield && hasPolearm) return 3;
            if (hasShield) return 2;
            if (hasPolearm) return 1;
            return 0;
        }

        private void UpdateInfantryRankSorting(float now)
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }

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
                    Formation form = forms[f];
                    if (form == null || form.CountOfUnits < 10 || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    LineFormation line = form.Arrangement as LineFormation;
                    if (line == null || line.RankCount < 2)
                    {
                        continue;
                    }

                    ArrangementOrder.ArrangementOrderEnum arr = form.ArrangementOrder.OrderEnum;
                    if (arr != ArrangementOrder.ArrangementOrderEnum.ShieldWall && arr != ArrangementOrder.ArrangementOrderEnum.Line)
                    {
                        continue;
                    }

                    if ((now - GetLastFormationMeleeContactTime(form)) <= 6.0f)
                    {
                        continue;
                    }

                    Formation enemy = BehaviorSolidWallInfantry.FindPrimaryEnemyFormation(form);
                    if (enemy != null && enemy.CountOfUnits > 0)
                    {
                        float dist = form.CachedAveragePosition.Distance(enemy.CachedAveragePosition);
                        float edge = dist - form.Depth * 0.5f - enemy.Depth * 0.5f;
                        if (edge <= 10.0f)
                        {
                            continue;
                        }
                    }

                    var units = form.UnitsWithoutLooseDetachedOnes;
                    if (units == null || units.Count == 0)
                    {
                        continue;
                    }

                    int frontRankLimit = line.RankCount >= 3 ? 2 : 1;
                    List<KeyValuePair<Agent, int>> frontUnits = new List<KeyValuePair<Agent, int>>(units.Count);
                    List<KeyValuePair<Agent, int>> backUnits = new List<KeyValuePair<Agent, int>>(units.Count);

                    for (int i = 0; i < units.Count; i++)
                    {
                        Agent a = units[i] as Agent;
                        if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount)
                        {
                            continue;
                        }
                        int rank = ((IFormationUnit)a).FormationRankIndex;
                        if (rank < 0)
                        {
                            continue;
                        }
                        int prio = GetFrontRankPriority(a);
                        if (rank < frontRankLimit)
                        {
                            frontUnits.Add(new KeyValuePair<Agent, int>(a, prio));
                        }
                        else
                        {
                            backUnits.Add(new KeyValuePair<Agent, int>(a, prio));
                        }
                    }

                    if (frontUnits.Count == 0 || backUnits.Count == 0)
                    {
                        continue;
                    }

                    frontUnits.Sort(delegate(KeyValuePair<Agent, int> x, KeyValuePair<Agent, int> y) { return x.Value.CompareTo(y.Value); });
                    backUnits.Sort(delegate(KeyValuePair<Agent, int> x, KeyValuePair<Agent, int> y) { return y.Value.CompareTo(x.Value); });

                    int maxSwaps = Math.Min(16, Math.Min(frontUnits.Count, backUnits.Count));
                    for (int s = 0; s < maxSwaps; s++)
                    {
                        if (frontUnits[s].Value >= backUnits[s].Value)
                        {
                            break;
                        }
                        line.SwitchUnitLocations(frontUnits[s].Key, backUnits[s].Key);
                    }
                }
            }
        }

        private void UpdateTeamTacticalScenarios(float now)
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }

            var teams = Mission.Teams;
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
                                if (FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None)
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
                if (mainInf != null && mainArchers != null && Mission.Scene != null)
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

                            bool archerHasAmmo = FormationHasRangedAmmo(mainArchers);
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
                                    WorldPosition fwdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, forwardPos, mainArchers);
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
                                    WorldPosition fwdWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, forwardPos, mainArchers);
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
                                        WorldPosition stallRetWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, stallRetPos, mainArchers);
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
                                WorldPosition retWp = BehaviorSolidWallInfantry.MakeSafeWorldPosition(Mission.Scene, retreatPos, mainArchers);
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

                    bool hasAmmo = FormationHasRangedAmmo(form);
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

        private bool IsEnemyWithinRadius(Agent agent, float radius)
        {
            _nearbyBuffer.Clear();
            Mission.GetNearbyEnemyAgents(agent.Position.AsVec2, radius, agent.Team, _nearbyBuffer);
            for (int e = 0; e < _nearbyBuffer.Count; e++)
            {
                Agent en = _nearbyBuffer[e];
                if (en != null && en.IsActive() && en.IsHuman)
                {
                    return true;
                }
            }
            return false;
        }

        private void UpdateSafeArcherScavenging(float now)
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }

            // Abort any scavenging archers if enemies close within 22m or they already refilled ammo.
            // Track by start timestamp (12s timeout) so archers remain tracked even while WALKING
            // toward a pickup before IsUsingGameObject becomes true!
            if (ScavengingAgents.Count > 0 && Mission.Agents != null)
            {
                Dictionary<int, float> stillScavenging = new Dictionary<int, float>();
                var allAgents = Mission.Agents;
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
                    if (FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None || IsEnemyWithinRadius(a, 22.0f))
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
                        if (FindBowOrCrossbowAmmoType(a) == ItemObject.ItemTypeEnum.Invalid || FindBowOrCrossbowSlotWithAmmo(a) != EquipmentIndex.None)
                        {
                            continue;
                        }
                        if (IsEnemyWithinRadius(a, 22.0f))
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

            if (candidates == null || candidates.Count == 0 || Mission.ActiveMissionObjects == null)
            {
                return;
            }

            List<SpawnedItemEntity> ammoPickups = new List<SpawnedItemEntity>(32);
            var objs = Mission.ActiveMissionObjects;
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

        private void UpdateFreeFireSynchronizedSalvos(float now)
        {
            if (Mission == null || Mission.Teams == null)
            {
                return;
            }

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
                    Formation form = forms[f];
                    if (form == null)
                    {
                        continue;
                    }

                    bool eligible = form.CountOfUnits >= 5 &&
                                    form.QuerySystem != null &&
                                    (form.QuerySystem.IsRangedFormation || form.QuerySystem.IsRangedCavalryFormation) &&
                                    FormationHasBowsOrCrossbows(form) &&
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
                                if (FindBowOrCrossbowSlotWithAmmo(agent) == EquipmentIndex.None)
                                {
                                    continue;
                                }
                                if (IsEnemyWithinRadius(agent, 6.5f))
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
