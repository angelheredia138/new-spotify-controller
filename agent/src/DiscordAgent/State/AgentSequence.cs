namespace DiscordAgent.State;

/// <summary>
/// The agent's one ordering: the seq every state event carries, and the lock that every
/// tracker mutates under.
/// <para>
/// Discord, audio and media state all share it. The Pi treats any gap in the seq as lost
/// state and asks for a snapshot, so two trackers counting separately would look like a
/// gap on every event. Sharing the lock as well means a snapshot taken under it reflects
/// precisely the events up to its seq, across every tracker.
/// </para>
/// </summary>
public sealed class AgentSequence
{
    private long Seq;

    /// <summary>
    /// The lock every tracker holds while it changes state and stamps the event.
    /// </summary>
    public object Gate { get; } = new();

    /// <summary>
    /// Identifies this agent process; the Pi resets its seq when it changes.
    /// </summary>
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// The seq of the last event. Read it under <see cref="Gate"/>.
    /// </summary>
    public long Current => Seq;

    /// <summary>
    /// Takes the next seq. Call it under <see cref="Gate"/>, just before publishing.
    /// </summary>
    /// <returns>The seq to stamp on the event.</returns>
    public long Next() => ++Seq;
}
