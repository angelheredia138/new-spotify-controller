namespace SpotifyController.Core.Constants;

/// <summary>
/// Single source of truth for Spotify API endpoint URLs and related constants.
/// </summary>
public static class SpotifyConstants
{
    /// <summary>
    /// The Spotify authorization URL (OAuth authorize endpoint).
    /// </summary>
    public const string AuthorizeUrl = "https://accounts.spotify.com/authorize";

    /// <summary>
    /// The Spotify token endpoint used for code exchange and token refresh.
    /// </summary>
    public const string TokenUrl = "https://accounts.spotify.com/api/token";

    /// <summary>
    /// The Spotify Web API endpoint for the current user's profile.
    /// </summary>
    public const string CurrentUserUrl = "https://api.spotify.com/v1/me";
}
