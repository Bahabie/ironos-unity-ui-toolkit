// =============================================================================
// IronLegacyUISetup.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 / 3.3 — UI Canvas Hierarchy Generator
// =============================================================================
//
// PURPOSE:
//   Editor MenuItem that generates the full UI Canvas hierarchy for both the
//   PC Terminal order panel and the three mini-game HUD panels. Replaces
//   manual drag-and-drop setup and ensures Inspector wiring is correct by
//   connecting all serialized fields and Button.onClick listeners in code.
//
// USAGE:
//   Unity menu bar ▶ Iron Legacy ▶ Setup UI Canvas
//
// WHAT IT CREATES:
//   [MAIN_CANVAS]
//     └─ Terminal_Panel          TerminalUI component
//          ├─ Header_Text        (TMP — "TERMINAL")
//          ├─ ItemName_Text      (TMP — item name placeholder)
//          ├─ Quantity_Text      (TMP — quantity placeholder)
//          ├─ Reward_Text        (TMP — reward placeholder)
//          ├─ Accept_Button      → TerminalUI.OnAcceptOrderClicked(null)
//          └─ Close_Button       → TerminalUI.OnCloseButtonClicked()
//
//     └─ Minigame_HUD_Panel      MinigameHUD component
//          ├─ Phase_Label        (TMP — active mini-game name)
//          ├─ WireDrawing_Panel
//          │    ├─ Tension_Fill        (Image radial — NormalisedTension)
//          │    ├─ Tension_Label       (TMP — tension %)
//          │    └─ DrawProgress_Fill   (Image horizontal — draw progress)
//          ├─ Heading_Panel
//          │    ├─ HeadingArc_Fill     (Image radial — countdown arc)
//          │    ├─ PerfectZone_Marker  (Image — perfect hit indicator)
//          │    └─ HeadingResult_Label (TMP — PERFECT!/GOOD/MISSED)
//          └─ Cutting_Panel
//               ├─ Deviation_Slider   (Slider — lateral drift)
//               ├─ BladeProgress_Fill (Image horizontal — blade advance)
//               └─ CutQuality_Label   (TMP — PERFECT/GOOD/ROUGH/FAILED)
//
// INSPECTOR WIRING NOTE:
//   All serialized fields on TerminalUI and MinigameHUD are wired via
//   SerializedObject / SerializedProperty so that Undo is fully registered
//   and the scene is correctly dirtied — following IronLegacySceneSetup.cs
//   conventions. Button.onClick events use persistent UnityEvent calls added
//   via UnityEditor.Events.UnityEventTools.
//
// UNDO:
//   The entire hierarchy is wrapped in a single Undo group — one Ctrl+Z
//   tears the whole canvas down.
//
// =============================================================================

using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.Events;
using TMPro;
using IronLegacy.Visuals;

namespace IronLegacy.Editor
{
    /// <summary>
    /// Provides a single-click MenuItem to build the full UI Canvas hierarchy
    /// for the PC Terminal and mini-game HUD panels, with all serialized
    /// Inspector fields pre-wired.
    /// </summary>
    public static class IronLegacyUISetup
    {
        // ── Layout Constants ──────────────────────────────────────────────────

        /// <summary>Reference canvas resolution (matches 1080p UI design).</summary>
        private static readonly Vector2 k_ReferenceResolution = new Vector2(1920f, 1080f);

        // Terminal panel dimensions
        private const float k_TerminalPanelW = 480f;
        private const float k_TerminalPanelH = 340f;

        // HUD panel dimensions
        private const float k_HudPanelW   = 360f;
        private const float k_HudPanelH   = 280f;

        // Fill/slider/button sizes
        private const float k_FillSize    = 120f;
        private const float k_ButtonW     = 160f;
        private const float k_ButtonH     = 44f;

        // Semi-transparent dark background colour for panels
        private static readonly Color k_PanelBg = new Color(0.05f, 0.05f, 0.10f, 0.88f);

        // ── Menu Item ─────────────────────────────────────────────────────────

