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
            public GridView ExtraGridView;
            public Slot GunPocketSlot;
            public ItemContext ParentContext;
            public InventoryController InventoryController;
            public SkillManager Skills;
            public InsuranceCompany Insurance;
        }

        private static readonly Dictionary<ContainersPanel, ActivePanelState> ActiveGunPocketViews = new();
        private static bool _checkedUiFixesFields;
        private static Dictionary<string, Dictionary<string, Vector2Int>> _uiFixesGridOffsets;
        private static Dictionary<string, Dictionary<int, Dictionary<int, string>>> _uiFixesGridsByLocation;
        private static Sprite _cachedWeaponSilhouette;
        private static Sprite _cachedHolsterSilhouette;
        private static SlotView _cachedSecondaryTemplate;
        private static GridView _cachedGridTemplate;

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

            Grid extraGrid = pocketsItem.Grids?.FirstOrDefault(g => g != null && g.ID == Plugin.ExtraPocketGridId);
            bool wantExtraGrid = extraGrid != null;

            if (ActiveGunPocketViews.TryGetValue(__instance, out ActivePanelState reused) &&
                reused.View != null &&
                (reused.ExtraGridView != null) == wantExtraGrid)
            {
                reused.GunPocketSlot = gunPocketSlot;
                reused.ParentContext = parentContext;
                reused.InventoryController = inventoryController;
                reused.Skills = skills;
                reused.Insurance = insurance;
                ActiveGunPocketViews[__instance] = reused;

                reused.View.Close();
                if (reused.ExtraGridView != null)
                {
                    reused.ExtraGridView.Close();
                    reused.ExtraGridView.Show(extraGrid, parentContext, inventoryController, ItemUiContext.Instance, null);
                    RegisterPocketsInUiFixes(pocketsItem);
                }

                ApplySlotWidth(__instance, reused, reshowItem: false);
                reused.View.Show(gunPocketSlot, parentContext, inventoryController, ItemUiContext.Instance, skills, insurance, false);

                TMP_Text reusedHeader = reused.View.GetComponentInChildren<TMP_Text>(true);
                if (reusedHeader != null)
                    reusedHeader.text = FormatHeaderLabel(wantExtraGrid);

                ApplySlotSilhouette(reused.View, wantExtraGrid);
                return;
            }

            CleanupExisting(__instance);

            if (_cachedSecondaryTemplate == null || _cachedWeaponSilhouette == null || _cachedHolsterSilhouette == null)
            {
                Transform uiRoot = __instance.transform.root;
                SlotView[] scopedSlotViews = uiRoot != null
                    ? uiRoot.GetComponentsInChildren<SlotView>(true)
                    : Object.FindObjectsOfType<SlotView>(true);

                SlotView secondarySlotView =
                    scopedSlotViews.FirstOrDefault(v => v != null && v.Slot != null &&
                                                        v.Slot.ID == nameof(EquipmentSlot.SecondPrimaryWeapon)) ??
                    scopedSlotViews.FirstOrDefault(v => v != null &&
                                                        string.Equals(v.GetComponentInChildren<TMP_Text>(true)?.text, "ON BACK", StringComparison.OrdinalIgnoreCase));

                if (secondarySlotView != null)
                {
                    _cachedSecondaryTemplate = secondarySlotView;
                    if (secondarySlotView.SlotBackImage != null && secondarySlotView.SlotBackImage.sprite != null)
                        _cachedWeaponSilhouette = secondarySlotView.SlotBackImage.sprite;
                }

                SlotView holsterSlotView =
                    scopedSlotViews.FirstOrDefault(v => v != null && v.Slot != null &&
                                                      v.Slot.ID == nameof(EquipmentSlot.Holster)) ??
                    scopedSlotViews.FirstOrDefault(v => v != null &&
                                                      string.Equals(v.GetComponentInChildren<TMP_Text>(true)?.text, "HOLSTER", StringComparison.OrdinalIgnoreCase));

                if (holsterSlotView != null && holsterSlotView.SlotBackImage != null && holsterSlotView.SlotBackImage.sprite != null)
                {
                    _cachedHolsterSilhouette = holsterSlotView.SlotBackImage.sprite;
                }
            }

            Transform pocketsTransform = __instance._slotViewsContainer.Find("Pockets Slot");
            Transform slotParent = __instance._slotViewsContainer;

            if (wantExtraGrid)
            {
                GameObject rowObj = new GameObject("GunPocket Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                rowObj.transform.SetParent(__instance._slotViewsContainer, false);
                if (pocketsTransform != null)
                {
                    rowObj.transform.SetSiblingIndex(pocketsTransform.GetSiblingIndex());
                }

                HorizontalLayoutGroup hlg = rowObj.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 8f;
                hlg.childControlWidth = false;
                hlg.childControlHeight = false;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = false;

                LayoutElement rowLe = rowObj.GetComponent<LayoutElement>();
                rowLe.minHeight = 126f;
                rowLe.preferredHeight = 126f;
                rowLe.flexibleHeight = 0f;

                slotParent = rowObj.transform;
            }

            SlotView slotView;
            if (_cachedSecondaryTemplate != null)
            {
                GameObject clone = Object.Instantiate(_cachedSecondaryTemplate.gameObject, slotParent, false);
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
                slotView.transform.SetParent(slotParent, false);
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

            if (!wantExtraGrid && pocketsTransform != null)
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

            GridView extraGridView = null;
            if (wantExtraGrid)
            {
                if (_cachedGridTemplate == null)
                {
                    _cachedGridTemplate = __instance.GetComponentsInChildren<GridView>(true)
                        .FirstOrDefault(v => v != null && v.name != "GunPocket ExtraGrid")
                        ?? Object.FindObjectsOfType<GridView>(true).FirstOrDefault(v => v != null && v.name != "GunPocket ExtraGrid");
                }

                if (_cachedGridTemplate != null)
                {
                    extraGridView = Object.Instantiate(_cachedGridTemplate, slotParent, false);
                    extraGridView.name = "GunPocket ExtraGrid";
                    extraGridView.gameObject.SetActive(true);
                    foreach (ItemView childItemView in extraGridView.GetComponentsInChildren<ItemView>(true))
                    {
                        Object.DestroyImmediate(childItemView.gameObject);
                    }
                    extraGridView.Show(extraGrid, parentContext, inventoryController, ItemUiContext.Instance, null);
                    RegisterPocketsInUiFixes(pocketsItem);
                }
            }

            var state = new ActivePanelState
            {
                View = slotView,
                ExtraGridView = extraGridView,
                GunPocketSlot = gunPocketSlot,
                ParentContext = parentContext,
                InventoryController = inventoryController,
                Skills = skills,
                Insurance = insurance
            };
            ActiveGunPocketViews[__instance] = state;

            ApplySlotWidth(__instance, state, reshowItem: false);

            slotView.Show(gunPocketSlot, parentContext, inventoryController, ItemUiContext.Instance, skills, insurance, false);

            TMP_Text headerText = slotView.GetComponentInChildren<TMP_Text>(true);
            if (headerText != null)
            {
                headerText.text = FormatHeaderLabel(state.ExtraGridView != null);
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

            ApplySlotSilhouette(slotView, state.ExtraGridView != null);
        }

        private static void ApplySlotSilhouette(SlotView slotView, bool hasExtraGrid)
        {
            if (slotView == null || slotView.SlotBackImage == null) return;

            float maxAllowedWidth = hasExtraGrid ? 313f : 350f;
            float targetWidth = Mathf.Clamp(Plugin.ConfigSlotWidth.Value, 128f, maxAllowedWidth);

            Sprite chosen = (targetWidth < 210f && _cachedHolsterSilhouette != null)
                ? _cachedHolsterSilhouette
                : _cachedWeaponSilhouette;

            if (chosen != null)
            {
                slotView.SetSlotBackImage(chosen);
                slotView.SlotBackImage.preserveAspect = true;
                RectTransform rt = slotView.SlotBackImage.rectTransform;
                rt.anchorMin = new Vector2(0.08f, 0.08f);
                rt.anchorMax = new Vector2(0.92f, 0.92f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            else
            {
                slotView.SlotBackImage.gameObject.SetActive(false);
            }
        }

        internal static void CleanupExisting(ContainersPanel panel)
        {
            if (panel == null) return;
            if (ActiveGunPocketViews.TryGetValue(panel, out ActivePanelState existing))
            {
                if (existing.ExtraGridView != null)
                {
                    existing.ExtraGridView.Close();
                    Object.DestroyImmediate(existing.ExtraGridView.gameObject);
                }
                if (existing.View != null)
                {
                    existing.View.Close();
                    Object.DestroyImmediate(existing.View.gameObject);
                }
            }
            ActiveGunPocketViews.Remove(panel);

            if (panel._slotViewsContainer != null)
            {
                Transform staleRow = panel._slotViewsContainer.Find("GunPocket Row");
                while (staleRow != null)
                {
                    foreach (GridView gv in staleRow.GetComponentsInChildren<GridView>(true))
                    {
                        gv.Close();
                    }
                    foreach (SlotView sv in staleRow.GetComponentsInChildren<SlotView>(true))
                    {
                        sv.Close();
                    }
                    Object.DestroyImmediate(staleRow.gameObject);
                    staleRow = panel._slotViewsContainer.Find("GunPocket Row");
                }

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

        internal static string FormatHeaderLabel(bool hasExtraGrid = false)
        {
            float maxAllowedWidth = hasExtraGrid ? 313f : 350f;
            float effectiveWidth = Mathf.Clamp(Plugin.ConfigSlotWidth.Value, 128f, maxAllowedWidth);
            bool compact = effectiveWidth < 210f;

            string prefix = compact
                ? "GUN PKT."
                : (hasExtraGrid ? "GUN POCKETS" : "GUN POCKET");

            string target = compact
                ? Plugin.ConfigTargetSlot.Value switch
                {
                    TargetWeaponSlot.Primary => "PRI",
                    TargetWeaponSlot.Secondary => "SEC",
                    TargetWeaponSlot.Holster => "HOL",
                    _ => "SEC"
                }
                : Plugin.ConfigTargetSlot.Value.ToString().ToUpperInvariant();

            return $"{prefix} > {target}";
        }

        internal static void UpdateAllHeaders()
        {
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
                    headerText.text = FormatHeaderLabel(kvp.Value.ExtraGridView != null);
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

            float maxAllowedWidth = state.ExtraGridView != null ? 313f : 350f;
            float targetWidth = Mathf.Clamp(Plugin.ConfigSlotWidth.Value, 128f, maxAllowedWidth);
            float targetHeight = state.ExtraGridView != null ? 127f : 126f;


            if (slotView.transform is RectTransform slotRect)
            {
                slotRect.anchorMin = new Vector2(0f, slotRect.anchorMin.y);
                slotRect.anchorMax = new Vector2(0f, slotRect.anchorMax.y);
                slotRect.pivot = new Vector2(0f, slotRect.pivot.y);
                slotRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
                slotRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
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
                    headerText.text = FormatHeaderLabel(state.ExtraGridView != null);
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

                ApplySlotSilhouette(slotView, state.ExtraGridView != null);

                if (slotView.transform is RectTransform rebuildRect)
                {
                    RectTransform rowRect = rebuildRect.parent as RectTransform;
                    RectTransform contentRect = rowRect != null && rowRect.name == "GunPocket Row"
                        ? rowRect.parent as RectTransform
                        : rowRect;
                    RectTransform scrollRect = contentRect != null ? contentRect.parent as RectTransform : null;

                    LayoutRebuilder.ForceRebuildLayoutImmediate(rebuildRect);
                    if (rowRect != null && rowRect != contentRect) LayoutRebuilder.ForceRebuildLayoutImmediate(rowRect);
                    if (contentRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
                    if (scrollRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect);

                    Canvas.ForceUpdateCanvases();
                }
            }
        }

        internal static Type FindUiFixesType(string fullName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(asm.GetName().Name, "Tyfon.UIFixes", StringComparison.OrdinalIgnoreCase))
                    return asm.GetType(fullName, throwOnError: false);
            }
            return null;
        }

        private static void EnsureUiFixesFields()
        {
            if (_checkedUiFixesFields) return;
            _checkedUiFixesFields = true;

            Type multiGridType = FindUiFixesType("UIFixes.MultiGrid");
            if (multiGridType == null) return;

            _uiFixesGridOffsets = AccessTools.Field(multiGridType, "_gridOffsets")?.GetValue(null)
                as Dictionary<string, Dictionary<string, Vector2Int>>;
            _uiFixesGridsByLocation = AccessTools.Field(multiGridType, "_gridsByLocation")?.GetValue(null)
                as Dictionary<string, Dictionary<int, Dictionary<int, string>>>;
        }

        internal static bool IsPocketsRegisteredInUiFixes(CompoundItem pocketsItem)
        {
            if (pocketsItem == null || pocketsItem.Grids == null) return false;
            string pocketsTemplateId = pocketsItem.TemplateId;
            if (string.IsNullOrEmpty(pocketsTemplateId)) return false;

            EnsureUiFixesFields();
            return _uiFixesGridOffsets != null &&
                    _uiFixesGridOffsets.TryGetValue(pocketsTemplateId, out Dictionary<string, Vector2Int> offsets) &&
                    offsets.ContainsKey(Plugin.ExtraPocketGridId) &&
                    offsets.Count >= pocketsItem.Grids.Length;
        }

        internal static void RegisterPocketsInUiFixes(CompoundItem pocketsItem)
        {
            if (pocketsItem == null || pocketsItem.Grids == null) return;
            string pocketsTemplateId = pocketsItem.TemplateId;
            if (string.IsNullOrEmpty(pocketsTemplateId)) return;

            EnsureUiFixesFields();
            if (_uiFixesGridOffsets == null) return;

            var offsets = new Dictionary<string, Vector2Int>();
            var byLoc = new Dictionary<int, Dictionary<int, string>>();

            int cursorX = 0;
            foreach (Grid grid in pocketsItem.Grids)
            {
                if (grid == null || string.IsNullOrEmpty(grid.ID)) continue;

                int offsetX;
                int offsetY;
                if (grid.ID == Plugin.ExtraPocketGridId)
                {
                    offsetX = 0;
                    offsetY = 10;
                }
                else
                {
                    offsetX = cursorX;
                    offsetY = 0;
                    cursorX += Math.Max(1, grid.GridWidth);
                }

                offsets[grid.ID] = new Vector2Int(offsetX, offsetY);

                int width = Math.Max(1, grid.GridWidth);
                int height = Math.Max(1, grid.GridHeight);
                for (int x = offsetX; x < offsetX + width; x++)
                {
                    if (!byLoc.TryGetValue(x, out Dictionary<int, string> col))
                    {
                        col = new Dictionary<int, string>();
                        byLoc[x] = col;
                    }
                    for (int y = offsetY; y < offsetY + height; y++)
                    {
                        col[y] = grid.ID;
                    }
                }
            }

            _uiFixesGridOffsets[pocketsTemplateId] = offsets;
            if (_uiFixesGridsByLocation != null)
            {
                _uiFixesGridsByLocation[pocketsTemplateId] = byLoc;
            }

            Plugin.LogSource.LogDebug($"Registered {offsets.Count} pocket grid(s) in UIFixes.MultiGrid for template '{pocketsTemplateId}'.");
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

    internal class GunPocketFilterExtraGridsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.Show));
        }

        [PatchPrefix]
        static bool Prefix(GridView __instance, Grid grid)
        {
            if (grid != null && grid.ID == Plugin.ExtraPocketGridId &&
                __instance != null && __instance.name != "GunPocket ExtraGrid")
            {
                __instance.gameObject.SetActive(false);
                return false;
            }
            return true;
        }
    }

    internal class GunPocketWeaponDetailsPatch : ModulePatch
    {
        private static readonly AccessTools.FieldRef<SlotItemView, bool> IsSpecSlotLayoutRef =
            AccessTools.FieldRefAccess<SlotItemView, bool>("_isSpecSlotLayout");
        private static readonly AccessTools.FieldRef<SlotItemView, bool> ShowResourceRef =
            AccessTools.FieldRefAccess<SlotItemView, bool>("_showResource");
        private static readonly AccessTools.FieldRef<SlotItemView, bool> ShowWeaponSkillsRef =
            AccessTools.FieldRefAccess<SlotItemView, bool>("_showWeaponSkills");

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SlotItemView), nameof(SlotItemView.UpdateSlotType));
        }

        [PatchPostfix]
        static void Postfix(SlotItemView __instance)
        {
            if (__instance?.Item?.CurrentAddress is SlotItemAddress addr &&
                addr.Slot != null &&
                addr.Slot.ID == Plugin.GunPocketSlotId)
            {
                IsSpecSlotLayoutRef(__instance) = false;
                ShowResourceRef(__instance) = true;
                ShowWeaponSkillsRef(__instance) = true;
                __instance.ValidateDurability();
                __instance.ValidateMastering();
                __instance.UpdateInfo();
            }
        }
    }

    internal class UiFixesMultiGridCompatPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            Type multiGridType = GunPocketShowPatch.FindUiFixesType("UIFixes.MultiGrid");
            return multiGridType != null
                ? AccessTools.Method(multiGridType, "Cache", new[] { typeof(GridView) })
                : null;
        }

        [PatchPrefix]
        static void Prefix(GridView initialGridView)
        {
            if (initialGridView?.Grid?.ParentItem is not CompoundItem parentItem)
                return;

            if (parentItem.Grids == null || !parentItem.Grids.Any(g => g != null && g.ID == Plugin.ExtraPocketGridId))
                return;

            if (!GunPocketShowPatch.IsPocketsRegisteredInUiFixes(parentItem))
            {
                GunPocketShowPatch.RegisterPocketsInUiFixes(parentItem);
            }
        }
    }
}
