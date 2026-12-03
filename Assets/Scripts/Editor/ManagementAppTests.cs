// =============================================================================
// ManagementAppTests.cs
// Iron Legacy: Industrial Rise
// Phase 4.1 — MANAGEMENT.app MVP Unit & Architecture Verification
// =============================================================================

using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.UI.IronOS.Presenters;

namespace IronLegacy.Editor
{
    [TestFixture]
    public class ManagementAppTests
    {
        [Test]
        public void ManagementUXML_LoadsAndClonesSuccessfully()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            Assert.IsNotNull(template, "IronOS_KioskManagement.uxml must exist in project.");

            var root = template.CloneTree();
            Assert.Greater(root.childCount, 0, "IronOS_KioskManagement.uxml must produce children (LAW 3).");

            var closeBtn = root.Q<Button>("WindowCloseBtn");
            Assert.IsNotNull(closeBtn, "WindowCloseBtn must exist.");

            var effLabel = root.Q<Label>("TelemetryEfficiency");
            Assert.IsNotNull(effLabel, "TelemetryEfficiency must exist.");

            var gridLabel = root.Q<Label>("TelemetryPowerGrid");
            Assert.IsNotNull(gridLabel, "TelemetryPowerGrid must exist.");

            var ratingLabel = root.Q<Label>("TelemetryWorkshopRating");
            Assert.IsNotNull(ratingLabel, "TelemetryWorkshopRating must exist.");

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.IsNotNull(balanceDisplay, "PlayerBalanceDisplay must exist.");

            // Phase 4.8f: ManagementSidebar, NavTab_Overview, NavTab_TechTree, NavTab_RealEstate,
            //             NavTab_DeviceManager, ManagementContentArea, OverviewContainer have been purged.
            //             Verify they are no longer present.
            var sidebar = root.Q<VisualElement>("ManagementSidebar");
            Assert.IsNull(sidebar, "ManagementSidebar must be purged (Phase 4.8f).");

            var overviewContainer = root.Q<VisualElement>("OverviewContainer");
            Assert.IsNull(overviewContainer, "OverviewContainer must be purged (Phase 4.8f).");

            // Verify the active store grids exist
            var licenseGrid = root.Q<VisualElement>("LicenseGridContainer");
            Assert.IsNotNull(licenseGrid, "LicenseGridContainer must exist.");

            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            Assert.IsNotNull(gridBlueprints, "Grid_Blueprints must exist.");
        }

