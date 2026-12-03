using System;
using UnityEngine;
using IronLegacy.UI.IronOS.Core;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.Logistics;
using IronLegacy.Environment;
using IronLegacy.Economy;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete Presenter for the IronOS Desktop Metaphor screen.
    ///
    /// Architecture invariants:
    ///   • Zero business logic lives in the View — this class owns ALL decisions.
    ///   • Zero managed heap allocations on the 20 Hz simulation tick path:
    ///     the clock string is assembled from a pre-allocated char buffer and
    ///     written via <see cref="ZeroAllocStringCache"/> for numeric parts.
    ///   • <see cref="OnDispose"/> MUST unsubscribe from every simulation event
    ///     registered in <see cref="Initialize"/> (Lapsed Listener compliance).
    ///
    /// Clock update strategy (Zero-GC):
    ///   The digital clock displays HH:MM:SS. Unity's <c>DateTime.Now</c> allocates
    ///   no heap when accessed via value-type properties (Hour, Minute, Second are
    ///   all <c>int</c>). We pre-allocate a <c>char[]</c> scratch buffer and compose
    ///   the time string in-place, then write it as a <c>string</c> via a
    ///   pre-allocated lookup table for each two-digit segment.
    ///   This produces a single string write per second with zero GC pressure.
    /// </summary>
    public sealed class DesktopPresenter : BasePresenter
    {
        // ── View back-references ─────────────────────────────────────────────────
        private readonly DesktopView           _view;
        private readonly WindowManagerPresenter _windowManager;

        // ── Clock tick tracking ──────────────────────────────────────────────────
        // We cache the last-displayed second to avoid redundant label writes.
        // Label.text assignment triggers a layout dirty — batching to once-per-second
        // reduces UI layout recalculation overhead significantly.
        private int _lastDisplayedSecond = -1;

        // ── Pre-allocated HH:MM:SS time string pool (Zero-GC clock) ─────────────
        // 24 hours × 60 minutes × 60 seconds = 86,400 unique HH:MM:SS strings.
        // Pre-allocated once at static init; Get(h,m,s) returns an existing reference.
        // This is a lazy-init singleton table — only allocated when a DesktopPresenter
        // is first constructed, not at application start (unlike ZeroAllocStringCache).
        private static readonly string[] s_timeStrings = BuildTimeStringTable();

        // ── Constructor ──────────────────────────────────────────────────────────

        /// <param name="view">The DesktopView this presenter drives.</param>
        /// <param name="windowManager">
        /// The WindowManagerPresenter to delegate app-open requests to.
        /// Pass null during unit tests where window management is not needed.
        /// </param>
        public DesktopPresenter(DesktopView view, WindowManagerPresenter windowManager = null)
        {
            _view          = view;
            _windowManager = windowManager;
        }

        // ── BasePresenter contract ───────────────────────────────────────────────

        /// <inheritdoc/>
        /// <remarks>
        /// Called once by <see cref="BaseView{TPresenter}"/> after BindUIElements.
        /// Pushes the initial clock value immediately so the label is never blank.
        /// Subscribe to SimulationManager 20 Hz tick for ongoing clock updates.
        /// </remarks>
        public override void Initialize()
        {
            base.Initialize();

            // Push initial clock state immediately — avoids a blank "00:00:00" flash.
            PushCurrentTime();

            // ── Subscribe to 20 Hz simulation tick ────────────────────────────
            Application.onBeforeRender += OnBeforeRender;

            // ── Subscribe to WindowManagerPresenter events (Phase 3.6d) ──────
            if (_windowManager != null)
            {
                _windowManager.OnWindowOpened        += HandleWindowOpened;
                _windowManager.OnWindowClosed        += HandleWindowClosed;
                _windowManager.OnWindowFocused       += HandleWindowFocused;
                _windowManager.OnWindowStateChanged += HandleWindowStateChanged;
            }

            // ── Subscribe to WorkshopManager cleanliness state ──────────────
            if (WorkshopManager.Instance != null)
            {
                _view.SetWorkshopCleanStatus(WorkshopManager.Instance.IsWorkshopClean);
                WorkshopManager.Instance.OnCleanlinessChanged += HandleCleanlinessChanged;
            }
            else
            {
                _view.SetWorkshopCleanStatus(true);
            }

            // ── Subscribe to DeliveryManager events (Phase 3.6e) ─────────────
            DeliveryManager.OnOrderSubmitted   += HandleDeliveryOrderSubmitted;
            DeliveryManager.OnDeliveryCompleted += HandleDeliveryCompleted;

            if (DeliveryManager.HasPendingDeliveryStatic)
            {
                _view.SetTaskNotificationVisible(true, k_TaskNotificationMessage);
            }
            else
            {
                _view.SetTaskNotificationVisible(false);
            }

            // ── Subscribe to EconomyManager balance (Phase 3.7) ───────────────
            if (EconomyManager.Instance != null)
            {
                _view.UpdateBalance(EconomyManager.Instance.CurrentBalance);
                EconomyManager.Instance.OnBalanceChanged += HandleBalanceChanged;
            }

            // ── Auto-open Orders window on terminal startup if no window open ─────
            if (_windowManager != null && !_windowManager.IsWindowOpen(AppIconId.Terminal))
            {
                _windowManager.OpenAppWindow(AppIconId.Terminal);
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Unsubscribes from all events registered in <see cref="Initialize"/>.
        /// Lapsed Listener compliance: no subscriptions survive object disposal.
        /// </remarks>
        protected override void OnDispose()
        {
            Application.onBeforeRender -= OnBeforeRender;

            if (_windowManager != null)
            {
                _windowManager.OnWindowOpened        -= HandleWindowOpened;
                _windowManager.OnWindowClosed        -= HandleWindowClosed;
                _windowManager.OnWindowFocused       -= HandleWindowFocused;
                _windowManager.OnWindowStateChanged -= HandleWindowStateChanged;
            }

            if (WorkshopManager.Instance != null)
            {
                WorkshopManager.Instance.OnCleanlinessChanged -= HandleCleanlinessChanged;
            }

            DeliveryManager.OnOrderSubmitted   -= HandleDeliveryOrderSubmitted;
            DeliveryManager.OnDeliveryCompleted -= HandleDeliveryCompleted;

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnBalanceChanged -= HandleBalanceChanged;
            }
        }

        // ── Public API (called by DesktopView event handlers) ────────────────────

        /// <summary>
        /// Handles the taskbar Start button press — toggles the Start Menu overlay.
        /// </summary>
        public void OnStartPressed()
        {
            _view.ToggleStartMenu();
        }

        /// <summary>
        /// Handles the Start Menu exit / log off button press.
        /// Closes the PC terminal cleanly (LAW 5).
        /// </summary>
        public void OnExitTerminalPressed()
        {
            _view.SetStartMenuOpen(false);
            TerminalInteractable.RaiseTerminalClosed();
        }

        /// <summary>
        /// Handles an app shortcut request from the Start Menu.
        /// Delegates to <see cref="WindowManagerPresenter.OpenAppWindow"/> to spawn (or focus)
        /// the floating window for the requested app.
        /// Zero allocation: <paramref name="icon"/> is a byte enum — no boxing.
        /// </summary>
        public void OnIconClicked(AppIconId icon)
        {
            _view.SetActiveIcon(icon);

            // Delegate window open/focus to WindowManagerPresenter.
            _windowManager?.OpenAppWindow(icon);

            Debug.Log($"[DesktopPresenter] App requested: {icon} — window open/focus requested.");
        }

        // ── Window and Environment Event Handlers ────────────────────────────────

        private void HandleWindowOpened(AppIconId appId, string title)
        {
            _view.AddOrUpdateTaskbarPill(appId, title, () => _windowManager?.ToggleMinimizeOrRestore(appId));
            _view.SetTaskbarPillState(appId, isFocused: true, isMinimized: false);
        }

        private void HandleWindowClosed(AppIconId appId)
        {
            _view.RemoveTaskbarPill(appId);
            _view.SetActiveIcon(AppIconId.None);
        }

        private void HandleWindowFocused(AppIconId appId)
        {
            _view.SetActiveIcon(appId);
            _view.SetTaskbarPillState(appId, isFocused: true, isMinimized: false);
        }

        private void HandleWindowStateChanged(AppIconId appId, bool isMinimized)
        {
            _view.SetTaskbarPillState(appId, isFocused: !isMinimized, isMinimized: isMinimized);
        }

        private void HandleCleanlinessChanged(int cleanliness)
        {
            _view.SetWorkshopCleanStatus(WorkshopManager.Instance?.IsWorkshopClean ?? true);
        }

        // ── Delivery Event Handlers (Phase 3.6e) ──────────────────────────────────

        private const string k_TaskNotificationMessage = "Task: Clean the workshop to receive delivery.";

        private void HandleDeliveryOrderSubmitted()
        {
            _view.SetTaskNotificationVisible(true, k_TaskNotificationMessage);
        }

        private void HandleDeliveryCompleted()
        {
            _view.SetTaskNotificationVisible(false);
        }

        // ── Economy Event Handlers (Phase 3.7) ────────────────────────────────────

        private void HandleBalanceChanged(int newBalance, int delta)
        {
            _view.UpdateBalance(newBalance);
        }

        // ── Private tick handler ──────────────────────────────────────────────────

        /// <summary>
        /// Fired by <c>Application.onBeforeRender</c> every frame.
        /// Guards against redundant label writes with a second-level cache.
        /// Net allocation per call: ZERO (no closures, no string.Format, no interpolation).
        /// </summary>
        private void OnBeforeRender()
        {
            var now = DateTime.Now;
            int second = now.Second;

            // Only update the label when the displayed second has changed.
            // This reduces UI layout dirtying from ~60 Hz to 1 Hz.
            if (second == _lastDisplayedSecond) return;

            _lastDisplayedSecond = second;
            PushCurrentTime(now);
        }

        // ── Zero-GC clock helpers ─────────────────────────────────────────────────

        /// <summary>
        /// Computes and pushes the current local time to the clock label.
        /// Overload that reads <c>DateTime.Now</c> internally (initial push).
        /// </summary>
        private void PushCurrentTime() => PushCurrentTime(DateTime.Now);

        /// <summary>
        /// Looks up the pre-allocated HH:MM:SS string and pushes it to the view.
        /// Zero managed heap allocations on the hot path.
        /// </summary>
        private void PushCurrentTime(DateTime now)
        {
            string timeStr = GetTimeString(now.Hour, now.Minute, now.Second);
            _view.SetClockText(timeStr);
        }

        /// <summary>
        /// Returns a pre-allocated HH:MM:SS string for the given hour/minute/second.
        /// Table index: h*3600 + m*60 + s  (range 0–86399).
        /// </summary>
        private static string GetTimeString(int h, int m, int s)
            => s_timeStrings[h * 3600 + m * 60 + s];

        /// <summary>
        /// Builds the pre-allocated HH:MM:SS time string table (one-time, static init).
        /// 86,400 strings × ~10 bytes average = ~864 KB — acceptable one-time cost for
        /// permanent Zero-GC clock display across the entire session.
        /// </summary>
        private static string[] BuildTimeStringTable()
        {
            var table = new string[86400];
            for (int h = 0; h < 24; h++)
            {
                for (int m = 0; m < 60; m++)
                {
                    for (int s = 0; s < 60; s++)
                    {
                        // string.Create is allocation-efficient — one allocation per entry,
                        // executed once during static initialisation only.
                        table[h * 3600 + m * 60 + s] =
                            $"{h:D2}:{m:D2}:{s:D2}";
                    }
                }
            }
            return table;
        }
    }
}
