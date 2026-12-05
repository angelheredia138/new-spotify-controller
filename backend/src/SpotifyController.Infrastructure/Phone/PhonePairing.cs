using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Phone;

/// <summary>
/// The phone's Bluetooth link, through the command-line tools on the Pi:
/// <c>bluetoothctl</c> for what's paired and connected, and <c>ancs4linux-ctl</c> to
/// advertise for a new phone. ancs4linux's D-Bus policy admits the <c>ancs4linux</c>
/// group, which <c>deploy/setup-phone.sh</c> adds the app's user to; no sudo.
/// <para>
/// Pairing stops by itself after <see cref="PairingWindow"/>, or as soon as a new phone
/// shows up paired, and always ends with the Pi hidden again.
/// </para>
/// </summary>
public sealed class PhonePairing : IPhonePairing, IDisposable
{
    /// <summary>The name a new phone sees in its Bluetooth list.</summary>
    public const string AdvertisedName = "PC Hub";

    private const string Ctl = "ancs4linux-ctl";
    private const string BluetoothCtl = "bluetoothctl";

    private readonly ICommandRunner Runner;
    private readonly TimeProvider Clock;
    private readonly ILogger<PhonePairing> Logger;
    private readonly bool IsAvailable;
    private readonly SemaphoreSlim Gate = new(1, 1);

    private string? HciAddress;
    private DateTimeOffset? PairingUntil;
    private HashSet<string> PairedAtStart = [];
    private string? JustPaired;
    private ITimer? StopTimer;

