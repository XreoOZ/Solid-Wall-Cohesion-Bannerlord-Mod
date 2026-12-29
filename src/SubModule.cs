using System;
using System.IO;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    public class SubModule : MBSubModuleBase
    {
        internal static readonly string DebugLogPath =
            @"D:\SteamLibrary\steamapps\common\Mount & Blade II Bannerlord\Modules\SolidWallCohesion\debug.log";

        internal static void Log(string msg)
        {
            try
            {
                File.AppendAllText(DebugLogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
            catch
            {
            }
        }

        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (mission != null && mission.CombatType == Mission.MissionCombatType.Combat)
            {
                Log("OnMissionBehaviorInitialize: attaching SolidWallCohesionBehavior (Mode=" + mission.Mode + ")");
                mission.AddMissionBehavior(new SolidWallCohesionBehavior());
            }
        }
    }
}
