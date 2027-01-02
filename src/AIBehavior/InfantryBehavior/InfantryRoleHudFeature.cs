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
                // A fresh ImGui ID lets the wider status rows auto-fit instead of reusing the old narrow window.
                Imgui.Begin("Infantry Regiment Status###InfantryRoleStatusWideV2");
                Imgui.Text("TEAM | ROLE | TROOPS | CURRENT ACTION | MOVEMENT ORDER | FIRING ORDER");
                Imgui.Separator();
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
                            : "Frontliner";
                        BehaviorSolidWallInfantry behavior = formation.AI != null
                            ? formation.AI.GetBehavior<BehaviorSolidWallInfantry>()
                            : null;
                        string action = behavior != null
                            ? behavior.GetDiagnosticStatus()
                            : "Native order";
                        string movementOrder = behavior != null
                            ? behavior.GetDiagnosticMovementOrder()
                            : FormationFeatureHelpers.GetMovementOrderEnum(formation).ToString();

                        Imgui.Text(string.Format("{0} T{1} | {2} | {3} | {4} | {5} | {6}",
                            side, team.TeamIndex, roleName, formation.CountOfUnits,
                            action, movementOrder, formation.FiringOrder.OrderEnum));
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
                case InfantryFormationRole.Flanker:
                    return "Flanker";
                default:
                    return "Frontliner";
            }
        }
    }
}
