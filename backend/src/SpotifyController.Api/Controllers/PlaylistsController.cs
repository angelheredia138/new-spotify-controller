using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Handles Spotify playlist retrieval endpoints.
/// </summary>
[Route("api/[controller]")]
public class PlaylistsController : SpotifyControllerBase
{
    private readonly ISpotifyPlaylistService PlaylistService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaylistsController"/> class.
    /// </summary>
    /// <param name="playlistService">The Spotify playlist service.</param>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="sessionOptions">The session options.</param>
    /// <param name="logger">The logger instance.</param>
    public PlaylistsController(
        ISpotifyPlaylistService playlistService,
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        IOptions<SessionSettings> sessionOptions,
        ILogger<PlaylistsController> logger)
        : base(sessionManager, authService, sessionOptions, logger)
    {
        PlaylistService = playlistService;
    }

    /// <summary>
    /// Gets the current user's playlists.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of the user's playlists.</returns>
    [HttpGet]
    [ProducesResponseType<PlaylistListResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetPlaylists(CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaylistService.GetUserPlaylistsAsync(token, ct),
            Ok,
            cancellationToken);

    /// <summary>
    /// Gets the cover image URL for a specific playlist.
    /// </summary>
    /// <param name="id">The Spotify playlist ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The playlist image URL, or 204 if the playlist has no cover.</returns>
    [HttpGet("{id}/image")]
    [ProducesResponseType<PlaylistImageResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetPlaylistImage(string id, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (token, ct) => PlaylistService.GetPlaylistImageAsync(token, id, ct),
            imageUrl => imageUrl == null
                ? NoContent()
                : Ok(new PlaylistImageResponse { ImageUrl = imageUrl }),
            cancellationToken);
}
