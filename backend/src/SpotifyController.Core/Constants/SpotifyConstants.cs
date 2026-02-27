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

    /// <summary>
    /// The Spotify Web API base URL for player endpoints.
    /// </summary>
    public const string PlayerUrl = "https://api.spotify.com/v1/me/player";

    /// <summary>
    /// The Spotify Web API base URL for the currently playing track.
    /// </summary>
    public const string CurrentlyPlayingUrl = "https://api.spotify.com/v1/me/player/currently-playing";

    /// <summary>
    /// The Spotify Web API base URL for available devices.
    /// </summary>
    public const string DevicesUrl = "https://api.spotify.com/v1/me/player/devices";

    /// <summary>
    /// The Spotify Web API base URL for play command.
    /// </summary>
    public const string PlayUrl = "https://api.spotify.com/v1/me/player/play";

    /// <summary>
    /// The Spotify Web API base URL for pause command.
    /// </summary>
    public const string PauseUrl = "https://api.spotify.com/v1/me/player/pause";

    /// <summary>
    /// The Spotify Web API base URL for skip to next track.
    /// </summary>
    public const string NextUrl = "https://api.spotify.com/v1/me/player/next";

    /// <summary>
    /// The Spotify Web API base URL for skip to previous track.
    /// </summary>
    public const string PreviousUrl = "https://api.spotify.com/v1/me/player/previous";

    /// <summary>
    /// The Spotify Web API base URL for seek command.
    /// </summary>
    public const string SeekUrl = "https://api.spotify.com/v1/me/player/seek";

    /// <summary>
    /// The Spotify Web API base URL for volume command.
    /// </summary>
    public const string VolumeUrl = "https://api.spotify.com/v1/me/player/volume";

    /// <summary>
    /// The Spotify Web API base URL for shuffle command.
    /// </summary>
    public const string ShuffleUrl = "https://api.spotify.com/v1/me/player/shuffle";

    /// <summary>
    /// The Spotify Web API base URL for user playlists.
    /// </summary>
    public const string PlaylistsUrl = "https://api.spotify.com/v1/me/playlists";

    /// <summary>
    /// The Spotify Web API base URL for playlist details (append /{id}).
    /// </summary>
    public const string PlaylistBaseUrl = "https://api.spotify.com/v1/playlists";

    /// <summary>
    /// The Spotify Web API base URL for artist details (append /{id}).
    /// </summary>
    public const string ArtistBaseUrl = "https://api.spotify.com/v1/artists";
}
