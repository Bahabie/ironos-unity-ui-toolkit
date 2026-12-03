// HoldableSettings.cs
// Per-object carry transform overrides for first-person prop holding.
//
// Attach this MonoBehaviour to any pickupable prefab to give it its own
// local-space position and rotation when held, instead of the global
// holdOffset defined on PlayerInteractor.
//
// PERFORMANCE NOTE (F12 Optimisation):
//   These values are read ONCE inside PickUpObject() and written directly to
//   localPosition / localRotation. There is zero per-frame overhead — no
//   Update(), no lerp, no allocation. This matches the Rigidbody caching
//   pattern already established for carried objects.

using UnityEngine;

public class HoldableSettings : MonoBehaviour
{
    [Header("Carry Transform Overrides")]

    [Tooltip("Local-space position offset relative to the PlayerInteractor's holdPosition transform. "
           + "Overrides the global holdOffset on PlayerInteractor when this component is present.")]
    [SerializeField] public Vector3 localPositionOffset = new Vector3(0.3f, -0.4f, 0.6f);

    [Tooltip("Local-space Euler rotation offset applied when the object is picked up. "
           + "Positive X tilts the object forward (tip toward floor), Y rotates around the vertical axis, "
           + "Z rolls. Default tilts a long object (e.g. broom) forward and slightly inward, like a sweep grip.")]
    [SerializeField] public Vector3 localRotationOffset = new Vector3(70f, -15f, 0f);
}
