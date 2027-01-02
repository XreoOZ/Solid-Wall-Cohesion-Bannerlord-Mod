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
    internal static class RankSortingFeature
    {
        internal static void Update(Mission mission, float now)
        {
            if (mission == null || mission.Teams == null)
            {
                return;
            }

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

                    if ((now - FormationState.GetLastFormationMeleeContactTime(form)) <= 6.0f)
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
                        int prio = InfantryFeatureHelpers.GetFrontRankPriority(a);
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


    }
}
