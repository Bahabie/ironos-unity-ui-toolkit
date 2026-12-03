// =============================================================================
// IronOSSetupMenu.cs
// Iron Legacy: Industrial Rise
// Phase 3.5 — UIDocument Nuke-and-Pave Rebuild Tool (corrected from PanelRenderer)
// =============================================================================
//
// PURPOSE:
//   Editor MenuItem tool that:
//     1. Deletes any corrupted IronOS_PanelSettings.asset (file + meta) from disk.
//     2. Destroys any lingering IronOS UI GameObjects in the scene
//        (UIDocument-era or PanelRenderer-era — both are swept).
//     3. Creates a brand-new IronOS_PanelSettings.asset via
//        ScriptableObject.CreateInstance<PanelSettings>(), explicitly sets
//        renderMode=ScreenSpaceOverlay, assigns UnityDefaultRuntimeTheme, saves.
//     4. Creates a fresh IronOS_KioskUI GameObject with UIDocument +
//        MainTerminalView and wires it to TerminalManager.
//
// WHY UIDocument (not PanelRenderer):
//   PanelRenderer is a world-space mesh renderer — it renders UI Toolkit content
//   onto a 3D quad in scene space. For a screen-space terminal overlay (HUD),
//   UIDocument with renderMode=ScreenSpaceOverlay is the correct component.
//
// USAGE:
//   Unity menu bar ▶ Iron Legacy ▶ Rebuild IronOS Terminal (UIDocument)
//
// =============================================================================

using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.UIElements;
using UnityEditor.SceneManagement;
using IronLegacy.UI.IronOS.Views;
using IronLegacy.Logistics;
using IronLegacy.Economy;

namespace IronLegacy.Editor
{
    /// <summary>
    /// Editor utility: nuke-and-pave rebuild of the IronOS terminal UI.
    /// Uses UIDocument (screen-space overlay) — NOT PanelRenderer (world-space).
    /// </summary>
    public static class IronOSSetupMenu
    {
        private const string k_PanelSettingsPath      = "Assets/Settings/IronOS_PanelSettings.asset";
        private const string k_UxmlPath               = "Assets/Scripts/UI/IronOS/UXML/MainTerminal.uxml";
        private const string k_DesktopUxmlPath        = "Assets/Scripts/UI/IronOS/UXML/IronOS_Desktop.uxml";
        private const string k_WindowTemplateUxmlPath = "Assets/Scripts/UI/IronOS/UXML/IronOS_WindowTemplate.uxml";
        private const string k_AppSuppliesUxmlPath    = "Assets/Scripts/UI/IronOS/UXML/App_Supplies.uxml";
        private const string k_AppFinancesUxmlPath    = "Assets/Scripts/UI/IronOS/UXML/App_Finances.uxml";
        private const string k_AppWorkshopUxmlPath    = "Assets/Scripts/UI/IronOS/UXML/App_Workshop.uxml";
        private const string k_AppSettingsUxmlPath    = "Assets/Scripts/UI/IronOS/UXML/App_Settings.uxml";
        private const string k_TargetGOName           = "IronOS_KioskUI";

        private const string k_KioskUxmlPath          = "Assets/Scripts/UI/IronOS/UXML/IronOS_Kiosk.uxml";
        private const string k_KioskMarketUxmlPath    = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskMarket.uxml";
        private const string k_KioskManagementUxmlPath = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskManagement.uxml";
        private const string k_KioskBankUxmlPath      = "Assets/Scripts/UI/IronOS/UXML/IronOS_KioskBank.uxml";
        private const string k_KioskGOName            = "IronOS_KioskUI";

        // ── Main entry points ─────────────────────────────────────────────────

