using System.ComponentModel.DataAnnotations;

namespace SpotifyController.Core.Configuration;

/// <summary>
/// Configuration options governing session lifetime and durable token storage.
/// </summary>
public class SessionSettings
{
    /// <summary>
    /// The configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "Session";

    /// <summary>
    /// Directory holding the encrypted token store and the Data Protection key ring.
    /// A relative path resolves against the application's base directory, so the default
    /// puts it next to the binary. The key ring must live alongside the store: without a
    /// persisted key ring the file cannot be decrypted after a restart, which would defeat
    /// the entire point of persisting it.
    /// </summary>
    [Required]
    public string DataDirectory { get; set; } = "data";

    /// <summary>
    /// File name of the encrypted token store within <see cref="DataDirectory"/>.
    /// </summary>
    [Required]
    public string TokenStoreFileName { get; set; } = "session.dat";

    /// <summary>
    /// How long a session may sit unused before it is discarded. Measured from last use,
    /// not from login, and entirely independent of the access token's one-hour lifetime.
    /// </summary>
    [Range(1, 3650)]
    public int IdleTimeoutDays { get; set; } = 30;
}
