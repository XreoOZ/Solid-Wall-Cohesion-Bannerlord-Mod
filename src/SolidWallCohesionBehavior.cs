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
        private const float PostDeploymentDelay = 2.0f;
        private const float CohesionCheckInterval = 0.5f;
        private const float OddsCheckInterval = 1.0f;
        private const float WidthSyncInterval = 2.0f;

        private const float RejoinRegimentDist = 10.0f;
        private const float WaveringMoraleStep = 3.0f;
        private const float OverwhelmMoraleShock = 18.0f;

        private static ModSettings Cfg
        {
            get { return ModSettings.Instance; }
        }

        private static bool EnableMod { get { return Cfg == null || Cfg.EnableMod; } }
        private static bool EnableRegroupPullBack { get { return Cfg == null || Cfg.EnableRegroupPullBack; } }
        private static bool EnableWidthMatching { get { return Cfg == null || Cfg.EnableWidthMatching; } }
        private static bool EnableOverwhelmRout { get { return Cfg == null || Cfg.EnableOverwhelmRout; } }

        private static float CloseCohesionRadius { get { return Cfg != null ? Cfg.CloseCohesionRadius : 3.0f; } }
        private static float GangRadius { get { return Cfg != null ? Cfg.GangRadius : 5.0f; } }
        private static float SupportRadius { get { return Cfg != null ? Cfg.SupportRadius : 10.0f; } }
        private static float MaxRegimentDrift { get { return Cfg != null ? Cfg.MaxRegimentDrift : 18.0f; } }
        private static float WaveringMoraleFloor { get { return Cfg != null ? Cfg.WaveringMoraleFloor : 25.0f; } }
        private static float SolidWallMoraleBonus { get { return Cfg != null ? Cfg.SolidWallMoraleBonus : 2.0f; } }

        private static float FrontlineRadius { get { return Cfg != null ? Cfg.FrontlineRadius : 12.0f; } }
        private static int FrontlineOutnumberRatio { get { return Cfg != null ? Cfg.FrontlineOutnumberRatio : 4; } }
        private static int FrontlineMinEnemies { get { return Cfg != null ? Cfg.FrontlineMinEnemies : 12; } }
        private static int GlobalRoutMaxAllies { get { return Cfg != null ? Cfg.GlobalRoutMaxAllies : 15; } }
        private static int GlobalRoutRatio { get { return Cfg != null ? Cfg.GlobalRoutRatio : 4; } }
        private static float WidthMatchDepthFactor { get { return Cfg != null ? Cfg.WidthMatchDepthFactor : 0.70f; } }

        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        private float _postDeployTimer;
        private float _cohesionTimer;
        private float _oddsTimer;
        private float _widthSyncTimer;
        private bool _hasLoggedError;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly HashSet<int> _scriptedAgents = new HashSet<int>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();

        public override MissionBehaviorType BehaviorType
        {
            get { return MissionBehaviorType.Other; }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _postDeployTimer = 0f;
            _cohesionTimer = 0f;
            _oddsTimer = 0f;
            _widthSyncTimer = 0f;
            _hasLoggedError = false;
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _formationAnchors.Clear();
        }

        public override void OnRemoveBehavior()
        {
            base.OnRemoveBehavior();
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _formationAnchors.Clear();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _formationAnchors.Clear();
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

            if (_postDeployTimer < PostDeploymentDelay)
            {
                _postDeployTimer += dt;
                return;
            }

            try
            {
                _cohesionTimer += dt;
                if (_cohesionTimer >= CohesionCheckInterval)
                {
                    _cohesionTimer = 0f;
                    UpdateInfantryCohesionAndMorale(isField);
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
            }
            catch (Exception ex)
            {
                LogErrorOnce(ex);
            }
        }

        private void UpdateInfantryCohesionAndMorale(bool isField)
        {
            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            ComputeFormationMainClusters();

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
                    ReleaseScriptedIfNeeded(agent);
                    continue;
                }

                Formation formation = agent.Formation;
                CommonAIComponent ai = agent.CommonAIComponent;

                int closeAllies;
                int supportAllies;
                int gangAllies;
                int gangEnemies;
                AnalyzeLocalSituation(agent, out closeAllies, out supportAllies, out gangAllies, out gangEnemies);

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
                bool outnumberedInGang = gangEnemies >= gangAllies * 2;
                bool isolatedFromWall = !isLooseOrScatter && (closeAllies == 0 || supportAllies <= 1);

                // 1. Moral Scaling: bonus hanya jika dekat dengan regimen utama (anti mini-gang terpisah)
                if (ai != null)
                {
                    if (!farFromRegiment && supportAllies >= 5 && (isLooseOrScatter || closeAllies >= 1) && !outnumberedInGang)
                    {
                        float maxBoostedMorale = Math.Max(ai.InitialMorale * 1.25f, 100f);
                        if (ai.Morale < maxBoostedMorale)
                        {
                            ai.Morale = Math.Min(maxBoostedMorale, ai.Morale + SolidWallMoraleBonus);
                        }
                    }
                    else if (farFromRegiment || isolatedFromWall || (isCharging && outnumberedInGang))
                    {
                        if (ai.Morale > WaveringMoraleFloor)
                        {
                            ai.Morale = Math.Max(WaveringMoraleFloor, ai.Morale - WaveringMoraleStep);
                        }
                    }
                }

                if (!isField)
                {
                    continue;
                }

                // 2. Regroup Logic:
                // - Saat Loose/Scatter: jangan ditarik ke tengah (biar bisa spread out rapi).
                // - Saat Charge: berani maju kalau 1v1/imbang di 5m; jika kalah 1v2 (outnumberedInGang) -> mundur cari cluster utama regimen.
                // - Saat non-Charge (ShieldWall/Line/Square): hanya tarik unit yang benar-benar nyasar jauh di luar lebar formasi atau terisolasi.
                bool shouldRegroup = false;
                if (!isLooseOrScatter)
                {
                    if (isCharging)
                    {
                        shouldRegroup = outnumberedInGang || (farFromRegiment && gangEnemies == 0);
                    }
                    else
                    {
                        shouldRegroup = farFromRegiment || isolatedFromWall;
                    }
                }

                if (shouldRegroup && hasValidAnchor && EnableRegroupPullBack)
                {
                    if (agent.CanBeAssignedForScriptedMovement())
                    {
                        WorldPosition anchorPos = anchorAgent.GetWorldPosition();
                        if (IsValidNavPos(anchorPos))
                        {
                            agent.SetScriptedPosition(ref anchorPos, false, Agent.AIScriptedFrameFlags.None);
                            _scriptedAgents.Add(agent.Index);
                        }
                    }
                }
                else
                {
                    // Lepas kontrol jika sudah kembali dekat regimen atau kembali seimbang atau mode Loose/Scatter
                    if (isLooseOrScatter || !hasValidAnchor || distToRegiment <= RejoinRegimentDist || (!isCharging && !isolatedFromWall && !farFromRegiment) || (isCharging && !outnumberedInGang))
                    {
                        ReleaseScriptedIfNeeded(agent);
                    }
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

            // Sample up to ~24 units evenly across the formation for fast O(1) cluster detection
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

        private void AnalyzeLocalSituation(
            Agent agent,
            out int closeAllies,
            out int supportAllies,
            out int gangAllies,
            out int gangEnemies)
        {
            closeAllies = 0;
            supportAllies = 0;
            gangAllies = 1; // include self
            gangEnemies = 0;

            Vec2 pos = agent.Position.AsVec2;
            float closeSq = CloseCohesionRadius * CloseCohesionRadius;
            float gangSq = GangRadius * GangRadius;

            _nearbyBuffer.Clear();
            Mission.GetNearbyAgents(pos, SupportRadius, _nearbyBuffer);

            for (int i = 0; i < _nearbyBuffer.Count; i++)
            {
                Agent other = _nearbyBuffer[i];
                if (other == null || other == agent || !other.IsActive() || !other.IsHuman)
                {
                    continue;
                }

                CommonAIComponent otherAi = other.CommonAIComponent;
                if (otherAi != null && (otherAi.IsRetreating || otherAi.IsPanicked))
                {
                    continue;
                }

                float dSq = pos.DistanceSquared(other.Position.AsVec2);
                if (other.Team == agent.Team)
                {
                    if (!other.HasMount)
                    {
                        supportAllies++;
                        if (dSq <= closeSq)
                        {
                            closeAllies++;
                        }
                        if (dSq <= gangSq)
                        {
                            gangAllies++;
                        }
                    }
                }
                else if (other.Team != null && agent.Team != null && other.Team.Side != agent.Team.Side)
                {
                    if (dSq <= gangSq)
                    {
                        gangEnemies++;
                    }
                }
            }
        }

        private void UpdateFrontlineAndGlobalOdds()
        {
            var agents = Mission.Agents;
            if (agents != null)
            {
                for (int i = 0; i < agents.Count; i++)
                {
                    Agent agent = agents[i];
                    if (!IsEligibleInfantry(agent))
                    {
                        continue;
                    }

                    int localAllies = 1;
                    int localEnemies = 0;
                    Vec2 pos = agent.Position.AsVec2;

                    _nearbyBuffer.Clear();
                    Mission.GetNearbyAgents(pos, FrontlineRadius, _nearbyBuffer);

                    for (int j = 0; j < _nearbyBuffer.Count; j++)
                    {
                        Agent other = _nearbyBuffer[j];
                        if (other != null && other != agent && other.IsActive() && other.IsHuman)
                        {
                            CommonAIComponent otherAi = other.CommonAIComponent;
                            if (otherAi == null || (!otherAi.IsRetreating && !otherAi.IsPanicked))
                            {
                                if (other.Team == agent.Team)
                                {
                                    localAllies++;
                                }
                                else if (other.Team != null && agent.Team != null && other.Team.Side != agent.Team.Side)
                                {
                                    localEnemies++;
                                }
                            }
                        }
                    }

                    if (localEnemies >= FrontlineMinEnemies && localEnemies >= localAllies * FrontlineOutnumberRatio)
                    {
                        CommonAIComponent ai = agent.CommonAIComponent;
                        if (ai != null)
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

        private void UpdateFormationWidthMatching()
        {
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

                float opposingInfantryWidth = GetLargestOpposingInfantryWidth(team.Side);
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

                    float minW = form.MinimumWidth;
                    float maxSafeW = Math.Max(minW, form.MaximumWidth * WidthMatchDepthFactor);
                    float targetW = opposingInfantryWidth;
                    if (targetW < minW)
                    {
                        targetW = minW;
                    }
                    else if (targetW > maxSafeW)
                    {
                        targetW = maxSafeW;
                    }

                    if (Math.Abs(form.Width - targetW) > 3.0f)
                    {
                        form.SetFormOrder(FormOrder.FormOrderCustom(targetW), true);
                    }
                }
            }
        }

        private float GetLargestOpposingInfantryWidth(BattleSideEnum mySide)
        {
            var teams = Mission.Teams;
            float bestWidth = 0f;
            int bestCount = 0;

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
            if (formation == null || MovementOrderField == null)
            {
                return false;
            }
            object val = MovementOrderField.GetValue(formation);
            if (!(val is MovementOrder))
            {
                return false;
            }
            MovementOrder order = (MovementOrder)val;
            return order.OrderEnum == MovementOrder.MovementOrderEnum.Charge ||
                   order.OrderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget;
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
                    agent.DisableScriptedMovement();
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
