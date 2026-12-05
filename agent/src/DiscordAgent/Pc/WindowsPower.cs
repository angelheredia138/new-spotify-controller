using System.Diagnostics;
using System.Runtime.InteropServices;
using DiscordAgent.Models;

namespace DiscordAgent.Pc;

/// <summary>
/// <see cref="IPowerControl"/> for Windows. The agent runs in the user's own session,
/// which is what lets <c>LockWorkStation</c> work at all.
/// </summary>
public sealed class WindowsPower : IPowerControl
{
    /// <summary>
    /// How long a restart or shutdown waits, so the "done" reaches the Pi before the
    /// network goes down.
    /// </summary>
    private static readonly TimeSpan AnswerFirst = TimeSpan.FromMilliseconds(750);

    private readonly ILogger<WindowsPower> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowsPower"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public WindowsPower(ILogger<WindowsPower> logger)
    {
        Logger = logger;
    }

    /// <inheritdoc />
    public void Lock()
    {
        if (!LockWorkStation())
        {
            throw new PcControlException(AgentErrorCodes.Internal, "Windows refused to lock.");
        }

        Logger.LogInformation("PC locked from the hub");
    }

    /// <inheritdoc />
    public void Restart() => Schedule("/r", "Restart");

    /// <inheritdoc />
    public void ShutDown() => Schedule("/s", "Shutdown");

    /// <summary>
    /// Runs <c>shutdown.exe</c> shortly. Without <c>/f</c>: an app holding unsaved work
    /// gets Windows' usual "this app is preventing shutdown" screen rather than losing it.
    /// </summary>
    private void Schedule(string action, string what)
    {
        Logger.LogInformation("{What} requested from the hub", what);
        _ = Task.Run(async () =>
        {
            await Task.Delay(AnswerFirst);
            try
            {
                using var process = Process.Start(new ProcessStartInfo("shutdown.exe", $"{action} /t 0")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Logger.LogError(ex, "{What} failed to start", what);
            }
        });
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LockWorkStation();
}
