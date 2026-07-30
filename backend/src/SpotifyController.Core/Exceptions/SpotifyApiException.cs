using System.Net;
using SpotifyController.Core.Constants;

namespace SpotifyController.Core.Exceptions;

/// <summary>
/// Thrown when the Spotify Web API returns a non-success status.
/// <para>
/// Carries the status code and Spotify's own machine-readable reason so callers can
/// tell a rejected token from an idle device from a transient upstream failure.
/// Without that distinction every failure looks like an expired token, and a routine
/// <c>404 NO_ACTIVE_DEVICE</c> triggers a pointless refresh.
/// </para>
/// </summary>
public class SpotifyApiException : Exception
{
    /// <summary>
    /// The HTTP status code returned by Spotify.
    /// </summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>
    /// Spotify's machine-readable reason (for example <c>NO_ACTIVE_DEVICE</c>), or null if absent.
    /// </summary>
    public string? Reason { get; }

    /// <summary>
    /// Whether Spotify rejected the access token, making a refresh-and-retry worthwhile.
    /// </summary>
    public bool IsUnauthorized => StatusCode == HttpStatusCode.Unauthorized;

    /// <summary>
    /// Whether the failure came from Spotify's own infrastructure and is worth surfacing as transient.
    /// </summary>
    public bool IsTransient => (int)StatusCode >= 500;

    /// <summary>
    /// Whether Spotify reports that there is no active device to send the command to.
    /// Routine on this deployment — it happens every time the PC's Spotify client idles out.
    /// </summary>
    public bool IsNoActiveDevice =>
        string.Equals(Reason, SpotifyConstants.NoActiveDeviceReason, StringComparison.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyApiException"/> class.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by Spotify.</param>
    /// <param name="message">A description of the failed operation.</param>
    /// <param name="reason">Spotify's machine-readable reason, if the response carried one.</param>
    public SpotifyApiException(HttpStatusCode statusCode, string message, string? reason = null)
        : base(message)
    {
        StatusCode = statusCode;
        Reason = reason;
    }
}
