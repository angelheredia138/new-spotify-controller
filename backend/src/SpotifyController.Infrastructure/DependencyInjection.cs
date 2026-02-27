using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Infrastructure.Services;
using SpotifyController.Infrastructure.Session;

namespace SpotifyController.Infrastructure;

/// <summary>
/// Extension methods for registering infrastructure services in the DI container.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds infrastructure services (Spotify auth, session management) to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Bind Spotify configuration section to strongly-typed options.
        services.Configure<SpotifyOptions>(configuration.GetSection(SpotifyOptions.SectionName));

        // Register the in-memory session manager as a singleton (single-user app).
        services.AddSingleton<InMemorySessionManager>();
        services.AddSingleton<ISessionManager>(sp => sp.GetRequiredService<InMemorySessionManager>());

        // Register SpotifyAuthService as a typed HttpClient.
        services.AddHttpClient<ISpotifyAuthService, SpotifyAuthService>();

        return services;
    }
}
