using System.ComponentModel.DataAnnotations;

namespace SpotifyController.Core.Configuration;

/// <summary>
/// Configuration options for Spotify API integration.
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
    [Required(AllowEmptyStrings = false, ErrorMessage = "Spotify:ClientId is required.")]
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// The Spotify application client secret.
    /// </summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "Spotify:ClientSecret is required.")]
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// The OAuth redirect URI that Spotify will redirect back to after authentication.
    /// This should point to the frontend callback route, and must be registered verbatim
    /// in the Spotify dashboard.
    /// </summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "Spotify:RedirectUri is required.")]
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// Space-separated list of Spotify OAuth scopes to request.
    /// </summary>
    public string Scopes { get; set; } = "user-read-playback-state user-modify-playback-state streaming playlist-read-private playlist-read-collaborative user-read-currently-playing";
}
