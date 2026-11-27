using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Discord;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Input is validated and clamped before it crosses the network, and each agent error
/// maps to its own failure — the P1-20 lesson, applied to Discord.
/// </summary>
public class DiscordServiceTests
{
    private const string UserId = "668907344385540096";

    private static (DiscordService Service, FakeSender Sender) Create(bool enabled = true)
    {
        var options = Options.Create(new DiscordAgentOptions { Enabled = enabled, AgentToken = new string('x', 32) });
        var sender = new FakeSender();
        return (new DiscordService(new DiscordStateStore(options), sender, options), sender);
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(200, 200)]
    [InlineData(250, 200)]
    public async Task VolumeIsClampedBeforeItIsSent(int requested, int sent)
    {
        var (service, sender) = Create();

        await service.SetUserVolumeAsync(UserId, requested, CancellationToken.None);

        Assert.Equal(sent, Assert.Single(sender.Sent).Volume);
    }

    [Fact]
    public async Task AUserWhoLeftTheCallIsAConflictNotAnAuthFailure()
    {
        var (service, sender) = Create();
        sender.Error = new AgentError(AgentErrorCodes.InvalidUser, "Invalid user id", RpcCode: 4010);

        var ex = await Assert.ThrowsAsync<DiscordAgentException>(
            () => service.SetUserMuteAsync(UserId, true, CancellationToken.None));

        Assert.Equal(DiscordFailureKind.UserNotInCall, ex.Kind);
        Assert.Equal(4010, ex.RpcCode);
    }

    [Theory]
    [InlineData("notRunning", DiscordFailureKind.DiscordNotRunning)]
    [InlineData("needsAuthorization", DiscordFailureKind.ReauthorizationRequired)]
    [InlineData("scopeRevoked", DiscordFailureKind.ScopeRevoked)]
    [InlineData("connecting", DiscordFailureKind.DiscordConnecting)]
    public async Task DiscordUnavailabilityIsReportedWithItsReason(string discordState, DiscordFailureKind expected)
    {
        var (service, sender) = Create();
        sender.Error = new AgentError(AgentErrorCodes.DiscordUnavailable, "not ready", DiscordState: discordState);

        var ex = await Assert.ThrowsAsync<DiscordAgentException>(
            () => service.SetSelfMuteAsync(true, CancellationToken.None));

        Assert.Equal(expected, ex.Kind);
    }

    [Theory]
    [InlineData(AgentErrorCodes.VoiceSettingsLocked, DiscordFailureKind.VoiceSettingsLocked)]
    [InlineData(AgentErrorCodes.Timeout, DiscordFailureKind.Timeout)]
    [InlineData(AgentErrorCodes.RpcError, DiscordFailureKind.RpcError)]
    [InlineData(AgentErrorCodes.BadRequest, DiscordFailureKind.BadRequest)]
    [InlineData("SOMETHING_NEW", DiscordFailureKind.AgentError)]
    public void AgentErrorCodesMapToDistinctFailures(string code, DiscordFailureKind expected)
    {
        Assert.Equal(expected, DiscordService.MapError(new AgentError(code, "message")).Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123abc")]
    [InlineData("123456789012345678901")]
    public async Task MalformedIdsAreRejectedWithoutReachingTheAgent(string id)
    {
        var (service, sender) = Create();

        var answer = await Assert.ThrowsAsync<DiscordAgentException>(() => service.AnswerCallAsync(id, CancellationToken.None));
        var volume = await Assert.ThrowsAsync<DiscordAgentException>(() => service.SetUserVolumeAsync(id, 100, CancellationToken.None));

        Assert.Equal(DiscordFailureKind.BadRequest, answer.Kind);
        Assert.Equal(DiscordFailureKind.BadRequest, volume.Kind);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task ADisabledServiceSaysSoWithoutReachingTheAgent()
    {
        var (service, sender) = Create(enabled: false);

        var ex = await Assert.ThrowsAsync<DiscordAgentException>(() => service.LeaveCallAsync(CancellationToken.None));

        Assert.Equal(DiscordFailureKind.Disabled, ex.Kind);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task CommandsCarryTheirArguments()
    {
        var (service, sender) = Create();

        await service.AnswerCallAsync("669304081109745703", CancellationToken.None);
        await service.SetSelfDeafenAsync(true, CancellationToken.None);
        await service.DismissIncomingCallAsync(null, CancellationToken.None);

        Assert.Equal(AgentCommandNames.Answer, sender.Sent[0].Cmd);
        Assert.Equal("669304081109745703", sender.Sent[0].ChannelId);
        Assert.Equal(AgentCommandNames.SetSelfDeaf, sender.Sent[1].Cmd);
        Assert.True(sender.Sent[1].Value);
        Assert.Equal(AgentCommandNames.DismissIncoming, sender.Sent[2].Cmd);
        Assert.Null(sender.Sent[2].ChannelId);
    }

    private sealed class FakeSender : IAgentCommandSender
    {
        public List<AgentCommand> Sent { get; } = new();

        public AgentError? Error { get; set; }

        public Task<ResponseMessage> SendAsync(AgentCommand command, CancellationToken cancellationToken)
        {
            Sent.Add(command);
            return Task.FromResult(new ResponseMessage("id", Error == null, Error));
        }
    }
}
