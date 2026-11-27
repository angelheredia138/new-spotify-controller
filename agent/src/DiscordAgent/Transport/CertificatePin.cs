using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DiscordAgent.Transport;

/// <summary>
/// Pins the Pi's self-signed certificate by its SHA-256 fingerprint.
/// <para>
/// The Pi has no certificate a public authority would vouch for, so ordinary chain
/// validation can only fail. Pinning replaces it with something stronger for this one
/// link: the agent accepts exactly one certificate — the one generated on the Pi — and
/// nothing else, regardless of name or issuer. A machine on the LAN impersonating the
/// Pi cannot present it without the Pi's private key.
/// </para>
/// </summary>
public static class CertificatePin
{
    /// <summary>
    /// Normalizes a fingerprint as printed by <c>openssl x509 -fingerprint -sha256</c>
    /// (<c>AB:CD:…</c>) or as bare hex.
    /// </summary>
    /// <param name="fingerprint">The fingerprint.</param>
    /// <returns>The 32 fingerprint bytes, or null if it is not a SHA-256 fingerprint.</returns>
    public static byte[]? Parse(string? fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            return null;
        }

        var hex = fingerprint.Replace(":", string.Empty).Replace(" ", string.Empty).Trim();
        if (hex.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            hex = hex["sha256=".Length..];
        }

        if (hex.Length != 64)
        {
            return null;
        }

        try
        {
            return Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a presented certificate is the pinned one.
    /// </summary>
    /// <param name="certificate">The certificate the server presented.</param>
    /// <param name="pin">The pinned fingerprint bytes.</param>
    /// <returns>True only for an exact match.</returns>
    public static bool Matches(X509Certificate? certificate, byte[] pin)
    {
        if (certificate == null)
        {
            return false;
        }

        var actual = SHA256.HashData(certificate.GetRawCertData());
        return CryptographicOperations.FixedTimeEquals(actual, pin);
    }
}
