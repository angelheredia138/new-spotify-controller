using System.Text.Json;
using DiscordAgent.Rpc;

namespace DiscordAgent.Tests;

/// <summary>
/// Incoming-call detection rests on one discriminator: <c>message.type == 3</c>. The
/// payloads here are the shapes captured live during the feasibility research.
/// </summary>
public class RpcPayloadsTests
{
    private const string SelfId = "282328198606487552";
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private const string CallNotification = """
    {
      "channel_id": "669304081109745703",
      "message": {
        "id": "1546368968531509268",
        "content": "",
        "type": 3,
        "author": { "id": "668907344385540096", "username": "ooeygooeyeuey", "global_name": "Ooey", "avatar": null }
      },
      "icon_url": "https://cdn.discordapp.com/avatars/668907344385540096/abc.webp?size=128",
      "title": "ooeygooeyeuey",
      "body": "ooeygooeyeuey started a call."
    }
    """;

    [Fact]
    public void ACallNotificationIsAnIncomingCall()
    {
        var call = RpcPayloads.TryParseIncomingCall(Parse(CallNotification), SelfId, Now);

        Assert.NotNull(call);
        Assert.Equal("669304081109745703", call!.ChannelId);
        Assert.Equal("668907344385540096", call.From.Id);
        Assert.Equal("Ooey", call.From.DisplayName);
        Assert.Equal("https://cdn.discordapp.com/avatars/668907344385540096/abc.webp?size=128", call.From.AvatarUrl);
        Assert.Equal(Now, call.ReceivedAt);
    }

    [Fact]
    public void TheCallersOwnAvatarBeatsTheNotificationIcon()
    {
        var withAvatar = CallNotification.Replace("\"avatar\": null", "\"avatar\": \"hash123\"");

        var call = RpcPayloads.TryParseIncomingCall(Parse(withAvatar), SelfId, Now);

        Assert.Equal("https://cdn.discordapp.com/avatars/668907344385540096/hash123.png?size=128", call!.From.AvatarUrl);
    }

    [Fact]
    public void AGenericAssetIconFallsBackToTheDefaultAvatarTheCallWillShow()
    {
        // Captured live: a caller with no custom avatar gets a generic asset as icon_url,
        // which renders blank.
        var generic = CallNotification.Replace(
            "https://cdn.discordapp.com/avatars/668907344385540096/abc.webp?size=128",
            "https://discord.com/assets/320d5a40d309f942.png");

        var call = RpcPayloads.TryParseIncomingCall(Parse(generic), SelfId, Now);

        Assert.StartsWith("https://cdn.discordapp.com/embed/avatars/", call!.From.AvatarUrl);
    }

