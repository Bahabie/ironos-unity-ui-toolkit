// PlayerInteractor.cs
// Handles raycast-based interaction: picking up, holding, and dropping interactable objects.
// Displays a TextMeshPro prompt when the player looks at an interactable.
// Uses the New Input System exclusively — no legacy UnityEngine.Input usage.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class PlayerInteractor : MonoBehaviour
{
    [Header("Raycast Settings")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private LayerMask interactableLayer;
    [SerializeField] private float interactDistance = 3f;

    [Header("Carry Settings")]
    [SerializeField] private Transform holdPosition;

    [Tooltip("Local-space offset applied to the held object relative to the hold position. "
           + "Shifts long objects (e.g. brooms) away from screen-centre so they don't block the camera.")]
    [SerializeField] private Vector3 holdOffset = new Vector3(0.3f, -0.3f, 0.5f);

    [Header("UI Settings")]
    [SerializeField] private TextMeshProUGUI promptText;

    [Tooltip("Font size for the interaction prompt text (default: 11).")]
    [Range(8f, 24f)]
    [SerializeField] private float promptFontSize = 11f;

    [Tooltip("Vertical distance in pixels below the crosshair for the prompt text (default: 18).")]
    [Range(10f, 40f)]
    [SerializeField] private float promptVerticalOffset = 18f;

    [Header("Crosshair Settings")]
    [Tooltip("The central HUD Crosshair Image component.")]
    [SerializeField] private Image crosshairImage;

    [Tooltip("Size (width and height in pixels) of the central HUD crosshair micro dot (default: 4).")]
    [Range(2f, 16f)]
    [SerializeField] private float crosshairSize = 4f;

    [Tooltip("Sprite used when exploring / not targeting interactable (tiny dot).")]
    [SerializeField] private Sprite defaultCrosshairSprite;

    [Tooltip("Sprite used when targeting an IInteractable (amber reticle with corner brackets).")]
    [SerializeField] private Sprite interactCrosshairSprite;

    [Tooltip("Tint color for default exploration state (soft off-white with ~70% alpha).")]
    [SerializeField] private Color defaultCrosshairColor = new Color(0.882f, 0.902f, 0.922f, 0.70f);

    [Tooltip("Tint color for targeting interactable state (crisp Amber #E5A93C with 100% alpha).")]
    [SerializeField] private Color interactCrosshairColor = new Color(0.898f, 0.663f, 0.235f, 1.0f);

    [Header("Input Settings")]
    [Tooltip("Reference to the Interact input action (e.g., E key / gamepad button).")]
    [SerializeField] private InputActionReference interactAction;

    // The GameObject currently being carried; null when empty-handed.
    private GameObject _carriedObject;
    private IInteractable _carriedInteractable;

    // Cached Rigidbody of the carried object to avoid repeated GetComponent calls.
    private Rigidbody _carriedRb;

    // Cached Collider of the carried object — disabled while held to prevent
    // the object from pushing the CharacterController ("prop surfing" fix).
    private Collider _carriedCollider;

    // [F2] Raycast hit cache — avoids calling GetComponent<IInteractable>() every frame.
    // _lastHitInstanceId holds the collider.GetInstanceID() from the previous frame.
    // When the same collider is hit on consecutive frames, _lastHitInteractable is reused.
    // Both fields are reset to (0, null) when the ray misses or the player picks up an object.
    private int _lastHitInstanceId;
    private IInteractable _lastHitInteractable;

    // Zero-GC prompt caching & state
    private string _currentRawPrompt;
    private string _currentFormattedPrompt;
    private static readonly Dictionary<string, string> s_PromptCache = new Dictionary<string, string>();

    // Zero-GC crosshair targeting state
    private bool _isCrosshairTargeting;

    // ─────────────────────── Lifecycle ───────────────────────

    private void Awake()
    {
        ConfigurePromptTypography();
        ConfigureCrosshair();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (crosshairImage != null && crosshairImage.rectTransform != null)
        {
            crosshairImage.rectTransform.sizeDelta = new Vector2(crosshairSize, crosshairSize);
        }

        if (promptText != null)
        {
            promptText.fontSize = promptFontSize;
            if (promptText.rectTransform != null)
            {
                promptText.rectTransform.anchoredPosition = new Vector2(0f, -promptVerticalOffset);
            }
        }
    }
#endif

    private void OnEnable()
    {
        // Ensure the referenced input action is active while this component is enabled.
        if (interactAction != null && interactAction.action != null)
        {
            interactAction.action.Enable();
        }
    }

    private void OnDisable()
    {
        // Disable the action when this component is disabled to prevent stale input reads.
        if (interactAction != null && interactAction.action != null)
        {
            interactAction.action.Disable();
        }
    }

    // ─────────────────────── Main Loop ───────────────────────

    private void Update()
    {
        // Read the interact input once per frame using the New Input System.
        bool interactPressed = interactAction != null
                            && interactAction.action != null
                            && interactAction.action.WasPressedThisFrame();

        // --- Currently carrying an object ---
        if (_carriedObject != null)
        {
            // Snap the held object to the hold position every frame.
            _carriedObject.transform.position = holdPosition.position;
            _carriedObject.transform.rotation = holdPosition.rotation;
            _carriedInteractable.OnHold();

            // Hide the interaction prompt and return crosshair to idle while carrying.
            HidePrompt();
            UpdateCrosshairState(false);

            // Press the interact button again to drop the carried object.
            if (interactPressed)
            {
                DropObject();
            }

            // Skip the raycast while already holding something.
            return;
        }

        // --- Not carrying — cast a ray from the center of the screen forward ---
        Ray ray = mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactableLayer))
        {
            // [F2] Cache GetComponent<IInteractable> by collider instance ID.
            // GetComponent is an O(n) component search; skipping it on unchanged hits
            // saves 60–144 redundant lookups per second when the player stares at one object.
            int hitId = hit.collider.GetHashCode();
            if (hitId != _lastHitInstanceId)
            {
                _lastHitInstanceId    = hitId;
                _lastHitInteractable  = hit.collider.GetComponent<IInteractable>();
            }

            IInteractable interactable = _lastHitInteractable;

            if (interactable == null)
            {
                HidePrompt();
                UpdateCrosshairState(false);
                return;
            }

            // Display the interaction prompt and snap crosshair to interactive state.
            ShowPrompt(interactable.GetInteractionPrompt());
            UpdateCrosshairState(true);

            if (interactPressed)
            {
                interactable.OnInteract();

                if (interactable.IsPickupable)
                {
                    PickUpObject(hit.collider.gameObject, interactable);
                }
            }
        }
        else
        {
            // No interactable in sight — hide the prompt, reset crosshair, and clear hit cache
            // so the next hit always re-evaluates GetComponent.
            _lastHitInstanceId   = 0;
            _lastHitInteractable = null;
            HidePrompt();
            UpdateCrosshairState(false);
        }
    }

    // ────────────────────── Pickup / Drop ──────────────────────

    /// <summary>
    /// Stores a reference to the picked-up object, parents it to the hold position,
    /// and sets its Rigidbody to kinematic so it does not push the player while carried.
    ///
    /// HAND PIVOT ARCHITECTURE:
    ///   Instead of writing the carry offsets onto the carried object's local transform
    ///   (which the Animator overwrites every frame via its state machine), we write the
    ///   pose onto the holdPosition PARENT. The carried object is then zeroed at local
    ///   origin so the Animator drives it cleanly from (0,0,0) without conflict.
    /// </summary>
    private void PickUpObject(GameObject obj, IInteractable interactable)
    {
        _carriedObject = obj;
        _carriedInteractable = interactable;

        // Cache the Rigidbody once at pick-up time.
        _carriedRb = _carriedObject.GetComponent<Rigidbody>();

        if (_carriedRb != null)
        {
            // Disable physics so the object does not collide or push the player.
            _carriedRb.isKinematic = true;
        }

        // Cache and disable the collider so the held object cannot intersect
        // with the CharacterController and launch the player upward.
        _carriedCollider = _carriedObject.GetComponent<Collider>();

        if (_carriedCollider != null)
        {
            _carriedCollider.enabled = false;
        }

        // ── Hand Pivot: apply offsets to holdPosition, not the object ──────────
        // [F12] HoldableSettings is read ONCE at pickup (mirrors Rigidbody caching).
        // The carry pose is written to the holdPosition PARENT so the Animator on
        // the carried object can freely animate from (0,0,0) without Write Defaults
        // or the state machine overwriting our grip rotation every frame.
        HoldableSettings holdableSettings = _carriedObject.GetComponent<HoldableSettings>();

        if (holdableSettings != null)
        {
            // Per-object pivot: tilt/shift the hand parent to match the grip spec.
            holdPosition.SetLocalPositionAndRotation(
                holdableSettings.localPositionOffset,
                Quaternion.Euler(holdableSettings.localRotationOffset));
        }
        else
        {
            // Global fallback: use the holdOffset defined on this component.
            holdPosition.SetLocalPositionAndRotation(holdOffset, Quaternion.identity);
        }

        // Parent the object to the pivoted holdPosition. worldPositionStays=false
        // snaps it to the parent's local space immediately (no world-space solve).
        _carriedObject.transform.SetParent(holdPosition, worldPositionStays: false);

        // Zero the carried object's local pose so the Animator has clean ownership
        // of (0,0,0). Any Animator clip driving localEulerAngles.z now operates
        // from a known neutral — the parent holdPosition provides the grip angle.
        _carriedObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    /// <summary>
    /// Unparents the object, re-enables physics on it so gravity and collisions
    /// resume, and clears all carried references.
    /// Uses a SphereCast safe-drop check to prevent the object from spawning
    /// inside floor/wall geometry when the player looks straight down.
    /// </summary>
    private void DropObject()
    {
        // ── Safe Drop ────────────────────────────────────────────────────────────
        // Cast a sphere from the camera toward the carried object's world position.
        // If geometry (e.g. the floor) is detected along that ray, pull the drop
        // position back by the object's approximate radius so it spawns outside.
        Vector3 cameraPos    = mainCamera.transform.position;
        Vector3 toObject     = _carriedObject.transform.position - cameraPos;
        float   castDistance = toObject.magnitude;
        Vector3 castDir      = toObject.normalized;

        // Use the collider bounds' extents magnitude as an approximate object radius.
        float objectRadius = _carriedCollider != null
            ? _carriedCollider.bounds.extents.magnitude * 0.5f
            : 0.25f;

        // SphereCast on all layers (including environment) — intentionally NOT
        // limited to interactableLayer so floors/walls are also detected.
        Vector3 safeDropPosition = _carriedObject.transform.position;
        if (Physics.SphereCast(cameraPos, objectRadius, castDir, out RaycastHit dropHit,
                               castDistance, ~LayerMask.GetMask("Ignore Raycast"),
                               QueryTriggerInteraction.Ignore))
        {
            // Pull back from the hit point along the ray by the object radius
            // so the object spawns just outside the blocking geometry.
            safeDropPosition = cameraPos + castDir * Mathf.Max(0f, dropHit.distance - objectRadius);
        }

        // Apply the safe position before unparenting to avoid a one-frame glitch.
        _carriedObject.transform.position = safeDropPosition;

        // Unparent the object back to root so it is no longer attached to the player.
        _carriedObject.transform.SetParent(null);

        // Re-enable the collider so the dropped object can collide with the
        // environment again (ground, walls, other physics objects).
        if (_carriedCollider != null)
        {
            _carriedCollider.enabled = true;
        }

        if (_carriedRb != null)
        {
            // Use ContinuousDynamic for the first physics step after drop to prevent
            // high-velocity tunnelling through thin floor geometry.
            _carriedRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // Re-enable physics so gravity and forces apply again.
            _carriedRb.isKinematic = false;

            // Force the Rigidbody awake; Unity can leave it sleeping after
            // kinematic → dynamic transitions, which prevents gravity from acting.
            _carriedRb.WakeUp();
        }

        _carriedInteractable.OnDrop();

        // ── Reset holdPosition to neutral after drop ───────────────────────────
        // Restore the hand pivot to a zeroed local pose so the next object picked
        // up doesn't inherit a stale broom-specific tilt. Objects without
        // HoldableSettings will receive the global holdOffset in PickUpObject,
        // but resetting here guarantees a clean state regardless of pickup order.
        holdPosition.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Clear all carried references.
        _carriedObject = null;
        _carriedInteractable = null;
        _carriedRb = null;
        _carriedCollider = null;
    }

    // ─────────────────────── UI Helpers ───────────────────────

    /// <summary>
    /// Enforces sleek, gentle, and minimal industrial typography on the interaction prompt:
    ///   • Compact font size (default: 11pt).
    ///   • Soft off-white color (#E1E6EB) to reduce harsh contrast and eye fatigue.
    ///   • Centered horizontal and vertical alignment under the crosshair reticle.
    ///   • Snug width and disabled word-wrapping to ensure clean single-line visibility.
    ///   • Anchored below the micro dot reticle by promptVerticalOffset (default: 18px).
    /// </summary>
    private void ConfigurePromptTypography()
    {
        if (promptText == null) return;

        promptText.fontSize = promptFontSize;
        promptText.fontSizeMin = Mathf.Max(6f, promptFontSize - 2f);
        promptText.fontSizeMax = promptFontSize;
        promptText.enableAutoSizing = false;
        promptText.textWrappingMode = TextWrappingModes.NoWrap;
        promptText.overflowMode = TextOverflowModes.Overflow;
        promptText.alignment = TextAlignmentOptions.Center;
        promptText.color = new Color(0.88235f, 0.90196f, 0.92157f, 1f); // #E1E6EB

        RectTransform rt = promptText.rectTransform;
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(240f, 24f);
            rt.anchoredPosition = new Vector2(0f, -promptVerticalOffset);
        }
    }

    /// <summary>
    /// Activates the prompt text GameObject and sets its content.
    /// Zero-GC: avoids setting text or re-generating TMP mesh every frame when looking at the same interactable.
    /// Formats prompt into a sleek single line with an amber keycap badge.
    /// </summary>
    private void ShowPrompt(string message)
    {
        if (promptText == null || string.IsNullOrEmpty(message)) return;

        if (!promptText.gameObject.activeSelf)
        {
            promptText.gameObject.SetActive(true);
        }

        // Avoid re-formatting or re-assigning text if prompt has not changed
        if (object.ReferenceEquals(_currentRawPrompt, message) || _currentRawPrompt == message)
        {
            return;
        }

        _currentRawPrompt = message;
        _currentFormattedPrompt = FormatPrompt(message);
        promptText.text = _currentFormattedPrompt;
    }

    /// <summary>
    /// Deactivates the prompt text GameObject to hide it from the HUD.
    /// </summary>
    private void HidePrompt()
    {
        if (promptText == null) return;

        if (promptText.gameObject.activeSelf)
        {
            promptText.gameObject.SetActive(false);
        }

        _currentRawPrompt = null;
        _currentFormattedPrompt = null;
    }

    /// <summary>
    /// Formats an interaction prompt into a sleek single line with an amber keycap:
    /// e.g. "Press E to Access Terminal" -> "<color=#E5A93C>[ E ]</color>  Access Terminal".
    /// Cached to guarantee Zero managed heap allocations during runtime interaction.
    /// </summary>
    private static string FormatPrompt(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        if (s_PromptCache.TryGetValue(raw, out string cached))
        {
            return cached;
        }

        string actionText;
        if (raw.StartsWith("Press E to ", System.StringComparison.OrdinalIgnoreCase))
        {
            actionText = raw.Substring(11).Trim();
        }
        else if (raw.StartsWith("[E] ", System.StringComparison.OrdinalIgnoreCase) ||
                 raw.StartsWith("[ E ] ", System.StringComparison.OrdinalIgnoreCase))
        {
            int bracketIndex = raw.IndexOf(']');
            actionText = raw.Substring(bracketIndex + 1).Trim();
        }
        else
        {
            actionText = raw.Trim();
        }

        string formatted = $"<color=#E5A93C>[ E ]</color>  {actionText}";
        s_PromptCache[raw] = formatted;
        return formatted;
    }

    // ─────────────────────── Crosshair Helpers ───────────────────────

    private static Sprite s_RuntimeCircleSprite;

    /// <summary>
    /// Generates a perfectly smooth, anti-aliased circular sprite (256x256) at runtime.
    /// Guarantees that the crosshair is rendered as a clean circular dot without pixelated diamond corners,
    /// even if project asset imports or serialized sprite references are missing.
    /// </summary>
    public static Sprite GetOrCreateCircleSprite()
    {
        if (s_RuntimeCircleSprite != null) return s_RuntimeCircleSprite;

        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Runtime_Crosshair_Circle_AA",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] colors = new Color[size * size];
        const float center = 128f;
        const float radius = 100f;
        const float feather = 3.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha;
                if (dist <= radius - feather)
                {
                    alpha = 1f;
                }
                else if (dist >= radius)
                {
                    alpha = 0f;
                }
                else
                {
                    float t = (radius - dist) / feather;
                    alpha = t * t * (3f - 2f * t); // Smoothstep for buttery soft anti-aliased edge
                }
                colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(colors);
        tex.Apply(false, true);

        s_RuntimeCircleSprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f
        );

        return s_RuntimeCircleSprite;
    }

    /// <summary>
    /// Configures the HUD crosshair element to an ultra-clean 6x6 micro dot and enforces initial idle state.
    /// </summary>
    private void ConfigureCrosshair()
    {
        if (crosshairImage == null && promptText != null && promptText.transform.parent != null)
        {
            crosshairImage = promptText.transform.parent.GetComponent<Image>();
        }

        if (defaultCrosshairSprite == null)
        {
            defaultCrosshairSprite = GetOrCreateCircleSprite();
        }

        if (interactCrosshairSprite == null)
        {
            interactCrosshairSprite = defaultCrosshairSprite;
        }

        if (crosshairImage != null)
        {
            crosshairImage.raycastTarget = false;

            RectTransform rt = crosshairImage.rectTransform;
            if (rt != null)
            {
                rt.localRotation = Quaternion.identity;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(crosshairSize, crosshairSize);
            }

            if (crosshairImage.sprite == null)
            {
                crosshairImage.sprite = defaultCrosshairSprite;
            }
        }

        UpdateCrosshairState(isTargeting: false, force: true);
    }

    /// <summary>
    /// Updates crosshair visual state (sprite and color tint).
    /// Enforces strictly crosshairSize micro dot size (never blown up).
    /// Zero-GC: only updates properties when transitioning between targeting and idle states.
    /// </summary>
    private void UpdateCrosshairState(bool isTargeting, bool force = false)
    {
        if (!force && _isCrosshairTargeting == isTargeting) return;

        _isCrosshairTargeting = isTargeting;

        if (crosshairImage == null) return;

        // Ensure sizeDelta is strictly maintained at crosshairSize, zero rotation, and no raycast blocking
        RectTransform rt = crosshairImage.rectTransform;
        if (rt != null)
        {
            Vector2 targetSize = new Vector2(crosshairSize, crosshairSize);
            if (rt.sizeDelta != targetSize)
            {
                rt.sizeDelta = targetSize;
            }
            if (rt.localRotation != Quaternion.identity)
            {
                rt.localRotation = Quaternion.identity;
            }
        }

        if (crosshairImage.raycastTarget)
        {
            crosshairImage.raycastTarget = false;
        }

        if (isTargeting)
        {
            crosshairImage.sprite = interactCrosshairSprite != null ? interactCrosshairSprite : (defaultCrosshairSprite != null ? defaultCrosshairSprite : GetOrCreateCircleSprite());
            crosshairImage.color = interactCrosshairColor;
        }
        else
        {
            crosshairImage.sprite = defaultCrosshairSprite != null ? defaultCrosshairSprite : GetOrCreateCircleSprite();
            crosshairImage.color = defaultCrosshairColor;
        }
    }
}