    /// <summary>
    /// Initializes a new instance of the <see cref="PhonePairing"/> class, for the Pi.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public PhonePairing(ILogger<PhonePairing> logger)
        : this(new CommandRunner(), TimeProvider.System, OperatingSystem.IsLinux(), logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PhonePairing"/> class with its
    /// tools, clock and platform given, for tests.
    /// </summary>
    internal PhonePairing(ICommandRunner runner, TimeProvider clock, bool isAvailable, ILogger<PhonePairing> logger)
    {
        Runner = runner;
        Clock = clock;
        IsAvailable = isAvailable;
        Logger = logger;
    }

    /// <inheritdoc />
    public TimeSpan PairingWindow { get; } = TimeSpan.FromMinutes(2);

    /// <inheritdoc />
    public async Task<PhoneLinkStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            return new PhoneLinkStatus { IsAvailable = false };
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            var paired = await DevicesAsync("Paired", cancellationToken);
            if (PairingUntil is not null)
            {
                var newcomer = paired.FirstOrDefault(d => !PairedAtStart.Contains(d.Address));
                if (newcomer.Address is not null)
                {
                    Logger.LogInformation("A new phone paired; stopping advertising");
                    JustPaired = newcomer.Name;
                    await StopCoreAsync(cancellationToken);
                }
                else if (Clock.GetUtcNow() >= PairingUntil)
                {
                    await StopCoreAsync(cancellationToken);
                }
            }

            return await StatusCoreAsync(paired, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<PhoneLinkStatus> StartPairingAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            throw new PhonePairingException("Pairing only works on the Pi.");
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            var hci = await HciAddressAsync(cancellationToken);
            var paired = await DevicesAsync("Paired", cancellationToken);
            if (PairingUntil is null)
            {
                PairedAtStart = paired.Select(d => d.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
                JustPaired = null;
            }

            var result = await Runner.RunAsync(
                Ctl, ["enable-advertising", "--hci-address", hci, "--name", AdvertisedName], cancellationToken);
            if (!result.Succeeded)
            {
                throw Refused("start advertising", result);
            }

            PairingUntil = Clock.GetUtcNow() + PairingWindow;
            StopTimer?.Dispose();
            StopTimer = Clock.CreateTimer(_ => _ = StopFromTimerAsync(), null, PairingWindow, Timeout.InfiniteTimeSpan);
            Logger.LogInformation("Advertising for a new phone for {Window}", PairingWindow);

            return await StatusCoreAsync(paired, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<PhoneLinkStatus> StopPairingAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            return new PhoneLinkStatus { IsAvailable = false };
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            await StopCoreAsync(cancellationToken);
            return await StatusCoreAsync(await DevicesAsync("Paired", cancellationToken), cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Stops advertising if the app shuts down mid-pairing, so the Pi never stays
    /// discoverable.
    /// </summary>
    public void Dispose()
    {
        StopTimer?.Dispose();
        if (PairingUntil is not null)
        {
            StopCoreAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// Reads "Device AA:BB:CC:DD:EE:FF Some Name" lines into addresses and names.
    /// </summary>
    internal static List<(string Address, string Name)> ParseDevices(string output)
    {
        var devices = new List<(string Address, string Name)>();
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Trim().Split(' ', 3);
            if (parts.Length >= 2 && parts[0] == "Device" && parts[1].Length == 17)
            {
                devices.Add((parts[1], parts.Length == 3 ? parts[2].Trim() : parts[1]));
            }
        }

        return devices;
    }

    private async Task StopFromTimerAsync()
    {
        try
        {
            await StopPairingAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not stop advertising for a new phone");
        }
    }

    /// <summary>Stops advertising and hides the Pi. Call holding <see cref="Gate"/>.</summary>
    private async Task StopCoreAsync(CancellationToken cancellationToken)
    {
        StopTimer?.Dispose();
        StopTimer = null;
        PairingUntil = null;

        if (HciAddress is not null)
        {
            var result = await Runner.RunAsync(Ctl, ["disable-advertising", "--hci-address", HciAddress], cancellationToken);
            if (!result.Succeeded)
            {
                Logger.LogWarning("Could not stop advertising: {Error}", LastLine(result));
            }
        }

        // Whatever ancs4linux did, the Pi ends hidden.
        var hidden = await Runner.RunAsync(BluetoothCtl, ["discoverable", "off"], cancellationToken);
        if (!hidden.Succeeded)
        {
            Logger.LogWarning("Could not turn discoverable off: {Error}", LastLine(hidden));
        }

        Logger.LogInformation("Stopped advertising for a new phone");
    }

    private async Task<PhoneLinkStatus> StatusCoreAsync(
        List<(string Address, string Name)> paired, CancellationToken cancellationToken)
    {
        var connected = await DevicesAsync("Connected", cancellationToken);
        return new PhoneLinkStatus
        {
            IsAvailable = true,
            ConnectedDevice = connected.Count > 0 ? connected[0].Name : null,
            PairedCount = paired.Count,
            PairingUntil = PairingUntil,
            JustPaired = JustPaired,
        };
    }

    private async Task<List<(string Address, string Name)>> DevicesAsync(string which, CancellationToken cancellationToken)
    {
        var result = await Runner.RunAsync(BluetoothCtl, ["devices", which], cancellationToken);
        return result.Succeeded ? ParseDevices(result.Output) : [];
    }

    private async Task<string> HciAddressAsync(CancellationToken cancellationToken)
    {
        if (HciAddress is not null)
        {
            return HciAddress;
        }

        var result = await Runner.RunAsync(Ctl, ["get-all-hci"], cancellationToken);
        if (!result.Succeeded)
        {
            throw Refused("find the Bluetooth adapter", result);
        }

        try
        {
            var addresses = JsonSerializer.Deserialize<string[]>(result.Output.Trim());
            HciAddress = addresses is { Length: > 0 } ? addresses[0] : null;
        }
        catch (JsonException)
        {
            HciAddress = null;
        }

        return HciAddress ?? throw new PhonePairingException("No Bluetooth adapter found.");
    }

    private PhonePairingException Refused(string what, CommandResult result)
    {
        var detail = LastLine(result);
        Logger.LogWarning("Could not {What}: {Error}", what, detail);

        // The usual cause: the app's user isn't in the ancs4linux group yet.
        if (detail.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase)
            || detail.Contains("not allowed", StringComparison.OrdinalIgnoreCase))
        {
            return new PhonePairingException(
                "The hub isn't allowed to pair yet. Re-run deploy/setup-phone.sh, then restart the hub.");
        }

        return new PhonePairingException($"Couldn't {what}.");
    }

    private static string LastLine(CommandResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
    }
}
