using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Defines the contract for Spotify playlist operations.
/// </summary>
public interface ISpotifyPlaylistService
{
    /// <summary>
    /// Gets the current user's playlists.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of the user's playlists.</returns>
    Task<PlaylistListResponse> GetUserPlaylistsAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the cover image URL for a specific playlist.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="playlistId">The Spotify playlist ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The image URL, or null if no image is available.</returns>
    Task<string?> GetPlaylistImageAsync(string accessToken, string playlistId, CancellationToken cancellationToken);

    /// <summary>
    /// Changes playback to a specific playlist.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="playlistId">The Spotify playlist ID to start playing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ChangePlaylistAsync(string accessToken, string playlistId, CancellationToken cancellationToken);
}
