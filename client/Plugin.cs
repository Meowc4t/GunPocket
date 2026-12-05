using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT.InventoryLogic;
using Meowcat.GunPocket.Components;
using Meowcat.GunPocket.Patches;
using UnityEngine;

namespace Meowcat.GunPocket
{
    public enum TargetWeaponSlot
    {
        Primary,
        Secondary,
        Holster
    }

    [BepInPlugin("com.meowcat.gunpocket", "GunPocket", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        public const string GunPocketSlotId = "GunPocket";

        internal static ManualLogSource LogSource;
        internal static ConfigEntry<KeyboardShortcut> ConfigSwapHotkey;
        internal static ConfigEntry<TargetWeaponSlot> ConfigTargetSlot;
        internal static ConfigEntry<float> ConfigSlotWidth;
        internal static ConfigEntry<float> ConfigSlotBottomPadding;

        private GunPocketShowPatch _showPatch;
        private GunPocketClosePatch _closePatch;
        private GunPocketFilterSpecialSlotsPatch _filterSpecialSlotsPatch;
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

            ConfigSlotWidth = Config.Bind(
                "UI Layout",
                "Gun Pocket Width",
                320f,
                new ConfigDescription(
                    "Width (in pixels) of the Gun Pocket slot frame in the inventory UI.",
                    new AcceptableValueRange<float>(128f, 512f)
                )
            );

            ConfigSlotBottomPadding = Config.Bind(
                "UI Layout",
                "Bottom Spacing",
                10f,
                new ConfigDescription(
                    "Extra vertical height/spacing (in pixels) below the Gun Pocket slot frame.",
                    new AcceptableValueRange<float>(-10f, 40f)
                )
            );

            _showPatch = new GunPocketShowPatch();
            _closePatch = new GunPocketClosePatch();
            _filterSpecialSlotsPatch = new GunPocketFilterSpecialSlotsPatch();

            _showPatch.Enable();
            _closePatch.Enable();
            _filterSpecialSlotsPatch.Enable();

            _swapper = gameObject.AddComponent<GunPocketSwapper>();

            LogSource.LogInfo("GunPocket 1.0.0 loaded!");
        }

        private void OnDestroy()
        {
            _showPatch?.Disable();
            _closePatch?.Disable();
            _filterSpecialSlotsPatch?.Disable();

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
    }
}
