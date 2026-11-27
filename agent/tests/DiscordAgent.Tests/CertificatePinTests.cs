using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DiscordAgent.Transport;

namespace DiscordAgent.Tests;

/// <summary>
/// The pin is the only thing standing between the agent token and a LAN impostor.
/// </summary>
public class CertificatePinTests
{
    private static X509Certificate2 CreateSelfSigned(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    [Fact]
    public void TheSameCertificateMatchesInEveryFingerprintFormat()
    {
        using var certificate = CreateSelfSigned("raspberrypi");
        var hex = Convert.ToHexString(SHA256.HashData(certificate.RawData));
        var openssl = "sha256 Fingerprint=" + string.Join(':', Enumerable.Range(0, 32).Select(i => hex.Substring(i * 2, 2)));

        Assert.True(CertificatePin.Matches(certificate, CertificatePin.Parse(hex)!));
        Assert.True(CertificatePin.Matches(certificate, CertificatePin.Parse(hex.ToLowerInvariant())!));
        Assert.True(CertificatePin.Matches(certificate, CertificatePin.Parse(openssl.Split('=')[1])!));
    }

    [Fact]
    public void AnotherCertificateWithTheSameNameDoesNotMatch()
    {
        using var real = CreateSelfSigned("raspberrypi");
        using var impostor = CreateSelfSigned("raspberrypi");
        var pin = SHA256.HashData(real.RawData);

        Assert.False(CertificatePin.Matches(impostor, pin));
        Assert.False(CertificatePin.Matches(null, pin));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not hex")]
    [InlineData("ABCD")]
    [InlineData("ZZ00000000000000000000000000000000000000000000000000000000000000")]
    public void MalformedFingerprintsAreRejected(string? fingerprint)
    {
        Assert.Null(CertificatePin.Parse(fingerprint));
    }
}
