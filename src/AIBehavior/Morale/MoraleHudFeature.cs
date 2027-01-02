using System;
using TaleWorlds.Engine;

namespace SolidWallCohesion
{
    internal static class MoraleHudFeature
    {
        internal static void Draw(
            float allyAverage,
            int allyWavering,
            int allyWall,
            int allyChargesIntoWall,
            float enemyAverage,
            int enemyWavering,
            int enemyWall,
            int enemyChargesIntoWall,
            bool antiChargeEnabled)
        {
            try
            {
                Imgui.BeginMainThreadScope();
                Imgui.Begin("Infantry Morale (SolidWall)");
                float allyNorm = Math.Max(0f, Math.Min(1f, allyAverage / 100f));
                float enemyNorm = Math.Max(0f, Math.Min(1f, enemyAverage / 100f));
                Imgui.Text(string.Format("Allies: {0:F0}% | Wavering: {1}", allyAverage, allyWavering));
                Imgui.ProgressBar(allyNorm);
                if (antiChargeEnabled)
                {
                    if (allyChargesIntoWall > 0)
                    {
                        Imgui.Text(string.Format("  [!] CHARGING WALL: {0} bogged down", allyChargesIntoWall));
                    }
                    else if (allyWall >= 10)
                    {
                        Imgui.Text(string.Format("  [WALL BRACED: {0} men]", allyWall));
                    }
                }
                Imgui.Text(string.Format("Enemies: {0:F0}% | Wavering: {1}", enemyAverage, enemyWavering));
                Imgui.ProgressBar(enemyNorm);
                if (antiChargeEnabled)
                {
                    if (enemyChargesIntoWall > 0)
                    {
                        Imgui.Text(string.Format("  [!] CHARGING WALL: {0} bogged down", enemyChargesIntoWall));
                    }
                    else if (enemyWall >= 10)
                    {
                        Imgui.Text(string.Format("  [WALL BRACED: {0} men]", enemyWall));
                    }
                }
                Imgui.End();
                Imgui.EndMainThreadScope();
            }
            catch
            {
            }
        }
    }
}
