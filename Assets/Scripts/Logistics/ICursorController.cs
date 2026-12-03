// =============================================================================
// ICursorController.cs
// Iron Legacy: Industrial Rise
// Phase 3.2 — Cross-Assembly Seam
// =============================================================================
//
// PURPOSE:
//   Thin interface that decouples TerminalManager (IronLegacy assembly) from
//   StarterAssetsInputs (Assembly-CSharp / no .asmdef). TerminalManager holds
//   an ICursorController reference; the concrete implementation lives in
//   StarterAssetsCursorBridge.cs which compiles into Assembly-CSharp and can
//   therefore see both worlds.
//
// PATTERN:
//   Named assembly (IronLegacy.asmdef) defines the contract.
//   Default assembly (Assembly-CSharp) provides the concrete adapter.
//   This avoids any "reference to Assembly-CSharp from a named assembly" error,
//   which Unity does not permit.
//
// =============================================================================

namespace IronLegacy.Logistics
{
    /// <summary>
    /// Abstracts cursor lock / unlock so <see cref="TerminalManager"/> does not
    /// need a direct reference to <c>StarterAssetsInputs</c>.
    /// </summary>
    public interface ICursorController
    {
        /// <summary>
        /// Lock the cursor (first-person gameplay mode).
        /// Implementations should set <c>Cursor.lockState = Locked</c>
        /// and flip any internal "cursorLocked" flag.
        /// </summary>
        void LockCursor();

        /// <summary>
        /// Unlock and show the cursor (UI navigation mode).
        /// Implementations should set <c>Cursor.lockState = None</c>
        /// and flip any internal "cursorLocked" flag.
        /// </summary>
        void UnlockCursor();
    }
}
