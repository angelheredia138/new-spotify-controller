using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// Contact photos from a folder on the Pi, named in its <c>contacts.json</c>.
/// <para>
/// Names are matched loosely: case, spacing, symbols and emoji are ignored, so a contact
/// saved as "kit ♡" matches whether the phone sends ♡, ♥ or ❤️. The manifest is reread
/// whenever it changes, so photos can be added by hand without a restart; the settings
/// screen adds, renames and removes them through this store.
/// </para>
/// </summary>
public sealed class ContactPhotoStore : IContactPhotoStore
{
    /// <summary>The manifest's file name inside the photo folder.</summary>
    public const string ManifestFileName = "contacts.json";

    /// <summary>The longest contact name accepted.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The largest photo accepted, in bytes.</summary>
    public const int MaxPhotoBytes = 3 * 1024 * 1024;

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
    };

    /// <summary>Keeps names like "kit ♡" readable in the manifest for hand edits.</summary>
    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string PhotoFolder;
    private readonly ILogger<ContactPhotoStore> Logger;
    private readonly object Gate = new();

    private DateTime LoadedManifestWriteTime = DateTime.MinValue;
    private List<ContactPhoto> Entries = [];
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

        lock (Gate)
        {
            Refresh();
            return PhotosByName.TryGetValue(key, out var file) ? file : null;
        }
    }

    /// <inheritdoc />
    public (string Path, string ContentType)? Resolve(string fileName)
    {
        // Only names the manifest lists, and only plain names inside the folder.
        bool listed;
        lock (Gate)
        {
            Refresh();
            listed = PhotosByName.ContainsValue(fileName);
        }

        if (!listed || Path.GetFileName(fileName) != fileName)
        {
            return null;
        }

        var path = Path.Combine(PhotoFolder, fileName);
        return File.Exists(path) && ContentTypes.TryGetValue(Path.GetExtension(path), out var type)
            ? (path, type)
            : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<ContactPhoto> List()
    {
        lock (Gate)
        {
            Refresh();
            return Entries.ToArray();
        }
    }

    /// <inheritdoc />
    public ContactPhoto Add(string name, byte[] image)
    {
        var cleanName = ValidName(name);
        var extension = ImageExtension(image)
            ?? throw new ContactPhotoException("That file isn't a PNG, JPEG or WebP picture.");
        if (image.Length > MaxPhotoBytes)
        {
            throw new ContactPhotoException("That picture is too big.");
        }

        lock (Gate)
        {
            Refresh();
            Directory.CreateDirectory(PhotoFolder);

            // A fresh file name every time, so a replaced photo never shows from a cache.
            var fileName = $"contact-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}{extension}";
            File.WriteAllBytes(Path.Combine(PhotoFolder, fileName), image);

            var key = NormalizeName(cleanName);
            var replaced = Entries.FindIndex(e => NormalizeName(e.Name) == key);
            var photo = new ContactPhoto { Name = cleanName, FileName = fileName };
            var entries = Entries.ToList();
            string? oldFile = null;
            if (replaced >= 0)
            {
                oldFile = entries[replaced].FileName;
                entries[replaced] = photo;
            }
            else
            {
                entries.Add(photo);
            }

            WriteManifest(entries);
            if (oldFile is not null)
            {
                DeleteIfUnused(oldFile);
            }

            Logger.LogInformation("Saved a contact photo ({File})", fileName);
            return photo;
        }
    }

    /// <inheritdoc />
    public bool Rename(string name, string newName)
    {
        var cleanName = ValidName(newName);
        lock (Gate)
        {
            Refresh();
            var index = Entries.FindIndex(e => e.Name == name);
            if (index < 0)
            {
                return false;
            }

            var key = NormalizeName(cleanName);
            if (Entries.Where((e, i) => i != index).Any(e => NormalizeName(e.Name) == key))
            {
                throw new ContactPhotoException("Another contact already has that name.");
            }

            var entries = Entries.ToList();
            entries[index] = entries[index] with { Name = cleanName };
            WriteManifest(entries);
            return true;
        }
    }

    /// <inheritdoc />
    public bool Remove(string name)
    {
        lock (Gate)
        {
            Refresh();
            var index = Entries.FindIndex(e => e.Name == name);
            if (index < 0)
            {
                return false;
            }

            var entries = Entries.ToList();
            var file = entries[index].FileName;
            entries.RemoveAt(index);
            WriteManifest(entries);
            DeleteIfUnused(file);
            return true;
        }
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

    /// <summary>
    /// The file extension for a picture, read from its first bytes rather than trusted
    /// from a name; null for anything that isn't a PNG, JPEG or WebP.
    /// </summary>
    internal static string? ImageExtension(ReadOnlySpan<byte> image)
    {
        if (image.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ".png";
        }

        if (image.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
        {
            return ".jpg";
        }

        if (image.Length >= 12 && image[..4].SequenceEqual("RIFF"u8) && image[8..12].SequenceEqual("WEBP"u8))
        {
            return ".webp";
        }

        return null;
    }

    private static string ValidName(string name)
    {
        var trimmed = (name ?? "").Trim();
        if (NormalizeName(trimmed).Length == 0)
        {
            throw new ContactPhotoException("The name needs at least one letter or digit.");
        }

        if (trimmed.Length > MaxNameLength)
        {
            throw new ContactPhotoException($"Names can be at most {MaxNameLength} characters.");
        }

        return trimmed;
    }

    /// <summary>Rereads the manifest if it changed on disk. Call under <see cref="Gate"/>.</summary>
    private void Refresh()
    {
        var manifest = Path.Combine(PhotoFolder, ManifestFileName);
        var writeTime = File.Exists(manifest) ? File.GetLastWriteTimeUtc(manifest) : DateTime.MinValue;
        if (writeTime == LoadedManifestWriteTime)
        {
            return;
        }

        Use(writeTime == DateTime.MinValue ? [] : Load(manifest));
        LoadedManifestWriteTime = writeTime;
    }

    private void Use(List<ContactPhoto> entries)
    {
        Entries = entries;
        PhotosByName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            PhotosByName[NormalizeName(entry.Name)] = entry.FileName;
        }
    }

    private List<ContactPhoto> Load(string manifest)
    {
        var entries = new List<ContactPhoto>();
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(manifest)) ?? new();
            foreach (var (name, file) in raw)
            {
                if (NormalizeName(name).Length > 0 && Path.GetFileName(file) == file && ContentTypes.ContainsKey(Path.GetExtension(file)))
                {
                    entries.Add(new ContactPhoto { Name = name, FileName = file });
                }
                else
                {
                    Logger.LogWarning("Ignored contact photo entry for file {File}", file);
                }
            }

            Logger.LogInformation("Loaded {Count} contact photo(s)", entries.Count);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not read {Manifest}", manifest);
        }

        return entries;
    }

    /// <summary>Writes the manifest (beside, then moved over) and adopts it. Call under <see cref="Gate"/>.</summary>
    private void WriteManifest(List<ContactPhoto> entries)
    {
        Directory.CreateDirectory(PhotoFolder);
        var manifest = Path.Combine(PhotoFolder, ManifestFileName);
        var map = new Dictionary<string, string>();
        foreach (var entry in entries)
        {
            map[entry.Name] = entry.FileName;
        }

        var temp = manifest + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(map, ManifestJson));
        File.Move(temp, manifest, overwrite: true);

        Use(entries);
        LoadedManifestWriteTime = File.GetLastWriteTimeUtc(manifest);
    }

    /// <summary>Deletes a photo file nothing lists any more. Call under <see cref="Gate"/>.</summary>
    private void DeleteIfUnused(string fileName)
    {
        if (Path.GetFileName(fileName) != fileName || Entries.Any(e => e.FileName == fileName))
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(PhotoFolder, fileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not delete the old contact photo {File}", fileName);
        }
    }
}
