using UnityEngine;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Zero-GC UI Toolkit PointerManipulator that makes a floating window draggable
    /// by its header bar.
    ///
    /// Attachment contract:
    ///   Attach to the <b>WindowHeader</b> VisualElement (the drag handle).
    ///   The manipulator reads pointer delta and writes <c>style.left</c> / <c>style.top</c>
    ///   on <c>target.parent</c> (the WindowRoot), translating the window.
    ///
    /// Zero-GC design:
    ///   • <see cref="PointerMoveEvent"/> handler uses only value-type stack variables —
    ///     no heap allocations per drag frame.
    ///   • The manipulator instance itself is allocated once at window creation time.
    ///   • No LINQ, no closures, no string operations on the hot drag path.
    ///   • Pointer capture (<see cref="VisualElement.CapturePointer"/>) ensures
    ///     <see cref="PointerMoveEvent"/> continues to fire even when the pointer
    ///     leaves the header element — prevents "sticky" drag artefacts.
    ///
    /// Event registration/unregistration:
    ///   Base class <see cref="PointerManipulator"/> calls <see cref="RegisterCallbacksOnTarget"/>
    ///   when attached and <see cref="UnregisterCallbacksFromTarget"/> when detached —
    ///   Lapsed Listener compliance is handled by the framework.
    /// </summary>
    public sealed class WindowDragger : PointerManipulator
    {
        // ── Drag state ────────────────────────────────────────────────────────────
        // All fields are value types — no heap allocation.
        private bool    _isDragging;
        private Vector2 _pointerStartPosition;   // Pointer world-space position at drag start
        private Vector2 _windowStartPosition;    // Window left/top at drag start (pixels)

        // ── Pointer ID tracking ───────────────────────────────────────────────────
        // Store the captured pointer ID so we only respond to the initiating finger/mouse.
        private int _capturedPointerId = -1;

        // ── Constructor ───────────────────────────────────────────────────────────

        /// <param name="header">
        /// The WindowHeader VisualElement this manipulator is attached to.
        /// Pass it here so callers can inspect attachment; actual binding
        /// occurs via <see cref="PointerManipulator.target"/> after Add().
        /// </param>
        public WindowDragger()
        {
            // activators: left mouse button or first touch finger
            activators.Add(new ManipulatorActivationFilter { button = MouseButton.LeftMouse });
        }

        // ── PointerManipulator lifecycle ──────────────────────────────────────────

        /// <summary>
        /// Called by the framework when this manipulator is added to a VisualElement.
        /// Registers all pointer event callbacks. Framework guarantees balanced
        /// unregistration in <see cref="UnregisterCallbacksFromTarget"/>.
        /// </summary>
        protected override void RegisterCallbacksOnTarget()
        {
            target.RegisterCallback<PointerDownEvent>(OnPointerDown);
            target.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            target.RegisterCallback<PointerUpEvent>(OnPointerUp);
            target.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
        }

        /// <summary>
        /// Called by the framework when this manipulator is removed.
        /// Unregisters all callbacks — Lapsed Listener clean exit.
        /// </summary>
        protected override void UnregisterCallbacksFromTarget()
        {
            target.UnregisterCallback<PointerDownEvent>(OnPointerDown);
            target.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
            target.UnregisterCallback<PointerUpEvent>(OnPointerUp);
            target.UnregisterCallback<PointerCancelEvent>(OnPointerCancel);
        }

        // ── Pointer event handlers ────────────────────────────────────────────────

        /// <summary>
        /// Initiates the drag: captures the pointer, records start positions.
        /// Zero allocation: all assignments are value-type stack writes.
        /// </summary>
        private void OnPointerDown(PointerDownEvent evt)
        {
            // Only respond to the activator button (left mouse / first touch).
            if (!CanStartManipulation(evt)) return;

            VisualElement window = target.parent;
            if (window == null) return;

            // Record the window's current pixel position (from resolved style).
            // IResolvedStyle.left/.top are float — no allocation.
            _windowStartPosition = new Vector2(
                window.resolvedStyle.left,
                window.resolvedStyle.top);

            // Record pointer start in local panel space.
            _pointerStartPosition = new Vector2(evt.position.x, evt.position.y);

            // Capture the pointer so PointerMoveEvent keeps firing even if the
            // pointer leaves the header bounds — prevents drag interruption.
            target.CapturePointer(evt.pointerId);
            _capturedPointerId = evt.pointerId;
            _isDragging = true;

            // Bring window to front (Z-order sort) on every pointer-down.
            window.BringToFront();

            evt.StopPropagation();
        }

        /// <summary>
        /// Translates the window by the pointer delta.
        ///
        /// ZERO-GC HOT PATH: every variable here is a stack-allocated value type.
        /// No string operations, no LINQ, no closures, no managed heap allocations.
        /// </summary>
        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!_isDragging || evt.pointerId != _capturedPointerId) return;
            if (target.parent == null) return;

            // Compute delta from drag start — all float arithmetic, zero allocation.
            float deltaX = evt.position.x - _pointerStartPosition.x;
            float deltaY = evt.position.y - _pointerStartPosition.y;

            float newLeft = _windowStartPosition.x + deltaX;
            float newTop  = _windowStartPosition.y + deltaY;

            // Clamp to keep the window header always on-screen (prevents loss of drag handle).
            // Panel size read from resolvedStyle — value type, no allocation.
            VisualElement window = target.parent;
            VisualElement panel  = window.parent;

            if (panel != null)
            {
                float panelW = panel.resolvedStyle.width;
                float panelH = panel.resolvedStyle.height;
                float winW   = window.resolvedStyle.width;
                float headerH = target.resolvedStyle.height; // Header height as minimum visible strip

                // Clamp: at least the header strip must remain visible.
                newLeft = Mathf.Clamp(newLeft, -winW + 80f,  panelW - 80f);
                newTop  = Mathf.Clamp(newTop,  0f,           panelH - headerH);
            }

            // Write position — StyleLength is a struct, assignment is a value copy.
            window.style.left = newLeft;
            window.style.top  = newTop;

            evt.StopPropagation();
        }

        /// <summary>
        /// Ends the drag and releases pointer capture.
        /// </summary>
        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!_isDragging || evt.pointerId != _capturedPointerId) return;
            EndDrag(evt.pointerId);
            evt.StopPropagation();
        }

        /// <summary>
        /// Cancels the drag (e.g., touch cancelled by OS) and releases capture.
        /// </summary>
        private void OnPointerCancel(PointerCancelEvent evt)
        {
            if (!_isDragging || evt.pointerId != _capturedPointerId) return;
            EndDrag(evt.pointerId);
        }

        // ── Helpers ────────────────────────────────────────────────────────────────

        private void EndDrag(int pointerId)
        {
            _isDragging = false;
            _capturedPointerId = -1;

            if (target.HasPointerCapture(pointerId))
                target.ReleasePointer(pointerId);
        }
    }
}
