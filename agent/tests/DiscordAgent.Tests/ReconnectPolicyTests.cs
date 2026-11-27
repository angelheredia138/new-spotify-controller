using DiscordAgent.Models;
using DiscordAgent.Rpc;
using DiscordAgent.Transport;

namespace DiscordAgent.Tests;

/// <summary>
/// Discord allows two connections per minute; a naive retry loop locks itself out.
/// </summary>
public class ReconnectPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstAttemptGoesImmediately()
    {
        Assert.Equal(TimeSpan.Zero, new RpcReconnectPolicy().GetDelay(T0));
    }

    [Fact]
    public void AttemptsAreNeverCloserThanTheFloor()
    {
        var policy = new RpcReconnectPolicy();
        policy.RecordAttempt(T0);
        policy.RecordFailure();

        Assert.Equal(TimeSpan.FromSeconds(30), policy.GetDelay(T0));
        Assert.Equal(TimeSpan.FromSeconds(20), policy.GetDelay(T0.AddSeconds(10)));
        Assert.Equal(TimeSpan.Zero, policy.GetDelay(T0.AddSeconds(30)));
    }

    [Fact]
    public void RepeatedFailuresBackOffToTheCap()
    {
        var policy = new RpcReconnectPolicy();
        var spacings = new List<TimeSpan>();

        for (var i = 0; i < 8; i++)
        {
            policy.RecordAttempt(T0);
            policy.RecordFailure();
            spacings.Add(policy.GetDelay(T0));
        }

        Assert.Equal(TimeSpan.FromSeconds(30), spacings[0]);
        Assert.Equal(TimeSpan.FromSeconds(60), spacings[1]);
        Assert.Equal(TimeSpan.FromSeconds(120), spacings[2]);
        Assert.All(spacings, s => Assert.InRange(s, RpcReconnectPolicy.Floor, RpcReconnectPolicy.Max));
        Assert.Equal(RpcReconnectPolicy.Max, spacings[^1]);
    }

    [Fact]
    public void ASuccessReturnsToTheFloorNotToZero()
    {
        var policy = new RpcReconnectPolicy();
        policy.RecordAttempt(T0);
        policy.RecordFailure();
        policy.RecordFailure();
        policy.RecordFailure();

        policy.RecordSuccess();
        policy.RecordAttempt(T0);

        Assert.Equal(RpcReconnectPolicy.Floor, policy.GetDelay(T0));
    }

    [Fact]
    public void ADiscordRestartLongAfterTheLastAttemptReconnectsAtOnce()
    {
        var policy = new RpcReconnectPolicy();
        policy.RecordAttempt(T0);
        policy.RecordSuccess();

        Assert.Equal(TimeSpan.Zero, policy.GetDelay(T0.AddHours(1)));
    }

    [Fact]
    public void BackoffStaysWithinJitterBounds()
    {
        var backoff = new Backoff(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), jitterFraction: 0.25, new Random(7));

        for (var i = 0; i < 20; i++)
        {
            var expectedBase = Math.Min(Math.Pow(2, i), 30);
            Assert.InRange(backoff.Next().TotalSeconds, expectedBase, expectedBase * 1.25 + 0.0001);
        }
    }

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(0, 0)]
    [InlineData(150, 150)]
    [InlineData(200, 200)]
    [InlineData(250, 200)]
    public void VolumeIsClampedToDiscordsRange(int requested, int expected)
    {
        Assert.Equal(expected, AgentCommandHandler.ClampVolume(requested));
    }

    [Fact]
    public void InvalidUserIsClassifiedAsItsOwnErrorNotAGenericFailure()
    {
        var error = AgentCommandHandler.ClassifyRpcError(
            new DiscordRpcException(DiscordRpcException.InvalidUserCode, "Invalid user id", RpcCommands.SetUserVoiceSettings));

        Assert.Equal(AgentErrorCodes.InvalidUser, error.Code);
        Assert.Equal(4010, error.RpcCode);
    }

    [Fact]
    public void ALockMessageOnSetVoiceSettingsIsClassifiedAsLocked()
    {
        var error = AgentCommandHandler.ClassifyRpcError(
            new DiscordRpcException(4000, "Voice settings are locked by another application", RpcCommands.SetVoiceSettings));

        Assert.Equal(AgentErrorCodes.VoiceSettingsLocked, error.Code);
    }
}
