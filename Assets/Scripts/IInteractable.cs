// IInteractable.cs
// Defines the contract for any object the player can interact with in the world.

public interface IInteractable
{
    /// <summary>
    /// Returns the prompt string displayed to the player (e.g., "Press E to pick up").
    /// </summary>
    string GetInteractionPrompt();

    /// <summary>
    /// Whether this object can be picked up and carried by the player.
    /// Return false for fixed objects like machines that only toggle UI.
    /// </summary>
    bool IsPickupable { get; }

    /// <summary>
    /// Called once when the player presses E on this object.
    /// </summary>
    void OnInteract();

    /// <summary>
    /// Called every frame while the player is carrying this object.
    /// </summary>
    void OnHold();

    /// <summary>
    /// Called when the player drops this object.
    /// </summary>
    void OnDrop();
}
