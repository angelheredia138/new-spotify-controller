using System.Runtime.InteropServices;

namespace DiscordAgent.Pc;

// The Windows display configuration API (wingdi.h / winuser.h): the same one Win+P uses.
// Structs are blittable and laid out exactly as the SDK's, so arrays of them pass
// straight through; the mode-info union is carried as opaque bytes and never read.

#pragma warning disable SA1600, CS1591 // Interop declarations mirror the SDK; its docs apply.

[StructLayout(LayoutKind.Sequential)]
internal struct Luid
{
    public uint LowPart;
    public int HighPart;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayConfigRational
{
    public uint Numerator;
    public uint Denominator;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayConfigPathSourceInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIdx;
    public uint StatusFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayConfigPathTargetInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIdx;
    public uint OutputTechnology;
    public uint Rotation;
    public uint Scaling;
    public DisplayConfigRational RefreshRate;
    public uint ScanLineOrdering;
    public int TargetAvailable;
    public uint StatusFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayConfigPathInfo
{
    public DisplayConfigPathSourceInfo SourceInfo;
    public DisplayConfigPathTargetInfo TargetInfo;
    public uint Flags;
}

/// <summary>
/// DISPLAYCONFIG_MODE_INFO: a 16-byte header and a 48-byte union, 64 bytes in all.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 64)]
internal struct DisplayConfigModeInfo
{
    public uint InfoType;
    public uint Id;
    public Luid AdapterId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DisplayConfigDeviceInfoHeader
{
    public uint Type;
    public uint Size;
    public Luid AdapterId;
    public uint Id;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct DisplayConfigTargetDeviceName
{
    public DisplayConfigDeviceInfoHeader Header;
    public uint Flags;
    public uint OutputTechnology;
    public ushort EdidManufactureId;
    public ushort EdidProductCodeId;
    public uint ConnectorInstance;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string MonitorFriendlyDeviceName;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    public string MonitorDevicePath;
}

internal static class DisplayConfig
{
    public const uint QdcAllPaths = 0x1;
    public const uint QdcOnlyActivePaths = 0x2;

    public const uint SdcTopologyExtend = 0x4;
    public const uint SdcUseSuppliedDisplayConfig = 0x20;
    public const uint SdcApply = 0x80;
    public const uint SdcSaveToDatabase = 0x200;
    public const uint SdcAllowChanges = 0x400;

    public const uint PathActive = 0x1;
    public const uint ModeIdxInvalid = 0xFFFFFFFF;

    public const uint DeviceInfoGetTargetName = 2;

    public const int ErrorSuccess = 0;
    public const int ErrorInsufficientBuffer = 122;

    [DllImport("user32.dll")]
    public static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll")]
    public static extern int QueryDisplayConfig(
        uint flags,
        ref uint pathCount,
        [Out] DisplayConfigPathInfo[] paths,
        ref uint modeCount,
        [Out] DisplayConfigModeInfo[] modes,
        IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    public static extern int SetDisplayConfig(
        uint pathCount,
        [In] DisplayConfigPathInfo[]? paths,
        uint modeCount,
        [In] DisplayConfigModeInfo[]? modes,
        uint flags);

    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigTargetDeviceName request);

    /// <summary>
    /// Reads the display configuration, retrying if a monitor came or went between
    /// sizing the buffers and filling them.
    /// </summary>
    public static (DisplayConfigPathInfo[] Paths, DisplayConfigModeInfo[] Modes) Query(uint flags)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var result = GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount);
            if (result != ErrorSuccess)
            {
                throw new System.ComponentModel.Win32Exception(result);
            }

            var paths = new DisplayConfigPathInfo[pathCount];
            var modes = new DisplayConfigModeInfo[modeCount];
            result = QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (result == ErrorSuccess)
            {
                return (paths[..(int)pathCount], modes[..(int)modeCount]);
            }

            if (result != ErrorInsufficientBuffer)
            {
                throw new System.ComponentModel.Win32Exception(result);
            }
        }

        throw new System.ComponentModel.Win32Exception(ErrorInsufficientBuffer);
    }

    /// <summary>
    /// The monitor's own name, from its EDID: "24G1WG4", "XV240Y X1".
    /// </summary>
    public static string? MonitorName(in DisplayConfigPathTargetInfo target)
    {
        var request = new DisplayConfigTargetDeviceName
        {
            Header = new DisplayConfigDeviceInfoHeader
            {
                Type = DeviceInfoGetTargetName,
                Size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>(),
                AdapterId = target.AdapterId,
                Id = target.Id
            }
        };

        return DisplayConfigGetDeviceInfo(ref request) == ErrorSuccess && !string.IsNullOrWhiteSpace(request.MonitorFriendlyDeviceName)
            ? request.MonitorFriendlyDeviceName.Trim()
            : null;
    }
}

#pragma warning restore SA1600, CS1591
