using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Reads the current weather for the configured location.
/// </summary>
public interface IWeatherService
{
    /// <summary>
    /// Whether a location is configured. When false, there is no weather to show.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Returns the current conditions, from cache when a recent reading exists.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The current conditions, or null when no location is configured.</returns>
    /// <exception cref="Exceptions.WeatherUnavailableException">The provider failed.</exception>
    Task<CurrentWeatherResponse?> GetCurrentAsync(CancellationToken cancellationToken);
}