        [MenuItem("Iron Legacy/Setup UI Canvas")]
        private static void SetupUICanvas()
        {
            // Warn if the active scene is untitled.
            if (string.IsNullOrEmpty(
                    UnityEngine.SceneManagement.SceneManager.GetActiveScene().path))
            {
                Debug.LogWarning(
                    "[IronLegacy UI Setup] Active scene is unsaved. " +
                    "Save the scene before running setup to preserve undo history.");
            }

            // Single Undo group — one Ctrl+Z tears the whole canvas down.
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Iron Legacy Setup UI Canvas");
            int undoGroup = Undo.GetCurrentGroup();

            // ── Canvas root ───────────────────────────────────────────────────
            GameObject canvasGO = CreateCanvas();

            // ── Terminal_Panel ────────────────────────────────────────────────
            CreateTerminalPanel(canvasGO.transform);

            // ── Minigame_HUD_Panel ────────────────────────────────────────────
            CreateMinigameHUDPanel(canvasGO.transform);

            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log(
                "[IronLegacy UI Setup] [MAIN_CANVAS] hierarchy created. " +
                "All TerminalUI and MinigameHUD serialized fields are pre-wired. " +
                "Assign TerminalManager._terminalUIRoot to Terminal_Panel in the Inspector.");
        }

        // ── Canvas Factory ────────────────────────────────────────────────────

        /// <summary>
        /// Creates the root [MAIN_CANVAS] GameObject with Canvas, CanvasScaler,
        /// and GraphicRaycaster components configured for Screen Space - Overlay.
        /// </summary>
        private static GameObject CreateCanvas()
        {
            GameObject go = new GameObject("[MAIN_CANVAS]");
            Undo.RegisterCreatedObjectUndo(go, "Create [MAIN_CANVAS]");

            Canvas canvas = Undo.AddComponent<Canvas>(go);
            canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;

            CanvasScaler scaler = Undo.AddComponent<CanvasScaler>(go);
            scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = k_ReferenceResolution;
            scaler.screenMatchMode     = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight  = 0.5f;

            Undo.AddComponent<GraphicRaycaster>(go);

            return go;
        }

