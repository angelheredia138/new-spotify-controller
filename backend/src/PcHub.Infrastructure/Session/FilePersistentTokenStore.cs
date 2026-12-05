using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PcHub.Core.Configuration;
using PcHub.Core.Interfaces;
using PcHub.Core.Models;

namespace PcHub.Infrastructure.Session;

/// <summary>
/// Persists the session to a single file next to the binary, encrypted at rest with
/// ASP.NET Core Data Protection.
/// </summary>
public class FilePersistentTokenStore : IPersistentTokenStore, IDisposable
{
    /// <summary>
    /// Data Protection purpose string. Changing this invalidates every existing store file,
    /// which is why it still carries the project's original name.
    /// </summary>
    private const string ProtectorPurpose = "SpotifyController.SessionTokens.v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private readonly IDataProtector Protector;
    private readonly ILogger<FilePersistentTokenStore> Logger;
    private readonly string FilePath;
    private readonly SemaphoreSlim WriteLock = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="FilePersistentTokenStore"/> class.
    /// </summary>
    /// <param name="protectionProvider">The Data Protection provider.</param>
    /// <param name="options">The session options.</param>
    /// <param name="logger">The logger instance.</param>
    public FilePersistentTokenStore(
        IDataProtectionProvider protectionProvider,
        IOptions<SessionSettings> options,
        ILogger<FilePersistentTokenStore> logger)
    {
        Protector = protectionProvider.CreateProtector(ProtectorPurpose);
        Logger = logger;
        FilePath = SessionPaths.ResolveTokenStorePath(options.Value);
    }

    /// <inheritdoc />
    public async Task<PersistedSession?> LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var protectedPayload = await File.ReadAllTextAsync(FilePath, cancellationToken);
            var json = Protector.Unprotect(protectedPayload);
            return JsonSerializer.Deserialize<PersistedSession>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            // A store that cannot be read must never stop the application from starting.
            // Losing the session costs one login; failing to boot costs the whole appliance.
            Logger.LogWarning(
                ex,
                "Persisted session at {Path} could not be read — starting with no session",
                FilePath);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(PersistedSession session, CancellationToken cancellationToken)
    {
        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var payload = Protector.Protect(JsonSerializer.Serialize(session, JsonOptions));

            // Write to a temp file and move it into place, so an interrupted write leaves
            // the previous store intact rather than a half-written one.
            var tempPath = FilePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, payload, cancellationToken);
            RestrictPermissions(tempPath);
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken cancellationToken)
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
            Logger.LogWarning(ex, "Failed to delete persisted session at {Path}", FilePath);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Restricts the store file to the owning user. No-op on Windows, where the file
    /// inherits the profile directory's ACL.
    /// </summary>
    private void RestrictPermissions(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to restrict permissions on {Path}", path);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        WriteLock.Dispose();
        GC.SuppressFinalize(this);
    }
}
