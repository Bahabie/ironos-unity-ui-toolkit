// =============================================================================
// StarterAssetsCursorBridge.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — Cross-Assembly Adapter
// =============================================================================
//
// PURPOSE:
//   Concrete implementation of ICursorController that wraps StarterAssetsInputs.
//   Lives in Assets/Scripts/ (NOT inside Logistics/) so it compiles into
//   Assembly-CSharp — the default assembly that has visibility of both the
//   IronLegacy named assembly (via autoReferenced=true) and StarterAssetsInputs
//   (also in Assembly-CSharp, no .asmdef).
//
// SETUP:
//   1. Attach this component to the Player prefab alongside StarterAssetsInputs.
//   2. In TerminalManager's Inspector, assign the reference slot for
//      _cursorController by dragging in this component.
//
// WHY NOT JUST PUT using StarterAssets; IN TerminalManager.cs?
//   TerminalManager.cs lives inside IronLegacy.asmdef (a named assembly).
//   Named assemblies cannot reference Assembly-CSharp. Unity will produce
//   CS0246 regardless of using directives if the types aren't in a referenced
//   assembly. This bridge lives outside the asmdef to bridge the gap.
//
// =============================================================================

using UnityEngine;
using StarterAssets;
using IronLegacy.Logistics;

/// <summary>
/// Adapter that implements <see cref="ICursorController"/> by delegating to
/// <see cref="StarterAssetsInputs"/>. Attach alongside StarterAssetsInputs on
/// the Player prefab and wire into <see cref="TerminalManager._cursorController"/>.
/// </summary>
[RequireComponent(typeof(StarterAssetsInputs))]
public class StarterAssetsCursorBridge : MonoBehaviour, ICursorController
{
    // Cached at Awake — one GetComponent, zero per-call overhead.
    private StarterAssetsInputs _inputs;

    private void Awake()
    {
        _inputs = GetComponent<StarterAssetsInputs>();
    }

    // ── ICursorController ─────────────────────────────────────────────────

    /// <summary>
    /// Locks the cursor for first-person gameplay.
    /// Sets <see cref="StarterAssetsInputs.cursorLocked"/> so that
    /// <see cref="StarterAssetsInputs.OnApplicationFocus"/> re-applies
    /// the correct state if the window loses and regains focus.
    /// </summary>
    public void LockCursor()
    {
        if (_inputs != null)
        {
            _inputs.cursorLocked = true;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible   = false;
    }

    /// <summary>
    /// Unlocks and shows the cursor for UI navigation.
    /// </summary>
    public void UnlockCursor()
    {
        if (_inputs != null)
        {
            _inputs.cursorLocked = false;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;
    }
}
