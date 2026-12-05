namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Short-lived links that let a phone on the LAN add contact photos without the Spotify
/// login. The hub's screen shows one as a QR code; it works until it expires or the
/// screen closes it.
/// </summary>
public interface IPhotoUploadLinks
{
    /// <summary>How long a new link works.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>Opens a new link, closing any earlier one.</summary>
    /// <returns>The link's secret token and when it stops working.</returns>
    (string Token, DateTimeOffset ExpiresAt) Open();

    /// <summary>When the link with this token stops working; null if it doesn't work now.</summary>
    DateTimeOffset? ExpiresAt(string token);

    /// <summary>Closes the open link, if any.</summary>
    void Close();
}
