// =============================================================================
// MinigameHUD.cs
// Iron Legacy: Industrial Rise
// Phase 3.3 — Manual Nail Production Mini-Game HUD
// =============================================================================
//
// ARCHITECTURE CONTRACT
// ---------------------
//  • NEVER polls state in Update().
//  • All three event subscriptions (+= / -=) live exclusively in
//    OnEnable / OnDisable — satisfying the Lapsed Listener Rule.
//  • ManualProductionController fires Action delegates at the end of
//    every Tick() call when phase changes. The HUD reacts only then.
//
// ZERO-ALLOCATION UI TEXT
// -----------------------
//  • Pre-cached const strings for all label values.
//  • TextMeshProUGUI.SetText(string, float) for numeric display.
//  • Color values stored as static readonly fields — no per-frame
//    Color struct construction.
//
// UI LAYOUT (assign in Inspector)
// --------------------------------
//  Wire Drawing  → _tensionFill (Image radial fill), _tensionLabel (TMP)
//  Heading       → _headingArcFill (Image radial fill), _perfectZoneMarker (GO)
//                  _headingResultLabel (TMP)
//  Cutting       → _deviationSlider (Slider), _cutQualityLabel (TMP)
//  Shared        → _phaseLabel (TMP) shows active mini-game name
//
// =============================================================================

using UnityEngine;
using UnityEngine.UI;
using TMPro;
using IronLegacy.Production;

namespace IronLegacy.Visuals
{
    /// <summary>
    /// Event-driven HUD for the three manual nail production mini-games
    /// (Wire Drawing, Heading, Cutting).
    ///
    /// <para>
    /// Inject the <see cref="ManualProductionController"/> via
    /// <see cref="Initialize"/> before or immediately after enable.
    /// The HUD subscribes to the controller's three Action delegates in
    /// <see cref="OnEnable"/> and unsubscribes in <see cref="OnDisable"/>.
    /// No simulation state is ever read inside <see cref="Update"/>.
    /// </para>
    /// </summary>
    public sealed class MinigameHUD : MonoBehaviour
    {
        // ─────────────────────── Inspector / UI References ────────────────────

        [Header("Shared")]
        [Tooltip("Panel root — toggled by MinigameHUD.Show() / Hide().")]
        [SerializeField] private GameObject _panelRoot;

        [Tooltip("Label showing which mini-game is currently active.")]
        [SerializeField] private TextMeshProUGUI _phaseLabel;

        // ── Wire Drawing ──────────────────────────────────────────────────────
        [Header("Wire Drawing")]
        [Tooltip("Root GO for the Wire Drawing sub-panel.")]
        [SerializeField] private GameObject _wireDrawingPanel;

        [Tooltip("Radial fill Image whose fillAmount maps to NormalisedTension [0..1].")]
        [SerializeField] private Image _tensionFill;

        [Tooltip("TMP label showing tension percentage.")]
        [SerializeField] private TextMeshProUGUI _tensionLabel;

        [Tooltip("Progress fill showing how many draw ticks are complete vs required.")]
        [SerializeField] private Image _drawProgressFill;

        // ── Heading ───────────────────────────────────────────────────────────
        [Header("Heading")]
        [Tooltip("Root GO for the Heading sub-panel.")]
        [SerializeField] private GameObject _headingPanel;

        [Tooltip("Radial fill Image that counts DOWN from full circle to empty across the cue window.")]
        [SerializeField] private Image _headingArcFill;

        [Tooltip("Small marker sprite shown only inside the 'Perfect' zone of the arc.")]
        [SerializeField] private GameObject _perfectZoneMarker;

        [Tooltip("TMP label showing 'PERFECT!', 'GOOD', 'MISSED' after a strike or timeout.")]
        [SerializeField] private TextMeshProUGUI _headingResultLabel;

        // ── Cutting ───────────────────────────────────────────────────────────
        [Header("Cutting")]
        [Tooltip("Root GO for the Cutting sub-panel.")]
        [SerializeField] private GameObject _cuttingPanel;

        [Tooltip("Slider whose value maps to accumulated lateral deviation (0 = perfect centre).")]
        [SerializeField] private Slider _deviationSlider;

        [Tooltip("Fill image representing blade forward progress [0..1].")]
        [SerializeField] private Image _bladeProgressFill;

        [Tooltip("TMP label showing 'PERFECT', 'GOOD', 'ROUGH', or 'FAILED'.")]
        [SerializeField] private TextMeshProUGUI _cutQualityLabel;

