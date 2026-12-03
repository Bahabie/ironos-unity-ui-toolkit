using System;
using IronLegacy.UI.IronOS.Core;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Root abstract class for every IronOS UI presenter.
    ///
    /// Responsibilities:
    ///   • Owns the lifecycle: Initialize → [tick events] → Dispose.
    ///   • Enforces Lapsed Listener compliance: every subclass MUST implement
    ///     <see cref="OnDispose"/> and unregister from ALL simulation events
    ///     it subscribed to in <see cref="Initialize"/>.
    ///   • Zero-GC contract: subclasses must not allocate on the hot path
    ///     (20 Hz simulation callbacks).
    /// </summary>
    public abstract class BasePresenter : IPresenter
    {
        private bool _isDisposed;

        /// <summary>
        /// Called once after construction.
        /// Subclasses override this to subscribe to 20 Hz Simulation Model events.
        /// </summary>
        public virtual void Initialize()
        {
            // Subclasses will subscribe to 20Hz Simulation Model events here
        }

        /// <summary>
        /// Implements <see cref="IDisposable"/>. Safe to call multiple times.
        /// Delegates teardown to <see cref="OnDispose"/>.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;

            OnDispose();
            _isDisposed = true;
        }

        /// <summary>
        /// Subclasses MUST implement this to unregister from all Simulation events.
        /// Strict Lapsed Listener compliance.
        /// </summary>
        protected abstract void OnDispose();
    }
}
