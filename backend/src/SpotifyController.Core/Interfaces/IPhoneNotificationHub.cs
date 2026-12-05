using System.Threading.Channels;
using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Fans phone notifications out to every open screen, and remembers the texts still
/// unread on the phone (the missed-texts badge).
/// <para>
/// Popups are never replayed: a screen that connects later sees only what arrives after
/// it, so a reload never brings back popups that were already shown. It does get the
/// missed texts at once, as its first event.
/// </para>
/// <para>
/// The missed texts live in memory only: a restart of the backend forgets them, and texts
/// that arrived while the Pi was off or disconnected from the phone never appear.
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
    /// Tells every screen the phone dismissed a notification, and drops its texts from the
    /// missed list (it was read or cleared on the phone).
    /// </summary>
    void Dismiss(uint id);

    /// <summary>
    /// Empties the missed list on the Pi. The texts stay unread on the phone; there is no
    /// way to mark them read from here.
    /// </summary>
    void ClearMissed();

    /// <summary>
    /// Starts receiving events, beginning with the current missed texts. Dispose the
    /// subscription to stop.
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
