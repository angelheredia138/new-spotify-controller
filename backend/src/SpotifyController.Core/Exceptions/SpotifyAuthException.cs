using System.Net;

namespace SpotifyController.Core.Exceptions;

/// <summary>
/// Thrown when a call to Spotify's token endpoint fails.
/// <para>
/// The distinction this type exists to carry is the difference between "Spotify has
/// permanently rejected this grant" and "the network hiccuped". Only the former may
/// destroy a session; treating the latter as an auth failure logs the user out of an
/// always-on appliance over a two-second Wi-Fi drop.
/// </para>
/// </summary>
public class SpotifyAuthException : Exception
{
    /// <summary>
    /// Spotify's <c>error</c> value for a permanently rejected grant.
    /// </summary>
    public const string InvalidGrantErrorCode = "invalid_grant";

    /// <summary>
    /// The HTTP status code returned by Spotify's token endpoint.
    /// </summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>
    /// Spotify's <c>error</c> field from the response body, or null if it could not be read.
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Whether Spotify explicitly rejected the refresh token. This is the only condition
    /// under which a session may be destroyed.
    /// </summary>
    public bool IsGrantRejected =>
        StatusCode == HttpStatusCode.BadRequest
        && string.Equals(ErrorCode, InvalidGrantErrorCode, StringComparison.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyAuthException"/> class.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by the token endpoint.</param>
    /// <param name="message">A description of the failed operation.</param>
    /// <param name="errorCode">Spotify's <c>error</c> field, if the body could be parsed.</param>
    public SpotifyAuthException(HttpStatusCode statusCode, string message, string? errorCode = null)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }
}
