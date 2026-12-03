using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Generic Passive View base for the IronOS UI Toolkit MVP layer.
    ///
    /// Architecture rules:
    ///   • Zero business logic lives here.
    ///   • All VisualElement queries MUST be performed once inside
    ///     <see cref="BindUIElements"/> — no Q&lt;&gt; calls permitted elsewhere.
    ///
    /// Timing contract:
    ///   UIDocument defers UXML tree cloning to a panel layout pass that occurs
    ///   AFTER MonoBehaviour OnEnable() — rootVisualElement.childCount is 0
    ///   in OnEnable() regardless of execution order.
    ///
    ///   We use a Coroutine (WaitForUXMLAndInit) to yield frame-by-frame until
    ///   childCount > 0, then call InitializeMVP(). This is fully reliable
    ///   and independent of UI Toolkit scheduler internals.
    ///
    /// Lifecycle:
    ///   OnEnable → StartCoroutine(WaitForUXMLAndInit) →
    ///   [frame N: childCount > 0] → InitializeMVP →
    ///     CreatePresenter → BindUIElements → Initialize
    ///   OnDisable → StopAllCoroutines → DisposePresenter
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(100)]
    public abstract class BaseView<TPresenter> : MonoBehaviour
        where TPresenter : Presenters.BasePresenter
    {
        // ── Fields ─────────────────────────────────────────────────────────────
        protected UIDocument    _document;
        protected VisualElement _root;
        protected TPresenter    _presenter;

        // ── Unity lifecycle ────────────────────────────────────────────────────

        protected virtual void Awake()
        {
            _document = GetComponent<UIDocument>();
        }

        protected virtual void OnEnable()
        {
            if (_document == null) _document = GetComponent<UIDocument>();

            _root = _document.rootVisualElement;

            // Diagnostic log — always fires so we can see OnEnable is running.
            Debug.Log(
                $"[BaseView] OnEnable '{name}' — " +
                $"root={(root != null ? root.name : "NULL")}, " +
                $"childCount={root?.childCount ?? -1}, " +
                $"panel={(root?.panel != null)}",
                this);

            if (_root == null)
            {
                Debug.LogError(
                    "[BaseView] UIDocument.rootVisualElement is null. " +
                    "Verify PanelSettings + VisualTreeAsset are assigned on UIDocument.", this);
                return;
            }

            _root.RegisterCallback<DetachFromPanelEvent>(OnDetachedFromPanel);

            // If the panel is already attached when OnEnable runs, AttachToPanelEvent will
            // NEVER fire — we must call InitializeMVP() directly to avoid waiting forever.
            if (_root.panel != null)
            {
                Debug.Log("<color=cyan>[BaseView] Panel already attached in OnEnable. Forcing InitializeMVP().</color>", this);
                InitializeMVP();
            }
            else
            {
                // Panel not yet attached — defer via coroutine as normal.
                // UIDocument clones asynchronously in its panel layout pass (after OnEnable).
                // We yield frame-by-frame until childCount > 0 (up to 30 frames = ~0.5s).
                StartCoroutine(WaitForUXMLAndInit());
            }
        }

        protected virtual void OnDisable()
        {
            // Cancel pending coroutine — GO is going inactive.
            StopAllCoroutines();

            if (_root != null)
                _root.UnregisterCallback<DetachFromPanelEvent>(OnDetachedFromPanel);

            DisposePresenter();
        }

        // ── UXML wait coroutine ────────────────────────────────────────────────

        private IEnumerator WaitForUXMLAndInit()
        {
            const int maxFrames = 30; // ~0.5s at 60fps — more than enough
            int frame = 0;

            // Re-fetch root each iteration in case UIDocument replaced it.
            while (frame < maxFrames)
            {
                if (_root == null)
                    _root = _document?.rootVisualElement;

                if (_root != null && _root.childCount > 0)
                    break; // UXML tree is populated — proceed.

                yield return null; // Wait one frame.
                frame++;
            }

            // Guard: GO deactivated while we were waiting.
            if (!gameObject.activeInHierarchy || _root == null)
            {
                Debug.Log($"[BaseView] '{name}' deactivated before UXML was ready.", this);
                yield break;
            }

            // Tree still empty after all retries — warn but continue.
            // InitializeMVP's internal failsafe clone will attempt to recover.
            if (_root.childCount == 0)
            {
                Debug.LogWarning(
                    $"[BaseView] '{name}' — UXML tree empty after {maxFrames} frames. " +
                    "Proceeding into InitializeMVP() to attempt failsafe clone. " +
                    "Verify UIDocument.visualTreeAsset is assigned to MainTerminal.uxml.", this);
            }

            Debug.Log(
                $"[BaseView] '{name}' — UXML ready after {frame} frame(s). " +
                $"childCount={_root.childCount}, firstChild={_root[0].name}. Initializing MVP.",
                this);

            InitializeMVP();
        }

        // ── MVP initialisation ─────────────────────────────────────────────────

        private void InitializeMVP()
        {
            if (_presenter != null) return; // idempotency guard

            _presenter = CreatePresenter();
            // Failsafe: UIDocument can lazily fail to clone the UXML tree (childCount == 0).
            // Manually clone it here to guarantee the visual tree is populated before binding.
            if (_root.childCount == 0 && _document.visualTreeAsset != null)
            {
                _document.visualTreeAsset.CloneTree(_root);
                Debug.Log("<color=green>[BaseView] Failsafe: Manually cloned visualTreeAsset because childCount was 0.</color>");
            }

            BindUIElements(_root);

            // NOTE: Do NOT set any inline styles here.
            // Inline styles carry StyleSheet.Inline specificity — the highest in UI Toolkit —
            // and will permanently override USS rules including background-image gradients.
            // Layout authority belongs to UXML (position/size) and USS (visuals).

            _presenter.Initialize();
        }

        // ── Panel event handlers ───────────────────────────────────────────────

        private void OnDetachedFromPanel(DetachFromPanelEvent evt) => DisposePresenter();

        // ── Abstract contract ──────────────────────────────────────────────────

        /// <summary>Factory-creates and returns the fully-configured presenter.</summary>
        protected abstract TPresenter CreatePresenter();

        /// <summary>
        /// Queries and caches all <see cref="VisualElement"/> references once.
        /// Called only when childCount &gt; 0 is confirmed.
        /// </summary>
        protected abstract void BindUIElements(VisualElement root);

        // ── Helpers ────────────────────────────────────────────────────────────

        private void DisposePresenter()
        {
            if (_presenter != null)
            {
                _presenter.Dispose();
                _presenter = null;
            }
        }

        // Expose root shorthand used in the diagnostic log above
        private VisualElement root => _root;
    }
}
