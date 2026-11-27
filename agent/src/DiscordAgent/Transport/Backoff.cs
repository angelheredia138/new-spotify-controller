namespace DiscordAgent.Transport;

/// <summary>
/// Exponential backoff with optional jitter. One implementation serves both reconnect
/// loops; only the parameters differ.
/// </summary>
public class Backoff
{
    private readonly TimeSpan Initial;
    private readonly TimeSpan Max;
    private readonly double JitterFraction;
    private readonly Random Random;
    private int Attempt;

    /// <summary>
    /// Initializes a new instance of the <see cref="Backoff"/> class.
    /// </summary>
    /// <param name="initial">The first delay — also the floor; no delay is ever shorter.</param>
    /// <param name="max">The longest delay.</param>
    /// <param name="jitterFraction">Up to this fraction of each delay is added at random, so reconnects do not synchronize.</param>
    /// <param name="random">The random source; tests pass a seeded one.</param>
    public Backoff(TimeSpan initial, TimeSpan max, double jitterFraction = 0, Random? random = null)
    {
        Initial = initial;
        Max = max < initial ? initial : max;
        JitterFraction = jitterFraction;
        Random = random ?? Random.Shared;
    }

    /// <summary>
    /// Returns the next delay and advances.
    /// </summary>
    /// <returns>The delay: at least the initial delay, at most the max plus jitter.</returns>
    public TimeSpan Next()
    {
        var factor = Math.Pow(2, Math.Min(Attempt, 16));
        Attempt++;

        var baseDelay = TimeSpan.FromTicks((long)Math.Min(Initial.Ticks * factor, Max.Ticks));
        var jitter = TimeSpan.FromTicks((long)(baseDelay.Ticks * JitterFraction * Random.NextDouble()));
        return baseDelay + jitter;
    }

    /// <summary>
    /// Returns to the initial delay after a healthy connection.
    /// </summary>
    public void Reset()
    {
        Attempt = 0;
    }
}

/// <summary>
/// Paces connection attempts to Discord, which allows two per minute.
/// <para>
/// The delay is measured from the previous attempt, not from the failure: if Discord
/// has been connected for an hour and is then restarted, the next attempt may go
/// immediately — an hour has passed since the last one. Only attempts in quick
/// succession are slowed down, and never to less than 30 s apart.
/// </para>
/// </summary>
public class RpcReconnectPolicy
{
    /// <summary>
    /// The minimum spacing between connection attempts. Discord allows two per minute.
    /// </summary>
    public static readonly TimeSpan Floor = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The longest spacing, after repeated failures.
    /// </summary>
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(5);

    private readonly Backoff Backoff = new(Floor, Max);
    private DateTimeOffset? LastAttempt;
    private TimeSpan CurrentSpacing = Floor;

    /// <summary>
    /// How long to wait before the next attempt is allowed.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <returns>Zero if an attempt may go now.</returns>
    public TimeSpan GetDelay(DateTimeOffset now)
    {
        if (LastAttempt == null)
        {
            return TimeSpan.Zero;
        }

        var remaining = LastAttempt.Value + CurrentSpacing - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>
    /// Records that an attempt is starting now.
    /// </summary>
    /// <param name="now">The current time.</param>
    public void RecordAttempt(DateTimeOffset now)
    {
        LastAttempt = now;
    }

    /// <summary>
    /// Records that the attempt failed or the connection was short-lived; the next one
    /// waits longer.
    /// </summary>
    public void RecordFailure()
    {
        CurrentSpacing = Backoff.Next();
    }

    /// <summary>
    /// Records a healthy connection; spacing returns to the floor.
    /// </summary>
    public void RecordSuccess()
    {
        Backoff.Reset();
        CurrentSpacing = Floor;
    }
}
