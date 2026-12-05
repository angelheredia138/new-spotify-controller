using System.ComponentModel.DataAnnotations;

namespace SpotifyController.Core.Models;

/// <summary>
/// A notification from the phone, as the bridge on the Pi posts it.
/// </summary>
public sealed class PhoneNotificationRequest
{
    /// <summary>The phone's id for the notification; a later dismissal names it.</summary>
    public uint Id { get; set; }

    /// <summary>The iOS bundle id, e.g. <c>com.apple.MobileSMS</c>.</summary>
    [Required]
    public string AppId { get; set; } = string.Empty;

    /// <summary>The app's display name, e.g. "Messages".</summary>
    public string AppName { get; set; } = string.Empty;

    /// <summary>For a text, who sent it.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>For a text, what it says.</summary>
    public string Body { get; set; } = string.Empty;
}

/// <summary>
/// A notification as the browser receives it.
/// </summary>
/// <param name="Id">The phone's id for the notification.</param>
/// <param name="AppId">The iOS bundle id.</param>
/// <param name="AppName">The app's display name.</param>
/// <param name="Title">For a text, who sent it.</param>
/// <param name="Body">For a text, what it says.</param>
/// <param name="ReceivedAt">When the Pi received it.</param>
/// <param name="PhotoUrl">The sender's contact photo on the Pi, or null to draw initials.</param>
public sealed record PhoneNotification(
    uint Id,
    string AppId,
    string AppName,
    string Title,
    string Body,
    DateTimeOffset ReceivedAt,
    string? PhotoUrl = null);

/// <summary>
/// One text the Pi showed that is still unread on the phone.
/// </summary>
/// <param name="Id">The phone's id for its notification. iOS reuses one per conversation,
/// so several texts can share it, and reading the conversation clears them all.</param>
/// <param name="Title">Who sent it.</param>
/// <param name="Body">What it says.</param>
/// <param name="ReceivedAt">When the Pi received it.</param>
/// <param name="PhotoUrl">The sender's contact photo on the Pi, or null to draw initials.</param>
public sealed record MissedText(
    uint Id,
    string Title,
    string Body,
    DateTimeOffset ReceivedAt,
    string? PhotoUrl = null);

/// <summary>
/// One message on the browser's phone event stream: a notification to show, the id of
/// one the phone has dismissed (read or cleared on the phone itself), or the texts still
/// unread on the phone.
/// </summary>
/// <param name="Type">"show", "dismiss" or "missed".</param>
/// <param name="Notification">The notification, for "show".</param>
/// <param name="Id">The notification's id, for "show" and "dismiss".</param>
/// <param name="Missed">Every text still unread on the phone, oldest first, for "missed".</param>
public sealed record PhoneEvent(
    string Type,
    PhoneNotification? Notification,
    uint? Id,
    IReadOnlyList<MissedText>? Missed = null)
{
    /// <summary>A notification to show.</summary>
    public static PhoneEvent Show(PhoneNotification notification) => new("show", notification, notification.Id);

    /// <summary>A notification the phone dismissed.</summary>
    public static PhoneEvent Dismiss(uint id) => new("dismiss", null, id);

    /// <summary>The texts still unread on the phone, replacing any earlier list.</summary>
    public static PhoneEvent MissedTexts(IReadOnlyList<MissedText> missed) => new("missed", null, null, missed);
}
