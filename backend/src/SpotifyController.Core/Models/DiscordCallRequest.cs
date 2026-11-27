namespace SpotifyController.Core.Models;

/// <summary>
/// Request body naming a call, for answering or dismissing it.
/// </summary>
public class DiscordCallRequest
{
    /// <summary>
    /// The call's channel ID, from <see cref="DiscordIncomingCall.ChannelId"/>. Required
    /// to answer; optional to dismiss, where null means whichever call is ringing.
    /// </summary>
    public string? ChannelId { get; set; }
}
