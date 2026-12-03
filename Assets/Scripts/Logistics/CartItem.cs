// =============================================================================
// CartItem.cs
// Iron Legacy: Industrial Rise
// Phase 3.6e — Event-Driven Logistics
// =============================================================================

using System;
using UnityEngine;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Blittable value-type representation of an item submitted for physical workshop delivery.
    /// Carries item identity, material type, quantity, and cost snapshot with zero GC overhead.
    /// </summary>
    [Serializable]
    public readonly struct CartItem
    {
        /// <summary>Deterministic hash ID of the item asset.</summary>
        public readonly int ItemHash;

        /// <summary>Material density specification (Iron vs Steel).</summary>
        public readonly MaterialType MaterialType;

        /// <summary>Number of physical units ordered.</summary>
        public readonly int Quantity;

        /// <summary>Unit price in game currency at the time of purchase.</summary>
        public readonly int UnitPrice;

        /// <summary>Total cost for this line item (Quantity × UnitPrice).</summary>
        public int TotalCost => Quantity * UnitPrice;

        public CartItem(int itemHash, MaterialType materialType, int quantity, int unitPrice = 0)
        {
            ItemHash     = itemHash;
            MaterialType = materialType;
            Quantity     = quantity > 0 ? quantity : 1;
            UnitPrice    = unitPrice >= 0 ? unitPrice : 0;
        }

        public CartItem(MaterialType materialType, int quantity, int unitPrice = 0)
        {
            ItemHash     = materialType == MaterialType.Steel
                ? Animator.StringToHash("Steel Plate")
                : Animator.StringToHash("Iron Plate");
            MaterialType = materialType;
            Quantity     = quantity > 0 ? quantity : 1;
            UnitPrice    = unitPrice >= 0 ? unitPrice : 0;
        }
    }
}
