using System;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.CampaignSystem;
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
        private const float SpacingCheckInterval = 0.10f;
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
        private static bool EnableWidthMatching { get { return Cfg != null && Cfg.EnableWidthMatching; } }
        private static bool EnableAIAutoShieldWall { get { return Cfg == null || Cfg.EnableAIAutoShieldWall; } }
        private static bool EnableOverwhelmRout { get { return Cfg == null || Cfg.EnableOverwhelmRout; } }
        private static bool EnableCombatSpacing { get { return Cfg == null || Cfg.EnableCombatSpacing; } }
        private static bool ShowMoraleBar { get { return Cfg == null || Cfg.ShowMoraleBar; } }
        private static bool ShieldWallStayStill { get { return Cfg == null || Cfg.ShieldWallStayStill; } }
        private static bool KeepTwoHandedInfantryInRearRanks { get { return Cfg == null || Cfg.KeepTwoHandedInfantryInRearRanks; } }
        private static bool PreferLongestMeleeWeapon { get { return Cfg == null || Cfg.PreferLongestMeleeWeapon; } }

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
        private static float WidthMatchDepthFactor { get { return Cfg != null ? Cfg.WidthMatchDepthFactor : 0.40f; } }
        private static float MinCombatSpacing { get { return Cfg != null ? Cfg.MinCombatSpacing : 2.5f; } }
        private static float ShieldWallInfantryTriggerDist { get { return Cfg != null ? Cfg.ShieldWallInfantryTriggerDist : 50.0f; } }
        private static float ShieldWallRangedTriggerDist { get { return Cfg != null ? Cfg.ShieldWallRangedTriggerDist : 140.0f; } }

        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        private float _postDeployTimer;
        private float _cohesionTimer;
        private float _spacingTimer;
        private float _oddsTimer;
        private float _widthSyncTimer;
        private float _weaponSwitchTimer;
        private bool _hasLoggedError;

        private float _allyAvgMorale = 100f;
        private float _enemyAvgMorale = 100f;
        private int _allyWaveringCount;
        private int _enemyWaveringCount;
        private float _allyIndividualMorale = 100f;
        private float _enemyIndividualMorale = 100f;
        private float _allyRegimentMorale = 100f;
        private float _enemyRegimentMorale = 100f;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly HashSet<int> _scriptedAgents = new HashSet<int>();
        private readonly HashSet<int> _regroupingAgents = new HashSet<int>();
        private readonly HashSet<int> _targetDisabledAgents = new HashSet<int>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();
        private readonly Dictionary<Formation, float> _lastArrangementChangeTime = new Dictionary<Formation, float>();

        public override MissionBehaviorType BehaviorType
        {
            get { return MissionBehaviorType.Other; }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _postDeployTimer = 0f;
            _cohesionTimer = 0f;
            _spacingTimer = 0f;
            _oddsTimer = 0f;
            _widthSyncTimer = 0f;
            _weaponSwitchTimer = 0f;
            _hasLoggedError = false;
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _regroupingAgents.Clear();
            _targetDisabledAgents.Clear();
            _formationAnchors.Clear();
            _lastArrangementChangeTime.Clear();
        }

        public override void OnRemoveBehavior()
        {
            base.OnRemoveBehavior();
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _regroupingAgents.Clear();
            _targetDisabledAgents.Clear();
            _formationAnchors.Clear();
            _lastArrangementChangeTime.Clear();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            _nearbyBuffer.Clear();
            _scriptedAgents.Clear();
            _regroupingAgents.Clear();
            _targetDisabledAgents.Clear();
            _formationAnchors.Clear();
            _lastArrangementChangeTime.Clear();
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

                _spacingTimer += dt;
                if (_spacingTimer >= SpacingCheckInterval)
                {
                    _spacingTimer = 0f;
                    if (isField && EnableCombatSpacing)
                    {
                        UpdateCombatSpacingTick();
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
                    if (isField && (EnableWidthMatching || EnableAIAutoShieldWall))
                    {
                        UpdateFormationWidthMatching();
                    }
                }

                _weaponSwitchTimer += dt;
                if (_weaponSwitchTimer >= 0.5f)
                {
                    _weaponSwitchTimer = 0f;
                    if (isField && PreferLongestMeleeWeapon)
                    {
                        UpdatePreferredMeleeWeaponSelection();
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
            float allyIndividualSum = 0f;
            float allyRegimentSum = 0f;
            float enemySum = 0f;
            int enemyTotal = 0;
            int enemyWavering = 0;
            float enemyIndividualSum = 0f;
            float enemyRegimentSum = 0f;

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
                bool isolatedFromWall = !isLooseOrScatter && (closeAllies == 0 || supportAllies <= 1);

                // 1. Moral Scaling: bonus hanya jika dekat dengan regimen utama (tidak pernah menjatuhkan moral cuma karena terisolasi/terpancing agar tidak bisa di-cheese desertir)
                if (ai != null)
                {
                    float individualMorale = GetIndividualTierMorale(agent);
                    float regimentMorale = GetRegimentMorale(
                        formation,
                        closeAllies,
                        supportAllies,
                        farFromRegiment,
                        isolatedFromWall,
                        isLooseOrScatter);
                    float effectiveMorale = individualMorale * 0.40f + regimentMorale * 0.60f;

                    if (!farFromRegiment && supportAllies >= 5 && (isLooseOrScatter || closeAllies >= 1))
                    {
                        float maxBoostedMorale = Math.Max(ai.InitialMorale * 1.25f, 100f);
                        if (ai.Morale < maxBoostedMorale)
                        {
                            ai.Morale = Math.Min(maxBoostedMorale, ai.Morale + SolidWallMoraleBonus);
                        }
                    }

                    bool severeSituation = isolatedFromWall || farFromRegiment || gangEnemies > gangAllies * 2;
                    if (severeSituation)
                    {
                        ai.Morale = ai.Morale * 0.82f + effectiveMorale * 0.18f;
                    }
                    ai.Morale = Math.Max(WaveringMoraleFloor * 0.25f, Math.Min(100f, ai.Morale));

                    bool isPlayerSide = agent.Team != null && (agent.Team.IsPlayerTeam || agent.Team.IsPlayerAlly);
                    if (isPlayerSide)
                    {
                        allySum += ai.Morale;
                        allyTotal++;
                        allyIndividualSum += individualMorale;
                        allyRegimentSum += regimentMorale;
                        if (ai.Morale <= WaveringMoraleFloor + 5f)
                        {
                            allyWavering++;
                        }
                    }
                    else
                    {
                        enemySum += ai.Morale;
                        enemyTotal++;
                        enemyIndividualSum += individualMorale;
                        enemyRegimentSum += regimentMorale;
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

                // 2. Strict 1-Regiment Discipline (HARAM KELUAR BARISAN / NGEJAR KECUALI CHARGE):
                // - Mode Non-Charge (Move / ShieldWall / Line / Advance):
                //   Jika prajurit keluar > 1.5m dari slot formasinya, terisolasi, ATAU targetnya > 2.8m jauhnya,
                //   langsung matikan auto-target & reset targetnya agar tetap baris rapi & tidak ada yang ngejar.
                // - Mode Charge: auto-target penuh (bebas ngejar).
                bool holdFormationLine = false;
                bool targetTooFar = false;
                if (!isLooseOrScatter && !isCharging && EnableRegroupPullBack)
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
                        if (agent.Position.AsVec2.DistanceSquared(currentTarget.Position.AsVec2) > 7.84f)
                        {
                            targetTooFar = true;
                        }
                    }

                    bool isShieldWall = formation.ArrangementOrder != null &&
                        formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall;
                    holdFormationLine = !isShieldWall && (isolatedFromWall || farFromRegiment || driftedFromSlot);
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
                    if (_targetDisabledAgents.Contains(agent.Index))
                    {
                        _targetDisabledAgents.Remove(agent.Index);
                        agent.SetAutomaticTargetSelection(true);
                    }
                }

                if (_regroupingAgents.Contains(agent.Index))
                {
                    _regroupingAgents.Remove(agent.Index);
                    ReleaseScriptedIfNeeded(agent);
                }
                else if (isLooseOrScatter || !EnableCombatSpacing)
                {
                    ReleaseScriptedIfNeeded(agent);
                }
            }

            _allyAvgMorale = allyTotal > 0 ? (allySum / allyTotal) : 0f;
            _allyWaveringCount = allyWavering;
            _allyIndividualMorale = allyTotal > 0 ? (allyIndividualSum / allyTotal) : 100f;
            _allyRegimentMorale = allyTotal > 0 ? (allyRegimentSum / allyTotal) : 100f;
            _enemyAvgMorale = enemyTotal > 0 ? (enemySum / enemyTotal) : 0f;
            _enemyWaveringCount = enemyWavering;
            _enemyIndividualMorale = enemyTotal > 0 ? (enemyIndividualSum / enemyTotal) : 100f;
            _enemyRegimentMorale = enemyTotal > 0 ? (enemyRegimentSum / enemyTotal) : 100f;
        }

        private float GetIndividualTierMorale(Agent agent)
        {
            if (agent == null)
            {
                return 60f;
            }

            int tier = 0;
            var character = agent.Character;
            var characterObject = character as CharacterObject;
            if (characterObject != null)
            {
                tier = characterObject.GetBattleTier();
            }
            else if (character != null)
            {
                tier = (character.Level - 1) / 10;
            }

            tier = Math.Max(0, Math.Min(7, tier));
            return 55f + tier * 7f;
        }

        private float GetRegimentMorale(
            Formation formation,
            int closeAllies,
            int supportAllies,
            bool farFromRegiment,
            bool isolated,
            bool looseOrScatter)
        {
            float morale = 100f;

            if (formation != null)
            {
                if (closeAllies >= 5)
                {
                    morale += 8f;
                }
                else if (closeAllies >= 2)
                {
                    morale += 3f;
                }

                if (formation.ArrangementOrder != null &&
                    formation.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                {
                    morale += 5f;
                }

                float countFactor = formation.CountOfUnitsWithoutDetachedOnes;
                if (countFactor <= 5)
                {
                    morale -= 35f;
                }
                else if (countFactor <= 15)
                {
                    morale -= 25f;
                }
                else if (countFactor <= 30)
                {
                    morale -= 12f;
                }
            }

            if (farFromRegiment)
            {
                morale -= 22f;
            }
            if (isolated)
            {
                morale -= 18f;
            }
            if (looseOrScatter)
            {
                morale -= 12f;
            }
            if (supportAllies <= 1)
            {
                morale -= 15f;
            }
            else if (supportAllies < 5)
            {
                morale -= 5f;
            }

            return Math.Max(20f, Math.Min(100f, morale));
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
                Imgui.Text(string.Format("  Individual: {0:F0}% | Regiment: {1:F0}%", _allyIndividualMorale, _allyRegimentMorale));
                Imgui.ProgressBar(allyNorm);
                Imgui.Text(string.Format("Enemies: {0:F0}% | Wavering: {1}", _enemyAvgMorale, _enemyWaveringCount));
                Imgui.Text(string.Format("  Individual: {0:F0}% | Regiment: {1:F0}%", _enemyIndividualMorale, _enemyRegimentMorale));
                Imgui.ProgressBar(enemyNorm);
                Imgui.End();
                Imgui.EndMainThreadScope();
            }
            catch
            {
            }
        }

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

            float minDist = MinCombatSpacing;

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
                    continue;
                }

                Formation form = agent.Formation;
                if (TryKeepFacingEnemyWhileFallingBack(agent, form))
                {
                    continue;
                }
                if (IsLooseOrScatter(form) || _regroupingAgents.Contains(agent.Index))
                {
                    continue;
                }

                bool isShieldWall = form.ArrangementOrder != null &&
                    form.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall &&
                    !IsFormationCharging(form) &&
                    !IsFormationFallingBack(form);

                if (isShieldWall)
                {
                    if (IsFormationThrowablePhase(form))
                    {
                        Vec2 throwEnemyDir = form.QuerySystem.WeightedAverageEnemyPosition - agent.Position.AsVec2;
                        if (throwEnemyDir.LengthSquared < 0.001f)
                        {
                            throwEnemyDir = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                        }
                        throwEnemyDir.Normalize();
                        agent.LookDirectionAsAngle = throwEnemyDir.RotationInRadians;
                        agent.SetAutomaticTargetSelection(true);
                        ReleaseScriptedIfNeeded(agent);
                        continue;
                    }

                    if (!form.OrderPositionIsValid)
                    {
                        continue;
                    }

                    Vec2 enemyDirection = form.QuerySystem.WeightedAverageEnemyPosition - agent.Position.AsVec2;
                    if (enemyDirection.LengthSquared < 0.001f)
                    {
                        enemyDirection = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                    }
                    enemyDirection.Normalize();
                    float faceAngle = enemyDirection.RotationInRadians;

                    if (IsFormationCharging(form) || IsFormationFallingBack(form))
                    {
                        ReleaseScriptedIfNeeded(agent);
                    }
                    else
                    {
                        agent.LookDirectionAsAngle = faceAngle;
                        agent.SetAutomaticTargetSelection(true);
                        ReleaseScriptedIfNeeded(agent);
                    }
                }
            }
        }

        private float GetAgentMeleeReach(Agent agent)
        {
            if (agent == null)
            {
                return 1.2f;
            }

            MissionWeapon activeWeapon = agent.WieldedWeapon;
            if (!activeWeapon.IsEmpty &&
                activeWeapon.Item != null &&
                activeWeapon.Item.PrimaryWeapon != null &&
                activeWeapon.Item.PrimaryWeapon.IsMeleeWeapon &&
                activeWeapon.Item.PrimaryWeapon.WeaponLength > 0)
            {
                return activeWeapon.Item.PrimaryWeapon.WeaponLength / 100f;
            }

            MissionEquipment equipment = agent.Equipment;
            if (equipment == null)
            {
                return 1.2f;
            }

            float bestLength = 0f;
            EquipmentIndex[] slots = new[]
            {
                EquipmentIndex.Weapon0,
                EquipmentIndex.Weapon1,
                EquipmentIndex.Weapon2,
                EquipmentIndex.Weapon3
            };

            for (int i = 0; i < slots.Length; i++)
            {
                MissionWeapon weapon = equipment[slots[i]];
                if (weapon.IsEmpty ||
                    weapon.Item == null ||
                    weapon.Item.PrimaryWeapon == null ||
                    !weapon.Item.PrimaryWeapon.IsMeleeWeapon)
                {
                    continue;
                }

                bestLength = Math.Max(bestLength, weapon.Item.PrimaryWeapon.WeaponLength);
            }

            if (bestLength <= 0f)
            {
                return 1.2f;
            }

            return bestLength / 100f;
        }

        private float GetAverageFormationReach(Formation formation)
        {
            if (formation == null)
            {
                return 1.2f;
            }

            var units = formation.UnitsWithoutLooseDetachedOnes;
            if (units == null)
            {
                return 1.2f;
            }

            float total = 0f;
            int count = 0;
            for (int i = 0; i < units.Count; i++)
            {
                Agent agent = units[i] as Agent;
                if (agent == null || !agent.IsActive())
                {
                    continue;
                }
                total += GetAgentMeleeReach(agent);
                count++;
            }
            return count > 0 ? total / count : 1.2f;
        }

        private float GetAverageOpposingInfantryReach(Formation formation)
        {
            if (formation == null || formation.Team == null)
            {
                return 1.2f;
            }

            float total = 0f;
            int count = 0;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return 1.2f;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side == formation.Team.Side)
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
                    Formation enemyFormation = formations[f];
                    if (enemyFormation == null ||
                        enemyFormation.CountOfUnits <= 0 ||
                        enemyFormation.QuerySystem == null ||
                        !enemyFormation.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    float reach = GetAverageFormationReach(enemyFormation);
                    total += reach * enemyFormation.CountOfUnits;
                    count += enemyFormation.CountOfUnits;
                }
            }

            return count > 0 ? total / count : 1.2f;
        }

        private float GetScaledSpearGap(float baseGap, float ownReach, float enemyReach)
        {
            float reachAverage = (ownReach + enemyReach) * 0.5f;
            float reachScale = Math.Max(0.75f, Math.Min(1.50f, reachAverage / 1.65f));
            float unitGap = baseGap * reachScale;
            float longerWeaponBonus = Math.Max(0f, ownReach - enemyReach) * 0.35f;
            float enemyWeaponBonus = Math.Max(0f, enemyReach - ownReach) * 0.25f;
            return Math.Max(1.0f, Math.Min(5.5f, unitGap + enemyWeaponBonus - longerWeaponBonus));
        }

        private bool TryKeepFacingEnemyWhileFallingBack(Agent agent, Formation form)
        {
            if (form == null || form.QuerySystem == null || !form.OrderPositionIsValid)
            {
                return false;
            }

            bool isFallBack = IsFormationFallingBack(form);
            if (!isFallBack)
            {
                return false;
            }

            Vec2 pos = agent.Position.AsVec2;
            Vec2 toEnemy = form.QuerySystem.WeightedAverageEnemyPosition - pos;
            if (toEnemy.LengthSquared < 0.001f)
            {
                toEnemy = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
            }
            toEnemy.Normalize();

            WorldPosition slotPos = form.GetOrderPositionOfUnit(agent);
            if (!IsValidNavPos(slotPos))
            {
                return false;
            }

            Vec2 toSlot = slotPos.AsVec2 - pos;
            if (toSlot.LengthSquared < 0.25f)
            {
                return false;
            }

            float faceEnemyAngle = toEnemy.RotationInRadians;
            agent.LookDirectionAsAngle = faceEnemyAngle;
            form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
            ReleaseScriptedIfNeeded(agent);
            return true;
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
                    int supportZoneAllies = 1;
                    Vec2 pos = agent.Position.AsVec2;
                    float frontlineSq = FrontlineRadius * FrontlineRadius;
                    float supportZoneRadius = Math.Max(FrontlineRadius * 2.0f, 25.0f);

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
                            Agent fallbackAnchor = null;
                            if (fallbackRegiment != null)
                            {
                                _formationAnchors.TryGetValue(fallbackRegiment, out fallbackAnchor);
                            }

                            if (fallbackRegiment != null && fallbackAnchor != null && fallbackAnchor.IsActive())
                            {
                                // Mundur teratur sambil tetap menghadap musuh & gabung ke regimen infanteri lain yang masih bertahan
                                ai.Morale = Math.Max(WaveringMoraleFloor, ai.Morale - OverwhelmMoraleShock * 0.5f);
                                agent.Formation = fallbackRegiment;
                                if (agent.CanBeAssignedForScriptedMovement())
                                {
                                    WorldPosition targetPos = fallbackAnchor.GetWorldPosition();
                                    if (IsValidNavPos(targetPos))
                                    {
                                        Vec2 toEnemy = (fallbackRegiment.QuerySystem != null)
                                            ? (fallbackRegiment.QuerySystem.WeightedAverageEnemyPosition - agent.Position.AsVec2)
                                            : new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                                        if (toEnemy.LengthSquared < 0.001f)
                                        {
                                            toEnemy = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                                        }
                                        toEnemy.Normalize();
                                        agent.SetScriptedPositionAndDirection(ref targetPos, toEnemy.RotationInRadians, false, Agent.AIScriptedFrameFlags.DoNotRun);
                                        _scriptedAgents.Add(agent.Index);
                                        _regroupingAgents.Add(agent.Index);
                                    }
                                }
                            }
                            else
                            {
                                // Tidak ada regiment lain: Wavering dulu; baru full rout di bawah floor.
                                ai.Morale = Math.Max(WaveringMoraleFloor, ai.Morale - OverwhelmMoraleShock * 0.25f);
                                if (ai.Morale <= WaveringMoraleFloor)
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

                    if (EnableAIAutoShieldWall)
                    {
                        float now = Mission.CurrentTime;
                        float lastChange;
                        _lastArrangementChangeTime.TryGetValue(form, out lastChange);
                        if (now - lastChange >= 6.0f)
                        {
                            var arr = form.ArrangementOrder.OrderEnum;
                            bool shouldShieldWall = ShouldHoldShieldWallNow(form, 0f);
                            bool clearlyFarAway = !ShouldHoldShieldWallNow(form, 30f);

                            if (HasInfantryAdvantageForFormation(form))
                            {
                                shouldShieldWall = false;
                            }

                            if (shouldShieldWall)
                            {
                                if (IsFormationThrowablePhase(form))
                                {
                                    if (form.IsAIControlled)
                                    {
                                        form.SetMovementOrder(MovementOrder.MovementOrderStop);
                                    }
                                }
                                if (KeepTwoHandedInfantryInRearRanks && HasTwoHandedInfantryWithoutShield(form))
                                {
                                    continue;
                                }
                                if (arr == ArrangementOrder.ArrangementOrderEnum.Line ||
                                    arr == ArrangementOrder.ArrangementOrderEnum.Loose)
                                {
                                    form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                                    _lastArrangementChangeTime[form] = now;
                                }
                            }
                            else if (clearlyFarAway && arr == ArrangementOrder.ArrangementOrderEnum.ShieldWall && !IsFormationCharging(form))
                            {
                                form.SetArrangementOrder(ArrangementOrder.ArrangementOrderLine);
                                _lastArrangementChangeTime[form] = now;
                            }
                        }
                    }

                    if (!EnableWidthMatching)
                    {
                        continue;
                    }

                    float opposingWidth;
                    int opposingCount;
                    if (!TryGetNearestOpposingInfantry(form, out opposingWidth, out opposingCount))
                    {
                        continue;
                    }

                    float ownCount = form.CountOfUnits;
                    float ratio = opposingCount > 0 ? ownCount / opposingCount : 1f;

                    float minimumSafeWidth = form.MinimumWidth;
                    float maximumSafeWidth = Math.Max(minimumSafeWidth, form.MaximumWidth * WidthMatchDepthFactor);

                    float targetW;
                    if (ratio >= 1.15f)
                    {
                        float flankBonus = Math.Min(0.15f, (ratio - 1f) * 0.10f);
                        targetW = opposingWidth * (1f + flankBonus);
                        targetW = Math.Min(maximumSafeWidth, targetW);
                    }
                    else if (ratio >= 0.55f)
                    {
                        targetW = opposingWidth;
                        targetW = Math.Min(maximumSafeWidth, targetW);
                    }
                    else
                    {
                        targetW = opposingWidth * 0.85f;
                        targetW = Math.Max(minimumSafeWidth, targetW);
                        targetW = Math.Min(maximumSafeWidth, targetW);
                    }

                    targetW = Math.Max(minimumSafeWidth, targetW);

                    float nowW = Mission.CurrentTime;
                    float lastWChange;
                    _lastArrangementChangeTime.TryGetValue(form, out lastWChange);
                    if (nowW - lastWChange >= 6.0f && Math.Abs(form.Width - targetW) > 5.0f)
                    {
                        form.SetFormOrder(FormOrder.FormOrderCustom(targetW), true);
                        _lastArrangementChangeTime[form] = nowW;
                    }
                }
            }
        }

        private bool TryGetNearestOpposingInfantry(
            Formation ownFormation,
            out float opposingWidth,
            out int opposingCount)
        {
            opposingWidth = 0f;
            opposingCount = 0;
            if (ownFormation == null ||
                ownFormation.Team == null ||
                ownFormation.QuerySystem == null)
            {
                return false;
            }

            Vec2 ownPosition = ownFormation.QuerySystem.AverageAllyPosition;
            float nearestDistanceSquared = float.MaxValue;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return false;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side == ownFormation.Team.Side)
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
                    Formation enemyFormation = formations[f];
                    if (enemyFormation == null ||
                        enemyFormation.CountOfUnits <= 0 ||
                        enemyFormation.QuerySystem == null ||
                        !enemyFormation.QuerySystem.IsInfantryFormation ||
                        enemyFormation.Width <= 0f)
                    {
                        continue;
                    }

                    float distanceSquared =
                        ownPosition.DistanceSquared(enemyFormation.QuerySystem.AverageAllyPosition);
                    if (distanceSquared < nearestDistanceSquared)
                    {
                        nearestDistanceSquared = distanceSquared;
                        opposingWidth = enemyFormation.Width;
                        opposingCount = enemyFormation.CountOfUnits;
                    }
                }
            }

            return opposingWidth > 0f;
        }

        private void UpdatePreferredMeleeWeaponSelection()
        {
            var agents = Mission.Agents;
            if (agents == null)
            {
                return;
            }

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i];
                if (!IsEligibleInfantry(agent))
                {
                    continue;
                }

                if (IsFormationThrowablePhase(agent.Formation))
                {
                    EquipFormationThrowable(agent);
                    continue;
                }

                MissionEquipment equipment = agent.Equipment;
                if (equipment == null)
                {
                    continue;
                }

                EquipmentIndex bestSlot = EquipmentIndex.None;
                int bestLength = -1;
                EquipmentIndex[] slots = new[]
                {
                    EquipmentIndex.Weapon0,
                    EquipmentIndex.Weapon1,
                    EquipmentIndex.Weapon2,
                    EquipmentIndex.Weapon3
                };

                for (int s = 0; s < slots.Length; s++)
                {
                    EquipmentIndex slot = slots[s];
                    MissionWeapon weapon = equipment[slot];
                    if (weapon.IsEmpty || weapon.Item == null || weapon.Item.PrimaryWeapon == null)
                    {
                        continue;
                    }

                    WeaponComponentData primary = weapon.Item.PrimaryWeapon;
                    if (!primary.IsMeleeWeapon)
                    {
                        continue;
                    }

                    int length = primary.WeaponLength;
                    if (length > bestLength)
                    {
                        bestLength = length;
                        bestSlot = slot;
                    }
                }

                if (bestSlot != EquipmentIndex.None &&
                    agent.GetPrimaryWieldedItemIndex() != bestSlot)
                {
                    agent.TryToWieldWeaponInSlot(
                        bestSlot,
                        Agent.WeaponWieldActionType.Instant,
                        false);
                }
            }
        }

        private void EquipFormationThrowable(Agent agent)
        {
            if (agent == null)
            {
                return;
            }

            MissionEquipment equipment = agent.Equipment;
            if (equipment == null)
            {
                return;
            }

            EquipmentIndex[] slots = new[]
            {
                EquipmentIndex.Weapon0,
                EquipmentIndex.Weapon1,
                EquipmentIndex.Weapon2,
                EquipmentIndex.Weapon3
            };

            EquipmentIndex bestSlot = EquipmentIndex.None;
            int bestLength = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                EquipmentIndex slot = slots[i];
                MissionWeapon weapon = equipment[slot];
                if (weapon.IsEmpty ||
                    weapon.Item == null ||
                    weapon.Item.PrimaryWeapon == null ||
                    !weapon.Item.PrimaryWeapon.IsConsumable ||
                    weapon.Amount <= 0)
                {
                    continue;
                }

                int length = weapon.Item.PrimaryWeapon.WeaponLength;
                if (length > bestLength)
                {
                    bestLength = length;
                    bestSlot = slot;
                }
            }

            if (bestSlot != EquipmentIndex.None &&
                agent.GetPrimaryWieldedItemIndex() != bestSlot)
            {
                agent.TryToWieldWeaponInSlot(
                    bestSlot,
                    Agent.WeaponWieldActionType.Instant,
                    false);
            }
        }

        private bool IsFormationThrowablePhase(Formation formation)
        {
            if (formation == null)
            {
                return false;
            }

            var units = formation.UnitsWithoutLooseDetachedOnes;
            if (units == null)
            {
                return false;
            }

            for (int i = 0; i < units.Count; i++)
            {
                Agent agent = units[i] as Agent;
                if (agent == null || !agent.IsActive())
                {
                    continue;
                }

                MissionEquipment equipment = agent.Equipment;
                if (equipment == null)
                {
                    continue;
                }

                EquipmentIndex[] slots = new[]
                {
                    EquipmentIndex.Weapon0,
                    EquipmentIndex.Weapon1,
                    EquipmentIndex.Weapon2,
                    EquipmentIndex.Weapon3
                };

                for (int s = 0; s < slots.Length; s++)
                {
                    MissionWeapon weapon = equipment[slots[s]];
                    if (weapon.IsEmpty ||
                        weapon.Item == null ||
                        weapon.Item.PrimaryWeapon == null ||
                        !weapon.Item.PrimaryWeapon.IsConsumable)
                    {
                        continue;
                    }

                    if (weapon.Amount > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void RearrangeShieldWallTwoHandedToRear()
        {
            if (!KeepTwoHandedInfantryInRearRanks)
            {
                return;
            }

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
                    Formation formation = formations[f];
                    if (formation == null ||
                        formation.ArrangementOrder == null ||
                        formation.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                    {
                        continue;
                    }

                    var units = formation.UnitsWithoutLooseDetachedOnes;
                    if (units == null)
                    {
                        continue;
                    }

                    int rearRank = 0;
                    for (int i = 0; i < units.Count; i++)
                    {
                        IFormationUnit unit = units[i];
                        if (unit != null)
                        {
                            rearRank = Math.Max(rearRank, unit.FormationRankIndex);
                        }
                    }

                    for (int i = 0; i < units.Count; i++)
                    {
                        IFormationUnit unit = units[i];
                        Agent agent = unit as Agent;
                        if (agent == null ||
                            !agent.IsActive() ||
                            agent.HasShieldCached ||
                            agent.WieldedWeapon.IsEmpty ||
                            agent.WieldedWeapon.CurrentUsageItem == null ||
                            !agent.WieldedWeapon.CurrentUsageItem.IsTwoHanded)
                        {
                            continue;
                        }

                        unit.FormationRankIndex = rearRank;
                    }
                }
            }
        }

        private bool HasTwoHandedInfantryWithoutShield(Formation formation)
        {
            if (formation == null)
            {
                return false;
            }

            var agents = formation.UnitsWithoutLooseDetachedOnes;
            if (agents == null)
            {
                return false;
            }

            for (int i = 0; i < agents.Count; i++)
            {
                Agent agent = agents[i] as Agent;
                if (agent == null || !agent.IsActive() || agent.HasShieldCached)
                {
                    continue;
                }

                MissionWeapon wielded = agent.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsTwoHanded)
                {
                    return true;
                }
            }
            return false;
        }

        private int CountInfantryInSide(BattleSideEnum side)
        {
            int count = 0;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return 0;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side != side)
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
                    Formation formation = formations[f];
                    if (formation != null &&
                        formation.CountOfUnits > 0 &&
                        formation.QuerySystem != null &&
                        formation.QuerySystem.IsInfantryFormation)
                    {
                        count += formation.CountOfUnits;
                    }
                }
            }
            return count;
        }

        private int CountInfantryInOpposingSides(BattleSideEnum side)
        {
            int count = 0;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return 0;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side == side)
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
                    Formation formation = formations[f];
                    if (formation != null &&
                        formation.CountOfUnits > 0 &&
                        formation.QuerySystem != null &&
                        formation.QuerySystem.IsInfantryFormation)
                    {
                        count += formation.CountOfUnits;
                    }
                }
            }
            return count;
        }

        private bool HasInfantryAdvantageForFormation(Formation formation)
        {
            if (formation == null || formation.Team == null || formation.QuerySystem == null)
            {
                return false;
            }

            float ownCount = formation.CountOfUnits;
            float enemyCount = 0f;
            Vec2 ownPosition = formation.QuerySystem.AverageAllyPosition;
            var teams = Mission.Teams;
            if (teams == null)
            {
                return false;
            }

            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid || team.Side == formation.Team.Side)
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
                    Formation enemyFormation = formations[f];
                    if (enemyFormation == null ||
                        enemyFormation.CountOfUnits <= 0 ||
                        enemyFormation.QuerySystem == null ||
                        !enemyFormation.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    if (ownPosition.DistanceSquared(enemyFormation.QuerySystem.AverageAllyPosition) <= 625f)
                    {
                        enemyCount += enemyFormation.CountOfUnits;
                    }
                }
            }

            return ownCount >= enemyCount * 1.15f;
        }

        private bool ShouldHoldShieldWallNow(Formation form, float extraBuffer)
        {
            if (form == null || form.Team == null || form.QuerySystem == null)
            {
                return false;
            }

            int ownCount = CountInfantryInSide(form.Team.Side);
            int enemyCount = CountInfantryInOpposingSides(form.Team.Side);
            if (ownCount <= 0 || enemyCount <= 0)
            {
                return false;
            }

            if (ownCount >= enemyCount * 1.15f)
            {
                return false;
            }

            Vec2 myPos = form.QuerySystem.AverageAllyPosition;
            float infDist = ShieldWallInfantryTriggerDist + extraBuffer;
            float rangedDist = ShieldWallRangedTriggerDist + extraBuffer;
            float infDistSq = infDist * infDist;
            float rangedDistSq = rangedDist * rangedDist;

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

        private bool IsFormationFallingBack(Formation formation)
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
            return order.OrderEnum == MovementOrder.MovementOrderEnum.FallBack;
        }

        private bool IsFormationAdvancingOrCharging(Formation formation)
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
                   order.OrderEnum == MovementOrder.MovementOrderEnum.ChargeToTarget ||
                   order.OrderEnum == MovementOrder.MovementOrderEnum.Advance;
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
            if (agent != null)
            {
                _regroupingAgents.Remove(agent.Index);
                if (_scriptedAgents.Contains(agent.Index))
                {
                    _scriptedAgents.Remove(agent.Index);
                    if (agent.IsActive() && agent.IsAIControlled)
                    {
                        agent.SetScriptedFlags(Agent.AIScriptedFrameFlags.None);
                        agent.DisableScriptedMovement();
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
