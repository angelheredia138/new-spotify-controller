using System.IO.Pipes;
using Microsoft.Extensions.Logging;

namespace DiscordAgent.Rpc;

/// <summary>
/// Finds and opens Discord's IPC named pipe, <c>\\?\pipe\discord-ipc-{0..9}</c>.
/// </summary>
public class DiscordPipeLocator
{
    private const string PipePrefix = "discord-ipc-";
    private const int MaxPipeIndex = 9;
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(2);

    private readonly ILogger<DiscordPipeLocator> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordPipeLocator"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public DiscordPipeLocator(ILogger<DiscordPipeLocator> logger)
    {
        Logger = logger;
    }

    /// <summary>
    /// Whether any Discord pipe currently exists.
    /// <para>
    /// This lists the pipe namespace rather than opening a pipe, so it can be polled
    /// freely while Discord is closed without spending the 2-per-minute connection budget.
    /// </para>
    /// </summary>
    /// <returns>True if Discord appears to be running.</returns>
    public virtual bool AnyPipeExists()
    {
        return FindPipeNames().Count > 0;
    }

    /// <summary>
    /// Opens the lowest-numbered Discord pipe that accepts a connection.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The connected pipe, or null if none could be opened.</returns>
    public virtual async Task<Stream?> OpenAsync(CancellationToken cancellationToken)
    {
        foreach (var name in FindPipeNames())
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(OpenTimeout, cancellationToken);
                Logger.LogDebug("Opened Discord pipe {PipeName}", name);
                return pipe;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                Logger.LogDebug(ex, "Could not open Discord pipe {PipeName}", name);
                await pipe.DisposeAsync();
            }
        }

        return null;
    }

    /// <summary>
    /// Lists the Discord pipes that exist, in index order.
    /// </summary>
    private static List<string> FindPipeNames()
    {
        var names = new List<string>();
        string[] pipes;
        try
        {
            pipes = Directory.GetFiles(@"\\.\pipe\");
        }
        catch (IOException)
        {
            return names;
        }

        var existing = new HashSet<string>(
            pipes.Select(Path.GetFileName).OfType<string>(),
            StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index <= MaxPipeIndex; index++)
        {
            var name = PipePrefix + index;
            if (existing.Contains(name))
            {
                names.Add(name);
            }
        }

        return names;
    }
}
