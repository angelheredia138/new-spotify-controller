using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DiscordAgent.Audio;

/// <summary>
/// Mutes and unmutes Discord's own audio, the way the per-app mute in Windows' Volume
/// Mixer does.
/// </summary>
public interface IDiscordAudioSessions
{
    /// <summary>
    /// Mutes Discord's ringtone: every session, on every output device, of the process
    /// that plays Discord's sounds, where not already muted.
    /// </summary>
    /// <param name="spareCallAudio">
    /// The user is in a call. If the sound-playing process can't be told apart from the
    /// one carrying call audio, nothing is muted rather than the call.
    /// </param>
    /// <returns>The keys of the sessions this call muted; sessions muted before are left out.</returns>
    IReadOnlyList<string> MuteRinging(bool spareCallAudio);

    /// <summary>
    /// Unmutes the Discord sessions with these keys, where they still exist.
    /// </summary>
    /// <param name="keys">Keys from <see cref="MuteRinging"/>.</param>
    void Unmute(IReadOnlyCollection<string> keys);
}

/// <summary>
/// <see cref="IDiscordAudioSessions"/> over Windows Core Audio: every active render
/// endpoint, every session on it that belongs to Discord's sound player, muted through
/// <c>ISimpleAudioVolume</c>.
/// <para>
/// Discord is Chromium-based, and its audio is split by process (measured live,
/// 2026-11-27): the ringtone, notification pings and join sounds play from the
/// <c>--utility-sub-type=audio.mojom.AudioService</c> utility process, while call voice
/// comes from the renderer, where Discord's voice engine runs. Muting only the audio
/// service silences a ring without touching a call in progress. If no such process is
/// found (a future Discord that plays audio differently), every Discord session is
/// muted instead, and only when the user isn't in a call.
/// </para>
/// <para>
/// A session's key is its device ID plus its session identifier, which names the app's
/// executable rather than the process. That keeps a key valid across a Discord restart,
/// so a mute left behind by an agent crash can still be undone at the next start.
/// </para>
/// <para>
/// Discord plays the ringtone on more than one device at once (two were seen live,
/// 2026-11-27), which is why every endpoint is walked, not just the default.
/// </para>
/// </summary>
public sealed class CoreAudioDiscordSessions : IDiscordAudioSessions
{
    private static readonly HashSet<string> DiscordProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Discord",
        "DiscordPTB",
        "DiscordCanary"
    };

    private readonly ILogger<CoreAudioDiscordSessions> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CoreAudioDiscordSessions"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    public CoreAudioDiscordSessions(ILogger<CoreAudioDiscordSessions> logger)
    {
        Logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> MuteRinging(bool spareCallAudio)
    {
        var soundPlayers = FindSoundPlayers();
        if (soundPlayers.Count == 0 && spareCallAudio)
        {
            Logger.LogInformation("Discord's sound player could not be identified; not muting during a call");
            return Array.Empty<string>();
        }

        var muted = new List<string>();
        ForEachDiscordSession(soundPlayers, (key, volume) =>
        {
            var context = Guid.Empty;
            if (volume.GetMute(out var already) == 0 && !already && volume.SetMute(true, ref context) == 0)
            {
                muted.Add(key);
            }
        });

        return muted;
    }

    /// <inheritdoc />
    public void Unmute(IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0)
        {
            return;
        }

        var wanted = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        ForEachDiscordSession(FindSoundPlayers(), (key, volume) =>
        {
            var context = Guid.Empty;
            if (wanted.Contains(key))
            {
                volume.SetMute(false, ref context);
            }
        });
    }

    /// <summary>
    /// The IDs of Discord's audio-service processes, from their command lines. Empty if
    /// none is running or the command lines can't be read.
    /// </summary>
    private HashSet<int> FindSoundPlayers()
    {
        var pids = new HashSet<int>();
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name LIKE 'Discord%.exe'");
            using var results = searcher.Get();
            foreach (var process in results)
            {
                using (process)
                {
                    if (process["CommandLine"] is string commandLine
                        && commandLine.Contains(AudioServiceSwitch, StringComparison.OrdinalIgnoreCase))
                    {
                        pids.Add(Convert.ToInt32(process["ProcessId"], System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or COMException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Could not read Discord's process command lines");
        }

        return pids;
    }

    private const string AudioServiceSwitch = "--utility-sub-type=audio.mojom.AudioService";

    /// <param name="soundPlayers">Only sessions of these processes; every Discord session when empty.</param>
    /// <param name="action">Called with each session's key and volume control.</param>
    private void ForEachDiscordSession(HashSet<int> soundPlayers, Action<string, ISimpleAudioVolume> action)
    {
        bool Matches(int pid) => soundPlayers.Count > 0 ? soundPlayers.Contains(pid) : IsDiscord(pid);
        ForEachSession(Matches, action);
    }

    private void ForEachSession(Func<int, bool> matches, Action<string, ISimpleAudioVolume> action)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(EDataFlowRender, DeviceStateActive, out var devices));
            devices.GetCount(out var deviceCount);

            for (var d = 0; d < deviceCount; d++)
            {
                if (devices.Item(d, out var device) != 0)
                {
                    continue;
                }

                try
                {
                    VisitDevice(device, matches, action);
                }
                catch (COMException ex)
                {
                    // An endpoint unplugged mid-walk, or one that refuses session access.
                    Logger.LogDebug(ex, "Skipped an audio device");
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }

            Marshal.ReleaseComObject(devices);
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static void VisitDevice(IMMDevice device, Func<int, bool> matches, Action<string, ISimpleAudioVolume> action)
    {
        device.GetId(out var deviceId);
        var managerId = typeof(IAudioSessionManager2).GUID;
        Marshal.ThrowExceptionForHR(device.Activate(ref managerId, ClsctxAll, IntPtr.Zero, out var managerObject));
        var manager = (IAudioSessionManager2)managerObject;

        try
        {
            Marshal.ThrowExceptionForHR(manager.GetSessionEnumerator(out var sessions));
            sessions.GetCount(out var count);

            for (var i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var session) != 0)
                {
                    continue;
                }

                try
                {
                    var control = (IAudioSessionControl2)session;
                    if (control.GetProcessId(out var pid) != 0 || pid == 0 || !matches(pid)
                        || control.GetSessionIdentifier(out var sessionId) != 0)
                    {
                        continue;
                    }

                    action($"{deviceId}|{sessionId}", (ISimpleAudioVolume)session);
                }
                finally
                {
                    Marshal.ReleaseComObject(session);
                }
            }

            Marshal.ReleaseComObject(sessions);
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private static bool IsDiscord(int pid)
    {
        if (pid == 0)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            return DiscordProcesses.Contains(process.ProcessName);
        }
        catch (ArgumentException)
        {
            return false; // exited
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private const int EDataFlowRender = 0;
    private const int DeviceStateActive = 1;
    private const int ClsctxAll = 23;

    // Core Audio interop. Only the members used are typed; the rest are vtable
    // placeholders, in order, so the used ones land in the right slots. IIDs are from
    // the Windows SDK's mmdeviceapi.h and audiopolicy.h / audioclient.h.

    // Not sealed: the cast to IMMDeviceEnumerator is a COM QueryInterface, which the
    // compiler refuses for a sealed class that doesn't implement the interface.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
#pragma warning disable S3260
    private class MMDeviceEnumeratorCom
#pragma warning restore S3260
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);

        [PreserveSig]
        int OpenPropertyStore(int access, out IntPtr store);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig]
        int GetAudioSessionControl(IntPtr groupingParam, int flags, out IntPtr control);

        [PreserveSig]
        int GetSimpleAudioVolume(IntPtr groupingParam, int flags, out IntPtr volume);

        [PreserveSig]
        int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid groupingParam);
        [PreserveSig] int SetGroupingParam(IntPtr groupingParam, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);

        [PreserveSig]
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);

        [PreserveSig] int GetSessionInstanceIdentifier(IntPtr id);

        [PreserveSig]
        int GetProcessId(out int pid);
    }

    /// <summary>
    /// Note the IID: <c>…-6DA47EF883D8</c>, checked against audioclient.h. A wrong one
    /// fails every QueryInterface with E_NOINTERFACE while the other session interfaces
    /// still work, which looks like Discord refusing rather than a typo.
    /// </summary>
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig]
        int SetMasterVolume(float level, ref Guid context);

        [PreserveSig]
        int GetMasterVolume(out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
