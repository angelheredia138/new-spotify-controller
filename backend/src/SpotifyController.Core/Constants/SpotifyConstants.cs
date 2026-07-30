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

    // -------------------------------------------------------------------------
    // Spotify Web API — base URLs
    // -------------------------------------------------------------------------

    /// <summary>
    /// The root base URL for the Spotify Web API.
    /// </summary>
    public const string ApiBaseUrl = "https://api.spotify.com/v1";

    /// <summary>
    /// The base URL for all player endpoints (me/player).
    /// </summary>
    public const string PlayerBaseUrl = ApiBaseUrl + "/me/player";

    // -------------------------------------------------------------------------
    // User endpoints
    // -------------------------------------------------------------------------

    /// <summary>
    /// The endpoint for the current user's profile.
    /// </summary>
    public const string CurrentUserUrl = ApiBaseUrl + "/me";

    // -------------------------------------------------------------------------
    // Player endpoints
    // -------------------------------------------------------------------------

    /// <summary>
    /// The endpoint for getting full playback state.
    /// </summary>
    public const string PlayerUrl = PlayerBaseUrl;

    /// <summary>
    /// The endpoint for the currently playing track.
    /// </summary>
    public const string CurrentlyPlayingUrl = PlayerBaseUrl + "/currently-playing";

    /// <summary>
    /// The endpoint for available Spotify Connect devices.
    /// </summary>
    public const string DevicesUrl = PlayerBaseUrl + "/devices";

    /// <summary>
    /// The endpoint for the play command.
    /// </summary>
    public const string PlayUrl = PlayerBaseUrl + "/play";

    /// <summary>
    /// The endpoint for the pause command.
    /// </summary>
    public const string PauseUrl = PlayerBaseUrl + "/pause";

    /// <summary>
    /// The endpoint for skip to next track.
    /// </summary>
    public const string NextUrl = PlayerBaseUrl + "/next";

    /// <summary>
    /// The endpoint for skip to previous track.
    /// </summary>
    public const string PreviousUrl = PlayerBaseUrl + "/previous";

    /// <summary>
    /// The endpoint for the seek command.
    /// </summary>
    public const string SeekUrl = PlayerBaseUrl + "/seek";

    /// <summary>
    /// The endpoint for the volume command.
    /// </summary>
    public const string VolumeUrl = PlayerBaseUrl + "/volume";

    /// <summary>
    /// The endpoint for the shuffle command.
    /// </summary>
    public const string ShuffleUrl = PlayerBaseUrl + "/shuffle";

    /// <summary>
    /// The endpoint for transferring playback to another device. Spotify uses a PUT to
    /// the player root for this.
    /// </summary>
    public const string TransferUrl = PlayerBaseUrl;

    // -------------------------------------------------------------------------
    // Playlist / artist endpoints
    // -------------------------------------------------------------------------

    /// <summary>
    /// The endpoint for the current user's playlists.
    /// </summary>
    public const string PlaylistsUrl = ApiBaseUrl + "/me/playlists";

    /// <summary>
    /// The base endpoint for playlist details — append /{id}.
    /// </summary>
    public const string PlaylistBaseUrl = ApiBaseUrl + "/playlists";

    /// <summary>
    /// The base endpoint for artist details — append /{id}.
    /// </summary>
    public const string ArtistBaseUrl = ApiBaseUrl + "/artists";

    // -------------------------------------------------------------------------
    // Error reasons
    // -------------------------------------------------------------------------

    /// <summary>
    /// Spotify's <c>reason</c> value when no Spotify Connect device is available to
    /// receive a command. Routine rather than exceptional — it happens every time the
    /// target device's client idles out.
    /// </summary>
    public const string NoActiveDeviceReason = "NO_ACTIVE_DEVICE";
}
