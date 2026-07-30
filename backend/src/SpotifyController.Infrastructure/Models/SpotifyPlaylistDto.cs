namespace SpotifyController.Infrastructure.Models;

/// <summary>
/// DTO mirroring a Spotify playlist.
/// </summary>
public record SpotifyPlaylistDto
{
    /// <summary>The Spotify playlist ID.</summary>
    public string? Id { get; init; }

    /// <summary>The playlist name.</summary>
    public string? Name { get; init; }

    /// <summary>Playlist cover images, widest first.</summary>
    public IReadOnlyList<SpotifyImageDto>? Images { get; init; }
}

/// <summary>
/// DTO mirroring a paged Spotify playlist listing.
/// </summary>
public record SpotifyPlaylistPageDto
{
    /// <summary>The playlists on this page. Individual entries may be null.</summary>
    public IReadOnlyList<SpotifyPlaylistDto?>? Items { get; init; }
}
