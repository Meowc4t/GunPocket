using System;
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
using Object = UnityEngine.Object;

namespace Meowcat.GunPocket.Patches
{
    internal class GunPocketShowPatch : ModulePatch
    {
        internal static readonly Dictionary<ContainersPanel, SlotView> ActiveGunPocketViews = new();
        private static Sprite _cachedWeaponSilhouette;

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

            // Find EquipmentTab's SecondPrimaryWeapon (ON BACK) SlotView even when EquipmentTab is inactive (v.Slot == null)
            SlotView[] allSlotViews = Object.FindObjectsOfType<SlotView>(true);
            SlotView secondarySlotView =
                allSlotViews.FirstOrDefault(v => v != null && v.Slot != null &&
                                                 v.Slot.ID == nameof(EquipmentSlot.SecondPrimaryWeapon)) ??
                allSlotViews.FirstOrDefault(v => v != null &&
                                                 string.Equals(v.GetComponentInChildren<TMP_Text>(true)?.text, "ON BACK", StringComparison.OrdinalIgnoreCase));

            if (secondarySlotView != null && secondarySlotView.SlotBackImage != null && secondarySlotView.SlotBackImage.sprite != null)
            {
                _cachedWeaponSilhouette = secondarySlotView.SlotBackImage.sprite;
            }

            SlotView slotView;
            if (secondarySlotView != null)
            {
                GameObject clone = Object.Instantiate(secondarySlotView.gameObject, __instance._slotViewsContainer, false);
                clone.SetActive(true);
                slotView = clone.GetComponent<SlotView>();
                // Destroy any cloned child ItemView from ON BACK before calling Show()
                foreach (ItemView childItemView in clone.GetComponentsInChildren<ItemView>(true))
                {
                    Object.DestroyImmediate(childItemView.gameObject);
                }
            }
            else
            {
                slotView = __instance.InstantiateSlotView(EquipmentSlot.SecondPrimaryWeapon);
                slotView.transform.SetParent(__instance._slotViewsContainer, false);
            }

            slotView.name = "GunPocket Slot";

            if (slotView is SearchableSlotView searchableView)
            {
                if (searchableView._specSlotsPanel != null)
                {
                    searchableView._specSlotsPanel.gameObject.SetActive(false);
                    searchableView._specSlotsPanel = null;
                }
                if (searchableView._searchableItemView != null)
                {
                    searchableView._searchableItemView.gameObject.SetActive(false);
                }
            }

            // Position right ABOVE "Pockets Slot" (and below TacticalVest if equipped)
            Transform pocketsTransform = __instance._slotViewsContainer.Find("Pockets Slot");
            if (pocketsTransform != null)
            {
                slotView.transform.SetSiblingIndex(pocketsTransform.GetSiblingIndex());
            }

            // Disable header click & hide only the '>' dropdown arrow while keeping the gray header bar
            SlotViewHeader slotHeader = slotView.GetComponentInChildren<SlotViewHeader>(true);
            if (slotHeader != null)
            {
                slotHeader.enabled = false;
                foreach (Image img in slotHeader.GetComponentsInChildren<Image>(true))
                {
                    if (img.gameObject != slotHeader.gameObject &&
                        (img.name.IndexOf("arrow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         img.rectTransform.rect.width < 32f))
                    {
                        img.gameObject.SetActive(false);
                    }
                }
            }

            if (_cachedWeaponSilhouette != null && slotView.SlotBackImage != null)
            {
                slotView.SetSlotBackImage(_cachedWeaponSilhouette);
                slotView.SlotBackImage.preserveAspect = true;
            }
            else if (slotView.SlotBackImage != null)
            {
                slotView.SlotBackImage.gameObject.SetActive(false);
            }

            if (slotView.FullBorder != null)
            {
                slotView.FullBorder.rectTransform.offsetMin = new Vector2(-3f, -3f);
                slotView.FullBorder.rectTransform.offsetMax = new Vector2(3f, 3f);
            }
            if (slotView._emptyBorder != null)
            {
                slotView._emptyBorder.rectTransform.offsetMin = new Vector2(-3f, -3f);
                slotView._emptyBorder.rectTransform.offsetMax = new Vector2(3f, 3f);
            }

            float targetWidth = Plugin.ConfigSlotWidth.Value;
            const float targetHeight = 126f;
            float totalHeight = targetHeight + Plugin.ConfigSlotBottomPadding.Value;

            if (slotView.transform is RectTransform slotRect)
            {
                slotRect.anchorMin = new Vector2(0f, slotRect.anchorMin.y);
                slotRect.anchorMax = new Vector2(0f, slotRect.anchorMax.y);
                slotRect.pivot = new Vector2(0f, slotRect.pivot.y);
                slotRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            }

            if (slotView._slotPlace != null)
            {
                slotView._slotPlace.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            }

            if (__instance._slotViewsContainer != null)
            {
                VerticalLayoutGroup vlg = __instance._slotViewsContainer.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.childForceExpandWidth = false;
                }
            }

            LayoutElement layout = slotView.GetComponent<LayoutElement>() ?? slotView.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = targetWidth;
            layout.preferredWidth = targetWidth;
            layout.flexibleWidth = 0f;
            layout.minHeight = totalHeight;
            layout.preferredHeight = totalHeight;
            layout.flexibleHeight = 0f;

            // Now call Show() AFTER the container already has its exact target dimensions
            slotView.Show(gunPocketSlot, parentContext, inventoryController, ItemUiContext.Instance, skills, insurance, false);

            TMP_Text headerText = slotView.GetComponentInChildren<TMP_Text>(true);
            if (headerText != null)
            {
                headerText.text = "GUN POCKET";
            }

            ActiveGunPocketViews[__instance] = slotView;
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

    internal class GunPocketFilterSpecialSlotsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SearchableSlotView), nameof(SearchableSlotView.CreateSlots));
        }

        [PatchPrefix]
        static void Prefix(Item item, out Slot[] __state)
        {
            __state = null;
            if (item is CompoundItem compoundItem && compoundItem.Slots != null &&
                compoundItem.Slots.Any(s => s != null && s.ID == Plugin.GunPocketSlotId))
            {
                __state = compoundItem.Slots;
                compoundItem.Slots = compoundItem.Slots
                    .Where(s => s == null || s.ID != Plugin.GunPocketSlotId)
                    .ToArray();
            }
        }

        [PatchPostfix]
        static void Postfix(Item item, Slot[] __state)
        {
            if (__state != null && item is CompoundItem compoundItem)
            {
                compoundItem.Slots = __state;
            }
        }
    }
}
