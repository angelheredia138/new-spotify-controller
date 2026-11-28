using System.Globalization;
using System.Text.Json;
using DiscordAgent.Models;

namespace DiscordAgent.Rpc;

/// <summary>
/// The parts of a voice state the agent tracks, parsed from <c>voice_states[]</c> or a
/// <c>VOICE_STATE_*</c> event.
/// </summary>
/// <param name="User">Who.</param>
/// <param name="Volume">Local output volume for them.</param>
/// <param name="Muted">Locally muted.</param>
/// <param name="SelfMute">Their own microphone is muted.</param>
/// <param name="SelfDeaf">They are deafened.</param>
public sealed record VoiceStateInfo(DiscordUserDto User, double Volume, bool Muted, bool SelfMute, bool SelfDeaf);

/// <summary>
/// The channel returned by <c>GET_SELECTED_VOICE_CHANNEL</c>.
/// </summary>
/// <param name="ChannelId">The channel ID.</param>
/// <param name="ChannelType">The channel type.</param>
/// <param name="GuildId">The guild, or null for DMs.</param>
/// <param name="Name">The name, if any.</param>
/// <param name="VoiceStates">Everyone in it.</param>
public sealed record SelectedChannelInfo(
    string ChannelId,
    int ChannelType,
    string? GuildId,
    string? Name,
    IReadOnlyList<VoiceStateInfo> VoiceStates);

/// <summary>
/// Parses Discord RPC payloads into the agent's own types. All of it is tolerant: a
/// missing optional field yields a default rather than an exception, because Discord's
/// payloads are undocumented in places and an unexpected shape must not kill the
/// event loop.
/// </summary>
public static class RpcPayloads
{
    /// <summary>
    /// Discord's message type for a call. Ordinary chat messages are type 0.
    /// </summary>
    public const int CallMessageType = 3;

    /// <summary>
    /// Reads self mute and deafen from <c>GET_VOICE_SETTINGS</c>, <c>SET_VOICE_SETTINGS</c>
    /// or <c>VOICE_SETTINGS_UPDATE</c>.
    /// </summary>
    /// <param name="data">The payload.</param>
    /// <returns>The settings, or null if the payload lacks them.</returns>
    public static VoiceSettingsDto? ParseVoiceSettings(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !TryGetBool(data, "mute", out var mute)
            || !TryGetBool(data, "deaf", out var deaf))
        {
            return null;
        }

