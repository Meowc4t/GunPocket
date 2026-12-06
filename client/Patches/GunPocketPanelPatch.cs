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
        private struct ActivePanelState
        {
            public SlotView View;
            public Slot GunPocketSlot;
            public ItemContext ParentContext;
            public InventoryController InventoryController;
            public SkillManager Skills;
            public InsuranceCompany Insurance;
        }

        private static readonly Dictionary<ContainersPanel, ActivePanelState> ActiveGunPocketViews = new();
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

            Transform pocketsTransform = __instance._slotViewsContainer.Find("Pockets Slot");
            if (pocketsTransform != null)
            {
                slotView.transform.SetSiblingIndex(pocketsTransform.GetSiblingIndex());
            }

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

            var state = new ActivePanelState
            {
                View = slotView,
                GunPocketSlot = gunPocketSlot,
                ParentContext = parentContext,
                InventoryController = inventoryController,
                Skills = skills,
                Insurance = insurance
            };
            ActiveGunPocketViews[__instance] = state;

            ApplySlotWidth(__instance, state, reshowItem: false);

            slotView.Show(gunPocketSlot, parentContext, inventoryController, ItemUiContext.Instance, skills, insurance, false);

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

            TMP_Text headerText = slotView.GetComponentInChildren<TMP_Text>(true);
            if (headerText != null)
            {
                headerText.text = FormatHeaderLabel();
            }
        }

        internal static void CleanupExisting(ContainersPanel panel)
        {
            if (panel == null) return;
            if (ActiveGunPocketViews.TryGetValue(panel, out ActivePanelState existing) && existing.View != null)
            {
                existing.View.Close();
                Object.DestroyImmediate(existing.View.gameObject);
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

        internal static string FormatHeaderLabel()
        {
            return $"GUN POCKET > {Plugin.ConfigTargetSlot.Value.ToString().ToUpperInvariant()}";
        }

        internal static void UpdateAllHeaders()
        {
            string label = FormatHeaderLabel();
            foreach (KeyValuePair<ContainersPanel, ActivePanelState> kvp in ActiveGunPocketViews.ToList())
            {
                if (kvp.Key == null || kvp.Value.View == null)
                {
                    ActiveGunPocketViews.Remove(kvp.Key);
                    continue;
                }
                TMP_Text headerText = kvp.Value.View.GetComponentInChildren<TMP_Text>(true);
                if (headerText != null)
                {
                    headerText.text = label;
                }
            }
        }

        internal static void RefreshAllActiveWidths()
        {
            foreach (KeyValuePair<ContainersPanel, ActivePanelState> kvp in ActiveGunPocketViews.ToList())
            {
                if (kvp.Key == null || kvp.Value.View == null)
                {
                    ActiveGunPocketViews.Remove(kvp.Key);
                    continue;
                }
                ApplySlotWidth(kvp.Key, kvp.Value, reshowItem: true);
            }
        }

        private static void ApplySlotWidth(ContainersPanel panel, ActivePanelState state, bool reshowItem)
        {
            SlotView slotView = state.View;
            if (panel == null || slotView == null) return;

            float targetWidth = Mathf.Clamp(Plugin.ConfigSlotWidth.Value, 128f, 350f);
            const float targetHeight = 126f;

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

            if (panel._slotViewsContainer != null)
            {
                VerticalLayoutGroup vlg = panel._slotViewsContainer.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.childForceExpandWidth = false;
                }
            }

            LayoutElement layout = slotView.GetComponent<LayoutElement>() ?? slotView.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = targetWidth;
            layout.preferredWidth = targetWidth;
            layout.flexibleWidth = 0f;
            layout.minHeight = targetHeight;
            layout.preferredHeight = targetHeight;
            layout.flexibleHeight = 0f;

            if (reshowItem && state.GunPocketSlot != null && state.InventoryController != null)
            {
                slotView.Close();
                slotView.Show(state.GunPocketSlot, state.ParentContext, state.InventoryController, ItemUiContext.Instance, state.Skills, state.Insurance, false);

                TMP_Text headerText = slotView.GetComponentInChildren<TMP_Text>(true);
                if (headerText != null)
                {
                    headerText.text = FormatHeaderLabel();
                }

                if (_cachedWeaponSilhouette != null && slotView.SlotBackImage != null)
                {
                    slotView.SetSlotBackImage(_cachedWeaponSilhouette);
                    slotView.SlotBackImage.preserveAspect = true;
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

                if (slotView.transform is RectTransform rebuildRect)
                {
                    RectTransform contentRect = rebuildRect.parent as RectTransform;
                    RectTransform scrollRect = contentRect != null ? contentRect.parent as RectTransform : null;

                    LayoutRebuilder.ForceRebuildLayoutImmediate(rebuildRect);
                    if (contentRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
                    if (scrollRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect);

                    Canvas.ForceUpdateCanvases();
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