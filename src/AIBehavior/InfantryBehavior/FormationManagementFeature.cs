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
    internal sealed class FormationManagementFeature
    {
        private readonly Dictionary<Formation, float> _lastWidthChangeTime = new Dictionary<Formation, float>();

        public void Reset()
        {
            _lastWidthChangeTime.Clear();
        }

        // =====================================================================
        public void EnforceMinimumTwoRanks(Mission mission)
        {
            var teams = mission.Teams;
            if (teams == null)
            {
                return;
            }

            float now = mission.CurrentTime;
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
                        (now - FormationState.GetLastFormationMeleeContactTime(form)) <= 5.0f)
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

        public void UpdateWidthMatching(Mission mission, float widthMatchDepthFactor)
        {
            var teams = mission.Teams;
            if (teams == null)
            {
                return;
            }

            float now = mission.CurrentTime;
            for (int t = 0; t < teams.Count; t++)
            {
                Team team = teams[t];
                if (team == null || !team.IsValid)
                {
                    continue;
                }

                int opposingCount;
                float opposingInfantryWidth = GetLargestOpposingInfantryWidth(mission, team.Side, out opposingCount);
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
                        (now - FormationState.GetLastFormationMeleeContactTime(form)) <= 5.0f)
                    {
                        continue;
                    }

                    // NEVER reshuffle formation width during active melee clash (prevents sideways scissor crossing!)

                    float advantageRatio;
                    bool isAdvantaged = FormationState.TryGetFormationPowerAdvantageRatio(form, out advantageRatio) &&
                                        advantageRatio >= 1.0f;
                    if (!isAdvantaged && form.CountOfUnits > opposingCount * 1.10f && form.Width >= opposingInfantryWidth)
                    {
                        continue;
                    }

                    float minW = form.MinimumWidth;
                    float twoRankCap = Math.Max(minW, form.MaximumWidth * 0.48f);
                    float maxSafeW = Math.Min(twoRankCap, Math.Max(minW, form.MaximumWidth * widthMatchDepthFactor));
                    float targetW = isAdvantaged ? maxSafeW : opposingInfantryWidth;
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

        private static float GetLargestOpposingInfantryWidth(Mission mission, BattleSideEnum mySide, out int bestCount)
        {
            var teams = mission.Teams;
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

    }
}
