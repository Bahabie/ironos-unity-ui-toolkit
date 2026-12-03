// SteelBlock.cs
// A basic interactable steel block that can be picked up, held, and dropped by the player.

using UnityEngine;

public class SteelBlock : MonoBehaviour, IInteractable
{
    /// <summary>
    /// SteelBlock is a loose item that can be picked up and carried.
    /// </summary>
    public bool IsPickupable => true;

    private const string k_InteractionPrompt = "[ E ]  Pick Up";

    /// <summary>
    /// Returns the HUD prompt displayed when the player looks at this block.
    /// </summary>
    public string GetInteractionPrompt() => k_InteractionPrompt;

    /// <summary>
    /// Called once when the player presses E to pick up this block.
    /// </summary>
    public void OnInteract()
    {
        Debug.Log("SteelBlock picked up.");
    }

    /// <summary>
    /// Called every frame while the player is carrying this block.
    /// No per-frame hold logic is needed yet.
    /// </summary>
    public void OnHold()
    {
        // Intentionally empty — reserved for future per-frame carry logic
        // (e.g., sway animation, weight debuff, or heat transfer).
    }

    /// <summary>
    /// Called when the player drops this block.
    /// </summary>
    public void OnDrop()
    {
        Debug.Log("SteelBlock dropped.");
    }
}
