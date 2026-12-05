using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Insurance;
using HarmonyLib;
using SPT.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Meowcat.GunPocket.Patches
{
    internal class GunPocketShowPatch : ModulePatch
    {
        internal static readonly Dictionary<ContainersPanel, SlotView> ActiveGunPocketViews = new();

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ContainersPanel), nameof(ContainersPanel.Show));
        }

        [PatchPostfix]
        static void Postfix(
            ContainersPanel __instance,
            ItemContext parentContext,
            InventoryEquipment equipment,
            InventoryController inventoryController,
            SkillManager skills,
            InsuranceCompany insurance,
            bool inRaid)
        {
            if (__instance == null || equipment == null || inventoryController == null) return;

            // Only render GunPocket on the player's own equipment panel (skip corpses/bots)
            if (equipment.GetSlot(EquipmentSlot.Dogtag) != null &&
                __instance._slotViewsContainer != null &&
                __instance._slotViewsContainer.Find("Pockets Slot/Dogtag Slot") != null)
            {
                return;
            }

            if (equipment.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is not CompoundItem pocketsItem)
                return;

            Slot gunPocketSlot = pocketsItem.Slots?.FirstOrDefault(s => s != null && s.ID == Plugin.GunPocketSlotId);
            if (gunPocketSlot == null) return;

            CleanupExisting(__instance);
            HideDuplicateSpecialSlot(__instance._slotViewsContainer);

            SlotView slotView = __instance.InstantiateSlotView(EquipmentSlot.Pockets);
            slotView.name = "GunPocket Slot";
            slotView.transform.SetParent(__instance._slotViewsContainer, false);

            // Position right ABOVE "Pockets Slot" (and below TacticalVest if equipped)
            Transform pocketsTransform = __instance._slotViewsContainer.Find("Pockets Slot");
            if (pocketsTransform != null)
            {
                slotView.transform.SetSiblingIndex(pocketsTransform.GetSiblingIndex());
            }

            slotView.Show(gunPocketSlot, parentContext, inventoryController, ItemUiContext.Instance, skills, insurance, !inRaid);

            TMP_Text headerText = slotView.GetComponentInChildren<TMP_Text>(true);
            if (headerText != null)
            {
                headerText.text = "GUN POCKET";
            }

            // Hide the square tactical-rig silhouette sprite so it doesn't stretch horizontally
            if (slotView.SlotBackImage != null)
            {
                slotView.SlotBackImage.enabled = false;
            }

            const float targetWidth = 320f;
            const float targetHeight = 126f;

            if (slotView.transform is RectTransform slotRect)
            {
                slotRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            }

            if (slotView._slotPlace != null)
            {
                slotView._slotPlace.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
                slotView._slotPlace.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
                LayoutElement placeLayout = slotView._slotPlace.GetComponent<LayoutElement>() ?? slotView._slotPlace.gameObject.AddComponent<LayoutElement>();
                placeLayout.minWidth = targetWidth;
                placeLayout.preferredWidth = targetWidth;
                placeLayout.minHeight = targetHeight;
                placeLayout.preferredHeight = targetHeight;
            }

            LayoutElement layout = slotView.GetComponent<LayoutElement>() ?? slotView.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = targetWidth;
            layout.preferredWidth = targetWidth;
            layout.minHeight = targetHeight + 24f;
            layout.preferredHeight = targetHeight + 24f;

            ActiveGunPocketViews[__instance] = slotView;
        }

        private static void HideDuplicateSpecialSlot(Transform container)
        {
            if (container == null) return;
            Transform specialPanel = container.Find("Pockets Slot/Special Slots Panel Template")
                ?? container.Find("Pockets Slot/PocketsRightVerticalColumn/Special Slots Panel Template");
            if (specialPanel == null) return;

            for (int i = 0; i < specialPanel.childCount; i++)
            {
                Transform child = specialPanel.GetChild(i);
                SlotView view = child.GetComponent<SlotView>();
                if (view != null && view.Slot != null && view.Slot.ID == Plugin.GunPocketSlotId)
                {
                    child.gameObject.SetActive(false);
                }
            }

            if (specialPanel is RectTransform rect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            }
        }

        internal static void CleanupExisting(ContainersPanel panel)
        {
            if (panel == null) return;
            if (ActiveGunPocketViews.TryGetValue(panel, out SlotView existing) && existing != null)
            {
                existing.Close();
                Object.DestroyImmediate(existing.gameObject);
            }
            ActiveGunPocketViews.Remove(panel);

            if (panel._slotViewsContainer != null)
            {
                Transform stale = panel._slotViewsContainer.Find("GunPocket Slot");
                while (stale != null)
                {
                    SlotView staleView = stale.GetComponent<SlotView>();
                    if (staleView != null) staleView.Close();
                    Object.DestroyImmediate(stale.gameObject);
                    stale = panel._slotViewsContainer.Find("GunPocket Slot");
                }
            }
        }
    }

    internal class GunPocketClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ContainersPanel), nameof(ContainersPanel.Close));
        }

        [PatchPrefix]
        static void Prefix(ContainersPanel __instance)
        {
            GunPocketShowPatch.CleanupExisting(__instance);
        }
    }
}