        [Test]
        public void ManagementMVP_InitialOpen_DisplaysBlueprintsGridDirectly()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            // Phase 4.8f: MANAGEMENT.app must open directly to Blueprints grid
            Assert.AreEqual(ManagementTabId.Blueprints, presenter.CurrentTab,
                "MANAGEMENT.app must default to Blueprints tab on open.");
            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);

            var licenseGrid = root.Q<VisualElement>("LicenseGridContainer");
            Assert.AreEqual(DisplayStyle.Flex, licenseGrid.style.display.value,
                "LicenseGridContainer must be visible on initial open.");

            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value,
                "Grid_Blueprints must be visible on initial open.");

            var gridMachinery = root.Q<VisualElement>("Grid_Machinery");
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value,
                "Grid_Machinery must be hidden on initial open.");

            var deviceManager = root.Q<VisualElement>("DeviceManagerContainer");
            Assert.AreEqual(DisplayStyle.None, deviceManager.style.display.value,
                "DeviceManagerContainer must be hidden on initial open.");

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_TabSelection_SwapsActiveClassesAndRaisesEvent()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            // Phase 4.8f: Default tab is now Blueprints, not Overview
            Assert.AreEqual(ManagementTabId.Blueprints, presenter.CurrentTab);

            var tabBlueprints = root.Q<Button>("TabBtn_Blueprints");
            var tabMachinery  = root.Q<Button>("TabBtn_Machinery");

            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));

            ManagementTabId receivedTab = ManagementTabId.Blueprints;
            presenter.OnTabChanged += tab => receivedTab = tab;

            presenter.SetTab(ManagementTabId.Machinery);

            Assert.AreEqual(ManagementTabId.Machinery, presenter.CurrentTab);
            Assert.AreEqual(ManagementTabId.Machinery, receivedTab);
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsTrue(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_BalanceUpdate_FormatsWithoutExceptions()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            presenter.UpdateBalance(12450);

            var balanceDisplay = root.Q<Label>("PlayerBalanceDisplay");
            Assert.IsNotNull(balanceDisplay);
            Assert.AreEqual("12,450.00", balanceDisplay.text);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_CloseButton_RaisesOnCloseRequested()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            bool closeRequested = false;
            presenter.OnCloseRequested += () => closeRequested = true;

            var closeBtn = root.Q<Button>("WindowCloseBtn");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = closeBtn;
                closeBtn.SendEvent(evt);
            }

            Assert.IsTrue(closeRequested, "Clicking WindowCloseBtn must raise OnCloseRequested on presenter.");

            presenter.Dispose();
        }

        // =========================================================================
        // Phase 4.2 — Overview Dashboard Cards & Mechanics Tests
        // =========================================================================

        [Test]
        public void ManagementUXML_ContainsOverviewDashboardCardsAndControls()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            // Card A
            var tierCard = root.Q<VisualElement>("WorkshopTierCard");
            Assert.IsNotNull(tierCard, "WorkshopTierCard must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnUpgradeFacility"), "BtnUpgradeFacility must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("WorkshopXpFill"), "WorkshopXpFill must exist.");

            // Card B
            var diagCard = root.Q<VisualElement>("DiagnosticsCard");
            Assert.IsNotNull(diagCard, "DiagnosticsCard must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnOpenDeviceManager"), "BtnOpenDeviceManager must exist.");
            Assert.IsNotNull(root.Q<Label>("DiagnosticsBadge"), "DiagnosticsBadge must exist.");

            // Card C
            var powerCard = root.Q<VisualElement>("PowerGridCard");
            Assert.IsNotNull(powerCard, "PowerGridCard must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnModeEco"), "BtnModeEco must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnModeNormal"), "BtnModeNormal must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnModeOverclock"), "BtnModeOverclock must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("PowerGridFill"), "PowerGridFill must exist.");

            // Card D
            var orderCard = root.Q<VisualElement>("ActiveOrderCard");
            Assert.IsNotNull(orderCard, "ActiveOrderCard must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnDispatchBatch"), "BtnDispatchBatch must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("ActiveOrderFill"), "ActiveOrderFill must exist.");
        }

        [Test]
        public void ManagementMVP_CardA_UpgradeFacility_AdvancesTierAndRaisesEvent()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            Assert.AreEqual(1, presenter.CurrentWorkshopTier);

            int upgradedTier = 0;
            presenter.OnWorkshopTierUpgraded += tier => upgradedTier = tier;

            var upgradeBtn = root.Q<Button>("BtnUpgradeFacility");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = upgradeBtn;
                upgradeBtn.SendEvent(evt);
            }

            Assert.AreEqual(2, presenter.CurrentWorkshopTier);
            Assert.AreEqual(2, upgradedTier);

            var tierTitle = root.Q<Label>("WorkshopTierTitle");
            Assert.IsTrue(tierTitle.text.Contains("TIER 2"));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_CardB_OpenDeviceManager_SwapsTabToDeviceManager()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            ManagementTabId changedTab = ManagementTabId.Overview;
            presenter.OnTabChanged += tab => changedTab = tab;

            var openDeviceBtn = root.Q<Button>("BtnOpenDeviceManager");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = openDeviceBtn;
                openDeviceBtn.SendEvent(evt);
            }

            Assert.AreEqual(ManagementTabId.DeviceManager, presenter.CurrentTab);
            Assert.AreEqual(ManagementTabId.DeviceManager, changedTab);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_CardC_OperationalModeSwitcher_UpdatesPowerAndGrid()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            OperationalMode changedMode = OperationalMode.Normal;
            presenter.OnOperationalModeChanged += mode => changedMode = mode;

            // Switch to ECO
            var btnEco = root.Q<Button>("BtnModeEco");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnEco;
                btnEco.SendEvent(evt);
            }

            Assert.AreEqual(OperationalMode.Eco, presenter.CurrentOperationalMode);
            Assert.AreEqual(OperationalMode.Eco, changedMode);
            Assert.IsTrue(btnEco.ClassListContains(ManagementAppView.PillBtnActiveClass));

            // Switch to OVERCLOCK
            var btnOverclock = root.Q<Button>("BtnModeOverclock");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnOverclock;
                btnOverclock.SendEvent(evt);
            }

            Assert.AreEqual(OperationalMode.Overclock, presenter.CurrentOperationalMode);
            Assert.AreEqual(OperationalMode.Overclock, changedMode);
            Assert.IsTrue(btnOverclock.ClassListContains(ManagementAppView.PillBtnActiveClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_CardD_DispatchBatch_DispatchesOrderAndUpdatesView()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            Assert.IsFalse(presenter.IsOrderDispatched);

            int dispatchReward = 0;
            presenter.OnBatchDispatched += reward => dispatchReward = reward;

            var dispatchBtn = root.Q<Button>("BtnDispatchBatch");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = dispatchBtn;
                dispatchBtn.SendEvent(evt);
            }

            Assert.IsTrue(presenter.IsOrderDispatched);
            Assert.AreEqual(450, dispatchReward);
            Assert.AreEqual(50, presenter.OrderUnits);

            var badge = root.Q<Label>("ActiveOrderBadge");
            Assert.AreEqual("COMPLETED", badge.text);

            presenter.Dispose();
        }

        // =========================================================================
        // Phase 4.3 — Device Manager Unit & Telemetry Tests
        // =========================================================================

        [Test]
        public void ManagementUXML_ContainsDeviceManagerElements()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            // Containers
            Assert.IsNotNull(root.Q<VisualElement>("DeviceManagerContainer"), "DeviceManagerContainer must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("DeviceListPanel"), "DeviceListPanel must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("DeviceInspectorPanel"), "DeviceInspectorPanel must exist.");
            Assert.IsNotNull(root.Q<VisualElement>("DeviceInspectorCard"), "DeviceInspectorCard must exist.");

            // Filter Bar
            Assert.IsNotNull(root.Q<Button>("FilterBtn_All"), "FilterBtn_All must exist.");
            Assert.IsNotNull(root.Q<Button>("FilterBtn_Running"), "FilterBtn_Running must exist.");
            Assert.IsNotNull(root.Q<Button>("FilterBtn_Blocked"), "FilterBtn_Blocked must exist.");

            // Machine Rows (0 to 3)
            for (int i = 0; i < 4; i++)
            {
                Assert.IsNotNull(root.Q<VisualElement>($"DeviceRow_{i}"), $"DeviceRow_{i} must exist.");
                Assert.IsNotNull(root.Q<Label>($"DeviceRowName_{i}"), $"DeviceRowName_{i} must exist.");
                Assert.IsNotNull(root.Q<Label>($"DeviceRowStatus_{i}"), $"DeviceRowStatus_{i} must exist.");
                Assert.IsNotNull(root.Q<Label>($"DeviceRowClock_{i}"), $"DeviceRowClock_{i} must exist.");
                Assert.IsNotNull(root.Q<Label>($"DeviceRowPower_{i}"), $"DeviceRowPower_{i} must exist.");
                Assert.IsNotNull(root.Q<Label>($"DeviceRowBuffer_{i}"), $"DeviceRowBuffer_{i} must exist.");
            }

            // Inspector Controls
            Assert.IsNotNull(root.Q<Label>("InspectorMachineName"), "InspectorMachineName must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorSerialCode"), "InspectorSerialCode must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorStatusBadge"), "InspectorStatusBadge must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorStatBasePower"), "InspectorStatBasePower must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorStatBaseCycle"), "InspectorStatBaseCycle must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorStatHeatWear"), "InspectorStatHeatWear must exist.");
            Assert.IsNotNull(root.Q<Label>("InspectorStatBufferLoad"), "InspectorStatBufferLoad must exist.");
            Assert.IsNotNull(root.Q<SliderInt>("OverclockSlider"), "OverclockSlider must exist.");
            Assert.IsNotNull(root.Q<Label>("TargetSpeedLabel"), "TargetSpeedLabel must exist.");
            Assert.IsNotNull(root.Q<Label>("EstPowerLabel"), "EstPowerLabel must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnTogglePower"), "BtnTogglePower must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnFlushBuffer"), "BtnFlushBuffer must exist.");
            Assert.IsNotNull(root.Q<Button>("BtnApplyTuning"), "BtnApplyTuning must exist.");
        }

        [Test]
        public void ManagementMVP_DeviceSelection_UpdatesInspectorAndSelectedRow()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            Assert.AreEqual(0, presenter.SelectedMachineIndex);

            int selectedIndex = -1;
            presenter.OnDeviceSelected += idx => selectedIndex = idx;

            // Select Row 1 (Cutting Press CP-02)
            var row1 = root.Q<VisualElement>("DeviceRow_1");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = row1;
                row1.SendEvent(evt);
            }

            Assert.AreEqual(1, presenter.SelectedMachineIndex);
            Assert.AreEqual(1, selectedIndex);

            var inspectorName = root.Q<Label>("InspectorMachineName");
            Assert.AreEqual("CUTTING PRESS CP-02", inspectorName.text);

            var inspectorStatus = root.Q<Label>("InspectorStatusBadge");
            Assert.AreEqual("BLOCKED", inspectorStatus.text);

            Assert.IsTrue(row1.ClassListContains(ManagementAppView.DeviceRowSelectedClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_OverclockSlider_CalculatesSpeedAndExponentialPower()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            // Machine 0: Base Power 45.0 kW
            var slider = root.Q<SliderInt>("OverclockSlider");
            using (var evt = ChangeEvent<int>.GetPooled(100, 150))
            {
                evt.target = slider;
                slider.SetValueWithoutNotify(150);
                slider.SendEvent(evt);
            }

            Assert.AreEqual(150, presenter.CurrentSliderValue);

            var speedLabel = root.Q<Label>("TargetSpeedLabel");
            Assert.IsTrue(speedLabel.text.Contains("150%"));
            Assert.IsTrue(speedLabel.text.Contains("1.50x"));

            var powerLabel = root.Q<Label>("EstPowerLabel");
            Assert.IsTrue(powerLabel.text.Contains("45.0 kW (Base)"));
            // (1.5)^1.6 * 45 = 86.1 kW
            Assert.IsTrue(powerLabel.text.Contains("86.1 kW"));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_ApplyTuning_CommitsClockAndUpdatesRow()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            int tunedMachine = -1;
            int tunedClock = -1;
            presenter.OnDeviceTuningApplied += (m, c) =>
            {
                tunedMachine = m;
                tunedClock = c;
            };

            // Set slider to 125
            var slider = root.Q<SliderInt>("OverclockSlider");
            using (var evt = ChangeEvent<int>.GetPooled(100, 125))
            {
                evt.target = slider;
                slider.SetValueWithoutNotify(125);
                slider.SendEvent(evt);
            }

            // Click Apply Tuning
            var applyBtn = root.Q<Button>("BtnApplyTuning");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = applyBtn;
                applyBtn.SendEvent(evt);
            }

            Assert.AreEqual(0, tunedMachine);
            Assert.AreEqual(125, tunedClock);
            Assert.AreEqual(125, presenter.GetMachine(0).ClockPercent);

            var rowClock = root.Q<Label>("DeviceRowClock_0");
            Assert.AreEqual("CLOCK: 125%", rowClock.text);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_TogglePower_TogglesMachineOnlineState()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var toggleBtn = root.Q<Button>("BtnTogglePower");
            Assert.AreEqual("EMERGENCY SHUTDOWN", toggleBtn.text);

            // Click to Shutdown
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = toggleBtn;
                toggleBtn.SendEvent(evt);
            }

            Assert.AreEqual(MachineOperationalStatus.Offline, presenter.GetMachine(0).Status);
            Assert.AreEqual("RESTORE POWER", toggleBtn.text);

            var inspectorStatus = root.Q<Label>("InspectorStatusBadge");
            Assert.AreEqual("OFFLINE", inspectorStatus.text);

            // Click again to Restore
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = toggleBtn;
                toggleBtn.SendEvent(evt);
            }

            Assert.AreEqual(MachineOperationalStatus.Running, presenter.GetMachine(0).Status);
            Assert.AreEqual("EMERGENCY SHUTDOWN", toggleBtn.text);
            Assert.AreEqual("RUNNING", inspectorStatus.text);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_FlushBuffer_ClearsBufferAndUnblocksMachine()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            // Select Machine 1 (Cutting Press CP-02, Blocked)
            presenter.SelectDevice(1);
            Assert.AreEqual(MachineOperationalStatus.Blocked, presenter.GetMachine(1).Status);
            Assert.AreEqual(16, presenter.GetMachine(1).BufferCurrent);

            var flushBtn = root.Q<Button>("BtnFlushBuffer");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = flushBtn;
                flushBtn.SendEvent(evt);
            }

            Assert.AreEqual(0, presenter.GetMachine(1).BufferCurrent);
            Assert.AreEqual(MachineOperationalStatus.Running, presenter.GetMachine(1).Status);

            var bufferVal = root.Q<Label>("InspectorStatBufferLoad");
            Assert.AreEqual("0 / 16 Units", bufferVal.text);

            var inspectorStatus = root.Q<Label>("InspectorStatusBadge");
            Assert.AreEqual("RUNNING", inspectorStatus.text);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_FilterButtons_FiltersDeviceRows()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var row0 = root.Q<VisualElement>("DeviceRow_0"); // Running
            var row1 = root.Q<VisualElement>("DeviceRow_1"); // Blocked

            // Filter: RUNNING
            var btnRunning = root.Q<Button>("FilterBtn_Running");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnRunning;
                btnRunning.SendEvent(evt);
            }

            Assert.AreEqual(DeviceFilterMode.Running, presenter.CurrentFilterMode);
            Assert.AreEqual(DisplayStyle.Flex, row0.style.display.value);
            Assert.AreEqual(DisplayStyle.None, row1.style.display.value);

            // Filter: BLOCKED
            var btnBlocked = root.Q<Button>("FilterBtn_Blocked");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBlocked;
                btnBlocked.SendEvent(evt);
            }

            Assert.AreEqual(DeviceFilterMode.Blocked, presenter.CurrentFilterMode);
            Assert.AreEqual(DisplayStyle.None, row0.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, row1.style.display.value);

            // Filter: ALL
            var btnAll = root.Q<Button>("FilterBtn_All");
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnAll;
                btnAll.SendEvent(evt);
            }

            Assert.AreEqual(DeviceFilterMode.All, presenter.CurrentFilterMode);
            Assert.AreEqual(DisplayStyle.Flex, row0.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, row1.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_TabSelection_DeviceManager_TogglesSubsystemContainers()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var licenseGrid     = root.Q<VisualElement>("LicenseGridContainer");
            var deviceContainer = root.Q<VisualElement>("DeviceManagerContainer");

            // Blueprints default: LicenseGrid visible, DeviceManager hidden
            Assert.AreEqual(DisplayStyle.Flex, licenseGrid.style.display.value);
            Assert.AreEqual(DisplayStyle.None, deviceContainer.style.display.value);

            // Switch to Device Manager
            presenter.SetTab(ManagementTabId.DeviceManager);
            Assert.AreEqual(DisplayStyle.None, licenseGrid.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, deviceContainer.style.display.value);

            // Switch back to Blueprints
            presenter.SetTab(ManagementTabId.Blueprints);
            Assert.AreEqual(DisplayStyle.Flex, licenseGrid.style.display.value);
            Assert.AreEqual(DisplayStyle.None, deviceContainer.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_BlueprintTabs_SwapsActiveClassesAndTogglesContainer()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var tabBlueprints = root.Q<Button>("TabBtn_Blueprints");
            var tabMachinery  = root.Q<Button>("TabBtn_Machinery");
            var tabFacility   = root.Q<Button>("TabBtn_Facility");
            var tabAutomation = root.Q<Button>("TabBtn_Automation");

            Assert.IsNotNull(tabBlueprints, "TabBtn_Blueprints must exist.");
            Assert.IsNotNull(tabMachinery, "TabBtn_Machinery must exist.");
            Assert.IsNotNull(tabFacility, "TabBtn_Facility must exist.");
            Assert.IsNotNull(tabAutomation, "TabBtn_Automation must exist.");

            // Blueprints active by default
            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));

            var licenseGrid    = root.Q<VisualElement>("LicenseGridContainer");
            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery  = root.Q<VisualElement>("Grid_Machinery");
            var gridFacility   = root.Q<VisualElement>("Grid_Facility");
            var gridAutomation = root.Q<VisualElement>("Grid_Automation");

            Assert.AreEqual(DisplayStyle.Flex, licenseGrid.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            // Switch to Machinery (shares store viewport, displays Grid_Machinery)
            LicenseTabId received = LicenseTabId.Blueprints;
            presenter.OnLicenseTabChanged += t => received = t;
            presenter.SetLicenseTab(LicenseTabId.Machinery);

            Assert.AreEqual(LicenseTabId.Machinery, presenter.CurrentLicenseTab);
            Assert.AreEqual(LicenseTabId.Machinery, received);
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsTrue(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.Flex, licenseGrid.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            // Switch to Facility
            presenter.SetLicenseTab(LicenseTabId.Facility);
            Assert.AreEqual(LicenseTabId.Facility, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            // Switch to Automation
            presenter.SetLicenseTab(LicenseTabId.Automation);
            Assert.AreEqual(LicenseTabId.Automation, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridAutomation.style.display.value);

            // Switch back to Blueprints
            presenter.SetLicenseTab(LicenseTabId.Blueprints);
            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_BlueprintUnlock_DeductsFundsAndMarksUnlocked()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var btnUnlock1 = root.Q<Button>("BtnUnlock_Permit1");
            var btnUnlock6 = root.Q<Button>("BtnUnlock_Permit6");

            Assert.IsNotNull(btnUnlock1, "BtnUnlock_Permit1 must exist.");
            Assert.IsNotNull(btnUnlock6, "BtnUnlock_Permit6 must exist.");
            Assert.IsFalse(presenter.IsBlueprintUnlocked(0));
            Assert.IsFalse(presenter.IsBlueprintUnlocked(5));

            int unlockedIndex = -1;
            presenter.OnBlueprintUnlocked += idx => unlockedIndex = idx;

            // Trigger click on Permit 1
            using var clickEvt = ClickEvent.GetPooled();
            clickEvt.target = btnUnlock1;
            btnUnlock1.SendEvent(clickEvt);

            Assert.AreEqual(0, unlockedIndex);
            Assert.IsTrue(presenter.IsBlueprintUnlocked(0));
            Assert.AreEqual("UNLOCKED", btnUnlock1.text);
            Assert.IsFalse(btnUnlock1.enabledSelf);
            Assert.IsTrue(btnUnlock1.ClassListContains(ManagementAppView.BuyBtnUnlockedClass));

            presenter.Dispose();
        }

        // =========================================================================
        // Phase 4.4 — Workshop Machinery Tab Unit & Integration Tests
        // =========================================================================

        [Test]
        public void ManagementUXML_ContainsMachineryGridAndAllMachineCards()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var gridMachinery = root.Q<VisualElement>("Grid_Machinery");
            Assert.IsNotNull(gridMachinery, "Grid_Machinery must exist.");
            Assert.IsTrue(gridMachinery.ClassListContains("management-grid--hidden"));

            for (int i = 1; i <= 6; i++)
            {
                var card = root.Q<VisualElement>($"MachineCard_{i}");
                Assert.IsNotNull(card, $"MachineCard_{i} must exist.");

                var title = root.Q<Label>($"MachineTitle_{i}");
                Assert.IsNotNull(title, $"MachineTitle_{i} must exist.");

                var subtitle = root.Q<Label>($"MachineSubtitle_{i}");
                Assert.IsNotNull(subtitle, $"MachineSubtitle_{i} must exist.");

                var innerBox = root.Q<VisualElement>($"MachineInnerBox_{i}");
                Assert.IsNotNull(innerBox, $"MachineInnerBox_{i} must exist.");

                var level = root.Q<Label>($"MachineLevel_{i}");
                Assert.IsNotNull(level, $"MachineLevel_{i} must exist.");

                var buyBtn = root.Q<Button>($"BtnBuy_Machine{i}");
                Assert.IsNotNull(buyBtn, $"BtnBuy_Machine{i} must exist.");
            }
        }

        [Test]
        public void ManagementMVP_MachineryTabs_SwapsGridsAndTogglesActiveClasses()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var tabMachinery = root.Q<Button>("TabBtn_Machinery");
            var tabBlueprints = root.Q<Button>("TabBtn_Blueprints");
            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery = root.Q<VisualElement>("Grid_Machinery");

            // Initial: Blueprints flex, Machinery none
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.IsFalse(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridMachinery.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Machinery Tab
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabMachinery;
                tabMachinery.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Machinery, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridMachinery.style.display.value);
            Assert.IsTrue(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsFalse(gridMachinery.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Blueprints Tab
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabBlueprints;
                tabBlueprints.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_MachinePurchase_DeductsFundsAndMarksOwned()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var btnBuy1 = root.Q<Button>("BtnBuy_Machine1");
            var btnBuy6 = root.Q<Button>("BtnBuy_Machine6");

            Assert.IsNotNull(btnBuy1, "BtnBuy_Machine1 must exist.");
            Assert.IsNotNull(btnBuy6, "BtnBuy_Machine6 must exist.");
            Assert.IsFalse(presenter.IsMachineOwned(0));
            Assert.IsFalse(presenter.IsMachineOwned(5));

            int acquiredMachine = -1;
            presenter.OnMachinePurchased += idx => acquiredMachine = idx;

            // Buy Machine 1 (Automatic Wire Straightener WS-02)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuy1;
                btnBuy1.SendEvent(evt);
            }

            Assert.AreEqual(0, acquiredMachine);
            Assert.IsTrue(presenter.IsMachineOwned(0));
            Assert.AreEqual("OWNED", btnBuy1.text);
            Assert.IsFalse(btnBuy1.enabledSelf);
            Assert.IsTrue(btnBuy1.ClassListContains(ManagementAppView.BuyBtnOwnedClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_ShowTab_ManagementTabId_SupportsBlueprintsAndMachinery()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery  = root.Q<VisualElement>("Grid_Machinery");
            var gridFacility   = root.Q<VisualElement>("Grid_Facility");
            var gridAutomation = root.Q<VisualElement>("Grid_Automation");

            // Test ShowTab via ManagementTabId.Machinery
            view.ShowTab(ManagementTabId.Machinery);
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            // Test ShowTab via ManagementTabId.Facility
            view.ShowTab(ManagementTabId.Facility);
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            // Test ShowTab via ManagementTabId.Automation
            view.ShowTab(ManagementTabId.Automation);
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridAutomation.style.display.value);

            // Test ShowTab via ManagementTabId.Blueprints
            view.ShowTab(ManagementTabId.Blueprints);
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            presenter.Dispose();
        }

        // =========================================================================
        // Phase 4.5 — Real Estate & Workshop Facility Tab Unit & Integration Tests
        // =========================================================================

        [Test]
        public void ManagementUXML_ContainsFacilityGridAndAllFacilityCards()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var gridFacility = root.Q<VisualElement>("Grid_Facility");
            Assert.IsNotNull(gridFacility, "Grid_Facility must exist.");
            Assert.IsTrue(gridFacility.ClassListContains("management-grid--hidden"));

            for (int i = 1; i <= 6; i++)
            {
                var card = root.Q<VisualElement>($"FacilityCard_{i}");
                Assert.IsNotNull(card, $"FacilityCard_{i} must exist.");

                var title = root.Q<Label>($"FacilityTitle_{i}");
                Assert.IsNotNull(title, $"FacilityTitle_{i} must exist.");

                var subtitle = root.Q<Label>($"FacilitySubtitle_{i}");
                Assert.IsNotNull(subtitle, $"FacilitySubtitle_{i} must exist.");

                var innerBox = root.Q<VisualElement>($"FacilityInnerBox_{i}");
                Assert.IsNotNull(innerBox, $"FacilityInnerBox_{i} must exist.");

                var level = root.Q<Label>($"FacilityLevel_{i}");
                Assert.IsNotNull(level, $"FacilityLevel_{i} must exist.");

                var buyBtn = root.Q<Button>($"BtnBuy_Facility{i}");
                Assert.IsNotNull(buyBtn, $"BtnBuy_Facility{i} must exist.");
            }
        }

        [Test]
        public void ManagementMVP_FacilityTabs_SwapsGridsAndTogglesActiveClasses()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var tabFacility   = root.Q<Button>("TabBtn_Facility");
            var tabBlueprints = root.Q<Button>("TabBtn_Blueprints");
            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery  = root.Q<VisualElement>("Grid_Machinery");
            var gridFacility   = root.Q<VisualElement>("Grid_Facility");

            // Initial: Blueprints flex, Facility none
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.IsFalse(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridFacility.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Facility Tab
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabFacility;
                tabFacility.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Facility, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridFacility.style.display.value);
            Assert.IsTrue(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsFalse(gridFacility.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Blueprints Tab back
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabBlueprints;
                tabBlueprints.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_FacilityPurchase_DeductsFundsAndMarksOwned()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var btnBuy1 = root.Q<Button>("BtnBuy_Facility1");
            var btnBuy6 = root.Q<Button>("BtnBuy_Facility6");

            Assert.IsNotNull(btnBuy1, "BtnBuy_Facility1 must exist.");
            Assert.IsNotNull(btnBuy6, "BtnBuy_Facility6 must exist.");
            Assert.IsFalse(presenter.IsFacilityOwned(0));
            Assert.IsFalse(presenter.IsFacilityOwned(5));

            int acquiredFacility = -1;
            presenter.OnFacilityPurchased += idx => acquiredFacility = idx;

            // Buy Facility 1 (Bay-02 Heavy Forging Hall)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuy1;
                btnBuy1.SendEvent(evt);
            }

            Assert.AreEqual(0, acquiredFacility);
            Assert.IsTrue(presenter.IsFacilityOwned(0));
            Assert.AreEqual("OWNED", btnBuy1.text);
            Assert.IsFalse(btnBuy1.enabledSelf);
            Assert.IsTrue(btnBuy1.ClassListContains(ManagementAppView.BuyBtnOwnedClass));

            presenter.Dispose();
        }

        // =========================================================================
        // Phase 4.6 — Factory Logistics & Automation Tab Unit & Integration Tests
        // =========================================================================

        [Test]
        public void ManagementUXML_ContainsAutomationGridAndAllAutomationCards()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var gridAutomation = root.Q<VisualElement>("Grid_Automation");
            Assert.IsNotNull(gridAutomation, "Grid_Automation must exist.");
            Assert.IsTrue(gridAutomation.ClassListContains("management-grid--hidden"));

            for (int i = 1; i <= 6; i++)
            {
                var card = root.Q<VisualElement>($"AutomationCard_{i}");
                Assert.IsNotNull(card, $"AutomationCard_{i} must exist.");

                var title = root.Q<Label>($"AutomationTitle_{i}");
                Assert.IsNotNull(title, $"AutomationTitle_{i} must exist.");

                var subtitle = root.Q<Label>($"AutomationSubtitle_{i}");
                Assert.IsNotNull(subtitle, $"AutomationSubtitle_{i} must exist.");

                var innerBox = root.Q<VisualElement>($"AutomationInnerBox_{i}");
                Assert.IsNotNull(innerBox, $"AutomationInnerBox_{i} must exist.");

                var level = root.Q<Label>($"AutomationLevel_{i}");
                Assert.IsNotNull(level, $"AutomationLevel_{i} must exist.");

                var buyBtn = root.Q<Button>($"BtnBuy_Automation{i}");
                Assert.IsNotNull(buyBtn, $"BtnBuy_Automation{i} must exist.");
            }
        }

        [Test]
        public void ManagementMVP_AutomationTabs_SwapsGridsAndTogglesActiveClasses()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var tabAutomation  = root.Q<Button>("TabBtn_Automation");
            var tabBlueprints  = root.Q<Button>("TabBtn_Blueprints");
            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery  = root.Q<VisualElement>("Grid_Machinery");
            var gridFacility   = root.Q<VisualElement>("Grid_Facility");
            var gridAutomation = root.Q<VisualElement>("Grid_Automation");

            // Initial: Blueprints flex, Automation none
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);
            Assert.IsFalse(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridAutomation.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Automation Tab
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabAutomation;
                tabAutomation.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Automation, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, gridAutomation.style.display.value);
            Assert.IsTrue(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsFalse(gridAutomation.ClassListContains(ManagementAppView.GridHiddenClass));

            // Click Blueprints Tab back
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabBlueprints;
                tabBlueprints.SendEvent(evt);
            }

            Assert.AreEqual(LicenseTabId.Blueprints, presenter.CurrentLicenseTab);
            Assert.IsTrue(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.AreEqual(DisplayStyle.Flex, gridBlueprints.style.display.value);
            Assert.AreEqual(DisplayStyle.None, gridAutomation.style.display.value);

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_AutomationPurchase_DeductsFundsAndMarksOwned()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var btnBuy1 = root.Q<Button>("BtnBuy_Automation1");
            var btnBuy6 = root.Q<Button>("BtnBuy_Automation6");

            Assert.IsNotNull(btnBuy1, "BtnBuy_Automation1 must exist.");
            Assert.IsNotNull(btnBuy6, "BtnBuy_Automation6 must exist.");
            Assert.IsFalse(presenter.IsAutomationOwned(0));
            Assert.IsFalse(presenter.IsAutomationOwned(5));

            int acquiredAutomation = -1;
            presenter.OnAutomationPurchased += idx => acquiredAutomation = idx;

            // Buy Automation 1 (Series-1 Conveyor Networks MK-1)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuy1;
                btnBuy1.SendEvent(evt);
            }

            Assert.AreEqual(0, acquiredAutomation);
            Assert.IsTrue(presenter.IsAutomationOwned(0));
            Assert.AreEqual("OWNED", btnBuy1.text);
            Assert.IsFalse(btnBuy1.enabledSelf);
            Assert.IsTrue(btnBuy1.ClassListContains(ManagementAppView.BuyBtnOwnedClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_AutomationTab_SwitchesAndDisplaysGrid()
        {
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var tabAutomation  = root.Q<Button>("TabBtn_Automation");
            var tabBlueprints  = root.Q<Button>("TabBtn_Blueprints");
            var tabMachinery   = root.Q<Button>("TabBtn_Machinery");
            var tabFacility    = root.Q<Button>("TabBtn_Facility");
            var gridBlueprints = root.Q<VisualElement>("Grid_Blueprints");
            var gridMachinery  = root.Q<VisualElement>("Grid_Machinery");
            var gridFacility   = root.Q<VisualElement>("Grid_Facility");
            var gridAutomation = root.Q<VisualElement>("Grid_Automation");

            Assert.IsNotNull(tabAutomation, "TabBtn_Automation must exist.");
            Assert.IsNotNull(gridAutomation, "Grid_Automation must exist.");

            // Click TabBtn_Automation
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = tabAutomation;
                tabAutomation.SendEvent(evt);
            }

            Assert.AreEqual(DisplayStyle.Flex, gridAutomation.style.display.value, "Grid_Automation must be Flex.");
            Assert.AreEqual(DisplayStyle.None, gridBlueprints.style.display.value, "Grid_Blueprints must be None.");
            Assert.AreEqual(DisplayStyle.None, gridMachinery.style.display.value, "Grid_Machinery must be None.");
            Assert.AreEqual(DisplayStyle.None, gridFacility.style.display.value, "Grid_Facility must be None.");

            Assert.IsFalse(gridAutomation.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridBlueprints.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridMachinery.ClassListContains(ManagementAppView.GridHiddenClass));
            Assert.IsTrue(gridFacility.ClassListContains(ManagementAppView.GridHiddenClass));

            Assert.IsTrue(tabAutomation.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabBlueprints.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabMachinery.ClassListContains(ManagementAppView.TabBtnActiveClass));
            Assert.IsFalse(tabFacility.ClassListContains(ManagementAppView.TabBtnActiveClass));

            presenter.Dispose();
        }

        [Test]
        public void ManagementMVP_AllCategoryBuyButtons_TriggerEconomySpend()
        {
            var ecoGO = new GameObject("Test_EconomyManager");
            var eco = ecoGO.AddComponent<IronLegacy.Economy.EconomyManager>();
            eco.Earn(25000, "Seed Funds");
            int initialBalance = eco.CurrentBalance;

            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml");
            var root = template.CloneTree();

            var view = new ManagementAppView(root);
            var presenter = new ManagementAppPresenter(view);
            presenter.Initialize();

            var btnUnlockBlueprint = root.Q<Button>("BtnUnlock_Permit1");
            var btnBuyMachine      = root.Q<Button>("BtnBuy_Machine1");
            var btnBuyFacility     = root.Q<Button>("BtnBuy_Facility1");
            var btnBuyAutomation   = root.Q<Button>("BtnBuy_Automation1");

            Assert.IsNotNull(btnUnlockBlueprint, "BtnUnlock_Permit1 must exist.");
            Assert.IsNotNull(btnBuyMachine, "BtnBuy_Machine1 must exist.");
            Assert.IsNotNull(btnBuyFacility, "BtnBuy_Facility1 must exist.");
            Assert.IsNotNull(btnBuyAutomation, "BtnBuy_Automation1 must exist.");

            // 1. Purchase Blueprint 1 (Price: 350)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnUnlockBlueprint;
                btnUnlockBlueprint.SendEvent(evt);
            }
            Assert.IsTrue(presenter.IsBlueprintUnlocked(0));
            Assert.AreEqual("UNLOCKED", btnUnlockBlueprint.text);
            Assert.IsFalse(btnUnlockBlueprint.enabledSelf);
            Assert.AreEqual(initialBalance - 350, eco.CurrentBalance);

            // 2. Purchase Machine 1 (Price: 850)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuyMachine;
                btnBuyMachine.SendEvent(evt);
            }
            Assert.IsTrue(presenter.IsMachineOwned(0));
            Assert.AreEqual("OWNED", btnBuyMachine.text);
            Assert.IsFalse(btnBuyMachine.enabledSelf);
            Assert.AreEqual(initialBalance - 350 - 850, eco.CurrentBalance);

            // 3. Purchase Facility Expansion 1 (Price: 1500)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuyFacility;
                btnBuyFacility.SendEvent(evt);
            }
            Assert.IsTrue(presenter.IsFacilityOwned(0));
            Assert.AreEqual("OWNED", btnBuyFacility.text);
            Assert.IsFalse(btnBuyFacility.enabledSelf);
            Assert.AreEqual(initialBalance - 350 - 850 - 1500, eco.CurrentBalance);

            // 4. Purchase Automation Tech 1 (Price: 1100)
            using (var evt = ClickEvent.GetPooled())
            {
                evt.target = btnBuyAutomation;
                btnBuyAutomation.SendEvent(evt);
            }
            Assert.IsTrue(presenter.IsAutomationOwned(0));
            Assert.AreEqual("OWNED", btnBuyAutomation.text);
            Assert.IsFalse(btnBuyAutomation.enabledSelf);
            Assert.AreEqual(initialBalance - 350 - 850 - 1500 - 1100, eco.CurrentBalance);

            presenter.Dispose();
            Object.DestroyImmediate(ecoGO);
        }
    }
}

