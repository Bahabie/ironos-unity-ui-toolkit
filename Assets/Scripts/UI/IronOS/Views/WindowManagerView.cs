using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Presenters;
using IronLegacy.Logistics;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Window data record — plain struct, fully blittable, no managed heap allocation.
    /// Tracks each open window's VisualElement handle, its owning app identity,
    /// and the live app presenter so it can be disposed when the window closes.
    /// </summary>
    public readonly struct WindowHandle
    {
        public readonly VisualElement Root;       // The WindowRoot VisualElement
        public readonly VisualElement Header;     // WindowHeader — drag handle
        public readonly VisualElement Content;    // WindowContent — app view host
        public readonly Button        MinimizeBtn; // The '–' button
        public readonly Button        MaximizeBtn; // The '□' button
        public readonly Button        CloseBtn;   // The 'X' button
        public readonly Label         TitleLabel;
        public readonly AppIconId     AppId;

        /// <summary>
        /// The live App Presenter injected into this window's content area.
        /// Disposed by <see cref="WindowManagerView.CloseWindow"/> before the
        /// VisualElement is removed from the hierarchy (LAW 4 compliance).
        /// May be null for windows with no app injection (e.g. Workshop stub).
        /// </summary>
        public readonly IDisposable AppPresenter;

        public WindowHandle(
            VisualElement root,
            VisualElement header,
            VisualElement content,
            Button        minimizeBtn,
            Button        maximizeBtn,
            Button        closeBtn,
            Label         titleLabel,
            AppIconId     appId,
            IDisposable   appPresenter = null)
        {
            Root         = root;
            Header       = header;
            Content      = content;
            MinimizeBtn  = minimizeBtn;
            MaximizeBtn  = maximizeBtn;
            CloseBtn     = closeBtn;
            TitleLabel   = titleLabel;
            AppId        = appId;
            AppPresenter = appPresenter;
        }

        public bool IsValid => Root != null;
    }

    /// <summary>
    /// Passive View for the IronOS Window Manager.
    ///
    /// Responsibilities:
    ///   • Clones <c>IronOS_WindowTemplate.uxml</c> into the DesktopArea each time
    ///     an app window is opened.
    ///   • Injects the correct App UXML (Supplies/Bank) into the window's
    ///     <c>WindowContent</c> VisualElement via <see cref="InjectApp"/>.
    ///   • Creates and initialises the App MVP triad (View + Presenter).
    ///   • Attaches <see cref="WindowDragger"/> to each cloned header.
    ///   • Disposes the App Presenter via <see cref="WindowHandle.AppPresenter"/>
    ///     before removing the window from the hierarchy (Lapsed Listener, LAW 4).
    ///
    /// Architecture invariants:
    ///   • ALL VisualElement queries (Q&lt;&gt;) happen inside <see cref="BindUIElements"/>
    ///     or immediately after CloneTree() — no per-frame Q&lt;&gt; calls.
    ///   • Window dragging is Zero-GC: <see cref="WindowDragger"/> uses only stack
    ///     value types on the PointerMoveEvent hot path.
    ///
    /// LAW 1: Inherits [RequireComponent(typeof(UIDocument))] from BaseView — no PanelRenderer.
    /// LAW 4: AppPresenter.Dispose() called before VisualElement.RemoveFromHierarchy().
    /// </summary>
    public sealed class WindowManagerView : BaseView<WindowManagerPresenter>
    {
        // ── Serialized fields ─────────────────────────────────────────────────────

        [SerializeField]
        [Tooltip("The IronOS_WindowTemplate.uxml asset. Assign in Inspector.")]
        private UnityEngine.UIElements.VisualTreeAsset _windowTemplate;

        [SerializeField]
        [Tooltip("App_Supplies.uxml — injected into Shop/Supplies window content.")]
        private UnityEngine.UIElements.VisualTreeAsset _appSuppliesTemplate;

        [SerializeField]
        [Tooltip("App_Finances.uxml — injected into Finances window content.")]
        private UnityEngine.UIElements.VisualTreeAsset _appFinancesTemplate;

        [SerializeField]
        [Tooltip("App_Workshop.uxml — injected into Workshop window content.")]
        private UnityEngine.UIElements.VisualTreeAsset _appWorkshopTemplate;

        [SerializeField]
        [Tooltip("App_Settings.uxml — injected into Settings window content.")]
        private UnityEngine.UIElements.VisualTreeAsset _appSettingsTemplate;

        [SerializeField]
        [Tooltip("App_Bank.uxml / IronOS_KioskBank.uxml — injected into Bank window content.")]
        private UnityEngine.UIElements.VisualTreeAsset _appBankTemplate;

        [SerializeField]
        [Tooltip("Optional reference to the scene's ShopGridController. Forwarded to WindowManagerPresenter.")]
        private ShopGridController _shopGridController;

        // ── Window State & Event Hooks (Phase 3.6d) ───────────────────────────────
        private sealed class WindowStateRecord
        {
            public WindowHandle Handle;
            public bool IsMinimized;
            public bool IsMaximized;
            public float RestoredLeft;
            public float RestoredTop;
            public float RestoredWidth;
            public float RestoredHeight;
        }

        private readonly Dictionary<AppIconId, WindowStateRecord> _windowStates = new Dictionary<AppIconId, WindowStateRecord>();

        public event Action<AppIconId, string> OnWindowOpened;
        public event Action<AppIconId> OnWindowClosed;
        public event Action<AppIconId> OnWindowFocused;
        public event Action<AppIconId, bool> OnWindowStateChanged;

        // ── Cached VisualElement reference ────────────────────────────────────────

        // The DesktopArea container from the Desktop UIDocument — windows are
        // parented here so they stack above icons but below the taskbar.
        // Set by the DesktopView after its own BindUIElements completes.
        private VisualElement _desktopArea;

        // ── Open window list ──────────────────────────────────────────────────────
        // Fixed-capacity list — pre-allocated to max concurrent windows.
        // List<T> used here because window count is bounded (≤ 8 open at once)
        // and allocation happens at open-time, not on the drag hot-path.
        private readonly List<WindowHandle> _openWindows = new List<WindowHandle>(8);

        // ── Default window spawn positions ────────────────────────────────────────
        // Stagger each new window 32px down-right from the previous to prevent
        // full overlap. Wrapped modulo to keep within a reasonable cascade range.
        private static readonly Vector2 s_spawnOrigin = new Vector2(120f, 60f);
        private static readonly Vector2 s_spawnStep   = new Vector2(32f, 32f);
        private const int k_maxCascadeSteps = 8;

        // Tracks how many windows have been opened in this session for stagger.
        private int _spawnCounter;

        // ── BaseView<TPresenter> contract ─────────────────────────────────────────

        /// <inheritdoc/>
        protected override WindowManagerPresenter CreatePresenter()
            => new WindowManagerPresenter(this, _shopGridController);

        /// <inheritdoc/>
        /// <remarks>
        /// WindowManagerView has no named elements in its own UIDocument —
        /// it lives on the same UIDocument as DesktopView (DesktopArea is injected
        /// via <see cref="SetDesktopArea"/>). BindUIElements is still required by
        /// the base class; we only perform the LAW 3 assertion here.
        /// </remarks>
        protected override void BindUIElements(VisualElement root)
        {
            // LAW 3: assert tree is not silently empty.
            if (root == null || root.childCount == 0)
            {
                Debug.LogWarning(
                    "[WindowManagerView] BindUIElements — root is empty. " +
                    "WindowManager relies on SetDesktopArea() for its container. " +
                    "This is expected when WindowManagerView shares the Desktop UIDocument.", this);
                // Not an error — WindowManagerView uses the shared desktop UIDocument.
                // The presenter will still initialize; windows inject into _desktopArea.
            }
        }

        // ── Presenter access for cross-view wiring ────────────────────────────────

        /// <summary>
        /// Exposes the <see cref="WindowManagerPresenter"/> so <see cref="DesktopView"/>
        /// can inject it into <see cref="DesktopPresenter"/> during <c>CreatePresenter()</c>.
        /// Lazily instantiates the presenter if accessed before OnEnable().
        /// </summary>
        public WindowManagerPresenter Presenter
        {
            get
            {
                if (_presenter == null)
                {
                    _presenter = CreatePresenter();
                }
                return _presenter;
            }
        }

        // ── Public imperative API (called by WindowManagerPresenter ONLY) ─────────

        /// <summary>
        /// Injects the DesktopArea VisualElement from the Desktop UIDocument.
        /// MUST be called by <see cref="DesktopView"/> after its own BindUIElements.
        /// Windows are cloned as children of this container.
        /// </summary>
        public void SetDesktopArea(VisualElement desktopArea)
        {
            _desktopArea = desktopArea;
        }

        /// <summary>
        /// Exposes the ShopItemUI array for Supplies window injection.
        /// Set by <see cref="WindowManagerPresenter"/> from its injected
        /// <c>ShopGridController</c> reference.
        /// </summary>
        public ShopItemUI[] ShopItems { get; set; }

        /// <summary>
        /// Clones <c>IronOS_WindowTemplate.uxml</c>, wires all events, attaches
        /// <see cref="WindowDragger"/> to the header, injects the correct app sub-view
        /// into <c>WindowContent</c>, and adds the window to <c>_desktopArea</c>.
        /// </summary>
        /// <param name="title">Window title bar text (pre-allocated const string).</param>
        /// <param name="appId">App identity used to track which app owns the window.</param>
        /// <param name="width">Initial window width in pixels.</param>
        /// <param name="height">Initial window height in pixels.</param>
        /// <returns>The populated <see cref="WindowHandle"/>, or default if creation failed.</returns>
        public WindowHandle OpenWindow(string title, AppIconId appId, float width, float height)
        {
            if (_windowTemplate == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _windowTemplate is null. " +
                    "Assign IronOS_WindowTemplate.uxml in the Inspector.", this);
                return default;
            }

            if (_desktopArea == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _desktopArea is null. " +
                    "Call SetDesktopArea() from DesktopView.BindUIElements().", this);
                return default;
            }

            // ── Clone the window template ─────────────────────────────────────────
            // CloneTree returns a TemplateContainer; we unwrap its first child
            // (WindowRoot) and add it directly to the desktop area so absolute
            // positioning works relative to the panel, not a TemplateContainer.
            var container = new VisualElement();
            _windowTemplate.CloneTree(container);

            if (container.childCount == 0)
            {
                Debug.LogError(
                    "[WindowManagerView] CloneTree produced empty container — " +
                    "UXML parse error in IronOS_WindowTemplate.uxml (check xmlns:xsi). LAW 3.", this);
                return default;
            }

            // The first child is the WindowRoot VisualElement defined in the UXML.
            VisualElement windowRoot = container[0];

            // Re-parent directly into desktopArea so style.left/top are relative to it.
            container.Remove(windowRoot);
            _desktopArea.Add(windowRoot);

            // ── Query sub-elements (ONE-TIME, immediately post-clone) ─────────────
            var header      = windowRoot.Q<VisualElement>("WindowHeader");
            var content     = windowRoot.Q<VisualElement>("WindowContent");
            var minimizeBtn = windowRoot.Q<Button>("WindowMinimizeBtn");
            var maximizeBtn = windowRoot.Q<Button>("WindowMaximizeBtn");
            var closeBtn    = windowRoot.Q<Button>("WindowCloseBtn");
            var titleLabel  = windowRoot.Q<Label>("WindowTitle");

            if (header == null || content == null || closeBtn == null || titleLabel == null)
            {
                Debug.LogError(
                    "[WindowManagerView] One or more named elements not found in cloned window. " +
                    "Verify IronOS_WindowTemplate.uxml element names are unchanged.", this);
                return default;
            }

            // ── Set window geometry (absolute position, size) ─────────────────────
            int cascade = _spawnCounter % k_maxCascadeSteps;
            float spawnX = s_spawnOrigin.x + cascade * s_spawnStep.x;
            float spawnY = s_spawnOrigin.y + cascade * s_spawnStep.y;
            _spawnCounter++;

            windowRoot.style.position = Position.Absolute;
            windowRoot.style.left     = spawnX;
            windowRoot.style.top      = spawnY;
            windowRoot.style.width    = width;
            windowRoot.style.height   = height;

            // ── Set window title (pre-allocated string — Zero-GC) ─────────────────
            titleLabel.text = title;

            // ── Attach WindowDragger to the header ────────────────────────────────
            // One manipulator instance per window — allocated at open-time only.
            header.AddManipulator(new WindowDragger());

            // ── Wire Z-sort: bring to front on any pointer-down on the window ─────
            // Named instance method avoids delegate allocation on wire-up.
            windowRoot.RegisterCallback<PointerDownEvent>(OnWindowPointerDown, TrickleDown.TrickleDown);

            // ── Inject the app sub-view into WindowContent ────────────────────────
            // Creates the App MVP triad and stores the presenter for disposal on close.
            IDisposable appPresenter = InjectApp(appId, content);

            // ── Wire window control buttons → presenter ───────────────────────────
            var handle = new WindowHandle(windowRoot, header, content, minimizeBtn, maximizeBtn, closeBtn, titleLabel, appId, appPresenter);
            _openWindows.Add(handle);

            var stateRecord = new WindowStateRecord
            {
                Handle = handle,
                IsMinimized = false,
                IsMaximized = false,
                RestoredLeft = spawnX,
                RestoredTop = spawnY,
                RestoredWidth = width,
                RestoredHeight = height
            };
            _windowStates[appId] = stateRecord;

            if (minimizeBtn != null)
                minimizeBtn.clicked += () => _presenter?.OnMinimizeWindow(handle);

            if (maximizeBtn != null)
                maximizeBtn.clicked += () => _presenter?.OnMaximizeWindow(handle);

            closeBtn.clicked += () => _presenter?.OnCloseWindow(handle);

            // Bring newly opened window to front.
            windowRoot.BringToFront();

            OnWindowOpened?.Invoke(appId, title);
            OnWindowFocused?.Invoke(appId);

            Debug.Log(
                $"[WindowManagerView] Opened window '{title}' (app={appId}) " +
                $"at ({spawnX:F0},{spawnY:F0}) size={width}×{height} " +
                $"appPresenter={(appPresenter != null ? appPresenter.GetType().Name : "none")}.", this);

            return handle;
        }

        /// <summary>
        /// Disposes the App Presenter (unsubscribing all events — LAW 4), then
        /// removes the window from the visual tree and from the open-windows list.
        /// Called by <see cref="WindowManagerPresenter.OnCloseWindow"/>.
        /// </summary>
        public void CloseWindow(WindowHandle handle)
        {
            if (!handle.IsValid) return;

            // ── LAW 4: Dispose app presenter FIRST — before hierarchy removal ─────
            // This guarantees all event subscriptions (OrderManager, ShopItemUI) are
            // cleaned up while the VisualElement is still technically in the panel.
            if (handle.AppPresenter != null)
            {
                handle.AppPresenter.Dispose();
                Debug.Log(
                    $"[WindowManagerView] Disposed AppPresenter for window (app={handle.AppId}).");
            }

            // Remove from visual tree — VisualElement.RemoveFromHierarchy() is O(1).
            handle.Root.RemoveFromHierarchy();

            // Remove from tracking list — O(n) scan, n ≤ 8.
            for (int i = _openWindows.Count - 1; i >= 0; i--)
            {
                if (_openWindows[i].Root == handle.Root)
                {
                    _openWindows.RemoveAt(i);
                    break;
                }
            }

            _windowStates.Remove(handle.AppId);
            OnWindowClosed?.Invoke(handle.AppId);

            Debug.Log($"[WindowManagerView] Closed window (app={handle.AppId}).");
        }

        /// <summary>Minimizes the window (display: none) and notifies listeners.</summary>
        public void MinimizeWindow(WindowHandle handle)
        {
            if (!handle.IsValid) return;
            handle.Root.style.display = DisplayStyle.None;
            if (_windowStates.TryGetValue(handle.AppId, out var state))
            {
                state.IsMinimized = true;
            }
            OnWindowStateChanged?.Invoke(handle.AppId, true);
        }

        /// <summary>Restores a minimized window to visible and brings to front.</summary>
        public void RestoreWindow(AppIconId appId)
        {
            if (_windowStates.TryGetValue(appId, out var state) && state.Handle.IsValid)
            {
                state.Handle.Root.style.display = DisplayStyle.Flex;
                state.IsMinimized = false;
                state.Handle.Root.BringToFront();
                OnWindowStateChanged?.Invoke(appId, false);
                OnWindowFocused?.Invoke(appId);
            }
        }

        /// <summary>Returns true if the window for appId is currently open and minimized.</summary>
        public bool IsWindowMinimized(AppIconId appId)
        {
            return _windowStates.TryGetValue(appId, out var state) && state.IsMinimized;
        }

        /// <summary>Toggles a window between normal size/position and full desktop area.</summary>
        public void ToggleMaximize(WindowHandle handle)
        {
            if (!handle.IsValid || !_windowStates.TryGetValue(handle.AppId, out var state)) return;

            if (!state.IsMaximized)
            {
                // Cache current bounds before maximizing
                state.RestoredLeft   = handle.Root.resolvedStyle.left;
                state.RestoredTop    = handle.Root.resolvedStyle.top;
                state.RestoredWidth  = handle.Root.resolvedStyle.width;
                state.RestoredHeight = handle.Root.resolvedStyle.height;

                handle.Root.style.left   = 0f;
                handle.Root.style.top    = 0f;
                handle.Root.style.width  = Length.Percent(100);
                handle.Root.style.height = Length.Percent(100);
                handle.Root.AddToClassList("iron-window-floating--maximized");
                state.IsMaximized = true;
            }
            else
            {
                // Restore previous bounds
                handle.Root.style.left   = state.RestoredLeft;
                handle.Root.style.top    = state.RestoredTop;
                handle.Root.style.width  = state.RestoredWidth;
                handle.Root.style.height = state.RestoredHeight;
                handle.Root.RemoveFromClassList("iron-window-floating--maximized");
                state.IsMaximized = false;
            }

            handle.Root.BringToFront();
            OnWindowFocused?.Invoke(handle.AppId);
        }

        /// <summary>Brings a window to the front, unminimizing if needed.</summary>
        public void BringWindowToFront(AppIconId appId)
        {
            if (_windowStates.TryGetValue(appId, out var state) && state.Handle.IsValid)
            {
                if (state.IsMinimized)
                {
                    state.Handle.Root.style.display = DisplayStyle.Flex;
                    state.IsMinimized = false;
                    OnWindowStateChanged?.Invoke(appId, false);
                }
                state.Handle.Root.BringToFront();
                OnWindowFocused?.Invoke(appId);
            }
        }

        /// <summary>
        /// Returns the currently open window for the given app, or an invalid handle
        /// if no window for that app is open. O(n) scan, n ≤ 8.
        /// </summary>
        public WindowHandle FindWindow(AppIconId appId)
        {
            for (int i = 0; i < _openWindows.Count; i++)
            {
                if (_openWindows[i].AppId == appId)
                    return _openWindows[i];
            }
            return default;
        }

        /// <summary>Returns true if any window is currently open for <paramref name="appId"/>.</summary>
        public bool IsWindowOpen(AppIconId appId) => FindWindow(appId).IsValid;

        // ── Private: App injection pipeline ──────────────────────────────────────

        /// <summary>
        /// Constructs the App MVP triad for the given <paramref name="appId"/> and
        /// injects the cloned UXML into <paramref name="windowContent"/>.
        ///
        /// Returns the live <see cref="IDisposable"/> App Presenter so it can be
        /// stored on the <see cref="WindowHandle"/> and disposed on close (LAW 4).
        /// Returns null for apps without a dedicated sub-view (e.g. Workshop stub).
        /// </summary>
        private IDisposable InjectApp(AppIconId appId, VisualElement windowContent)
        {
            switch (appId)
            {
                case AppIconId.Shop:
                    return InjectSuppliesApp(windowContent);

                case AppIconId.Finances:
                    return InjectFinancesApp(windowContent);

                case AppIconId.Workshop:
                    return InjectWorkshopApp(windowContent);

                case AppIconId.Settings:
                    return InjectSettingsApp(windowContent);

                case AppIconId.Bank:
                    return InjectBankApp(windowContent);

                default:
                    var stub = new Label("App Not Found");
                    stub.style.color          = new StyleColor(new Color32(148, 163, 184, 255)); // slate-400
                    stub.style.fontSize       = 13;
                    stub.style.unityTextAlign = TextAnchor.MiddleCenter;
                    stub.style.flexGrow       = 1;
                    windowContent.Add(stub);
                    return null;
            }
        }

        /// <summary>
        /// Injects the Supplies app: clones App_Supplies.uxml, creates
        /// <see cref="SuppliesAppView"/> and <see cref="SuppliesAppPresenter"/>,
        /// calls Initialize(), and returns the presenter as <see cref="IDisposable"/>.
        /// </summary>
        private IDisposable InjectSuppliesApp(VisualElement windowContent)
        {
            if (_appSuppliesTemplate == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _appSuppliesTemplate is null. " +
                    "Assign App_Supplies.uxml in the Inspector.", this);
                return null;
            }

            // ShopItems is set by WindowManagerPresenter from the injected ShopGridController.
            var view      = new SuppliesAppView(windowContent, _appSuppliesTemplate);
            var presenter = new SuppliesAppPresenter(view, ShopItems);
            presenter.Initialize();

            Debug.Log("[WindowManagerView] Supplies app injected and initialized.");
            return presenter;
        }

        /// <summary>
        /// Injects the Finances app: clones App_Finances.uxml, creates
        /// <see cref="FinancesAppView"/> and <see cref="FinancesAppPresenter"/>,
        /// calls Initialize(), and returns the presenter as <see cref="IDisposable"/>.
        /// </summary>
        private IDisposable InjectFinancesApp(VisualElement windowContent)
        {
            if (_appFinancesTemplate == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _appFinancesTemplate is null. " +
                    "Assign App_Finances.uxml in the Inspector.", this);
                return null;
            }

            var view      = new FinancesAppView(windowContent, _appFinancesTemplate);
            var presenter = new FinancesAppPresenter(view);
            presenter.Initialize();

            Debug.Log("[WindowManagerView] Finances app injected and initialized.");
            return presenter;
        }

        /// <summary>
        /// Injects the Workshop app: clones App_Workshop.uxml, creates
        /// <see cref="WorkshopAppView"/> and <see cref="WorkshopAppPresenter"/>,
        /// calls Initialize(), and returns the presenter as <see cref="IDisposable"/>.
        /// </summary>
        private IDisposable InjectWorkshopApp(VisualElement windowContent)
        {
            if (_appWorkshopTemplate == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _appWorkshopTemplate is null. " +
                    "Assign App_Workshop.uxml in the Inspector.", this);
                return null;
            }

            var view      = new WorkshopAppView(windowContent, _appWorkshopTemplate);
            var presenter = new WorkshopAppPresenter(view);
            presenter.Initialize();

            Debug.Log("[WindowManagerView] Workshop app injected and initialized.");
            return presenter;
        }

        /// <summary>
        /// Injects the Settings app: clones App_Settings.uxml, creates
        /// <see cref="SettingsAppView"/> and <see cref="SettingsAppPresenter"/>,
        /// calls Initialize(), and returns the presenter as <see cref="IDisposable"/>.
        /// </summary>
        private IDisposable InjectSettingsApp(VisualElement windowContent)
        {
            if (_appSettingsTemplate == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _appSettingsTemplate is null. " +
                    "Assign App_Settings.uxml in the Inspector.", this);
                return null;
            }

            var view      = new SettingsAppView(windowContent, _appSettingsTemplate);
            var presenter = new SettingsAppPresenter(view);
            presenter.Initialize();

            Debug.Log("[WindowManagerView] Settings app injected and initialized.");
            return presenter;
        }

        /// <summary>
        /// Injects the Bank app: clones App_Bank.uxml or IronOS_KioskBank.uxml, creates
        /// <see cref="BankAppView"/> and <see cref="BankAppPresenter"/>,
        /// calls Initialize(), and returns the presenter as <see cref="IDisposable"/>.
        /// </summary>
        private IDisposable InjectBankApp(VisualElement windowContent)
        {
            var template = _appBankTemplate;
#if UNITY_EDITOR
            if (template == null)
            {
                template = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml")
                        ?? UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Scripts/UI/IronOS/UXML/App_Bank.uxml");
            }
#endif
            if (template == null)
            {
                Debug.LogError(
                    "[WindowManagerView] _appBankTemplate is null. " +
                    "Assign App_Bank.uxml or IronOS_KioskBank.uxml in the Inspector.", this);
                return null;
            }

            var view      = new BankAppView(windowContent, template);
            var presenter = new BankAppPresenter(view);
            presenter.Initialize();

            Debug.Log("[WindowManagerView] Bank app injected and initialized.");
            return presenter;
        }

        // ── Private event handlers ────────────────────────────────────────────────

        /// <summary>
        /// Brings any window to front when the user clicks anywhere on it.
        /// Fires in TrickleDown phase so it processes before child elements.
        /// Zero-GC: PointerDownEvent is a pooled struct — no allocation.
        /// </summary>
        private void OnWindowPointerDown(PointerDownEvent evt)
        {
            // target is the WindowRoot (registered via TrickleDown on it).
            var root = evt.currentTarget as VisualElement;
            if (root == null) return;

            root.BringToFront();

            for (int i = 0; i < _openWindows.Count; i++)
            {
                if (_openWindows[i].Root == root)
                {
                    OnWindowFocused?.Invoke(_openWindows[i].AppId);
                    break;
                }
            }
            // Do NOT stop propagation — child elements (close btn, header) still need it.
        }
    }
}
