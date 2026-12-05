namespace SpotifyController.Core.Models;

/// <summary>
/// Current conditions at the configured location.
/// </summary>
/// <param name="Temperature">Air temperature, in the unit named by <paramref name="Unit"/>.</param>
/// <param name="WeatherCode">The WMO weather interpretation code (0 clear, 3 overcast, 61 rain, …).</param>
/// <param name="IsDay">Whether the sun is up, so the client can pick a sun or a moon.</param>
/// <param name="Unit">"F" or "C".</param>
public sealed record CurrentWeatherResponse(double Temperature, int WeatherCode, bool IsDay, string Unit);
