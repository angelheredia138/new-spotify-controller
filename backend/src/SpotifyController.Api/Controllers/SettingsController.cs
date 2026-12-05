using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using QRCoder;
using SpotifyController.Api.Infrastructure;
using SpotifyController.Api.Models;
using SpotifyController.Api.Session;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// The settings screen: the hub's theme and tiles, contact photos, and the phone's
/// Bluetooth link.
/// <para>
/// Reading the theme and tiles is open (nothing private, and the screen needs them
/// before the login check finishes); everything else is behind the login, since
/// Kestrel listens on the whole LAN.
/// </para>
/// </summary>
[ApiController]
[Route("api/settings")]
public class SettingsController : ControllerBase
{
    private readonly IHubSettingsStore Settings;
    private readonly ISessionManager SessionManager;
    private readonly ILogger<SettingsController> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsController"/> class.
    /// </summary>
    /// <param name="settings">The settings store.</param>
    /// <param name="sessionManager">The session manager, for the login gate.</param>
    /// <param name="logger">The logger instance.</param>
    public SettingsController(IHubSettingsStore settings, ISessionManager sessionManager, ILogger<SettingsController> logger)
    {
        Settings = settings;
        SessionManager = sessionManager;
        Logger = logger;
    }

    /// <summary>The hub's theme and tiles.</summary>
    [HttpGet]
    public ActionResult<HubSettings> Get() => Settings.Get();

    /// <summary>Saves the theme and tiles.</summary>
    /// <returns>The settings as saved (normalized); 401 without a session.</returns>
    [HttpPut]
    public ActionResult<HubSettings> Put([FromBody] HubSettings settings)
    {
        if (!HasSession())
        {
            return NoSession();
        }

        return Settings.Save(settings);
    }

    /// <summary>Every contact photo.</summary>
    [HttpGet("contacts")]
    public ActionResult<IReadOnlyList<ContactPhoto>> Contacts([FromServices] IContactPhotoStore photos)
    {
        return HasSession() ? Ok(photos.List()) : NoSession();
    }

    /// <summary>Removes a contact and its photo.</summary>
    /// <returns>204; 404 for an unknown contact.</returns>
    [HttpPost("contacts/remove")]
    public IActionResult Remove([FromBody] RemoveContactRequest request, [FromServices] IContactPhotoStore photos)
    {
        if (!HasSession())
        {
            return NoSession();
        }

        return photos.Remove(request.Name) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Opens a link for a phone to add photos, with its QR code. Any earlier link stops
    /// working.
    /// </summary>
    [HttpPost("contacts/upload-link")]
    public ActionResult<UploadLinkResponse> OpenUploadLink(
        [FromServices] IPhotoUploadLinks links,
        [FromServices] IOptions<PhoneOptions> phoneOptions)
    {
        if (!HasSession())
        {
            return NoSession();
        }

        var (token, expiresAt) = links.Open();
        var url = $"{LanAddress.BaseUrl(Request, phoneOptions.Value.PublicBaseUrl)}/add-photo/{token}";

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data).GetGraphic(8, "#000000", "#ffffff", drawQuietZones: true);

        Logger.LogInformation("Opened a contact photo upload link until {ExpiresAt}", expiresAt);
        return new UploadLinkResponse { Url = url, ExpiresAt = expiresAt, QrSvg = svg };
    }

    /// <summary>Closes the upload link.</summary>
    [HttpDelete("contacts/upload-link")]
    public IActionResult CloseUploadLink([FromServices] IPhotoUploadLinks links)
    {
        if (!HasSession())
        {
            return NoSession();
        }

        links.Close();
        return NoContent();
    }

    /// <summary>The phone's Bluetooth link.</summary>
    [HttpGet("phone")]
    public async Task<ActionResult<PhoneLinkStatus>> PhoneStatus(
        [FromServices] IPhonePairing pairing, CancellationToken cancellationToken)
    {
        return HasSession() ? await pairing.GetStatusAsync(cancellationToken) : NoSession();
    }

    /// <summary>Starts advertising for a new phone, for a couple of minutes.</summary>
    /// <returns>The link's state; 503 when Bluetooth refused.</returns>
    [HttpPost("phone/pair")]
    public async Task<ActionResult<PhoneLinkStatus>> StartPairing(
        [FromServices] IPhonePairing pairing, CancellationToken cancellationToken)
    {
        if (!HasSession())
        {
            return NoSession();
        }

        try
        {
            return await pairing.StartPairingAsync(cancellationToken);
        }
        catch (PhonePairingException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ApiErrorResponse { Error = ex.Message });
        }
    }

    /// <summary>Stops advertising for a new phone.</summary>
    [HttpPost("phone/pair/stop")]
    public async Task<ActionResult<PhoneLinkStatus>> StopPairing(
        [FromServices] IPhonePairing pairing, CancellationToken cancellationToken)
    {
        return HasSession() ? await pairing.StopPairingAsync(cancellationToken) : NoSession();
    }

    private bool HasSession()
    {
        var sessionId = SessionCookies.Read(Request);
        return sessionId != null && SessionManager.GetTokens(sessionId) != null;
    }

    private UnauthorizedObjectResult NoSession() =>
        Unauthorized(new ApiErrorResponse { Error = "No active session." });
}

/// <summary>Renames a contact.</summary>
public sealed record RenameContactRequest
{
    /// <summary>The contact's current name, exactly as listed.</summary>
    public string Name { get; init; } = "";

    /// <summary>The new name.</summary>
    public string NewName { get; init; } = "";
}

/// <summary>Removes a contact.</summary>
public sealed record RemoveContactRequest
{
    /// <summary>The contact's name, exactly as listed.</summary>
    public string Name { get; init; } = "";
}

/// <summary>A link for a phone to add contact photos.</summary>
public sealed record UploadLinkResponse
{
    /// <summary>The page the phone opens.</summary>
    public string Url { get; init; } = "";

    /// <summary>When the link stops working.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>The link as a QR code, an SVG document.</summary>
    public string QrSvg { get; init; } = "";
}
