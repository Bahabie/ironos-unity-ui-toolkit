// =============================================================================
// IMachineCore.cs
// Iron Legacy: Industrial Rise
// Phase 2.1 — Central Simulation Manager (Tick System)
// =============================================================================
//
// PURPOSE:
//   This interface is the single, strict contract that every factory machine
//   in the game must implement. It intentionally contains ONE method.
//
// WHY A SINGLE TICK METHOD?
//   Traditional MonoBehaviour.Update() is called by Unity's player loop once
//   per rendered frame. This ties simulation speed directly to frame rate:
//   at 144 FPS a machine ticks 144 times/second; at 30 FPS only 30 times.
//   This causes non-deterministic behaviour and makes replay/networking
//   practically impossible.
//
//   By routing ALL simulation through IMachineCore.Tick(), we guarantee:
//     1. DETERMINISM      — Every machine advances at exactly 20 Hz regardless
//                           of the rendered frame rate.
//     2. ZERO MonoBehaviour OVERHEAD — No per-frame Unity reflection overhead
//                           (coroutines, SendMessage, BroadcastMessage).
//     3. GC-FREE DISPATCH — SimulationManager iterates a pre-allocated
//                           List<IMachineCore> with a plain for-loop. No
//                           LINQ, no foreach-on-interface (which boxes the
//                           enumerator on older CLR builds), no delegates.
//     4. EASY TESTING     — Pure interfaces are trivially mockable in unit
//                           tests without spinning up a Unity scene.
//
// USAGE:
//   public class ConveyorBelt : MonoBehaviour, IMachineCore
//   {
//       public void Tick(float tickDelta) { ... }  // 20 Hz, 0.05 s
//   }
//   Then register the instance with SimulationManager.Register(this).
//
// =============================================================================

namespace IronLegacy.Simulation
{
    /// <summary>
    /// Core contract for every factory machine driven by the deterministic
    /// fixed-rate SimulationManager.
    /// <para>
    /// Implementors must NOT use MonoBehaviour.Update() for any logic
    /// that affects simulation state. All state mutations must occur inside
    /// Tick(), which is called at a fixed 20 Hz rate by the simulation
    /// manager — completely decoupled from the rendered frame rate.
    /// </para>
    /// </summary>
    public interface IMachineCore
    {
        // --------------------------------------------------------------------
        // Tick(float tickDelta)
        //
        // Called by SimulationManager at a FIXED RATE (default: 20 Hz / 0.05 s).
        //
        // Parameters:
        //   tickDelta — The fixed simulation step in seconds (== SimulationManager.TickRate).
        //               Passed in rather than read from a static to keep the
        //               interface testable and rate-agnostic.
        //
        // Contract:
        //   * Must complete in O(1) time — no scene queries, no heap allocations.
        //   * Must NOT read Time.deltaTime (it reflects render frame time, not
        //     simulation time).
        //   * All state written here becomes the "current" snapshot; the
        //     previous snapshot is captured by SimulationManager before calling
        //     Tick, enabling smooth render-time interpolation.
        // --------------------------------------------------------------------

        /// <summary>
        /// Advances this machine's simulation state by exactly one fixed step.
        /// </summary>
        /// <param name="tickDelta">
        /// Fixed simulation step duration in seconds (e.g. 0.05 s at 20 Hz).
        /// </param>
        void Tick(float tickDelta);
    }
}