        // ─────────────────────── Pre-cached Strings ───────────────────────────
        // All string literals used at runtime must be declared here as const.
        // No string.Format / interpolation / concatenation in hot paths.

        private const string k_GameWireDrawing = "WIRE DRAWING";
        private const string k_GameHeading     = "HEADING";
        private const string k_GameCutting     = "CUTTING";

        // Heading results
        private const string k_HeadPerfect = "PERFECT!";
        private const string k_HeadGood    = "GOOD";
        private const string k_HeadScrap   = "MISSED";

        // Cutting results
        private const string k_CutPerfect  = "PERFECT";
        private const string k_CutGood     = "GOOD";
        private const string k_CutRough    = "ROUGH";
        private const string k_CutFailed   = "FAILED";

        // Wire drawing states
        private const string k_WireDrawing  = "DRAWING";
        private const string k_WireComplete = "COMPLETE";
        private const string k_WireFailed   = "SNAP!";
        private const string k_WireIdle     = "READY";

        // Tension label format (uses SetText(string, float) to avoid alloc)
        private const string k_TensionFormat = "{0:0}%";

        // ─────────────────────── Pre-cached Colors ────────────────────────────
        // Static readonly avoids per-call struct instantiation.

        private static readonly Color s_TensionSafe    = new Color(0.20f, 0.85f, 0.35f, 1f); // vibrant green
        private static readonly Color s_TensionWarning = new Color(1.00f, 0.65f, 0.10f, 1f); // amber
        private static readonly Color s_TensionDanger  = new Color(0.90f, 0.15f, 0.15f, 1f); // red

        private static readonly Color s_ResultPerfect  = new Color(0.20f, 0.85f, 0.35f, 1f);
        private static readonly Color s_ResultGood     = new Color(0.85f, 0.75f, 0.10f, 1f);
        private static readonly Color s_ResultBad      = new Color(0.90f, 0.20f, 0.20f, 1f);

        // ─────────────────────── Runtime State ────────────────────────────────

        private ManualProductionController _controller;
        private bool _isControllerAssigned;

        // ─────────────────────── Public API ───────────────────────────────────

        /// <summary>
        /// Injects the <see cref="ManualProductionController"/> that this HUD
        /// will listen to.  Call before or immediately after enabling the HUD.
        /// </summary>
        public void Initialize(ManualProductionController controller)
        {
            if (controller == null)
            {
                Debug.LogError("[MinigameHUD] Initialize() received a null ManualProductionController.", this);
                return;
            }

            _controller           = controller;
            _isControllerAssigned = true;

            // If we are already enabled, manually subscribe (handles late injection).
            if (isActiveAndEnabled)
            {
                SubscribeToController();
            }

            ResetAllPanels();
        }

        /// <summary>Shows the HUD panel and forces an immediate UI refresh.</summary>
        public void Show()
        {
            if (_panelRoot != null) _panelRoot.SetActive(true);

            if (_isControllerAssigned && _controller != null)
            {
                // Sync visuals with whatever state exists right now.
                HandleWireDrawingChanged(_controller.WireDrawing);
                HandleHeadingChanged(_controller.Heading);
                HandleCuttingChanged(_controller.Cutting);
            }
        }

        /// <summary>Hides the HUD panel.</summary>
        public void Hide()
        {
            if (_panelRoot != null) _panelRoot.SetActive(false);
        }

        // ─────────────────────── Unity Lifecycle ──────────────────────────────

        private void OnEnable()
        {
            if (!_isControllerAssigned || _controller == null) return;
            SubscribeToController();
        }

        private void OnDisable()
        {
            if (!_isControllerAssigned || _controller == null) return;
            UnsubscribeFromController();
        }

        // ─────────────────────── Subscription Helpers ─────────────────────────

        /// <summary>
        /// Double-subscription guard: remove-then-add guarantees exactly one
        /// active subscription regardless of how many times OnEnable fires.
        /// Pattern is identical to MachineUI.cs / MachineVisuals.cs.
        /// </summary>
        private void SubscribeToController()
        {
            _controller.OnWireDrawingChanged -= HandleWireDrawingChanged;
            _controller.OnWireDrawingChanged += HandleWireDrawingChanged;

            _controller.OnHeadingChanged -= HandleHeadingChanged;
            _controller.OnHeadingChanged += HandleHeadingChanged;

            _controller.OnCuttingChanged -= HandleCuttingChanged;
            _controller.OnCuttingChanged += HandleCuttingChanged;
        }

