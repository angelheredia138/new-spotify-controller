using System.Text.Json;
using DiscordAgent.Configuration;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Audio;

/// <summary>
/// "Ignore" for a ringing call: silences Discord on the PC until the ring is over.
/// <para>
/// Discord gives third-party apps no way to decline or stop a ring: its local RPC can
/// join and leave calls and nothing else, and the one real decline is a REST call with
/// the user's own token, which is self-bot automation and against Discord's terms. So the
/// agent mutes the Discord process that plays its ringtone instead, the way Volume
/// Mixer's per-app mute does. Call voice comes from a different process, so this works
/// mid-call too. The caller still hears it ringing; the PC goes quiet.
/// </para>
/// <para>
/// Discord is unmuted as soon as anything means sound matters again: joining any call, a
/// new ring, the ignored call ending, the time Discord would have stopped ringing, the
/// Discord connection dropping, or the agent stopping. Only sessions the agent muted are
/// unmuted; one the user muted themselves stays muted. The muted keys are written to a
/// file first, so a crash mid-ring is undone at the next start.
/// </para>
/// </summary>
public sealed class RingSilencer
{
    private const string FileName = "silenced-sessions.json";

    private readonly object Gate = new();
    private readonly IDiscordAudioSessions Audio;
    private readonly ILogger<RingSilencer> Logger;
    private readonly string MarkerPath;

    private IReadOnlyList<string> MutedKeys = Array.Empty<string>();
    private string? SilencedChannelId;
    private DateTimeOffset SilencedUntil;

    /// <summary>
    /// Initializes a new instance of the <see cref="RingSilencer"/> class.
    /// </summary>
    /// <param name="audio">Discord's audio sessions.</param>
    /// <param name="storageOptions">Where the marker file lives.</param>
    /// <param name="logger">The logger instance.</param>
    public RingSilencer(IDiscordAudioSessions audio, IOptions<AgentStorageOptions> storageOptions, ILogger<RingSilencer> logger)
    {
        Audio = audio;
        Logger = logger;
        MarkerPath = Path.Combine(storageOptions.Value.ResolveDataDirectory(), FileName);
    }

    /// <summary>
    /// The channel whose ring is being silenced, or null.
    /// </summary>
    public string? SilencedChannel
    {
        get
        {
            lock (Gate)
            {
                return SilencedChannelId;
            }
        }
    }

    /// <summary>
    /// Silences Discord for a ring on <paramref name="channelId"/> until
    /// <paramref name="until"/>. Silencing again extends the time.
    /// </summary>
    /// <param name="channelId">The ignored call's channel.</param>
    /// <param name="until">When Discord would stop ringing on its own.</param>
    /// <param name="inCall">The user is in another call, whose audio must keep playing.</param>
    /// <returns>True if Discord is now silenced.</returns>
    public bool Silence(string channelId, DateTimeOffset until, bool inCall = false)
    {
        lock (Gate)
        {
            if (SilencedChannelId == null)
            {
                try
                {
                    MutedKeys = Audio.MuteRinging(spareCallAudio: inCall);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Could not mute Discord's audio");
                    return false;
                }

                WriteMarker(MutedKeys);
            }

            SilencedChannelId = channelId;
            SilencedUntil = until;
            Logger.LogInformation(
                "Silenced Discord ({Count} audio sessions) for the ignored call on {Channel} until {Until:HH:mm:ss}",
                MutedKeys.Count,
                channelId,
                until.ToLocalTime());
            return true;
        }
    }

    /// <summary>
    /// Unmutes Discord, if it is silenced.
    /// </summary>
    /// <param name="reason">Why, for the log.</param>
    public void Restore(string reason)
    {
        lock (Gate)
        {
            if (SilencedChannelId == null)
            {
                return;
            }

            var keys = MutedKeys;
            SilencedChannelId = null;
            MutedKeys = Array.Empty<string>();
            UnmuteAndClear(keys);
            Logger.LogInformation("Unmuted Discord: {Reason}", reason);
        }
    }

    /// <summary>
    /// Discord keeps ringing for a moment after the caller hangs up: the ringtone was
    /// measured stopping 1.1–1.6 s after the caller's voice state disappeared (live,
    /// 2026-11-27). Unmuting at once let that tail be heard.
    /// </summary>
    public static readonly TimeSpan RingTail = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The silenced call has ended: unmute Discord once its ringtone's tail has played
    /// out (<see cref="RingTail"/>), via <see cref="Tick"/>. Other calls are ignored.
    /// </summary>
    /// <param name="channelId">A call that just ended.</param>
    /// <param name="now">The current time.</param>
    public void RestoreSoonFor(string channelId, DateTimeOffset now)
    {
        lock (Gate)
        {
            if (SilencedChannelId == channelId && now + RingTail < SilencedUntil)
            {
                SilencedUntil = now + RingTail;
            }
        }
    }

    /// <summary>
    /// Unmutes Discord once the silenced ring would have stopped on its own.
    /// </summary>
    /// <param name="now">The current time.</param>
    public void Tick(DateTimeOffset now)
    {
        lock (Gate)
        {
            if (SilencedChannelId != null && now >= SilencedUntil)
            {
                Restore("the ring is over");
            }
        }
    }

    /// <summary>
    /// Undoes a mute left behind by an agent that stopped mid-ring.
    /// </summary>
    public void RestoreLeftovers()
    {
        lock (Gate)
        {
            IReadOnlyList<string>? keys;
            try
            {
                if (!File.Exists(MarkerPath))
                {
                    return;
                }

                keys = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(MarkerPath));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                Logger.LogWarning(ex, "Could not read {Path}", MarkerPath);
                keys = null;
            }

            UnmuteAndClear(keys ?? Array.Empty<string>());
            Logger.LogInformation("Unmuted Discord sessions left muted by a previous run");
        }
    }

    private void UnmuteAndClear(IReadOnlyList<string> keys)
    {
        try
        {
            Audio.Unmute(keys);
        }
        catch (Exception ex)
        {
            // Leave the marker so the next start tries again.
            Logger.LogWarning(ex, "Could not unmute Discord's audio");
            return;
        }

        try
        {
            File.Delete(MarkerPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not delete {Path}", MarkerPath);
        }
    }

    private void WriteMarker(IReadOnlyList<string> keys)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, JsonSerializer.Serialize(keys));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not write {Path}; a crash now would leave Discord muted", MarkerPath);
        }
    }
}
