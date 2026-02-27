namespace SpotifyController.Infrastructure.Models;

/// <summary>
/// DTO for deserializing Spotify's snake_case token endpoint response.
/// </summary>
public class SpotifyTokenDto
{
    public string AccessToken { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
    public int ExpiresIn { get; set; }
    public string TokenType { get; set; } = string.Empty;
}