        // ─────────────────────────────────────────────────────────────────────
        // TERMINAL PANEL
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds Terminal_Panel and all child elements, then wires all
        /// serialized fields and Button.onClick events on TerminalUI.
        /// </summary>
        private static void CreateTerminalPanel(Transform canvasTransform)
        {
            // ── Root panel ────────────────────────────────────────────────────
            GameObject panelGO = CreateUIObject("Terminal_Panel", canvasTransform);
            SetAnchors(panelGO, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            SetSizeDelta(panelGO, new Vector2(k_TerminalPanelW, k_TerminalPanelH));
            AddImage(panelGO, k_PanelBg);

            // Attach TerminalUI first so SerializedObject can be built from it.
            TerminalUI terminalUI = Undo.AddComponent<TerminalUI>(panelGO);

            // ── Header label ──────────────────────────────────────────────────
            GameObject headerGO = CreateUIObject("Header_Text", panelGO.transform);
            SetAnchors(headerGO, new Vector2(0f, 1f), new Vector2(1f, 1f));
            RectTransform headerRT = headerGO.GetComponent<RectTransform>();
            headerRT.offsetMin = new Vector2(0f, -60f);
            headerRT.offsetMax = new Vector2(0f,   0f);
            TextMeshProUGUI headerTMP = Undo.AddComponent<TextMeshProUGUI>(headerGO);
            headerTMP.text      = "TERMINAL";
            headerTMP.fontSize  = 26f;
            headerTMP.fontStyle = FontStyles.Bold;
            headerTMP.alignment = TextAlignmentOptions.Center;
            headerTMP.color     = Color.white;

            // ── Item Name text ────────────────────────────────────────────────
            GameObject itemNameGO = CreateUIObject("ItemName_Text", panelGO.transform);
            SetAnchors(itemNameGO, new Vector2(0.05f, 0.70f), new Vector2(0.95f, 0.88f));
            TextMeshProUGUI itemNameTMP = Undo.AddComponent<TextMeshProUGUI>(itemNameGO);
            itemNameTMP.text      = "— No active order —";
            itemNameTMP.fontSize  = 18f;
            itemNameTMP.alignment = TextAlignmentOptions.MidlineLeft;
            itemNameTMP.color     = new Color(0.9f, 0.9f, 0.9f, 1f);

            // ── Quantity text ─────────────────────────────────────────────────
            GameObject quantityGO = CreateUIObject("Quantity_Text", panelGO.transform);
            SetAnchors(quantityGO, new Vector2(0.05f, 0.50f), new Vector2(0.55f, 0.66f));
            TextMeshProUGUI quantityTMP = Undo.AddComponent<TextMeshProUGUI>(quantityGO);
            quantityTMP.text      = "Qty: —";
            quantityTMP.fontSize  = 16f;
            quantityTMP.alignment = TextAlignmentOptions.MidlineLeft;
            quantityTMP.color     = new Color(0.75f, 0.90f, 0.75f, 1f);

            // ── Reward text ───────────────────────────────────────────────────
            GameObject rewardGO = CreateUIObject("Reward_Text", panelGO.transform);
            SetAnchors(rewardGO, new Vector2(0.55f, 0.50f), new Vector2(0.95f, 0.66f));
            TextMeshProUGUI rewardTMP = Undo.AddComponent<TextMeshProUGUI>(rewardGO);
            rewardTMP.text      = "Reward: $—";
            rewardTMP.fontSize  = 16f;
            rewardTMP.alignment = TextAlignmentOptions.MidlineLeft;
            rewardTMP.color     = new Color(0.95f, 0.85f, 0.30f, 1f);

            // ── Accept Button ─────────────────────────────────────────────────
            GameObject acceptGO = CreateUIObject("Accept_Button", panelGO.transform);
            SetAnchors(acceptGO, new Vector2(0.05f, 0.05f), new Vector2(0.05f, 0.05f));
            SetSizeDelta(acceptGO, new Vector2(k_ButtonW, k_ButtonH));
            acceptGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(k_ButtonW * 0.5f + 16f, k_ButtonH * 0.5f + 16f);
            Image acceptImg = Undo.AddComponent<Image>(acceptGO);
            acceptImg.color = new Color(0.15f, 0.55f, 0.25f, 1f);
            Button acceptBtn = Undo.AddComponent<Button>(acceptGO);
            acceptBtn.targetGraphic = acceptImg;

            GameObject acceptLabelGO = CreateUIObject("Accept_Label", acceptGO.transform);
            SetAnchors(acceptLabelGO, Vector2.zero, Vector2.one);
            TextMeshProUGUI acceptLabel = Undo.AddComponent<TextMeshProUGUI>(acceptLabelGO);
            acceptLabel.text      = "Accept Order";
            acceptLabel.fontSize  = 14f;
            acceptLabel.fontStyle = FontStyles.Bold;
            acceptLabel.alignment = TextAlignmentOptions.Center;
            acceptLabel.color     = Color.white;

            // ── Close Button ──────────────────────────────────────────────────
            GameObject closeGO = CreateUIObject("Close_Button", panelGO.transform);
            SetAnchors(closeGO, new Vector2(0.95f, 0.05f), new Vector2(0.95f, 0.05f));
            SetSizeDelta(closeGO, new Vector2(k_ButtonW, k_ButtonH));
            closeGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(-(k_ButtonW * 0.5f + 16f), k_ButtonH * 0.5f + 16f);
            Image closeImg = Undo.AddComponent<Image>(closeGO);
            closeImg.color = new Color(0.55f, 0.15f, 0.15f, 1f);
            Button closeBtn = Undo.AddComponent<Button>(closeGO);
            closeBtn.targetGraphic = closeImg;

            GameObject closeLabelGO = CreateUIObject("Close_Label", closeGO.transform);
            SetAnchors(closeLabelGO, Vector2.zero, Vector2.one);
            TextMeshProUGUI closeLabel = Undo.AddComponent<TextMeshProUGUI>(closeLabelGO);
            closeLabel.text      = "Close";
            closeLabel.fontSize  = 14f;
            closeLabel.fontStyle = FontStyles.Bold;
            closeLabel.alignment = TextAlignmentOptions.Center;
            closeLabel.color     = Color.white;

            // ── Wire serialized fields on TerminalUI ──────────────────────────
            SerializedObject so = new SerializedObject(terminalUI);
            // _panelRoot → the panel root itself so HandleTerminalOpened/Closed
            // can toggle visibility on the root object
            SetSerializedObjectRef(so, "_panelRoot",    panelGO);
            SetSerializedObjectRef(so, "_itemNameText", itemNameTMP);
            SetSerializedObjectRef(so, "_quantityText", quantityTMP);
            SetSerializedObjectRef(so, "_rewardText",   rewardTMP);
            so.ApplyModifiedProperties();

            // ── Wire Button.onClick persistent listeners ───────────────────────
            // Accept: calls OnAcceptOrderClicked(null).
            // null is guarded inside TerminalUI; the designer will assign a real
            // OrderSO via SetOrder() / OrderManager at runtime.
            UnityEventTools.AddVoidPersistentListener(
                acceptBtn.onClick,
                () => terminalUI.OnAcceptOrderClicked(null));

            // Close: calls OnCloseButtonClicked()
            UnityEventTools.AddVoidPersistentListener(
                closeBtn.onClick,
                terminalUI.OnCloseButtonClicked);

            // Start hidden — shown by TerminalInteractable.OnTerminalOpened event.
            panelGO.SetActive(false);

            Debug.Log(
                "[IronLegacy UI Setup] Terminal_Panel created and TerminalUI wired. " +
                "Remember to assign TerminalManager._terminalUIRoot = Terminal_Panel.");
        }

        // ─────────────────────────────────────────────────────────────────────
        // MINIGAME HUD PANEL
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds Minigame_HUD_Panel with Wire Drawing, Heading, and Cutting
        /// sub-panels, then wires all serialized fields on MinigameHUD.
        /// </summary>
        private static void CreateMinigameHUDPanel(Transform canvasTransform)
        {
            // ── Root HUD panel (bottom-right corner) ──────────────────────────
            GameObject hudGO = CreateUIObject("Minigame_HUD_Panel", canvasTransform);
            SetAnchors(hudGO, new Vector2(1f, 0f), new Vector2(1f, 0f));
            SetSizeDelta(hudGO, new Vector2(k_HudPanelW, k_HudPanelH));
            hudGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(-(k_HudPanelW * 0.5f + 20f), k_HudPanelH * 0.5f + 20f);
            AddImage(hudGO, k_PanelBg);

            MinigameHUD minigameHUD = Undo.AddComponent<MinigameHUD>(hudGO);

            // ── Phase label (shared) ──────────────────────────────────────────
            GameObject phaseLabelGO = CreateUIObject("Phase_Label", hudGO.transform);
            SetAnchors(phaseLabelGO, new Vector2(0f, 0.85f), new Vector2(1f, 1f));
            TextMeshProUGUI phaseTMP = Undo.AddComponent<TextMeshProUGUI>(phaseLabelGO);
            phaseTMP.text      = "WIRE DRAWING";
            phaseTMP.fontSize  = 18f;
            phaseTMP.fontStyle = FontStyles.Bold;
            phaseTMP.alignment = TextAlignmentOptions.Center;
            phaseTMP.color     = Color.white;

            // ── Wire Drawing Sub-Panel ────────────────────────────────────────
            GameObject wirePanel = CreateUIObject("WireDrawing_Panel", hudGO.transform);
            SetStretch(wirePanel, 8f, 8f, 8f, 48f);

            // Tension fill (radial 360)
            GameObject tensionFillGO = CreateUIObject("Tension_Fill", wirePanel.transform);
            SetAnchors(tensionFillGO, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            SetSizeDelta(tensionFillGO, new Vector2(k_FillSize, k_FillSize));
            tensionFillGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(k_FillSize * 0.5f + 8f, 0f);
            Image tensionFillImg = Undo.AddComponent<Image>(tensionFillGO);
            tensionFillImg.type       = Image.Type.Filled;
            tensionFillImg.fillMethod = Image.FillMethod.Radial360;
            tensionFillImg.fillAmount = 0f;
            tensionFillImg.color      = new Color(0.20f, 0.85f, 0.35f, 1f);

            // Tension label
            GameObject tensionLabelGO = CreateUIObject("Tension_Label", wirePanel.transform);
            SetAnchors(tensionLabelGO, new Vector2(0f, 0.05f), new Vector2(0.5f, 0.40f));
            TextMeshProUGUI tensionTMP = Undo.AddComponent<TextMeshProUGUI>(tensionLabelGO);
            tensionTMP.text      = "0%";
            tensionTMP.fontSize  = 14f;
            tensionTMP.alignment = TextAlignmentOptions.Center;
            tensionTMP.color     = Color.white;

            // Draw progress fill (horizontal bar)
            GameObject drawProgressGO = CreateUIObject("DrawProgress_Fill", wirePanel.transform);
            SetAnchors(drawProgressGO, new Vector2(0.5f, 0.10f), new Vector2(1f, 0.38f));
            Image drawProgressImg = Undo.AddComponent<Image>(drawProgressGO);
            drawProgressImg.type       = Image.Type.Filled;
            drawProgressImg.fillMethod = Image.FillMethod.Horizontal;
            drawProgressImg.fillAmount = 0f;
            drawProgressImg.color      = new Color(0.20f, 0.60f, 0.90f, 1f);

            // ── Heading Sub-Panel ─────────────────────────────────────────────
            GameObject headingPanel = CreateUIObject("Heading_Panel", hudGO.transform);
            SetStretch(headingPanel, 8f, 8f, 8f, 48f);

            // Heading arc fill (radial — countdown from full to empty)
            GameObject headingArcGO = CreateUIObject("HeadingArc_Fill", headingPanel.transform);
            SetAnchors(headingArcGO, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            SetSizeDelta(headingArcGO, new Vector2(k_FillSize, k_FillSize));
            headingArcGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(k_FillSize * 0.5f + 8f, 0f);
            Image headingArcImg = Undo.AddComponent<Image>(headingArcGO);
            headingArcImg.type       = Image.Type.Filled;
            headingArcImg.fillMethod = Image.FillMethod.Radial360;
            headingArcImg.fillAmount = 1f;
            headingArcImg.color      = new Color(0.90f, 0.65f, 0.10f, 1f);

            // Perfect zone marker (small square indicator)
            GameObject perfectMarkerGO = CreateUIObject("PerfectZone_Marker", headingPanel.transform);
            SetAnchors(perfectMarkerGO, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            SetSizeDelta(perfectMarkerGO, new Vector2(18f, 18f));
            perfectMarkerGO.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(k_FillSize * 0.5f + 8f, k_FillSize * 0.35f);
            Image perfectMarkerImg = Undo.AddComponent<Image>(perfectMarkerGO);
            perfectMarkerImg.color = new Color(0.20f, 0.85f, 0.35f, 1f);
            perfectMarkerGO.SetActive(false); // Hidden until inside perfect zone

            // Heading result label
            GameObject headingResultGO = CreateUIObject("HeadingResult_Label", headingPanel.transform);
            SetAnchors(headingResultGO, new Vector2(0.45f, 0.25f), new Vector2(0.98f, 0.65f));
            TextMeshProUGUI headingResultTMP = Undo.AddComponent<TextMeshProUGUI>(headingResultGO);
            headingResultTMP.text      = "";
            headingResultTMP.fontSize  = 22f;
            headingResultTMP.fontStyle = FontStyles.Bold;
            headingResultTMP.alignment = TextAlignmentOptions.Center;
            headingResultTMP.color     = new Color(0.20f, 0.85f, 0.35f, 1f);
            headingResultGO.SetActive(false);

            // ── Cutting Sub-Panel ─────────────────────────────────────────────
            GameObject cuttingPanel = CreateUIObject("Cutting_Panel", hudGO.transform);
            SetStretch(cuttingPanel, 8f, 8f, 8f, 48f);

            // Deviation slider
            GameObject sliderGO = CreateUIObject("Deviation_Slider", cuttingPanel.transform);
            SetAnchors(sliderGO, new Vector2(0.05f, 0.55f), new Vector2(0.95f, 0.75f));
            Slider deviationSlider = BuildSlider(sliderGO);

            // Blade progress fill
            GameObject bladeProgressGO = CreateUIObject("BladeProgress_Fill", cuttingPanel.transform);
            SetAnchors(bladeProgressGO, new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.45f));
            Image bladeProgressImg = Undo.AddComponent<Image>(bladeProgressGO);
            bladeProgressImg.type       = Image.Type.Filled;
            bladeProgressImg.fillMethod = Image.FillMethod.Horizontal;
            bladeProgressImg.fillAmount = 0f;
            bladeProgressImg.color      = new Color(0.85f, 0.35f, 0.20f, 1f);

            // Cut quality label
            GameObject cutQualityGO = CreateUIObject("CutQuality_Label", cuttingPanel.transform);
            SetAnchors(cutQualityGO, new Vector2(0.05f, 0.75f), new Vector2(0.95f, 0.95f));
            TextMeshProUGUI cutQualityTMP = Undo.AddComponent<TextMeshProUGUI>(cutQualityGO);
            cutQualityTMP.text      = "";
            cutQualityTMP.fontSize  = 22f;
            cutQualityTMP.fontStyle = FontStyles.Bold;
            cutQualityTMP.alignment = TextAlignmentOptions.Center;
            cutQualityTMP.color     = Color.white;
            cutQualityGO.SetActive(false);

            // ── Wire serialized fields on MinigameHUD ─────────────────────────
            SerializedObject so = new SerializedObject(minigameHUD);

            // Shared
            SetSerializedObjectRef(so, "_panelRoot",  hudGO);
            SetSerializedObjectRef(so, "_phaseLabel", phaseTMP);

            // Wire Drawing
            SetSerializedObjectRef(so, "_wireDrawingPanel", wirePanel);
            SetSerializedObjectRef(so, "_tensionFill",      tensionFillImg);
            SetSerializedObjectRef(so, "_tensionLabel",     tensionTMP);
            SetSerializedObjectRef(so, "_drawProgressFill", drawProgressImg);

            // Heading
            SetSerializedObjectRef(so, "_headingPanel",       headingPanel);
            SetSerializedObjectRef(so, "_headingArcFill",     headingArcImg);
            SetSerializedObjectRef(so, "_perfectZoneMarker",  perfectMarkerGO);
            SetSerializedObjectRef(so, "_headingResultLabel", headingResultTMP);

            // Cutting
            SetSerializedObjectRef(so, "_cuttingPanel",      cuttingPanel);
            SetSerializedObjectRef(so, "_deviationSlider",   deviationSlider);
            SetSerializedObjectRef(so, "_bladeProgressFill", bladeProgressImg);
            SetSerializedObjectRef(so, "_cutQualityLabel",   cutQualityTMP);

            so.ApplyModifiedProperties();

            // Sub-panels all hidden in edit mode; MinigameHUD.ResetAllPanels()
            // is called at runtime by Initialize(), which also hides them.
            wirePanel.SetActive(false);
            headingPanel.SetActive(false);
            cuttingPanel.SetActive(false);

            // Entire HUD hidden until MinigameHUD.Show() is called.
            hudGO.SetActive(false);

            Debug.Log(
                "[IronLegacy UI Setup] Minigame_HUD_Panel created and MinigameHUD wired. " +
                "Call MinigameHUD.Initialize(controller) at runtime before calling Show().");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Slider Builder
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Builds a full Slider widget (Background / Fill Area / Fill /
        /// Handle Slide Area / Handle) on an existing empty RectTransform
        /// GameObject, mirroring Unity's default Create ▶ UI ▶ Slider layout.
        /// Returns the Slider component.
        /// </summary>
        private static Slider BuildSlider(GameObject sliderGO)
        {
            // Background
            GameObject bgGO = CreateUIObject("Background", sliderGO.transform);
            SetAnchors(bgGO, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f));
            Image bgImg = Undo.AddComponent<Image>(bgGO);
            bgImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);

            // Fill Area
            GameObject fillAreaGO = CreateUIObject("Fill Area", sliderGO.transform);
            SetAnchors(fillAreaGO, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f));
            RectTransform fillAreaRT = fillAreaGO.GetComponent<RectTransform>();
            fillAreaRT.offsetMin = new Vector2(5f, 0f);
            fillAreaRT.offsetMax = new Vector2(-15f, 0f);

            // Fill
            GameObject fillGO = CreateUIObject("Fill", fillAreaGO.transform);
            SetAnchors(fillGO, Vector2.zero, new Vector2(0f, 1f));
            SetSizeDelta(fillGO, new Vector2(10f, 0f));
            Image fillImg = Undo.AddComponent<Image>(fillGO);
            fillImg.color = new Color(0.20f, 0.65f, 0.85f, 1f);

            // Handle Slide Area
            GameObject handleAreaGO = CreateUIObject("Handle Slide Area", sliderGO.transform);
            SetAnchors(handleAreaGO, Vector2.zero, Vector2.one);
            RectTransform handleAreaRT = handleAreaGO.GetComponent<RectTransform>();
            handleAreaRT.offsetMin = new Vector2(10f, 0f);
            handleAreaRT.offsetMax = new Vector2(-10f, 0f);

            // Handle
            GameObject handleGO = CreateUIObject("Handle", handleAreaGO.transform);
            SetAnchors(handleGO, new Vector2(0f, 0f), new Vector2(0f, 1f));
            SetSizeDelta(handleGO, new Vector2(20f, 0f));
            Image handleImg = Undo.AddComponent<Image>(handleGO);
            handleImg.color = new Color(0.85f, 0.85f, 0.85f, 1f);

            // Slider component — wire internal rect references
            Slider slider = Undo.AddComponent<Slider>(sliderGO);
            slider.fillRect      = fillGO.GetComponent<RectTransform>();
            slider.handleRect    = handleGO.GetComponent<RectTransform>();
            slider.targetGraphic = handleImg;
            slider.direction     = Slider.Direction.LeftToRight;
            slider.minValue      = 0f;
            slider.maxValue      = 1f;
            slider.value         = 0.5f;

            return slider;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Utility: UI Object Factory
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Creates a new empty UI GameObject (with RectTransform) parented to
        /// <paramref name="parent"/> and registers it with the Undo system.
        /// </summary>
        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            return go;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Utility: RectTransform Helpers
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Centres the element at the given anchor point with zero offset.</summary>
        private static void SetAnchors(GameObject go, Vector2 min, Vector2 max)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin        = min;
            rt.anchorMax        = max;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta        = Vector2.zero;
        }

        private static void SetSizeDelta(GameObject go, Vector2 size)
        {
            go.GetComponent<RectTransform>().sizeDelta = size;
        }

        /// <summary>
        /// Stretches an element to fill its parent, with uniform insets
        /// on all four sides (left, right, bottom, top).
        /// </summary>
        private static void SetStretch(
            GameObject go, float left, float right, float bottom, float top)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Utility: Component Helpers
        // ─────────────────────────────────────────────────────────────────────

        private static void AddImage(GameObject go, Color color)
        {
            Image img = Undo.AddComponent<Image>(go);
            img.color = color;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Utility: SerializedProperty Object-Reference Setter
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Sets an object-reference serialized field on the target
        /// <see cref="SerializedObject"/> by field name, following the same
        /// convention used throughout IronLegacySceneSetup.cs.
        /// <para>
        /// The caller must call
        /// <see cref="SerializedObject.ApplyModifiedProperties"/> after all
        /// field assignments are complete.
        /// </para>
        /// </summary>
        private static void SetSerializedObjectRef(
            SerializedObject so, string fieldName, Object value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogWarning(
                    $"[IronLegacy UI Setup] SerializedProperty '{fieldName}' not found on " +
                    $"{so.targetObject.GetType().Name}. Skipping.");
                return;
            }

            prop.objectReferenceValue = value;
        }
    }
}