    [Fact]
    public void AChatMessageIsNotAnIncomingCall()
    {
        var chat = CallNotification.Replace("\"type\": 3", "\"type\": 0").Replace("started a call.", "hey");

        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse(chat), SelfId, Now));
    }

    [Fact]
    public void TheBodyTextIsNeverWhatDecides()
    {
        // A chat message that happens to read like a call notification.
        var spoof = CallNotification.Replace("\"type\": 3", "\"type\": 0");

        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse(spoof), SelfId, Now));
    }

    [Fact]
    public void ACallStartedByTheUserThemselvesIsIgnored()
    {
        var own = CallNotification.Replace("668907344385540096", SelfId);

        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse(own), SelfId, Now));
    }

    [Fact]
    public void AMalformedNotificationIsIgnoredRatherThanThrowing()
    {
        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse("""{"channel_id":"1"}"""), SelfId, Now));
        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse("""{"message":{"type":3}}"""), SelfId, Now));
        Assert.Null(RpcPayloads.TryParseIncomingCall(Parse("null"), SelfId, Now));
    }

    [Fact]
    public void ParsesTheSelectedChannelAndItsVoiceStates()
    {
        var channel = RpcPayloads.ParseSelectedChannel(Parse("""
        {
          "id": "669304081109745703", "name": "", "type": 1, "guild_id": null,
          "voice_states": [
            { "nick": null, "mute": false, "volume": 100, "pan": { "left": 1, "right": 1 },
              "voice_state": { "mute": false, "deaf": false, "self_mute": true, "self_deaf": false, "suppress": false },
              "user": { "id": "668907344385540096", "username": "ooeygooeyeuey", "global_name": null, "avatar": "abc" } },
            { "nick": "Angel", "mute": true, "volume": 199.5,
              "voice_state": { "self_mute": false, "self_deaf": true },
              "user": { "id": "282328198606487552", "username": "grompus_", "avatar": null } }
          ]
        }
        """));

        Assert.NotNull(channel);
        Assert.Equal(1, channel!.ChannelType);
        Assert.Null(channel.GuildId);
        Assert.Equal(2, channel.VoiceStates.Count);

        var caller = channel.VoiceStates[0];
        Assert.Equal("ooeygooeyeuey", caller.User.DisplayName);
        Assert.Equal("https://cdn.discordapp.com/avatars/668907344385540096/abc.png?size=128", caller.User.AvatarUrl);
        Assert.True(caller.SelfMute);

        var self = channel.VoiceStates[1];
        Assert.Equal("Angel", self.User.DisplayName);
        Assert.Equal(199.5, self.Volume);
        Assert.True(self.Muted);
        Assert.True(self.SelfDeaf);
        Assert.StartsWith("https://cdn.discordapp.com/embed/avatars/", self.User.AvatarUrl);
    }

    [Fact]
    public void NotInACallParsesAsNull()
    {
        Assert.Null(RpcPayloads.ParseSelectedChannel(Parse("null")));
    }

    [Fact]
    public void ReadsTheUserIdFromEitherShape()
    {
        Assert.Equal("1", RpcPayloads.ParseUserId(Parse("""{"user_id":"1"}""")));
        Assert.Equal("2", RpcPayloads.ParseUserId(Parse("""{"user":{"id":"2"}}""")));
        Assert.Null(RpcPayloads.ParseUserId(Parse("{}")));
    }

    [Fact]
    public void RedactedJsonKeepsIdsAndDropsWhatPeopleWrote()
    {
        var json = RpcPayloads.ToRedactedJson(Parse("""
        {
          "channel_id": "669304081109745703",
          "title": "Friends",
          "body": "secret plans",
          "message": { "type": 0, "content": "hello", "attachments": [ {"url":"x"}, {"url":"y"} ], "embeds": [] }
        }
        """));

        Assert.Contains("\"channel_id\":\"669304081109745703\"", json);
        Assert.Contains("\"title\":\"Friends\"", json);
        Assert.Contains("\"body\":\"<12 chars>\"", json);
        Assert.Contains("\"content\":\"<5 chars>\"", json);
        Assert.Contains("\"attachments\":\"<2 items>\"", json);
        Assert.DoesNotContain("secret", json);
        Assert.DoesNotContain("hello", json);
    }

    [Fact]
    public void RedactedJsonDropsParsedContentAndNamesMediaTypes()
    {
        // content_parsed repeats the text in originalMatch (seen in the live log, 2026-11-27).
        var json = RpcPayloads.ToRedactedJson(Parse("""
        {
          "message": {
            "content": "uh oh",
            "content_parsed": [ { "type": "text", "content": "uh oh", "originalMatch": { "0": "uh oh", "index": 0 } } ],
            "attachments": [ { "content_type": "image/gif", "url": "https://cdn.discordapp.com/a.gif" } ],
            "embeds": [ { "type": "gifv", "url": "https://tenor.com/view/x" } ]
          }
        }
        """));

        Assert.DoesNotContain("uh oh", json);
        Assert.Contains("\"content_parsed\":\"<1 items: text>\"", json);
        Assert.Contains("\"attachments\":\"<1 items: image/gif>\"", json);
        Assert.Contains("\"embeds\":\"<1 items: gifv>\"", json);
        Assert.DoesNotContain("cdn.discordapp.com", json);
    }

    // The shape of a group DM message notification captured live (2026-11-27), with the
    // redacted text filled back in.
    private const string MessageNotification = """
    {
      "channel_id": "1576063034764304554",
      "message": {
        "id": "1576071835152289904",
        "channel_id": "1576063034764304554",
        "guild_id": null,
        "author": { "id": "1575978483165831318", "username": "testingforpibot", "global_name": "testingforpibot", "avatar": null },
        "content": "test",
        "attachments": [],
        "embeds": [],
        "type": 0,
        "nick": "testingforpibot"
      },
      "icon_url": "https://discord.com/assets/320d5a40d309f942.png",
      "title": "⁨testingforpibot⁩ (⁨PI Test⁩)",
      "body": "test"
    }
    """;

    [Fact]
    public void AMessageNotificationKeepsDiscordsTitleAndBody()
    {
        var message = RpcPayloads.TryParseMessageNotification(Parse(MessageNotification), SelfId, Now);

        Assert.NotNull(message);
        Assert.Equal("1576071835152289904", message!.MessageId);
        Assert.Equal("1576063034764304554", message.ChannelId);
        Assert.Equal("testingforpibot (PI Test)", message.Title);
        Assert.Equal("test", message.Body);
        Assert.Empty(message.Media);
        // The generic discord.com/assets icon is not used as an avatar.
        Assert.StartsWith("https://cdn.discordapp.com/embed/avatars/", message.Author.AvatarUrl);
    }

    [Fact]
    public void CallsAndTheUsersOwnMessagesAreNotMessageNotifications()
    {
        Assert.Null(RpcPayloads.TryParseMessageNotification(Parse(CallNotification), SelfId, Now));
        Assert.Null(RpcPayloads.TryParseMessageNotification(Parse(MessageNotification), "1575978483165831318", Now));
    }

    [Fact]
    public void AttachmentsBecomeMediaWithSpoilersMarked()
    {
        var media = RpcPayloads.ParseMedia(Parse("""
        {
          "attachments": [
            { "filename": "cat.gif", "content_type": "image/gif", "width": 320, "height": 240,
              "url": "https://cdn.discordapp.com/attachments/1/2/cat.gif?ex=1", "proxy_url": "https://media.discordapp.net/attachments/1/2/cat.gif?ex=1" },
            { "filename": "SPOILER_clip.mp4", "content_type": "video/mp4", "url": "https://cdn.discordapp.com/attachments/1/3/SPOILER_clip.mp4" },
            { "filename": "notes.txt", "content_type": "text/plain", "url": "https://cdn.discordapp.com/attachments/1/4/notes.txt" }
          ]
        }
        """));

        Assert.Equal(2, media.Count);
        Assert.Equal("image", media[0].Kind);
        Assert.Equal("https://media.discordapp.net/attachments/1/2/cat.gif?ex=1", media[0].Url);
        Assert.Equal(320, media[0].Width);
        Assert.False(media[0].IsSpoiler);
        Assert.Equal("video", media[1].Kind);
        Assert.True(media[1].IsSpoiler);
    }

    [Fact]
    public void ATenorGifEmbedIsALoopingVideoWithItsStillAsPoster()
    {
        var media = RpcPayloads.ParseMedia(Parse("""
        {
          "content": "https://tenor.com/view/cat-gif-123",
          "embeds": [ {
            "type": "gifv",
            "url": "https://tenor.com/view/cat-gif-123",
            "thumbnail": { "url": "https://media.tenor.com/a/cat.png", "proxy_url": "https://images-ext-1.discordapp.net/external/x/cat.png", "width": 498, "height": 280 },
            "video": { "url": "https://media.tenor.com/a/cat.mp4", "proxy_url": "https://images-ext-1.discordapp.net/external/y/cat.mp4", "width": 498, "height": 280 }
          } ]
        }
        """));

        var gif = Assert.Single(media);
        Assert.Equal("video", gif.Kind);
        Assert.Equal("https://images-ext-1.discordapp.net/external/y/cat.mp4", gif.Url);
        Assert.Equal("https://images-ext-1.discordapp.net/external/x/cat.png", gif.PosterUrl);
        Assert.Equal(280, gif.Height);
    }

    [Fact]
    public void AMessageUpdateCarryingAGifEmbedGivesItsMedia()
    {
        var update = RpcPayloads.TryParseMessageMediaUpdate(Parse("""
        {
          "channel_id": "1",
          "message": {
            "id": "2", "type": 0, "content": "https://klipy.com/gifs/cat-123",
            "author": { "id": "3", "username": "friend" },
            "embeds": [ {
              "type": "gifv",
              "url": "https://klipy.com/gifs/cat-123",
              "video": { "url": "https://static.klipy.com/ii/a/cat.mp4", "proxy_url": "https://images-ext-1.discordapp.net/external/y/cat.mp4", "width": 498, "height": 280 }
            } ]
          }
        }
        """));

        Assert.NotNull(update);
        Assert.Equal("2", update!.Value.MessageId);
        var gif = Assert.Single(update.Value.Media);
        Assert.Equal("video", gif.Kind);
        Assert.Equal("https://images-ext-1.discordapp.net/external/y/cat.mp4", gif.Url);
    }

    [Fact]
    public void AMessageUpdateWithoutMediaGivesNothing()
    {
        Assert.Null(RpcPayloads.TryParseMessageMediaUpdate(Parse("""
        { "channel_id": "1", "message": { "id": "2", "type": 0, "content": "edited text", "embeds": [] } }
        """)));
    }

    [Fact]
    public void LinkEmbedsShowTheirPreviewImage()
    {
        var media = RpcPayloads.ParseMedia(Parse("""
        {
          "embeds": [
            { "type": "image", "thumbnail": { "url": "https://example.com/p.jpg", "proxy_url": "https://images-ext-2.discordapp.net/external/z/p.jpg" } },
            { "type": "article", "image": { "url": "https://example.com/hero.png" } },
            { "type": "rich", "title": "No picture" }
          ]
        }
        """));

        // The article's image is on an untrusted host with no proxy: dropped.
        var preview = Assert.Single(media);
        Assert.Equal("image", preview.Kind);
        Assert.Equal("https://images-ext-2.discordapp.net/external/z/p.jpg", preview.Url);
    }

    [Theory]
    [InlineData("look https://media.tenor.com/abc/cat.gif", "image")]
    [InlineData("<https://cdn.discordapp.com/attachments/1/2/clip.mp4?ex=1>", "video")]
    [InlineData("https://example.com/cat.gif", null)]
    [InlineData("http://media.tenor.com/abc/cat.gif", null)]
    [InlineData("https://tenor.com/view/cat-gif-123", null)]
    public void DirectMediaLinksInTheTextOnlyFromTrustedHosts(string content, string? kind)
    {
        var media = RpcPayloads.ParseMedia(Parse($$"""{ "content": {{JsonSerializer.Serialize(content)}} }"""));

        Assert.Equal(kind, media.SingleOrDefault()?.Kind);
    }

    private const string CreatedMessage = """
    {
      "channel_id": "669304081109745703",
      "message": {
        "id": "1577866006687383582",
        "channel_id": "669304081109745703",
        "author": { "id": "668907344385540096", "username": "ooeygooeyeuey", "global_name": "Ooey", "avatar": "abc" },
        "content": "hey <@282328198606487552> <:pepega:123> in <#456>",
        "mentions": [ { "id": "282328198606487552", "username": "grompus_", "global_name": "Angel" } ],
        "attachments": [],
        "embeds": [],
        "type": 0
      }
    }
    """;

    [Fact]
    public void ACreatedMessageRendersMentionsAndEmoji()
    {
        var message = RpcPayloads.TryParseCreatedMessage(Parse(CreatedMessage), SelfId, null, Now);

        Assert.NotNull(message);
        Assert.Equal("1577866006687383582", message!.MessageId);
        Assert.Equal("Ooey", message.Title);
        // Custom emoji stay as tokens; the kiosk draws them.
        Assert.Equal("hey @Angel <:pepega:123> in #channel", message.Body);
        Assert.Equal("https://cdn.discordapp.com/avatars/668907344385540096/abc.png?size=128", message.Author.AvatarUrl);
    }

    [Fact]
    public void ACreatedMessageInAGroupNamesTheGroup()
    {
        var message = RpcPayloads.TryParseCreatedMessage(Parse(CreatedMessage), SelfId, "PI Test", Now);

        Assert.Equal("Ooey (PI Test)", message!.Title);
    }

    [Theory]
    [InlineData("image.png", "image/png", "")]
    [InlineData("notes.txt", "text/plain", "Uploaded notes.txt")]
    public void APictureOnlyMessageHasNoTextButOtherFilesSayWhatTheyAre(string filename, string contentType, string body)
    {
        var message = RpcPayloads.TryParseCreatedMessage(Parse($$"""
        {
          "channel_id": "1",
          "message": {
            "id": "2", "type": 0, "content": "",
            "author": { "id": "3", "username": "friend" },
            "attachments": [ { "filename": "{{filename}}", "content_type": "{{contentType}}", "url": "https://cdn.discordapp.com/attachments/1/2/{{filename}}" } ]
          }
        }
        """), SelfId, null, Now);

        Assert.Equal(body, message!.Body);
    }

    [Fact]
    public void APictureOnlyNotificationDropsDiscordsUploadedText()
    {
        var message = RpcPayloads.TryParseMessageNotification(Parse("""
        {
          "channel_id": "1",
          "message": {
            "id": "2", "type": 0, "content": "",
            "author": { "id": "3", "username": "friend" },
            "attachments": [ { "filename": "IMG_7370.jpg", "content_type": "image/jpeg", "width": 1080, "height": 1920,
              "url": "https://cdn.discordapp.com/attachments/1/2/IMG_7370.jpg?ex=1", "proxy_url": "https://media.discordapp.net/attachments/1/2/IMG_7370.jpg?ex=1" } ]
          },
          "title": "friend",
          "body": "Uploaded IMG_7370.jpg"
        }
        """), SelfId, Now);

        Assert.Equal("", message!.Body);
        // Scaled down through Discord's proxy: a phone photo at full size is too much for the Pi.
        Assert.Equal("https://media.discordapp.net/attachments/1/2/IMG_7370.jpg?ex=1&width=360&height=640", message.Media[0].Url);
        Assert.Equal(1080, message.Media[0].Width);
    }

    [Theory]
    [InlineData("⁨testingforpibot⁩ (⁨PI Test⁩)", "PI Test")]
    [InlineData("⁨testpibot2⁩ (⁨testpibot2, testingforpibot⁩)", "testpibot2, testingforpibot")]
    [InlineData("testingforpibot", null)]
    public void TheGroupLabelComesFromDiscordsTitle(string title, string? label)
    {
        Assert.Equal(label, RpcPayloads.ParseTitleLabel(Parse($$"""{ "title": "{{title}}" }""")));
    }

    [Fact]
    public void AnUnnamedGroupIsLabelledByWhoWroteInIt()
    {
        // GET_CHANNEL as seen live (2026-12-02): a name, but no member list; recent messages.
        const string Group = """
        {
          "id": "1", "name": "", "type": 3, "voice_states": [],
          "messages": [
            { "author": { "id": "282328198606487552", "username": "me" } },
            { "author": { "id": "4", "username": "testpibot2" } },
            { "author": { "id": "5", "username": "testingforpibot" } },
            { "author": { "id": "4", "username": "testpibot2" } }
          ]
        }
        """;

        Assert.Equal("testpibot2, testingforpibot", RpcPayloads.ChannelLabel(Parse(Group), SelfId));
        Assert.Equal("test", RpcPayloads.ChannelLabel(Parse("""{ "id": "1", "name": "test", "type": 3 }"""), SelfId));
        Assert.Equal("Group chat", RpcPayloads.ChannelLabel(Parse("""{ "id": "1", "name": "", "type": 3 }"""), SelfId));
        Assert.Null(RpcPayloads.ChannelLabel(Parse("""{ "id": "1", "name": "", "type": 1 }"""), SelfId));
    }

    [Theory]
    [InlineData("https://media.discordapp.net/a/b.png", 4032, 3024, "https://media.discordapp.net/a/b.png?width=640&height=480")]
    [InlineData("https://media.discordapp.net/a/b.png", 320, 240, "https://media.discordapp.net/a/b.png")]
    [InlineData("https://media.discordapp.net/a/b.gif", 4032, 3024, "https://media.discordapp.net/a/b.gif")]
    [InlineData("https://media.tenor.com/a/b.png", 4032, 3024, "https://media.tenor.com/a/b.png")]
    public void OnlyLargePicturesOnDiscordsProxyAreScaled(string url, int width, int height, string expected)
    {
        Assert.Equal(expected, RpcPayloads.Scaled(url, width, height));
    }

    [Fact]
    public void OwnAndSystemMessagesAreNotShown()
    {
        Assert.Null(RpcPayloads.TryParseCreatedMessage(Parse(CreatedMessage), "668907344385540096", null, Now));
        Assert.Null(RpcPayloads.TryParseCreatedMessage(Parse(CallNotification), SelfId, null, Now));
    }

    [Fact]
    public void MediaIsCappedPerMessage()
    {
        var attachments = string.Join(",", Enumerable.Range(0, 6).Select(i =>
            $$"""{ "filename": "{{i}}.png", "content_type": "image/png", "url": "https://cdn.discordapp.com/attachments/1/{{i}}/{{i}}.png" }"""));

        var media = RpcPayloads.ParseMedia(Parse($$"""{ "attachments": [ {{attachments}} ] }"""));

        Assert.Equal(RpcPayloads.MaxMediaPerMessage, media.Count);
    }
}
