using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Defines the contract for Spotify playback control operations.
/// <para>
/// Every command accepts an optional device ID. When omitted, Spotify applies the command
/// to whichever device is currently active — which is nothing at all once the target
/// device's client has idled out.
/// </para>
/// </summary>
public interface ISpotifyPlaybackService
{
    /// <summary>
    /// Resumes playback.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PlayAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Pauses playback.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PauseAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Skips to the next track.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SkipNextAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Skips to the previous track.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SkipPreviousAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Seeks to a specific position in the current track.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="positionMs">The position in milliseconds to seek to.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SeekAsync(string accessToken, int positionMs, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the playback volume.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="volumePercent">The volume percentage (0–100).</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SetVolumeAsync(string accessToken, int volumePercent, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Toggles shuffle mode by reading the current state and inverting it.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new shuffle state after toggling.</returns>
    Task<ShuffleToggleResponse> ToggleShuffleAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Restarts the current track by seeking to position 0ms.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">Target device ID, or null for the active device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RestartAsync(string accessToken, string? deviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Gets playback state and the currently playing track in a single Spotify call.
    /// This is the endpoint the client polls.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The snapshot. <see cref="PlaybackSnapshotResponse.State"/> is null when Spotify
    /// reports nothing playing; <see cref="PlaybackSnapshotResponse.Track"/> is
    /// additionally null during ad breaks.
    /// </returns>
    Task<PlaybackSnapshotResponse> GetSnapshotAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the full playback state from Spotify.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The current playback state, or null if nothing is playing.</returns>
    Task<PlaybackStateResponse?> GetPlaybackStateAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the currently playing track with metadata including artist image.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The currently playing track, or null if nothing is playing.</returns>
    Task<CurrentTrackResponse?> GetCurrentlyPlayingAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the list of available Spotify Connect devices.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of available devices.</returns>
    Task<DeviceListResponse> GetDevicesAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Moves playback to a specific Spotify Connect device.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="deviceId">The target device ID.</param>
    /// <param name="play">Whether playback should start on the target device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task TransferPlaybackAsync(string accessToken, string deviceId, bool play, CancellationToken cancellationToken);
}