        return new VoiceSettingsDto(mute, deaf);
    }

    /// <summary>
    /// Classifies a <c>NOTIFICATION_CREATE</c> payload. Only <c>message.type == 3</c> is a
    /// call; the <c>body</c> text is never inspected, since it is localized and free-form.
    /// </summary>
    /// <param name="data">The payload.</param>
    /// <param name="selfUserId">The PC's own user ID; a call notification authored by it is ignored.</param>
    /// <param name="receivedAt">When it arrived.</param>
    /// <returns>The incoming call, or null if this notification is not one.</returns>
    public static IncomingCallDto? TryParseIncomingCall(JsonElement data, string? selfUserId, DateTimeOffset receivedAt)
    {
        if (data.ValueKind != JsonValueKind.Object
            || GetString(data, "channel_id") is not { } channelId
            || !data.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || !TryGetInt(message, "type", out var messageType)
            || messageType != CallMessageType
            || !message.TryGetProperty("author", out var author))
        {
            return null;
        }

        var caller = ParseUser(author);
        if (caller == null || caller.Id == selfUserId)
        {
            return null;
        }

        // The caller's own avatar (from author) matches what the participant list shows
        // once the call is joined. The notification icon is used only when the author has
        // no avatar of their own and the icon is a real user avatar: for a caller with the
        // default avatar Discord sends a generic asset (discord.com/assets/…) that renders
        // as a blank image. (Seen live, 2026-11-27.)
        var icon = GetString(data, "icon_url");
        if (GetString(author, "avatar") == null && IsUserAvatarUrl(icon))
        {
            caller = caller with { AvatarUrl = icon };
        }

        return new IncomingCallDto(channelId, caller, receivedAt);
    }

    /// <summary>
    /// Reads the channel from <c>GET_SELECTED_VOICE_CHANNEL</c> or <c>GET_CHANNEL</c>,
    /// which share a shape.
    /// </summary>
    /// <param name="data">The payload; JSON null when not in a call.</param>
    /// <returns>The channel, or null when not in a call.</returns>
    public static SelectedChannelInfo? ParseSelectedChannel(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || GetString(data, "id") is not { } channelId)
        {
            return null;
        }

        var states = new List<VoiceStateInfo>();
        if (data.TryGetProperty("voice_states", out var voiceStates) && voiceStates.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in voiceStates.EnumerateArray())
            {
                if (ParseVoiceState(element) is { } state)
                {
                    states.Add(state);
                }
            }
        }

        return new SelectedChannelInfo(
            channelId,
            TryGetInt(data, "type", out var type) ? type : 0,
            GetString(data, "guild_id"),
            // An unnamed group DM comes back as "" (seen live, 2026-11-27): no name.
            GetString(data, "name") is { Length: > 0 } name ? name : null,
            states);
    }

    /// <summary>
    /// Reads a voice state from <c>voice_states[]</c> or a <c>VOICE_STATE_*</c> event.
    /// </summary>
    /// <param name="data">The voice state object.</param>
    /// <returns>The voice state, or null if it has no user.</returns>
    public static VoiceStateInfo? ParseVoiceState(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("user", out var userElement)
            || ParseUser(userElement) is not { } user)
        {
            return null;
        }

        // A server nickname beats the global display name.
        if (GetString(data, "nick") is { Length: > 0 } nick)
        {
            user = user with { DisplayName = nick };
        }

        var selfMute = false;
        var selfDeaf = false;
        if (data.TryGetProperty("voice_state", out var voiceState) && voiceState.ValueKind == JsonValueKind.Object)
        {
            TryGetBool(voiceState, "self_mute", out selfMute);
            TryGetBool(voiceState, "self_deaf", out selfDeaf);
        }

        return new VoiceStateInfo(
            user,
            TryGetDouble(data, "volume", out var volume) ? volume : 100,
            TryGetBool(data, "mute", out var muted) && muted,
            selfMute,
            selfDeaf);
    }

    /// <summary>
    /// Reads a Discord user object.
    /// </summary>
    /// <param name="data">The user object.</param>
    /// <returns>The user, or null if it has no ID.</returns>
    public static DiscordUserDto? ParseUser(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || GetString(data, "id") is not { } id)
        {
            return null;
        }

        var username = GetString(data, "username") ?? id;
        var displayName = GetString(data, "global_name") is { Length: > 0 } globalName ? globalName : username;
        return new DiscordUserDto(id, username, displayName, BuildAvatarUrl(id, GetString(data, "avatar")));
    }

    /// <summary>
    /// Reads a user ID from <c>SPEAKING_*</c> (<c>user_id</c>) or <c>VOICE_STATE_DELETE</c> (<c>user.id</c>).
    /// </summary>
    /// <param name="data">The payload.</param>
    /// <returns>The user ID, or null.</returns>
    public static string? ParseUserId(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (GetString(data, "user_id") is { } userId)
        {
            return userId;
        }

        return data.TryGetProperty("user", out var user) ? GetString(user, "id") : null;
    }

    /// <summary>
    /// Reads a string property; null if absent, null, or not a string.
    /// </summary>
    /// <param name="element">The object.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The value, or null.</returns>
    public static string? GetString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(property, out var value)
               && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <summary>
    /// Serializes a payload for a diagnostic log with what people wrote removed: message
    /// text (<c>content</c>, <c>body</c>) becomes its length, and attachments and embeds
    /// their count. Everything else (IDs, names, types) is kept, since that is what
    /// diagnosing Discord's behavior needs.
    /// </summary>
    /// <param name="data">The payload.</param>
    /// <returns>Compact JSON safe to write to the local log.</returns>
    public static string ToRedactedJson(JsonElement data)
    {
        using var buffer = new MemoryStream();
        // Relaxed escaping keeps names with non-ASCII characters readable in the log.
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            WriteRedacted(writer, data);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static readonly HashSet<string> RedactedText = new(StringComparer.Ordinal) { "content", "body" };

    private static readonly HashSet<string> RedactedLists = new(StringComparer.Ordinal) { "attachments", "embeds" };

    private static void WriteRedacted(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    if (RedactedText.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.String)
                    {
                        writer.WriteStringValue($"<{property.Value.GetString()!.Length} chars>");
                    }
                    else if (RedactedLists.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.Array)
                    {
                        writer.WriteStringValue($"<{property.Value.GetArrayLength()} items>");
                    }
                    else
                    {
                        WriteRedacted(writer, property.Value);
                    }
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteRedacted(writer, item);
                }

                writer.WriteEndArray();
                break;

            default:
                element.WriteTo(writer);
                break;
        }
    }

    private static bool IsUserAvatarUrl(string? url)
    {
        return url != null
               && url.StartsWith("https://cdn.discordapp.com/avatars/", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildAvatarUrl(string userId, string? avatarHash)
    {
        if (!string.IsNullOrEmpty(avatarHash))
        {
            return $"https://cdn.discordapp.com/avatars/{userId}/{avatarHash}.png?size=128";
        }

        // Discord's default avatars, indexed the way the client does it for new usernames.
        var index = ulong.TryParse(userId, NumberStyles.None, CultureInfo.InvariantCulture, out var snowflake)
            ? (snowflake >> 22) % 6
            : 0;
        return $"https://cdn.discordapp.com/embed/avatars/{index}.png";
    }

    private static bool TryGetBool(JsonElement element, string property, out bool value)
    {
        value = false;
        if (element.TryGetProperty(property, out var raw) && raw.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = raw.GetBoolean();
            return true;
        }

        return false;
    }

    private static bool TryGetInt(JsonElement element, string property, out int value)
    {
        value = 0;
        return element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetInt32(out value);
    }

    private static bool TryGetDouble(JsonElement element, string property, out double value)
    {
        value = 0;
        return element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetDouble(out value);
    }
}
