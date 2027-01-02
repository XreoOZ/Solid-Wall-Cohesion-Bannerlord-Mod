using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace SolidWallCohesion
{
    // =========================================================================
    // 5. TOGGLEABLE SKIRMISH BUTTON RIGHT NEXT TO "FIRE AT WILL"
    // =========================================================================
    internal sealed class ToggleSkirmishVisualOrder : VisualOrder
    {
        public ToggleSkirmishVisualOrder()
            : base("order_movement_skirmish")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            if (orderController == null)
            {
                return new TextObject("{=!}Skirmish", null);
            }
            OrderState st = GetActiveState(orderController);
            if (st == OrderState.Active)
            {
                return new TextObject("{=!}Skirmish On", null);
            }
            if (st == OrderState.PartiallyActive)
            {
                return new TextObject("{=!}Skirmish (Mixed)", null);
            }
            return new TextObject("{=!}Skirmish Off", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null || orderController.SelectedFormations.Count == 0)
            {
                return;
            }

            var selected = orderController.SelectedFormations;
            bool allOn = true;
            for (int i = 0; i < selected.Count; i++)
            {
                Formation f = selected[i];
                if (f != null && !FormationState.IsFormationSkirmishing(f))
                {
                    allOn = false;
                    break;
                }
            }

            bool turningOn = !allOn;
            for (int i = 0; i < selected.Count; i++)
            {
                Formation f = selected[i];
                if (f != null)
                {
                    FormationState.SetFormationSkirmishingManual(f, turningOn);
                }
            }

            InformationManager.DisplayMessage(new InformationMessage(turningOn ? "Skirmish Mode: ON" : "Skirmish Mode: OFF"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return FormationState.IsFormationSkirmishing(formation);
        }
    }

    internal sealed class SkirmishVisualOrderSet : VisualOrderSet
    {
        private readonly ToggleSkirmishVisualOrder _order = new ToggleSkirmishVisualOrder();
        private bool _isInitializing;

        public SkirmishVisualOrderSet()
        {
            _isInitializing = true;
            AddOrder(_order);
            _isInitializing = false;
        }

        public override bool IsSoloOrder
        {
            get { return !_isInitializing; }
        }

        public override string StringId
        {
            get { return "order_toggle_skirmish"; }
        }

        public override string IconId
        {
            get { return "order_movement_skirmish"; }
        }

        public override TextObject GetName(OrderController orderController)
        {
            return _order.GetName(orderController);
        }
    }

    internal sealed class UseMeleeVisualOrder : VisualOrder
    {
        public UseMeleeVisualOrder()
            : base("order_toggle_fire_active")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Use Melee", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null) return;
            var sel = orderController.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null) FormationState.SetFormationUseMelee(sel[i]);
            }
            InformationManager.DisplayMessage(new InformationMessage("Use Melee (Hold Fire)"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return formation != null &&
                   (FormationState.IsFormationUseMelee(formation) ||
                    (formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire &&
                     !FormationState.IsFormationHoldFireAim(formation)));
        }
    }

    internal sealed class VolleyHoldOrFireVisualOrder : VisualOrder
    {
        public VolleyHoldOrFireVisualOrder()
            : base("order_toggle_fire")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            if (orderController != null && GetActiveState(orderController) == OrderState.Active)
            {
                return new TextObject("{=!}FIRE!", null);
            }
            return new TextObject("{=!}Hold Fire", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null || orderController.SelectedFormations.Count == 0) return;
            var sel = orderController.SelectedFormations;
            bool allAiming = true;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null && !FormationState.IsFormationHoldFireAim(sel[i]))
                {
                    allAiming = false;
                    break;
                }
            }

            if (allAiming)
            {
                for (int i = 0; i < sel.Count; i++)
                {
                    if (sel[i] != null) FormationState.TriggerSynchronizedVolleyFire(sel[i]);
                }
                InformationManager.DisplayMessage(new InformationMessage("VOLLEY FIRE!"));
            }
            else
            {
                for (int i = 0; i < sel.Count; i++)
                {
                    if (sel[i] != null) FormationState.SetFormationHoldFireAim(sel[i]);
                }
                InformationManager.DisplayMessage(new InformationMessage("Hold Fire (Bows Drawn)"));
            }
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return FormationState.IsFormationHoldFireAim(formation);
        }
    }

    internal sealed class FireAtWillVisualOrder : VisualOrder
    {
        public FireAtWillVisualOrder()
            : base("order_toggle_fire")
        {
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Fire at Will", null);
        }

        public override bool IsTargeted()
        {
            return false;
        }

        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters)
        {
            if (orderController == null || orderController.SelectedFormations == null) return;
            var sel = orderController.SelectedFormations;
            for (int i = 0; i < sel.Count; i++)
            {
                if (sel[i] != null) FormationState.SetFormationFireAtWill(sel[i]);
            }
            InformationManager.DisplayMessage(new InformationMessage("Fire at Will"));
        }

        protected override bool? OnGetFormationHasOrder(Formation formation)
        {
            return formation != null &&
                   formation.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.FireAtWill &&
                   !FormationState.IsFormationHoldFireAim(formation) &&
                   !FormationState.IsFormationInVolleyRelease(formation);
        }
    }

    internal sealed class FiringModesVisualOrderSet : VisualOrderSet
    {
        public FiringModesVisualOrderSet()
        {
            AddOrder(new UseMeleeVisualOrder());
            AddOrder(new VolleyHoldOrFireVisualOrder());
            AddOrder(new FireAtWillVisualOrder());
            AddOrder(new ReturnVisualOrder());
        }

        public override bool IsSoloOrder
        {
            get { return false; }
        }

        public override string StringId
        {
            get { return "order_type_firing"; }
        }

        public override string IconId
        {
            get { return "order_toggle_fire"; }
        }

        public override TextObject GetName(OrderController orderController)
        {
            return new TextObject("{=!}Fire Orders", null);
        }
    }

    [HarmonyPatch(typeof(VisualOrderFactory), "GetOrders")]
    internal static class InjectSkirmishToggleOrderPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref MBReadOnlyList<VisualOrderSet> __result)
        {
            try
            {
                if (__result == null || __result.Count == 0)
                {
                    return;
                }

                ModSettings cfg = ModSettings.Instance;
                if (cfg != null && (!cfg.EnableMod || !cfg.EnableSkirmishOrderButton))
                {
                    return;
                }

                if (Mission.Current == null || Mission.Current.CombatType != Mission.MissionCombatType.Combat)
                {
                    return;
                }

                int fireIdx = -1;
                for (int i = 0; i < __result.Count; i++)
                {
                    VisualOrderSet s = __result[i];
                    if (s == null)
                    {
                        continue;
                    }
                    if (s.StringId == "order_toggle_skirmish" || s.StringId == "order_type_firing")
                    {
                        return;
                    }
                    if (fireIdx < 0 && s.StringId != null && s.StringId.IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        fireIdx = i;
                    }
                }

                MBList<VisualOrderSet> newList = new MBList<VisualOrderSet>();
                for (int i = 0; i < __result.Count; i++)
                {
                    if (i == fireIdx)
                    {
                        newList.Add(new FiringModesVisualOrderSet());
                        newList.Add(new SkirmishVisualOrderSet());
                    }
                    else
                    {
                        newList.Add(__result[i]);
                    }
                }

                if (fireIdx < 0)
                {
                    newList.Add(new FiringModesVisualOrderSet());
                    newList.Add(new SkirmishVisualOrderSet());
                }

                __result = newList;
            }
            catch (Exception ex)
            {
                SubModule.Log("InjectSkirmishToggleOrderPatch error: " + ex);
            }
        }
    }}
