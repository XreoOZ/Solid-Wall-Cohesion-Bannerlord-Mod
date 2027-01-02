using System.Reflection;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal static class FormationFeatureHelpers
    {
        private static readonly FieldInfo MovementOrderField =
            typeof(Formation).GetField("_movementOrder", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static MovementOrder.MovementOrderEnum GetMovementOrderEnum(Formation formation)
        {
            if (formation == null || MovementOrderField == null)
            {
                return MovementOrder.MovementOrderEnum.Invalid;
            }

            object value = MovementOrderField.GetValue(formation);
            return value is MovementOrder
                ? ((MovementOrder)value).OrderEnum
                : MovementOrder.MovementOrderEnum.Invalid;
        }

        internal static MovementOrder.MovementOrderEnum GetEffectiveMovementOrderEnum(Formation formation)
        {
            if (formation == null)
            {
                return MovementOrder.MovementOrderEnum.Invalid;
            }

            if (AIInfantryBehaviorGuard.ShouldUseSolidWallBehavior(formation) && formation.AI != null)
            {
                BehaviorSolidWallInfantry behavior = formation.AI.GetBehavior<BehaviorSolidWallInfantry>();
                if (behavior != null)
                {
                    return behavior.GetCurrentBehaviorOrderEnum();
                }
            }

            return GetMovementOrderEnum(formation);
        }

        internal static bool IsLooseOrScatter(Formation formation)
        {
            if (formation == null)
            {
                return false;
            }

            ArrangementOrder.ArrangementOrderEnum arrangement = formation.ArrangementOrder.OrderEnum;
            return arrangement == ArrangementOrder.ArrangementOrderEnum.Loose ||
                   arrangement == ArrangementOrder.ArrangementOrderEnum.Scatter;
        }
    }
}
