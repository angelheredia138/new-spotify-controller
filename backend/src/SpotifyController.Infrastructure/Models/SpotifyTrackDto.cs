namespace SpotifyController.Infrastructure.Models;

/// <summary>
/// DTO mirroring a Spotify track or episode item.
/// <para>
/// Podcast episodes carry no <c>artists</c> and no <c>album</c>, so both are nullable.
/// </para>
/// </summary>
public record SpotifyTrackDto
{
    /// <summary>The Spotify item ID.</summary>
    public string? Id { get; init; }

    /// <summary>The track or episode title.</summary>
    public string? Name { get; init; }

    /// <summary>Total duration in milliseconds.</summary>
    public int? DurationMs { get; init; }

    /// <summary>The performing artists. Absent for podcast episodes.</summary>
    public IReadOnlyList<SpotifyArtistDto>? Artists { get; init; }

    /// <summary>The album the track belongs to. Absent for podcast episodes.</summary>
    public SpotifyAlbumDto? Album { get; init; }

    /// <summary>The show an episode belongs to. Absent for tracks.</summary>
    public SpotifyShowDto? Show { get; init; }
}

/// <summary>
/// DTO mirroring a Spotify artist. Images are populated only by the artists endpoint —
/// the copy embedded in a track carries just the ID and name.
/// </summary>
public record SpotifyArtistDto
{
    /// <summary>The Spotify artist ID.</summary>
    public string? Id { get; init; }

    /// <summary>The artist name.</summary>
    public string? Name { get; init; }

    /// <summary>Artist images, widest first.</summary>
    public IReadOnlyList<SpotifyImageDto>? Images { get; init; }
}

/// <summary>
/// DTO mirroring a Spotify album.
/// </summary>
public record SpotifyAlbumDto
{
    /// <summary>The album name.</summary>
    public string? Name { get; init; }

    /// <summary>Album cover images, widest first.</summary>
    public IReadOnlyList<SpotifyImageDto>? Images { get; init; }
}

/// <summary>
/// DTO mirroring a Spotify podcast show, used as the artwork source for episodes.
/// </summary>
public record SpotifyShowDto
{
    /// <summary>The show name, used in place of an artist for episodes.</summary>
    public string? Name { get; init; }

    /// <summary>Show cover images, widest first.</summary>
    public IReadOnlyList<SpotifyImageDto>? Images { get; init; }
}

/// <summary>
/// DTO mirroring a Spotify image reference.
/// </summary>
public record SpotifyImageDto
{
    /// <summary>The image URL.</summary>
    public string? Url { get; init; }

    /// <summary>Image height in pixels, when known.</summary>
    public int? Height { get; init; }

    /// <summary>Image width in pixels, when known.</summary>
    public int? Width { get; init; }
}
