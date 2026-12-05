using System.Security.Cryptography;
using System.Text;
using SpotifyController.Core.Interfaces;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// One photo upload link at a time, in memory: opening a new one closes the last, and a
/// restart closes it too. The token is 128 random bits.
/// </summary>
public sealed class PhotoUploadLinks : IPhotoUploadLinks
{
    private readonly TimeProvider Clock;
    private readonly object Gate = new();
    private string? Token;
    private DateTimeOffset Expiry;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhotoUploadLinks"/> class.
    /// </summary>
    /// <param name="timeProvider">The clock; the system clock when null.</param>
    public PhotoUploadLinks(TimeProvider? timeProvider = null)
    {
        Clock = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public (string Token, DateTimeOffset ExpiresAt) Open()
    {
        lock (Gate)
        {
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            Expiry = Clock.GetUtcNow() + Lifetime;
            return (Token, Expiry);
        }
    }

    /// <inheritdoc />
    public DateTimeOffset? ExpiresAt(string token)
    {
        lock (Gate)
        {
            if (Token is null || Clock.GetUtcNow() >= Expiry)
            {
                return null;
            }

            var matches = CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Token), Encoding.ASCII.GetBytes(token ?? ""));
            return matches ? Expiry : null;
        }
    }

    /// <inheritdoc />
    public void Close()
    {
        lock (Gate)
        {
            Token = null;
        }
    }
}
