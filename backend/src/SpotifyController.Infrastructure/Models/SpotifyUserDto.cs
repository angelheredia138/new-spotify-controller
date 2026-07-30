namespace SpotifyController.Infrastructure.Models;

/// <summary>
/// DTO mirroring Spotify's <c>/me</c> user profile response.
/// </summary>
public record SpotifyUserDto
{
    /// <summary>The user's display name. Null for accounts that have never set one.</summary>
    public string? DisplayName { get; init; }

    /// <summary>The user's email address. Present only when the scope was granted.</summary>
    public string? Email { get; init; }

    /// <summary>The Spotify user ID.</summary>
    public string? Id { get; init; }

    /// <summary>Profile images, widest first.</summary>
    public IReadOnlyList<SpotifyImageDto>? Images { get; init; }
}

/// <summary>
/// DTO mirroring Spotify's error envelope: <c>{ "error": { "status": …, "message": …, "reason": … } }</c>.
/// </summary>
public record SpotifyErrorEnvelopeDto
{
    /// <summary>The error detail.</summary>
    public SpotifyErrorDto? Error { get; init; }
}

/// <summary>
/// DTO mirroring the body of a Spotify Web API error.
/// </summary>
public record SpotifyErrorDto
{
    /// <summary>The HTTP status code, repeated in the body.</summary>
    public int? Status { get; init; }

    /// <summary>A human-readable description of the failure.</summary>
    public string? Message { get; init; }

    /// <summary>
    /// A machine-readable reason such as <c>NO_ACTIVE_DEVICE</c> or <c>PREMIUM_REQUIRED</c>.
    /// </summary>
    public string? Reason { get; init; }
}

/// <summary>
/// DTO mirroring the error body returned by Spotify's <em>token</em> endpoint, which uses a
/// flat OAuth shape rather than the Web API's nested envelope.
/// </summary>
public record SpotifyTokenErrorDto
{
    /// <summary>The OAuth error code, for example <c>invalid_grant</c>.</summary>
    public string? Error { get; init; }

    /// <summary>A human-readable description of the error.</summary>
    public string? ErrorDescription { get; init; }
}
