using System.Text.Json;
using PcHubAgent.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PcHubAgent.Auth;

/// <summary>
/// A Discord OAuth2 grant.
/// </summary>
/// <param name="AccessToken">The access token passed to <c>AUTHENTICATE</c>.</param>
/// <param name="RefreshToken">The refresh token.</param>
/// <param name="ExpiresAt">When the access token expires.</param>
/// <param name="Scope">The space-separated scopes Discord granted.</param>
public sealed record StoredToken(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, string Scope);

/// <summary>
/// Persists the Discord grant to <c>token.dat</c>, encrypted at rest with Data Protection
/// (DPAPI-protected keys, so only this Windows user can decrypt it).
/// <para>
/// Mirrors the Pi's <c>FilePersistentTokenStore</c>: write to a temp file and move it
/// into place, and treat an unreadable store as "no token" rather than a crash.
/// </para>
/// </summary>
public class TokenStore
{
    // The agent's original name, kept: changing it would make the stored grant unreadable.
    private const string ProtectorPurpose = "DiscordAgent.Token.v1";
    private const string FileName = "token.dat";

    private readonly IDataProtector Protector;
    private readonly ILogger<TokenStore> Logger;
    private readonly string FilePath;
    private readonly SemaphoreSlim WriteLock = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="TokenStore"/> class.
    /// </summary>
    /// <param name="protectionProvider">The Data Protection provider.</param>
    /// <param name="storageOptions">The storage options.</param>
    /// <param name="logger">The logger instance.</param>
    public TokenStore(
        IDataProtectionProvider protectionProvider,
        IOptions<AgentStorageOptions> storageOptions,
        ILogger<TokenStore> logger)
    {
        Protector = protectionProvider.CreateProtector(ProtectorPurpose);
        Logger = logger;
        FilePath = Path.Combine(storageOptions.Value.ResolveDataDirectory(), FileName);
    }

    /// <summary>
    /// When the store was last written, or null if it does not exist. Lets the worker
    /// notice that <c>--authorize</c> has run in another process.
    /// </summary>
    public virtual DateTime? LastWriteTimeUtc => File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : null;

    /// <summary>
    /// Loads the stored grant.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The grant, or null if there is none or it cannot be read.</returns>
    public virtual async Task<StoredToken?> LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var payload = await File.ReadAllTextAsync(FilePath, cancellationToken);
            return JsonSerializer.Deserialize<StoredToken>(Protector.Unprotect(payload));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Stored Discord token at {Path} could not be read — re-authorization required", FilePath);
            return null;
        }
    }

    /// <summary>
    /// Saves the grant.
    /// </summary>
    /// <param name="token">The grant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the grant is on disk.</returns>
    public virtual async Task SaveAsync(StoredToken token, CancellationToken cancellationToken)
    {
        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tempPath = FilePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, Protector.Protect(JsonSerializer.Serialize(token)), cancellationToken);
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    /// <summary>
    /// Deletes the grant, for when Discord has rejected it permanently.
    /// </summary>
    public virtual void Clear()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to delete stored Discord token at {Path}", FilePath);
        }
    }
}
