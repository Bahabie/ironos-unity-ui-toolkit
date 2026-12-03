// =============================================================================
// WorkshopAppView.cs
// Iron Legacy: Industrial Rise
// Phase 3.8 — OS Polish & Missing Apps
// =============================================================================
//
// PURPOSE:
//   Concrete Passive View for the Workshop Machinery & Telemetry window.
//   Owns no business logic. Clones App_Workshop.uxml into WindowContent.
//   Queries all VisualElement references ONCE in constructor (Zero-GC hot path).
//
// UI TOOLKIT COMPLIANCE:
//   LAW 1: No PanelRenderer / UIDocument — cloned directly into existing window.
//   LAW 2: All backgrounds use literal hex styles from IronOS_Theme.uss.
//   LAW 3: Verifies child count > 0 after CloneTree.
//
// =============================================================================

using UnityEngine;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View for the Workshop Telemetry floating window.
    /// Plain C# class — NOT a MonoBehaviour.
    /// </summary>
    public sealed class WorkshopAppView
    {
        // ── Root container ───────────────────────────────────────────────────
        public VisualElement Root { get; }

        // ── Queried VisualElement references ─────────────────────────────────
        private readonly Label         _statusBadge;
        private readonly Label         _scoreLabel;
        private readonly VisualElement _progressFill;
        private readonly Label         _dispatchStatusLabel;
        private readonly Label         _gradeLabel;

        // ── Pre-allocated string constants (Zero-GC) ─────────────────────────
        private const string k_StatusClean       = "CLEAN // READY";
        private const string k_StatusDirty       = "DIRTY // CLEANING NEEDED";
        private const string k_BadgeCleanClass   = "start-menu__status-badge--clean";
        private const string k_BadgeDirtyClass   = "start-menu__status-badge--dirty";

        private const string k_DispatchUnlocked  = "UNLOCKED // ACCEPTING ORDERS";
        private const string k_DispatchBlocked   = "BLOCKED // CLEANING REQUIRED";

        private const string k_GradeOptimal      = "GRADE A // OPTIMAL";
        private const string k_GradeAction       = "GRADE C // HAZARDS DETECTED";

        // Pre-allocated colors
        private static readonly Color32 s_ColorEmerald = new Color32(16, 185, 129, 255); // #10b981
        private static readonly Color32 s_ColorAmber   = new Color32(245, 158, 11, 255); // #f59e0b
        private static readonly Color32 s_ColorMint    = new Color32(52, 211, 153, 255); // #34d399
        private static readonly Color32 s_ColorSky     = new Color32(125, 211, 252, 255); // #7dd3fc
        private static readonly Color32 s_ColorRed     = new Color32(248, 113, 113, 255); // #f87171

        public WorkshopAppView(VisualElement parent, VisualTreeAsset template)
        {
            if (template == null)
            {
                Debug.LogError("[WorkshopAppView] Template is null. LAW 3 violation.");
                return;
            }

            var container = new VisualElement();
            template.CloneTree(container);

            if (container.childCount == 0)
            {
                Debug.LogError("[WorkshopAppView] Template produced empty visual tree. LAW 3.");
                return;
            }

            Root = container[0];
            container.Remove(Root);
            parent.Add(Root);

            // Query elements once
            _statusBadge         = Root.Q<Label>("WorkshopStatusBadge");
            _scoreLabel          = Root.Q<Label>("WorkshopCleanScore");
            _progressFill        = Root.Q<VisualElement>("WorkshopCleanProgressFill");
            _dispatchStatusLabel = Root.Q<Label>("WorkshopDispatchStatus");
            _gradeLabel          = Root.Q<Label>("WorkshopGradeLabel");
        }

        /// <summary>
        /// Updates the cleanliness score, progress bar, badges, and status labels.
        /// </summary>
        /// <param name="score">Current cleanliness points.</param>
        /// <param name="target">Target points required for 100% clean state.</param>
        /// <param name="isClean">Whether the workshop is officially clean.</param>
        public void UpdateCleanliness(int score, int target, bool isClean)
        {
            int safeTarget = target > 0 ? target : 100;
            int pct = Mathf.Clamp(Mathf.RoundToInt((float)score / safeTarget * 100f), 0, 100);

            // Score label
            if (_scoreLabel != null)
            {
                _scoreLabel.text = $"{score} / {safeTarget} ({pct}%)";
            }

            // Progress bar fill width and color
            if (_progressFill != null)
            {
                _progressFill.style.width = Length.Percent(pct);
                _progressFill.style.backgroundColor = new StyleColor(isClean ? s_ColorEmerald : s_ColorAmber);
            }

            // Status Badge
            if (_statusBadge != null)
            {
                _statusBadge.text = isClean ? k_StatusClean : k_StatusDirty;
                if (isClean)
                {
                    _statusBadge.RemoveFromClassList(k_BadgeDirtyClass);
                    _statusBadge.AddToClassList(k_BadgeCleanClass);
                }
                else
                {
                    _statusBadge.RemoveFromClassList(k_BadgeCleanClass);
                    _statusBadge.AddToClassList(k_BadgeDirtyClass);
                }
            }

            // Dispatch Logistics label
            if (_dispatchStatusLabel != null)
            {
                _dispatchStatusLabel.text = isClean ? k_DispatchUnlocked : k_DispatchBlocked;
                _dispatchStatusLabel.style.color = new StyleColor(isClean ? s_ColorMint : s_ColorAmber);
            }

            // Facility Audit Grade label
            if (_gradeLabel != null)
            {
                _gradeLabel.text = isClean ? k_GradeOptimal : k_GradeAction;
                _gradeLabel.style.color = new StyleColor(isClean ? s_ColorSky : s_ColorRed);
            }
        }
    }
}
