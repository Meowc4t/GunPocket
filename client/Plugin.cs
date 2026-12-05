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

        private GunPocketShowPatch _showPatch;
        private GunPocketClosePatch _closePatch;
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

            _showPatch = new GunPocketShowPatch();
            _closePatch = new GunPocketClosePatch();

            _showPatch.Enable();
            _closePatch.Enable();

            _swapper = gameObject.AddComponent<GunPocketSwapper>();

            LogSource.LogInfo("GunPocket 1.0.0 loaded!");
        }

        private void OnDestroy()
        {
            _showPatch?.Disable();
            _closePatch?.Disable();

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
