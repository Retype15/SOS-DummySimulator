
// Copyright (c) 2026 Retype15
// This file is licensed under the GNU GPLv3.
// See the LICENSE file in the project root for details.

#pragma warning disable IDE0130
#pragma warning disable IDE0290

using Barotrauma;

namespace DummySimulator
{

    #region Extensions

    internal static class PrefabExt
    {
        public static string Name(this Prefab prefab)
        {
            return prefab switch
            {
                ItemPrefab item => item.Name.ToString(),
                AfflictionPrefab affliction => affliction.Name.ToString(),
                _ => prefab.Identifier.ToString()
            };
        }
        public static Sprite? Icon(this Prefab? prefab)
        {
            return prefab switch
            {
                ItemPrefab item => item.InventoryIcon ?? item.sprite,
                AfflictionPrefab affliction => affliction.Icon,
                _ => null
            };
        }
    }

    #endregion

    #region Helpers

    internal static class Helper
    {
        internal static void RemoveInventories(Character character)
                    => RemoveInventories(character.Inventory);

        internal static void RemoveInventories(Inventory inventory)
            => RemoveInventories(inventory.AllItems);

        internal static void RemoveInventories(IEnumerable<Item>? items)
        {
            foreach (Item item in items?.ToList() ?? [])
                RemoveItem(item);
        }

        internal static void RemoveItem(Item? item)
        {
            if (item is null || item.Removed || Entity.Spawner?.IsInRemoveQueue(item) is true) return;

            if (item.OwnInventory is { } inventory)
                RemoveInventories(inventory);

            item.Remove();
        }
    }

    #endregion

}