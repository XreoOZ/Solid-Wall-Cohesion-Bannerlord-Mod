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
        private const float FastControlInterval = 0.10f;
        private const float CohesionCheckInterval = 0.50f;
        private const float WeaponSwitchInterval = 0.60f;
        private const float OddsCheckInterval = 1.00f;
        private const float WidthSyncInterval = 2.00f;

        private const float OverwhelmMoraleShock = 18.0f;
        private const float MaxProjectileHoldSeconds = 30.0f;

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

        private float _allyAvgMorale = 100f;
        private float _enemyAvgMorale = 100f;
        private int _allyWaveringCount;
        private int _enemyWaveringCount;

        private readonly MBList<Agent> _nearbyBuffer = new MBList<Agent>();
        private readonly HashSet<int> _scriptedAgents = new HashSet<int>();
        private readonly HashSet<int> _targetDisabledAgents = new HashSet<int>();
        private readonly Dictionary<Formation, Agent> _formationAnchors = new Dictionary<Formation, Agent>();
        private readonly Dictionary<Formation, WorldPosition> _projectileHoldPositions = new Dictionary<Formation, WorldPosition>();
        private readonly Dictionary<Formation, float> _projectileHoldStartTime = new Dictionary<Formation, float>();
        private readonly HashSet<Formation> _projectileHoldCompleted = new HashSet<Formation>();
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

        public override void OnRemoveBehavior()
        {
            base.OnRemoveBehavior();
            ResetState();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            ResetState();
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
            _projectileHoldStartTime.Clear();
            _projectileHoldCompleted.Clear();
            _lastWidthChangeTime.Clear();
            _lastWeaponSwitchTime.Clear();
            ProjectileHoldHelper.HoldingForProjectiles.Clear();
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
        // 1. AI INFANTRY ORDERS: NO CHARGE (ENGAGE + SHIELDWALL) & DEPLETE AMMO
        // =====================================================================
        private void EnforceAIInfantryDisciplineAndProjectiles()
        {
            var teams = Mission.Teams;
            if (teams == null || Mission.Scene == null)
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

                    // FallBack selalu hadap musuh (berlaku player & AI)
                    if (orderEnum == MovementOrder.MovementOrderEnum.FallBack)
                    {
                        form.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                        _projectileHoldPositions.Remove(form);
                        continue;
                    }

                    if (!form.IsAIControlled)
                    {
                        continue;
                    }

                    // A. Habiskan proyektil dulu (jarak efektif 20m - 32m, pakai Line agar benar-benar ngelempar, batas maks 12 detik agar tidak deadlock)
                    bool inProjectileHold = false;
                    if (AIDepleteProjectilesFirst && !_projectileHoldCompleted.Contains(form))
                    {
                        bool currentlyHolding = _projectileHoldPositions.ContainsKey(form);
                        float now = Mission.CurrentTime;
                        float startTime = now;
                        if (currentlyHolding)
                        {
                            _projectileHoldStartTime.TryGetValue(form, out startTime);
                        }

                        bool timedOut = currentlyHolding && (now - startTime >= MaxProjectileHoldSeconds);
                        bool shouldHold = !timedOut && ShouldHoldPositionForProjectiles(form, currentlyHolding);

                        if (shouldHold)
                        {
                            inProjectileHold = true;
                            WorldPosition holdPos;
                            if (!currentlyHolding)
                            {
                                Vec2 cur2D = form.QuerySystem.AverageAllyPosition;
                                float z = 0f;
                                Mission.Scene.GetHeightAtPoint(cur2D, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref z);
                                holdPos = new WorldPosition(Mission.Scene, new Vec3(cur2D.x, cur2D.y, z));
                                if (!IsValidNavPos(holdPos))
                                {
                                    holdPos = form.CreateNewOrderWorldPosition(WorldPosition.WorldPositionEnforcedCache.NavMeshVec3);
                                }
                                _projectileHoldPositions[form] = holdPos;
                                _projectileHoldStartTime[form] = now;
                            }
                            else
                            {
                                holdPos = _projectileHoldPositions[form];
                            }

                            // Pakai Line saat lempar javelin agar semua baris bisa melempar (ShieldWall memblokir lemparan)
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
                            // Selesai fase lempar (habis / 12 detik / musuh < 18m) -> tandai selesai & langsung ShieldWall + Advance!
                            _projectileHoldPositions.Remove(form);
                            _projectileHoldStartTime.Remove(form);
                            _projectileHoldCompleted.Add(form);
                            form.SetMovementOrder(MovementOrder.MovementOrderAdvance);
                            if (EnableAIAutoShieldWall && form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                            {
                                form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                            }
                            continue;
                        }
                    }

                    // B. Radius Shield Wall wajib (hanya jika tidak sedang fase lempar javelin)
                    if (!inProjectileHold && EnableAIAutoShieldWall && ShouldHoldShieldWallNow(form))
                    {
                        if (form.ArrangementOrder.OrderEnum != ArrangementOrder.ArrangementOrderEnum.ShieldWall)
                        {
                            form.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
                        }
                    }

                    // C. CHARGE = HARAM untuk AI Infantry -> paksa ENGAGE (Advance) + SHIELD WALL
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

        private bool ShouldHoldPositionForProjectiles(Formation form, bool alreadyHolding)
        {
            if (form == null || form.Team == null || form.QuerySystem == null)
            {
                return false;
            }

            Vec2 myPos = form.QuerySystem.AverageAllyPosition;
            float closestEnemyDist = GetClosestEnemyDistance(form.Team.Side, myPos);

            // Jika musuh sudah sangat dekat (<= 12m), wajib melee
            if (closestEnemyDist <= 12.0f || closestEnemyDist > 38.0f)
            {
                return false;
            }

            // Jarak efektif javelin (12m - 38m): mulai hold di >= 12% thrown ammo, lepas di < 4%
            int thrownThresholdPct = alreadyHolding ? 4 : 12;
            if (HasThrownAmmoPercentage(form, thrownThresholdPct))
            {
                return true;
            }

            return false;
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

        private bool HasThrownAmmoPercentage(Formation form, int minPercent)
        {
            var units = form.UnitsWithoutLooseDetachedOnes;
            if (units == null || units.Count == 0)
            {
                return false;
            }

            int sampled = 0;
            int withAmmo = 0;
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

            return sampled > 0 && (withAmmo * 100 >= sampled * minPercent);
        }

        private bool TeamHasRangedAmmoPercentage(Team team, int minPercent)
        {
            var forms = team.FormationsIncludingEmpty;
            if (forms == null)
            {
                return false;
            }

            int sampled = 0;
            int withAmmo = 0;
            for (int f = 0; f < forms.Count; f++)
            {
                Formation rf = forms[f];
                if (rf == null || rf.CountOfUnits < 5 || rf.QuerySystem == null)
                {
                    continue;
                }

                if (!rf.QuerySystem.IsRangedFormation && !rf.QuerySystem.IsRangedCavalryFormation)
                {
                    continue;
                }

                var units = rf.UnitsWithoutLooseDetachedOnes;
                if (units == null || units.Count == 0)
                {
                    continue;
                }

                int step = Math.Max(1, units.Count / 15);
                for (int i = 0; i < units.Count; i += step)
                {
                    Agent a = units[i] as Agent;
                    if (a != null && a.IsActive() && a.IsHuman && a.Equipment != null)
                    {
                        sampled++;
                        if (a.Equipment.ContainsNonConsumableRangedWeaponWithAmmo())
                        {
                            withAmmo++;
                        }
                    }
                }
            }

            return sampled > 0 && (withAmmo * 100 >= sampled * minPercent);
        }

        // =====================================================================
        // 2. SCALABLE COMBAT / SPEAR GAP (ANTI TUBRUK DADA)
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

                // Jangan biarkan barisan depan keterik maju sendiri meninggalkan barisan belakang saat lawan FallBack!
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

                // Sesuaikan jarak gap dengan panjang senjata yang sedang dipegang (agar pedang pendek tetap bisa mukul & spear tetap di jarak tusuk!)
                float weaponReach = GetWieldedMeleeReachMeters(agent);
                float desiredSpacing;
                if (weaponReach >= 1.50f)
                {
                    // Spear / Polearm: gunakan slider MinCombatSpacing tapi batasi agar musuh tetap dalam jangkauan tusuk spear!
                    desiredSpacing = Math.Min(maxSliderSpacing, weaponReach + 0.35f);
                    if (desiredSpacing < 1.55f) desiredSpacing = 1.55f;
                }
                else
                {
                    // Pedang / Kapak / Mace pendek: jangan di-lock di 2.5m! Biarkan mendekat ke jarak tebas (~1.05 - 1.25m)
                    desiredSpacing = Math.Min(1.25f, Math.Max(0.95f, weaponReach + 0.20f));
                }

                float releaseDist = desiredSpacing + 0.30f;
                Vec2 pos = agent.Position.AsVec2;
                _nearbyBuffer.Clear();
                Mission.GetNearbyEnemyAgents(pos, releaseDist, agent.Team, _nearbyBuffer);

                Agent closestEnemy = null;
                float bestDistSq = releaseDist * releaseDist;
                for (int j = 0; j < _nearbyBuffer.Count; j++)
                {
                    Agent enemy = _nearbyBuffer[j];
                    if (enemy != null && enemy.IsActive() && enemy.IsHuman && !enemy.HasMount)
                    {
                        CommonAIComponent eAi = enemy.CommonAIComponent;
                        if (eAi == null || (!eAi.IsRetreating && !eAi.IsPanicked))
                        {
                            float dSq = pos.DistanceSquared(enemy.Position.AsVec2);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                closestEnemy = enemy;
                            }
                        }
                    }
                }

                if (closestEnemy == null)
                {
                    // Ruang depan kosong (musuh mundur/mati) -> lepas agar barisan maju!
                    ReleaseScriptedIfNeeded(agent);
                    continue;
                }

                Vec2 toEnemy = closestEnemy.Position.AsVec2 - pos;
                if (toEnemy.LengthSquared < 0.001f)
                {
                    toEnemy = new Vec2(agent.LookDirection.x, agent.LookDirection.y);
                }
                toEnemy.Normalize();
                float faceAngle = toEnemy.RotationInRadians;

                // Tahan posisi di tempat menghadap musuh (tanpa paksa mundur yang bikin nabrak teman di belakang & jalan di tempat!)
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
        // 2B. SMART MELEE WEAPON SELECTION (SPEAR AT RANGE, SWORD CLOSE-IN, ANTI-LOOP)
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

                // Jangan ganggu jika sedang di fase tahan proyektil atau sedang memegang senjata lempar/ranged
                if (_projectileHoldPositions.ContainsKey(agent.Formation))
                {
                    continue;
                }

                MissionWeapon wielded = agent.WieldedWeapon;
                if (!wielded.IsEmpty && wielded.CurrentUsageItem != null && wielded.CurrentUsageItem.IsRangedWeapon)
                {
                    continue;
                }

                // Cooldown 4 detik per prajurit untuk mencegah loop gonta-ganti senjata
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

                // Hanya perlu memilih jika prajurit punya minimal 2 senjata melee dengan beda panjang >= 30 cm (misal spear + pedang/kapak)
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

                // Hysteresis:
                // - Jarak 1.8m - 5.0m: gunakan spear / senjata terpanjang
                // - Jarak < 1.35m (terlalu mepet untuk spear): beralih ke pedang/kapak pendek
                // - Zona netral 1.35m - 1.8m: tetap pakai senjata sekarang (anti gonta-ganti!)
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

                // Moral Scaling: bonus solid wall (tanpa penalti isolasi biar tidak bisa di-cheese desertir)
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

                // Strict 1-Regiment Anti-Rambo (hanya non-Charge)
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
        // 5. OPTIONAL WIDTH MATCHING & SHIELDWALL RADIUS CHECK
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

        private bool ShouldHoldShieldWallNow(Formation form)
        {
            if (form == null || form.Team == null || form.QuerySystem == null)
            {
                return false;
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
