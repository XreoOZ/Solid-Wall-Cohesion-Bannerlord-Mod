using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal enum InfantryFormationRole
    {
        Anchor,
        Skirmisher,
        Flanker
    }

    internal static class InfantryRoleFormationFeature
    {
        private const int MinimumAnchorSize = 25;
        private const int MaximumFlankerFormations = 2;
        private const float MinimumRoleShare = 0.20f;

        private static readonly ConcurrentDictionary<Formation, InfantryFormationRole> Roles =
            new ConcurrentDictionary<Formation, InfantryFormationRole>();
        private static readonly ConcurrentDictionary<Formation, Formation> Anchors =
            new ConcurrentDictionary<Formation, Formation>();
        private static readonly HashSet<Team> InitializedTeams = new HashSet<Team>();
        private static readonly HashSet<Team> DelegatedTeams = new HashSet<Team>();
        private static readonly object Sync = new object();

        internal static InfantryFormationRole GetRole(Formation formation)
        {
            InfantryFormationRole role;
            return formation != null && Roles.TryGetValue(formation, out role)
                ? role
                : InfantryFormationRole.Anchor;
        }

        internal static bool IsRoleFormation(Formation formation)
        {
            return formation != null && Roles.ContainsKey(formation);
        }

        internal static bool TryGetDisplayRole(Formation formation, out InfantryFormationRole role)
        {
            if (formation != null && Roles.TryGetValue(formation, out role))
            {
                return true;
            }

            if (formation != null)
            {
                foreach (KeyValuePair<Formation, Formation> pair in Anchors)
                {
                    if (pair.Value == formation)
                    {
                        role = InfantryFormationRole.Anchor;
                        return true;
                    }
                }
            }

            if (formation != null && formation.Team != null && FindAnchor(formation.Team) == formation)
            {
                role = InfantryFormationRole.Anchor;
                return true;
            }

            role = InfantryFormationRole.Anchor;
            return false;
        }

        internal static Formation GetAnchor(Formation formation)
        {
            Formation anchor;
            return formation != null && Anchors.TryGetValue(formation, out anchor) ? anchor : null;
        }

        internal static int GetSideSign(Formation formation)
        {
            if (formation == null)
            {
                return 1;
            }

            if (GetRole(formation) == InfantryFormationRole.Skirmisher)
            {
                return formation.Team != null && formation.Team.TeamIndex % 2 == 0 ? -1 : 1;
            }

            List<Formation> flankers = new List<Formation>();
            if (formation.Team != null && formation.Team.FormationsIncludingEmpty != null)
            {
                var forms = formation.Team.FormationsIncludingEmpty;
                for (int i = 0; i < forms.Count; i++)
                {
                    if (forms[i] != null && GetRole(forms[i]) == InfantryFormationRole.Flanker)
                    {
                        flankers.Add(forms[i]);
                    }
                }
            }

            flankers.Sort(delegate(Formation left, Formation right)
            {
                return ((int)left.FormationIndex).CompareTo((int)right.FormationIndex);
            });
            int index = flankers.IndexOf(formation);
            return index <= 0 ? -1 : 1;
        }

        internal static void InitializeAiTeams(Mission mission)
        {
            if (mission == null || !mission.IsFieldBattle || mission.Teams == null)
            {
                return;
            }

            var teams = mission.Teams;
            for (int i = 0; i < teams.Count; i++)
            {
                Team team = teams[i];
                if (team != null && team.IsValid && !team.IsPlayerTeam)
                {
                    TryInitializeTeam(team);
                }
            }
        }

        internal static void InitializeDelegatedTeam(Team team)
        {
            if (team == null || !team.IsValid || Mission.Current == null || !Mission.Current.IsFieldBattle)
            {
                return;
            }

            lock (Sync)
            {
                DelegatedTeams.Add(team);
            }
            TryInitializeTeam(team);
        }

        private static void TryInitializeTeam(Team team)
        {
            lock (Sync)
            {
                if (InitializedTeams.Contains(team))
                {
                    return;
                }

                Formation anchor = FindAnchor(team);
                if (anchor == null)
                {
                    return;
                }

                if (!anchor.IsAIControlled)
                {
                    return;
                }

                if (anchor.CountOfUnits < MinimumAnchorSize)
                {
                    InitializedTeams.Add(team);
                    DelegatedTeams.Remove(team);
                    return;
                }

                List<Agent> eligibleUnits = GetEligibleUnits(anchor);
                if (eligibleUnits.Count < MinimumAnchorSize)
                {
                    InitializedTeams.Add(team);
                    DelegatedTeams.Remove(team);
                    return;
                }

                float localPowerRatio = FormationAdvantageSystem.GetRoleAllocationPowerRatio(Mission.Current, anchor);
                float troopCountRatio = FormationAdvantageSystem.GetRoleAllocationTroopCountRatio(Mission.Current, anchor);
                float allocationRatio = Math.Max(localPowerRatio, troopCountRatio);
                if (allocationRatio <= 0f)
                {
                    return;
                }

                InitializedTeams.Add(team);
                DelegatedTeams.Remove(team);
                if (allocationRatio < FormationAdvantageSystem.AdvantageThreshold)
                {
                    return;
                }

                float roleShare = Math.Max(MinimumRoleShare, 1.0f - (1.0f / allocationRatio));
                int roleUnitCount = Math.Min(eligibleUnits.Count - 1, (int)Math.Round(eligibleUnits.Count * roleShare));
                if (roleUnitCount <= 0)
                {
                    return;
                }

                Formation skirmisher = GetEmptySlot(team, FormationClass.Skirmisher);
                List<Formation> flankers = GetEmptyFlankerSlots(team);
                int skirmisherBudget = roleUnitCount / 2;
                int flankerBudget = roleUnitCount - skirmisherBudget;

                List<Agent> throwableUnits = new List<Agent>();
                for (int i = 0; i < eligibleUnits.Count; i++)
                {
                    Agent agent = eligibleUnits[i];
                    if (BehaviorSolidWallInfantry.CountUnitThrownAmmo(agent) > 0)
                    {
                        throwableUnits.Add(agent);
                    }
                }

                if (skirmisher == null || throwableUnits.Count == 0)
                {
                    flankerBudget = roleUnitCount;
                    skirmisherBudget = 0;
                }
                else
                {
                    skirmisherBudget = Math.Min(skirmisherBudget, throwableUnits.Count);
                    flankerBudget = roleUnitCount - skirmisherBudget;
                }

                if (flankers.Count == 0)
                {
                    if (skirmisher != null && throwableUnits.Count > 0)
                    {
                        skirmisherBudget = Math.Min(roleUnitCount, throwableUnits.Count);
                    }
                    flankerBudget = 0;
                }
                else
                {
                    flankerBudget = Math.Min(flankerBudget, eligibleUnits.Count - skirmisherBudget);
                }

                List<Agent> selectedSkirmishers = TakeFirst(throwableUnits, skirmisherBudget);
                RemoveAgents(eligibleUnits, selectedSkirmishers);
                List<Agent> selectedFlankers = TakeFirst(eligibleUnits, flankerBudget);

                if (selectedSkirmishers.Count > 0)
                {
                    AssignRoleFormation(anchor, skirmisher, selectedSkirmishers, InfantryFormationRole.Skirmisher);
                }

                int assignedFlankers = 0;
                for (int i = 0; i < flankers.Count && assignedFlankers < selectedFlankers.Count; i++)
                {
                    int remainingSlots = flankers.Count - i;
                    int count = (selectedFlankers.Count - assignedFlankers + remainingSlots - 1) / remainingSlots;
                    List<Agent> group = selectedFlankers.GetRange(assignedFlankers, count);
                    AssignRoleFormation(anchor, flankers[i], group, InfantryFormationRole.Flanker);
                    assignedFlankers += count;
                }
            }
        }

        internal static void Update(Mission mission)
        {
            if (mission == null || !mission.IsFieldBattle)
            {
                return;
            }

            InitializeAiTeams(mission);
            List<Team> delegatedTeams;
            lock (Sync)
            {
                delegatedTeams = new List<Team>(DelegatedTeams);
            }
            for (int i = 0; i < delegatedTeams.Count; i++)
            {
                TryInitializeTeam(delegatedTeams[i]);
            }

            if (Roles.IsEmpty)
            {
                return;
            }

            var formations = new List<Formation>(Roles.Keys);
            for (int i = 0; i < formations.Count; i++)
            {
                Formation formation = formations[i];
                if (formation == null || formation.CountOfUnits == 0 ||
                    GetRole(formation) != InfantryFormationRole.Skirmisher ||
                    BehaviorSolidWallInfantry.HasAnyThrownAmmoRemaining(formation))
                {
                    continue;
                }

                Formation anchor = GetAnchor(formation);
                Formation destination = FindSmallestFlanker(formation.Team);
                if (destination == null && GetFlankerCount(formation.Team) < MaximumFlankerFormations)
                {
                    List<Formation> emptyFlankers = GetEmptyFlankerSlots(formation.Team);
                    if (emptyFlankers.Count > 0)
                    {
                        destination = emptyFlankers[0];
                    }
                }
                if (destination == null)
                {
                    destination = anchor;
                }

                if (destination == null)
                {
                    continue;
                }

                List<Agent> units = GetEligibleUnits(formation);
                if (units.Count > 0)
                {
                    if (destination != anchor)
                    {
                        Roles[destination] = InfantryFormationRole.Flanker;
                        Anchors[destination] = anchor;
                    }
                    AssignUnits(formation, destination, units);
                    if (destination != anchor)
                    {
                        ApplyAiControl(formation, destination);
                    }
                }

                InfantryFormationRole ignoredRole;
                Roles.TryRemove(formation, out ignoredRole);
                Formation ignoredAnchor;
                Anchors.TryRemove(formation, out ignoredAnchor);
                FormationState.SetFormationSkirmishing(formation, false);
            }
        }

        internal static void Reset()
        {
            Roles.Clear();
            Anchors.Clear();
            lock (Sync)
            {
                InitializedTeams.Clear();
                DelegatedTeams.Clear();
            }
        }

        private static Formation FindAnchor(Team team)
        {
            Formation best = null;
            var formations = team.FormationsIncludingEmpty;
            if (formations == null)
            {
                return null;
            }

            for (int i = 0; i < formations.Count; i++)
            {
                Formation formation = formations[i];
                if (formation != null &&
                    formation.CountOfUnits > (best != null ? best.CountOfUnits : 0) &&
                    formation.QuerySystem != null &&
                    formation.QuerySystem.IsInfantryFormation)
                {
                    best = formation;
                }
            }

            return best;
        }

        private static List<Agent> GetEligibleUnits(Formation formation)
        {
            List<Agent> result = new List<Agent>();
            var units = formation != null ? formation.UnitsWithoutLooseDetachedOnes : null;
            if (units == null)
            {
                return result;
            }

            for (int i = 0; i < units.Count; i++)
            {
                Agent agent = units[i] as Agent;
                if (agent != null && agent.IsActive() && agent.IsHuman && !agent.HasMount && !agent.IsMainAgent)
                {
                    result.Add(agent);
                }
            }

            return result;
        }

        private static Formation GetEmptySlot(Team team, FormationClass formationClass)
        {
            Formation formation = team.GetFormation(formationClass);
            return formation != null && formation.CountOfUnits == 0 ? formation : null;
        }

        private static List<Formation> GetEmptyFlankerSlots(Team team)
        {
            List<Formation> result = new List<Formation>();
            FormationClass[] classes =
            {
                FormationClass.HeavyInfantry,
                FormationClass.Ranged,
                FormationClass.HorseArcher
            };

            for (int i = 0; i < classes.Length && result.Count < MaximumFlankerFormations; i++)
            {
                Formation formation = GetEmptySlot(team, classes[i]);
                if (formation != null)
                {
                    result.Add(formation);
                }
            }

            return result;
        }

        private static Formation FindSmallestFlanker(Team team)
        {
            Formation best = null;
            if (team == null || team.FormationsIncludingEmpty == null)
            {
                return null;
            }

            var formations = team.FormationsIncludingEmpty;
            for (int i = 0; i < formations.Count; i++)
            {
                Formation formation = formations[i];
                if (formation != null &&
                    GetRole(formation) == InfantryFormationRole.Flanker &&
                    (best == null || formation.CountOfUnits < best.CountOfUnits))
                {
                    best = formation;
                }
            }

            return best;
        }

        private static int GetFlankerCount(Team team)
        {
            if (team == null || team.FormationsIncludingEmpty == null)
            {
                return 0;
            }

            int count = 0;
            var formations = team.FormationsIncludingEmpty;
            for (int i = 0; i < formations.Count; i++)
            {
                if (formations[i] != null && GetRole(formations[i]) == InfantryFormationRole.Flanker)
                {
                    count++;
                }
            }

            return count;
        }

        private static List<Agent> TakeFirst(List<Agent> source, int count)
        {
            int safeCount = Math.Max(0, Math.Min(source.Count, count));
            return safeCount == 0 ? new List<Agent>() : source.GetRange(0, safeCount);
        }

        private static void RemoveAgents(List<Agent> source, List<Agent> removed)
        {
            for (int i = 0; i < removed.Count; i++)
            {
                source.Remove(removed[i]);
            }
        }

        private static void AssignRoleFormation(
            Formation anchor,
            Formation destination,
            List<Agent> agents,
            InfantryFormationRole role)
        {
            if (anchor == null || destination == null || agents == null || agents.Count == 0)
            {
                return;
            }

            Roles[destination] = role;
            Anchors[destination] = anchor;
            AssignUnits(anchor, destination, agents);
            ApplyAiControl(anchor, destination);
        }

        private static void ApplyAiControl(Formation source, Formation destination)
        {
            if (source == null || destination == null || !source.IsAIControlled || destination.IsAIControlled ||
                destination.Team == null)
            {
                return;
            }

            OrderController controller = destination.Team.IsPlayerTeam
                ? destination.Team.PlayerOrderController
                : destination.Team.MasterOrderController;
            if (controller != null)
            {
                controller.SetOrderWithFormation(OrderType.AIControlOn, destination);
            }
        }

        private static void AssignUnits(Formation source, Formation destination, List<Agent> agents)
        {
            if (source == null || destination == null || agents == null || agents.Count == 0)
            {
                return;
            }

            source.OnMassUnitTransferStart();
            destination.OnMassUnitTransferStart();
            try
            {
                for (int i = 0; i < agents.Count; i++)
                {
                    Agent agent = agents[i];
                    if (agent != null && agent.IsActive() && agent.Formation == source)
                    {
                        agent.Formation = destination;
                    }
                }
            }
            finally
            {
                source.OnMassUnitTransferEnd();
                destination.OnMassUnitTransferEnd();
            }

            Team team = source.Team;
            if (team != null)
            {
                team.TriggerOnFormationsChanged(source);
                team.TriggerOnFormationsChanged(destination);
            }
        }
    }
}
