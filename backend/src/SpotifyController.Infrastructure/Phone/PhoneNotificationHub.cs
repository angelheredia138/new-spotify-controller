using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// In-memory fan-out of phone notifications to every open screen, plus the texts still
/// unread on the phone.
/// </summary>
public sealed class PhoneNotificationHub : IPhoneNotificationHub
{
    /// <summary>Longest text kept; a popup shows three lines of it anyway.</summary>
    internal const int MaxBodyLength = 500;

    /// <summary>Longest sender name kept.</summary>
    internal const int MaxTitleLength = 120;

    /// <summary>Events a slow screen may fall behind by before the oldest are dropped.</summary>
    private const int SubscriberCapacity = 32;

    /// <summary>Most missed texts kept; older ones are forgotten.</summary>
    internal const int MaxMissed = 50;

    /// <summary>How long a missed text is kept before it's forgotten.</summary>
    internal static readonly TimeSpan MissedLifetime = TimeSpan.FromHours(24);

    private readonly object Gate = new();
    private readonly List<Subscription> Subscribers = new();
    private readonly List<MissedText> Missed = new();
    private readonly HashSet<string> AllowedApps;
    private readonly IContactPhotoStore Photos;
    private readonly TimeProvider Clock;
    private readonly ILogger<PhoneNotificationHub> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhoneNotificationHub"/> class.
    /// </summary>
    /// <param name="options">The phone options.</param>
    /// <param name="photos">Contact photos, matched to senders by name.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="timeProvider">The clock; the system clock when null.</param>
    public PhoneNotificationHub(
        IOptions<PhoneOptions> options,
        IContactPhotoStore photos,
        ILogger<PhoneNotificationHub> logger,
        TimeProvider? timeProvider = null)
    {
        AllowedApps = new HashSet<string>(options.Value.EffectiveAllowedApps, StringComparer.Ordinal);
        Photos = photos;
        Logger = logger;
        Clock = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public bool Show(PhoneNotificationRequest request)
    {
        if (!AllowedApps.Contains(request.AppId))
        {
            Logger.LogDebug("Dropped a phone notification from {AppId}", request.AppId);
            return false;
        }

        var photo = Photos.FindPhoto(request.Title);
        var notification = new PhoneNotification(
            request.Id,
            request.AppId,
            request.AppName,
            Truncate(request.Title, MaxTitleLength),
            Truncate(request.Body, MaxBodyLength),
            Clock.GetUtcNow(),
            photo is null ? null : $"/api/phone/contacts/{Uri.EscapeDataString(photo)}");

        // Never log the text itself.
        Logger.LogInformation("Phone notification {Id} from {AppName}", notification.Id, notification.AppName);

        lock (Gate)
        {
            Publish(PhoneEvent.Show(notification));
            if (Remember(notification))
            {
                PublishMissed();
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void Dismiss(uint id)
    {
        lock (Gate)
        {
            Publish(PhoneEvent.Dismiss(id));
            if (Missed.RemoveAll(m => m.Id == id) > 0)
            {
                PublishMissed();
            }
        }
    }

    /// <inheritdoc />
    public void ClearMissed()
    {
        lock (Gate)
        {
            Missed.Clear();
            PublishMissed();
        }
    }

    /// <inheritdoc />
    public IPhoneEventSubscription Subscribe()
    {
        var subscription = new Subscription(this);
        lock (Gate)
        {
            Subscribers.Add(subscription);
            ForgetExpired();
            subscription.Channel.Writer.TryWrite(PhoneEvent.MissedTexts(Missed.ToArray()));
        }

        return subscription;
    }

    /// <summary>
    /// Adds a shown text to the missed list. iOS updates a conversation's notification
    /// as more texts arrive; one that repeats the latest text under its id is the same
    /// text again, not a new one. Call under <see cref="Gate"/>.
    /// </summary>
    /// <returns>Whether the list changed.</returns>
    private bool Remember(PhoneNotification notification)
    {
        var expired = ForgetExpired();
        var latest = Missed.FindLast(m => m.Id == notification.Id);
        if (latest is not null && latest.Body == notification.Body && latest.Title == notification.Title)
        {
            return expired;
        }

        Missed.Add(new MissedText(
            notification.Id,
            notification.Title,
            notification.Body,
            notification.ReceivedAt,
            notification.PhotoUrl));

        if (Missed.Count > MaxMissed)
        {
            Missed.RemoveRange(0, Missed.Count - MaxMissed);
        }

        return true;
    }

    /// <summary>Drops missed texts older than a day. Call under <see cref="Gate"/>.</summary>
    /// <returns>Whether any were dropped.</returns>
    private bool ForgetExpired()
    {
        var cutoff = Clock.GetUtcNow() - MissedLifetime;
        return Missed.RemoveAll(m => m.ReceivedAt < cutoff) > 0;
    }

    /// <summary>Sends every screen the current missed list. Call under <see cref="Gate"/>.</summary>
    private void PublishMissed()
    {
        ForgetExpired();
        Publish(PhoneEvent.MissedTexts(Missed.ToArray()));
    }

    /// <summary>Sends an event to every screen. Call under <see cref="Gate"/>.</summary>
    private void Publish(PhoneEvent phoneEvent)
    {
        foreach (var subscriber in Subscribers)
        {
            subscriber.Channel.Writer.TryWrite(phoneEvent);
        }
    }

    private void Unsubscribe(Subscription subscription)
    {
        lock (Gate)
        {
            Subscribers.Remove(subscription);
        }

        subscription.Channel.Writer.TryComplete();
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength - 1), "…");

    private sealed class Subscription : IPhoneEventSubscription
    {
        private readonly PhoneNotificationHub Hub;
        private int Disposed;

        public Subscription(PhoneNotificationHub hub)
        {
            Hub = hub;
        }

        public Channel<PhoneEvent> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<PhoneEvent>(
            new BoundedChannelOptions(SubscriberCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
            });

        public ChannelReader<PhoneEvent> Events => Channel.Reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref Disposed, 1) == 0)
            {
                Hub.Unsubscribe(this);
            }
        }
    }
}
