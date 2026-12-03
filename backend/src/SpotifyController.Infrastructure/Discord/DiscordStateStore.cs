using System.Threading.Channels;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Discord;

/// <summary>
/// What <see cref="DiscordStateStore.Apply"/> did with a message.
/// </summary>
public enum ApplyResult
{
    /// <summary>The message was applied.</summary>
    Applied,

    /// <summary>The message was older than the current state and discarded.</summary>
    Ignored,

    /// <summary>
    /// The message was applied, but the sequence had a gap or no snapshot preceded it;
    /// the caller should request a fresh snapshot.
    /// </summary>
    ResyncRequired
}

/// <summary>
/// The Pi's copy of the agent's state, and the source of every
/// <see cref="DiscordStateResponse"/>.
/// <para>
/// The ordering guarantee (audit P1-8) lives here. Each agent event carries a seq; an
/// event at or below the last applied seq is discarded, and so is a snapshot older than
/// the current state. A late frame — a slow <c>getState</c> response, say — therefore
/// cannot overwrite fresher state.
/// </para>
/// <para>
/// While the link is down the last known state is kept, but marked stale, and the parts
/// that cannot be trusted at all — a ringing call, who is speaking — are cleared.
/// </para>
/// </summary>
public class DiscordStateStore : IDiscordStateStream
{
    private readonly object Gate = new();
    private readonly List<Subscription> Subscribers = new();
    private readonly TimeProvider Clock;

    private string? InstanceId;
    private long LastSeq;
    private AgentStateDto? State;
    private bool Synced;
    private DiscordAgentLinkState Link;
    private DateTimeOffset? LastSeenAt;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordStateStore"/> class.
    /// </summary>
    /// <param name="options">The Discord agent options.</param>
    /// <param name="timeProvider">The time provider; defaults to the system clock.</param>
    public DiscordStateStore(IOptions<DiscordAgentOptions> options, TimeProvider? timeProvider = null)
    {
        Clock = timeProvider ?? TimeProvider.System;
        Link = options.Value.Enabled ? DiscordAgentLinkState.Offline : DiscordAgentLinkState.Disabled;
    }

    /// <summary>
    /// The current link state.
    /// </summary>
    public DiscordAgentLinkState LinkState
    {
        get
        {
            lock (Gate)
            {
                return Link;
            }
        }
    }

    /// <summary>
    /// Builds the current state.
    /// </summary>
    /// <returns>The state.</returns>
    public DiscordStateResponse GetState()
    {
        lock (Gate)
        {
            return BuildLocked();
        }
    }

    /// <summary>
    /// Applies a snapshot or event from the agent.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>What was done with it.</returns>
    public ApplyResult Apply(AgentMessage message)
    {
        lock (Gate)
        {
            switch (message)
            {
                case SnapshotMessage snapshot:
                    if (snapshot.InstanceId == InstanceId && snapshot.Seq < LastSeq)
                    {
                        return ApplyResult.Ignored;
                    }

                    InstanceId = snapshot.InstanceId;
                    LastSeq = snapshot.Seq;
                    State = snapshot.State;
                    Synced = true;
                    PublishLocked();
                    return ApplyResult.Applied;

                case AgentEvent evt:
                    if (State == null || !Synced)
                    {
                        return ApplyResult.ResyncRequired;
                    }

                    if (evt.Seq <= LastSeq)
                    {
                        return ApplyResult.Ignored;
                    }

                    var gap = evt.Seq > LastSeq + 1;
                    LastSeq = evt.Seq;
                    State = Fold(State, evt);
                    PublishLocked();
                    return gap ? ApplyResult.ResyncRequired : ApplyResult.Applied;

                default:
                    return ApplyResult.Ignored;
            }
        }
    }

    /// <summary>
    /// Records a change in the link to the agent.
    /// </summary>
    /// <param name="link">The new link state.</param>
    public void SetLink(DiscordAgentLinkState link)
    {
        lock (Gate)
        {
            if (Link == link)
            {
                return;
            }

            Link = link;

            // A new connection must deliver a snapshot before its state counts as live.
            Synced = false;

            if (link != DiscordAgentLinkState.Connected && State != null)
            {
                State = State with
                {
                    IncomingCall = null,
                    OngoingCalls = null,
                    Call = State.Call == null
                        ? null
                        : State.Call with
                        {
                            Participants = State.Call.Participants.Select(p => p with { Speaking = false }).ToList()
                        }
                };
            }

            PublishLocked();
        }
    }

    /// <summary>
    /// Records that something was received from the agent.
    /// </summary>
    public void Touch()
    {
        lock (Gate)
        {
            LastSeenAt = Clock.GetUtcNow();
        }
    }

    /// <inheritdoc />
    public IDiscordStateSubscription Subscribe()
    {
        lock (Gate)
        {
            var subscription = new Subscription(this);
            Subscribers.Add(subscription);
            subscription.Channel.Writer.TryWrite(BuildLocked());
            return subscription;
        }
    }

    private void Unsubscribe(Subscription subscription)
    {
        lock (Gate)
        {
            Subscribers.Remove(subscription);
        }

        subscription.Channel.Writer.TryComplete();
    }

    private void PublishLocked()
    {
        if (Subscribers.Count == 0)
        {
            return;
        }

        var state = BuildLocked();
        foreach (var subscriber in Subscribers)
        {
            subscriber.Channel.Writer.TryWrite(state);
        }
    }

