using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Phone;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers the phone notification fan-out: the app filter, trimming, delivery to every
/// open screen, and never replaying the past to a screen that connects later.
/// </summary>
public class PhoneNotificationHubTests
{
    /// <summary>A photo store that knows one contact.</summary>
    private sealed class OnePhotoStore : IContactPhotoStore
    {
        public string? FindPhoto(string contactName) => contactName == "kit ♡" ? "kit.png" : null;

        public (string Path, string ContentType)? Resolve(string fileName) => null;
    }

    private static PhoneNotificationHub CreateHub(params string[] allowedApps) =>
        new(
            Options.Create(new PhoneOptions { Enabled = true, AllowedApps = allowedApps }),
            new OnePhotoStore(),
            NullLogger<PhoneNotificationHub>.Instance);

    private static PhoneNotificationRequest Text(uint id = 7, string body = "See you soon!") => new()
    {
        Id = id,
        AppId = PhoneOptions.MessagesAppId,
        AppName = "Messages",
        Title = "Alex",
        Body = body,
    };

    [Fact]
    public void ShowsMessagesByDefault()
    {
        var hub = CreateHub();
        using var subscription = hub.Subscribe();

        Assert.True(hub.Show(Text()));

        Assert.True(subscription.Events.TryRead(out var phoneEvent));
        Assert.Equal("show", phoneEvent!.Type);
        Assert.Equal(7u, phoneEvent.Id);
        Assert.Equal("Alex", phoneEvent.Notification!.Title);
        Assert.Equal("See you soon!", phoneEvent.Notification.Body);
    }

    [Fact]
    public void DropsAppsThatAreNotAllowed()
    {
        var hub = CreateHub();
        using var subscription = hub.Subscribe();

        var shown = hub.Show(new PhoneNotificationRequest { Id = 1, AppId = "com.burbn.instagram", Title = "x" });

        Assert.False(shown);
        Assert.False(subscription.Events.TryRead(out _));
    }

    [Fact]
    public void ConfiguredAppsReplaceTheMessagesDefault()
    {
        var hub = CreateHub("com.apple.mobilephone");
        using var subscription = hub.Subscribe();

        Assert.False(hub.Show(Text()));
        Assert.True(hub.Show(new PhoneNotificationRequest { Id = 2, AppId = "com.apple.mobilephone", Title = "Missed call" }));
        Assert.True(subscription.Events.TryRead(out _));
    }

    [Fact]
    public void TrimsVeryLongTexts()
    {
        var hub = CreateHub();
        using var subscription = hub.Subscribe();

        hub.Show(Text(body: new string('a', 2_000)));

        Assert.True(subscription.Events.TryRead(out var phoneEvent));
        var body = phoneEvent!.Notification!.Body;
        Assert.Equal(PhoneNotificationHub.MaxBodyLength, body.Length);
        Assert.EndsWith("…", body);
    }

    [Fact]
    public void ReachesEveryOpenScreen()
    {
        var hub = CreateHub();
        using var first = hub.Subscribe();
        using var second = hub.Subscribe();

        hub.Show(Text());

        Assert.True(first.Events.TryRead(out _));
        Assert.True(second.Events.TryRead(out _));
    }

    [Fact]
    public void RelaysDismissals()
    {
        var hub = CreateHub();
        using var subscription = hub.Subscribe();

        hub.Dismiss(7);

        Assert.True(subscription.Events.TryRead(out var phoneEvent));
        Assert.Equal("dismiss", phoneEvent!.Type);
        Assert.Equal(7u, phoneEvent.Id);
        Assert.Null(phoneEvent.Notification);
    }

    [Fact]
    public void DoesNotReplayToALaterScreen()
    {
        var hub = CreateHub();
        hub.Show(Text());

        using var late = hub.Subscribe();

        Assert.False(late.Events.TryRead(out _));
    }

    [Fact]
    public void StopsDeliveringOnceDisposed()
    {
        var hub = CreateHub();
        var subscription = hub.Subscribe();
        subscription.Dispose();

        hub.Show(Text());

        Assert.False(subscription.Events.TryRead(out _));
        Assert.True(subscription.Events.Completion.IsCompleted);
    }

    [Fact]
    public void LinksTheSendersPhotoWhenThereIsOne()
    {
        var hub = CreateHub();
        using var subscription = hub.Subscribe();

        hub.Show(new PhoneNotificationRequest { Id = 3, AppId = PhoneOptions.MessagesAppId, Title = "kit ♡", Body = "hi" });
        hub.Show(Text());

        Assert.True(subscription.Events.TryRead(out var withPhoto));
        Assert.Equal("/api/phone/contacts/kit.png", withPhoto!.Notification!.PhotoUrl);
        Assert.True(subscription.Events.TryRead(out var without));
        Assert.Null(without!.Notification!.PhotoUrl);
    }
}
