using Microsoft.AspNetCore.Mvc;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Handles Spotify playback control and state endpoints.
/// </summary>
[Route("api/[controller]")]
public class PlaybackController : SpotifyControllerBase
{
    private readonly ISpotifyPlaybackService PlaybackService;
    private readonly ISpotifyPlaylistService PlaylistService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaybackController"/> class.
    /// </summary>
    /// <param name="playbackService">The Spotify playback service.</param>
    /// <param name="playlistService">The Spotify playlist service (used for playlist change via playback route).</param>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="logger">The logger instance.</param>
    public PlaybackController(
        ISpotifyPlaybackService playbackService,
        ISpotifyPlaylistService playlistService,
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        ILogger<PlaybackController> logger)
        : base(sessionManager, authService, logger)
    {
        PlaybackService = playbackService;
        PlaylistService = playlistService;
    }

    /// <summary>
    /// Resumes playback on the active device.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("play")]
    public async Task<IActionResult> Play(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.PlayAsync(accessToken, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.PlayAsync(refreshedToken, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Play failed after token refresh");
                return StatusCode(500, new { Error = "Failed to resume playback." });
            }
        }
    }

    /// <summary>
    /// Pauses playback on the active device.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("pause")]
    public async Task<IActionResult> Pause(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.PauseAsync(accessToken, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.PauseAsync(refreshedToken, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Pause failed after token refresh");
                return StatusCode(500, new { Error = "Failed to pause playback." });
            }
        }
    }

    /// <summary>
    /// Skips to the next track.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("next")]
    public async Task<IActionResult> Next(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.SkipNextAsync(accessToken, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.SkipNextAsync(refreshedToken, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Next failed after token refresh");
                return StatusCode(500, new { Error = "Failed to skip to next track." });
            }
        }
    }

    /// <summary>
    /// Skips to the previous track.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("previous")]
    public async Task<IActionResult> Previous(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.SkipPreviousAsync(accessToken, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.SkipPreviousAsync(refreshedToken, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Previous failed after token refresh");
                return StatusCode(500, new { Error = "Failed to skip to previous track." });
            }
        }
    }

    /// <summary>
    /// Seeks to a specific position in the current track.
    /// </summary>
    /// <param name="positionMs">The position in milliseconds to seek to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("seek")]
    public async Task<IActionResult> Seek([FromQuery] int positionMs, CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.SeekAsync(accessToken, positionMs, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.SeekAsync(refreshedToken, positionMs, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Seek failed after token refresh");
                return StatusCode(500, new { Error = "Failed to seek." });
            }
        }
    }

    /// <summary>
    /// Sets the playback volume.
    /// </summary>
    /// <param name="volumePercent">The volume percentage (0–100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("volume")]
    public async Task<IActionResult> SetVolume([FromQuery] int volumePercent, CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.SetVolumeAsync(accessToken, volumePercent, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.SetVolumeAsync(refreshedToken, volumePercent, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "SetVolume failed after token refresh");
                return StatusCode(500, new { Error = "Failed to set volume." });
            }
        }
    }

    /// <summary>
    /// Toggles shuffle mode (reads current state, inverts it).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new shuffle state.</returns>
    [HttpPut("shuffle")]
    public async Task<ActionResult<ShuffleToggleResponse>> ToggleShuffle(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var result = await PlaybackService.ToggleShuffleAsync(accessToken, cancellationToken);
            return Ok(result);
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var result = await PlaybackService.ToggleShuffleAsync(refreshedToken, cancellationToken);
                return Ok(result);
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "ToggleShuffle failed after token refresh");
                return StatusCode(500, new { Error = "Failed to toggle shuffle." });
            }
        }
    }

    /// <summary>
    /// Restarts the current track (seeks to 0ms).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("restart")]
    public async Task<IActionResult> Restart(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            await PlaybackService.RestartAsync(accessToken, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaybackService.RestartAsync(refreshedToken, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "Restart failed after token refresh");
                return StatusCode(500, new { Error = "Failed to restart track." });
            }
        }
    }

    /// <summary>
    /// Gets the full playback state.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The current playback state, or 204 if nothing is playing.</returns>
    [HttpGet("state")]
    public async Task<ActionResult<PlaybackStateResponse>> GetState(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var state = await PlaybackService.GetPlaybackStateAsync(accessToken, cancellationToken);
            if (state == null) return NoContent();
            return Ok(state);
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var state = await PlaybackService.GetPlaybackStateAsync(refreshedToken, cancellationToken);
                if (state == null) return NoContent();
                return Ok(state);
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "GetState failed after token refresh");
                return StatusCode(500, new { Error = "Failed to get playback state." });
            }
        }
    }

    /// <summary>
    /// Gets the currently playing track with metadata.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The currently playing track, or 204 if nothing is playing.</returns>
    [HttpGet("currently-playing")]
    public async Task<ActionResult<CurrentTrackResponse>> GetCurrentlyPlaying(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var track = await PlaybackService.GetCurrentlyPlayingAsync(accessToken, cancellationToken);
            if (track == null) return NoContent();
            return Ok(track);
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var track = await PlaybackService.GetCurrentlyPlayingAsync(refreshedToken, cancellationToken);
                if (track == null) return NoContent();
                return Ok(track);
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "GetCurrentlyPlaying failed after token refresh");
                return StatusCode(500, new { Error = "Failed to get currently playing track." });
            }
        }
    }

    /// <summary>
    /// Gets the list of available Spotify Connect devices.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of available devices.</returns>
    [HttpGet("devices")]
    public async Task<ActionResult<DeviceListResponse>> GetDevices(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var devices = await PlaybackService.GetDevicesAsync(accessToken, cancellationToken);
            return Ok(devices);
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var devices = await PlaybackService.GetDevicesAsync(refreshedToken, cancellationToken);
                return Ok(devices);
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "GetDevices failed after token refresh");
                return StatusCode(500, new { Error = "Failed to get devices." });
            }
        }
    }

    /// <summary>
    /// Changes playback to a specific playlist.
    /// </summary>
    /// <param name="request">The request containing the playlist ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("playlist")]
    public async Task<IActionResult> ChangePlaylist([FromBody] ChangePlaylistRequest request, CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        if (string.IsNullOrWhiteSpace(request.PlaylistId))
        {
            return BadRequest(new { Error = "PlaylistId is required." });
        }

        try
        {
            await PlaylistService.ChangePlaylistAsync(accessToken, request.PlaylistId, cancellationToken);
            return NoContent();
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                await PlaylistService.ChangePlaylistAsync(refreshedToken, request.PlaylistId, cancellationToken);
                return NoContent();
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "ChangePlaylist failed after token refresh");
                return StatusCode(500, new { Error = "Failed to change playlist." });
            }
        }
    }
}
