using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Reads current conditions from Open-Meteo, which is free and needs no API key.
/// <para>
/// A reading is cached for <see cref="WeatherOptions.CacheMinutes"/>, so however many
/// screens poll, Open-Meteo sees at most one request per cache period.
/// </para>
/// </summary>
public sealed class OpenMeteoWeatherService : IWeatherService
{
    /// <summary>The Open-Meteo forecast endpoint.</summary>
    internal const string Endpoint = "https://api.open-meteo.com/v1/forecast";

    private const string CacheKey = "weather:current";

    private readonly HttpClient Http;
    private readonly IMemoryCache Cache;
    private readonly WeatherOptions Options;
    private readonly ILogger<OpenMeteoWeatherService> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenMeteoWeatherService"/> class.
    /// </summary>
    /// <param name="http">The HTTP client.</param>
    /// <param name="cache">The cache readings are kept in.</param>
    /// <param name="options">The weather options.</param>
    /// <param name="logger">The logger instance.</param>
    public OpenMeteoWeatherService(
        HttpClient http,
        IMemoryCache cache,
        IOptions<WeatherOptions> options,
        ILogger<OpenMeteoWeatherService> logger)
    {
        Http = http;
        Cache = cache;
        Options = options.Value;
        Logger = logger;
    }

    /// <inheritdoc />
    public bool IsConfigured => Options.IsConfigured;

    /// <inheritdoc />
    public async Task<CurrentWeatherResponse?> GetCurrentAsync(CancellationToken cancellationToken)
    {
        if (!Options.IsConfigured)
        {
            return null;
        }

        if (Cache.TryGetValue(CacheKey, out CurrentWeatherResponse? cached) && cached is not null)
        {
            return cached;
        }

        var reading = await FetchAsync(cancellationToken);
        Cache.Set(CacheKey, reading, TimeSpan.FromMinutes(Options.CacheMinutes));
        return reading;
    }

    /// <summary>
    /// Builds the request URL. Invariant culture, so a Pi set to a comma-decimal locale
    /// still sends "32.33" rather than "32,33".
    /// </summary>
    internal static string BuildUrl(WeatherOptions options) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Endpoint}?latitude={options.Latitude}&longitude={options.Longitude}" +
            $"&current=temperature_2m,weather_code,is_day" +
            $"&temperature_unit={(options.UseFahrenheit ? "fahrenheit" : "celsius")}");

    private async Task<CurrentWeatherResponse> FetchAsync(CancellationToken cancellationToken)
    {
        string body;
        try
        {
            using var response = await Http.GetAsync(BuildUrl(Options), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new WeatherUnavailableException(
                    $"Open-Meteo answered {(int)response.StatusCode}.");
            }

            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new WeatherUnavailableException("Open-Meteo could not be reached.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation.
            throw new WeatherUnavailableException("Open-Meteo did not answer in time.", ex);
        }

        var reading = Parse(body, Options.UseFahrenheit ? "F" : "C");
        Logger.LogDebug("Weather updated: {Temperature}{Unit}, code {Code}",
            reading.Temperature, reading.Unit, reading.WeatherCode);
        return reading;
    }

    /// <summary>
    /// Reads the <c>current</c> block of an Open-Meteo response.
    /// </summary>
    /// <exception cref="WeatherUnavailableException">The body is not the expected shape.</exception>
    internal static CurrentWeatherResponse Parse(string body, string unit)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var current = document.RootElement.GetProperty("current");

            return new CurrentWeatherResponse(
                Temperature: Math.Round(current.GetProperty("temperature_2m").GetDouble(), 1),
                WeatherCode: current.GetProperty("weather_code").GetInt32(),
                IsDay: current.GetProperty("is_day").GetInt32() == 1,
                Unit: unit);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new WeatherUnavailableException("Open-Meteo answered with an unexpected body.", ex);
        }
    }
}
