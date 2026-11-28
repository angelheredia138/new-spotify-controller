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
}
