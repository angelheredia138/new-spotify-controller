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

    /// <summary>The longest notification text passed on; Discord's own are shorter.</summary>
    public const int MaxBodyLength = 500;

    /// <summary>The most images or videos passed on per message.</summary>
    public const int MaxMediaPerMessage = 4;

    /// <summary>
    /// Reads a <c>NOTIFICATION_CREATE</c> for a message: anything but a call, and not the
    /// user's own. The text shown is Discord's own notification <c>title</c> and
    /// <c>body</c>, which already render mentions, emoji and system messages (a renamed
    /// group, say) the way the desktop notification does.
    /// </summary>
    /// <param name="data">The payload.</param>
    /// <param name="selfUserId">The PC's own user ID; a message authored by it is ignored.</param>
    /// <param name="receivedAt">When it arrived.</param>
    /// <returns>The message, or null if this notification is not one to show.</returns>
    public static MessageNotificationDto? TryParseMessageNotification(JsonElement data, string? selfUserId, DateTimeOffset receivedAt)
    {
        if (data.ValueKind != JsonValueKind.Object
            || GetString(data, "channel_id") is not { } channelId
            || !data.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || GetString(message, "id") is not { } messageId
            || (TryGetInt(message, "type", out var messageType) && messageType == CallMessageType)
            || !message.TryGetProperty("author", out var authorElement)
            || ParseUser(authorElement) is not { } author
            || author.Id == selfUserId)
        {
            return null;
        }

        // A server nickname beats the global display name, as in Discord's own notification.
        if (GetString(message, "nick") is { Length: > 0 } nick)
        {
            author = author with { DisplayName = nick };
        }

        var icon = GetString(data, "icon_url");
        if (GetString(authorElement, "avatar") == null && IsUserAvatarUrl(icon))
        {
            author = author with { AvatarUrl = icon };
        }

        var media = ParseMedia(message);

        // A message that is only a picture: the picture says it, not "Uploaded image.png".
        // Checked on the message's own text, since Discord's body is localized.
        var body = media.Count > 0 && string.IsNullOrWhiteSpace(GetString(message, "content"))
            ? string.Empty
            : CleanText(GetString(data, "body")) ?? CleanText(GetString(message, "content")) ?? string.Empty;

        return new MessageNotificationDto(
            messageId,
            channelId,
            GetString(message, "guild_id"),
            author,
            CleanText(GetString(data, "title")) ?? author.DisplayName,
            Truncate(body),
            media,
            receivedAt);
    }

    /// <summary>
    /// The group or channel part of a notification's title. Discord titles a group
    /// message "\u2068author\u2069 (\u2068label\u2069)", where the label is the group's
    /// name, or for an unnamed group its members, the same text Discord's own sidebar
    /// shows. A DM's title is just the author, so it has none.
    /// </summary>
    /// <param name="data">The <c>NOTIFICATION_CREATE</c> payload.</param>
    /// <returns>The label, or null.</returns>
    public static string? ParseTitleLabel(JsonElement data)
    {
        var title = GetString(data, "title");
        if (title == null)
        {
            return null;
        }

        var match = TitleLabelPattern.Match(title);
        return match.Success ? CleanText(match.Groups["label"].Value) : null;
    }

    private static readonly System.Text.RegularExpressions.Regex TitleLabelPattern =
        new(@"^\u2068.*?\u2069 \(\u2068(?<label>.+)\u2069\)$",System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.Singleline);

    /// <summary>
    /// A label for a group from a <c>GET_CHANNEL</c> read, for when no notification has
    /// named it: its name, or for an unnamed group the other people who wrote its recent
    /// messages (Discord lists the members; <c>GET_CHANNEL</c> doesn't return them).
    /// Null for DMs; "Group chat" when nothing better is known.
    /// </summary>
    /// <param name="channel">The <c>GET_CHANNEL</c> payload.</param>
    /// <param name="selfUserId">The PC's own user ID, left out of the members.</param>
    /// <returns>The label, or null for a DM.</returns>
    public static string? ChannelLabel(JsonElement channel, string? selfUserId)
    {
        if (ParseSelectedChannel(channel) is not { } info || info.ChannelType == 1)
        {
            return null;
        }

        if (info.Name != null)
        {
            return info.Name;
        }

        if (info.ChannelType != 3)
        {
            return null;
        }

        var names = new List<string>();
        if (channel.TryGetProperty("messages", out var messages) && messages.ValueKind == JsonValueKind.Array)
        {
            foreach (var message in messages.EnumerateArray())
            {
                if (message.TryGetProperty("author", out var author)
                    && ParseUser(author) is { } user
                    && user.Id != selfUserId
                    && !names.Contains(user.DisplayName))
                {
                    names.Add(user.DisplayName);
                }
            }
        }

        return names.Count > 0 ? string.Join(", ", names.Take(4)) : "Group chat";
    }

    private static string Truncate(string body) =>
        body.Length > MaxBodyLength ? body[..(MaxBodyLength - 1)] + "…" : body;

    /// <summary>Discord's message types for an ordinary message and a reply.</summary>
    private static readonly HashSet<int> ChatMessageTypes = new() { 0, 19 };

    /// <summary>
    /// Reads a <c>MESSAGE_CREATE</c> from a watched channel: an ordinary message or reply,
    /// not the user's own. There is no notification text, so the title is the author (and
    /// the group or channel when its name is known) and the body is the message's own
    /// text with mentions and custom emoji made readable.
    /// </summary>
    /// <param name="data">The payload: <c>channel_id</c> and <c>message</c>.</param>
    /// <param name="selfUserId">The PC's own user ID; its messages are ignored.</param>
    /// <param name="channelName">The group's or channel's name, if it has one.</param>
    /// <param name="receivedAt">When it arrived.</param>
    /// <returns>The message, or null if it is not one to show.</returns>
    public static MessageNotificationDto? TryParseCreatedMessage(
        JsonElement data,
        string? selfUserId,
        string? channelName,
        DateTimeOffset receivedAt)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || (GetString(data, "channel_id") ?? GetString(message, "channel_id")) is not { } channelId
            || GetString(message, "id") is not { } messageId
            || (TryGetInt(message, "type", out var messageType) && !ChatMessageTypes.Contains(messageType))
            || !message.TryGetProperty("author", out var authorElement)
            || ParseUser(authorElement) is not { } author
            || author.Id == selfUserId)
        {
            return null;
        }

        if (GetString(message, "nick") is { Length: > 0 } nick)
        {
            author = author with { DisplayName = nick };
        }

        var media = ParseMedia(message);
        var body = RenderContent(GetString(message, "content"), message) ?? string.Empty;
        if (body.Length == 0 && media.Count == 0 && FirstAttachmentName(message) is { } filename)
        {
            // A file that isn't a picture: say what it was, as Discord's notification does.
            body = $"Uploaded {filename}";
        }

        var title = channelName is { Length: > 0 } ? $"{author.DisplayName} ({channelName})" : author.DisplayName;
        return new MessageNotificationDto(messageId, channelId, GetString(message, "guild_id"), author, title, Truncate(body), media, receivedAt);
    }

    /// <summary>
    /// Reads a <c>MESSAGE_UPDATE</c> for the media a message has now: a GIF picked from
    /// Discord's picker is sent as a bare link, and its embed arrives in an update once
    /// Discord's servers have fetched it.
    /// </summary>
    /// <param name="data">The payload: <c>channel_id</c> and <c>message</c>.</param>
    /// <returns>The message's ID and its media, or null when it has none or isn't readable.</returns>
    public static (string MessageId, IReadOnlyList<MessageMediaDto> Media)? TryParseMessageMediaUpdate(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || GetString(message, "id") is not { } messageId)
        {
            return null;
        }

        var media = ParseMedia(message);
        return media.Count == 0 ? null : (messageId, media);
    }

    /// <summary>
    /// Makes a message's raw text readable: <c>&lt;@id&gt;</c> becomes <c>@name</c> (from
    /// the message's <c>mentions</c>), and channel and role mentions become <c>#channel</c>
    /// and <c>@role</c>. Custom emoji stay as <c>&lt;:name:id&gt;</c>: the kiosk draws them
    /// from Discord's CDN.
    /// </summary>
    /// <param name="content">The raw text.</param>
    /// <param name="message">The message, for its <c>mentions</c>.</param>
    /// <returns>The readable text, or null if there is none.</returns>
    public static string? RenderContent(string? content, JsonElement message)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (message.TryGetProperty("mentions", out var mentions) && mentions.ValueKind == JsonValueKind.Array)
        {
            foreach (var mention in mentions.EnumerateArray())
            {
                if (ParseUser(mention) is { } user)
                {
                    names[user.Id] = user.DisplayName;
                }
            }
        }

        var text = MentionPattern.Replace(content, match => match.Groups["kind"].Value switch
        {
            "@" or "@!" => "@" + (names.TryGetValue(match.Groups["id"].Value, out var name) ? name : "user"),
            "@&" => "@role",
            "#" => "#channel",
            _ => match.Value
        });

        return CleanText(text);
    }

    private static readonly System.Text.RegularExpressions.Regex MentionPattern =
        new(@"<(?<kind>@!?|@&|#)(?<id>\d+)>", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string? FirstAttachmentName(JsonElement message)
    {
        return message.TryGetProperty("attachments", out var attachments)
               && attachments.ValueKind == JsonValueKind.Array
               && attachments.GetArrayLength() > 0
            ? GetString(attachments[0], "filename")
            : null;
    }

    /// <summary>
    /// The images and videos in a message: its attachments, then what its embeds show,
    /// then, only if neither had any, direct links to media in its text. Every URL must be
    /// https on <see cref="IsTrustedMediaHost"/>, so a message cannot make the kiosk fetch
    /// from a server of the sender's choosing (Discord's own proxy exists for the same reason).
    /// </summary>
    /// <param name="message">The message object.</param>
    /// <returns>Up to <see cref="MaxMediaPerMessage"/> items.</returns>
    public static IReadOnlyList<MessageMediaDto> ParseMedia(JsonElement message)
    {
        var media = new List<MessageMediaDto>();

        void Add(MessageMediaDto? item)
        {
            if (item != null && media.Count < MaxMediaPerMessage && media.All(m => m.Url != item.Url))
            {
                media.Add(item);
            }
        }

        if (message.TryGetProperty("attachments", out var attachments) && attachments.ValueKind == JsonValueKind.Array)
        {
            foreach (var attachment in attachments.EnumerateArray())
            {
                Add(ParseAttachment(attachment));
            }
        }

        if (message.TryGetProperty("embeds", out var embeds) && embeds.ValueKind == JsonValueKind.Array)
        {
            foreach (var embed in embeds.EnumerateArray())
            {
                Add(ParseEmbed(embed));
            }
        }

        if (media.Count == 0 && GetString(message, "content") is { } content)
        {
            foreach (var link in content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                Add(ParseMediaLink(link.Trim('<', '>')));
            }
        }

        return media;
    }

    /// <summary>
    /// Whether media may be loaded from this host: Discord's CDN and media proxy, and the
    /// GIF and image hosts Discord itself embeds.
    /// </summary>
    /// <param name="host">The URL's host.</param>
    /// <returns>True if trusted.</returns>
    public static bool IsTrustedMediaHost(string host)
    {
        host = host.ToLowerInvariant();
        return host is "cdn.discordapp.com" or "media.discordapp.net"
                   or "media.tenor.com" or "c.tenor.com"
                   or "i.giphy.com" or "media.giphy.com" or "i.imgur.com"
               || host.EndsWith(".discordapp.net", StringComparison.Ordinal)
               || (host.StartsWith("media", StringComparison.Ordinal) && host.EndsWith(".giphy.com", StringComparison.Ordinal));
    }

    private static MessageMediaDto? ParseAttachment(JsonElement attachment)
    {
        if (attachment.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var filename = GetString(attachment, "filename") ?? string.Empty;
        var contentType = GetString(attachment, "content_type");
        var kind = KindFromContentType(contentType) ?? KindFromPath(filename);
        var width = GetOptionalInt(attachment, "width");
        var height = GetOptionalInt(attachment, "height");
        var proxied = TrustedUrl(GetString(attachment, "proxy_url"));
        var original = TrustedUrl(GetString(attachment, "url"));

        // Pictures come scaled down through Discord's media proxy: a phone photo is 12 MP,
        // and decoding a few of those at full size froze the Pi (2026-12-02). Scaled
        // leaves GIFs whole.
        var url = kind == MessageMediaKinds.Image
            ? Scaled(proxied, width, height) ?? original
            : proxied ?? original;
        if (kind == null || url == null)
        {
            return null;
        }

        // Attachment flag 1 << 3 is IS_SPOILER; older clients mark it in the filename only.
        var spoiler = filename.StartsWith("SPOILER_", StringComparison.Ordinal)
                      || (TryGetInt(attachment, "flags", out var flags) && (flags & 8) != 0);

        return new MessageMediaDto(kind, url, null, width, height, spoiler);
    }

    private static MessageMediaDto? ParseEmbed(JsonElement embed)
    {
        if (embed.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var thumbnail = embed.TryGetProperty("thumbnail", out var t) && t.ValueKind == JsonValueKind.Object ? t : default;
        var image = embed.TryGetProperty("image", out var i) && i.ValueKind == JsonValueKind.Object ? i : default;
        var video = embed.TryGetProperty("video", out var v) && v.ValueKind == JsonValueKind.Object ? v : default;

        // Tenor and Giphy GIFs arrive as "gifv": an MP4 that Discord loops silently.
        if (GetString(embed, "type") == "gifv" && MediaUrl(video) is { } videoUrl)
        {
            return new MessageMediaDto(
                MessageMediaKinds.Video,
                videoUrl,
                Scaled(MediaUrl(thumbnail), GetOptionalInt(thumbnail, "width"), GetOptionalInt(thumbnail, "height")),
                GetOptionalInt(video, "width"),
                GetOptionalInt(video, "height"),
                false);
        }

        // An image link puts the picture in thumbnail; rich, article and video embeds
        // (YouTube, say) have a preview in image or thumbnail.
        foreach (var candidate in new[] { image, thumbnail })
        {
            if (Scaled(MediaUrl(candidate), GetOptionalInt(candidate, "width"), GetOptionalInt(candidate, "height")) is { } imageUrl)
            {
                return new MessageMediaDto(
                    MessageMediaKinds.Image,
                    imageUrl,
                    null,
                    GetOptionalInt(candidate, "width"),
                    GetOptionalInt(candidate, "height"),
                    false);
            }
        }

        return null;
    }

    /// <summary>The longest edge asked of Discord's media proxy; toasts are 300 px wide.</summary>
    public const int MaxMediaEdge = 640;

    /// <summary>
    /// Asks Discord's media proxy for a picture no bigger than <see cref="MaxMediaEdge"/>,
    /// as Discord's own client does with <c>width</c> and <c>height</c>. Other hosts, GIFs
    /// (which might lose their animation), small pictures and ones of unknown size are
    /// left as they are.
    /// </summary>
    /// <param name="url">The picture's URL, or null.</param>
    /// <param name="width">Its width, if known.</param>
    /// <param name="height">Its height, if known.</param>
    /// <returns>The URL to load, or null if <paramref name="url"/> was.</returns>
    public static string? Scaled(string? url, int? width, int? height)
    {
        if (url == null
            || width is not { } w || height is not { } h
            || Math.Max(w, h) <= MaxMediaEdge
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !(uri.Host == "media.discordapp.net" || uri.Host.EndsWith(".discordapp.net", StringComparison.OrdinalIgnoreCase))
            || uri.AbsolutePath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        var scale = (double)MaxMediaEdge / Math.Max(w, h);
        var size = $"width={Math.Max(1, (int)Math.Round(w * scale))}&height={Math.Max(1, (int)Math.Round(h * scale))}";
        var query = uri.Query.TrimStart('?');
        return new UriBuilder(uri) { Query = query.Length == 0 ? size : $"{query.TrimEnd('&')}&{size}" }.Uri.AbsoluteUri;
    }

    private static MessageMediaDto? ParseMediaLink(string link)
    {
        if (TrustedUrl(link) is not { } url)
        {
            return null;
        }

        return KindFromPath(new Uri(url).AbsolutePath) is { } kind
            ? new MessageMediaDto(kind, url, null, null, null, false)
            : null;
    }

    /// <summary>The proxied URL of an embed's image, thumbnail or video, else its own if trusted.</summary>
    private static string? MediaUrl(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Object
            ? TrustedUrl(GetString(element, "proxy_url")) ?? TrustedUrl(GetString(element, "url"))
            : null;
    }

    private static string? TrustedUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps
               && IsTrustedMediaHost(uri.Host)
            ? uri.AbsoluteUri
            : null;
    }

    private static string? KindFromContentType(string? contentType)
    {
        if (contentType == null)
        {
            return null;
        }

        if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return MessageMediaKinds.Image;
        }

        return contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? MessageMediaKinds.Video : null;
    }

    private static string? KindFromPath(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".gif" or ".png" or ".jpg" or ".jpeg" or ".webp" => MessageMediaKinds.Image,
            ".mp4" or ".webm" or ".mov" => MessageMediaKinds.Video,
            _ => null
        };
    }

    /// <summary>
    /// Trims Discord's notification text and drops the Unicode bidi isolates it wraps
    /// names in (the title arrives as "⁨name⁩ (⁨group⁩)").
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The cleaned text, or null if nothing is left.</returns>
    public static string? CleanText(string? text)
    {
        if (text == null)
        {
            return null;
        }

        var cleaned = new string(text.Where(c => c is not ('⁦' or '⁧' or '⁨' or '⁩')).ToArray()).Trim();
        return cleaned.Length > 0 ? cleaned : null;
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

    // content_parsed repeats the message text (originalMatch), so it goes the same way.
    private static readonly HashSet<string> RedactedLists = new(StringComparer.Ordinal) { "attachments", "embeds", "content_parsed" };

    /// <summary>
    /// For a redacted list, what each item is: an embed's or parsed fragment's <c>type</c>,
    /// or an attachment's <c>content_type</c>. None is something a person wrote, and they
    /// say how media arrived.
    /// </summary>
    private static string DescribeRedactedList(JsonElement list)
    {
        var kinds = list.EnumerateArray()
            .Select(item => GetString(item, "type") ?? GetString(item, "content_type"))
            .Where(kind => kind != null)
            .ToList();
        return kinds.Count == 0
            ? $"<{list.GetArrayLength()} items>"
            : $"<{list.GetArrayLength()} items: {string.Join(", ", kinds)}>";
    }

    private static void WriteRedacted(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteRedactedValue(writer, property);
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

    private static void WriteRedactedValue(Utf8JsonWriter writer, JsonProperty property)
    {
        if (RedactedText.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.String)
        {
            writer.WriteStringValue($"<{property.Value.GetString()!.Length} chars>");
        }
        else if (RedactedLists.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStringValue(DescribeRedactedList(property.Value));
        }
        else
        {
            WriteRedacted(writer, property.Value);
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

    private static int? GetOptionalInt(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object && TryGetInt(element, property, out var value) && value > 0
            ? value
            : null;
    }

    private static bool TryGetDouble(JsonElement element, string property, out double value)
    {
        value = 0;
        return element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetDouble(out value);
    }
}
