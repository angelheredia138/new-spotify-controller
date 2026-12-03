using System.Text.Json;
using DiscordAgent.Configuration;
using Microsoft.Extensions.Options;

namespace DiscordAgent.State;

/// <summary>
/// The DM and group channels the user has had calls in or been messaged from, most
/// recent first, kept across restarts in <c>known-call-channels.json</c>. Each is
/// watched for calls starting and, with <c>messages.read</c>, for new messages.
/// <para>
/// They exist for a second way to see a ring. <c>NOTIFICATION_CREATE</c> mirrors Discord's
/// desktop notifications, and Discord shows none while its window is focused, so a call
/// that starts then raises no event at all. Someone joining voice in one of these
/// channels does raise <c>VOICE_STATE_CREATE</c>, focused or not, as long as the agent
/// subscribed to it beforehand. Hence the list: the agent cannot enumerate DMs, so it
/// only knows the channels it has seen a call in.
/// </para>
/// </summary>
public class KnownCallChannels
{
    /// <summary>How many channels are remembered (and so watched); the oldest is dropped.</summary>
    public const int MaxChannels = 20;

    private const string FileName = "known-call-channels.json";

    private readonly object Gate = new();
    private readonly string? FilePath;
    private readonly ILogger<KnownCallChannels> Logger;
    private readonly List<string> Channels = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="KnownCallChannels"/> class.
    /// </summary>
    /// <param name="storageOptions">Where to keep the list.</param>
    /// <param name="logger">The logger instance.</param>
    public KnownCallChannels(IOptions<AgentStorageOptions> storageOptions, ILogger<KnownCallChannels> logger)
        : this(Path.Combine(storageOptions.Value.ResolveDataDirectory(), FileName), logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="KnownCallChannels"/> class.
    /// </summary>
    /// <param name="filePath">The file to keep the list in; null keeps it in memory only.</param>
    /// <param name="logger">The logger instance.</param>
    public KnownCallChannels(string? filePath, ILogger<KnownCallChannels> logger)
    {
        FilePath = filePath;
        Logger = logger;
        Load();
    }

    /// <summary>
    /// The remembered channels, most recent first.
    /// </summary>
    public IReadOnlyList<string> All
    {
        get
        {
            lock (Gate)
            {
                return Channels.ToList();
            }
        }
    }

    /// <summary>
    /// Whether a channel is remembered.
    /// </summary>
    /// <param name="channelId">The channel.</param>
    /// <returns>True if it is.</returns>
    public bool Contains(string channelId)
    {
        lock (Gate)
        {
            return Channels.Contains(channelId, StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Remembers a channel a call happened in, moving it to the front.
    /// </summary>
    /// <param name="channelId">The channel.</param>
    /// <returns>True if it was not remembered before.</returns>
    public bool Remember(string channelId)
    {
        lock (Gate)
        {
            if (Channels.Count > 0 && Channels[0] == channelId)
            {
                return false;
            }

            var isNew = Channels.RemoveAll(c => c == channelId) == 0;
            Channels.Insert(0, channelId);
            if (Channels.Count > MaxChannels)
            {
                Channels.RemoveRange(MaxChannels, Channels.Count - MaxChannels);
            }

            SaveLocked();
            return isNew;
        }
    }

    /// <summary>
    /// Forgets a channel, for one Discord will not let the agent watch.
    /// </summary>
    /// <param name="channelId">The channel.</param>
    public void Forget(string channelId)
    {
        lock (Gate)
        {
            if (Channels.RemoveAll(c => c == channelId) > 0)
            {
                SaveLocked();
            }
        }
    }

    private void Load()
    {
        if (FilePath == null || !File.Exists(FilePath))
        {
            return;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new List<string>();
            Channels.AddRange(stored
                .Where(c => !string.IsNullOrEmpty(c) && c.Length <= 20 && c.All(char.IsAsciiDigit))
                .Distinct(StringComparer.Ordinal)
                .Take(MaxChannels));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Losing the list only means relearning it from the next calls.
            Logger.LogWarning("Could not read {File}: {Message}", FilePath, ex.Message);
        }
    }

    private void SaveLocked()
    {
        if (FilePath == null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Channels));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning("Could not save {File}: {Message}", FilePath, ex.Message);
        }
    }
}
