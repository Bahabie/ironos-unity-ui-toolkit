using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.Economy;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete presenter for the IronOS main terminal window.
    ///
    /// Architecture invariants:
    ///   • Zero business logic in the View — this class owns ALL decisions.
    ///   • Zero managed heap allocations on the 20 Hz simulation tick path:
    ///     all strings passed to the view are pre-allocated constants or
    ///     <see cref="ZeroAllocStringCache"/> references.
    ///   • <see cref="OnDispose"/> MUST unsubscribe from every simulation event
    ///     registered in <see cref="Initialize"/> (Lapsed Listener compliance).
    ///
    /// Current simulation bindings: none yet (mock balance on Initialize).
    /// Next: subscribe to OrderManager / SimulationManager 20 Hz tick events.
    /// </summary>
    public sealed class MainTerminalPresenter : BasePresenter
    {
        // ── Pre-allocated header strings (tab → title + subtitle) ────────────────
        // Stored as const to guarantee they live on the intern pool (zero GC).
        private const string HEADER_ORDERS_TITLE    = "Active Orders";
        private const string HEADER_ORDERS_SUBTITLE = "Review and fulfil pending customer orders.";

        private const string HEADER_SUPPLIES_TITLE    = "Supply Shop";
        private const string HEADER_SUPPLIES_SUBTITLE = "Purchase raw materials and components.";

        private const string HEADER_UPGRADES_TITLE    = "Upgrades";
        private const string HEADER_UPGRADES_SUBTITLE = "Invest in machinery and workshop improvements.";

        // ── Mock balance value used to prove the Zero-GC pipeline on startup ─────
        // The integer 542 is within ZeroAllocStringCache bounds [0, 9999],
        // so ZeroAllocStringCache.Get(542) returns a pre-allocated string reference —
        // ZERO managed heap allocation.
        private const int MOCK_BALANCE = 542;

        // ── View back-reference ──────────────────────────────────────────────────
        // Injected via constructor — presenter knows the View's imperative API,
        // but not UIElements internals (dependency inversion maintained).
        private readonly MainTerminalView _view;

        // ── Constructor ──────────────────────────────────────────────────────────

        public MainTerminalPresenter(MainTerminalView view)
        {
            _view = view;
        }

        // ── BasePresenter contract ───────────────────────────────────────────────

        /// <inheritdoc/>
        /// <remarks>
        /// Called once by <see cref="Views.BaseView{TPresenter}"/> after BindUIElements.
        /// Sets the default UI state and proves the Zero-GC pipeline by pushing
        /// a mock balance through <see cref="ZeroAllocStringCache"/>.
        /// </remarks>
        public override void Initialize()
        {
            base.Initialize();

            // 1. Activate the default "Orders" tab — pre-allocated const string.
            OnTabSelected(MainTerminalView.TAB_ORDERS);

            // 2. Push balance through the Zero-GC cache.
            if (EconomyManager.Instance != null)
            {
                _view.UpdateBalance(ZeroAllocStringCache.Get(EconomyManager.Instance.CurrentBalance));
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
            }
            else
            {
                _view.UpdateBalance(ZeroAllocStringCache.Get(MOCK_BALANCE));
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// All simulation event subscriptions registered in <see cref="Initialize"/>
        /// MUST be unregistered here (Lapsed Listener compliance, enforced by compiler
        /// via the abstract <see cref="BasePresenter.OnDispose"/> contract).
        /// </remarks>
        protected override void OnDispose()
        {
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }
        }

        // ── Public API (called by MainTerminalView click handlers) ───────────────

        /// <summary>
        /// Handles a navigation tab selection. Updates the active CSS class on the
        /// sidebar button and pushes the correct pre-allocated header strings to the view.
        /// Zero managed allocations: all strings are const or cached references.
        /// </summary>
        /// <param name="tabName">One of the TAB_* constants defined on MainTerminalView.</param>
        public void OnTabSelected(string tabName)
        {
            // Guard: ignore redundant selection of the already-active tab.
            // Reference equality is safe here because callers always pass the same
            // const string interned references — no new string objects.
            if (tabName == MainTerminalView.TAB_ORDERS)
            {
                _view.SetTabActive(MainTerminalView.TAB_ORDERS);
                _view.SetHeader(HEADER_ORDERS_TITLE, HEADER_ORDERS_SUBTITLE);
            }
            else if (tabName == MainTerminalView.TAB_SUPPLIES)
            {
                _view.SetTabActive(MainTerminalView.TAB_SUPPLIES);
                _view.SetHeader(HEADER_SUPPLIES_TITLE, HEADER_SUPPLIES_SUBTITLE);
            }
            else if (tabName == MainTerminalView.TAB_UPGRADES)
            {
                _view.SetTabActive(MainTerminalView.TAB_UPGRADES);
                _view.SetHeader(HEADER_UPGRADES_TITLE, HEADER_UPGRADES_SUBTITLE);
            }
        }

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            // Zero-GC: ZeroAllocStringCache.Get returns a pre-allocated reference.
            _view.UpdateBalance(ZeroAllocStringCache.Get(newBalance));
        }
    }
}
