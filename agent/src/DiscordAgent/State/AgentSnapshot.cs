using DiscordAgent.Models;

namespace DiscordAgent.State;

/// <summary>
/// Takes the whole agent's state at one seq: Discord's from <see cref="CallStateTracker"/>,
/// the PC's from <see cref="PcStateTracker"/>.
/// </summary>
public class AgentSnapshot
{
    private readonly AgentSequence Sequence;
    private readonly CallStateTracker Calls;
    private readonly PcStateTracker Pc;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentSnapshot"/> class.
    /// </summary>
    /// <param name="sequence">The agent's sequence.</param>
    /// <param name="calls">The Discord tracker.</param>
    /// <param name="pc">The PC tracker.</param>
    public AgentSnapshot(AgentSequence sequence, CallStateTracker calls, PcStateTracker pc)
    {
        Sequence = sequence;
        Calls = calls;
        Pc = pc;
    }

    /// <summary>
    /// Takes the snapshot. Both trackers are read under the shared lock (it is
    /// re-entrant), so no event can land between the two halves.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public SnapshotMessage Take()
    {
        lock (Sequence.Gate)
        {
            var discord = Calls.Snapshot();
            return discord with { State = discord.State with { Pc = Pc.Current() } };
        }
    }
}