        private void UnsubscribeFromController()
        {
            _controller.OnWireDrawingChanged -= HandleWireDrawingChanged;
            _controller.OnHeadingChanged     -= HandleHeadingChanged;
            _controller.OnCuttingChanged     -= HandleCuttingChanged;
        }

        // ─────────────────────── Event Handlers ───────────────────────────────

        // Each handler receives a COPY of the blittable state struct — safe
        // because the struct is a value type; no shared mutable reference.

        /// <summary>
        /// Reacts to Wire Drawing state changes.
        /// Updates tension fill colour, fill amount, draw progress bar, and phase label.
        /// Zero-allocation: const strings, static colors, fillAmount assignment.
        /// </summary>
        private void HandleWireDrawingChanged(WireDrawingState state)
        {
            SetActivePanel(ActiveMinigame.WireDrawing);

            // ── Phase label ────────────────────────────────────────────────────
            if (_phaseLabel != null) _phaseLabel.text = k_GameWireDrawing;

            // ── Tension bar ────────────────────────────────────────────────────
            if (_tensionFill != null)
            {
                float t = state.NormalisedTension;
                _tensionFill.fillAmount = Mathf.Clamp01(t);

                // Colour transitions: green → amber at 60 %, red at 85 %.
                _tensionFill.color = t < 0.60f ? s_TensionSafe
                                   : t < 0.85f ? s_TensionWarning
                                               : s_TensionDanger;
            }

            // ── Tension percentage label ───────────────────────────────────────
            if (_tensionLabel != null)
            {
                // SetText(string, float) formats the float without allocation.
                _tensionLabel.SetText(k_TensionFormat, state.NormalisedTension * 100f);
            }

            // ── Draw progress bar ──────────────────────────────────────────────
            if (_drawProgressFill != null && state.RequiredDrawTicks > 0)
            {
                _drawProgressFill.fillAmount =
                    (float)state.DrawProgressTicks / state.RequiredDrawTicks;
            }

            // ── Wire drawing state label (re-uses _cutQualityLabel slot logic) ─
            // No additional label wired — phase is shown in the tension colour.
        }

        /// <summary>
        /// Reacts to Heading state changes.
        /// Drives the countdown arc and shows the result label on completion.
        /// </summary>
        private void HandleHeadingChanged(HeadingState state)
        {
            SetActivePanel(ActiveMinigame.Heading);

            if (_phaseLabel != null) _phaseLabel.text = k_GameHeading;

            // ── Countdown arc ──────────────────────────────────────────────────
            if (_headingArcFill != null)
            {
                if (state.Phase == HeadingPhase.CueActive && state.CueWindowTicks > 0)
                {
                    // Arc shrinks from 1 → 0 as elapsed ticks approach the window limit.
                    float remaining = 1f - (float)state.CueElapsedTicks / state.CueWindowTicks;
                    _headingArcFill.fillAmount = Mathf.Clamp01(remaining);
                }
                else
                {
                    _headingArcFill.fillAmount = state.Phase == HeadingPhase.Idle ? 1f : 0f;
                }
            }

            // ── Perfect-zone marker ────────────────────────────────────────────
            // Visible only while the cue is active AND we are inside the perfect window.
            if (_perfectZoneMarker != null)
            {
                bool inPerfectZone = state.Phase == HeadingPhase.CueActive
                                  && state.CueElapsedTicks <= state.PerfectThresholdTick;
                _perfectZoneMarker.SetActive(inPerfectZone);
            }

            // ── Result label ───────────────────────────────────────────────────
            if (_headingResultLabel != null)
            {
                switch (state.LastHeadQuality)
                {
                    case HeadQuality.Perfect:
                        _headingResultLabel.text  = k_HeadPerfect;
                        _headingResultLabel.color = s_ResultPerfect;
                        _headingResultLabel.gameObject.SetActive(true);
                        break;

                    case HeadQuality.Good:
                        _headingResultLabel.text  = k_HeadGood;
                        _headingResultLabel.color = s_ResultGood;
                        _headingResultLabel.gameObject.SetActive(true);
                        break;

                    case HeadQuality.Scrap:
                        _headingResultLabel.text  = k_HeadScrap;
                        _headingResultLabel.color = s_ResultBad;
                        _headingResultLabel.gameObject.SetActive(true);
                        break;

                    default:
                        // No result yet — hide the label entirely (no stale text on screen).
                        _headingResultLabel.gameObject.SetActive(false);
                        break;
                }
            }
        }

