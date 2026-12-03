// =============================================================================
// WorkshopManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.4 — Workshop Cleaning
// =============================================================================
//
// PURPOSE:
//   Singleton authority for the workshop's cleanliness state. Tracks a running
//   CleanlinessScore incremented by each Debris.Clean() call. Exposes
//   IsWorkshopClean so the TerminalInteractable gate and any HUD overlay can
//   query readiness without polling.
//
// ZERO-GC:
//   All state changes go through AddCleanliness(int), which does int arithmetic
//   only and fires an Action<int> event — no string allocation, no Find() calls.
//
// =============================================================================

using System;
using UnityEngine;

namespace IronLegacy.Environment
{
    /// <summary>
    /// Singleton MonoBehaviour that owns the workshop cleanliness state.
    /// Debris objects increment <see cref="CleanlinessScore"/> via
    /// <see cref="AddCleanliness"/>; the terminal gate polls
    /// <see cref="IsWorkshopClean"/> before allowing access.
    /// </summary>
    public class WorkshopManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────

        /// <summary>Scene-global access point. Null before the manager is loaded.</summary>
        public static WorkshopManager Instance { get; private set; }

        // ── Inspector ─────────────────────────────────────────────────────────

        [Header("Cleanliness Settings")]
        [Tooltip("Score required for the workshop to be considered clean enough " +
                 "to accept orders from the PC terminal.")]
        [SerializeField] private int _targetCleanliness = 100;

        [Tooltip("Starting cleanliness score. Set above zero to pre-clean part of the workshop.")]
        [SerializeField] private int _startingCleanliness = 0;

        // ── State ─────────────────────────────────────────────────────────────

        /// <summary>Accumulated cleanliness points contributed by cleaned Debris objects.</summary>
        public int CleanlinessScore { get; private set; }

        /// <summary>Score required before <see cref="IsWorkshopClean"/> returns true.</summary>
        public int TargetCleanliness => _targetCleanliness;

        /// <summary>
        /// Returns true when <see cref="CleanlinessScore"/> has reached or
        /// exceeded <see cref="TargetCleanliness"/>. Used as the terminal gate.
        /// </summary>
        public bool IsWorkshopClean => CleanlinessScore >= _targetCleanliness;

        // ── Events ────────────────────────────────────────────────────────────

        /// <summary>
        /// Fired every time <see cref="CleanlinessScore"/> changes.
        /// Carries the new score as payload so HUD and VFX subscribers can
        /// react without polling.
        /// </summary>
        public event Action<int> OnCleanlinessChanged;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning(
                    "[WorkshopManager] Duplicate instance detected — destroying newcomer.", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            CleanlinessScore = _startingCleanliness;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Adds <paramref name="value"/> points to <see cref="CleanlinessScore"/>
        /// and fires <see cref="OnCleanlinessChanged"/>. Called by
        /// <see cref="Debris.Clean"/> — never call in Update().
        /// </summary>
        /// <param name="value">Positive cleanliness points to contribute.</param>
        public void AddCleanliness(int value)
        {
            if (value <= 0) return;

            CleanlinessScore += value;

            Debug.Log(
                $"[WorkshopManager] Cleanliness +{value} → {CleanlinessScore}/{_targetCleanliness}" +
                (IsWorkshopClean ? " ✓ CLEAN" : string.Empty));

            OnCleanlinessChanged?.Invoke(CleanlinessScore);
        }
    }
}
