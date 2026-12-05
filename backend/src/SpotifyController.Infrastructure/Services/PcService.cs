using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Control of the PC itself, carried out by the agent over the same link as Discord.
/// Clamps input, then maps the agent's error codes and the link's failures onto
/// <see cref="PcFailureKind"/>.
/// </summary>
public class PcService : IPcService
{
    private readonly AgentStateStore Store;
    private readonly IAgentCommandSender Agent;
    private readonly DiscordAgentOptions Options;

    /// <summary>
    /// Initializes a new instance of the <see cref="PcService"/> class.
    /// </summary>
    /// <param name="store">The state store.</param>
    /// <param name="agent">The agent command sender.</param>
    /// <param name="options">The agent link options.</param>
    public PcService(AgentStateStore store, IAgentCommandSender agent, IOptions<DiscordAgentOptions> options)
    {
        Store = store;
        Agent = agent;
        Options = options.Value;
    }

    /// <summary>
    /// Clamps a percentage to 0–100.
    /// </summary>
    /// <param name="value">The requested value.</param>
    /// <returns>The value, within 0–100.</returns>
    public static int ClampPercent(int value) => Math.Clamp(value, 0, 100);

    /// <summary>
    /// Maps a failed response's error onto a typed exception.
    /// </summary>
    /// <param name="error">The agent's error.</param>
    /// <returns>The exception to throw.</returns>
    public static PcCommandException MapError(AgentError? error)
    {
        return error?.Code switch
        {
            AgentErrorCodes.BadRequest => new PcCommandException(PcFailureKind.BadRequest, error.Message),
            AgentErrorCodes.AudioUnavailable => new PcCommandException(PcFailureKind.AudioUnavailable, error.Message),
            AgentErrorCodes.MediaUnavailable => new PcCommandException(PcFailureKind.MediaUnavailable, error.Message),
            AgentErrorCodes.NotFound => new PcCommandException(PcFailureKind.NotFound, error.Message),
            AgentErrorCodes.Timeout => new PcCommandException(PcFailureKind.Timeout, "The PC did not answer in time."),
            null => new PcCommandException(PcFailureKind.AgentError, "The PC reported an unspecified failure."),
            _ => new PcCommandException(PcFailureKind.AgentError, error.Message)
        };
    }

    /// <inheritdoc />
    public PcStateResponse GetState() => Store.GetPcState();

    /// <inheritdoc />
    public byte[]? GetArtwork(string? version) => Store.GetArtwork(version);

    /// <inheritdoc />
    public Task SetVolumeAsync(int volume, CancellationToken cancellationToken) =>
        ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.AudioSetVolume, Volume: ClampPercent(volume)), cancellationToken);

    /// <inheritdoc />
    public Task SetMuteAsync(bool mute, CancellationToken cancellationToken) =>
        ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.AudioSetMute, Value: mute), cancellationToken);

    /// <inheritdoc />
    public Task SetOutputAsync(string deviceId, CancellationToken cancellationToken)
    {
        RequireId(deviceId, "deviceId");
        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.AudioSetOutput, DeviceId: deviceId), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PcAudioSession>> GetSessionsAsync(CancellationToken cancellationToken)
    {
        var response = await ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.AudioGetSessions), cancellationToken);
        return (response.Sessions ?? Array.Empty<AudioSessionDto>())
            .Select(s => new PcAudioSession
            {
                Id = s.Id,
                Name = s.Name,
                Volume = s.Volume,
                IsMuted = s.Muted,
                IsActive = s.IsActive
            })
            .ToList();
    }

    /// <inheritdoc />
    public Task SetSessionVolumeAsync(string sessionId, int volume, CancellationToken cancellationToken)
    {
        RequireId(sessionId, "sessionId");
        return ExecuteAsync(
            new AgentCommand(string.Empty, AgentCommandNames.AudioSetSessionVolume, Volume: ClampPercent(volume), SessionId: sessionId),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task SetSessionMuteAsync(string sessionId, bool mute, CancellationToken cancellationToken)
    {
        RequireId(sessionId, "sessionId");
        return ExecuteAsync(
            new AgentCommand(string.Empty, AgentCommandNames.AudioSetSessionMute, Value: mute, SessionId: sessionId),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task PlayPauseAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.MediaPlayPause), cancellationToken);

    /// <inheritdoc />
    public Task NextAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.MediaNext), cancellationToken);

    /// <inheritdoc />
    public Task PreviousAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.MediaPrevious), cancellationToken);

    private async Task<ResponseMessage> ExecuteAsync(AgentCommand command, CancellationToken cancellationToken)
    {
        if (!Options.Enabled)
        {
            throw new PcCommandException(PcFailureKind.Disabled, "The PC link is not enabled.");
        }

        ResponseMessage response;
        try
        {
            response = await Agent.SendAsync(command, cancellationToken);
        }
        catch (DiscordAgentException ex)
        {
            // The link's own failures, worded for the PC rather than Discord.
            throw ex.Kind switch
            {
                DiscordFailureKind.AgentOffline => new PcCommandException(
                    PcFailureKind.AgentOffline, "The PC agent isn't running."),
                DiscordFailureKind.Timeout => new PcCommandException(
                    PcFailureKind.Timeout, "The PC did not answer in time."),
                _ => new PcCommandException(
                    PcFailureKind.AgentUnreachable, "The PC is unreachable — it may be asleep or off.")
            };
        }

        if (!response.Ok)
        {
            throw MapError(response.Error);
        }

        return response;
    }

    /// <summary>
    /// Endpoint IDs look like <c>{0.0.0.00000000}.{guid}</c> and app IDs like <c>chrome</c>;
    /// anything long or with control characters is not one.
    /// </summary>
    private static void RequireId(string? id, string name)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 200 || id.Any(char.IsControl))
        {
            throw new PcCommandException(PcFailureKind.BadRequest, $"{name} is required.");
        }
    }
}
