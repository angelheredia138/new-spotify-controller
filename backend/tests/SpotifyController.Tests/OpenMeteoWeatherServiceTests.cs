using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers the Open-Meteo client: off until configured, parsing, caching, and every way
/// the provider can fail turning into one exception the controller maps to a 503.
/// </summary>
public class OpenMeteoWeatherServiceTests
{
    private const string CurrentPayload = """
    {
      "latitude": 32.33, "longitude": -110.98,
      "current_units": { "temperature_2m": "°F" },
      "current": { "time": "2026-12-04T17:15", "interval": 900, "temperature_2m": 64.34, "weather_code": 3, "is_day": 0 }
    }
    """;

    private static WeatherOptions Configured() => new()
    {
        Latitude = 32.33,
        Longitude = -110.98,
        UseFahrenheit = true,
        CacheMinutes = 10,
    };

    private static OpenMeteoWeatherService CreateService(StubHttpMessageHandler handler, WeatherOptions options)
    {
        return new OpenMeteoWeatherService(
            handler.CreateClient(),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(options),
            NullLogger<OpenMeteoWeatherService>.Instance);
    }

    [Fact]
    public async Task ReturnsNullWithoutCallingOutWhenNoLocationIsConfigured()
    {
        using var handler = new StubHttpMessageHandler();
        var service = CreateService(handler, new WeatherOptions { Latitude = 32.33 });

        Assert.False(service.IsConfigured);
        Assert.Null(await service.GetCurrentAsync(CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task MapsTheCurrentBlock()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(CurrentPayload);

        var reading = await CreateService(handler, Configured()).GetCurrentAsync(CancellationToken.None);

        Assert.NotNull(reading);
        Assert.Equal(64.3, reading!.Temperature);
        Assert.Equal(3, reading.WeatherCode);
        Assert.False(reading.IsDay);
        Assert.Equal("F", reading.Unit);
    }

    [Fact]
    public async Task AsksForTheConfiguredPlaceAndUnit()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(CurrentPayload);

        await CreateService(handler, Configured()).GetCurrentAsync(CancellationToken.None);

        var url = Assert.Single(handler.Requests).RequestUri!.ToString();
        Assert.Contains("latitude=32.33", url);
        Assert.Contains("longitude=-110.98", url);
        Assert.Contains("temperature_unit=fahrenheit", url);
        Assert.Contains("current=temperature_2m,weather_code,is_day", url);
    }

    [Fact]
    public void BuildsTheUrlWithInvariantDecimalsWhateverTheLocale()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var url = OpenMeteoWeatherService.BuildUrl(Configured());
            Assert.Contains("latitude=32.33", url);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task ReusesAReadingWithinTheCachePeriod()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(CurrentPayload);
        var service = CreateService(handler, Configured());

        await service.GetCurrentAsync(CancellationToken.None);
        var second = await service.GetCurrentAsync(CancellationToken.None);

        Assert.NotNull(second);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AnErrorStatusIsUnavailable()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.BadGateway);

        await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => CreateService(handler, Configured()).GetCurrentAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ANetworkFailureIsUnavailable()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueNetworkFailure();

        await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => CreateService(handler, Configured()).GetCurrentAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{ "current": { "temperature_2m": "warm", "weather_code": 1, "is_day": 1 } }""")]
    public async Task AnUnexpectedBodyIsUnavailable(string body)
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(body);

        await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => CreateService(handler, Configured()).GetCurrentAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AFailureIsNotCached()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.ServiceUnavailable).EnqueueJson(CurrentPayload);
        var service = CreateService(handler, Configured());

        await Assert.ThrowsAsync<WeatherUnavailableException>(
            () => service.GetCurrentAsync(CancellationToken.None));
        var reading = await service.GetCurrentAsync(CancellationToken.None);

        Assert.NotNull(reading);
        Assert.Equal(2, handler.Requests.Count);
    }
}