        /// <summary>
        /// Reacts to Cutting state changes.
        /// Updates blade progress fill, deviation slider, and cut quality label.
        /// </summary>
        private void HandleCuttingChanged(CuttingState state)
        {
            SetActivePanel(ActiveMinigame.Cutting);

            if (_phaseLabel != null) _phaseLabel.text = k_GameCutting;

            // ── Blade progress fill ────────────────────────────────────────────
            if (_bladeProgressFill != null)
            {
                _bladeProgressFill.fillAmount = Mathf.Clamp01(state.BladeProgressNorm);
            }

            // ── Deviation slider ───────────────────────────────────────────────
            // Slider range is [0, 1] in the Inspector; we map:
            //   0.5 = perfect centre (zero deviation)
            //   0.0 = max left deviation
            //   1.0 = max right deviation
            // We drive it with accumulated deviation as a one-sided gauge:
            //   larger deviation → value drifts away from 0.5.
            if (_deviationSlider != null)
            {
                float normDev = Mathf.InverseLerp(0f, CuttingState.GoodDeviationDeg,
                                                   state.AccumulatedDeviationDeg);
                // Alternate left/right drift based on the sign of CurrentDeltaY.
                float drift   = normDev * 0.5f * (state.CurrentDeltaY >= 0f ? 1f : -1f);
                _deviationSlider.value = Mathf.Clamp01(0.5f + drift);
            }

            // ── Cut quality label ──────────────────────────────────────────────
            if (_cutQualityLabel != null)
            {
                switch (state.LastCutQuality)
                {
                    case CutQuality.Perfect:
                        _cutQualityLabel.text  = k_CutPerfect;
                        _cutQualityLabel.color = s_ResultPerfect;
                        _cutQualityLabel.gameObject.SetActive(true);
                        break;

                    case CutQuality.Good:
                        _cutQualityLabel.text  = k_CutGood;
                        _cutQualityLabel.color = s_ResultGood;
                        _cutQualityLabel.gameObject.SetActive(true);
                        break;

                    case CutQuality.Rough:
                        _cutQualityLabel.text  = k_CutRough;
                        _cutQualityLabel.color = s_ResultBad;
                        _cutQualityLabel.gameObject.SetActive(true);
                        break;

                    default:
                        if (state.Phase == CuttingPhase.Failed)
                        {
                            _cutQualityLabel.text  = k_CutFailed;
                            _cutQualityLabel.color = s_ResultBad;
                            _cutQualityLabel.gameObject.SetActive(true);
                        }
                        else
                        {
                            _cutQualityLabel.gameObject.SetActive(false);
                        }
                        break;
                }
            }
        }

        // ─────────────────────── Panel Visibility Helper ──────────────────────

        private enum ActiveMinigame : byte { None, WireDrawing, Heading, Cutting }

        /// <summary>
        /// Shows only the sub-panel for the active mini-game and hides the others.
        /// Called once per state-change event — not per frame.
        /// </summary>
        private void SetActivePanel(ActiveMinigame active)
        {
            if (_wireDrawingPanel != null)
                _wireDrawingPanel.SetActive(active == ActiveMinigame.WireDrawing);

            if (_headingPanel != null)
                _headingPanel.SetActive(active == ActiveMinigame.Heading);

            if (_cuttingPanel != null)
                _cuttingPanel.SetActive(active == ActiveMinigame.Cutting);
        }

        /// <summary>
        /// Resets all sub-panels to their default empty state.
        /// Called once during Initialize() before any events arrive.
        /// </summary>
        private void ResetAllPanels()
        {
            if (_tensionFill != null)       { _tensionFill.fillAmount    = 0f; _tensionFill.color = s_TensionSafe; }
            if (_drawProgressFill != null)  { _drawProgressFill.fillAmount = 0f; }
            if (_headingArcFill != null)    { _headingArcFill.fillAmount  = 1f; }
            if (_perfectZoneMarker != null) { _perfectZoneMarker.SetActive(false); }
            if (_headingResultLabel != null){ _headingResultLabel.gameObject.SetActive(false); }
            if (_bladeProgressFill != null) { _bladeProgressFill.fillAmount = 0f; }
            if (_deviationSlider != null)   { _deviationSlider.value = 0.5f; }
            if (_cutQualityLabel != null)   { _cutQualityLabel.gameObject.SetActive(false); }

            SetActivePanel(ActiveMinigame.None);
        }
    }
}
