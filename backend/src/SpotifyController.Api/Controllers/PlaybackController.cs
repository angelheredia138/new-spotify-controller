using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SpotifyController.Api.Models;
using SpotifyController.Core.Configuration;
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
    /// <param name="sessionOptions">The session options.</param>
    /// <param name="logger">The logger instance.</param>
    public PlaybackController(
        ISpotifyPlaybackService playbackService,
        ISpotifyPlaylistService playlistService,
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        IOptions<SessionSettings> sessionOptions,
        ILogger<PlaybackController> logger)
        : base(sessionManager, authService, sessionOptions, logger)
    {
        PlaybackService = playbackService;
        PlaylistService = playlistService;
    }

    /// <summary>
    /// Gets playback state and the currently playing track in one response, backed by a
    /// single Spotify call. This is the endpoint the client polls.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The playback snapshot.</returns>
    [HttpGet("snapshot")]
    [ProducesResponseType<PlaybackSnapshotResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetSnapshot(CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.GetSnapshotAsync(token, ct),
            Ok,
            cancellationToken);

    /// <summary>
    /// Resumes playback.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("play")]
    public Task<IActionResult> Play([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.PlayAsync(token, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Pauses playback.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("pause")]
    public Task<IActionResult> Pause([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.PauseAsync(token, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Skips to the next track.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("next")]
    public Task<IActionResult> Next([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.SkipNextAsync(token, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Skips to the previous track.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("previous")]
    public Task<IActionResult> Previous([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.SkipPreviousAsync(token, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Seeks to a specific position in the current track.
    /// </summary>
    /// <param name="positionMs">The position in milliseconds to seek to.</param>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("seek")]
    public Task<IActionResult> Seek(
        [FromQuery] int positionMs,
        [FromQuery] string? deviceId,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.SeekAsync(token, positionMs, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Sets the playback volume.
    /// </summary>
    /// <param name="volumePercent">The volume percentage (0–100).</param>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("volume")]
    public Task<IActionResult> SetVolume(
        [FromQuery] int volumePercent,
        [FromQuery] string? deviceId,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.SetVolumeAsync(token, volumePercent, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Toggles shuffle mode.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new shuffle state.</returns>
    [HttpPut("shuffle")]
    [ProducesResponseType<ShuffleToggleResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> ToggleShuffle([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.ToggleShuffleAsync(token, deviceId, ct),
            Ok,
            cancellationToken);

    /// <summary>
    /// Restarts the current track.
    /// </summary>
    /// <param name="deviceId">Optional target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("restart")]
    public Task<IActionResult> Restart([FromQuery] string? deviceId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.RestartAsync(token, deviceId, ct),
            NoContent,
            cancellationToken);

    /// <summary>
    /// Gets the full playback state.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The current playback state, or 204 if nothing is playing.</returns>
    [HttpGet("state")]
    [ProducesResponseType<PlaybackStateResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetState(CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.GetPlaybackStateAsync(token, ct),
            state => state == null ? NoContent() : Ok(state),
            cancellationToken);

    /// <summary>
    /// Gets the currently playing track with metadata.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The currently playing track, or 204 if nothing is playing.</returns>
    [HttpGet("currently-playing")]
    [ProducesResponseType<CurrentTrackResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetCurrentlyPlaying(CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.GetCurrentlyPlayingAsync(token, ct),
            track => track == null ? NoContent() : Ok(track),
            cancellationToken);

    /// <summary>
    /// Gets the list of available Spotify Connect devices.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of available devices.</returns>
    [HttpGet("devices")]
    [ProducesResponseType<DeviceListResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetDevices(CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaybackService.GetDevicesAsync(token, ct),
            Ok,
            cancellationToken);

    /// <summary>
    /// Moves playback to a specific Spotify Connect device.
    /// </summary>
    /// <param name="request">The request containing the target device ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("transfer")]
    public Task<IActionResult> TransferPlayback(
        [FromBody] TransferPlaybackRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
        {
            return Task.FromResult<IActionResult>(
                BadRequest(new ApiErrorResponse { Error = "DeviceId is required." }));
        }

        return ExecuteAsync(
            (token, ct) => PlaybackService.TransferPlaybackAsync(token, request.DeviceId, request.Play, ct),
            NoContent,
            cancellationToken);
    }

    /// <summary>
    /// Changes playback to a specific playlist.
    /// </summary>
    /// <param name="request">The request containing the playlist ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("playlist")]
    public Task<IActionResult> ChangePlaylist(
        [FromBody] ChangePlaylistRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PlaylistId))
        {
            return Task.FromResult<IActionResult>(
                BadRequest(new ApiErrorResponse { Error = "PlaylistId is required." }));
        }

        return ExecuteAsync(
            (token, ct) => PlaylistService.ChangePlaylistAsync(token, request.PlaylistId, ct),
            NoContent,
            cancellationToken);
    }
}
