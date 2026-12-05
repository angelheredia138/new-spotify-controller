namespace DiscordAgent.Pc;

/// <summary>
/// Which media session the hub shows, and what to call its app.
/// </summary>
public static class MediaModel
{
    /// <summary>
    /// Firefox registers under a hash of its install path rather than a name; this is the
    /// one for the default install location.
    /// </summary>
    private const string FirefoxDefaultId = "308046B0AF4A39CB";

    private static readonly Dictionary<string, string> KnownApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Chrome",
        ["msedge"] = "Edge",
        ["firefox"] = "Firefox",
        [FirefoxDefaultId] = "Firefox",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
        ["spotify"] = "Spotify",
        ["vlc"] = "VLC",
        ["Microsoft.ZuneMusic"] = "Media Player",
        ["Microsoft.ZuneVideo"] = "Films & TV"
    };

    /// <summary>
    /// Picks the session to show: the one Windows' media keys control if it's playing,
    /// otherwise the first that is playing, otherwise the paused current one.
    /// </summary>
    /// <typeparam name="T">The session type.</typeparam>
    /// <param name="sessions">Every session.</param>
    /// <param name="current">The session Windows considers current, if any.</param>
    /// <param name="isPlaying">Whether a session is playing.</param>
    /// <returns>The session, or null to show nothing.</returns>
    public static T? Choose<T>(IReadOnlyList<T> sessions, T? current, Func<T, bool> isPlaying)
        where T : class
    {
        if (current != null && isPlaying(current))
        {
            return current;
        }

        return sessions.FirstOrDefault(isPlaying) ?? current;
    }

    /// <summary>
    /// Whether an app ID is Spotify's, whether installed from spotify.com or the Store.
    /// </summary>
    /// <param name="appUserModelId">The session's app ID.</param>
    /// <returns>True for Spotify.</returns>
    public static bool IsSpotify(string? appUserModelId) =>
        appUserModelId != null && appUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A readable name from an app ID, when Windows can't supply one.
    /// </summary>
    /// <param name="appUserModelId">For example <c>chrome.exe</c>, <c>Chrome</c>, or
    /// <c>SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify</c>.</param>
    /// <returns>For example "Chrome" or "Spotify".</returns>
    public static string AppNameFromId(string? appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId))
        {
            return "Media";
        }

        var id = appUserModelId.Trim();

        // A Store app: "Publisher.Name_hash!App". The package name says more than "App".
        var bang = id.IndexOf('!');
        if (bang > 0)
        {
            var package = id[..bang];
            var underscore = package.IndexOf('_');
            var packageName = underscore > 0 ? package[..underscore] : package;
            if (KnownApps.TryGetValue(packageName, out var knownPackage))
            {
                return knownPackage;
            }

            return LastSegment(packageName);
        }

        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            id = id[..^4];
        }

        // A path ("C:\…\vlc.exe") or a dotted ID ("Chrome.ABC123"): the file or first part.
        id = Path.GetFileName(id);
        var known = KnownApps.Keys.FirstOrDefault(k => id.StartsWith(k, StringComparison.OrdinalIgnoreCase));
        if (known != null)
        {
            return KnownApps[known];
        }

        return id.Length == 0 ? "Media" : char.ToUpperInvariant(id[0]) + id[1..];
    }

    private static string LastSegment(string dotted)
    {
        var dot = dotted.LastIndexOf('.');
        var last = dot >= 0 && dot < dotted.Length - 1 ? dotted[(dot + 1)..] : dotted;

        // "SpotifyMusic" → "Spotify Music".
        var spaced = System.Text.RegularExpressions.Regex.Replace(last, "(?<=[a-z])(?=[A-Z])", " ");
        return spaced.Length == 0 ? "Media" : spaced;
    }
}
