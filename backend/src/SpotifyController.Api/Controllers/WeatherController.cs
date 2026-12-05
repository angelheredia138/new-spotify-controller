using Microsoft.AspNetCore.Mvc;
using SpotifyController.Api.Models;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Current weather for the home screen.
/// <para>
/// Not gated on a Spotify session: it returns a temperature and a condition code, never
/// the configured location, so there is nothing on it worth protecting.
/// </para>
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class WeatherController : ControllerBase
{
    private readonly IWeatherService WeatherService;
    private readonly ILogger<WeatherController> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WeatherController"/> class.
    /// </summary>
    /// <param name="weatherService">The weather service.</param>
    /// <param name="logger">The logger instance.</param>
    public WeatherController(IWeatherService weatherService, ILogger<WeatherController> logger)
    {
        WeatherService = weatherService;
        Logger = logger;
    }

    /// <summary>
    /// Returns the current conditions.
    /// </summary>
    /// <returns>
    /// 200 with the reading; 204 when no location is configured; 503 when the provider
    /// failed.
    /// </returns>
    [HttpGet]
    [ProducesResponseType(typeof(CurrentWeatherResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCurrent(CancellationToken cancellationToken)
    {
        if (!WeatherService.IsConfigured)
        {
            return NoContent();
        }

        try
        {
            var reading = await WeatherService.GetCurrentAsync(cancellationToken);
            return reading is null ? NoContent() : Ok(reading);
        }
        catch (WeatherUnavailableException ex)
        {
            Logger.LogWarning(ex, "Weather is unavailable");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new ApiErrorResponse { Error = "Weather is unavailable right now." });
        }
    }
}
