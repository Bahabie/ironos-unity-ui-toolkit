// =============================================================================
// MachineUI.cs
// Iron Legacy: Industrial Rise
// Stage 3.1 — Physical Machines & Interaction UI
// =============================================================================
//
// PURPOSE:
//   Event-driven UI panel for a factory machine. Subscribes to
//   BaseMachineCore.OnStateChanged and updates the UI ONLY when state
//   changes — never polling in Update().
//
// ZERO-ALLOCATION UI TEXT:
//   State names are pre-cached as const strings. Progress display uses
//   TextMeshProUGUI.SetText(string, float) with its built-in zero-alloc
//   float formatting, avoiding string.Format / concatenation entirely.
//
// LAPSED LISTENER RULE:
//   All event subscriptions happen in OnEnable, all unsubscriptions in
//   OnDisable. Uses the double-subscription guard (remove-then-add)
//   identical to MachineVisuals.cs.
//
// =============================================================================

using UnityEngine;
using UnityEngine.UI;
using TMPro;
using IronLegacy.Simulation;

namespace IronLegacy.Visuals
{
    /// <summary>
    /// Event-driven UI component that displays a machine's current state,
    /// processing progress, and recipe name. Subscribes to
    /// <see cref="BaseMachineCore.OnStateChanged"/> using the Lapsed Listener
    /// safe pattern (OnEnable/OnDisable symmetry).
    /// </summary>
    public class MachineUI : MonoBehaviour
    {
        // ── INSPECTOR-EXPOSED UI ELEMENTS ─────────────────────────────────

        [Header("UI References")]
        [Tooltip("Text label showing the machine's current state (Idle/Working/Blocked).")]
        [SerializeField] private TextMeshProUGUI _stateText;

        [Tooltip("Text label showing the machine's recipe name.")]
        [SerializeField] private TextMeshProUGUI _recipeText;

        [Tooltip("Fill image for the progress bar (Image.fillAmount driven).")]
        [SerializeField] private Image _progressFill;

        [Tooltip("Root GameObject of the entire UI panel. Toggled on/off by MachineInteractable.")]
        [SerializeField] private GameObject _panelRoot;

        // ── PRE-CACHED STATE STRINGS ──────────────────────────────────────
        // Avoids ALL runtime string allocation in the event handler.
        // MachineState has exactly 3 values; we cache all of them.

        private const string k_StateIdle    = "Idle";
        private const string k_StateWorking = "Working";
        private const string k_StateBlocked = "Blocked";
        private const string k_StateUnknown = "Unknown";

        // ── SIMULATION CORE REFERENCE ─────────────────────────────────────

        private BaseMachineCore _machineCore;
        private bool _isCoreAssigned;

        // ── CACHED RECIPE DATA ────────────────────────────────────────────
        // Total processing ticks for the active recipe, cached at
        // Initialize() time. Used to compute progress fill (0..1).
        private int _totalProcessingTicks;

        // ── PUBLIC API: Initialize ────────────────────────────────────────

        /// <summary>
        /// Injects the simulation logic core. Must be called before the
        /// GameObject is enabled, or manually triggers subscription if
        /// already active. Same pattern as <see cref="MachineVisuals.Initialize"/>.
        /// </summary>
        public void Initialize(BaseMachineCore core)
        {
            if (core == null)
            {
                Debug.LogError(
                    "[MachineUI] Initialize() received a null BaseMachineCore.", this);
                return;
            }

            _machineCore = core;
            _isCoreAssigned = true;

            // Cache the total ticks for progress calculation.
            if (core.ActiveRecipe != null)
            {
                _totalProcessingTicks = core.ActiveRecipe.ProcessingTicks;

                // Set recipe name text once — it doesn't change at runtime.
                if (_recipeText != null)
                {
                    _recipeText.text = core.ActiveRecipe.RecipeIdentifier;
                }
            }

            // If the component is already enabled, manually subscribe.
            if (isActiveAndEnabled)
            {
                SubscribeToCore();
            }

            // Apply initial state so the UI is correct from the start.
            ApplyState(core.CurrentState);
        }


        // ── UNITY LIFECYCLE: OnEnable ─────────────────────────────────────

        private void OnEnable()
        {
            if (!_isCoreAssigned || _machineCore == null) { return; }
            SubscribeToCore();
        }


        // ── UNITY LIFECYCLE: OnDisable ────────────────────────────────────

        private void OnDisable()
        {
            if (!_isCoreAssigned || _machineCore == null) { return; }
            _machineCore.OnStateChanged -= HandleStateChanged;
        }


        // ── PUBLIC API: Toggle ────────────────────────────────────────────

        /// <summary>
        /// Shows or hides the UI panel. Called by <see cref="MachineInteractable.OnInteract"/>.
        /// </summary>
        public void Toggle()
        {
            if (_panelRoot == null) { return; }
            _panelRoot.SetActive(!_panelRoot.activeSelf);

            // If we just opened the panel and the core is assigned,
            // refresh the display immediately so the player sees current data.
            if (_panelRoot.activeSelf && _isCoreAssigned && _machineCore != null)
            {
                ApplyState(_machineCore.CurrentState);
            }
        }


        // ── PRIVATE: Subscription Helper ──────────────────────────────────

        /// <summary>
        /// Double-subscription guard: remove then add. Guarantees exactly
        /// one active subscription regardless of how many times OnEnable fires.
        /// </summary>
        private void SubscribeToCore()
        {
            _machineCore.OnStateChanged -= HandleStateChanged;
            _machineCore.OnStateChanged += HandleStateChanged;
        }


        // ── EVENT HANDLER ─────────────────────────────────────────────────

        /// <summary>
        /// Reacts to machine state changes. Updates state text and progress bar.
        /// Zero-allocation: uses pre-cached const strings and Image.fillAmount.
        /// </summary>
        private void HandleStateChanged(MachineState newState)
        {
            ApplyState(newState);
        }


        // ── PRIVATE: Apply State to UI ────────────────────────────────────

        /// <summary>
        /// Updates all UI elements to reflect the given state. Called both
        /// from the event handler and from Toggle()/Initialize() for
        /// immediate refresh.
        /// </summary>
        private void ApplyState(MachineState state)
        {
            // Update state label — zero-alloc via const string lookup.
            if (_stateText != null)
            {
                switch (state)
                {
                    case MachineState.Idle:
                        _stateText.text = k_StateIdle;
                        break;
                    case MachineState.Working:
                        _stateText.text = k_StateWorking;
                        break;
                    case MachineState.Blocked:
                        _stateText.text = k_StateBlocked;
                        break;
                    default:
                        _stateText.text = k_StateUnknown;
                        break;
                }
            }

            // Update progress bar fill.
            if (_progressFill != null)
            {
                switch (state)
                {
                    case MachineState.Working:
                        // Progress = 1.0 - (remaining / total).
                        // When Working just starts, remaining == total → fill = 0.
                        // As remaining decrements, fill approaches 1.0.
                        if (_totalProcessingTicks > 0)
                        {
                            int remaining = _machineCore.CurrentProcessingTicks;
                            _progressFill.fillAmount =
                                1f - (float)remaining / _totalProcessingTicks;
                        }
                        break;

                    case MachineState.Blocked:
                        // Processing is complete — bar is full.
                        _progressFill.fillAmount = 1f;
                        break;

                    case MachineState.Idle:
                    default:
                        // No active job — bar is empty.
                        _progressFill.fillAmount = 0f;
                        break;
                }
            }
        }
    }
}
