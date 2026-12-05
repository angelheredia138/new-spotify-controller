using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// The hub's settings, kept on disk on the Pi.
/// </summary>
public interface IHubSettingsStore
{
    /// <summary>The current settings; the defaults when none were saved.</summary>
    HubSettings Get();

    /// <summary>
    /// Saves new settings, normalized first: an unknown theme id is kept only if it looks
    /// like one, unknown tiles are dropped, missing ones are added at the end (shown), and
    /// duplicates keep their first place.
    /// </summary>
    /// <returns>The settings as saved.</returns>
    HubSettings Save(HubSettings settings);
}
