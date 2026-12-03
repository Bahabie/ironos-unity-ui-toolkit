using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.Logistics;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View component for the IronOS Kiosk Dashboard.
    /// Attached to the UIDocument GameObject in the scene.
    /// Strictly adheres to LAW 1 (UIDocument, ScreenSpaceOverlay) and Passive View MVP architecture.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class IronOSKioskView : BaseView<IronOSKioskPresenter>
    {
        [Header("Sub-View Templates")]
        [SerializeField] private VisualTreeAsset _marketTemplate;
        [SerializeField] private VisualTreeAsset _managementTemplate;
        [SerializeField] private VisualTreeAsset _bankTemplate;

        [Header("Phase 3.9e — Market Card Template")]
        [Tooltip("Assign SupplyItemCard.uxml here. Cloned N times into MarketGridContainer on Market nav click.")]
        [SerializeField] private VisualTreeAsset _supplyCardTemplate;

#if UNITY_EDITOR
        // ── Editor-only auto-loader ───────────────────────────────────────────
        // Populates all UXML template references automatically on recompile or
        // Inspector change, so no manual drag-and-drop is ever required.
        // Paths are relative to the project root (Assets/…).
        private const string k_MarketTemplatePath     = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml";
        private const string k_ManagementTemplatePath = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml";
        private const string k_BankTemplatePath       = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml";
        private const string k_SupplyCardPath         = "Assets/Scripts/UI/IronOS/UXML/SupplyItemCard.uxml";

        private void OnValidate()
        {
            bool dirty = false;

            dirty |= TryLoad(ref _marketTemplate,     k_MarketTemplatePath);
            dirty |= TryLoad(ref _managementTemplate, k_ManagementTemplatePath);
            dirty |= TryLoad(ref _bankTemplate,       k_BankTemplatePath);
            dirty |= TryLoad(ref _supplyCardTemplate, k_SupplyCardPath);

            if (dirty)
            {
                // Persist the newly-resolved references into the scene/prefab on disk.
                UnityEditor.EditorUtility.SetDirty(this);
            }
        }

        /// <summary>
        /// Loads a <see cref="VisualTreeAsset"/> from <paramref name="path"/> into
        /// <paramref name="field"/> only when the field is currently null.
        /// </summary>
        /// <returns><c>true</c> if the field was assigned (component should be marked dirty).</returns>
        private static bool TryLoad(ref VisualTreeAsset field, string path)
        {
            if (field != null) return false;

            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            if (asset == null)
            {
                UnityEngine.Debug.LogWarning(
                    $"[IronOSKioskView] OnValidate: Could not find UXML at '{path}'. " +
                    "Verify the file exists and the path is correct.");
                return false;
            }

            field = asset;
            return true;
        }
#endif

        /// <summary>
        /// Factory method to create and configure the Kiosk presenter.
        /// Passes the root VisualElement and template dictionary into the presenter constructor.
        /// </summary>
        protected override IronOSKioskPresenter CreatePresenter()
        {
            var templates = new Dictionary<string, VisualTreeAsset>(3);
            if (_marketTemplate     != null) templates[IronOSKioskPresenter.ViewIdMarket]     = _marketTemplate;
            if (_managementTemplate != null) templates[IronOSKioskPresenter.ViewIdManagement] = _managementTemplate;
            if (_bankTemplate       != null) templates[IronOSKioskPresenter.ViewIdBank]       = _bankTemplate;

            // Phase 3.9e: pass supply card template for runtime card stamping
            return new IronOSKioskPresenter(_root, templates, _supplyCardTemplate);
        }

        /// <summary>
        /// Binds UI elements. In this kiosk architecture, element queries and
        /// Zero-GC event registrations are coordinated by the presenter during Initialize.
        /// </summary>
        /// <param name="root">The validated root visual element containing child nodes.</param>
        protected override void BindUIElements(VisualElement root)
        {
            if (_presenter == null) return;

            // Wire the back-navigation event only. InitializeMVP() in BaseView
            // calls _presenter.Initialize() after this method returns — do NOT
            // call it here or the presenter will initialize twice.
            _presenter.OnBackRequested -= HandleBackRequested;
            _presenter.OnBackRequested += HandleBackRequested;
        }

        protected override void OnDisable()
        {
            if (_presenter != null)
            {
                _presenter.OnBackRequested -= HandleBackRequested;
            }

            base.OnDisable();
        }

        private void HandleBackRequested()
        {
            TerminalInteractable.RaiseTerminalClosed();
        }
    }
}
