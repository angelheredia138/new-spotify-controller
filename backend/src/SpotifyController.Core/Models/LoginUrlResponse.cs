namespace SpotifyController.Core.Models;

/// <summary>
/// Response containing the Spotify authorization URL for the frontend to redirect to.
/// <para>
/// The OAuth state is deliberately absent. The httpOnly cookie is the authoritative copy
/// and the frontend reads the echoed value out of the callback URL, so returning it here
/// would widen the surface for no benefit.
/// </para>
/// </summary>
public class LoginUrlResponse
{
    /// <summary>
    /// The full Spotify authorize URL the user should be redirected to.
    /// </summary>
    public string Url { get; set; } = string.Empty;
}
