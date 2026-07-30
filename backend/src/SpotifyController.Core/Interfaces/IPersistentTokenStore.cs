using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Durable storage for the refresh token, so an unattended device comes back
/// authenticated after a restart or a power cycle instead of showing a login prompt.
/// </summary>
public interface IPersistentTokenStore
{
    /// <summary>
    /// Reads the persisted session, if one exists and can be read.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The persisted session, or null if nothing has been stored. Implementations must
    /// treat a missing, corrupt or undecryptable store as "nothing stored" rather than
    /// as an error — a bad file must never stop the application from starting.
    /// </returns>
    Task<PersistedSession?> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes the session to durable storage, replacing anything already there.
    /// </summary>
    /// <param name="session">The session to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SaveAsync(PersistedSession session, CancellationToken cancellationToken);

    /// <summary>
    /// Removes any persisted session.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ClearAsync(CancellationToken cancellationToken);
}
