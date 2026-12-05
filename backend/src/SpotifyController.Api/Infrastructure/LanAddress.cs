using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SpotifyController.Api.Infrastructure;

/// <summary>
/// Works out how a phone on the LAN reaches the hub. The kiosk talks to the hub at
/// 127.0.0.1, which means nothing to a phone, so a QR code needs the Pi's LAN address.
/// </summary>
public static class LanAddress
{
    /// <summary>
    /// The base URL for a phone: the configured one if set; the request's own host when
    /// it isn't loopback (someone on the LAN is already using it); otherwise the first LAN
    /// IPv4 address with the request's scheme and port.
    /// </summary>
    public static string BaseUrl(HttpRequest request, string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.TrimEnd('/');
        }

        var host = request.Host.Host;
        var isLoopback = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                         || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));
        if (!isLoopback)
        {
            return $"{request.Scheme}://{request.Host.Value}";
        }

        var lan = FirstLanIPv4() ?? host;
        return request.Host.Port is { } port ? $"{request.Scheme}://{lan}:{port}" : $"{request.Scheme}://{lan}";
    }

    private static string? FirstLanIPv4()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                var address = unicast.Address;
                var bytes = address.GetAddressBytes();
                var isLinkLocal = bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
                if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address) && !isLinkLocal)
                {
                    return address.ToString();
                }
            }
        }

        return null;
    }
}
