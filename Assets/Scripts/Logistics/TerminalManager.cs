// =============================================================================
// TerminalManager.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — PC Terminal & Order System
// Phase 3.4 — Terminal Exit mechanism (CloseTerminal / Cancel action)
// =============================================================================
//
// PURPOSE:
//   Central controller for PC terminal session lifecycle.
//   Listens to TerminalInteractable.OnTerminalOpened / OnTerminalClosed and:
//     • Switches PlayerInput's action map between "Player" and "UI".
//     • Delegates cursor lock/unlock to ICursorController.
//     • Enables / disables the terminal canvas root.
//
// CROSS-ASSEMBLY NOTE:
//   StarterAssetsInputs lives in Assembly-CSharp (no .asmdef). Since
//   TerminalManager compiles inside IronLegacy.asmdef it cannot reference
//   Assembly-CSharp types directly (CS0246). The dependency is decoupled via
//   the ICursorController interface (defined in IronLegacy.Logistics) and the
//   StarterAssetsCursorBridge adapter (in Assembly-CSharp, outside the asmdef).
//
// SETUP (Inspector):
//   1. Add this component to the Player (or a persistent manager GameObject).
//   2. Assign the PlayerInput component living on the player prefab.
//   3. Assign the StarterAssetsCursorBridge component (same player prefab).
//   4. Assign the root CanvasGroup / GameObject for the terminal UI panel.
//
// INPUT MAP NAMES:
//   These must match the action map names in the project's .inputactions asset.
//   Default starter-asset maps: "Player" and "UI".
//
// =============================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Manages the open/close lifecycle of the PC terminal session.
    /// Handles input-map switching (Player ↔ UI) and cursor lock state.
    /// </summary>
    public class TerminalManager : MonoBehaviour
    {
        // ── Inspector References ─────────────────────────────────────────────

        [Header("Input References")]
        [Tooltip("PlayerInput component on the player prefab. Used to switch action maps.")]
        [SerializeField] private PlayerInput _playerInput;

        [Tooltip("The 'Cancel' InputAction (UI map). Bind to Escape AND the Interact key (E) " +
                 "so the player can exit the terminal with either key.")]
        [SerializeField] private InputActionReference _cancelAction;

        [Tooltip("Cursor controller adapter on the player prefab. " +
                 "Attach StarterAssetsCursorBridge to the Player and drag it here.")]
        [SerializeField] private MonoBehaviour _cursorControllerBehaviour;

        // Cached as the interface after validation in OnEnable.
        // Using MonoBehaviour in the Inspector field allows Unity to serialize
        // any component implementing ICursorController without a direct type reference.
        private ICursorController _cursorController;

        [Header("Terminal UI")]
        [Tooltip("Root GameObject of the terminal UI panel. Shown on open, hidden on close.")]
        [SerializeField] private GameObject _terminalUIRoot;

        private UIDocument _terminalUIDocument;

        // ── Action Map Name Constants ────────────────────────────────────────
        // Pre-allocated strings assigned once at field-initialisation time.
        // Switching action maps is not a hot path, so a single string allocation
        // at startup is acceptable. Do NOT call SwitchCurrentActionMap() in Update.

        private const string k_PlayerMap = "Player";
        private const string k_UIMap     = "UI";

        // ── State ────────────────────────────────────────────────────────────

        private bool _isTerminalOpen;

        // ── Lifecycle ────────────────────────────────────────────────────────

        private void Awake()
        {
            ResolveTerminalUIReference();
        }

        private IEnumerator Start()
        {
            // Secondary safety check in case scene hierarchy loaded asynchronously
            if (_terminalUIRoot == null || IsLegacyOrInvalidUI(_terminalUIRoot))
            {
                ResolveTerminalUIReference();
            }

            // Enforce GameObject is permanently active so UI Toolkit never destroys DOM
            if (_terminalUIRoot != null)
            {
                _terminalUIRoot.SetActive(true);
                _terminalUIDocument = _terminalUIRoot.GetComponent<UIDocument>();
            }

            // Wait until Unity builds the visual tree DOM
            if (_terminalUIDocument != null)
            {
                while (_terminalUIDocument.rootVisualElement == null)
                {
                    yield return null;
                }

                // Zero-GC initial hide without destroying visual tree elements or breaking MVP bindings
                if (!_isTerminalOpen)
                {
                    _terminalUIDocument.rootVisualElement.style.display = DisplayStyle.None;
                }
            }
        }

        private void OnEnable()
        {
            // Resolve and cache the ICursorController interface once on enable.
            // Logs a clear error if the wrong component type is assigned.
            if (_cursorControllerBehaviour != null)
            {
                _cursorController = _cursorControllerBehaviour as ICursorController
                                  ?? _cursorControllerBehaviour?.GetComponent<ICursorController>();
                if (_cursorController == null)
                {
                    Debug.LogError(
                        "[TerminalManager] The assigned _cursorControllerBehaviour does not " +
                        "implement ICursorController. Assign a StarterAssetsCursorBridge instead.",
                        this);
                }
            }

            // Subscribe the Cancel action so the player can close the terminal
            // with Escape or the Interact key (E) while in UI map.
            if (_cancelAction != null)
            {
                _cancelAction.action.Enable();
                _cancelAction.action.performed += OnCancelPerformed;
            }

            TerminalInteractable.OnTerminalOpened += HandleTerminalOpened;
            TerminalInteractable.OnTerminalClosed += HandleTerminalClosed;
        }

        private void OnDisable()
        {
            if (_cancelAction != null)
            {
                _cancelAction.action.performed -= OnCancelPerformed;
                _cancelAction.action.Disable();
            }

            TerminalInteractable.OnTerminalOpened -= HandleTerminalOpened;
            TerminalInteractable.OnTerminalClosed -= HandleTerminalClosed;
        }

        // ── UI Reference Resolution ───────────────────────────────────────────

        /// <summary>
        /// Validates and dynamically resolves the terminal UI root GameObject.
        /// If the inspector reference is null or points to a legacy UGUI canvas/panel,
        /// this locates the active UI Toolkit "IronOS_KioskUI" GameObject in the scene.
        /// </summary>
        private void ResolveTerminalUIReference()
        {
            if (_terminalUIRoot == null || IsLegacyOrInvalidUI(_terminalUIRoot))
            {
                GameObject resolvedUI = FindIronOSTerminalUI();
                if (resolvedUI != null)
                {
                    if (_terminalUIRoot != null)
                    {
                        Debug.LogWarning(
                            $"[TerminalManager] Overriding legacy/invalid UI reference '{_terminalUIRoot.name}' " +
                            $"with UI Toolkit root '{resolvedUI.name}'.",
                            this);
                    }
                    else
                    {
                        Debug.Log(
                            $"[TerminalManager] Dynamically resolved UI reference to '{resolvedUI.name}'.",
                            this);
                    }
                    _terminalUIRoot = resolvedUI;
                }
                else
                {
                    Debug.LogWarning(
                        "[TerminalManager] Could not find 'IronOS_KioskUI' GameObject in scene. " +
                        "Please verify that the UI Toolkit root GameObject exists.",
                        this);
                }
            }

            if (_terminalUIRoot != null && _terminalUIDocument == null)
            {
                _terminalUIDocument = _terminalUIRoot.GetComponent<UIDocument>();
            }
        }

        /// <summary>
        /// Identifies whether a GameObject reference is either null or legacy UGUI canvas/panel.
        /// </summary>
        private static bool IsLegacyOrInvalidUI(GameObject go)
        {
            if (go == null) return true;

            // If it is the IronOS kiosk root or has a UIDocument, it is valid
            if (go.name == "IronOS_KioskUI") return false;
            if (go.GetComponent<UIDocument>() != null) return false;

            // Check for legacy UGUI indicators
            if (go.GetComponent<Canvas>() != null ||
                go.GetComponent<CanvasGroup>() != null ||
                go.name == "Terminal_Panel" ||
                go.name == "[MAIN_CANVAS]")
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Searches the scene for the UI Toolkit 'IronOS_KioskUI' GameObject,
        /// including inactive root objects and UIDocument instances.
        /// </summary>
        private GameObject FindIronOSTerminalUI()
        {
            // 1. Direct active lookup
            GameObject found = GameObject.Find("IronOS_KioskUI");
            if (found != null) return found;

            // 2. Traverse scene root objects (handles inactive root GameObjects)
            var scene = gameObject.scene;
            if (scene.isLoaded)
            {
                var roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i].name == "IronOS_KioskUI")
                    {
                        return roots[i];
                    }

                    var child = FindChildRecursive(roots[i].transform, "IronOS_KioskUI");
                    if (child != null)
                    {
                        return child.gameObject;
                    }
                }
            }

            // 3. Fallback: Search all UIDocuments in scene (including inactive)
            var uiDocs = FindObjectsByType<UIDocument>(FindObjectsInactive.Include);
            for (int i = 0; i < uiDocs.Length; i++)
            {
                if (uiDocs[i].gameObject.name.Contains("IronOS") || uiDocs[i].gameObject.name.Contains("Terminal"))
                {
                    return uiDocs[i].gameObject;
                }
            }

            return null;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == targetName)
                {
                    return child;
                }

                var found = FindChildRecursive(child, targetName);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        // ── Event Handlers ───────────────────────────────────────────────────

        /// <summary>
        /// Called when TerminalInteractable.OnTerminalOpened fires.
        /// Transitions the session into "terminal mode":
        ///   • Switches input to the UI action map.
        ///   • Unlocks and shows the cursor.
        ///   • Reveals the terminal UI panel.
        /// </summary>
        private void HandleTerminalOpened()
        {
            if (_isTerminalOpen) return;
            _isTerminalOpen = true;

            // Switch New Input System to the UI action map so terminal UI
            // buttons receive navigation/submit/cancel events.
            if (_playerInput != null)
            {
                _playerInput.SwitchCurrentActionMap(k_UIMap);
            }

            // Unlock and show the OS cursor so the player can click UI elements.
            SetCursorState(locked: false);

            // Ensure valid UI reference before opening
            if (_terminalUIRoot == null || IsLegacyOrInvalidUI(_terminalUIRoot))
            {
                ResolveTerminalUIReference();
            }

            if (_terminalUIDocument == null && _terminalUIRoot != null)
            {
                _terminalUIDocument = _terminalUIRoot.GetComponent<UIDocument>();
            }

            // Reveal the terminal UI root via DisplayStyle.Flex (Zero-GC, prevents DOM detachment)
            if (_terminalUIDocument != null && _terminalUIDocument.rootVisualElement != null)
            {
                _terminalUIDocument.rootVisualElement.style.display = DisplayStyle.Flex;
                Debug.Log($"[TerminalManager] Terminal opened — displayed '{_terminalUIRoot.name}', switched to UI map, cursor unlocked.");
            }
            else
            {
                Debug.LogError("[TerminalManager] Terminal opened, but could not resolve a valid UI root or rootVisualElement is null!", this);
            }
        }

        /// <summary>
        /// Called when TerminalInteractable.OnTerminalClosed fires.
        /// Reverts the session back to normal "player mode":
        ///   • Switches input back to the Player action map.
        ///   • Locks and hides the cursor.
        ///   • Hides the terminal UI panel.
        /// </summary>
        private void HandleTerminalClosed()
        {
            if (!_isTerminalOpen) return;
            _isTerminalOpen = false;

            // Restore Player action map so movement, look, and jump inputs work again.
            if (_playerInput != null)
            {
                _playerInput.SwitchCurrentActionMap(k_PlayerMap);
            }

            // Re-lock the cursor for first-person look.
            SetCursorState(locked: true);

            // Hide the terminal UI root via DisplayStyle.None (Zero-GC, keeps DOM and MVP bindings alive)
            if (_terminalUIDocument != null && _terminalUIDocument.rootVisualElement != null)
            {
                _terminalUIDocument.rootVisualElement.style.display = DisplayStyle.None;
                Debug.Log($"[TerminalManager] Terminal closed — hidden '{_terminalUIRoot.name}', switched to Player map, cursor locked.");
            }
            else
            {
                Debug.Log("[TerminalManager] Terminal closed — switched to Player map, cursor locked.");
            }
        }

        // ── Public API ───────────────────────────────────────────────────────

        /// <summary>
        /// Closes the terminal programmatically — callable from UI close buttons,
        /// keyboard shortcuts, or any other external system.
        /// Fires <see cref="TerminalInteractable.RaiseTerminalClosed"/> which is the
        /// single authoritative close event that all subscribers react to.
        /// </summary>
        public void CloseTerminal()
        {
            if (!_isTerminalOpen) return;
            Debug.Log("[TerminalManager] CloseTerminal() called — raising OnTerminalClosed.");
            TerminalInteractable.RaiseTerminalClosed();
        }

        // ── Input Callbacks ──────────────────────────────────────────────────

        /// <summary>
        /// Fired by the Cancel InputAction (Escape / E) while the UI action map is active.
        /// Closes the terminal and returns control to the player.
        /// </summary>
        private void OnCancelPerformed(InputAction.CallbackContext ctx)
        {
            // Guard: only close if the terminal is actually open.
            // The action is enabled persistently but should be a no-op in Player map.
            if (_isTerminalOpen)
            {
                Debug.Log("[TerminalManager] Cancel action fired — closing terminal.");
                CloseTerminal();
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>
        /// Delegates cursor lock state to <see cref="ICursorController"/>.
        /// The concrete implementation (<see cref="StarterAssetsCursorBridge"/>)
        /// handles both the Unity <c>Cursor</c> API and the
        /// <c>StarterAssetsInputs.cursorLocked</c> flag for focus-restore safety.
        /// </summary>
        /// <param name="locked">
        /// <c>true</c>  → Locked + hidden (first-person gameplay).
        /// <c>false</c> → Free + visible (terminal UI navigation).
        /// </param>
        private void SetCursorState(bool locked)
        {
            if (_cursorController != null)
            {
                if (locked) _cursorController.LockCursor();
                else        _cursorController.UnlockCursor();
            }
            else
            {
                // Graceful fallback: no bridge assigned — apply raw cursor state only.
                Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible   = !locked;
            }
        }
    }
}
