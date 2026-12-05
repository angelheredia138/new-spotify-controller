using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Contact photos for phone notifications. The phone's notification protocol carries
/// only text, so photos are kept on the Pi and matched to senders by name.
/// </summary>
public interface IContactPhotoStore
{
    /// <summary>
    /// Finds the photo for a sender.
    /// </summary>
    /// <param name="contactName">The notification's title, e.g. "kit ♡".</param>
    /// <returns>The photo's file name, or null when there is none.</returns>
    string? FindPhoto(string contactName);

    /// <summary>
    /// Resolves a photo file name to a path on disk. Only files the store itself hands
    /// out by <see cref="FindPhoto"/> resolve, so a crafted name cannot reach any other file.
    /// </summary>
    /// <returns>The full path and content type, or null.</returns>
    (string Path, string ContentType)? Resolve(string fileName);

    /// <summary>Every contact photo, in the manifest's order.</summary>
    IReadOnlyList<ContactPhoto> List();

    /// <summary>
    /// Saves a photo for a name. A contact whose name matches (loosely, as senders do)
    /// gets the new photo and the new spelling; otherwise one is added.
    /// </summary>
    /// <param name="name">The contact's name as the phone shows it.</param>
    /// <param name="image">A PNG, JPEG or WebP picture.</param>
    /// <returns>The saved contact.</returns>
    /// <exception cref="Exceptions.ContactPhotoException">A bad name or picture.</exception>
    ContactPhoto Add(string name, byte[] image);

    /// <summary>Renames a contact, keeping its photo.</summary>
    /// <param name="name">The contact's current name, exactly as listed.</param>
    /// <param name="newName">The new name.</param>
    /// <returns>False when no contact has that name.</returns>
    /// <exception cref="Exceptions.ContactPhotoException">A bad name, or one another contact has.</exception>
    bool Rename(string name, string newName);

    /// <summary>Removes a contact and deletes its photo.</summary>
    /// <param name="name">The contact's name, exactly as listed.</param>
    /// <returns>False when no contact has that name.</returns>
    bool Remove(string name);
}
