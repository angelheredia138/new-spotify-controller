using System.Threading.Channels;
using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Fans phone notifications out to every open screen.
/// <para>
/// Nothing is replayed: a screen that connects later sees only what arrives after it,
/// so a reload never brings back popups that were already shown.
/// </para>
/// </summary>
public interface IPhoneNotificationHub
{
    /// <summary>
    /// Shows a notification, if it comes from an allowed app.
    /// </summary>
    /// <returns>Whether it was shown (false when its app is filtered out).</returns>
    bool Show(PhoneNotificationRequest request);

    /// <summary>
    /// Tells every screen the phone dismissed a notification.
    /// </summary>
    void Dismiss(uint id);

    /// <summary>
    /// Starts receiving events. Dispose the subscription to stop.
    /// </summary>
    IPhoneEventSubscription Subscribe();
}

/// <summary>
/// A live feed of phone events for one screen.
/// </summary>
public interface IPhoneEventSubscription : IDisposable
{
    /// <summary>The events, in order.</summary>
    ChannelReader<PhoneEvent> Events { get; }
}
