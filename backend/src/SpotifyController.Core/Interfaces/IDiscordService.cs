using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Discord call control, carried out by the agent on the Windows PC.
/// <para>
/// Commands return once Discord has accepted them. The resulting state change arrives
/// through <see cref="GetStateAsync"/> and <see cref="IDiscordStateStream"/>, never from
/// a command's return value — so a slow response cannot overwrite fresher state.
/// </para>
/// </summary>
public interface IDiscordService
{
    /// <summary>
    /// Returns the current state.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The state, including whether it is stale.</returns>
    Task<DiscordStateResponse> GetStateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Joins a call, typically the ringing one.
    /// </summary>
    /// <param name="channelId">The call's channel ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task AnswerCallAsync(string channelId, CancellationToken cancellationToken);

    /// <summary>
    /// Leaves the current call.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task LeaveCallAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stops showing a ringing call without joining it. Discord has no "decline"; the
    /// PC itself may keep ringing.
    /// </summary>
    /// <param name="channelId">The ringing call's channel, or null for whichever is ringing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the agent has cleared it.</returns>
    Task DismissIncomingCallAsync(string? channelId, CancellationToken cancellationToken);

    /// <summary>
    /// Mutes or unmutes the user's own microphone.
    /// </summary>
    /// <param name="mute">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task SetSelfMuteAsync(bool mute, CancellationToken cancellationToken);

    /// <summary>
    /// Deafens or undeafens the user.
    /// </summary>
    /// <param name="deaf">True to deafen.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task SetSelfDeafenAsync(bool deaf, CancellationToken cancellationToken);

    /// <summary>
    /// Sets how loud the user hears one participant. Clamped to 0–200.
    /// </summary>
    /// <param name="userId">The participant's user ID. Must be in the current call.</param>
    /// <param name="volume">The volume; 100 is normal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task SetUserVolumeAsync(string userId, int volume, CancellationToken cancellationToken);

    /// <summary>
    /// Locally mutes or unmutes one participant. Only the user stops hearing them.
    /// </summary>
    /// <param name="userId">The participant's user ID. Must be in the current call.</param>
    /// <param name="mute">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord accepts the command.</returns>
    Task SetUserMuteAsync(string userId, bool mute, CancellationToken cancellationToken);
}