    private static AgentStateDto Fold(AgentStateDto state, AgentEvent evt)
    {
        return evt switch
        {
            AgentStatusEvent status => state with { Status = status.Status },
            VoiceSettingsEvent settings => state with { VoiceSettings = settings.Settings },
            ConnectionStateEvent connection => state with { ConnectionState = connection.State },
            CallStateEvent call => state with { Call = call.Call },
            SpeakingEvent speaking when state.Call != null => state with
            {
                Call = state.Call with
                {
                    Participants = state.Call.Participants
                        .Select(p => p.User.Id == speaking.UserId ? p with { Speaking = speaking.Speaking } : p)
                        .ToList()
                }
            },
            IncomingCallEvent incoming => state with { IncomingCall = incoming.Call },
            IncomingCallEndedEvent ended when state.IncomingCall?.ChannelId == ended.ChannelId =>
                state with { IncomingCall = null },
            OngoingCallsEvent ongoing => state with { OngoingCalls = ongoing.Calls },
            NotificationEvent notification => state with
            {
                Notifications = new[] { notification.Notification }
                    .Concat((state.Notifications ?? Array.Empty<MessageNotificationDto>())
                        .Where(n => n.MessageId != notification.Notification.MessageId))
                    .Take(AgentProtocol.MaxNotifications)
                    .ToList()
            },
            _ => state
        };
    }

    private DiscordStateResponse BuildLocked()
    {
        var live = Link == DiscordAgentLinkState.Connected && Synced;
        var state = State;

        return new DiscordStateResponse
        {
            Agent = new DiscordAgentStatus
            {
                Link = Link,
                Discord = live && state != null ? ParseClientState(state.Status.Discord) : DiscordClientState.Unknown,
                LastSeenAt = LastSeenAt,
                User = MapUser(state?.Status.User)
            },
            IsStale = !live,
            SelfMute = state?.VoiceSettings?.Mute,
            SelfDeaf = state?.VoiceSettings?.Deaf,
            ConnectionState = ParseConnectionState(state?.ConnectionState),
            Call = state?.Call == null ? null : new DiscordCall
            {
                ChannelId = state.Call.ChannelId,
                ChannelType = state.Call.ChannelType,
                Name = state.Call.Name,
                Participants = state.Call.Participants.Select(p => new DiscordParticipant
                {
                    User = MapUser(p.User)!,
                    IsSelf = p.IsSelf,
                    Volume = p.Volume,
                    IsMuted = p.Muted,
                    IsSelfMuted = p.SelfMute,
                    IsSelfDeafened = p.SelfDeaf,
                    IsSpeaking = p.Speaking
                }).ToList()
            },
            IncomingCall = state?.IncomingCall == null ? null : new DiscordIncomingCall
            {
                ChannelId = state.IncomingCall.ChannelId,
                Caller = MapUser(state.IncomingCall.From)!,
                ReceivedAt = state.IncomingCall.ReceivedAt,
                ChannelType = state.IncomingCall.ChannelType,
                ChannelName = state.IncomingCall.ChannelName
            },
            OngoingCalls = state?.OngoingCalls?.Select(c => new DiscordOngoingCall
            {
                ChannelId = c.ChannelId,
                ChannelType = c.ChannelType,
                Name = c.Name,
                Participants = c.Participants.Select(p => MapUser(p)!).ToList()
            }).ToList() ?? new List<DiscordOngoingCall>(),
            Notifications = state?.Notifications?.Select(n => new DiscordNotification
            {
                Id = n.MessageId,
                ChannelId = n.ChannelId,
                GuildId = n.GuildId,
                Author = MapUser(n.Author)!,
                Title = n.Title,
                Body = n.Body,
                Media = n.Media.Select(m => new DiscordMessageMedia
                {
                    Kind = m.Kind,
                    Url = m.Url,
                    PosterUrl = m.PosterUrl,
                    Width = m.Width,
                    Height = m.Height,
                    IsSpoiler = m.IsSpoiler
                }).ToList(),
                ReceivedAt = n.ReceivedAt
            }).ToList() ?? new List<DiscordNotification>()
        };
    }

    private static DiscordUser? MapUser(DiscordUserDto? user)
    {
        return user == null
            ? null
            : new DiscordUser
            {
                Id = user.Id,
                Username = user.Username,
                DisplayName = user.DisplayName,
                AvatarUrl = user.AvatarUrl
            };
    }

    /// <summary>
    /// Maps the agent's client state string to the enum.
    /// </summary>
    /// <param name="value">For example <c>needsAuthorization</c>.</param>
    /// <returns>The state, or <see cref="DiscordClientState.Unknown"/>.</returns>
    public static DiscordClientState ParseClientState(string? value)
    {
        return Enum.TryParse<DiscordClientState>(value, ignoreCase: true, out var parsed)
            ? parsed
            : DiscordClientState.Unknown;
    }

    /// <summary>
    /// Maps Discord's voice connection state string to the enum.
    /// </summary>
    /// <param name="value">For example <c>VOICE_CONNECTED</c>.</param>
    /// <returns>The state, or <see cref="DiscordConnectionState.Unknown"/>.</returns>
    public static DiscordConnectionState ParseConnectionState(string? value)
    {
        return value != null
               && Enum.TryParse<DiscordConnectionState>(value.Replace("_", string.Empty), ignoreCase: true, out var parsed)
            ? parsed
            : DiscordConnectionState.Unknown;
    }

    /// <summary>
    /// One subscriber. Capacity 1, dropping the oldest: only the latest state matters.
    /// </summary>
    private sealed class Subscription : IDiscordStateSubscription
    {
        private readonly DiscordStateStore Owner;
        private int Disposed;

        public Subscription(DiscordStateStore owner)
        {
            Owner = owner;
        }

        public Channel<DiscordStateResponse> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<DiscordStateResponse>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

        public ChannelReader<DiscordStateResponse> Updates => Channel.Reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref Disposed, 1) == 0)
            {
                Owner.Unsubscribe(this);
            }
        }
    }
}
