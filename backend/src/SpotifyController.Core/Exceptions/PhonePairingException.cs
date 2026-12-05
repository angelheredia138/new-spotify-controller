namespace SpotifyController.Core.Exceptions;

/// <summary>
/// Pairing a phone could not start; the message says why, for the screen.
/// </summary>
public sealed class PhonePairingException(string message) : Exception(message);
