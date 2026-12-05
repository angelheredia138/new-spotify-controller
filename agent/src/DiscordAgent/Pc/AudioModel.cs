using DiscordAgent.Configuration;
using DiscordAgent.Models;

namespace DiscordAgent.Pc;

/// <summary>
/// One active output as Windows reports it.
/// </summary>
/// <param name="Id">The endpoint ID.</param>
/// <param name="Name">The friendly name.</param>
public sealed record RawAudioOutput(string Id, string Name);

/// <summary>
/// One audio session on the default output as Windows reports it.
/// </summary>
/// <param name="Key">Which app it belongs to: <see cref="AudioSessions.SystemKey"/> or the process name, lower case.</param>
/// <param name="Name">The app's name.</param>
/// <param name="Volume">0–1.</param>
/// <param name="Muted">Whether it is muted.</param>
/// <param name="IsActive">Whether it is making sound.</param>
public sealed record RawAudioSession(string Key, string Name, float Volume, bool Muted, bool IsActive);

/// <summary>
/// Turns Windows' list of outputs into the hub's: labelled, and in a stable order.
/// </summary>
public static class AudioOutputs
{
    /// <summary>
    /// Labels and orders the outputs.
    /// </summary>
    /// <param name="devices">Active outputs.</param>
    /// <param name="defaultId">The default output's ID, if there is one.</param>
    /// <param name="labels">The configured labels.</param>
    /// <returns>The labelled outputs in configured order, then the rest by name.</returns>
    public static IReadOnlyList<AudioOutputDto> Build(
        IReadOnlyList<RawAudioOutput> devices,
        string? defaultId,
        IReadOnlyList<AudioOutputLabel> labels)
    {
        var labelled = new List<AudioOutputDto>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var label in labels)
        {
            if (string.IsNullOrWhiteSpace(label.Label) || string.IsNullOrWhiteSpace(label.Match))
            {
                continue;
            }

            var device = devices.FirstOrDefault(d =>
                !taken.Contains(d.Id) && d.Name.Contains(label.Match.Trim(), StringComparison.OrdinalIgnoreCase));
            if (device == null)
            {
                continue;
            }

            taken.Add(device.Id);
            labelled.Add(ToDto(device, label.Label.Trim(), defaultId));
        }

        var rest = devices
            .Where(d => !taken.Contains(d.Id))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(d => ToDto(d, null, defaultId));

        return labelled.Concat(rest).ToList();
    }

    /// <summary>
    /// Converts a 0–1 scalar volume to a whole percentage.
    /// </summary>
    /// <param name="scalar">The volume, 0–1.</param>
    /// <returns>0–100.</returns>
    public static int ToPercent(float scalar) =>
        Math.Clamp((int)MathF.Round(scalar * 100f, MidpointRounding.AwayFromZero), 0, 100);

    private static AudioOutputDto ToDto(RawAudioOutput device, string? label, string? defaultId) =>
        new(device.Id, device.Name, label, string.Equals(device.Id, defaultId, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Groups audio sessions into one mixer row per app. Browsers and games often open
/// several sessions; the Windows mixer shows them as one app, and so does the hub.
/// </summary>
public static class AudioSessions
{
    /// <summary>The key of Windows' own sounds.</summary>
    public const string SystemKey = "system";

    /// <summary>
    /// The grouping key for a session.
    /// </summary>
    /// <param name="isSystemSounds">Whether it is the system sounds session.</param>
    /// <param name="processName">The owning process's name, without ".exe".</param>
    /// <returns>The key, or null when the session can't be attributed.</returns>
    public static string? KeyFor(bool isSystemSounds, string? processName)
    {
        if (isSystemSounds)
        {
            return SystemKey;
        }

        return string.IsNullOrWhiteSpace(processName) ? null : processName.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Groups sessions by app.
    /// </summary>
    /// <param name="sessions">The sessions.</param>
    /// <returns>One row per app: those making sound first, then by name.</returns>
    public static IReadOnlyList<AudioSessionDto> Group(IEnumerable<RawAudioSession> sessions)
    {
        return sessions
            .GroupBy(s => s.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                // The loudest member stands for the group, so a silent helper session
                // doesn't make a playing app look muted.
                var lead = g.OrderByDescending(s => s.IsActive).ThenByDescending(s => s.Volume).First();
                return new AudioSessionDto(
                    g.Key,
                    lead.Name,
                    AudioOutputs.ToPercent(lead.Volume),
                    g.All(s => s.Muted),
                    g.Any(s => s.IsActive));
            })
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
