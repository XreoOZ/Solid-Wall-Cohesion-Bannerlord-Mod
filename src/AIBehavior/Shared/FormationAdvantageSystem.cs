using System.Collections.Concurrent;
using TaleWorlds.Engine;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    /// <summary>
    /// Shared local-power model for infantry AI decisions.
    /// The ratio is nearby friendly melee power divided by nearby enemy melee power.
    /// A ratio of 1.0 or more is equal/advantaged; below 0.80 is a clear disadvantage.
    /// Flank-wing refusal uses the more cautious 0.85 threshold, plus a width check.
    /// </summary>
    internal static class FormationAdvantageSystem
    {
        internal const float AdvantageThreshold = 1.0f;
        internal const float ClearDisadvantageThreshold = 0.80f;
        internal const float WingDisadvantageThreshold = 0.85f;

        private const float AdvantagedNoHitDelay = 0.35f;
        private const float OtherNoHitDelay = 1.2f;
        private const float WallPressureStartRatio = 1.25f;
        private const float WallPressureMaxRatio = 2.75f;
        private const float MinimumWallPressureScale = 0.25f;

        private static readonly ConcurrentDictionary<Formation, float> LocalPowerRatios =
            new ConcurrentDictionary<Formation, float>();
        private static readonly ConcurrentDictionary<Formation, float> WallBraceStrengths =
            new ConcurrentDictionary<Formation, float>();

        internal static void UpdateLocalPowerModel(Mission mission, bool enableAntiChargeWall)
        {
            var teams = mission != null ? mission.Teams : null;
            if (teams == null)
            {
                return;
            }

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
                    if (form == null || form.QuerySystem == null || !form.QuerySystem.IsInfantryFormation)
                    {
                        continue;
                    }

                    int myCount = form.CountOfUnits;
                    float sizeScale = myCount < 10
                        ? 0f
                        : (myCount >= 20 ? 1.0f : System.Math.Max(0.25f, (myCount - 6.0f) / 14.0f));
                    Vec2 myPosition = form.CachedAveragePosition;
                    float myWidth = System.Math.Max(0f, form.Width);
                    float friendlyPower = 0f;
                    float enemyPower = 0f;

                    for (int otherTeamIndex = 0; otherTeamIndex < teams.Count; otherTeamIndex++)
                    {
                        Team otherTeam = teams[otherTeamIndex];
                        if (otherTeam == null || !otherTeam.IsValid || otherTeam.FormationsIncludingEmpty == null)
                        {
                            continue;
                        }

                        bool isAlly = otherTeam.Side == team.Side;
                        float baseDistance = isAlly ? 35.0f : 48.0f;
                        var otherFormations = otherTeam.FormationsIncludingEmpty;
                        for (int otherFormationIndex = 0; otherFormationIndex < otherFormations.Count; otherFormationIndex++)
                        {
                            Formation otherFormation = otherFormations[otherFormationIndex];
                            if (otherFormation == null ||
                                otherFormation.CountOfUnits <= 0 ||
                                otherFormation.QuerySystem == null ||
                                !otherFormation.QuerySystem.IsInfantryFormation)
                            {
                                continue;
                            }

                            float scanDistance = baseDistance +
                                                 (myWidth + System.Math.Max(0f, otherFormation.Width)) * 0.35f;
                            if (myPosition.DistanceSquared(otherFormation.CachedAveragePosition) > scanDistance * scanDistance)
                            {
                                continue;
                            }

                            float power = otherFormation.QuerySystem.FormationMeleeFightingPower;
                            if (power <= 0.1f) power = otherFormation.QuerySystem.FormationPower;
                            if (power <= 0.1f) power = otherFormation.CountOfUnits;

                            if (isAlly) friendlyPower += power;
                            else enemyPower += power;
                        }
                    }

                    float ownPower = form.QuerySystem.FormationMeleeFightingPower;
                    if (ownPower <= 0.1f) ownPower = form.QuerySystem.FormationPower;
                    if (ownPower <= 0.1f) ownPower = myCount;
                    if (friendlyPower < ownPower) friendlyPower = ownPower;

                    float enemyToFriendlyPowerRatio = RecordLocalPowerBalance(form, friendlyPower, enemyPower);
                    float pressureScale = GetAntiChargeWallPressureScale(enemyToFriendlyPowerRatio);
                    WallBraceStrengths[form] = enableAntiChargeWall ? sizeScale * pressureScale : 0f;
                }
            }
        }

        private static float RecordLocalPowerBalance(Formation formation, float friendlyPower, float enemyPower)
        {
            float safeFriendlyPower = friendlyPower > 0f ? friendlyPower : 0f;
            float safeEnemyPower = enemyPower > 0f ? enemyPower : 0f;
            float friendlyToEnemyRatio = safeEnemyPower > 0.1f ? safeFriendlyPower / safeEnemyPower : 2.0f;
            LocalPowerRatios[formation] = friendlyToEnemyRatio;
            return safeEnemyPower / System.Math.Max(1.0f, safeFriendlyPower);
        }

        private static bool TryGetLocalPowerRatio(Formation formation, out float ratio)
        {
            if (formation == null)
            {
                ratio = 0f;
                return false;
            }

            return LocalPowerRatios.TryGetValue(formation, out ratio);
        }

        internal static bool IsAdvantaged(Formation formation)
        {
            float ratio;
            return TryGetLocalPowerRatio(formation, out ratio) && ratio >= AdvantageThreshold;
        }

        internal static bool IsClearlyDisadvantaged(Formation formation)
        {
            float ratio;
            return TryGetLocalPowerRatio(formation, out ratio) && ratio < ClearDisadvantageThreshold;
        }

        internal static bool IsWingDisadvantaged(Formation mainAlly, Formation enemy)
        {
            float ratio;
            bool powerDisadvantage = TryGetLocalPowerRatio(mainAlly, out ratio) &&
                                     ratio < WingDisadvantageThreshold;
            bool widthDisadvantage = mainAlly != null &&
                                     enemy != null &&
                                     enemy.Width > mainAlly.Width * 1.35f;
            return powerDisadvantage || widthDisadvantage;
        }

        internal static bool ShouldPressSkirmishDeadlock(Formation formation)
        {
            return formation != null &&
                   ((formation.Team != null && formation.Team.Side == BattleSideEnum.Attacker) ||
                    IsAdvantaged(formation));
        }

        internal static float GetNoHitAdvanceDelay(Formation formation)
        {
            return IsAdvantaged(formation) ? AdvantagedNoHitDelay : OtherNoHitDelay;
        }

        internal static float GetAntiChargeWallPressureScale(float enemyToFriendlyPowerRatio)
        {
            if (enemyToFriendlyPowerRatio <= WallPressureStartRatio)
            {
                return 1.0f;
            }
            if (enemyToFriendlyPowerRatio >= WallPressureMaxRatio)
            {
                return MinimumWallPressureScale;
            }

            float range = WallPressureMaxRatio - WallPressureStartRatio;
            float pressureRange = 1.0f - MinimumWallPressureScale;
            return 1.0f - pressureRange * ((enemyToFriendlyPowerRatio - WallPressureStartRatio) / range);
        }

        internal static float GetWallBraceStrength(Formation formation)
        {
            float strength;
            return formation != null && WallBraceStrengths.TryGetValue(formation, out strength) ? strength : 0f;
        }

        internal static void Clear()
        {
            LocalPowerRatios.Clear();
            WallBraceStrengths.Clear();
        }
    }
}
