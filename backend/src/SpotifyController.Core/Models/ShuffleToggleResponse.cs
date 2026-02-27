namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the result of toggling shuffle mode.
/// </summary>
public class ShuffleToggleResponse
{
    /// <summary>
    /// The new shuffle state after toggling.
    /// </summary>
    public bool NewShuffleState { get; set; }
}
