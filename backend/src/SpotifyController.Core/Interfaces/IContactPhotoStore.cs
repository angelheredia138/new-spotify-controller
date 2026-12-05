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
}
