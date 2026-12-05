using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Runs the link against a fake agent over a real loopback WebSocket.
/// </summary>
public sealed class DiscordAgentLinkTests : IAsyncDisposable
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    private readonly TcpListener Listener = new(IPAddress.Loopback, 0);
    private readonly List<IDisposable> Disposables = new();

    public async ValueTask DisposeAsync()
    {
        Listener.Stop();
        foreach (var disposable in Disposables)
        {
            disposable.Dispose();
        }

        await Task.CompletedTask;
    }

    private static IOptions<DiscordAgentOptions> Options(int commandTimeoutSeconds = 5) =>
        Microsoft.Extensions.Options.Options.Create(new DiscordAgentOptions
        {
            Enabled = true,
            AgentToken = Token,
            CommandTimeoutSeconds = commandTimeoutSeconds,
            HeartbeatIntervalSeconds = 60,
            HeartbeatTimeoutSeconds = 120
        });

    private async Task<(WebSocket Server, WebSocket Agent)> CreatePairAsync()
    {
        Listener.Start();
        var client = new TcpClient();
        var connect = client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)Listener.LocalEndpoint).Port);
        var serverTcp = await Listener.AcceptTcpClientAsync();
        await connect;
        Disposables.Add(client);
        Disposables.Add(serverTcp);

        var server = WebSocket.CreateFromStream(serverTcp.GetStream(), isServer: true, null, Timeout.InfiniteTimeSpan);
        var agent = WebSocket.CreateFromStream(client.GetStream(), isServer: false, null, Timeout.InfiniteTimeSpan);
        Disposables.Add(server);
        Disposables.Add(agent);
        return (server, agent);
    }

    private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
    {
        var buffer = new byte[64 * 1024];
        var result = await socket.ReceiveAsync(buffer, CancellationToken.None);
        return JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)).RootElement.Clone();
    }

    private static Task SendAsync(WebSocket socket, object message)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), AgentProtocol.JsonOptions);
        return socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
    }

    private static AgentStateDto ReadyState() =>
        new(new AgentStatusDto("ready", null), new VoiceSettingsDto(false, false), "DISCONNECTED", null, null);

    [Fact]
    public async Task ResponsesAreMatchedToCommandsEvenOutOfOrder()
    {
        var (server, agent) = await CreatePairAsync();
        var store = new AgentStateStore(Options());
        var link = new DiscordAgentLink(store, Options(), NullLogger<DiscordAgentLink>.Instance);
        var run = link.RunAsync(server, CancellationToken.None);

        var mute = link.SendAsync(new AgentCommand("", AgentCommandNames.SetSelfMute, Value: true), CancellationToken.None);
        var leave = link.SendAsync(new AgentCommand("", AgentCommandNames.Leave), CancellationToken.None);
        var first = await ReceiveAsync(agent);
        var second = await ReceiveAsync(agent);

        var firstIsMute = first.GetProperty("cmd").GetString() == AgentCommandNames.SetSelfMute;
        var muteId = (firstIsMute ? first : second).GetProperty("id").GetString()!;
        var leaveId = (firstIsMute ? second : first).GetProperty("id").GetString()!;

        // Answer in the opposite order to the requests.
        await SendAsync(agent, new ResponseMessage(leaveId, false, new AgentError("RPC_ERROR", "nope")));
        await SendAsync(agent, new ResponseMessage(muteId, true));

        Assert.True((await mute).Ok);
        Assert.False((await leave).Ok);

        await agent.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
        await run;
    }

    [Fact]
    public async Task ACommandTheAgentNeverAnswersTimesOut()
    {
        var (server, _) = await CreatePairAsync();
        var store = new AgentStateStore(Options(commandTimeoutSeconds: 1));
        var link = new DiscordAgentLink(store, Options(commandTimeoutSeconds: 1), NullLogger<DiscordAgentLink>.Instance);
        _ = link.RunAsync(server, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<DiscordAgentException>(
            () => link.SendAsync(new AgentCommand("", AgentCommandNames.Leave), CancellationToken.None));

        Assert.Equal(DiscordFailureKind.Timeout, ex.Kind);
    }

    [Fact]
    public async Task WithNoAgentConnectedCommandsFailAsOffline()
    {
        var store = new AgentStateStore(Options());
        var link = new DiscordAgentLink(store, Options(), NullLogger<DiscordAgentLink>.Instance);

        var ex = await Assert.ThrowsAsync<DiscordAgentException>(
            () => link.SendAsync(new AgentCommand("", AgentCommandNames.Leave), CancellationToken.None));

        Assert.Equal(DiscordFailureKind.AgentOffline, ex.Kind);
    }

    [Fact]
    public async Task EventsReachTheStoreAndACleanCloseMeansOffline()
    {
        var (server, agent) = await CreatePairAsync();
        var store = new AgentStateStore(Options());
        var link = new DiscordAgentLink(store, Options(), NullLogger<DiscordAgentLink>.Instance);
        var run = link.RunAsync(server, CancellationToken.None);

        await SendAsync(agent, new SnapshotMessage("i", 1, ReadyState()));
        await SendAsync(agent, new VoiceSettingsEvent(2, new VoiceSettingsDto(true, false)));
        await SendAsync(agent, new VoiceSettingsEvent(1, new VoiceSettingsDto(false, false)));

        await WaitUntilAsync(() => store.GetDiscordState().SelfMute is true);
        Assert.Equal(DiscordAgentLinkState.Connected, store.LinkState);

        await agent.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "agent stopping", CancellationToken.None);
        await run;

        Assert.Equal(DiscordAgentLinkState.Offline, store.LinkState);
        Assert.True(store.GetDiscordState().IsStale);
        Assert.True(store.GetDiscordState().SelfMute);
    }

    [Fact]
    public async Task AnAbruptDisconnectMeansLostAndFailsPendingCommands()
    {
        var (server, agent) = await CreatePairAsync();
        var store = new AgentStateStore(Options());
        var link = new DiscordAgentLink(store, Options(), NullLogger<DiscordAgentLink>.Instance);
        var run = link.RunAsync(server, CancellationToken.None);

        var pending = link.SendAsync(new AgentCommand("", AgentCommandNames.Leave), CancellationToken.None);
        await ReceiveAsync(agent);
        agent.Abort();
        Disposables.OfType<TcpClient>().First().Close();

        await run;
        var ex = await Assert.ThrowsAsync<DiscordAgentException>(() => pending);
        Assert.Equal(DiscordFailureKind.AgentUnreachable, ex.Kind);
        Assert.Equal(DiscordAgentLinkState.Lost, store.LinkState);
    }

    [Theory]
    [InlineData("Bearer " + Token, true)]
    [InlineData("bearer " + Token, true)]
    [InlineData("Bearer " + Token + "x", false)]
    [InlineData("Bearer wrong", false)]
    [InlineData(Token, false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheExactBearerTokenIsAuthorized(string? header, bool expected)
    {
        Assert.Equal(expected, DiscordAgentLink.IsAuthorized(header, Token));
    }

    [Fact]
    public void AnEmptyConfiguredTokenAuthorizesNothing()
    {
        Assert.False(DiscordAgentLink.IsAuthorized("Bearer ", ""));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
