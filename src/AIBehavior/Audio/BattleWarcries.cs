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
    internal sealed class BattleWarcriesFeature
    {
        private float _timer;
        private float _nextInterval = 1.6f;
        private readonly Dictionary<int, float> _lastAgentWarcryTime = new Dictionary<int, float>();
        private readonly HashSet<Formation> _formationClashRoared = new HashSet<Formation>();
        private readonly Random _random = new Random();

        public void Tick(float dt, Mission mission, bool enabled)
        {
            _timer += dt;
            if (_timer < _nextInterval)
            {
                return;
            }

            _timer = 0f;
            _nextInterval = 1.3f + (float)_random.NextDouble() * 1.4f;
            if (enabled)
            {
                UpdateBattleWarcries(mission);
            }
        }

        public void OnAgentRemoved(int agentIndex)
        {
            _lastAgentWarcryTime.Remove(agentIndex);
        }

        public void Reset()
        {
            _timer = 0f;
            _nextInterval = 1.6f;
            _lastAgentWarcryTime.Clear();
            _formationClashRoared.Clear();
        }

        private void UpdateBattleWarcries(Mission mission)
        {
            if (mission == null || mission.Teams == null)
            {
                return;
            }

            float now = mission.CurrentTime;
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
                        TriggerFormationWarcries(form, 6 + _random.Next(5), now, true);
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
                        int speakers = 2 + _random.Next(4); // 2-5 staggered shouts per wall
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
                int idx = _random.Next(total);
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
                    voice = _random.Next(100) < 75 ? SkinVoiceManager.VoiceType.Yell : SkinVoiceManager.VoiceType.Charge;
                }
                else
                {
                    int roll = _random.Next(100);
                    if (roll < 50) voice = SkinVoiceManager.VoiceType.Yell;
                    else if (roll < 68) voice = SkinVoiceManager.VoiceType.MpAttack;
                    else if (roll < 82) voice = SkinVoiceManager.VoiceType.Charge;
                    else if (roll < 92 && SkinVoiceManager.VoiceType.MpBarks != null && SkinVoiceManager.VoiceType.MpBarks.Length > 0)
                        voice = SkinVoiceManager.VoiceType.MpBarks[_random.Next(SkinVoiceManager.VoiceType.MpBarks.Length)];
                    else voice = SkinVoiceManager.VoiceType.Grunt;
                }

                agent.MakeVoice(voice, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
                _lastAgentWarcryTime[agent.Index] = now;
                spoken++;
            }
        }

    }
}
