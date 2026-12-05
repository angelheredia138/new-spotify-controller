using System.ComponentModel;
using System.Threading.Channels;
using DiscordAgent.Configuration;
using DiscordAgent.Models;
using DiscordAgent.State;
using Microsoft.Extensions.Options;
using Microsoft.Win32;

namespace DiscordAgent.Pc;

/// <summary>
/// One monitor as Windows reports it.
/// </summary>
/// <param name="Name">Its name from its EDID, such as "24G1WG4".</param>
/// <param name="IsActive">Whether Windows is driving it.</param>
public sealed record MonitorInfo(string Name, bool IsActive);

/// <summary>
/// Attaches and detaches the second monitor through Windows' display configuration API,
/// as Win+P does, so Windows really stops driving it: that, not just blanking it, is
/// what stops a 60 Hz second screen dragging on a 200 Hz main one.
/// <para>
/// "Main only" removes the second monitor's path from the active configuration, applies
/// the rest and saves it to Windows' display database. Saving matters: Windows re-applies
/// the saved configuration whenever a fullscreen game hands the screen back (alt-tab), so
/// an unsaved detach came undone the moment the task switcher appeared. "Both" asks
/// Windows for its saved <em>extended</em> layout, which is kept apart from the main-only
/// one, so the monitor comes back where it was. Being saved, "Main only" also survives a
/// restart.
/// </para>
/// <para>
/// Windows announces display changes (from here, Win+P, or a cable) with
/// <see cref="SystemEvents.DisplaySettingsChanged"/>; the state is read again then.
/// </para>
/// </summary>
public sealed class DisplayService : BackgroundService, IDisplayControl
{
    /// <summary>A mode change fires several events while monitors settle.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private readonly PcStateTracker Tracker;
    private readonly DisplayOptions Options;
    private readonly ILogger<DisplayService> Logger;
    private readonly object DisplayGate = new();
    private readonly Channel<bool> Changes = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>
    /// Initializes a new instance of the <see cref="DisplayService"/> class.
    /// </summary>
    /// <param name="tracker">Where the display state goes.</param>
    /// <param name="options">Which monitor is the second one.</param>
    /// <param name="logger">The logger instance.</param>
    public DisplayService(PcStateTracker tracker, IOptions<DisplayOptions> options, ILogger<DisplayService> logger)
    {
        Tracker = tracker;
        Options = options.Value;
        Logger = logger;
    }

    private string SecondMonitor => Options.SecondMonitor.Trim();

    /// <summary>
    /// Whether a monitor's name matches the configured second monitor.
    /// </summary>
    /// <param name="name">The monitor's name.</param>
    /// <param name="configured">The configured name, or part of it.</param>
    /// <returns>True if it is the second monitor.</returns>
    public static bool IsSecond(string? name, string configured) =>
        !string.IsNullOrWhiteSpace(configured)
        && name != null
        && name.Contains(configured.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every monitor Windows sees, attached or not.
    /// </summary>
    /// <returns>The monitors, by name.</returns>
    public IReadOnlyList<MonitorInfo> ListMonitors()
    {
        lock (DisplayGate)
        {
            var (paths, _) = DisplayConfig.Query(DisplayConfig.QdcAllPaths);
            return paths
                .Where(p => p.TargetInfo.TargetAvailable != 0)
                .GroupBy(p => (p.TargetInfo.AdapterId.LowPart, p.TargetInfo.AdapterId.HighPart, p.TargetInfo.Id))
                .Select(g => new MonitorInfo(
                    DisplayConfig.MonitorName(g.First().TargetInfo) ?? "(unnamed)",
                    g.Any(p => (p.Flags & DisplayConfig.PathActive) != 0)))
                .ToList();
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        if (SecondMonitor.Length == 0)
        {
            Logger.LogInformation("No Display:SecondMonitor configured; the hub's Display tile stays off");
            Tracker.SetDisplay(null);
            return;
        }

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        try
        {
            Refresh();
            while (await Changes.Reader.WaitToReadAsync(stoppingToken))
            {
                Changes.Reader.TryRead(out _);
                await Task.Delay(Settle, stoppingToken);
                Changes.Reader.TryRead(out _);
                Refresh();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }
    }

    /// <inheritdoc />
    public void SetMode(string mode)
    {
        if (SecondMonitor.Length == 0)
        {
            throw new PcControlException(AgentErrorCodes.DisplayUnavailable, "No second monitor is set up on the PC.");
        }

        lock (DisplayGate)
        {
            var result = mode == DisplayModes.MainOnly ? DetachSecondLocked() : RestoreBothLocked();
            if (result != DisplayConfig.ErrorSuccess)
            {
                Logger.LogWarning("Windows refused display mode {Mode}: error {Error}", mode, result);
                throw new PcControlException(AgentErrorCodes.DisplayUnavailable, "Windows refused the display change.");
            }

            Logger.LogInformation("Display mode {Mode} from the hub", mode);
        }

        Refresh();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Changes.Writer.TryWrite(true);

    /// <summary>
    /// Applies the active configuration minus the second monitor's path, and saves it so
    /// Windows doesn't put the monitor back when a fullscreen game exits or alt-tabs.
    /// </summary>
    /// <returns>A Win32 error code; 0 on success, or when it was already detached.</returns>
    private int DetachSecondLocked()
    {
        var (paths, modes) = DisplayConfig.Query(DisplayConfig.QdcOnlyActivePaths);
        var keep = paths.Where(p => !IsSecond(DisplayConfig.MonitorName(p.TargetInfo), SecondMonitor)).ToArray();

        if (keep.Length == paths.Length)
        {
            return DisplayConfig.ErrorSuccess;
        }

        if (keep.Length == 0)
        {
            // Never leave the PC with no screen at all.
            throw new PcControlException(AgentErrorCodes.DisplayUnavailable, "The second monitor is the only screen on.");
        }

        return DisplayConfig.SetDisplayConfig(
            (uint)keep.Length,
            keep,
            (uint)modes.Length,
            modes,
            DisplayConfig.SdcApply
            | DisplayConfig.SdcUseSuppliedDisplayConfig
            | DisplayConfig.SdcAllowChanges
            | DisplayConfig.SdcSaveToDatabase);
    }

    /// <summary>
    /// Applies Windows' saved extended layout, which brings the second monitor back where
    /// it was.
    /// </summary>
    private static int RestoreBothLocked() =>
        DisplayConfig.SetDisplayConfig(0, null, 0, null, DisplayConfig.SdcApply | DisplayConfig.SdcTopologyExtend);

    private void Refresh()
    {
        DisplayStateDto state;
        try
        {
            var monitors = ListMonitors();
            var second = monitors.Where(m => IsSecond(m.Name, SecondMonitor)).ToList();
            state = new DisplayStateDto(
                second.FirstOrDefault()?.Name ?? SecondMonitor,
                second.Count > 0,
                second.Any(m => m.IsActive));
        }
        catch (Win32Exception ex)
        {
            Logger.LogWarning("Could not read the display configuration: {Message}", ex.Message);
            return;
        }

        Tracker.SetDisplay(state);
    }
}
