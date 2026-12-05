using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Control of the PC itself, carried out by the agent: master volume, the default
/// output, the per-app mixer, and the media session.
/// </summary>
/// <remarks>
/// Commands throw <see cref="Exceptions.PcCommandException"/> on failure. Their effect
/// arrives through the state, never the return value, except for the mixer's app list,
/// which is fetched on demand.
/// </remarks>
public interface IPcService
{
    /// <summary>Gets the current state.</summary>
    /// <returns>The state.</returns>
    PcStateResponse GetState();

    /// <summary>Gets the current artwork.</summary>
    /// <param name="version">The version in the artwork URL; a stale one finds nothing.</param>
    /// <returns>The JPEG bytes, or null if there's none at that version.</returns>
    byte[]? GetArtwork(string? version);

    /// <summary>Sets the master volume.</summary>
    /// <param name="volume">0–100; values outside are clamped.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has applied it.</returns>
    Task SetVolumeAsync(int volume, CancellationToken cancellationToken);

    /// <summary>Mutes or unmutes the PC.</summary>
    /// <param name="mute">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has applied it.</returns>
    Task SetMuteAsync(bool mute, CancellationToken cancellationToken);

    /// <summary>Makes an output the default.</summary>
    /// <param name="deviceId">A <see cref="PcAudioOutput.Id"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has switched.</returns>
    Task SetOutputAsync(string deviceId, CancellationToken cancellationToken);

    /// <summary>Lists the apps on the default output.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The apps, those making sound first.</returns>
    Task<IReadOnlyList<PcAudioSession>> GetSessionsAsync(CancellationToken cancellationToken);

    /// <summary>Sets one app's volume.</summary>
    /// <param name="sessionId">A <see cref="PcAudioSession.Id"/>.</param>
    /// <param name="volume">0–100; values outside are clamped.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has applied it.</returns>
    Task SetSessionVolumeAsync(string sessionId, int volume, CancellationToken cancellationToken);

    /// <summary>Mutes or unmutes one app.</summary>
    /// <param name="sessionId">A <see cref="PcAudioSession.Id"/>.</param>
    /// <param name="mute">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has applied it.</returns>
    Task SetSessionMuteAsync(string sessionId, bool mute, CancellationToken cancellationToken);

    /// <summary>Toggles play and pause on what the state shows.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has passed it on.</returns>
    Task PlayPauseAsync(CancellationToken cancellationToken);

    /// <summary>Skips forward.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has passed it on.</returns>
    Task NextAsync(CancellationToken cancellationToken);

    /// <summary>Skips back.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the PC has passed it on.</returns>
    Task PreviousAsync(CancellationToken cancellationToken);
}
