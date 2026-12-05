namespace SpotifyController.Core.Configuration;

/// <summary>
/// The PC's power, as the Pi handles it: Wake-on-LAN, and Goodnight.
/// </summary>
public class PcOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Pc";

    /// <summary>
    /// The PC's wired network adapter's MAC address, for Wake-on-LAN, such as
    /// <c>AA:BB:CC:DD:EE:FF</c>. Read it on the PC with <c>Get-NetAdapter</c>. Empty turns
    /// "Turn on PC" off. Keep it in the Pi's gitignored <c>appsettings.Production.json</c>.
    /// </summary>
    public string MacAddress { get; set; } = string.Empty;

    /// <summary>
    /// How long after a wake packet the hub says "Waking…" before giving up.
    /// </summary>
    public int WakeTimeoutSeconds { get; set; } = 180;

    /// <summary>
    /// Whether Goodnight powers the Pi off after the PC. Needs passwordless
    /// <c>sudo systemctl poweroff</c> for the service's user, which <c>setup-pi.sh</c>'s
    /// user has.
    /// </summary>
    public bool PowerOffPiOnGoodnight { get; set; } = true;

    /// <summary>
    /// How long Goodnight waits after the PC accepts before powering the Pi off: enough
    /// for the kiosk to show it's happening.
    /// </summary>
    public int GoodnightDelaySeconds { get; set; } = 5;
}
