using System.Linq;
using System.Threading.Tasks;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using UnityEngine;

namespace Meowcat.GunPocket.Components
{
    public class GunPocketSwapper : MonoBehaviour
    {
        private const int EquipTimeoutMs = 5000;

        private bool _isSwapping;
        private float _nextAllowedSwapTime;

        private void Update()
        {
            if (_isSwapping || Time.unscaledTime < _nextAllowedSwapTime) return;
            if (!IsShortcutPressed(Plugin.ConfigSwapHotkey.Value)) return;

            // Ignore hotkey while inventory screen is open
            if (CommonUI.Instantiated && CommonUI.Instance.InventoryScreen != null &&
                CommonUI.Instance.InventoryScreen.gameObject.activeInHierarchy)
            {
                return;
            }

            if (!Singleton<GameWorld>.Instantiated) return;
            Player player = Singleton<GameWorld>.Instance.MainPlayer;
            if (player == null || player is HideoutPlayer || !player.HealthController.IsAlive) return;

            _ = ExecuteSwapAsync(player);
        }

        private async Task ExecuteSwapAsync(Player player)
        {
            _isSwapping = true;
            _nextAllowedSwapTime = Time.unscaledTime + 0.6f;

            try
            {
                if (player.HandsController is Player.FirearmController fc && fc.IsInInteractionStrictCheck())
                {
                    Plugin.LogSource.LogInfo("GunPocket swap skipped: FirearmController busy.");
                    return;
                }

                InventoryController invController = player.InventoryController;
                InventoryEquipment equipment = invController?.Inventory?.Equipment;
                if (equipment == null) return;

                if (equipment.GetSlot(EquipmentSlot.Pockets)?.ContainedItem is not CompoundItem pocketsItem)
                    return;

                Slot gunPocketSlot = pocketsItem.Slots?.FirstOrDefault(s => s != null && s.ID == Plugin.GunPocketSlotId);
                if (gunPocketSlot == null)
                {
                    Plugin.LogSource.LogWarning("Gun Pocket slot not found (check server mod).");
                    return;
                }

                EquipmentSlot targetSlotEnum = Plugin.GetTargetEquipmentSlot();
                Slot targetSlot = equipment.GetSlot(targetSlotEnum);
                if (targetSlot == null) return;

                Item pocketItem = gunPocketSlot.ContainedItem;
                Item targetItem = targetSlot.ContainedItem;

                if (pocketItem == null && targetItem == null)
                {
                    Plugin.LogSource.LogInfo("GunPocket swap skipped: both slots empty.");
                    return;
                }

                // If currently holding targetItem, holster to empty hands first so TryRunNetworkTransaction never deadlocks on held item
                if (targetItem != null && player.HandsController?.Item == targetItem)
                {
                    bool holstered = await HolsterToEmptyHandsAsync(player);
                    if (!holstered)
                    {
                        Plugin.LogSource.LogInfo("GunPocket swap aborted: failed to holster held weapon.");
                        return;
                    }
                }

                // Case 1: Gun Pocket has a weapon, target slot is empty -> Move into target slot & equip
                if (pocketItem != null && targetItem == null)
                {
                    if (!targetSlot.CanAccept(pocketItem))
                    {
                        Plugin.LogSource.LogWarning($"{pocketItem.ShortName.Localized()} cannot fit in {targetSlotEnum}.");
                        return;
                    }

                    var moveOp = ItemManipulator.Move(pocketItem, targetSlot.CreateItemAddress(), invController, simulate: true);
                    if (moveOp.Failed)
                    {
                        Plugin.LogSource.LogWarning(moveOp.Error?.ToString() ?? "Failed to move weapon from Gun Pocket.");
                        return;
                    }

                    var result = await invController.TryRunNetworkTransaction(moveOp);
                    if (!result.Succeed)
                    {
                        Plugin.LogSource.LogWarning($"Move transaction failed: {result.Error}");
                        return;
                    }

                    if (pocketItem is Weapon weaponToEquip)
                    {
                        await ProceedItemAsync(player, weaponToEquip);
                    }
                    return;
                }

                // Case 2: Gun Pocket is empty, target slot has a weapon -> Stow current weapon into Gun Pocket
                if (pocketItem == null && targetItem != null)
                {
                    if (!gunPocketSlot.CanAccept(targetItem))
                    {
                        Plugin.LogSource.LogWarning($"{targetItem.ShortName.Localized()} cannot go into Gun Pocket.");
                        return;
                    }

                    var stowOp = ItemManipulator.Move(targetItem, gunPocketSlot.CreateItemAddress(), invController, simulate: true);
                    if (stowOp.Failed)
                    {
                        Plugin.LogSource.LogWarning(stowOp.Error?.ToString() ?? "Failed to stow weapon in Gun Pocket.");
                        return;
                    }

                    var result = await invController.TryRunNetworkTransaction(stowOp);
                    if (!result.Succeed)
                    {
                        Plugin.LogSource.LogWarning($"Stow transaction failed: {result.Error}");
                    }
                    return;
                }

                // Case 3: Both slots occupied -> Atomic Swap + draw incoming weapon
                if (!targetSlot.CanAccept(pocketItem) || !gunPocketSlot.CanAccept(targetItem))
                {
                    Plugin.LogSource.LogWarning("Weapons are incompatible with target slots.");
                    return;
                }

                var swapOp = ItemManipulator.Swap(
                    pocketItem,
                    targetSlot.CreateItemAddress(),
                    targetItem,
                    gunPocketSlot.CreateItemAddress(),
                    invController,
                    simulate: true
                );

                if (swapOp.Failed)
                {
                    Plugin.LogSource.LogWarning(swapOp.Error?.ToString() ?? "Failed to swap Gun Pocket weapon.");
                    return;
                }

                float canExecDeadline = Time.unscaledTime + (EquipTimeoutMs / 1000f);
                while (!swapOp.Value.CanExecute(invController) && Time.unscaledTime < canExecDeadline)
                {
                    await Task.Yield();
                }

                var swapResult = await invController.TryRunNetworkTransaction(swapOp);
                if (!swapResult.Succeed)
                {
                    Plugin.LogSource.LogWarning($"Swap transaction failed: {swapResult.Error}");
                    return;
                }

                if (pocketItem is Weapon swappedWeapon)
                {
                    await ProceedItemAsync(player, swappedWeapon);
                }
            }
            finally
            {
                _isSwapping = false;
            }
        }

