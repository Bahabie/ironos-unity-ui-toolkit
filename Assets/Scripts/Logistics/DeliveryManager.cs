// =============================================================================
// DeliveryManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.6e — Event-Driven Logistics
// =============================================================================
//
// PURPOSE:
//   Singleton authority for physical workshop raw material deliveries.
//   Maintains a FIFO queue of CartItem structs purchased through the
//   IronOS Supplies App.
//
// ZERO-POLLING EVENT-DRIVEN CONTRACT:
//   • ZERO Update() polling. Cleanliness readiness is detected strictly by
//     subscribing to WorkshopManager.Instance.OnCleanlinessChanged.
//   • LAPSED LISTENER RULE (LAW 4):
//     Subscribes in OnEnable / Start, unsubscribes in OnDisable.
//   • When WorkshopManager reaches 100% cleanliness (IsWorkshopClean == true)
//     and the delivery queue is populated, physical prefabs are instantiated at
//     deliverySpawnPoint, the queue is cleared, and OnDeliveryCompleted is invoked.
//
// =============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using IronLegacy.Environment;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Singleton manager responsible for staging and executing physical raw-material
    /// deliveries in the workshop.
    /// </summary>
    public class DeliveryManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────
        public static DeliveryManager Instance { get; private set; }

        // ── Events ────────────────────────────────────────────────────────────

        /// <summary>
        /// Fired when an order is submitted to the delivery queue.
        /// DesktopPresenter listens to show the "Clean workshop" task notification.
        /// </summary>
        public static event Action OnOrderSubmitted;

        /// <summary>
        /// Fired when pending items are physically spawned in the workshop.
        /// DesktopPresenter listens to hide the task notification.
        /// </summary>
        public static event Action OnDeliveryCompleted;

        // ── Inspector ─────────────────────────────────────────────────────────

        [Header("Physical Prefabs")]
        [Tooltip("Prefab for physical Iron Plate workpiece.")]
        [SerializeField] private GameObject _ironPlatePrefab;

        [Tooltip("Prefab for physical Steel Plate workpiece.")]
        [SerializeField] private GameObject _steelPlatePrefab;

        [Header("Delivery Drop Point")]
        [Tooltip("Transform in the workshop where delivered plates will physically spawn.")]
        [SerializeField] private Transform _deliverySpawnPoint;

        // ── State ─────────────────────────────────────────────────────────────

        // Pre-allocated FIFO queue — zero per-frame garbage collection
        private readonly Queue<CartItem> _pendingDeliveryQueue = new Queue<CartItem>(32);
        private bool _isSubscribed;

        // ── Properties ────────────────────────────────────────────────────────

        /// <summary>Number of pending line items waiting for workshop cleanliness.</summary>
        public int PendingQueueCount => _pendingDeliveryQueue.Count;

        /// <summary>True if one or more delivery items are waiting to be spawned.</summary>
        public bool HasPendingDelivery => _pendingDeliveryQueue.Count > 0;

        /// <summary>Static convenience accessor for presenter initialization.</summary>
        public static bool HasPendingDeliveryStatic => Instance != null && Instance.HasPendingDelivery;

        public Transform DeliverySpawnPoint
        {
            get => _deliverySpawnPoint;
            set => _deliverySpawnPoint = value;
        }

        public GameObject IronPlatePrefab
        {
            get => _ironPlatePrefab;
            set => _ironPlatePrefab = value;
        }

        public GameObject SteelPlatePrefab
        {
            get => _steelPlatePrefab;
            set => _steelPlatePrefab = value;
        }

        // ── Unity Lifecycle ───────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[DeliveryManager] Duplicate instance detected — destroying newcomer.", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // Auto-locate spawn point if unassigned
            if (_deliverySpawnPoint == null)
            {
                var found = GameObject.Find("DeliverySpawnPoint");
                if (found != null) _deliverySpawnPoint = found.transform;
            }
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // Fallback in case WorkshopManager.Instance initialized after this OnEnable
            TrySubscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Unsubscribe();
                Instance = null;
            }
        }

        // ── Public Order Submission API ───────────────────────────────────────

        /// <summary>
        /// Submits a list of purchased cart items to the delivery queue.
        /// Fires <see cref="OnOrderSubmitted"/>.
        /// </summary>
        /// <param name="items">List of blittable <see cref="CartItem"/> structs.</param>
        public void SubmitOrder(List<CartItem> items)
        {
            if (items == null || items.Count == 0) return;

            for (int i = 0; i < items.Count; i++)
            {
                _pendingDeliveryQueue.Enqueue(items[i]);
            }

            Debug.Log(
                $"[DeliveryManager] Submitted {items.Count} items to delivery queue. " +
                $"Total queue depth: {_pendingDeliveryQueue.Count}");

            OnOrderSubmitted?.Invoke();

            // If workshop is ALREADY clean when order is placed, deliver immediately
            if (WorkshopManager.Instance != null && WorkshopManager.Instance.IsWorkshopClean)
            {
                ExecuteDelivery();
            }
        }

        /// <summary>
        /// Static convenience wrapper for submitting orders without direct instance caching.
        /// </summary>
        public static void SubmitOrderStatic(List<CartItem> items)
        {
            Instance?.SubmitOrder(items);
        }

        // ── Event Handler (Lapsed Listener Compliant) ──────────────────────────

        private void HandleCleanlinessChanged(int cleanlinessScore)
        {
            // Zero-Update: checked purely in response to WorkshopManager cleanliness change
            bool isClean = WorkshopManager.Instance != null && WorkshopManager.Instance.IsWorkshopClean;
            if (isClean && _pendingDeliveryQueue.Count > 0)
            {
                Debug.Log(
                    $"[DeliveryManager] Cleanliness threshold reached ({cleanlinessScore}) — " +
                    $"spawning {_pendingDeliveryQueue.Count} pending items.");

                ExecuteDelivery();
            }
        }

        // ── Physical Delivery Spawn ───────────────────────────────────────────

        private void ExecuteDelivery()
        {
            if (_pendingDeliveryQueue.Count == 0) return;

            Transform spawnPoint = GetSpawnTransform();
            Vector3 basePos = spawnPoint != null ? spawnPoint.position : new Vector3(0f, 0.5f, 2f);
            Quaternion baseRot = spawnPoint != null ? spawnPoint.rotation : Quaternion.identity;

            int spawnIndex = 0;

            while (_pendingDeliveryQueue.Count > 0)
            {
                CartItem item = _pendingDeliveryQueue.Dequeue();

                for (int q = 0; q < item.Quantity; q++)
                {
                    // Vertical offset and subtle horizontal jitter to stack neatly
                    Vector3 spawnPos = basePos + new Vector3(
                        UnityEngine.Random.Range(-0.06f, 0.06f),
                        0.05f + (spawnIndex * 0.08f),
                        UnityEngine.Random.Range(-0.06f, 0.06f));

                    SpawnPhysicalPlate(item.MaterialType, spawnPos, baseRot);
                    spawnIndex++;
                }
            }

            _pendingDeliveryQueue.Clear();

            Debug.Log($"[DeliveryManager] Physical delivery completed ({spawnIndex} workpieces spawned).");

            OnDeliveryCompleted?.Invoke();
        }

        private GameObject SpawnPhysicalPlate(MaterialType materialType, Vector3 position, Quaternion rotation)
        {
            GameObject prefab = materialType == MaterialType.Steel ? _steelPlatePrefab : _ironPlatePrefab;
            GameObject instance;

            if (prefab != null)
            {
                instance = Instantiate(prefab, position, rotation);
                var interactable = instance.GetComponent<RawMaterialInteractable>();
                if (interactable == null)
                {
                    interactable = instance.AddComponent<RawMaterialInteractable>();
                }
                interactable.MaterialType = materialType;
            }
            else
            {
                // Fallback procedural plate generation if no prefab asset assigned
                instance = CreateFallbackPlate(materialType, position, rotation);
            }

            return instance;
        }

        private GameObject CreateFallbackPlate(MaterialType materialType, Vector3 position, Quaternion rotation)
        {
            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = materialType == MaterialType.Steel ? "SteelPlate_Physical" : "IronPlate_Physical";
            plate.transform.position   = position;
            plate.transform.rotation   = rotation;
            plate.transform.localScale = new Vector3(0.45f, 0.04f, 0.45f);

            var rb = plate.GetComponent<Rigidbody>();
            if (rb == null) rb = plate.AddComponent<Rigidbody>();

            var interactable = plate.AddComponent<RawMaterialInteractable>();
            interactable.MaterialType = materialType;

            return plate;
        }

        private Transform GetSpawnTransform()
        {
            if (_deliverySpawnPoint != null) return _deliverySpawnPoint;

            var found = GameObject.Find("DeliverySpawnPoint");
            if (found != null)
            {
                _deliverySpawnPoint = found.transform;
                return _deliverySpawnPoint;
            }

            return transform;
        }

        // ── Subscription Management ───────────────────────────────────────────

        private void TrySubscribe()
        {
            if (_isSubscribed) return;

            if (WorkshopManager.Instance != null)
            {
                WorkshopManager.Instance.OnCleanlinessChanged += HandleCleanlinessChanged;
                _isSubscribed = true;
            }
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed) return;

            if (WorkshopManager.Instance != null)
            {
                WorkshopManager.Instance.OnCleanlinessChanged -= HandleCleanlinessChanged;
            }
            _isSubscribed = false;
        }
    }
}
