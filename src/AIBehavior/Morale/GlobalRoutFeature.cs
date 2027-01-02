using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal static class GlobalRoutFeature
    {
        internal static int CountActiveNonRetreating(Team team)
        {
            int count = 0;
            var activeAgents = team.ActiveAgents;
            if (activeAgents == null)
            {
                return 0;
            }

            for (int i = 0; i < activeAgents.Count; i++)
            {
                Agent agent = activeAgents[i];
                if (agent != null && agent.IsActive() && agent.IsHuman)
                {
                    CommonAIComponent ai = agent.CommonAIComponent;
                    if (ai == null || (!ai.IsRetreating && !ai.IsPanicked))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        internal static void RoutSide(Mission mission, BattleSideEnum side)
        {
            var teams = mission.Teams;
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
                    Agent agent = activeAgents[i];
                    if (agent != null && agent.IsActive() && agent.IsHuman && agent.IsAIControlled && !agent.IsMainAgent)
                    {
                        CommonAIComponent ai = agent.CommonAIComponent;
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
    }
}
