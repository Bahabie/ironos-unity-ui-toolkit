using System;

namespace IronLegacy.UI.IronOS.Core
{
    /// <summary>
    /// Marker interface for all IronOS presenters.
    /// Guarantees Initialize/Dispose lifecycle regardless of concrete type.
    /// </summary>
    public interface IPresenter : IDisposable
    {
        /// <summary>Subscribe to simulation events and prepare the view for display.</summary>
        void Initialize();
    }
}
