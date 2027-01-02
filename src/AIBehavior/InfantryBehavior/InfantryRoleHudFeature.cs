using System;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal static class InfantryRoleHudFeature
    {
        internal static void Draw(Mission mission)
        {
            if (mission == null || !mission.IsFieldBattle || mission.Teams == null)
            {
                return;
            }

            Imgui.BeginMainThreadScope();
            try
            {
                Imgui.Begin("Infantry Regiment Status");
                for (int t = 0; t < mission.Teams.Count; t++)
                {
                    Team team = mission.Teams[t];
                    if (team == null || !team.IsValid || team.FormationsIncludingEmpty == null)
                    {
                        continue;
                    }

                    string side = mission.PlayerTeam == null
                        ? team.Side.ToString()
                        : (team.Side == mission.PlayerTeam.Side ? "ALLY" : "ENEMY");
                    var formations = team.FormationsIncludingEmpty;
                    for (int i = 0; i < formations.Count; i++)
                    {
                        Formation formation = formations[i];
                        if (formation == null || formation.CountOfUnits <= 0 || formation.QuerySystem == null ||
                            (!formation.QuerySystem.IsInfantryFormation && !InfantryRoleFormationFeature.IsRoleFormation(formation)))
                        {
                            continue;
                        }

                        InfantryFormationRole role;
                        string roleName = InfantryRoleFormationFeature.TryGetDisplayRole(formation, out role)
                            ? GetRoleName(role)
                            : "Infantry";
                        BehaviorSolidWallInfantry behavior = formation.AI != null
                            ? formation.AI.GetBehavior<BehaviorSolidWallInfantry>()
                            : null;
                        string action = behavior != null
                            ? behavior.GetDiagnosticStatus()
                            : string.Format("{0} / {1}",
                                FormationFeatureHelpers.GetMovementOrderEnum(formation),
                                formation.FiringOrder.OrderEnum);

                        Imgui.Text(string.Format("{0} | {1} | {2} | {3}",
                            side, roleName, formation.CountOfUnits, action));
                    }
                }
                Imgui.End();
            }
            finally
            {
                Imgui.EndMainThreadScope();
            }
        }

        internal static string GetRoleName(InfantryFormationRole role)
        {
            switch (role)
            {
                case InfantryFormationRole.Skirmisher:
                    return "Skirmisher";
                case InfantryFormationRole.Flanker:
                    return "Flanker";
                default:
                    return "Frontliner";
            }
        }
    }
}
