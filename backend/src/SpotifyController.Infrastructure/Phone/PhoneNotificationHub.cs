using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// In-memory fan-out of phone notifications to every open screen.
/// </summary>
public sealed class PhoneNotificationHub : IPhoneNotificationHub
{
    /// <summary>Longest text kept; a popup shows three lines of it anyway.</summary>
    internal const int MaxBodyLength = 500;

    /// <summary>Longest sender name kept.</summary>
    internal const int MaxTitleLength = 120;

    /// <summary>Events a slow screen may fall behind by before the oldest are dropped.</summary>
    private const int SubscriberCapacity = 32;

    private readonly object Gate = new();
    private readonly List<Subscription> Subscribers = new();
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
        Publish(PhoneEvent.Show(notification));
        return true;
    }

    /// <inheritdoc />
    public void Dismiss(uint id) => Publish(PhoneEvent.Dismiss(id));

    /// <inheritdoc />
    public IPhoneEventSubscription Subscribe()
    {
        var subscription = new Subscription(this);
        lock (Gate)
        {
            Subscribers.Add(subscription);
        }

        return subscription;
    }

    private void Publish(PhoneEvent phoneEvent)
    {
        lock (Gate)
        {
            foreach (var subscriber in Subscribers)
            {
                subscriber.Channel.Writer.TryWrite(phoneEvent);
            }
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
