using System.Net;
using System.Text;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Tests;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that returns queued responses and records the
/// requests it saw, so services can be tested without a real Spotify.
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> Responses = new();

    /// <summary>Every request the handler received, in order.</summary>
    public List<HttpRequestMessage> Requests { get; } = new();

    /// <summary>Queues a JSON response.</summary>
    public StubHttpMessageHandler EnqueueJson(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        Responses.Enqueue(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        return this;
    }

    /// <summary>Queues a response with no body.</summary>
    public StubHttpMessageHandler EnqueueStatus(HttpStatusCode status)
    {
        Responses.Enqueue(_ => new HttpResponseMessage(status));
        return this;
    }

    /// <summary>Queues a fully custom response.</summary>
    public StubHttpMessageHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> factory)
    {
        Responses.Enqueue(factory);
        return this;
    }

    /// <summary>Queues a transport-level failure, as a dropped connection would produce.</summary>
    public StubHttpMessageHandler EnqueueNetworkFailure()
    {
        Responses.Enqueue(_ => throw new HttpRequestException("Simulated network failure"));
        return this;
    }

    /// <summary>Creates an <see cref="HttpClient"/> backed by this handler.</summary>
    public HttpClient CreateClient() => new(this, disposeHandler: false);

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add(request);

        if (Responses.Count == 0)
        {
            throw new InvalidOperationException($"No queued response for {request.Method} {request.RequestUri}");
        }

        return Task.FromResult(Responses.Dequeue()(request));
    }
}

/// <summary>
/// An in-memory <see cref="IPersistentTokenStore"/> for tests.
/// </summary>
public sealed class InMemoryTokenStore : IPersistentTokenStore
{
    /// <summary>The currently stored session, if any.</summary>
    public PersistedSession? Stored { get; set; }

    /// <inheritdoc />
    public Task<PersistedSession?> LoadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Stored);

    /// <inheritdoc />
    public Task SaveAsync(PersistedSession session, CancellationToken cancellationToken)
    {
        Stored = session;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken cancellationToken)
    {
        Stored = null;
        return Task.CompletedTask;
    }
}
