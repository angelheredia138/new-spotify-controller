namespace SpotifyController.Core.Configuration;

/// <summary>
/// Strongly-typed configuration options for Spotify API integration.
/// Bound from the "Spotify" section in appsettings.json.
/// </summary>
public class SpotifyOptions
{
    /// <summary>
    /// The configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "Spotify";

    /// <summary>
    /// The Spotify application client ID.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// The Spotify application client secret.
    /// </summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// The OAuth redirect URI that Spotify will redirect back to after authentication.
    /// This should point to the frontend callback route.
    /// </summary>
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// Space-separated list of Spotify OAuth scopes to request.
    /// </summary>
    public string Scopes { get; set; } = "user-read-playback-state user-modify-playback-state streaming playlist-read-private playlist-read-collaborative user-read-currently-playing";
}
