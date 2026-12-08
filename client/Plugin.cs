using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT.InventoryLogic;
using Meowcat.GunPocket.Components;
using Meowcat.GunPocket.Patches;
using UnityEngine;
using HarmonyLib;

namespace Meowcat.GunPocket
{
    public enum TargetWeaponSlot
    {
        Primary,
        Secondary,
        Holster
    }

    [BepInPlugin("com.meowcat.gunpocket", "GunPocket", "0.1.5")]
    [BepInDependency("com.tyfon.uifixes", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string GunPocketSlotId = "GunPocket";
        public const string ExtraPocketGridId = "GunPocket_Extra";

        internal static ManualLogSource LogSource;
        internal static ConfigEntry<KeyboardShortcut> ConfigSwapHotkey;
        internal static ConfigEntry<TargetWeaponSlot> ConfigTargetSlot;
        internal static ConfigEntry<bool> ConfigShowNotifications;
        internal static ConfigEntry<float> ConfigSlotWidth;

        private GunPocketShowPatch _showPatch;
        private GunPocketClosePatch _closePatch;
        private GunPocketFilterSpecialSlotsPatch _filterSpecialSlotsPatch;
        private GunPocketFilterExtraGridsPatch _filterExtraGridsPatch;
        private GunPocketWeaponDetailsPatch _weaponDetailsPatch;
        private UiFixesMultiGridCompatPatch _uiFixesPatch;
        private GunPocketSwapper _swapper;

        private void Awake()
        {
            LogSource = Logger;

            ConfigSwapHotkey = Config.Bind(
                "Controls",
                "Swap Weapon Hotkey",
                new KeyboardShortcut(KeyCode.Mouse4),
                "Hotkey to swap between your Gun Pocket weapon and the configured weapon slot, then draw it."
            );

            ConfigTargetSlot = Config.Bind(
                "Controls",
                "Swap Target Slot",
                TargetWeaponSlot.Secondary,
                "Which equipment weapon slot to swap with the Gun Pocket."
            );

            ConfigShowNotifications = Config.Bind(
                "Controls",
                "Show Swap Notifications",
                true,
                "Display an in-game toast notification when Gun Pocket is empty or a weapon is incompatible with the target slot."
            );

            ConfigSlotWidth = Config.Bind(
                "UI Layout",
                "Gun Pocket Width",
                320f,
                new ConfigDescription(
                    "Width (in pixels) of the Gun Pocket slot frame in the inventory UI.",
                    new AcceptableValueRange<float>(128f, 350f)
                )
            );

            _filterExtraGridsPatch = new GunPocketFilterExtraGridsPatch();
            _showPatch = new GunPocketShowPatch();
            _closePatch = new GunPocketClosePatch();
            _filterSpecialSlotsPatch = new GunPocketFilterSpecialSlotsPatch();
            _weaponDetailsPatch = new GunPocketWeaponDetailsPatch();
            _filterExtraGridsPatch.Enable();
            _showPatch.Enable();
            _closePatch.Enable();
            _filterSpecialSlotsPatch.Enable();
            _weaponDetailsPatch.Enable();

            if (AccessTools.TypeByName("UIFixes.MultiGrid") != null)
            {
                _uiFixesPatch = new UiFixesMultiGridCompatPatch();
                _uiFixesPatch.Enable();
            }

            _swapper = gameObject.AddComponent<GunPocketSwapper>();

            ConfigSlotWidth.SettingChanged += OnWidthSettingChanged;
            ConfigTargetSlot.SettingChanged += OnTargetSlotSettingChanged;

            LogSource.LogInfo("GunPocket v0.1.5 loaded!");
        }

        private void OnDestroy()
        {
            if (ConfigSlotWidth != null) ConfigSlotWidth.SettingChanged -= OnWidthSettingChanged;
            if (ConfigTargetSlot != null) ConfigTargetSlot.SettingChanged -= OnTargetSlotSettingChanged;

            _filterExtraGridsPatch?.Disable();
            _showPatch?.Disable();
            _closePatch?.Disable();
            _filterSpecialSlotsPatch?.Disable();
            _weaponDetailsPatch?.Disable();
            _uiFixesPatch?.Disable();

            if (_swapper != null)
            {
                Destroy(_swapper);
            }
        }

        internal static EquipmentSlot GetTargetEquipmentSlot()
        {
            return ConfigTargetSlot.Value switch
            {
                TargetWeaponSlot.Primary => EquipmentSlot.FirstPrimaryWeapon,
                TargetWeaponSlot.Holster => EquipmentSlot.Holster,
                _ => EquipmentSlot.SecondPrimaryWeapon
            };
        }

        private static void OnWidthSettingChanged(object sender, System.EventArgs e)
        {
            GunPocketShowPatch.RefreshAllActiveWidths();
        }

        private static void OnTargetSlotSettingChanged(object sender, System.EventArgs e)
        {
            GunPocketShowPatch.UpdateAllHeaders();
        }
    }
}
