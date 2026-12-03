// =============================================================================
// OrderManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — PC Terminal & Order System
// =============================================================================
//
// PURPOSE:
//   Central authority for the active manufacturing order and the player's
//   in-game economy. Singleton so that delivery zones, conveyor endpoints,
//   and UI components can reach it without scene-wired Inspector references.
//
// STATE MACHINE (simplified):
//   No active order  ──AcceptOrder()──▶  Order active
//   Order active     ──DeliverItem() ──▶  FulfilledQuantity increments
//   Fulfilled >= Required              ──▶  RewardMoney added, OnOrderCompleted fired,
//                                           active order cleared → No active order
//
// ZERO-GC DELIVERY CHECK:
//   DeliverItem() compares deliveredItemHash (int) against ActiveOrder.ItemHash (int).
//   No string allocation; no GetComponent on hot path.
//
// =============================================================================

using System;
using UnityEngine;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Singleton MonoBehaviour that tracks the active <see cref="OrderSO"/>,
    /// counts delivered items, and manages the player's cash balance.
    /// </summary>
    public class OrderManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────

        /// <summary>
        /// Scene-global access point. Null before the first scene containing
        /// an OrderManager is loaded.
        /// </summary>
        public static OrderManager Instance { get; private set; }

        // ── Economy State ─────────────────────────────────────────────────────

        /// <summary>The order the player has agreed to fulfil. Null when idle.</summary>
        public OrderSO ActiveOrder { get; private set; }

        /// <summary>
        /// Number of qualifying items delivered toward the active order.
        /// Reset to 0 each time <see cref="AcceptOrder"/> is called.
        /// </summary>
        public int FulfilledQuantity { get; private set; }

        /// <summary>
        /// Player's current cash balance. Incremented by
        /// <see cref="OrderSO.RewardMoney"/> on successful order completion.
        /// </summary>
        public int CurrentMoney { get; private set; }

        // ── Blueprint-to-Order Pipeline State ─────────────────────────────────
        private readonly bool[] _unlockedBlueprintTiers = new bool[6] { true, false, false, false, false, false };
        private OrderSO[] _tierOrderTemplates;
        private readonly OrderSO[] _availableOrders = new OrderSO[6];

        /// <summary>
        /// Active requisition contract pool populated as blueprints are unlocked.
        /// </summary>
        public OrderSO[] AvailableOrders => _availableOrders;

        // ── Events ────────────────────────────────────────────────────────────

        /// <summary>
        /// Fired when the player accepts a new order via
        /// <see cref="AcceptOrder"/>. Carries the newly accepted order as payload
        /// so UI components can refresh without polling.
        /// </summary>
        public event Action<OrderSO> OnOrderAccepted;

        /// <summary>
        /// Fired when <see cref="FulfilledQuantity"/> reaches
        /// <see cref="OrderSO.RequiredQuantity"/>. Subscribers (HUD, VFX,
        /// audio triggers) react here; the order and reward are already applied
        /// before this fires.
        /// </summary>
        public event Action OnOrderCompleted;

        /// <summary>
        /// Fired whenever <see cref="FulfilledQuantity"/> changes, carrying the
        /// new count. Allows progress bar UIs to update without polling.
        /// </summary>
        public event Action<int> OnFulfilledQuantityChanged;

        /// <summary>
        /// Fired whenever <see cref="CurrentMoney"/> changes, carrying the new
        /// total. Economy HUD subscribes here.
        /// </summary>
        public event Action<int> OnMoneyChanged;

        /// <summary>
        /// Fired when a manufacturing blueprint tier is unlocked in MANAGEMENT.app.
        /// Payload: the 0-indexed tier category unlocked.
        /// </summary>
        public event Action<int> OnBlueprintTierUnlocked;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            // Standard Unity Singleton: destroy any duplicate that loads after
            // the first instance (e.g., if the scene is reloaded additively).
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning(
                    "[OrderManager] Duplicate instance detected — destroying the " +
                    "newcomer. Ensure only one OrderManager exists per scene.", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _unlockedBlueprintTiers[0] = true;
            InitializeOrderPool();
        }

        private void OnDestroy()
        {
            // Clear the singleton reference if THIS instance is the registered one,
            // so a newly loaded scene can register a fresh instance cleanly.
            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ── Public API: Blueprint Tier Unlocking ──────────────────────────────

        /// <summary>
        /// Unlocks the specified blueprint tier, populates the order generation pool with
        /// corresponding requisition contracts, and fires <see cref="OnBlueprintTierUnlocked"/>.
        /// </summary>
        /// <param name="tierIndex">0-indexed blueprint tier (0 = Basic Fasteners to 5 = Aerospace Alloy).</param>
        public void UnlockBlueprintTier(int tierIndex)
        {
            if (tierIndex < 0 || tierIndex >= _unlockedBlueprintTiers.Length) return;

            InitializeOrderPool();
            _unlockedBlueprintTiers[tierIndex] = true;

            if (_tierOrderTemplates != null && tierIndex < _tierOrderTemplates.Length)
            {
                _availableOrders[tierIndex] = _tierOrderTemplates[tierIndex];
            }

            // If idle, automatically activate newly unlocked product contract
            if (ActiveOrder == null && _tierOrderTemplates != null && tierIndex < _tierOrderTemplates.Length)
            {
                AcceptOrder(_tierOrderTemplates[tierIndex]);
            }

            Debug.Log($"[OrderManager] Blueprint tier {tierIndex} unlocked. ActiveOrder: {ActiveOrder}");
            OnBlueprintTierUnlocked?.Invoke(tierIndex);
        }

        /// <summary>
        /// Backwards-compatible alias for <see cref="UnlockBlueprintTier"/>.
        /// </summary>
        public void UnlockBlueprint(int tierIndex) => UnlockBlueprintTier(tierIndex);

        /// <summary>
        /// Checks whether the specified blueprint tier is unlocked.
        /// </summary>
        public bool IsBlueprintUnlocked(int tierIndex)
        {
            if (tierIndex < 0 || tierIndex >= _unlockedBlueprintTiers.Length) return false;
            return _unlockedBlueprintTiers[tierIndex];
        }

        private void InitializeOrderPool()
        {
            _unlockedBlueprintTiers[0] = true;

            if (_tierOrderTemplates != null) return;
            _tierOrderTemplates = new OrderSO[6];

            _tierOrderTemplates[0] = CreateOrderTemplate("ORD_001_BASIC_FASTENERS", "0.4mm Wire Finishing Nails", 50, 450, 0);
            _tierOrderTemplates[1] = CreateOrderTemplate("ORD_002_FRAMING_NAILS", "1.2mm Construction Framing Nails", 75, 1250, 0);
            _tierOrderTemplates[2] = CreateOrderTemplate("ORD_003_PRECISION_PINS", "M3 Precision Machine Pins", 100, 2400, 0);
            _tierOrderTemplates[3] = CreateOrderTemplate("ORD_004_GALVANIZED_LINE", "Hot-Dip Galvanized Roofing Nails", 150, 5500, 0);
            _tierOrderTemplates[4] = CreateOrderTemplate("ORD_005_RAIL_SPIKES", "8.0mm Heavy Industrial Rail Spikes", 200, 8200, 0);
            _tierOrderTemplates[5] = CreateOrderTemplate("ORD_006_AEROSPACE_ALLOY", "Grade-5 Titanium Dowel Pins", 250, 15000, 0);

            _availableOrders[0] = _tierOrderTemplates[0];
        }

        private static OrderSO CreateOrderTemplate(string orderId, string itemName, int quantity, int reward, int deadlineTicks)
        {
            var item = ScriptableObject.CreateInstance<ItemSO>();
            item.name = itemName;
            item.ItemName = itemName;
            item.ItemHash = Animator.StringToHash(itemName);
            item.BaseValue = reward / Mathf.Max(1, quantity);
            item.Description = $"Commercial customer requisition for {itemName}.";

            var order = ScriptableObject.CreateInstance<OrderSO>();
            order.name = orderId;
            order.OrderID = orderId;
            order.Item = item;
            order.RequiredQuantity = quantity;
            order.RewardMoney = reward;
            order.DeadlineTicks = deadlineTicks;
            return order;
        }

        // ── Public API: Order Lifecycle ───────────────────────────────────────

        /// <summary>
        /// Sets <paramref name="order"/> as the active order, resets the
        /// fulfilled counter, and fires <see cref="OnOrderAccepted"/>.
        /// </summary>
        /// <param name="order">
        /// The order to begin tracking. Must not be null and must have a valid
        /// <see cref="OrderSO.Item"/> reference.
        /// </param>
        public void AcceptOrder(OrderSO order)
        {
            if (order == null)
            {
                Debug.LogWarning("[OrderManager] AcceptOrder() received a null order — ignored.");
                return;
            }

            if (order.Item == null)
            {
                Debug.LogWarning(
                    $"[OrderManager] AcceptOrder() — order '{order.name}' has no Item assigned — ignored.");
                return;
            }

            ActiveOrder       = order;
            FulfilledQuantity = 0;

            Debug.Log(
                $"[OrderManager] Order accepted: {order} (ItemHash={order.ItemHash})");

            OnOrderAccepted?.Invoke(order);
        }

        // ── Public API: Item Delivery ─────────────────────────────────────────

        /// <summary>
        /// Call this when a manufactured item reaches the delivery zone.
        /// Performs a Zero-GC int-hash comparison to verify the item matches
        /// the active order, increments the fulfilled count, and completes
        /// the order automatically when the required quantity is reached.
        /// </summary>
        /// <param name="deliveredItemHash">
        /// The <see cref="ItemSO.ItemHash"/> of the delivered item.
        /// Obtained at production time — never derived from a string at runtime.
        /// </param>
        /// <param name="amount">
        /// Number of units being delivered in this batch. Defaults to 1.
        /// </param>
        public void DeliverItem(int deliveredItemHash, int amount = 1)
        {
            // Guard: no active order to fulfil.
            if (ActiveOrder == null)
            {
                Debug.LogWarning(
                    "[OrderManager] DeliverItem() called but no active order exists — ignored.");
                return;
            }

            // Zero-GC identity check: int == int, no string allocation.
            if (deliveredItemHash != ActiveOrder.ItemHash)
            {
                // Item does not match the active order — silently discard.
                // This is expected behaviour when the player produces surplus items.
                return;
            }

            // Clamp amount so a buggy caller cannot over-fill the order.
            int remaining = ActiveOrder.RequiredQuantity - FulfilledQuantity;
            int accepted  = Mathf.Clamp(amount, 0, remaining);

            FulfilledQuantity += accepted;

            Debug.Log(
                $"[OrderManager] Delivered {accepted} unit(s) of ItemHash={deliveredItemHash}. " +
                $"Progress: {FulfilledQuantity}/{ActiveOrder.RequiredQuantity}");

            OnFulfilledQuantityChanged?.Invoke(FulfilledQuantity);

            // Check for order completion.
            if (FulfilledQuantity >= ActiveOrder.RequiredQuantity)
            {
                CompleteActiveOrder();
            }
        }

        // ── Private: Order Completion ─────────────────────────────────────────

        /// <summary>
        /// Applies the reward, fires <see cref="OnOrderCompleted"/>, and
        /// clears the active order. Called internally by <see cref="DeliverItem"/>
        /// when the required quantity is met.
        /// </summary>
        private void CompleteActiveOrder()
        {
            int reward = ActiveOrder.RewardMoney;
            CurrentMoney += reward;

            if (IronLegacy.Economy.EconomyManager.Instance != null)
            {
                IronLegacy.Economy.EconomyManager.Instance.Earn(reward, "Order: " + ActiveOrder.OrderID);
            }

            Debug.Log(
                $"[OrderManager] Order COMPLETED — earned ${reward}. " +
                $"Total balance: ${CurrentMoney}");

            // Fire completion before clearing so subscribers can still read ActiveOrder.
            OnOrderCompleted?.Invoke();
            OnMoneyChanged?.Invoke(CurrentMoney);

            // Clear order state — the manager is now idle.
            ActiveOrder       = null;
            FulfilledQuantity = 0;
        }
    }
}
