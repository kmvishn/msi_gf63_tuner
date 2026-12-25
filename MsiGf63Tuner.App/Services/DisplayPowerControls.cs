// This file is part of YAMDCC (Yet Another MSI Dragon Center Clone).
// Copyright © Sparronator9999 and Contributors 2023-2025.
//
// YAMDCC is free software: you can redistribute it and/or modify it
// under the terms of the GNU General Public License as published by the Free
// Software Foundation, either version 3 of the License, or (at your option)
// any later version.
//
// YAMDCC is distributed in the hope that it will be useful, but
// WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY
// or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for
// more details.
//
// You should have received a copy of the GNU General Public License along with
// YAMDCC. If not, see <https://www.gnu.org/licenses/>.

using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MsiGf63Tuner.Common;

namespace MsiGf63Tuner.App;

internal sealed class BatteryHealthSnapshot
{
    public uint DesignedCapacityMWh { get; set; }
    public uint FullChargedCapacityMWh { get; set; }
    public uint CycleCount { get; set; }
    public double HealthPercent =>
        DesignedCapacityMWh > 0 ? Math.Min(100.0, FullChargedCapacityMWh * 100.0 / DesignedCapacityMWh) : 0.0;
    public bool Valid => DesignedCapacityMWh > 0 && FullChargedCapacityMWh > 0;
}

internal sealed class CpuPowerSnapshot
{
    public bool Available { get; set; }
    public bool IsAc { get; set; }
    public int PCoreEpp { get; set; }
    public int ECoreEpp { get; set; }
    public int BoostMode { get; set; } // 0=Disabled, 1=Enabled, 2=Aggressive, 3=Eff.En, 4=Eff.Aggr
    public string OverlayLabel { get; set; } = "";
}

internal sealed class DisplayPowerSettings
{
    public bool AutoHzOnPower { get; set; }
    public int AcRefreshHz { get; set; } = 144;
    public int DcRefreshHz { get; set; } = 60;
}

/// <summary>
/// Lightweight, zero-WMI, zero-driver helpers for v3.0:
/// 1. Display refresh-rate switching (60 Hz ↔ 144 Hz) via user32.dll.
/// 2. Hybrid CPU EPP (P-core / E-core) &amp; Turbo Boost Mode via powrprof.dll.
/// 3. Battery design/full capacity &amp; health % via IOCTL_BATTERY_QUERY_INFORMATION.
/// </summary>
internal static class DisplayPowerControls
{
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int DM_DISPLAYFREQUENCY = 0x00400000;
    private const int CDS_UPDATEREGISTRY = 0x00000001;
    private const int DISP_CHANGE_SUCCESSFUL = 0;

    private static readonly Guid SUB_PROCESSOR = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid PERFEPP = new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863");
    private static readonly Guid PERFEPP1 = new("36687f9e-e3a5-4dbf-b1dc-15eb381c6864");
    private static readonly Guid PERFBOOSTMODE = new("be337238-0d82-4146-a960-4f3749d470c7");

