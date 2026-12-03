using UnityEngine;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.Logistics;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Presenter for the IronOS Window Manager.
    ///
    /// Architecture invariants:
    ///   • Zero business logic in the View — this class owns ALL decisions.
    ///   • Zero managed heap allocations on event response paths:
    ///     window open/close is not a hot path, so the one-time lambda in
    ///     WindowManagerView.OpenWindow is acceptable.
    ///   • <see cref="OnDispose"/> unsubscribes from every event registered in
    ///     <see cref="Initialize"/> — Lapsed Listener compliance.
    ///
    /// Window management policy:
    ///   • Single-instance per app: clicking an icon whose window is already open
    ///     brings that window to front instead of spawning a duplicate.
    ///   • Window dimensions are defined here as pre-allocated constants —
    ///     no runtime string or Vector construction on the click path.
    ///
    /// Phase 3.6c additions:
    ///   • Accepts optional <see cref="ShopGridController"/> reference.
    ///     Forwards the <see cref="ShopItemUI"/> presenter array to
    ///     <see cref="WindowManagerView.ShopItems"/> before the Supplies window
    ///     is opened, allowing <see cref="SuppliesAppPresenter"/> to subscribe
    ///     to <c>OnAddToCart</c> events on the pre-allocated item presenters.
    /// </summary>
    public sealed class WindowManagerPresenter : BasePresenter
    {
        // ── View back-reference ──────────────────────────────────────────────────
        private readonly WindowManagerView _view;

        // ── Optional backend references (Phase 3.6c) ─────────────────────────────

        /// <summary>
        /// The scene's <see cref="ShopGridController"/>. Assign in the Inspector
        /// on the <see cref="WindowManagerView"/> component via the
        /// <c>ShopGridController</c> serialized field added to
        /// <see cref="WindowManagerPresenter"/> constructor by
        /// <see cref="WindowManagerView.CreatePresenter"/>.
        ///
        /// Used to forward <see cref="ShopItemUI"/> presenters to
        /// <see cref="SuppliesAppPresenter"/> when the Supplies window opens.
        /// Null-safe: if not assigned, the Supplies window renders an empty list.
        /// </summary>
        private ShopGridController _shopGridController;

        // ── Pre-defined window sizes per app (constants — zero allocation) ────────
        private const float WIN_TERMINAL_W  = 720f;
        private const float WIN_TERMINAL_H  = 480f;
        private const float WIN_SHOP_W      = 880f;
        private const float WIN_SHOP_H      = 620f;
        private const float WIN_WORKSHOP_W  = 680f;
        private const float WIN_WORKSHOP_H  = 480f;
        private const float WIN_FINANCES_W  = 600f;
        private const float WIN_FINANCES_H  = 440f;
        private const float WIN_SETTINGS_W  = 480f;
        private const float WIN_SETTINGS_H  = 400f;
        private const float WIN_BANK_W      = 920f;
        private const float WIN_BANK_H      = 600f;
        private const float WIN_DEFAULT_W   = 600f;
        private const float WIN_DEFAULT_H   = 400f;

        // ── Pre-allocated window title strings (interned const — Zero-GC) ─────────
        private const string TITLE_TERMINAL  = "Orders";
        private const string TITLE_SHOP      = "Supply Shop";
        private const string TITLE_WORKSHOP  = "Workshop";
        private const string TITLE_FINANCES  = "Finances";
        private const string TITLE_SETTINGS  = "Settings";
        private const string TITLE_BANK      = "Bank";
        private const string TITLE_DEFAULT   = "Application";

        // ── Constructor ──────────────────────────────────────────────────────────

        /// <param name="view">The <see cref="WindowManagerView"/> this presenter drives.</param>
        /// <param name="shopGrid">
        ///   Optional reference to the scene's <see cref="ShopGridController"/>.
        ///   When provided, the <see cref="ShopItemUI"/> presenter array is forwarded
        ///   to the Supplies floating window on open. Pass null if the shop grid
        ///   is not present in the scene.
        /// </param>
        public WindowManagerPresenter(WindowManagerView view, ShopGridController shopGrid = null)
        {
            _view               = view;
            _shopGridController = shopGrid;
        }

        // ── BasePresenter contract ───────────────────────────────────────────────

        /// <inheritdoc/>
        /// <remarks>
        /// No simulation events to subscribe to in Phase 3.6b/c.
        /// Placeholder stubs remain for future economy / order data bindings.
        /// </remarks>
        public override void Initialize()
        {
            base.Initialize();
            // Future: subscribe to TerminalInteractable.OnTerminalOpened, etc.
        }

        /// <inheritdoc/>
        protected override void OnDispose()
        {
            // No event unsubscriptions in Phase 3.6b/c at the window-manager level.
            // App-level subscriptions are disposed by each WindowHandle.AppPresenter.
            // Future: TerminalInteractable.OnTerminalOpened -= HandleTerminalOpen;
        }

        // ── Public API: ShopGridController injection ──────────────────────────────

        /// <summary>
        /// Sets the <see cref="ShopGridController"/> reference at runtime.
        /// Call this from scene setup (e.g. a scene bootstrapper or DesktopView)
        /// to wire the shop item array before any Supplies windows are opened.
        /// </summary>
        public void SetShopGridController(ShopGridController shopGrid)
        {
            _shopGridController = shopGrid;
        }

        // ── Window Lifecycle Events (forwarded from WindowManagerView) ───────────
        public event System.Action<AppIconId, string> OnWindowOpened
        {
            add    => _view.OnWindowOpened += value;
            remove => _view.OnWindowOpened -= value;
        }

        public event System.Action<AppIconId> OnWindowClosed
        {
            add    => _view.OnWindowClosed += value;
            remove => _view.OnWindowClosed -= value;
        }

        public event System.Action<AppIconId> OnWindowFocused
        {
            add    => _view.OnWindowFocused += value;
            remove => _view.OnWindowFocused -= value;
        }

        public event System.Action<AppIconId, bool> OnWindowStateChanged
        {
            add    => _view.OnWindowStateChanged += value;
            remove => _view.OnWindowStateChanged -= value;
        }

        // ── Public API (called by DesktopPresenter and WindowManagerView) ─────────

        /// <summary>
        /// Opens a floating window for the specified app icon.
        /// Single-instance policy: if a window for this app is already open,
        /// brings it to front (and restores if minimized) instead of spawning a duplicate.
        /// </summary>
        /// <param name="appId">The app to open. Byte enum — zero allocation, no boxing.</param>
        public void OpenAppWindow(AppIconId appId)
        {
            // Single-instance guard: bring existing window to front / restore.
            if (_view.IsWindowOpen(appId))
            {
                _view.BringWindowToFront(appId);
                Debug.Log(
                    $"[WindowManagerPresenter] Window for {appId} already open — brought to front.");
                return;
            }

            // ── Pre-load backend data before opening ──────────────────────────────
            // For the Supplies window, forward the ShopItemUI array so the view
            // can wire SuppliesAppPresenter before the window becomes visible.
            if (appId == AppIconId.Shop)
            {
                // Expose the pre-allocated presenter array to the view.
                _view.ShopItems = _shopGridController != null
                    ? _shopGridController.GetPresenters()
                    : null;

                if (_view.ShopItems == null)
                {
                    Debug.LogWarning(
                        "[WindowManagerPresenter] ShopGridController not set or returned null. " +
                        "Assign ShopGridController on the WindowManagerView component. " +
                        "Supplies window will render with no items.");
                }
            }

            // Resolve title and dimensions from pre-allocated constants.
            ResolveWindowConfig(appId,
                out string title,
                out float  width,
                out float  height);

            _view.OpenWindow(title, appId, width, height);
        }

        /// <summary>
        /// Minimizes the window. Called by the WindowMinimizeBtn in WindowManagerView.
        /// </summary>
        public void OnMinimizeWindow(WindowHandle handle)
        {
            _view.MinimizeWindow(handle);
        }

        /// <summary>
        /// Toggles maximize state. Called by WindowMaximizeBtn in WindowManagerView.
        /// </summary>
        public void OnMaximizeWindow(WindowHandle handle)
        {
            _view.ToggleMaximize(handle);
        }

        /// <summary>
        /// Toggles minimize or restore on a window when its taskbar pill is clicked.
        /// </summary>
        public void ToggleMinimizeOrRestore(AppIconId appId)
        {
            if (_view.IsWindowMinimized(appId))
            {
                _view.RestoreWindow(appId);
            }
            else
            {
                var handle = _view.FindWindow(appId);
                if (handle.IsValid)
                {
                    _view.MinimizeWindow(handle);
                }
            }
        }

        /// <summary>
        /// Focuses and brings a window to front.
        /// </summary>
        public void FocusWindow(AppIconId appId)
        {
            _view.BringWindowToFront(appId);
        }

        /// <summary>
        /// Returns true if a window for the given app is currently open.
        /// </summary>
        public bool IsWindowOpen(AppIconId appId) => _view.IsWindowOpen(appId);

        /// <summary>
        /// Called by the Close button click handler wired in <see cref="WindowManagerView.OpenWindow"/>.
        /// Delegates to the view to dispose the app presenter and remove the window from hierarchy.
        /// </summary>
        public void OnCloseWindow(WindowHandle handle)
        {
            // CloseWindow disposes handle.AppPresenter BEFORE removing from hierarchy — LAW 4.
            _view.CloseWindow(handle);
        }

        // ── Private helpers ───────────────────────────────────────────────────────

        /// <summary>
        /// Resolves window title and dimensions for a given app.
        /// All values are pre-allocated constants — zero managed allocations.
        /// </summary>
        private static void ResolveWindowConfig(
            AppIconId    appId,
            out string   title,
            out float    width,
            out float    height)
        {
            switch (appId)
            {
                case AppIconId.Terminal:
                    title  = TITLE_TERMINAL;
                    width  = WIN_TERMINAL_W;
                    height = WIN_TERMINAL_H;
                    return;

                case AppIconId.Shop:
                    title  = TITLE_SHOP;
                    width  = WIN_SHOP_W;
                    height = WIN_SHOP_H;
                    return;

                case AppIconId.Workshop:
                    title  = TITLE_WORKSHOP;
                    width  = WIN_WORKSHOP_W;
                    height = WIN_WORKSHOP_H;
                    return;

                case AppIconId.Finances:
                    title  = TITLE_FINANCES;
                    width  = WIN_FINANCES_W;
                    height = WIN_FINANCES_H;
                    return;

                case AppIconId.Settings:
                    title  = TITLE_SETTINGS;
                    width  = WIN_SETTINGS_W;
                    height = WIN_SETTINGS_H;
                    return;

                case AppIconId.Bank:
                    title  = TITLE_BANK;
                    width  = WIN_BANK_W;
                    height = WIN_BANK_H;
                    return;

                default:
                    title  = TITLE_DEFAULT;
                    width  = WIN_DEFAULT_W;
                    height = WIN_DEFAULT_H;
                    return;
            }
        }
    }
}
