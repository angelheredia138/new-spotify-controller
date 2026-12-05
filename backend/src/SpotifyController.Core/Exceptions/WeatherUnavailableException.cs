namespace SpotifyController.Core.Exceptions;

/// <summary>
/// The weather provider could not be reached, or answered with something unusable.
/// Weather is decorative, so this is reported as a 503 and the dashboard hides the reading.
/// </summary>
public class WeatherUnavailableException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WeatherUnavailableException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public WeatherUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
