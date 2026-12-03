// =============================================================================
// OrderSO.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — PC Terminal & Order System
// =============================================================================
//
// PURPOSE:
//   ScriptableObject that represents a single manufacturing order shown on the
//   PC terminal. Combines the target item with a required quantity and a cash
//   reward, keeping all data immutable at the asset level.
//
// ZERO-GC RULE:
//   Compare fulfilled orders by ItemSO.ItemHash (int), never by name string.
//
// =============================================================================

using UnityEngine;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Data asset describing a single customer order.
    /// Create via: Assets ▶ Create ▶ Iron Legacy ▶ Order
    /// </summary>
    [CreateAssetMenu(fileName = "NewOrder", menuName = "Iron Legacy/Order")]
    public class OrderSO : ScriptableObject
    {
        // ── Order Data ───────────────────────────────────────────────────────

        [Tooltip("Unique string identifier for this order (e.g. 'ORD_001_NAILS'). " +
                 "Used as a dictionary key in OrderManager for O(1) lookups. " +
                 "Must be unique across all OrderSO assets.")]
        public string OrderID;

        [Tooltip("The item the player must manufacture to fulfil this order.")]
        public ItemSO Item;

        [Tooltip("Number of units the player must deliver.")]
        [Min(1)]
        public int RequiredQuantity = 1;

        [Tooltip("Simulation tick deadline. Order expires if not fulfilled before this tick. " +
                 "Ties to SimulationManager's tick counter. Set to 0 for no deadline.")]
        [Min(0)]
        public int DeadlineTicks;

        [Tooltip("Cash reward (in game currency) granted on successful delivery.")]
        [Min(0)]
        public int RewardMoney;

        // ── Convenience Properties ───────────────────────────────────────────

        /// <summary>
        /// Shortcut to the target item's zero-allocation hash ID.
        /// Callers should compare using this instead of <c>Item.ItemName</c>.
        /// </summary>
        public int ItemHash => Item != null ? Item.ItemHash : 0;

        /// <summary>
        /// Returns a brief human-readable summary for editor / debug logs.
        /// NOT to be used in hot paths — only in editor or initialisation code.
        /// </summary>
        public override string ToString()
        {
            string itemName = Item != null ? Item.ItemName : "NULL";
            return $"Order[{itemName} x{RequiredQuantity} = ${RewardMoney}]";
        }
    }
}
