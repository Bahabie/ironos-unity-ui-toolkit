using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Presenters;
using IronLegacy.UI.IronOS.Core;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Concrete Passive View for the IronOS Desktop Metaphor screen.
    ///
    /// Architecture invariants (enforced by BaseView&lt;TPresenter&gt;):
    ///   • ALL VisualElement references are queried ONCE in <see cref="BindUIElements"/>.
    ///     No Q&lt;&gt; calls are permitted outside that method (Zero-GC hot-path rule).
    ///   • This class contains ZERO business logic. All interaction events are
    ///     forwarded to <see cref="DesktopPresenter"/> immediately.
    ///   • Public setter methods are the sole interface surface — the presenter
    ///     pushes state; the view never pulls it.
    ///
    /// LAW 4 COMPLIANCE: OnEnable (inherited from BaseView) checks
    ///   <c>_root.panel != null</c> and calls InitializeMVP() synchronously when
    ///   the panel is already attached — no race condition window.
    ///
    /// LAW 1 COMPLIANCE: Requires UIDocument (not PanelRenderer).
    ///
    /// Requires: UIDocument with IronOS_Desktop.uxml as the source asset.
    /// </summary>
    public sealed class DesktopView : BaseView<DesktopPresenter>
    {
        // ── Cached VisualElement references (queried ONCE in BindUIElements) ────

        // Taskbar
        private Button             _startButton;
        private Label              _clockLabel;
        private VisualElement      _taskbarAppSlots;
        private Label              _taskNotificationLabel;
        private CurrencyLabelGroup _taskbarBalanceGroup;

        // Start Menu Overlay
        private VisualElement _startMenuOverlay;
        private Label         _startMenuCleanStatus;
        private Button        _startMenuExitBtn;
        private VisualElement _startMenuItemTerminal;
        private VisualElement _startMenuItemShop;
        private VisualElement _startMenuItemWorkshop;
        private VisualElement _startMenuItemFinances;
        private VisualElement _startMenuItemSettings;
        private VisualElement _startMenuItemBank;

        // Taskbar Pill cache: appId -> VisualElement
        private readonly System.Collections.Generic.Dictionary<AppIconId, VisualElement> _taskbarPills =
            new System.Collections.Generic.Dictionary<AppIconId, VisualElement>();

        // App icons on desktop
        private VisualElement _iconTerminal;
        private VisualElement _iconShop;
        private VisualElement _iconWorkshop;
        private VisualElement _iconFinances;
        private VisualElement _iconSettings;
        private VisualElement _iconBank;

        // The DesktopArea container — shared with WindowManagerView so windows
        // are parented into the same layer and respect the taskbar boundary.
        private VisualElement _desktopArea;

        // ── Serialized Inspector references ──────────────────────────────────────

        [SerializeField]
        [Tooltip("Assign the WindowManagerView component (on the same or sibling GameObject). " +
                 "DesktopView shares its DesktopArea with WindowManagerView after BindUIElements.")]
        private WindowManagerView _windowManagerView;

        // ── BaseView<TPresenter> contract ────────────────────────────────────────

        /// <inheritdoc/>
        protected override DesktopPresenter CreatePresenter()
        {
            // Pass WindowManagerPresenter so DesktopPresenter can delegate
            // app-icon clicks → window open/focus.
            WindowManagerPresenter wmp = _windowManagerView != null
                ? _windowManagerView.Presenter
                : null;

            return new DesktopPresenter(this, wmp);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Called ONCE per panel attachment by BaseView after the UXML tree is confirmed
        /// populated (childCount &gt; 0). All Q&lt;&gt; calls MUST live exclusively here.
        /// </remarks>
        protected override void BindUIElements(VisualElement root)
        {
            // ── LAW 3 assertion: confirm the visual tree is not silently empty ──────
            if (root == null || root.childCount == 0)
            {
                Debug.LogError(
                    "[DesktopView] BindUIElements — rootVisualElement is empty. " +
                    "UXML XML namespace error or corrupt asset. " +
                    "Verify xmlns:xsi is declared on the root <ui:UXML> element (LAW 3).", this);
                return;
            }

            Debug.Log(
                $"[DesktopView] BindUIElements — childCount={root.childCount}, " +
                $"firstChild={root[0].name}", this);

            // ── Safety: force layout dimensions in case USS fails ────────────────
            root.style.position        = Position.Absolute;
            root.style.width           = Length.Percent(100);
            root.style.height          = Length.Percent(100);

            // ── Taskbar elements ─────────────────────────────────────────────────
            _startButton           = root.Q<Button>("TaskbarStartButton");
            _clockLabel            = root.Q<Label>("TaskbarClock");
            _taskbarAppSlots       = root.Q<VisualElement>("TaskbarAppSlots");
            _taskNotificationLabel = root.Q<Label>("TaskNotificationLabel");

            var balanceHigh        = root.Q<Label>("TaskbarBalanceHigh");
            var balanceComma       = root.Q<Label>("TaskbarBalanceComma");
            var balanceLow         = root.Q<Label>("TaskbarBalanceLow");
            _taskbarBalanceGroup   = new CurrencyLabelGroup(balanceHigh, balanceComma, balanceLow);

            // ── Start Menu Overlay elements ──────────────────────────────────────
            _startMenuOverlay      = root.Q<VisualElement>("StartMenuOverlay");
            _startMenuCleanStatus  = root.Q<Label>("StartMenuCleanStatus");
            _startMenuExitBtn      = root.Q<Button>("StartMenuExitBtn");
            _startMenuItemTerminal = root.Q<VisualElement>("StartMenuItem_Terminal");
            _startMenuItemShop     = root.Q<VisualElement>("StartMenuItem_Shop");
            _startMenuItemWorkshop = root.Q<VisualElement>("StartMenuItem_Workshop");
            _startMenuItemFinances = root.Q<VisualElement>("StartMenuItem_Finances");
            _startMenuItemSettings = root.Q<VisualElement>("StartMenuItem_Settings");
            _startMenuItemBank     = root.Q<VisualElement>("StartMenuItem_Bank");


            // ── Cache DesktopArea — shared with WindowManagerView ─────────────────
            _desktopArea = root.Q<VisualElement>("DesktopArea");

            // Share DesktopArea with WindowManagerView so cloned windows are parented
            // into the same VisualElement layer as the icons (above background, below taskbar).
            if (_windowManagerView != null && _desktopArea != null)
            {
                _windowManagerView.SetDesktopArea(_desktopArea);
            }
            else if (_windowManagerView != null && _desktopArea == null)
            {
                Debug.LogWarning(
                    "[DesktopView] DesktopArea element not found in UXML — " +
                    "WindowManagerView cannot receive a container. " +
                    "Verify 'DesktopArea' name in IronOS_Desktop.uxml.", this);
            }

            // ── Wire start button click → presenter ──────────────────────────────
            if (_startButton != null) _startButton.clicked += OnStartButtonClicked;

            // ── Wire start menu controls ─────────────────────────────────────────
            if (_startMenuExitBtn != null)
                _startMenuExitBtn.clicked += () => _presenter?.OnExitTerminalPressed();

            _startMenuItemTerminal?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Terminal); });
            _startMenuItemShop?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Shop); });
            _startMenuItemWorkshop?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Workshop); });
            _startMenuItemFinances?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Finances); });
            _startMenuItemSettings?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Settings); });
            _startMenuItemBank?.RegisterCallback<ClickEvent>(_ => { SetStartMenuOpen(false); _presenter?.OnIconClicked(AppIconId.Bank); });

            // Dismiss start menu when user clicks anywhere on the desktop area
            _desktopArea?.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (IsStartMenuOpen())
                    SetStartMenuOpen(false);
            });

            // ── Desktop App Icon click events → presenter ───────────────────────
            _iconTerminal = root.Q<VisualElement>("AppIcon_Terminal");
            _iconShop     = root.Q<VisualElement>("AppIcon_Shop");
            _iconWorkshop = root.Q<VisualElement>("AppIcon_Workshop");
            _iconFinances = root.Q<VisualElement>("AppIcon_Finances");
            _iconSettings = root.Q<VisualElement>("AppIcon_Settings");
            _iconBank     = root.Q<VisualElement>("AppIcon_Bank");

            _iconTerminal?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Terminal));
            _iconShop?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Shop));
            _iconWorkshop?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Workshop));
            _iconFinances?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Finances));
            _iconSettings?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Settings));
            _iconBank?.RegisterCallback<ClickEvent>(_ => _presenter?.OnIconClicked(AppIconId.Bank));
        }

        // ── Private click handlers (instance methods — zero lambda allocation) ───

        private void OnStartButtonClicked() => _presenter?.OnStartPressed();

        // ── Public imperative API: Start Menu ────────────────────────────────────

        public void ToggleStartMenu() => SetStartMenuOpen(!IsStartMenuOpen());

        public void SetStartMenuOpen(bool open)
        {
            if (_startMenuOverlay == null) return;
            if (open)
            {
                _startMenuOverlay.RemoveFromClassList("start-menu--hidden");
                _startMenuOverlay.AddToClassList("start-menu--open");
            }
            else
            {
                _startMenuOverlay.RemoveFromClassList("start-menu--open");
                _startMenuOverlay.AddToClassList("start-menu--hidden");
            }
        }

        public bool IsStartMenuOpen()
        {
            return _startMenuOverlay != null && _startMenuOverlay.ClassListContains("start-menu--open");
        }

        public void SetWorkshopCleanStatus(bool isClean)
        {
            if (_startMenuCleanStatus == null) return;
            _startMenuCleanStatus.text = isClean ? "WORKSHOP: CLEAN" : "WORKSHOP: DIRTY";
            _startMenuCleanStatus.RemoveFromClassList(isClean ? "start-menu__status-badge--dirty" : "start-menu__status-badge--clean");
            _startMenuCleanStatus.AddToClassList(isClean ? "start-menu__status-badge--clean" : "start-menu__status-badge--dirty");
        }

        // ── Public imperative API: Taskbar Pills ─────────────────────────────────

        public void AddOrUpdateTaskbarPill(AppIconId appId, string title, System.Action onClick)
        {
            if (_taskbarAppSlots == null) return;

            if (_taskbarPills.TryGetValue(appId, out var existingPill))
            {
                var label = existingPill.Q<Label>();
                if (label != null) label.text = title;
                return;
            }

            var pill = new VisualElement();
            pill.AddToClassList("taskbar-pill");

            var dot = new VisualElement();
            dot.AddToClassList("taskbar-pill__dot");
            string glyphClass = GetGlyphClass(appId);
            if (!string.IsNullOrEmpty(glyphClass))
                dot.AddToClassList(glyphClass);
            pill.Add(dot);

            var titleLabel = new Label(title);
            titleLabel.AddToClassList("taskbar-pill__label");
            pill.Add(titleLabel);

            pill.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());

            _taskbarAppSlots.Add(pill);
            _taskbarPills[appId] = pill;
        }

        public void RemoveTaskbarPill(AppIconId appId)
        {
            if (_taskbarPills.TryGetValue(appId, out var pill))
            {
                pill.RemoveFromHierarchy();
                _taskbarPills.Remove(appId);
            }
        }

        public void SetTaskbarPillState(AppIconId appId, bool isFocused, bool isMinimized)
        {
            if (!_taskbarPills.TryGetValue(appId, out var pill)) return;

            if (isFocused && !isMinimized)
                pill.AddToClassList("taskbar-pill--active");
            else
                pill.RemoveFromClassList("taskbar-pill--active");

            if (isMinimized)
                pill.AddToClassList("taskbar-pill--minimized");
            else
                pill.RemoveFromClassList("taskbar-pill--minimized");
        }

        private static string GetGlyphClass(AppIconId appId) => appId switch
        {
            AppIconId.Terminal => "desktop-icon__glyph--terminal",
            AppIconId.Shop     => "desktop-icon__glyph--shop",
            AppIconId.Workshop => "desktop-icon__glyph--workshop",
            AppIconId.Finances => "desktop-icon__glyph--finances",
            AppIconId.Settings => "desktop-icon__glyph--settings",
            AppIconId.Bank     => "desktop-icon__glyph--bank",
            _                  => string.Empty,
        };

        // ── Public imperative API (called by DesktopPresenter ONLY) ─────────────

        /// <summary>
        /// Updates the taskbar digital clock label.
        /// <paramref name="cachedTimeString"/> MUST be a pre-formatted, pre-allocated
        /// string reference — never a runtime-concatenated or interpolated string.
        /// Callers should use <see cref="Core.ZeroAllocStringCache"/> or equivalent
        /// pre-allocated time string buffers (Zero-GC contract).
        /// </summary>
        public void SetClockText(string cachedTimeString)
        {
            if (_clockLabel != null)
                _clockLabel.text = cachedTimeString;
        }

        /// <summary>
        /// Shows or hides the taskbar delivery notification label.
        /// Zero allocation: mutates CSS class list directly.
        /// </summary>
        public void SetTaskNotificationVisible(bool visible, string message = null)
        {
            if (_taskNotificationLabel == null) return;

            if (!string.IsNullOrEmpty(message))
            {
                _taskNotificationLabel.text = message;
            }

            if (visible)
            {
                _taskNotificationLabel.RemoveFromClassList("taskbar__task-notification--hidden");
            }
            else
            {
                _taskNotificationLabel.AddToClassList("taskbar__task-notification--hidden");
            }
        }

        /// <summary>
        /// Updates the taskbar treasury balance display using the Zero-GC CurrencyLabelGroup.
        /// Zero managed heap allocations for values up to $9,999,999.
        /// </summary>
        public void UpdateBalance(int balance)
        {
            _taskbarBalanceGroup.SetAmount(balance);
        }

        /// <summary>
        /// Highlights the specified app icon with the active CSS class.
        /// Clears the previously active icon first (O(1) class mutation, zero allocation).
        /// Pass <see cref="AppIconId.None"/> to clear all highlights.
        /// </summary>
        public void SetActiveIcon(AppIconId activeId)
        {
            _iconTerminal?.RemoveFromClassList("desktop-icon--active");
            _iconShop?.RemoveFromClassList("desktop-icon--active");
            _iconWorkshop?.RemoveFromClassList("desktop-icon--active");
            _iconFinances?.RemoveFromClassList("desktop-icon--active");
            _iconSettings?.RemoveFromClassList("desktop-icon--active");
            _iconBank?.RemoveFromClassList("desktop-icon--active");

            var icon = activeId switch
            {
                AppIconId.Terminal => _iconTerminal,
                AppIconId.Shop     => _iconShop,
                AppIconId.Workshop => _iconWorkshop,
                AppIconId.Finances => _iconFinances,
                AppIconId.Settings => _iconSettings,
                AppIconId.Bank     => _iconBank,
                _                  => null,
            };
            icon?.AddToClassList("desktop-icon--active");
        }

    }

    /// <summary>
    /// Identifier enum for Desktop app icons.
    /// Byte-sized to remain blittable and cache-line-friendly.
    /// </summary>
    public enum AppIconId : byte
    {
        None      = 0,
        Terminal  = 1,
        Shop      = 2,
        Workshop  = 3,
        Finances  = 4,
        Settings  = 5,
        Bank      = 6,
    }
}
