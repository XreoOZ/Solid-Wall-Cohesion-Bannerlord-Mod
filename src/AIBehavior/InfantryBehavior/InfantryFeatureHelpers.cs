using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SolidWallCohesion
{
    internal static class InfantryFeatureHelpers
    {
        internal static bool IsEligibleInfantry(Agent agent)
        {
            if (agent == null || !agent.IsActive() || !agent.IsHuman || !agent.IsAIControlled || agent.IsMainAgent)
            {
                return false;
            }

            if (agent.Team == null || !agent.Team.IsValid || agent.HasMount || (agent.IsRangedCached && !agent.HasThrownCached))
            {
                return false;
            }

            if (agent.IsDetachedFromFormation || agent.IsUsingGameObject)
            {
                return false;
            }

            CommonAIComponent ai = agent.CommonAIComponent;
            if (ai == null || ai.IsRetreating || ai.IsPanicked)
            {
                return false;
            }

            Formation formation = agent.Formation;
            return formation != null && formation.QuerySystem != null && formation.QuerySystem.IsInfantryFormation;
        }

        internal static bool IsRangedThrowableOrBannerItem(ItemObject item)
        {
            if (item == null || item.Weapons == null)
            {
                return false;
            }

            for (int i = 0; i < item.Weapons.Count; i++)
            {
                WeaponComponentData weapon = item.Weapons[i];
                if (weapon != null &&
                    (weapon.IsRangedWeapon || weapon.IsConsumable || weapon.IsAmmo ||
                     weapon.WeaponClass == WeaponClass.Banner ||
                     weapon.WeaponClass == WeaponClass.Javelin ||
                     weapon.WeaponClass == WeaponClass.ThrowingAxe ||
                     weapon.WeaponClass == WeaponClass.ThrowingKnife))
                {
                    return true;
                }
            }

            return false;
        }

        internal static int GetFrontRankPriority(Agent agent)
        {
            if (agent == null || agent.Equipment == null)
            {
                return 0;
            }

            bool hasShield = false;
            for (int slot = (int)EquipmentIndex.Weapon0; slot <= (int)EquipmentIndex.Weapon3; slot++)
            {
                MissionWeapon weapon = agent.Equipment[(EquipmentIndex)slot];
                if (weapon.IsEmpty || weapon.Item == null)
                {
                    continue;
                }
                if (weapon.Item.ItemType == ItemObject.ItemTypeEnum.Shield ||
                    (weapon.CurrentUsageItem != null && weapon.CurrentUsageItem.IsShield))
                {
                    hasShield = true;
                }
            }

            return hasShield ? 1 : 0;
        }
    }
}
