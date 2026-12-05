using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace SpotifyController.Infrastructure.Pc;

/// <summary>
/// Sends Wake-on-LAN magic packets.
/// </summary>
public interface IWakeOnLan
{
    /// <summary>
    /// Sends a magic packet for a MAC address to every local broadcast address.
    /// </summary>
    /// <param name="macAddress">The six MAC bytes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the packets have been sent.</returns>
    Task SendAsync(byte[] macAddress, CancellationToken cancellationToken);
}

/// <summary>
/// Wake-on-LAN from the Pi. Proven live (2026-12-04): a packet from the Pi, on Wi-Fi,
/// booted the wired PC from a full shutdown in about 30 s.
/// <para>
/// The packet goes to UDP port 9 on each interface's subnet broadcast (10.0.0.255) and to
/// 255.255.255.255, a few times over: it's one unacknowledged datagram, and Wi-Fi drops
/// broadcasts more readily than unicast.
/// </para>
/// </summary>
public sealed class WakeOnLan : IWakeOnLan
{
    private const int Port = 9;
    private const int Repeats = 3;

    private readonly ILogger<WakeOnLan> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WakeOnLan"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public WakeOnLan(ILogger<WakeOnLan> logger)
    {
        Logger = logger;
    }

    /// <summary>
    /// Parses a MAC address written with colons, dashes or nothing between the bytes.
    /// </summary>
    /// <param name="text">For example <c>AA:BB:CC:DD:EE:FF</c> or <c>aa-bb-cc-dd-ee-ff</c>.</param>
    /// <returns>The six bytes, or null if it isn't a MAC address.</returns>
    public static byte[]? ParseMac(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var hex = text.Trim().Replace(":", string.Empty).Replace("-", string.Empty).Replace(".", string.Empty);
        if (hex.Length != 12)
        {
            return null;
        }

        var bytes = new byte[6];
        for (var i = 0; i < 6; i++)
        {
            if (!byte.TryParse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return null;
            }
        }

        return bytes;
    }

    /// <summary>
    /// Builds the magic packet: six 0xFF bytes, then the MAC sixteen times.
    /// </summary>
    /// <param name="mac">The six MAC bytes.</param>
    /// <returns>The 102-byte packet.</returns>
    public static byte[] BuildMagicPacket(byte[] mac)
    {
        if (mac.Length != 6)
        {
            throw new ArgumentException("A MAC address is six bytes.", nameof(mac));
        }

        var packet = new byte[6 + (16 * 6)];
        Array.Fill(packet, (byte)0xFF, 0, 6);
        for (var i = 0; i < 16; i++)
        {
            Buffer.BlockCopy(mac, 0, packet, 6 + (i * 6), 6);
        }

        return packet;
    }

    /// <summary>
    /// The broadcast address of an IPv4 address and mask: 10.0.0.49/24 → 10.0.0.255.
    /// </summary>
    /// <param name="address">The interface's address.</param>
    /// <param name="mask">Its subnet mask.</param>
    /// <returns>The subnet's broadcast address.</returns>
    public static IPAddress SubnetBroadcast(IPAddress address, IPAddress mask)
    {
        var a = address.GetAddressBytes();
        var m = mask.GetAddressBytes();
        var b = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            b[i] = (byte)(a[i] | ~m[i]);
        }

        return new IPAddress(b);
    }

    /// <inheritdoc />
    public async Task SendAsync(byte[] macAddress, CancellationToken cancellationToken)
    {
        var packet = BuildMagicPacket(macAddress);
        var targets = BroadcastAddresses();

        using var client = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        for (var round = 0; round < Repeats; round++)
        {
            foreach (var target in targets)
            {
                try
                {
                    await client.SendAsync(packet, new IPEndPoint(target, Port), cancellationToken);
                }
                catch (SocketException ex)
                {
                    Logger.LogDebug("Wake packet to {Target} failed: {Message}", target, ex.Message);
                }
            }

            await Task.Delay(100, cancellationToken);
        }

        Logger.LogInformation("Sent Wake-on-LAN to {Targets}", string.Join(", ", targets));
    }

    private static List<IPAddress> BroadcastAddresses()
    {
        var targets = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && unicast.IPv4Mask != null)
                {
                    var broadcast = SubnetBroadcast(unicast.Address, unicast.IPv4Mask);
                    if (!targets.Contains(broadcast))
                    {
                        targets.Add(broadcast);
                    }
                }
            }
        }

        return targets;
    }
}

/// <summary>
/// Powers the Pi off, for Goodnight.
/// </summary>
public interface IHubPower
{
    /// <summary>
    /// Powers the machine the hub runs on off.
    /// </summary>
    /// <returns>A task that completes once the request is made.</returns>
    Task PowerOffAsync();
}

/// <summary>
/// Powers the Pi off with <c>sudo -n systemctl poweroff</c>. Anywhere but Linux (a
/// development PC) it only logs: Goodnight must never shut down the machine it's being
/// developed on.
/// </summary>
public sealed class HubPower : IHubPower
{
    private readonly ILogger<HubPower> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="HubPower"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public HubPower(ILogger<HubPower> logger)
    {
        Logger = logger;
    }

    /// <inheritdoc />
    public async Task PowerOffAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            Logger.LogWarning("Goodnight would power the hub off here; skipped, this isn't the Pi");
            return;
        }

        Logger.LogInformation("Goodnight: powering the Pi off");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sudo", "-n /usr/bin/systemctl poweroff")
        {
            UseShellExecute = false,
            RedirectStandardError = true
        });

        if (process == null)
        {
            Logger.LogError("Goodnight could not start sudo");
            return;
        }

        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            Logger.LogError(
                "Goodnight could not power the Pi off (exit {Code}): {Error}",
                process.ExitCode,
                (await process.StandardError.ReadToEndAsync()).Trim());
        }
    }
}