    // Windows 11 Power Mode overlay GUIDs (match Settings > System > Power & Battery)
    public static readonly Guid OverlayBestEfficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    public static readonly Guid OverlayBalanced = Guid.Empty;
    public static readonly Guid OverlayBestPerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    private static readonly Guid GUID_DEVCLASS_BATTERY = new("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
    private const uint DIGCF_PRESENT = 0x02;
    private const uint DIGCF_DEVICEINTERFACE = 0x10;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint IOCTL_BATTERY_QUERY_TAG = 0x00294040;
    private const uint IOCTL_BATTERY_QUERY_INFORMATION = 0x00294044;

    private static readonly string SettingsPath = Path.Combine(Paths.Data, "display_power.ini");

    public static readonly string[] BoostModeLabels =
    [
        "Disabled",
        "Enabled",
        "Aggressive",
        "Efficient Enabled",
        "Efficient Aggressive",
    ];

    #region Display Refresh Rate (user32.dll)

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsW(ref DEVMODEW lpDevMode, int dwFlags);

    public static int GetCurrentRefreshRateHz()
    {
        DEVMODEW dm = new() { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
        return EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref dm) ? dm.dmDisplayFrequency : 0;
    }

    public static int[] GetSupportedRefreshRates()
    {
        DEVMODEW cur = new() { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
        if (!EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref cur))
        {
            return [];
        }

        HashSet<int> rates = [];
        DEVMODEW mode = new() { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
        int idx = 0;
        while (EnumDisplaySettingsW(null, idx++, ref mode))
        {
            if (mode.dmPelsWidth == cur.dmPelsWidth &&
                mode.dmPelsHeight == cur.dmPelsHeight &&
                mode.dmBitsPerPel == cur.dmBitsPerPel &&
                mode.dmDisplayFrequency > 0)
            {
                rates.Add(mode.dmDisplayFrequency);
            }
        }
        return rates.OrderBy(r => r).ToArray();
    }

    public static DeviceToggleResult SetRefreshRateHz(int targetHz)
    {
        DEVMODEW dm = new() { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
        if (!EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref dm))
        {
            return new DeviceToggleResult { Success = false, Message = "Display query failed" };
        }
        if (dm.dmDisplayFrequency == targetHz)
        {
            return new DeviceToggleResult { Success = true, Message = $"{targetHz} Hz active" };
        }

        dm.dmDisplayFrequency = targetHz;
        dm.dmFields = DM_DISPLAYFREQUENCY;
        int rc = ChangeDisplaySettingsW(ref dm, CDS_UPDATEREGISTRY);
        return rc == DISP_CHANGE_SUCCESSFUL
            ? new DeviceToggleResult { Success = true, Message = $"{targetHz} Hz" }
            : new DeviceToggleResult { Success = false, Message = $"Mode rejected ({rc})" };
    }

    #endregion

    #region Hybrid CPU EPP & Boost Mode (powrprof.dll)

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetEffectiveOverlayScheme(out Guid effectiveOverlayGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveOverlayScheme(Guid overlaySchemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint dcValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint dcValueIndex);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static bool TryGetActiveScheme(out Guid scheme)
    {
        scheme = Guid.Empty;
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
            {
                return false;
            }
            scheme = Marshal.PtrToStructure<Guid>(ptr);
            return true;
        }
        finally
        {
            if (ptr != IntPtr.Zero) LocalFree(ptr);
        }
    }

    public static string GetEffectiveOverlayLabel()
    {
        try
        {
            if (PowerGetEffectiveOverlayScheme(out Guid ov) != 0)
            {
                return "";
            }
            if (ov == OverlayBestEfficiency) return "Eff";
            if (ov == OverlayBestPerformance) return "Perf";
            if (ov == OverlayBalanced) return "Bal";
            return "Custom";
        }
        catch
        {
            return "";
        }
    }

    public static CpuPowerSnapshot QueryCpuPower(bool? isAcOverride = null)
    {
        bool isAc = isAcOverride ?? (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online);
        if (!TryGetActiveScheme(out Guid scheme))
        {
            return new CpuPowerSnapshot { Available = false, IsAc = isAc };
        }

        Guid sub = SUB_PROCESSOR;
        Guid eppP = PERFEPP;
        Guid eppE = PERFEPP1;
        Guid boost = PERFBOOSTMODE;

        uint ReadVal(ref Guid setting)
        {
            uint rc = isAc
                ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out uint v)
                : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out v);
            return rc == 0 ? v : 0;
        }

        return new CpuPowerSnapshot
        {
            Available = true,
            IsAc = isAc,
            PCoreEpp = (int)Math.Min(100u, ReadVal(ref eppP)),
            ECoreEpp = (int)Math.Min(100u, ReadVal(ref eppE)),
            BoostMode = (int)Math.Min((uint)(BoostModeLabels.Length - 1), ReadVal(ref boost)),
            OverlayLabel = GetEffectiveOverlayLabel(),
        };
    }

