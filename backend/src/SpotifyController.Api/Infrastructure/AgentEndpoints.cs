using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using SpotifyController.Api.Session;
using SpotifyController.Core.Interfaces;

namespace SpotifyController.Api.Infrastructure;

/// <summary>
/// What the Discord and PC endpoints share: the session gate, the origin check on their
/// event streams, and the relay that pushes state down a browser WebSocket.
/// </summary>
public static class AgentEndpoints
{
    /// <summary>
    /// Whether the request carries a live session. Discord and PC control reveal and
    /// change what the user is doing, so they sit behind the same login as Spotify.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="sessions">The session manager.</param>
    /// <param name="required">Whether a session is required at all.</param>
    /// <returns>True if the request may proceed.</returns>
    public static bool HasSession(HttpRequest request, ISessionManager sessions, bool required)
    {
        if (!required)
        {
            return true;
        }

        var sessionId = SessionCookies.Read(request);
        return sessionId != null && sessions.GetTokens(sessionId) != null;
    }

    /// <summary>
    /// Blocks cross-site pages from opening an event stream. The session cookie is
    /// SameSite=Lax, which already keeps it off cross-site WebSocket handshakes; this is
    /// the second lock on the same door.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="environment">The host environment.</param>
    /// <returns>True if the origin is this site (or absent).</returns>
    public static bool IsAllowedOrigin(HttpRequest request, IHostEnvironment environment)
    {
        var origin = request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        if (string.Equals(originUri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // The Vite dev server, matching the development CORS policy.
        return environment.IsDevelopment()
               && originUri.Authority is "127.0.0.1:5173" or "localhost:5173";
    }

    /// <summary>
    /// Pushes each state as <c>{"type":"state","state":…}</c> until the browser goes away
    /// or the app stops, then closes the socket.
    /// </summary>
    /// <typeparam name="T">The state type.</typeparam>
    /// <param name="socket">The accepted WebSocket.</param>
    /// <param name="updates">The subscription's updates; the first is the current state.</param>
    /// <param name="serializerOptions">MVC's JSON options, so pushed state matches REST responses.</param>
    /// <param name="cancellationToken">Ends the relay: the request aborting, or the app stopping.</param>
    /// <param name="logger">For a close that fails.</param>
    /// <returns>A task that completes when the stream has ended.</returns>
    public static async Task RelayAsync<T>(
        WebSocket socket,
        ChannelReader<T> updates,
        JsonSerializerOptions serializerOptions,
        CancellationToken cancellationToken,
        ILogger logger)
    {
        using var relay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var receive = WaitForCloseAsync(socket, relay.Token);
        var send = SendAsync(socket, updates, serializerOptions, relay.Token);

        await Task.WhenAny(receive, send);
        await relay.CancelAsync();

        try
        {
            await Task.WhenAll(receive, send);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException)
        {
            // The browser went away; nothing to report.
        }

        await TryCloseAsync(socket, logger);
    }

    private static async Task SendAsync<T>(
        WebSocket socket,
        ChannelReader<T> updates,
        JsonSerializerOptions serializerOptions,
        CancellationToken cancellationToken)
    {
        await foreach (var state in updates.ReadAllAsync(cancellationToken))
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { Type = "state", State = state }, serializerOptions);
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
    }

    /// <summary>
    /// Reads and discards until the browser closes; the stream is one-way.
    /// </summary>
    private static async Task WaitForCloseAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }
        }
    }

    private static async Task TryCloseAsync(WebSocket socket, ILogger logger)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "closing", timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not close an event stream cleanly");
        }
    }
}
