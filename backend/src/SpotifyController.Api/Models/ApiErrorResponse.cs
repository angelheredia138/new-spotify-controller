namespace SpotifyController.Api.Models;

/// <summary>
/// The error body returned by this API.
/// </summary>
public class ApiErrorResponse
{
    /// <summary>
    /// A human-readable description, suitable for display to the user.
    /// </summary>
    public string Error { get; set; } = string.Empty;

    /// <summary>
    /// A stable machine-readable code the client can branch on, such as
    /// <c>NO_ACTIVE_DEVICE</c>. Null when no specific code applies.
    /// </summary>
    public string? Code { get; set; }
}
