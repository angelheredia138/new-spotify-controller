using System.IO.Pipes;
using System.Text.Json;
using DiscordAgent.Rpc;
using Microsoft.Extensions.Logging.Abstractions;

namespace DiscordAgent.Tests;

/// <summary>
/// Runs the client against a fake Discord on a real named pipe.
/// </summary>
public sealed class DiscordRpcClientTests : IAsyncDisposable
{
    private readonly NamedPipeServerStream Server;
    private readonly NamedPipeClientStream ClientPipe;

    public DiscordRpcClientTests()
    {
        var name = "discord-agent-test-" + Guid.NewGuid().ToString("N");
        Server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        ClientPipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        await ClientPipe.DisposeAsync();
    }

    private async Task<DiscordRpcClient> ConnectAsync()
    {
        var accept = Server.WaitForConnectionAsync();
        await ClientPipe.ConnectAsync(5000);
        await accept;

        var connect = DiscordRpcClient.ConnectAsync(ClientPipe, "123", NullLogger.Instance, CancellationToken.None);

        var handshake = await ReadAsync();
        Assert.Equal(RpcOpcode.Handshake, handshake.Opcode);
        Assert.Equal("123", JsonDocument.Parse(handshake.Json).RootElement.GetProperty("client_id").GetString());

        await WriteAsync(RpcOpcode.Frame, """{"cmd":"DISPATCH","evt":"READY","data":{"v":1,"user":{"id":"1","username":"self"}}}""");
        return await connect;
    }

    private async Task<RpcFrame> ReadAsync()
    {
        return (await RpcFrameCodec.ReadAsync(Server, CancellationToken.None))!.Value;
    }

    private Task WriteAsync(RpcOpcode opcode, string json)
    {
        return Server.WriteAsync(RpcFrameCodec.Encode(new RpcFrame(opcode, json))).AsTask();
    }

    private static string Nonce(RpcFrame frame) => JsonDocument.Parse(frame.Json).RootElement.GetProperty("nonce").GetString()!;

    [Fact]
    public async Task HandshakeCapturesTheReadyUser()
    {
        await using var client = await ConnectAsync();

        Assert.Equal("self", client.ReadyUser.GetProperty("username").GetString());
    }

    [Fact]
    public async Task ResponsesAreMatchedToCommandsByNonceEvenOutOfOrder()
    {
        await using var client = await ConnectAsync();

        var first = client.SendCommandAsync(RpcCommands.GetVoiceSettings, null, CancellationToken.None);
        var second = client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, CancellationToken.None);
        var firstNonce = Nonce(await ReadAsync());
        var secondNonce = Nonce(await ReadAsync());

        await WriteAsync(RpcOpcode.Frame, $$$"""{"cmd":"GET_SELECTED_VOICE_CHANNEL","nonce":"{{{secondNonce}}}","evt":null,"data":{"which":"second"}}""");
        await WriteAsync(RpcOpcode.Frame, $$$"""{"cmd":"GET_VOICE_SETTINGS","nonce":"{{{firstNonce}}}","evt":null,"data":{"which":"first"}}""");

        Assert.Equal("first", (await first).GetProperty("which").GetString());
        Assert.Equal("second", (await second).GetProperty("which").GetString());
    }

    [Fact]
    public async Task AnErrorFrameBecomesATypedExceptionAndTheConnectionSurvives()
    {
        await using var client = await ConnectAsync();

        var failing = client.SendCommandAsync(RpcCommands.SetUserVoiceSettings, new { UserId = "9", Volume = 150 }, CancellationToken.None);
        var request = await ReadAsync();
        Assert.Contains("\"user_id\":\"9\"", request.Json);
        await WriteAsync(RpcOpcode.Frame, $$$"""{"cmd":"SET_USER_VOICE_SETTINGS","nonce":"{{{Nonce(request)}}}","evt":"ERROR","data":{"code":4010,"message":"Invalid user id"}}""");

        var error = await Assert.ThrowsAsync<DiscordRpcException>(() => failing);
        Assert.True(error.IsInvalidUser);
        Assert.Equal(RpcCommands.SetUserVoiceSettings, error.Command);

        var next = client.SendCommandAsync(RpcCommands.GetVoiceSettings, null, CancellationToken.None);
        await WriteAsync(RpcOpcode.Frame, $$$"""{"cmd":"GET_VOICE_SETTINGS","nonce":"{{{Nonce(await ReadAsync())}}}","data":{"mute":false,"deaf":false}}""");
        Assert.False((await next).GetProperty("mute").GetBoolean());
    }

    [Fact]
    public async Task PingIsAnsweredWithAnEchoingPong()
    {
        await using var client = await ConnectAsync();

        await WriteAsync(RpcOpcode.Ping, """{"n":42}""");
        var pong = await ReadAsync();

        Assert.Equal(RpcOpcode.Pong, pong.Opcode);
        Assert.Equal("""{"n":42}""", pong.Json);
    }

    [Fact]
    public async Task DispatchedEventsAreQueuedInOrder()
    {
        await using var client = await ConnectAsync();

        await WriteAsync(RpcOpcode.Frame, """{"cmd":"DISPATCH","evt":"SPEAKING_START","data":{"user_id":"2"}}""");
        await WriteAsync(RpcOpcode.Frame, """{"cmd":"DISPATCH","evt":"SPEAKING_STOP","data":{"user_id":"2"}}""");

        Assert.Equal(RpcEvents.SpeakingStart, (await client.Events.ReadAsync()).Name);
        Assert.Equal(RpcEvents.SpeakingStop, (await client.Events.ReadAsync()).Name);
    }

    [Fact]
    public async Task PendingCommandsFailWhenThePipeCloses()
    {
        await using var client = await ConnectAsync();

        var pending = client.SendCommandAsync(RpcCommands.GetVoiceSettings, null, CancellationToken.None);
        await ReadAsync();
        Server.Disconnect();

        await Assert.ThrowsAsync<DiscordRpcDisconnectedException>(() => pending);
        await client.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ACloseFrameDuringTheHandshakeIsReported()
    {
        var accept = Server.WaitForConnectionAsync();
        await ClientPipe.ConnectAsync(5000);
        await accept;

        var connect = DiscordRpcClient.ConnectAsync(ClientPipe, "bad", NullLogger.Instance, CancellationToken.None);
        await ReadAsync();
        await WriteAsync(RpcOpcode.Close, """{"code":4000,"message":"Invalid Client ID"}""");

        var error = await Assert.ThrowsAsync<DiscordRpcException>(() => connect);
        Assert.Equal(4000, error.Code);
    }
}
