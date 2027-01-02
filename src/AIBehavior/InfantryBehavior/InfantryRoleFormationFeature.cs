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
        Flanker
    }

    internal static class InfantryRoleFormationFeature
    {
        private const int MaximumFlankerFormations = 2;

        private static readonly ConcurrentDictionary<Formation, InfantryFormationRole> Roles =
            new ConcurrentDictionary<Formation, InfantryFormationRole>();
        private static readonly ConcurrentDictionary<Formation, Formation> Anchors =
            new ConcurrentDictionary<Formation, Formation>();
        private static readonly ConcurrentDictionary<BattleSideEnum, Formation> EnemySideAnchors =
            new ConcurrentDictionary<BattleSideEnum, Formation>();
        private static readonly HashSet<Team> InitializedTeams = new HashSet<Team>();
        private static readonly HashSet<Team> DelegatedTeams = new HashSet<Team>();
        private static readonly HashSet<Team> ProtectedDelegatedTeams = new HashSet<Team>();
        private static readonly object Sync = new object();
        private static bool _allowInternalRoleTransfers;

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

        internal static bool HasRoleFormations(Team team)
        {
            if (team == null || team.FormationsIncludingEmpty == null)
            {
                return false;
            }

            var formations = team.FormationsIncludingEmpty;
            for (int i = 0; i < formations.Count; i++)
            {
                if (formations[i] != null && Roles.ContainsKey(formations[i]))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsProtectedDelegatedTeam(Team team)
        {
            if (team == null)
            {
                return false;
            }

            lock (Sync)
            {
                return ProtectedDelegatedTeams.Contains(team) || DelegatedTeams.Contains(team);
            }
        }

        internal static bool IsInternalRoleTransfer
        {
            get { return _allowInternalRoleTransfers; }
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

            Formation sideAnchor;
            if (formation != null && formation.Team != null &&
                EnemySideAnchors.TryGetValue(formation.Team.Side, out sideAnchor))
            {
                if (sideAnchor == formation)
                {
                    role = InfantryFormationRole.Anchor;
                    return true;
                }
                if (IsEnemySideAI(formation.Team))
                {
                    role = InfantryFormationRole.Anchor;
                    return false;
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

            List<Formation> flankers = new List<Formation>();
            Mission mission = Mission.Current;
            if (mission != null && mission.Teams != null && formation.Team != null)
            {
                for (int t = 0; t < mission.Teams.Count; t++)
                {
                    Team team = mission.Teams[t];
                    if (team == null || !team.IsValid || team.Side != formation.Team.Side ||
                        team.FormationsIncludingEmpty == null)
                    {
                        continue;
                    }

                    var forms = team.FormationsIncludingEmpty;
                    for (int i = 0; i < forms.Count; i++)
                    {
                        if (forms[i] != null && GetRole(forms[i]) == InfantryFormationRole.Flanker)
                        {
                            flankers.Add(forms[i]);
                        }
                    }
                }
            }
            else if (formation.Team != null && formation.Team.FormationsIncludingEmpty != null)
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
                int teamOrder = left.Team.TeamIndex.CompareTo(right.Team.TeamIndex);
                return teamOrder != 0
                    ? teamOrder
                    : ((int)left.FormationIndex).CompareTo((int)right.FormationIndex);
            });
            int index = flankers.IndexOf(formation);
            return index <= 0 ? -1 : 1;
        }

        internal static void InitializeTeams(Mission mission)
        {
            if (mission == null || !mission.IsFieldBattle || !mission.IsDeploymentFinished || mission.Teams == null)
            {
                return;
            }

            InitializeEnemySideAnchors(mission);
            var teams = mission.Teams;
            for (int i = 0; i < teams.Count; i++)
            {
                Team team = teams[i];
                if (team != null && team.IsValid && IsEnemySideAI(team))
                {
                    TryInitializeTeam(team);
                }
            }
        }

        internal static void InitializeDelegatedTeam(Team team)
        {
            if (team == null || !team.IsValid || Mission.Current == null ||
                !Mission.Current.IsFieldBattle || !Mission.Current.IsDeploymentFinished ||
                (!team.IsPlayerTeam && !IsEnemySideAI(team)))
            {
                return;
            }

            lock (Sync)
            {
                DelegatedTeams.Add(team);
                if (team.IsPlayerTeam)
                {
                    ProtectedDelegatedTeams.Add(team);
                }
            }
            TryInitializeTeam(team);
        }

        private static void TryInitializeTeam(Team team)
        {
            lock (Sync)
            {
                if (!IsEnemySideAI(team) &&
                    !(team != null && team.IsPlayerTeam && DelegatedTeams.Contains(team)))
                {
                    return;
                }

                if (InitializedTeams.Contains(team))
                {
                    DelegatedTeams.Remove(team);
                    return;
                }

                Formation anchor = FindLargestInfantry(team);
                if (anchor == null)
                {
                    return;
                }

                Formation sideAnchor;
                if (IsEnemySideAI(team) && EnemySideAnchors.TryGetValue(team.Side, out sideAnchor) &&
                    sideAnchor.Team != team)
                {
                    InitializedTeams.Add(team);
                    DelegatedTeams.Remove(team);
                    return;
                }

                if (anchor.CountOfUnits == 0)
                {
                    InitializedTeams.Add(team);
                    DelegatedTeams.Remove(team);
                    return;
                }

                List<Agent> eligibleUnits = GetEligibleUnits(anchor);
                if (eligibleUnits.Count == 0)
                {
                    InitializedTeams.Add(team);
                    DelegatedTeams.Remove(team);
                    return;
                }

                InitializedTeams.Add(team);
                DelegatedTeams.Remove(team);
                int roleUnitCount = Math.Min(
                    eligibleUnits.Count - 1,
                    (int)Math.Round(eligibleUnits.Count * 0.10f, MidpointRounding.AwayFromZero));
                if (roleUnitCount <= 0)
                {
                    return;
                }

                List<Formation> flankers = GetEmptyFlankerSlots(team);
                int availableFlankerCount = Math.Max(0, MaximumFlankerFormations - GetFlankerCount(team));
                if (flankers.Count > availableFlankerCount)
                {
                    flankers.RemoveRange(availableFlankerCount, flankers.Count - availableFlankerCount);
                }
                List<Agent> selectedFlankers = TakeFirst(eligibleUnits, roleUnitCount);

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

            InitializeTeams(mission);
            List<Team> delegatedTeams;
            lock (Sync)
            {
                delegatedTeams = new List<Team>(DelegatedTeams);
            }
            for (int i = 0; i < delegatedTeams.Count; i++)
            {
                TryInitializeTeam(delegatedTeams[i]);
            }
        }

        internal static void Reset()
        {
            Roles.Clear();
            Anchors.Clear();
            EnemySideAnchors.Clear();
            lock (Sync)
            {
                InitializedTeams.Clear();
                DelegatedTeams.Clear();
                ProtectedDelegatedTeams.Clear();
            }
        }

        private static Formation FindAnchor(Team team)
        {
            Formation sideAnchor;
            if (team != null && IsEnemySideAI(team) &&
                EnemySideAnchors.TryGetValue(team.Side, out sideAnchor) && sideAnchor.Team == team)
            {
                return sideAnchor;
            }

            return FindLargestInfantry(team);
        }

        private static Formation FindLargestInfantry(Team team)
        {
            Formation best = null;
            var formations = team != null ? team.FormationsIncludingEmpty : null;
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

        private static void InitializeEnemySideAnchors(Mission mission)
        {
            if (mission == null || mission.Teams == null)
            {
                return;
            }

            for (int t = 0; t < mission.Teams.Count; t++)
            {
                Team team = mission.Teams[t];
                if (team == null || !team.IsValid || !IsEnemySideAI(team) ||
                    EnemySideAnchors.ContainsKey(team.Side))
                {
                    continue;
                }

                Formation best = null;
                for (int candidateTeamIndex = 0; candidateTeamIndex < mission.Teams.Count; candidateTeamIndex++)
                {
                    Team candidateTeam = mission.Teams[candidateTeamIndex];
                    if (candidateTeam == null || !candidateTeam.IsValid || candidateTeam.IsPlayerTeam ||
                        candidateTeam.Side != team.Side)
                    {
                        continue;
                    }

                    Formation candidate = FindLargestInfantry(candidateTeam);
                    if (candidate != null && candidate.CountOfUnits > (best != null ? best.CountOfUnits : 0))
                    {
                        best = candidate;
                    }
                }

                if (best != null)
                {
                    EnemySideAnchors.TryAdd(team.Side, best);
                }
            }
        }

        private static bool IsEnemySideAI(Team team)
        {
            Mission mission = Mission.Current;
            return team != null && !team.IsPlayerTeam &&
                   (mission == null || mission.PlayerTeam == null || team.Side != mission.PlayerTeam.Side);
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

        private static List<Formation> GetEmptyFlankerSlots(Team team)
        {
            List<Formation> result = new List<Formation>();
            var formations = team != null ? team.FormationsIncludingEmpty : null;
            if (formations == null)
            {
                return result;
            }

            Formation anchor = FindAnchor(team);
            Formation infantrySlot = team.GetFormation(FormationClass.Infantry);
            for (int i = 0; i < formations.Count && result.Count < MaximumFlankerFormations; i++)
            {
                Formation formation = formations[i];
                if (formation != null && formation.CountOfUnits == 0 &&
                    formation != anchor && formation != infantrySlot &&
                    !IsRoleFormation(formation))
                {
                    result.Add(formation);
                }
            }

            return result;
        }

        private static int GetFlankerCount(Team team)
        {
            Mission mission = Mission.Current;
            if (team == null || mission == null || mission.Teams == null)
            {
                return 0;
            }

            int count = 0;
            for (int t = 0; t < mission.Teams.Count; t++)
            {
                Team sideTeam = mission.Teams[t];
                if (sideTeam == null || !sideTeam.IsValid || sideTeam.Side != team.Side ||
                    sideTeam.FormationsIncludingEmpty == null)
                {
                    continue;
                }

                var formations = sideTeam.FormationsIncludingEmpty;
                for (int i = 0; i < formations.Count; i++)
                {
                    if (formations[i] != null && GetRole(formations[i]) == InfantryFormationRole.Flanker)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static List<Agent> TakeFirst(List<Agent> source, int count)
        {
            int safeCount = Math.Max(0, Math.Min(source.Count, count));
            return safeCount == 0 ? new List<Agent>() : source.GetRange(0, safeCount);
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
            ApplyAiControl(destination);
        }

        private static void ApplyAiControl(Formation destination)
        {
            if (destination == null || destination.Team == null)
            {
                return;
            }

            bool isPlayerTeam = destination.Team.IsPlayerTeam;
            if (!isPlayerTeam && destination.IsAIControlled)
            {
                return;
            }

            OrderController controller = isPlayerTeam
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

            bool previousTransferState = _allowInternalRoleTransfers;
            _allowInternalRoleTransfers = true;
            try
            {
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
            }
            finally
            {
                _allowInternalRoleTransfers = previousTransferState;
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