        private static bool IsShortcutPressed(KeyboardShortcut shortcut)
        {
            if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey))
                return false;

            if (!shortcut.Modifiers.All(Input.GetKey))
                return false;

            bool ctrlDown = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altDown = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shiftDown = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            bool wantCtrl = shortcut.Modifiers.Contains(KeyCode.LeftControl) || shortcut.Modifiers.Contains(KeyCode.RightControl);
            bool wantAlt = shortcut.Modifiers.Contains(KeyCode.LeftAlt) || shortcut.Modifiers.Contains(KeyCode.RightAlt);
            bool wantShift = shortcut.Modifiers.Contains(KeyCode.LeftShift) || shortcut.Modifiers.Contains(KeyCode.RightShift);

            return ctrlDown == wantCtrl && altDown == wantAlt && shiftDown == wantShift;
        }

        private static async Task<bool> HolsterToEmptyHandsAsync(Player player)
        {
            if (player == null) return false;
            var tcs = new TaskCompletionSource<bool>();
            player.SetEmptyHands(result =>
            {
                tcs.TrySetResult(result.Succeed);
            });

            Task completed = await Task.WhenAny(tcs.Task, Task.Delay(EquipTimeoutMs));
            return completed == tcs.Task && tcs.Task.Result;
        }

        private static async Task ProceedItemAsync(Player player, Item item)
        {
            if (player == null || item == null) return;
            if (player.HandsController?.Item == item) return;

            var tcs = new TaskCompletionSource<bool>();
            player.TryProceed(item, result =>
            {
                tcs.TrySetResult(result.Succeed);
            }, true);

            await Task.WhenAny(tcs.Task, Task.Delay(EquipTimeoutMs));
        }
    }
}
