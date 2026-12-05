using Microsoft.AspNetCore.Mvc;
using SpotifyController.Api.Models;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Where a phone adds contact photos, after scanning the QR code on the settings screen.
/// No login: the phone has none. The link's secret token is the gate, and it works only
/// while the screen keeps it open (ten minutes at most).
/// </summary>
[ApiController]
[Route("api/photo-upload/{token}")]
public class PhotoUploadController : ControllerBase
{
    private readonly IPhotoUploadLinks Links;
    private readonly IContactPhotoStore Photos;
    private readonly ILogger<PhotoUploadController> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhotoUploadController"/> class.
    /// </summary>
    /// <param name="links">The upload links.</param>
    /// <param name="photos">The contact photo store.</param>
    /// <param name="logger">The logger instance.</param>
    public PhotoUploadController(IPhotoUploadLinks links, IContactPhotoStore photos, ILogger<PhotoUploadController> logger)
    {
        Links = links;
        Photos = photos;
        Logger = logger;
    }

    /// <summary>Whether the link works, and until when.</summary>
    /// <returns>200 with the expiry; 404 for a closed or unknown link.</returns>
    [HttpGet]
    public ActionResult<UploadLinkStatus> Status(string token)
    {
        return Links.ExpiresAt(token) is { } expiresAt
            ? new UploadLinkStatus { ExpiresAt = expiresAt }
            : LinkClosed();
    }

    /// <summary>Saves a photo for a contact.</summary>
    /// <param name="token">The link's token.</param>
    /// <param name="name">The contact's name as the phone shows it.</param>
    /// <param name="photo">The picture, already cropped on the phone.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>201 with the contact; 400 for a bad name or picture; 404 for a closed link.</returns>
    [HttpPost]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<ActionResult<ContactPhoto>> Upload(
        string token,
        [FromForm] string name,
        IFormFile photo,
        CancellationToken cancellationToken)
    {
        if (Links.ExpiresAt(token) is null)
        {
            return LinkClosed();
        }

        if (photo is null || photo.Length == 0)
        {
            return BadRequest(new ApiErrorResponse { Error = "Choose a picture first." });
        }

        using var buffer = new MemoryStream();
        await photo.CopyToAsync(buffer, cancellationToken);

        try
        {
            var saved = Photos.Add(name, buffer.ToArray());
            Logger.LogInformation("A phone added a contact photo");
            return StatusCode(StatusCodes.Status201Created, saved);
        }
        catch (ContactPhotoException ex)
        {
            return BadRequest(new ApiErrorResponse { Error = ex.Message });
        }
    }

    /// <summary>The contacts already on the hub, to rename or give a new photo.</summary>
    /// <returns>200 with the list; 404 for a closed link.</returns>
    [HttpGet("contacts")]
    public ActionResult<IReadOnlyList<ContactPhoto>> Contacts(string token)
    {
        return Links.ExpiresAt(token) is null ? LinkClosed() : Ok(Photos.List());
    }

    /// <summary>A contact's photo, for the list on the phone.</summary>
    /// <returns>The image; 404 for a closed link or an unlisted file.</returns>
    [HttpGet("photos/{fileName}")]
    public IActionResult Photo(string token, string fileName)
    {
        if (Links.ExpiresAt(token) is null)
        {
            return LinkClosed();
        }

        if (Photos.Resolve(fileName) is not { } photo)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=3600";
        return PhysicalFile(photo.Path, photo.ContentType);
    }

    /// <summary>Renames a contact, typed on the phone (the hub has no keyboard).</summary>
    /// <returns>204; 400 for a bad or taken name; 404 for a closed link or unknown contact.</returns>
    [HttpPost("rename")]
    public IActionResult Rename(string token, [FromBody] RenameContactRequest request)
    {
        if (Links.ExpiresAt(token) is null)
        {
            return LinkClosed();
        }

        try
        {
            return Photos.Rename(request.Name, request.NewName)
                ? NoContent()
                : NotFound(new ApiErrorResponse { Error = "That contact is gone." });
        }
        catch (ContactPhotoException ex)
        {
            return BadRequest(new ApiErrorResponse { Error = ex.Message });
        }
    }

    private NotFoundObjectResult LinkClosed() =>
        NotFound(new ApiErrorResponse { Error = "This link has expired. Scan the code on the hub again." });
}

/// <summary>A working upload link's expiry.</summary>
public sealed record UploadLinkStatus
{
    /// <summary>When the link stops working.</summary>
    public DateTimeOffset ExpiresAt { get; init; }
}
