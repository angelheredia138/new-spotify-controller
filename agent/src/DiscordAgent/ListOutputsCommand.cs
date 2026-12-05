using DiscordAgent.Configuration;
using DiscordAgent.Models;
using DiscordAgent.Pc;
using DiscordAgent.State;
using Microsoft.Extensions.Options;

namespace DiscordAgent;

/// <summary>
/// <c>DiscordAgent --list-outputs</c>: prints the PC's outputs, with the labels they get
/// from <c>Audio:Outputs</c>, what's playing, and the monitors. For filling in the labels, and for
/// checking the agent reads the PC the way the hub will show it.
/// </summary>
public static class ListOutputsCommand
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services)
    {
        var tracker = new PcStateTracker(new NullSink(), new AgentSequence());
        using var audio = new CoreAudioService(
            tracker,
            services.GetRequiredService<IOptions<AudioOptions>>(),
            services.GetRequiredService<ILogger<CoreAudioService>>());
        using var media = new MediaSessionService(tracker, services.GetRequiredService<ILogger<MediaSessionService>>());

        await audio.StartAsync(CancellationToken.None);
        await media.StartAsync(CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(1.5));

        var state = tracker.Current();
        if (state.Audio == null)
        {
            Console.WriteLine("Could not read the PC's audio.");
        }
        else
        {
            Console.WriteLine($"Outputs (volume {state.Audio.Volume}%{(state.Audio.Muted ? ", muted" : string.Empty)}):");
            foreach (var output in state.Audio.Outputs)
            {
                var label = output.Label == null ? "(no label)" : $"\"{output.Label}\"";
                Console.WriteLine($"  {(output.IsDefault ? "*" : " ")} {output.Name}  {label}");
            }

            Console.WriteLine("  (* = default.) Label outputs with Audio:Outputs in appsettings.Local.json.");
            Console.WriteLine();
            Console.WriteLine("Apps on the default output:");
            foreach (var session in audio.GetSessions())
            {
                Console.WriteLine($"    {session.Name} ({session.Id}): {session.Volume}%{(session.Muted ? ", muted" : string.Empty)}{(session.IsActive ? ", playing" : string.Empty)}");
            }
        }

        Console.WriteLine();
        Console.WriteLine(state.Media == null
            ? "Nothing playing."
            : $"Now playing in {state.Media.AppName}: {state.Media.Title}{(state.Media.Artist == null ? string.Empty : " — " + state.Media.Artist)}"
              + $" ({(state.Media.IsPlaying ? "playing" : "paused")}, artwork {(state.Media.ArtworkJpeg == null ? "none" : $"{state.Media.ArtworkJpeg.Length * 3 / 4 / 1024} KB")})");

        Console.WriteLine();
        var displayOptions = services.GetRequiredService<IOptions<DisplayOptions>>();
        using var display = new DisplayService(tracker, displayOptions, services.GetRequiredService<ILogger<DisplayService>>());
        Console.WriteLine("Monitors:");
        foreach (var monitor in display.ListMonitors())
        {
            var role = DisplayService.IsSecond(monitor.Name, displayOptions.Value.SecondMonitor) ? "  \"second\" (Display tile detaches it)" : string.Empty;
            Console.WriteLine($"    {monitor.Name}{(monitor.IsActive ? string.Empty : " (detached)")}{role}");
        }

        Console.WriteLine("  Name the second monitor with Display:SecondMonitor in appsettings.Local.json.");

        await media.StopAsync(CancellationToken.None);
        await audio.StopAsync(CancellationToken.None);
        return 0;
    }

    private sealed class NullSink : IAgentEventSink
    {
        public void Publish(AgentMessage message)
        {
        }
    }
}
