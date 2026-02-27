using Microsoft.AspNetCore.Mvc;
using SpotifyController.Core.Exceptions;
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
    /// <param name="logger">The logger instance.</param>
    public PlaylistsController(
        ISpotifyPlaylistService playlistService,
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        ILogger<PlaylistsController> logger)
        : base(sessionManager, authService, logger)
    {
        PlaylistService = playlistService;
    }

    /// <summary>
    /// Gets the current user's playlists.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of the user's playlists.</returns>
    [HttpGet]
    public async Task<ActionResult<PlaylistListResponse>> GetPlaylists(CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var playlists = await PlaylistService.GetUserPlaylistsAsync(accessToken, cancellationToken);
            return Ok(playlists);
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var playlists = await PlaylistService.GetUserPlaylistsAsync(refreshedToken, cancellationToken);
                return Ok(playlists);
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "GetPlaylists failed after token refresh");
                return StatusCode(500, new { Error = "Failed to get playlists." });
            }
        }
    }

    /// <summary>
    /// Gets the cover image URL for a specific playlist.
    /// </summary>
    /// <param name="id">The Spotify playlist ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The playlist image URL.</returns>
    [HttpGet("{id}/image")]
    public async Task<IActionResult> GetPlaylistImage(string id, CancellationToken cancellationToken)
    {
        var accessToken = await GetValidatedTokenAsync(cancellationToken);
        if (accessToken == null) return Unauthorized(new { Error = "No active session." });

        try
        {
            var imageUrl = await PlaylistService.GetPlaylistImageAsync(accessToken, id, cancellationToken);
            if (imageUrl == null) return NoContent();
            return Ok(new { ImageUrl = imageUrl });
        }
        catch (SpotifyRateLimitException ex)
        {
            return RateLimitResponse(ex);
        }
        catch (HttpRequestException)
        {
            var refreshedToken = await TryRefreshTokenAsync(cancellationToken);
            if (refreshedToken == null) return Unauthorized(new { Error = "Session expired." });

            try
            {
                var imageUrl = await PlaylistService.GetPlaylistImageAsync(refreshedToken, id, cancellationToken);
                if (imageUrl == null) return NoContent();
                return Ok(new { ImageUrl = imageUrl });
            }
            catch (SpotifyRateLimitException retryEx)
            {
                return RateLimitResponse(retryEx);
            }
            catch (Exception retryEx)
            {
                Logger.LogError(retryEx, "GetPlaylistImage failed after token refresh");
                return StatusCode(500, new { Error = "Failed to get playlist image." });
            }
        }
    }
}
