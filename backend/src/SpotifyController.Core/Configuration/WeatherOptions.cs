using System.ComponentModel.DataAnnotations;

namespace SpotifyController.Core.Configuration;

/// <summary>
/// Where to read the current weather for, and how to report it.
/// <para>
/// Weather is off until both <see cref="Latitude"/> and <see cref="Longitude"/> are set.
/// The repository is public, so the location belongs in a gitignored
/// <c>appsettings.*.json</c> on the Pi, never in <c>appsettings.json</c>.
/// </para>
/// </summary>
public class WeatherOptions
{
    /// <summary>
    /// The configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "Weather";

    /// <summary>
    /// Latitude of the place to report, in decimal degrees.
    /// </summary>
    [Range(-90, 90)]
    public double? Latitude { get; set; }

    /// <summary>
    /// Longitude of the place to report, in decimal degrees.
    /// </summary>
    [Range(-180, 180)]
    public double? Longitude { get; set; }

    /// <summary>
    /// Report temperatures in Fahrenheit (true) or Celsius (false).
    /// </summary>
    public bool UseFahrenheit { get; set; } = true;

    /// <summary>
    /// How long a reading is reused before Open-Meteo is asked again. Open-Meteo updates
    /// current conditions every 15 minutes, so polling faster buys nothing.
    /// </summary>
    [Range(1, 120)]
    public int CacheMinutes { get; set; } = 10;

    /// <summary>
    /// Whether a location has been configured.
    /// </summary>
    public bool IsConfigured => Latitude.HasValue && Longitude.HasValue;
}
