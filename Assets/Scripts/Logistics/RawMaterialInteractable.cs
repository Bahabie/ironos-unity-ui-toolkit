// =============================================================================
// RawMaterialInteractable.cs
// Iron Legacy: Industrial Rise
// Phase 3.6e — Event-Driven Logistics
// =============================================================================
//
// PURPOSE:
//   Pickupable raw-material workpiece component placed on physical plate prefabs
//   (Iron Plate, Steel Plate) delivered to the workshop floor.
//
// INTERACTION & PHYSICS:
//   • Implements IInteractable with IsPickupable = true so PlayerInteractor can
//     grab, carry, and drop the plate.
//   • Dynamically configures Rigidbody mass based on MaterialType to reflect
//     real material density:
//       - Iron Plate  = 15 kg
//       - Steel Plate = 25 kg
//
// ZERO-GC / NO-POLLING DESIGN:
//   • No MonoBehaviour.Update() polling.
//   • Mass is configured in Awake() and OnValidate().
//
// =============================================================================

using System;
using UnityEngine;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Type of raw material plate available for delivery and manufacturing.
    /// </summary>
    public enum MaterialType : byte
    {
        Iron = 0,
        Steel = 1
    }

    /// <summary>
    /// Backward-compatibility alias for <see cref="MaterialType"/>.
    /// </summary>
    public enum RawMaterialType : byte
    {
        Iron = 0,
        Steel = 1
    }

    /// <summary>
    /// World-space interactable raw material plate.
    /// Can be picked up and carried to manual machines or conveyor belts.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class RawMaterialInteractable : MonoBehaviour, IInteractable
    {
        // ── Constants ─────────────────────────────────────────────────────────
        public const float k_IronMass  = 15f;
        public const float k_SteelMass = 25f;

        // ── Inspector ─────────────────────────────────────────────────────────
        [Header("Material Specification")]
        [Tooltip("The material type of this plate (Iron vs Steel).")]
        [SerializeField] private MaterialType _materialType = MaterialType.Iron;

        [Tooltip("Cached Rigidbody reference.")]
        [SerializeField] private Rigidbody _rigidbody;

        // ── Properties ────────────────────────────────────────────────────────

        /// <summary>
        /// Material specification for this plate.
        /// Setting this automatically re-evaluates the Rigidbody mass.
        /// </summary>
        public MaterialType MaterialType
        {
            get => _materialType;
            set
            {
                _materialType = value;
                ApplyMass();
            }
        }

        /// <summary>
        /// Expected physical mass (in kg) corresponding to the material's density.
        /// </summary>
        public float Mass => _materialType == MaterialType.Steel ? k_SteelMass : k_IronMass;

        // ── IInteractable Implementation ──────────────────────────────────────

        private const string k_PromptSteel = "[ E ]  Pick Up Steel Plate";
        private const string k_PromptIron  = "[ E ]  Pick Up Iron Plate";

        /// <inheritdoc/>
        public bool IsPickupable => true;

        /// <inheritdoc/>
        public string GetInteractionPrompt()
        {
            return _materialType == MaterialType.Steel ? k_PromptSteel : k_PromptIron;
        }

        /// <inheritdoc/>
        public void OnInteract()
        {
            Debug.Log($"[RawMaterialInteractable] {_materialType} plate picked up.");
        }

        /// <inheritdoc/>
        public void OnHold()
        {
            // Reserved for carry physics / weight sway
        }

        /// <inheritdoc/>
        public void OnDrop()
        {
            Debug.Log($"[RawMaterialInteractable] {_materialType} plate dropped.");
        }

        // ── Unity Lifecycle ───────────────────────────────────────────────────

        private void Awake()
        {
            EnsureRigidbody();
            ApplyMass();
        }

        private void OnValidate()
        {
            EnsureRigidbody();
            ApplyMass();
        }

        // ── Private Helpers ───────────────────────────────────────────────────

        private void EnsureRigidbody()
        {
            if (_rigidbody == null)
            {
                _rigidbody = GetComponent<Rigidbody>();
            }
        }

        private void ApplyMass()
        {
            if (_rigidbody != null)
            {
                _rigidbody.mass = Mass;
            }
        }
    }
}