    public static DeviceToggleResult SetCpuPower(
        int pCoreEpp,
        int eCoreEpp,
        int boostMode,
        bool? isAcOverride = null,
        Guid? overlayOverride = null)
    {
        bool isAc = isAcOverride ?? (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online);
        if (!TryGetActiveScheme(out Guid scheme))
        {
            return new DeviceToggleResult { Success = false, Message = "No active power scheme" };
        }

        uint pVal = (uint)Math.Max(0, Math.Min(100, pCoreEpp));
        uint eVal = (uint)Math.Max(0, Math.Min(100, eCoreEpp));
        uint bVal = (uint)Math.Max(0, Math.Min(BoostModeLabels.Length - 1, boostMode));

        // Sync Windows 11 Power Mode overlay first so it does not silently override PERFEPP.
        if (overlayOverride.HasValue)
        {
            try { _ = PowerSetActiveOverlayScheme(overlayOverride.Value); }
            catch { }
        }

        Guid sub = SUB_PROCESSOR;
        Guid eppP = PERFEPP;
        Guid eppE = PERFEPP1;
        Guid boost = PERFBOOSTMODE;

        uint r1, r2, r3;
        if (isAc)
        {
            r1 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref eppP, pVal);
            r2 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref eppE, eVal);
            r3 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref boost, bVal);
        }
        else
        {
            r1 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref eppP, pVal);
            r2 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref eppE, eVal);
            r3 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref boost, bVal);
        }
        uint r4 = PowerSetActiveScheme(IntPtr.Zero, ref scheme);

        if (r1 != 0 || r2 != 0 || r3 != 0 || r4 != 0)
        {
            return new DeviceToggleResult { Success = false, Message = $"Power API err ({r1}/{r2}/{r3}/{r4})" };
        }

        string slot = isAc ? "AC" : "DC";
        return new DeviceToggleResult
        {
            Success = true,
            Message = $"{slot}: EPP {pVal}/{eVal} • {BoostModeLabels[bVal]}",
        };
    }

    #endregion

    #region Battery Health Reader (Zero-WMI IOCTL)

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_QUERY_INFORMATION
    {
        public uint BatteryTag;
        public int InformationLevel;
        public int AtRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_INFORMATION
    {
        public uint Capabilities;
        public byte Technology;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public byte[] Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] Chemistry;
        public uint DesignedCapacity;
        public uint FullChargedCapacity;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
        public uint CriticalBias;
        public uint CycleCount;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(
        ref Guid classGuid, string enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid,
        uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize,
        out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice, uint dwIoControlCode,
        ref uint lpInBuffer, uint nInBufferSize,
        out uint lpOutBuffer, uint nOutBufferSize,
        out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice, uint dwIoControlCode,
        ref BATTERY_QUERY_INFORMATION lpInBuffer, uint nInBufferSize,
        out BATTERY_INFORMATION lpOutBuffer, uint nOutBufferSize,
        out uint lpBytesReturned, IntPtr lpOverlapped);

    public static BatteryHealthSnapshot QueryBatteryHealth()
    {
        Guid batGuid = GUID_DEVCLASS_BATTERY;
        IntPtr hDevInfo = SetupDiGetClassDevsW(ref batGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (hDevInfo == IntPtr.Zero || hDevInfo == new IntPtr(-1))
        {
            return new BatteryHealthSnapshot();
        }

        try
        {
            SP_DEVICE_INTERFACE_DATA did = new() { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref batGuid, 0, ref did))
            {
                return new BatteryHealthSnapshot();
            }

            SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref did, IntPtr.Zero, 0, out uint reqSize, IntPtr.Zero);
            if (reqSize == 0)
            {
                return new BatteryHealthSnapshot();
            }

            IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
            try
            {
                Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref did, detailBuf, reqSize, out _, IntPtr.Zero))
                {
                    return new BatteryHealthSnapshot();
                }

                string path = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4));
                if (string.IsNullOrEmpty(path))
                {
                    return new BatteryHealthSnapshot();
                }

                using SafeFileHandle hBat = CreateFileW(
                    path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (hBat.IsInvalid)
                {
                    return new BatteryHealthSnapshot();
                }

                uint waitMs = 0;
                if (!DeviceIoControl(hBat, IOCTL_BATTERY_QUERY_TAG, ref waitMs, 4, out uint tag, 4, out _, IntPtr.Zero) || tag == 0)
                {
                    return new BatteryHealthSnapshot();
                }

                BATTERY_QUERY_INFORMATION bqi = new()
                {
                    BatteryTag = tag,
                    InformationLevel = 0, // BatteryInformation
                };
                if (!DeviceIoControl(
                    hBat, IOCTL_BATTERY_QUERY_INFORMATION,
                    ref bqi, (uint)Marshal.SizeOf<BATTERY_QUERY_INFORMATION>(),
                    out BATTERY_INFORMATION bi, (uint)Marshal.SizeOf<BATTERY_INFORMATION>(),
                    out _, IntPtr.Zero))
                {
                    return new BatteryHealthSnapshot();
                }

                return new BatteryHealthSnapshot
                {
                    DesignedCapacityMWh = bi.DesignedCapacity,
                    FullChargedCapacityMWh = bi.FullChargedCapacity,
                    CycleCount = bi.CycleCount,
                };
            }
            finally
            {
                Marshal.FreeHGlobal(detailBuf);
            }
        }
        catch
        {
            return new BatteryHealthSnapshot();
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hDevInfo);
        }
    }

    public static string FormatRuntimeEta(PowerStatus ps, double? dischargeWatts, BatteryHealthSnapshot health)
    {
        if (ps is null || (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0)
        {
            return "";
        }

        if (ps.BatteryLifeRemaining > 0)
        {
            TimeSpan ts = TimeSpan.FromSeconds(ps.BatteryLifeRemaining);
            return $"{(int)ts.TotalHours}h {ts.Minutes:00}m";
        }

        if (ps.PowerLineStatus == PowerLineStatus.Offline &&
            dischargeWatts.HasValue && dischargeWatts.Value > 1.0 &&
            health is { Valid: true } &&
            ps.BatteryLifePercent is > 0f and <= 1f)
        {
            double remainingWh = (health.FullChargedCapacityMWh / 1000.0) * ps.BatteryLifePercent;
            double hours = remainingWh / dischargeWatts.Value;
            if (hours is > 0 and < 48)
            {
                TimeSpan ts = TimeSpan.FromHours(hours);
                return $"~{(int)ts.TotalHours}h {ts.Minutes:00}m";
            }
        }

        return "";
    }

    #endregion

    #region Settings Persistence

    public static DisplayPowerSettings LoadSettings()
    {
        DisplayPowerSettings s = new();
        if (!File.Exists(SettingsPath))
        {
            return s;
        }
        try
        {
            foreach (string raw in File.ReadAllLines(SettingsPath, Encoding.UTF8))
            {
                int idx = raw.IndexOf('=');
                if (idx <= 0) continue;
                string k = raw.Substring(0, idx).Trim();
                string v = raw.Substring(idx + 1).Trim();
                switch (k)
                {
                    case "AutoHzOnPower":
                        s.AutoHzOnPower = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "AcRefreshHz":
                        if (int.TryParse(v, out int ac) && ac is >= 48 and <= 480) s.AcRefreshHz = ac;
                        break;
                    case "DcRefreshHz":
                        if (int.TryParse(v, out int dc) && dc is >= 48 and <= 480) s.DcRefreshHz = dc;
                        break;
                }
            }
        }
        catch { }
        return s;
    }

    public static void SaveSettings(DisplayPowerSettings s)
    {
        try
        {
            string dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string[] lines =
            [
                $"AutoHzOnPower={(s.AutoHzOnPower ? "1" : "0")}",
                $"AcRefreshHz={s.AcRefreshHz}",
                $"DcRefreshHz={s.DcRefreshHz}",
            ];
            File.WriteAllLines(SettingsPath, lines, Encoding.UTF8);
        }
        catch { }
    }

    #endregion
}
