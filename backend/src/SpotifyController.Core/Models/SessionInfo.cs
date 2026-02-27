namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the session information returned to the frontend after successful authentication.
/// </summary>
public class SessionInfo
{
    /// <summary>
    /// Whether the user is currently authenticated.
    /// </summary>
    public bool IsAuthenticated { get; set; }

    /// <summary>
    /// The authenticated user's display name, if available.
    /// </summary>
    public string? DisplayName { get; set; }
}
