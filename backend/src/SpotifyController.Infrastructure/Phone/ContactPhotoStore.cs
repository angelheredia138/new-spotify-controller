using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// Contact photos from a folder on the Pi, named in its <c>contacts.json</c>.
/// <para>
/// Names are matched loosely: case, spacing, symbols and emoji are ignored, so a contact
/// saved as "kit ♡" matches whether the phone sends ♡, ♥ or ❤️. The manifest is reread
/// whenever it changes, so photos can be added without a restart.
/// </para>
/// </summary>
public sealed class ContactPhotoStore : IContactPhotoStore
{
    /// <summary>The manifest's file name inside the photo folder.</summary>
    public const string ManifestFileName = "contacts.json";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
    };

    private readonly string PhotoFolder;
    private readonly ILogger<ContactPhotoStore> Logger;
    private readonly object Gate = new();

    private DateTime LoadedManifestWriteTime = DateTime.MinValue;
    private Dictionary<string, string> PhotosByName = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactPhotoStore"/> class.
    /// </summary>
    /// <param name="options">The phone options.</param>
    /// <param name="logger">The logger instance.</param>
    public ContactPhotoStore(IOptions<PhoneOptions> options, ILogger<ContactPhotoStore> logger)
    {
        var configured = options.Value.ContactPhotosDirectory;
        PhotoFolder = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(AppContext.BaseDirectory, configured);
        Logger = logger;
    }

    /// <inheritdoc />
    public string? FindPhoto(string contactName)
    {
        var key = NormalizeName(contactName);
        if (key.Length == 0)
        {
            return null;
        }

        return CurrentPhotos().TryGetValue(key, out var file) ? file : null;
    }

    /// <inheritdoc />
    public (string Path, string ContentType)? Resolve(string fileName)
    {
        // Only names the manifest lists, and only plain names inside the folder.
        if (!CurrentPhotos().ContainsValue(fileName) || Path.GetFileName(fileName) != fileName)
        {
            return null;
        }

        var path = Path.Combine(PhotoFolder, fileName);
        return File.Exists(path) && ContentTypes.TryGetValue(Path.GetExtension(path), out var type)
            ? (path, type)
            : null;
    }

    /// <summary>
    /// Reduces a name to what identifies it: letters and digits, lower-cased, with
    /// compatibility forms folded (so full-width or styled letters still match).
    /// </summary>
    internal static string NormalizeName(string name)
    {
        var folded = name.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(folded.Length);
        foreach (var rune in folded.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                builder.Append(Rune.ToLowerInvariant(rune).ToString());
            }
        }

        return builder.ToString();
    }

    private Dictionary<string, string> CurrentPhotos()
    {
        var manifest = Path.Combine(PhotoFolder, ManifestFileName);
        var writeTime = File.Exists(manifest) ? File.GetLastWriteTimeUtc(manifest) : DateTime.MinValue;

        lock (Gate)
        {
            if (writeTime != LoadedManifestWriteTime)
            {
                PhotosByName = writeTime == DateTime.MinValue ? new(StringComparer.Ordinal) : Load(manifest);
                LoadedManifestWriteTime = writeTime;
            }

            return PhotosByName;
        }
    }

    private Dictionary<string, string> Load(string manifest)
    {
        var photos = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(manifest)) ?? new();
            foreach (var (name, file) in entries)
            {
                var key = NormalizeName(name);
                if (key.Length > 0 && Path.GetFileName(file) == file && ContentTypes.ContainsKey(Path.GetExtension(file)))
                {
                    photos[key] = file;
                }
                else
                {
                    Logger.LogWarning("Ignored contact photo entry for file {File}", file);
                }
            }

            Logger.LogInformation("Loaded {Count} contact photo(s)", photos.Count);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not read {Manifest}", manifest);
        }

        return photos;
    }
}
