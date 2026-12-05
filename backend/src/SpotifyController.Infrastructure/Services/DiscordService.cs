using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Discord call control, carried out by the agent over the link. Validates and clamps
/// input, then maps the agent's error codes onto <see cref="DiscordFailureKind"/>.
/// </summary>
public class DiscordService : IDiscordService
{
    /// <summary>
    /// The per-user volume range Discord enforces.
    /// </summary>
    public const int MaxUserVolume = 200;

    private readonly AgentStateStore Store;
    private readonly IAgentCommandSender Agent;
    private readonly DiscordAgentOptions Options;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordService"/> class.
    /// </summary>
    /// <param name="store">The state store.</param>
    /// <param name="agent">The agent command sender.</param>
    /// <param name="options">The Discord agent options.</param>
    public DiscordService(AgentStateStore store, IAgentCommandSender agent, IOptions<DiscordAgentOptions> options)
    {
        Store = store;
        Agent = agent;
        Options = options.Value;
    }

    /// <summary>
    /// Clamps a requested volume to Discord's accepted range. Anything above 200 is
    /// refused by Discord with error 4000, so clamp rather than fail.
    /// </summary>
    /// <param name="volume">The requested volume.</param>
    /// <returns>The volume, within 0–200.</returns>
    public static int ClampVolume(int volume) => Math.Clamp(volume, 0, MaxUserVolume);

    /// <summary>
    /// Maps a failed response's error onto a typed exception.
    /// </summary>
    /// <param name="error">The agent's error.</param>
    /// <returns>The exception to throw.</returns>
    public static DiscordAgentException MapError(AgentError? error)
    {
        if (error == null)
        {
            return new DiscordAgentException(DiscordFailureKind.AgentError, "The Discord agent reported an unspecified failure.");
        }

        return error.Code switch
        {
            AgentErrorCodes.DiscordUnavailable => AgentStateStore.ParseClientState(error.DiscordState) switch
            {
                DiscordClientState.NotRunning => new DiscordAgentException(
                    DiscordFailureKind.DiscordNotRunning, "Discord is not running on the PC."),
                DiscordClientState.NeedsAuthorization => new DiscordAgentException(
                    DiscordFailureKind.ReauthorizationRequired, "Discord needs re-authorizing on the PC (run DiscordAgent --authorize)."),
                DiscordClientState.ScopeRevoked => new DiscordAgentException(
                    DiscordFailureKind.ScopeRevoked, "Discord refused the agent's permissions."),
                _ => new DiscordAgentException(
                    DiscordFailureKind.DiscordConnecting, "The PC is still connecting to Discord.")
            },
            AgentErrorCodes.InvalidUser => new DiscordAgentException(
                DiscordFailureKind.UserNotInCall, "That person is no longer in the call.", error.RpcCode),
            AgentErrorCodes.VoiceSettingsLocked => new DiscordAgentException(
                DiscordFailureKind.VoiceSettingsLocked, "Another app on the PC controls Discord's audio settings.", error.RpcCode),
            AgentErrorCodes.BadRequest => new DiscordAgentException(
                DiscordFailureKind.BadRequest, error.Message),
            AgentErrorCodes.Timeout => new DiscordAgentException(
                DiscordFailureKind.Timeout, "Discord did not answer in time."),
            AgentErrorCodes.RpcError => new DiscordAgentException(
                DiscordFailureKind.RpcError, $"Discord refused the request: {error.Message}", error.RpcCode),
            _ => new DiscordAgentException(
                DiscordFailureKind.AgentError, error.Message, error.RpcCode)
        };
    }

    /// <inheritdoc />
    public Task<DiscordStateResponse> GetStateAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Store.GetDiscordState());
    }

    /// <inheritdoc />
    public Task AnswerCallAsync(string channelId, CancellationToken cancellationToken)
    {
        RequireSnowflake(channelId, "channelId");
        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.Answer, ChannelId: channelId), cancellationToken);
    }

    /// <inheritdoc />
    public Task LeaveCallAsync(CancellationToken cancellationToken)
    {
        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.Leave), cancellationToken);
    }

    /// <inheritdoc />
    public Task DismissIncomingCallAsync(string? channelId, CancellationToken cancellationToken)
    {
        if (channelId != null)
        {
            RequireSnowflake(channelId, "channelId");
        }

        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.DismissIncoming, ChannelId: channelId), cancellationToken);
    }

    /// <inheritdoc />
    public Task SetSelfMuteAsync(bool mute, CancellationToken cancellationToken)
    {
        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.SetSelfMute, Value: mute), cancellationToken);
    }

    /// <inheritdoc />
    public Task SetSelfDeafenAsync(bool deaf, CancellationToken cancellationToken)
    {
        return ExecuteAsync(new AgentCommand(string.Empty, AgentCommandNames.SetSelfDeaf, Value: deaf), cancellationToken);
    }

    /// <inheritdoc />
    public Task SetUserVolumeAsync(string userId, int volume, CancellationToken cancellationToken)
    {
        RequireSnowflake(userId, "userId");
        return ExecuteAsync(
            new AgentCommand(string.Empty, AgentCommandNames.SetUserVolume, UserId: userId, Volume: ClampVolume(volume)),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task SetUserMuteAsync(string userId, bool mute, CancellationToken cancellationToken)
    {
        RequireSnowflake(userId, "userId");
        return ExecuteAsync(
            new AgentCommand(string.Empty, AgentCommandNames.SetUserMute, UserId: userId, Value: mute),
            cancellationToken);
    }

    private async Task ExecuteAsync(AgentCommand command, CancellationToken cancellationToken)
    {
        if (!Options.Enabled)
        {
            throw new DiscordAgentException(DiscordFailureKind.Disabled, "Discord control is not enabled.");
        }

        var response = await Agent.SendAsync(command, cancellationToken);
        if (!response.Ok)
        {
            throw MapError(response.Error);
        }
    }

    /// <summary>
    /// Discord IDs are 64-bit integers written as decimal strings.
    /// </summary>
    private static void RequireSnowflake(string? id, string name)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 20 || !id.All(char.IsAsciiDigit))
        {
            throw new DiscordAgentException(DiscordFailureKind.BadRequest, $"{name} must be a Discord ID.");
        }
    }
}
