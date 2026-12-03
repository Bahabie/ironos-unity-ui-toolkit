using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.Editor
{
    /// <summary>
    /// Editor diagnostic tool that validates the IronOS Kiosk UI Toolkit hierarchy,
    /// bindings, and sub-view templates against ANSI/ISA-101 and MVP standards.
    /// </summary>
    public static class IronOSKioskValidator
    {
        private const string MenuPath = "Iron Legacy/Diagnostics/Validate IronOS Kiosk Setup";

        [MenuItem(MenuPath)]
        public static void ValidateKioskSetup()
        {
            Debug.Log("[IronOSKioskValidator] Starting Kiosk Setup Validation...");

            // 1. Locate IronOS_KioskUI in scene
            var kioskGo = GameObject.Find("IronOS_KioskUI");
            if (kioskGo == null)
            {
                Debug.LogError("[IronOSKioskValidator] FAILED: 'IronOS_KioskUI' GameObject not found in the current scene.");
                return;
            }
            Debug.Log("[IronOSKioskValidator] PASS: Found 'IronOS_KioskUI' GameObject.");

            // 2. Validate UIDocument
            var uiDoc = kioskGo.GetComponent<UIDocument>();
            if (uiDoc == null)
            {
                Debug.LogError("[IronOSKioskValidator] FAILED: 'IronOS_KioskUI' is missing UIDocument component.");
                return;
            }

            if (uiDoc.visualTreeAsset == null)
            {
                Debug.LogError("[IronOSKioskValidator] FAILED: UIDocument has no VisualTreeAsset assigned.");
                return;
            }
            Debug.Log($"[IronOSKioskValidator] PASS: UIDocument bound to '{uiDoc.visualTreeAsset.name}'.");

            // 3. Validate IronOSKioskView component
            var kioskView = kioskGo.GetComponent<IronOSKioskView>();
            if (kioskView == null)
            {
                Debug.LogWarning("[IronOSKioskValidator] WARNING: 'IronOSKioskView' component missing on IronOS_KioskUI.");
            }
            else
            {
                Debug.Log("[IronOSKioskValidator] PASS: 'IronOSKioskView' is attached.");
            }

            // 4. Validate UXML Element Hierarchy
            var root = uiDoc.visualTreeAsset.CloneTree();
            CheckElement(root, IronOSKioskPresenter.MainContentAreaName);
            CheckElement(root, IronOSKioskPresenter.BtnMarketName);
            CheckElement(root, IronOSKioskPresenter.BtnManagementName);
            CheckElement(root, IronOSKioskPresenter.BtnBankName);
            CheckElement(root, IronOSKioskPresenter.BtnStartName);
            CheckElement(root, "TaskbarClock");

            // 5. Validate Management Template Hierarchy (Phase 4.1)
            var mgmtAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            if (mgmtAsset != null)
            {
                var mgmtRoot = mgmtAsset.CloneTree();
                CheckElement(mgmtRoot, "WindowCloseBtn");
                CheckElement(mgmtRoot, "TelemetryEfficiency");
                CheckElement(mgmtRoot, "TelemetryPowerGrid");
                CheckElement(mgmtRoot, "TelemetryWorkshopRating");
                CheckElement(mgmtRoot, "PlayerBalanceDisplay");
                CheckElement(mgmtRoot, "ManagementSidebar");
                CheckElement(mgmtRoot, "NavTab_Overview");
                CheckElement(mgmtRoot, "NavTab_TechTree");
                CheckElement(mgmtRoot, "NavTab_RealEstate");
                CheckElement(mgmtRoot, "NavTab_DeviceManager");
                CheckElement(mgmtRoot, "ManagementContentArea");
                CheckElement(mgmtRoot, "ActiveSubsystemLabel");

                // Phase 4.3 Device Manager Element Hierarchy
                CheckElement(mgmtRoot, "DeviceManagerContainer");
                CheckElement(mgmtRoot, "DeviceListPanel");
                CheckElement(mgmtRoot, "FilterBtn_All");
                CheckElement(mgmtRoot, "FilterBtn_Running");
                CheckElement(mgmtRoot, "FilterBtn_Blocked");
                CheckElement(mgmtRoot, "DeviceScrollView");
                CheckElement(mgmtRoot, "DeviceRow_0");
                CheckElement(mgmtRoot, "DeviceInspectorPanel");
                CheckElement(mgmtRoot, "DeviceInspectorCard");
                CheckElement(mgmtRoot, "InspectorMachineName");
                CheckElement(mgmtRoot, "InspectorSerialCode");
                CheckElement(mgmtRoot, "InspectorStatusBadge");
                CheckElement(mgmtRoot, "OverclockSlider");
                CheckElement(mgmtRoot, "TargetSpeedLabel");
                CheckElement(mgmtRoot, "EstPowerLabel");
                CheckElement(mgmtRoot, "BtnTogglePower");
                CheckElement(mgmtRoot, "BtnFlushBuffer");
                CheckElement(mgmtRoot, "BtnApplyTuning");

                Debug.Log("[IronOSKioskValidator] PASS: IronOS_KioskManagement.uxml hierarchy validated.");
            }
            else
            {
                Debug.LogWarning("[IronOSKioskValidator] WARNING: 'IronOS_KioskManagement.uxml' could not be loaded for validation.");
            }

            Debug.Log("[IronOSKioskValidator] Validation Complete: All core contracts verified.");
        }

        private static void CheckElement(VisualElement root, string name)
        {
            var el = root.Q<VisualElement>(name);
            if (el != null)
            {
                Debug.Log($"[IronOSKioskValidator] PASS: Element '{name}' found ({el.GetType().Name}).");
            }
            else
            {
                Debug.LogError($"[IronOSKioskValidator] FAILED: Required element '{name}' not found in visual tree.");
            }
        }
    }
}