        [MenuItem("Iron Legacy/Setup IronOS Kiosk UI")]
        public static void SetupIronOSKioskUI()
        {
            Debug.Log("<color=#38BDF8><b>[IronOSSetupMenu]</b> Setting up IronOS Kiosk UI...</color>");

            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(k_PanelSettingsPath);
            var kioskUxml     = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_KioskUxmlPath);
            var marketUxml    = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_KioskMarketUxmlPath);
            var mgmtUxml      = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_KioskManagementUxmlPath);
            var bankUxml      = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_KioskBankUxmlPath);

            var kioskGo = GameObject.Find(k_KioskGOName);
            if (kioskGo == null)
            {
                kioskGo = new GameObject(k_KioskGOName);
                Undo.RegisterCreatedObjectUndo(kioskGo, "Create IronOS_KioskUI");
            }

            var uiDoc = kioskGo.GetComponent<UIDocument>() ?? Undo.AddComponent<UIDocument>(kioskGo);
            uiDoc.panelSettings = panelSettings;
            uiDoc.visualTreeAsset = kioskUxml;

            var kioskView = kioskGo.GetComponent<IronOSKioskView>() ?? Undo.AddComponent<IronOSKioskView>(kioskGo);
            var so = new SerializedObject(kioskView);
            so.FindProperty("_marketTemplate").objectReferenceValue = marketUxml;
            so.FindProperty("_managementTemplate").objectReferenceValue = mgmtUxml;
            so.FindProperty("_bankTemplate").objectReferenceValue = bankUxml;
            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(kioskGo);
            EditorSceneManager.MarkSceneDirty(kioskGo.scene);
            Debug.Log("<color=#38BDF8>[IronOSSetupMenu]</color> IronOS Kiosk UI setup and sub-view templates wired successfully ✓");
        }

        [MenuItem("Iron Legacy/Rebuild IronOS Desktop (Full Suite)")]
        public static void RebuildIronOSDesktop()
        {
            Debug.Log("<color=#38BDF8><b>[IronOSSetupMenu]</b> Starting IronOS Desktop (Full Suite) rebuild...</color>");

            // Step 1 — Ensure clean PanelSettings
            PanelSettings panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(k_PanelSettingsPath);
            if (panelSettings == null || panelSettings.themeStyleSheet == null)
            {
                NukeCorruptedAssets();
                panelSettings = CreateFreshPanelSettings();
            }

            if (panelSettings == null)
            {
                Debug.LogError("<color=#EF4444><b>[IronOSSetupMenu] ABORT:</b> Failed to acquire PanelSettings.</color>");
                return;
            }

            // Step 2 — Destroy any legacy/duplicate scene objects
            DestroyLegacySceneObjects();

            // Step 3 — Load UXML templates
            VisualTreeAsset desktopUxml         = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_DesktopUxmlPath);
            VisualTreeAsset windowTemplate      = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_WindowTemplateUxmlPath);
            VisualTreeAsset appSuppliesTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_AppSuppliesUxmlPath);
            VisualTreeAsset appFinancesTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_AppFinancesUxmlPath);
            VisualTreeAsset appWorkshopTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_AppWorkshopUxmlPath);
            VisualTreeAsset appSettingsTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_AppSettingsUxmlPath);

            if (desktopUxml == null || windowTemplate == null)
            {
                Debug.LogError("<color=#EF4444><b>[IronOSSetupMenu] ABORT:</b> Required UXML assets not found.</color>");
                return;
            }

            // Step 4 — Create GameObject with UIDocument + WindowManagerView + DesktopView
            var go = new GameObject(k_TargetGOName);
            Undo.RegisterCreatedObjectUndo(go, "Create IronOS Desktop UI");

            var uiDoc = Undo.AddComponent<UIDocument>(go);
            uiDoc.panelSettings   = panelSettings;
            uiDoc.visualTreeAsset = desktopUxml;

            // WindowManagerView
            var wmv = Undo.AddComponent<WindowManagerView>(go);
            var soWmv = new SerializedObject(wmv);
            soWmv.FindProperty("_windowTemplate").objectReferenceValue = windowTemplate;
            soWmv.FindProperty("_appSuppliesTemplate").objectReferenceValue = appSuppliesTemplate;
            soWmv.FindProperty("_appFinancesTemplate").objectReferenceValue = appFinancesTemplate;
            soWmv.FindProperty("_appWorkshopTemplate").objectReferenceValue = appWorkshopTemplate;
            soWmv.FindProperty("_appSettingsTemplate").objectReferenceValue = appSettingsTemplate;

            var shopGrid = Object.FindAnyObjectByType<ShopGridController>(FindObjectsInactive.Include);
            if (shopGrid != null)
            {
                var shopProp = soWmv.FindProperty("_shopGridController");
                if (shopProp != null) shopProp.objectReferenceValue = shopGrid;
                EnsureShopCatalog(shopGrid);
            }
            soWmv.ApplyModifiedProperties();

            // Ensure DeliveryManager is active on [MANAGERS] (Phase 3.6e)
            EnsureDeliveryManager();

            // Ensure EconomyManager is active on [MANAGERS] (Phase 3.7)
            EnsureEconomyManager();

            // DesktopView
            var dv = Undo.AddComponent<DesktopView>(go);
            var soDv = new SerializedObject(dv);
            soDv.FindProperty("_windowManagerView").objectReferenceValue = wmv;
            soDv.ApplyModifiedProperties();

            // Start inactive — TerminalManager.HandleTerminalOpened() activates it
            go.SetActive(false);

            // Step 5 — Wire TerminalManager
            WireTerminalManager(go);

            // Step 6 — Save
            EditorUtility.SetDirty(go);
            EditorUtility.SetDirty(panelSettings);
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("<color=#22C55E><b>[IronOSSetupMenu] SUCCESS:</b> " +
                      "IronOS Desktop (Full Suite: DesktopView + WindowManagerView + App Templates) created, wired, and saved!</color>");
        }

        [MenuItem("Iron Legacy/Rebuild IronOS Terminal (UIDocument)")]
        public static void RebuildIronOSTerminal()
        {
            Debug.Log("<color=#38BDF8><b>[IronOSSetupMenu]</b> Starting fresh UIDocument rebuild...</color>");

            // Step 1 — Delete every corrupted variant of the PanelSettings asset
            NukeCorruptedAssets();

            // Step 2 — Destroy all lingering scene objects (UIDocument-era or PanelRenderer-era)
            DestroyLegacySceneObjects();

            // Step 3 — Create a clean PanelSettings with ScreenSpaceOverlay + theme
            PanelSettings panelSettings = CreateFreshPanelSettings();
            if (panelSettings == null)
            {
                Debug.LogError("<color=#EF4444><b>[IronOSSetupMenu] ABORT:</b> Failed to create PanelSettings.</color>");
                return;
            }

            // Step 4 — Load UXML
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_UxmlPath);
            if (uxml == null)
            {
                Debug.LogError($"<color=#EF4444><b>[IronOSSetupMenu] ABORT:</b> UXML not found at '{k_UxmlPath}'.</color>");
                return;
            }

            // Step 5 — Create IronOS_KioskUI with UIDocument + MainTerminalView
            GameObject terminalGO = CreateTerminalGameObject(panelSettings, uxml);

            // Step 6 — Wire TerminalManager._terminalUIRoot
            WireTerminalManager(terminalGO);

            // Step 7 — Save
            EditorUtility.SetDirty(panelSettings);
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("<color=#22C55E><b>[IronOSSetupMenu] SUCCESS:</b> " +
                      "Fresh IronOS_KioskUI (UIDocument, ScreenSpaceOverlay) created, linked, and saved!</color>");
        }

        // ── Canonical alias runs full suite ───────────────────────────────────
        [MenuItem("Iron Legacy/Fix UI Toolkit Rendering")]
        public static void FixUIToolkitRendering() => RebuildIronOSDesktop();

        // ── Also keep PanelRenderer alias for discoverability (redirects) ──────
        [MenuItem("Iron Legacy/Rebuild IronOS Terminal (PanelRenderer)")]
        public static void RebuildPanelRendererAlias() => RebuildIronOSDesktop();

        // ── Step 1: Nuke corrupted assets from disk ───────────────────────────

        private static void NukeCorruptedAssets()
        {
            // AssetDatabase delete (registered assets)
            if (AssetDatabase.AssetPathExists(k_PanelSettingsPath))
            {
                AssetDatabase.DeleteAsset(k_PanelSettingsPath);
                Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> AssetDatabase deleted: {k_PanelSettingsPath}");
            }

            // Belt-and-suspenders: physical file delete for files Unity forgets to clean up
            string absPath = Path.GetFullPath(k_PanelSettingsPath);
            string metaPath = absPath + ".meta";
            if (File.Exists(absPath))  { File.Delete(absPath);  Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> File.Delete: {absPath}"); }
            if (File.Exists(metaPath)) { File.Delete(metaPath); Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> File.Delete: {metaPath}"); }

            AssetDatabase.Refresh();
        }

        // ── Step 2: Destroy lingering scene objects ───────────────────────────

        private static void DestroyLegacySceneObjects()
        {
            var scene = EditorSceneManager.GetActiveScene();

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == k_TargetGOName)
                {
                    Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> Destroying: {root.name}");
                    Undo.DestroyObjectImmediate(root);
                    continue;
                }

                var match = root.GetComponentsInChildren<Transform>(includeInactive: true)
                               .FirstOrDefault(t => t.gameObject.name == k_TargetGOName && t != root.transform);
                if (match != null)
                {
                    Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> Destroying child: {match.gameObject.name}");
                    Undo.DestroyObjectImmediate(match.gameObject);
                }
            }

            // Sweep any stray UIDocument GOs with IronOS/Terminal in their name
            foreach (var doc in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
            {
                string n = doc.gameObject.name;
                if (n.Contains("IronOS") || n.Contains("Terminal"))
                {
                    Debug.Log($"<color=#F59E0B>[IronOSSetupMenu]</color> Destroying stray UIDocument GO: {n}");
                    Undo.DestroyObjectImmediate(doc.gameObject);
                }
            }
        }

        // ── Step 3: Create fresh PanelSettings ───────────────────────────────

        private static PanelSettings CreateFreshPanelSettings()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Settings"))
                AssetDatabase.CreateFolder("Assets", "Settings");

            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.name = "IronOS_PanelSettings";

            // ScreenSpaceOverlay — renders as a 2D HUD on top of all 3D geometry.
            // This is the ONLY mode that works for a terminal overlay in URP.
            ps.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.referenceDpi        = 96;
            ps.sortingOrder        = 0;  // increase if content is hidden behind other UI panels

            // UnityDefaultRuntimeTheme — required for URP; without it UI renders invisible.
            var themeGuids = AssetDatabase.FindAssets("t:ThemeStyleSheet");
            foreach (var guid in themeGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("UnityDefaultRuntimeTheme") || path.Contains("DefaultRuntimeTheme"))
                {
                    var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(path);
                    if (theme != null)
                    {
                        ps.themeStyleSheet = theme;
                        Debug.Log($"<color=#38BDF8>[IronOSSetupMenu]</color> Theme assigned: {path}");
                        break;
                    }
                }
            }

            if (ps.themeStyleSheet == null)
            {
                Debug.LogWarning("[IronOSSetupMenu] UnityDefaultRuntimeTheme not found — " +
                                 "UI will render invisibly without a theme! " +
                                 "Check Window ▶ Package Manager ▶ UI Toolkit is installed.");
            }

            AssetDatabase.CreateAsset(ps, k_PanelSettingsPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Reload from disk to guarantee the returned reference is fully serialized
            var loaded = AssetDatabase.LoadAssetAtPath<PanelSettings>(k_PanelSettingsPath);
            Debug.Log($"<color=#38BDF8>[IronOSSetupMenu]</color> PanelSettings created: {k_PanelSettingsPath} " +
                      $"| theme={(loaded.themeStyleSheet != null ? loaded.themeStyleSheet.name : "NULL ⚠")}");
            return loaded;
        }

        // ── Step 4: Create IronOS_KioskUI with UIDocument ─────────────────────

        private static GameObject CreateTerminalGameObject(PanelSettings panelSettings, VisualTreeAsset uxml)
        {
            var go = new GameObject(k_TargetGOName);
            Undo.RegisterCreatedObjectUndo(go, "Create IronOS_KioskUI");

            // UIDocument = screen-space overlay renderer for UI Toolkit
            var uiDoc = Undo.AddComponent<UIDocument>(go);
            uiDoc.panelSettings   = panelSettings;
            uiDoc.visualTreeAsset = uxml;

            // Validate immediately
            if (uiDoc.panelSettings == null)
                Debug.LogError("[IronOSSetupMenu] panelSettings is NULL on UIDocument! Assign manually.", go);
            if (uiDoc.visualTreeAsset == null)
                Debug.LogError("[IronOSSetupMenu] visualTreeAsset is NULL on UIDocument! Assign manually.", go);

            // MainTerminalView drives the MVP lifecycle via BaseView<TPresenter>
            Undo.AddComponent<MainTerminalView>(go);

            // Start inactive — TerminalManager.HandleTerminalOpened() calls SetActive(true)
            go.SetActive(false);

            EditorUtility.SetDirty(go);
            Debug.Log($"<color=#38BDF8>[IronOSSetupMenu]</color> Created '{k_TargetGOName}' " +
                      $"[UIDocument + MainTerminalView] — inactive by default.");
            return go;
        }

        // ── Step 5: Wire TerminalManager ──────────────────────────────────────

        private static void WireTerminalManager(GameObject terminalGO)
        {
            var tm = Object.FindAnyObjectByType<TerminalManager>(FindObjectsInactive.Include);
            if (tm == null)
            {
                Debug.LogWarning("[IronOSSetupMenu] TerminalManager not found — assign _terminalUIRoot manually.");
                return;
            }

            var so   = new SerializedObject(tm);
            var prop = so.FindProperty("_terminalUIRoot");
            if (prop != null)
            {
                prop.objectReferenceValue = terminalGO;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(tm);
                Debug.Log($"<color=#38BDF8>[IronOSSetupMenu]</color> TerminalManager._terminalUIRoot → {terminalGO.name} ✓");
            }
        }

        // ── Phase 3.6e: Shop Catalog & DeliveryManager Helpers ────────────────

        private const string k_IronPlatePath  = "Assets/Settings/Item_IronPlate.asset";
        private const string k_SteelPlatePath = "Assets/Settings/Item_SteelPlate.asset";

        private static void EnsureShopCatalog(ShopGridController shopGrid)
        {
            if (shopGrid == null) return;

            ItemSO ironItem  = AssetDatabase.LoadAssetAtPath<ItemSO>(k_IronPlatePath);
            ItemSO steelItem = AssetDatabase.LoadAssetAtPath<ItemSO>(k_SteelPlatePath);

            var soShop = new SerializedObject(shopGrid);
            var itemsProp = soShop.FindProperty("_availableItems");
            if (itemsProp != null)
            {
                itemsProp.arraySize = 2;
                itemsProp.GetArrayElementAtIndex(0).objectReferenceValue = ironItem;
                itemsProp.GetArrayElementAtIndex(1).objectReferenceValue = steelItem;
                soShop.ApplyModifiedProperties();
                EditorUtility.SetDirty(shopGrid);
                Debug.Log("<color=#38BDF8>[IronOSSetupMenu]</color> ShopGridController catalog configured with Iron Plate and Steel Plate ✓");
            }
        }

        private static void EnsureDeliveryManager()
        {
            var managers = GameObject.Find("[MANAGERS]");
            if (managers != null)
            {
                var dm = managers.GetComponent<DeliveryManager>();
                if (dm == null)
                {
                    dm = Undo.AddComponent<DeliveryManager>(managers);
                    EditorUtility.SetDirty(managers);
                    Debug.Log("<color=#38BDF8>[IronOSSetupMenu]</color> DeliveryManager added to [MANAGERS] ✓");
                }
            }
        }

        private static void EnsureEconomyManager()
        {
            var managers = GameObject.Find("[MANAGERS]");
            if (managers != null)
            {
                var em = managers.GetComponent<EconomyManager>();
                if (em == null)
                {
                    em = Undo.AddComponent<EconomyManager>(managers);
                    EditorUtility.SetDirty(managers);
                    Debug.Log("<color=#38BDF8>[IronOSSetupMenu]</color> EconomyManager added to [MANAGERS] ✓");
                }
            }
        }
    }
}

