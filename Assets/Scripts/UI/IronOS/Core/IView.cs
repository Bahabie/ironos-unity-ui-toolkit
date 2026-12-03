using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Core
{
    /// <summary>
    /// Marker interface for all IronOS views (Passive View pattern).
    /// Exposes only the root VisualElement so a presenter can reach into
    /// the view without coupling to a concrete MonoBehaviour subclass.
    /// </summary>
    public interface IView
    {
        /// <summary>The root <see cref="VisualElement"/> of this view's UIDocument.</summary>
        VisualElement Root { get; }
    }
}
