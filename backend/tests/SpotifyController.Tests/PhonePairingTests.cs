using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Phone;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers pairing a new phone: what runs, that it stops by itself (after the window, or
/// once a new phone has paired), and that the Pi always ends hidden.
/// </summary>
public class PhonePairingTests
{
    private const string Hci = "D8:3A:DD:00:00:01";
    private const string OldPhone = "Device 90:B7:90:00:00:01 Old Phone";
    private const string NewPhone = "Device 90:B7:90:00:00:02 New Phone";

    /// <summary>Answers like the Pi's tools and records every call.</summary>
    private sealed class FakeTools : ICommandRunner
    {
        public List<string> Calls { get; } = [];
        public string Paired { get; set; } = OldPhone;
        public string Connected { get; set; } = OldPhone;
        public CommandResult Advertise { get; set; } = new(0, "", "");

        public Task<CommandResult> RunAsync(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            var call = $"{file} {string.Join(' ', arguments)}";
            Calls.Add(call);
            return Task.FromResult(call switch
            {
                "bluetoothctl devices Paired" => new CommandResult(0, Paired + "\n", ""),
                "bluetoothctl devices Connected" => new CommandResult(0, Connected + "\n", ""),
                "ancs4linux-ctl get-all-hci" => new CommandResult(0, $"[\"{Hci}\"]\n", ""),
                _ when call.StartsWith("ancs4linux-ctl enable-advertising") => Advertise,
                _ => new CommandResult(0, "", ""),
            });
        }
    }

    private static (PhonePairing Pairing, FakeTools Tools, FakeTimeProvider Clock) Create()
    {
        var tools = new FakeTools();
        var clock = new FakeTimeProvider();
        return (new PhonePairing(tools, clock, isAvailable: true, NullLogger<PhonePairing>.Instance), tools, clock);
    }

    [Fact]
    public async Task ReportsTheConnectedPhone()
    {
        var (pairing, _, _) = Create();

        var status = await pairing.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsAvailable);
        Assert.Equal("Old Phone", status.ConnectedDevice);
        Assert.Equal(1, status.PairedCount);
        Assert.Null(status.PairingUntil);
    }

    [Fact]
    public async Task IsUnavailableOffThePi()
    {
        var pairing = new PhonePairing(new FakeTools(), TimeProvider.System, isAvailable: false, NullLogger<PhonePairing>.Instance);

        Assert.False((await pairing.GetStatusAsync(CancellationToken.None)).IsAvailable);
        await Assert.ThrowsAsync<PhonePairingException>(() => pairing.StartPairingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AdvertisesAsPcHubForTheWindow()
    {
        var (pairing, tools, clock) = Create();

        var status = await pairing.StartPairingAsync(CancellationToken.None);

        Assert.Contains($"ancs4linux-ctl enable-advertising --hci-address {Hci} --name PC Hub", tools.Calls);
        Assert.Equal(clock.GetUtcNow() + pairing.PairingWindow, status.PairingUntil);
    }

    [Fact]
    public async Task StopsByItselfAfterTheWindowAndHides()
    {
        var (pairing, tools, clock) = Create();
        await pairing.StartPairingAsync(CancellationToken.None);

        clock.Advance(pairing.PairingWindow);
        var status = await pairing.GetStatusAsync(CancellationToken.None);

        Assert.Null(status.PairingUntil);
        Assert.Contains($"ancs4linux-ctl disable-advertising --hci-address {Hci}", tools.Calls);
        Assert.Contains("bluetoothctl discoverable off", tools.Calls);
    }

    [Fact]
    public async Task StopsAsSoonAsANewPhonePairs()
    {
        var (pairing, tools, _) = Create();
        await pairing.StartPairingAsync(CancellationToken.None);

        tools.Paired = OldPhone + "\n" + NewPhone;
        var status = await pairing.GetStatusAsync(CancellationToken.None);

        Assert.Null(status.PairingUntil);
        Assert.Equal("New Phone", status.JustPaired);
        Assert.Equal(2, status.PairedCount);
        Assert.Contains("bluetoothctl discoverable off", tools.Calls);
    }

    [Fact]
    public async Task ExplainsAPermissionProblem()
    {
        var (pairing, tools, _) = Create();
        tools.Advertise = new CommandResult(1, "", "dbus.exceptions: org.freedesktop.DBus.Error.AccessDenied: rejected");

        var error = await Assert.ThrowsAsync<PhonePairingException>(() => pairing.StartPairingAsync(CancellationToken.None));

        Assert.Contains("setup-phone.sh", error.Message);
    }

    [Fact]
    public void ParsesDeviceLines()
    {
        var devices = PhonePairing.ParseDevices("Device 90:B7:90:00:00:01 Sam’s iPhone\r\nnoise\nDevice 90:B7:90:00:00:02\n");

        Assert.Equal([("90:B7:90:00:00:01", "Sam’s iPhone"), ("90:B7:90:00:00:02", "90:B7:90:00:00:02")], devices);
    }
}
