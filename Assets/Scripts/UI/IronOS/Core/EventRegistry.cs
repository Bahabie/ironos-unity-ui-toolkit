using System;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Core
{
    /// <summary>
    /// Central event registration tracker implementing <see cref="IDisposable"/>.
    /// Prevents Lapsed Listener memory leaks by recording unregistration callbacks
    /// and unbinding them en masse during teardown.
    /// Provides zero-GC callback registration by forwarding custom state arguments
    /// directly to overloaded RegisterCallback methods, eliminating runtime closure allocations.
    /// </summary>
    public sealed class EventRegistry : IDisposable
    {
        private Action m_UnregisterActions;
        private bool _isDisposed;

        /// <summary>
        /// Registers a callback with custom user args on a <see cref="VisualElement"/> with zero heap allocations on invocation,
        /// and records the matching unregistration action for teardown.
        /// </summary>
        public void Register<TEventType, TUserArgs>(
            VisualElement element,
            EventCallback<TEventType, TUserArgs> callback,
            TUserArgs args,
            TrickleDown useTrickleDown = TrickleDown.NoTrickleDown) where TEventType : EventBase<TEventType>, new()
        {
            if (element == null || callback == null) return;

            element.RegisterCallback(callback, args, useTrickleDown);
            m_UnregisterActions += () => element.UnregisterCallback(callback, useTrickleDown);
        }

        /// <summary>
        /// Registers a callback without user args on a <see cref="VisualElement"/>,
        /// and records the matching unregistration action for teardown.
        /// </summary>
        public void Register<TEventType>(
            VisualElement element,
            EventCallback<TEventType> callback,
            TrickleDown useTrickleDown = TrickleDown.NoTrickleDown) where TEventType : EventBase<TEventType>, new()
        {
            if (element == null || callback == null) return;

            element.RegisterCallback(callback, useTrickleDown);
            m_UnregisterActions += () => element.UnregisterCallback(callback, useTrickleDown);
        }

        /// <summary>
        /// Registers an arbitrary unregistration action directly (e.g. for external C# event unsubscriptions).
        /// </summary>
        public void Add(Action unregisterAction)
        {
            if (unregisterAction == null) return;
            m_UnregisterActions += unregisterAction;
        }

        /// <summary>
        /// Disposes all registered callbacks, severing strong references and preventing memory leaks.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;

            m_UnregisterActions?.Invoke();
            m_UnregisterActions = null;
            _isDisposed = true;
        }
    }
}
