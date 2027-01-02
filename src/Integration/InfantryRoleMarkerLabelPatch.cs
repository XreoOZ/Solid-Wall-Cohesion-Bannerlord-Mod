using HarmonyLib;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.MountAndBlade.GauntletUI.Widgets.Mission;
using TaleWorlds.MountAndBlade.ViewModelCollection.HUD.FormationMarker;

namespace SolidWallCohesion
{
    [HarmonyPatch(typeof(MissionFormationMarkerTargetVM), "Refresh")]
    internal static class InfantryRoleMarkerViewModelPatch
    {
        private const char MarkerRoleSeparator = '\u001f';

        [HarmonyPostfix]
        private static void Postfix(MissionFormationMarkerTargetVM __instance)
        {
            if (__instance == null)
            {
                return;
            }

            string markerType = __instance.FormationType ?? string.Empty;
            int separatorIndex = markerType.IndexOf(MarkerRoleSeparator);
            if (separatorIndex >= 0)
            {
                markerType = markerType.Substring(separatorIndex + 1);
            }

            InfantryFormationRole role;
            if (!InfantryRoleFormationFeature.TryGetDisplayRole(__instance.Formation, out role))
            {
                if (separatorIndex >= 0)
                {
                    __instance.FormationType = markerType;
                }
                return;
            }

            __instance.FormationType = InfantryRoleHudFeature.GetRoleName(role) +
                                        MarkerRoleSeparator +
                                        markerType;
        }
    }

    [HarmonyPatch(typeof(FormationMarkerListPanel), "set_MarkerType")]
    internal static class FormationMarkerRoleNamePatch
    {
        private const char MarkerRoleSeparator = '\u001f';

        [HarmonyPrefix]
        private static void Prefix(FormationMarkerListPanel __instance, ref string __0)
        {
            if (__instance == null)
            {
                return;
            }

            string roleName = string.Empty;
            if (!string.IsNullOrEmpty(__0))
            {
                int separatorIndex = __0.IndexOf(MarkerRoleSeparator);
                if (separatorIndex >= 0)
                {
                    roleName = __0.Substring(0, separatorIndex);
                    __0 = __0.Substring(separatorIndex + 1);
                }
            }

            TextWidget label = __instance.NameTextWidget;
            if (label == null && !string.IsNullOrEmpty(roleName))
            {
                label = new TextWidget(__instance.Context)
                {
                    WidthSizePolicy = SizePolicy.CoverChildren,
                    HeightSizePolicy = SizePolicy.CoverChildren,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Brush roleBrush = __instance.Context.GetBrush("NameMarker.Distance.Text");
                if (roleBrush != null)
                {
                    label.Brush = roleBrush;
                }
                __instance.AddChildAtIndex(label, 0);
                __instance.NameTextWidget = label;
            }

            if (label != null)
            {
                label.Text = roleName;
            }
        }
    }
}
