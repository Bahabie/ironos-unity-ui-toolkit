using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Concrete Passive View for the IronOS main terminal window.
    ///
    /// Architecture invariants:
    ///   • ALL VisualElement references are queried ONCE in <see cref="BindUIElements"/>.
    ///     No Q&lt;&gt; calls are permitted outside that method (Zero-GC hot path compliance).
    ///   • This class contains ZERO business logic. Every user interaction is
    ///     forwarded to <see cref="_presenter"/> immediately.
    ///   • Imperative "setter" methods are the only public surface — the presenter
    ///     pushes state; the view never pulls it.
    ///
    /// Requires: UIDocument with MainTerminal.uxml as the source asset.
    /// </summary>
    public sealed class MainTerminalView : BaseView<MainTerminalPresenter>
    {
        // ── Cached VisualElement references (queried once in BindUIElements) ────
        private Button _btnOrders;
        private Button _btnSupplies;
        private Button _btnUpgrades;

        private Label  _balanceLabel;
        private Label  _headerLabel;
        private Label  _subtitleLabel;

        // ContentContainer exposed so the presenter (or future panel controllers)
        // can inject child VisualElements without performing their own Q<> lookups.
        private VisualElement _contentContainer;

        // Active-tab name cache — used for fast class-swap without string allocation
        // (we compare references, never build new strings on the hot path).
        private string _activeTab;

        // Tab name constants — pre-allocated, shared with the presenter.
        internal const string TAB_ORDERS   = "Orders";
        internal const string TAB_SUPPLIES = "Supplies";
        internal const string TAB_UPGRADES = "Upgrades";

        // USS class name constants — pre-allocated to avoid "magic string" literals
        // scattered through the codebase.
        private const string CSS_BTN_ACTIVE = "iron-btn--active";

        // ── BaseView<TPresenter> contract ─────────────────────────────────────────

        /// <inheritdoc/>
        protected override MainTerminalPresenter CreatePresenter()
        {
            // Inject 'this' so the presenter can call back into the view's
            // imperative API without knowing UIElements internals.
            return new MainTerminalPresenter(this);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Called ONCE per panel attachment by BaseView.OnAttachedToPanel.
        /// All Q&lt;&gt; calls MUST live exclusively here.
        /// </remarks>
        protected override void BindUIElements(VisualElement root)
        {
            // Diagnostic: confirm tree is populated and root structure is correct.
            string firstChild = root?.childCount > 0 ? root[0].name : "NONE";
            UnityEngine.Debug.Log(
                $"[MainTerminalView] BindUIElements — container={root?.name}, " +
                $"childCount={root?.childCount}, firstChild={firstChild}");

            // Force container layout in case USS fails.
            if (root != null)
            {
                root.style.width           = UnityEngine.UIElements.Length.Percent(100);
                root.style.height          = UnityEngine.UIElements.Length.Percent(100);
                root.style.position        = UnityEngine.UIElements.Position.Absolute;
            }

            // ── Navigation buttons ──────────────────────────────────────────────
            _btnOrders   = root.Q<Button>("BtnOrders");
            _btnSupplies = root.Q<Button>("BtnSupplies");
            _btnUpgrades = root.Q<Button>("BtnUpgrades");

            // ── Content-area labels ─────────────────────────────────────────────
            _balanceLabel    = root.Q<Label>("BalanceLabel");
            _headerLabel     = root.Q<Label>("HeaderLabel");
            _subtitleLabel   = root.Q<Label>("SubtitleLabel");
            _contentContainer = root.Q<VisualElement>("ContentContainer");

            // ── Wire button click events → presenter (zero-lambda-allocation style) ─
            // Using named instance methods instead of lambdas avoids delegate
            // object allocation on every BindUIElements call.
            if (_btnOrders   != null) _btnOrders.clicked   += OnOrdersClicked;
            if (_btnSupplies != null) _btnSupplies.clicked += OnSuppliesClicked;
            if (_btnUpgrades != null) _btnUpgrades.clicked += OnUpgradesClicked;
        }

        // ── Private click handlers (instance methods — no lambda allocation) ────

        private void OnOrdersClicked()   => _presenter?.OnTabSelected(TAB_ORDERS);
        private void OnSuppliesClicked() => _presenter?.OnTabSelected(TAB_SUPPLIES);
        private void OnUpgradesClicked() => _presenter?.OnTabSelected(TAB_UPGRADES);

        // ── Public imperative API (called by MainTerminalPresenter only) ─────────

        /// <summary>
        /// Swaps the CSS active class from the previously active button to
        /// <paramref name="tabName"/>'s button. O(1) class mutation, zero allocation.
        /// </summary>
        public void SetTabActive(string tabName)
        {
            // Remove active class from whichever button currently holds it.
            if (_activeTab != null)
            {
                GetButton(_activeTab)?.RemoveFromClassList(CSS_BTN_ACTIVE);
            }

            // Add active class to the new button.
            GetButton(tabName)?.AddToClassList(CSS_BTN_ACTIVE);
            _activeTab = tabName;
        }

        /// <summary>
        /// Updates the content-area header and subtitle labels.
        /// Callers are responsible for passing pre-allocated const strings.
        /// </summary>
        public void SetHeader(string title, string subtitle)
        {
            if (_headerLabel   != null) _headerLabel.text   = title;
            if (_subtitleLabel != null) _subtitleLabel.text = subtitle;
        }

        /// <summary>
        /// Updates the balance display.
        /// <paramref name="cachedBalance"/> MUST be a pre-allocated reference from
        /// <see cref="Core.ZeroAllocStringCache.Get"/> — no runtime string creation.
        /// </summary>
        public void UpdateBalance(string cachedBalance)
        {
            if (_balanceLabel != null) _balanceLabel.text = cachedBalance;
        }

        /// <summary>
        /// Exposes the <see cref="ContentContainer"/> VisualElement for panel injection.
        /// Read-only; layout mutations are the responsibility of panel sub-presenters.
        /// </summary>
        public VisualElement GetContentContainer() => _contentContainer;

        // ── Internal helpers ──────────────────────────────────────────────────────

        private Button GetButton(string tabName)
        {
            if (tabName == TAB_ORDERS)   return _btnOrders;
            if (tabName == TAB_SUPPLIES) return _btnSupplies;
            if (tabName == TAB_UPGRADES) return _btnUpgrades;
            return null;
        }
    }
}
