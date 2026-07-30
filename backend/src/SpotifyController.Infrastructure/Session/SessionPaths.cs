using SpotifyController.Core.Configuration;

namespace SpotifyController.Infrastructure.Session;

/// <summary>
/// Resolves the on-disk locations used for durable session storage.
/// </summary>
public static class SessionPaths
{
    /// <summary>
    /// Sub-directory of the data directory holding the Data Protection key ring.
    /// </summary>
    private const string KeyRingDirectoryName = "keys";

    /// <summary>
    /// Resolves the data directory, treating a relative path as relative to the
    /// application's base directory so the default lands next to the binary.
    /// </summary>
    /// <param name="options">The session options.</param>
    /// <returns>An absolute path to the data directory.</returns>
    public static string ResolveDataDirectory(SessionSettings options)
    {
        return Path.IsPathRooted(options.DataDirectory)
            ? options.DataDirectory
            : Path.Combine(AppContext.BaseDirectory, options.DataDirectory);
    }

    /// <summary>
    /// Resolves the absolute path of the encrypted token store file.
    /// </summary>
    /// <param name="options">The session options.</param>
    /// <returns>An absolute path to the token store file.</returns>
    public static string ResolveTokenStorePath(SessionSettings options)
    {
        return Path.Combine(ResolveDataDirectory(options), options.TokenStoreFileName);
    }

    /// <summary>
    /// Resolves the absolute path of the Data Protection key ring directory.
    /// <para>
    /// This must be persisted alongside the token store. Without a stable key ring the
    /// store cannot be decrypted after a restart, which would defeat the point of
    /// writing it in the first place.
    /// </para>
    /// </summary>
    /// <param name="options">The session options.</param>
    /// <returns>An absolute path to the key ring directory.</returns>
    public static string ResolveKeyRingDirectory(SessionSettings options)
    {
        return Path.Combine(ResolveDataDirectory(options), KeyRingDirectoryName);
    }

    /// <summary>
    /// Creates a directory restricted to the owning user.
    /// <para>
    /// The Data Protection key ring is written unencrypted (there is no DPAPI equivalent
    /// on the target device), so filesystem permissions are what protect it. No-op on
    /// Windows, where the directory inherits the profile's ACL.
    /// </para>
    /// </summary>
    /// <param name="path">The directory to create.</param>
    /// <returns>The created directory.</returns>
    public static DirectoryInfo CreateRestrictedDirectory(string path)
    {
        var directory = Directory.CreateDirectory(path);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return directory;
    }
}
