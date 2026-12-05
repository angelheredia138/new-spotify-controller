namespace SpotifyController.Core.Exceptions;

/// <summary>
/// A contact photo change that can't be made; the message says why, for the screen.
/// </summary>
public sealed class ContactPhotoException(string message) : Exception(message);
