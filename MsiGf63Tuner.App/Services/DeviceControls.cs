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

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MsiGf63Tuner.Common;

namespace MsiGf63Tuner.App;

internal sealed class GpuDeviceState
{
    public bool Found { get; set; }
    public string InstanceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public bool IsEnabled { get; set; }
    public int ErrorCode { get; set; }
    public int EnabledDisplayCount { get; set; }
}

internal sealed class NetTelemetrySnapshot
{
    public bool Connected { get; set; }
    public string Kind { get; set; } = "NET";
    public string AdapterName { get; set; } = "";
    public long LinkSpeedMbps { get; set; }
    public double RxBytesPerSec { get; set; }
    public double TxBytesPerSec { get; set; }
    public string Tooltip { get; set; } = "";
}

internal sealed class DeviceToggleResult
{
    public bool Success { get; set; }
    public bool RebootRequired { get; set; }
    public string Message { get; set; } = "";
}

internal sealed class DgpuWakeProcess
{
    public int Pid { get; set; }
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
    public double MemoryMB { get; set; }
}

internal sealed class DgpuPowerNode
{
    public string Label { get; set; } = "";
    public int PowerState { get; set; } // 1=D0, 2=D1, 3=D2, 4=D3, 0=Unknown

    public string StateText => PowerState switch
    {
        1 => "D0 (ON)",
        2 => "D1",
        3 => "D2",
        >= 4 => "D3 (SLEEP)",
        _ => "?",
    };
}

internal sealed class DgpuPowerChainState
{
    public List<DgpuPowerNode> Nodes { get; } = [];
    public bool AllInD3 => Nodes.Count > 0 && Nodes.All(n => n.PowerState >= 4);
    public bool AnyD0 => Nodes.Any(n => n.PowerState == 1);

    public string FormatTooltip()
    {
        if (Nodes.Count == 0)
        {
            return "";
        }
        StringBuilder sb = new();
        sb.AppendLine("PCIe Power Chain (zero-wake):");
        // Print root port first (e.g. PEG10 -> Upstream -> Downstream -> Arc A370M)
        for (int i = Nodes.Count - 1; i >= 0; i--)
        {
            DgpuPowerNode n = Nodes[i];
            sb.Append("• ").Append(n.Label).Append(": ").Append(n.StateText);
            if (i > 0) sb.AppendLine();
        }
        return sb.ToString();
    }
}

/// <summary>
/// Lightweight live network throughput reader (zero WMI) using
/// <see cref="NetworkInterface"/> IPv4 statistics deltas.
/// </summary>
internal sealed class NetTelemetryReader
{
    private long _prevRxBytes;
    private long _prevTxBytes;
    private long _prevStamp;
    private string _prevKey = "";

    private static readonly string[] IgnoredNetKeywords =
    [
        "Bluetooth",
        "Virtual",
        "TAP-",
        "Hyper-V",
        "WAN Miniport",
        "LightWeight Filter",
        "QoS Packet Scheduler",
        "Filter Driver",
        "Tailscale",
        "ZeroTier",
        "Wintun",
        "Npcap",
        "VMware",
        "VirtualBox",
    ];

    private static bool IsIgnoredNetInterface(string name, string desc)
    {
        for (int i = 0; i < IgnoredNetKeywords.Length; i++)
        {
            string kw = IgnoredNetKeywords[i];
            if (desc.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    public NetTelemetrySnapshot Read()
    {
        long totalRx = 0;
        long totalTx = 0;
        NetworkInterface primary = null;
        string primaryKind = "NET";
        long primarySpeedMbps = 0;
        List<string> tipLines = [];

        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback
                    or NetworkInterfaceType.Tunnel
                    or NetworkInterfaceType.Unknown)
                {
                    continue;
                }

                string name = ni.Name ?? "";
                string desc = ni.Description ?? "";
                if (IsIgnoredNetInterface(name, desc))
                {
                    continue;
                }

                long rx = 0, tx = 0;
                try
                {
                    IPv4InterfaceStatistics stats = ni.GetIPv4Statistics();
                    rx = stats.BytesReceived;
                    tx = stats.BytesSent;
                }
                catch { continue; }

                totalRx += rx;
                totalTx += tx;

                string kind = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                    ? "WIFI"
                    : (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "ETH" : "NET");

                long speedMbps = GetMbps(ni.Speed);

                bool better = primary is null
                    || (primarySpeedMbps == 0 && speedMbps > 0)
                    || (speedMbps > 0 && primaryKind != "ETH" && kind == "ETH")
                    || (primaryKind == kind && speedMbps > primarySpeedMbps);
                if (better)
                {
                    primary = ni;
                    primaryKind = kind;
                    primarySpeedMbps = speedMbps;
                }

                string ip = "";
                try
                {
                    ip = ni.GetIPProperties().UnicastAddresses
                        .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork)?
                        .Address.ToString() ?? "";
                }
                catch { }

                string spdStr = DeviceControls.FormatLinkSpeed(speedMbps);
                string ipPart = string.IsNullOrEmpty(ip) ? "" : $" • {ip}";
                tipLines.Add($"{ni.Name} ({spdStr}{ipPart})\n  {desc}\n  RX: {FormatBytes(rx)}  TX: {FormatBytes(tx)}");
            }
        }
        catch { }

        long now = Stopwatch.GetTimestamp();
        string key = primary?.Id ?? "";
        double rxRate = 0;
        double txRate = 0;

        if (_prevStamp != 0 && key == _prevKey && primary is not null)
        {
            double elapsed = (double)(now - _prevStamp) / Stopwatch.Frequency;
            if (elapsed > 0.15)
            {
                long dRx = totalRx - _prevRxBytes;
                long dTx = totalTx - _prevTxBytes;
                if (dRx > 0) rxRate = dRx / elapsed;
                if (dTx > 0) txRate = dTx / elapsed;
            }
        }

        _prevRxBytes = totalRx;
        _prevTxBytes = totalTx;
        _prevStamp = now;
        _prevKey = key;

        if (primary is null)
        {
            return new NetTelemetrySnapshot
            {
                Connected = false,
                Tooltip = "No active network link.",
            };
        }

        return new NetTelemetrySnapshot
        {
            Connected = true,
            Kind = primaryKind,
            AdapterName = primary.Name ?? primaryKind,
            LinkSpeedMbps = GetMbps(primary.Speed),
            RxBytesPerSec = rxRate,
            TxBytesPerSec = txRate,
            Tooltip = string.Join("\n", tipLines),
        };
    }

    public static string FormatRate(double bytesPerSec)
    {
        if (bytesPerSec < 1024)
        {
            return "0 KB/s";
        }
        double kb = bytesPerSec / 1024.0;
        if (kb < 1024)
        {
            return kb < 100 ? $"{kb:F1} KB/s" : $"{kb:F0} KB/s";
        }
        double mb = kb / 1024.0;
        return mb < 100 ? $"{mb:F1} MB/s" : $"{mb:F0} MB/s";
    }

    private static long GetMbps(long bps) =>
        bps > 0 && bps < 1_000_000_000_000L ? Math.Max(1, bps / 1_000_000L) : 0;

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:F0} KB";
        }
        if (bytes < 1024L * 1024 * 1024)
        {
            return $"{bytes / (1024.0 * 1024):F1} MB";
        }
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }
}

/// <summary>
/// Queries and toggles the discrete GPU (via <c>pnputil.exe</c>) for the
/// Sensor HUD quick-control module.
/// </summary>
internal static class DeviceControls
{
    private const int CmProbDisabled = 22;
    private const int PnpTimeoutMs = 15000;
    private const string GpuPrefsKeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private static readonly string EcoBackupPath = Path.Combine(Paths.Data, "dgpu_eco_backup.tsv");

    private static readonly HashSet<string> SystemProcs = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "csrss", "smss", "wininit", "winlogon", "services", "lsass", "dwm",
    };

    private static readonly Regex GpuPrefRegex = new(@"GpuPreference=\d+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ProcMemNameRegex = new(@"^pid_(\d+)_(luid_0x[0-9a-fA-F]+_0x[0-9a-fA-F]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    #region CfgMgr32 zero-wake power-state interop
    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    private static readonly DEVPROPKEY DevPkeyPowerData = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 32,
    };

    private static readonly DEVPROPKEY DevPkeyParent = new()
    {
        fmtid = new Guid("4340A6C5-93FA-4706-972C-7B648008A5A7"),
        pid = 8,
    };

    private static readonly DEVPROPKEY DevPkeyFriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14,
    };

    private static readonly DEVPROPKEY DevPkeyDeviceDesc = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 2,
    };

    private const uint CmLocateDevNodeNormal = 0x00000000;
    private const int CrSuccess = 0;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        ref DEVPROPKEY PropertyKey,
        out uint PropertyType,
        byte[] PropertyBuffer,
        ref uint PropertyBufferSize,
        uint ulFlags);

    /// <summary>
    /// Reads the cached kernel PCIe D-state chain from the dGPU up to its CPU
    /// root port (e.g. Arc A370M -&gt; 4FA4 -&gt; 4FA1 -&gt; PEG10) via cfgmgr32.
    /// Zero WMI, &lt;0.2 ms, never wakes the GPU.
    /// </summary>
    public static DgpuPowerChainState QueryDgpuPowerChain(string gpuInstanceId)
    {
        DgpuPowerChainState chain = new();
        if (string.IsNullOrWhiteSpace(gpuInstanceId))
        {
            return chain;
        }

        string currentId = gpuInstanceId;
        for (int hop = 0; hop < 4 && !string.IsNullOrWhiteSpace(currentId) &&
            currentId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase); hop++)
        {
            if (CM_Locate_DevNodeW(out uint devInst, currentId, CmLocateDevNodeNormal) != CrSuccess)
            {
                break;
            }

            int pstate = ReadDevNodePowerState(devInst);
            string desc = ReadDevNodeString(devInst, DevPkeyFriendlyName);
            if (string.IsNullOrWhiteSpace(desc))
            {
                desc = ReadDevNodeString(devInst, DevPkeyDeviceDesc);
            }

            Match dm = PciDevRegex.Match(currentId);
            string devHex = dm.Success ? dm.Groups[1].Value : "";
            string label = FormatNodeLabel(desc, devHex, hop);

            chain.Nodes.Add(new DgpuPowerNode
            {
                Label = label,
                PowerState = pstate,
            });

            currentId = ReadDevNodeString(devInst, DevPkeyParent);
        }

        return chain;
    }

    private static int ReadDevNodePowerState(uint devInst)
    {
        DEVPROPKEY key = DevPkeyPowerData;
        uint size = 64;
        byte[] buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out _, buf, ref size, 0) != CrSuccess || size < 8)
        {
            return 0;
        }
        return (int)BitConverter.ToUInt32(buf, 4);
    }

    private static string ReadDevNodeString(uint devInst, DEVPROPKEY key)
    {
        uint size = 512;
        byte[] buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out _, buf, ref size, 0) != CrSuccess || size < 2)
        {
            return "";
        }
        int len = (int)Math.Min(size, (uint)buf.Length);
        return Encoding.Unicode.GetString(buf, 0, len).TrimEnd('\0');
    }

    private static string FormatNodeLabel(string desc, string devHex, int hop)
    {
        if (hop == 0)
        {
            return FormatShortGpuName(desc);
        }
        if (desc.IndexOf("PEG10", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return string.IsNullOrEmpty(devHex) ? "PEG10" : $"PEG10 ({devHex})";
        }
        if (desc.IndexOf("Upstream", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return string.IsNullOrEmpty(devHex) ? "Upstream" : $"Upstream ({devHex})";
        }
        if (desc.IndexOf("Downstream", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return string.IsNullOrEmpty(devHex) ? "Downstream" : $"Downstream ({devHex})";
        }
        return string.IsNullOrEmpty(devHex) ? desc : $"{desc} ({devHex})";
    }
    #endregion

    private static readonly Regex PciDevRegex = new(@"DEV_([0-9A-Fa-f]{4})", RegexOptions.Compiled);
    private static readonly string[] KnownDiscreteDevIds = ["5693"]; // Intel Arc A370M

    private static readonly string[] DiscreteMarkers =
    [
        "Arc",
        "RTX",
        "GTX",
        "GeForce",
        "Quadro",
        "NVIDIA",
        "Radeon RX",
        "Radeon Pro",
    ];

    private static readonly string[] IntegratedMarkers =
    [
        "Basic Display",
        "Basic Render",
        "Iris",
        "UHD",
        "HD Graphics",
    ];

    private static string PnPUtilPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "pnputil.exe");

    public static GpuDeviceState QueryDiscreteGpu(IEnumerable<uint> knownDiscreteDeviceIds = null)
    {
        HashSet<string> knownDevs = new(KnownDiscreteDevIds, StringComparer.OrdinalIgnoreCase);
        if (knownDiscreteDeviceIds is not null)
        {
            foreach (uint id in knownDiscreteDeviceIds)
            {
                if (id != 0)
                {
                    knownDevs.Add(id.ToString("X4", CultureInfo.InvariantCulture));
                }
            }
        }

        List<(string Id, string Name, int ErrorCode)> devices = [];
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT DeviceID, Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass = 'Display'");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string id = obj["DeviceID"] as string ?? "";
                    string name = obj["Name"] as string ?? "";
                    int err = obj["ConfigManagerErrorCode"] is null
                        ? 0
                        : Convert.ToInt32(obj["ConfigManagerErrorCode"], CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        devices.Add((id, name, err));
                    }
                }
            }
        }
        catch
        {
            return new GpuDeviceState { Found = false };
        }

        int enabledCount = devices.Count(d => d.ErrorCode == 0 &&
            d.Name.IndexOf("Basic Render", StringComparison.OrdinalIgnoreCase) < 0);

        // Priority 1: known PCI device ID (e.g. Arc A370M 0x5693 or DXGI-reported dGPU)
        var match = devices.FirstOrDefault(d =>
        {
            Match m = PciDevRegex.Match(d.Id);
            return m.Success && knownDevs.Contains(m.Groups[1].Value);
        });

        // Priority 2: discrete vendor/model marker heuristic
        if (string.IsNullOrEmpty(match.Id))
        {
            match = devices.FirstOrDefault(d =>
                !IntegratedMarkers.Any(ig => d.Name.IndexOf(ig, StringComparison.OrdinalIgnoreCase) >= 0) &&
                DiscreteMarkers.Any(dg => d.Name.IndexOf(dg, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        if (string.IsNullOrEmpty(match.Id))
        {
            return new GpuDeviceState { Found = false, EnabledDisplayCount = enabledCount };
        }

        return new GpuDeviceState
        {
            Found = true,
            InstanceId = match.Id,
            Name = match.Name,
            ShortName = FormatShortGpuName(match.Name),
            IsEnabled = match.ErrorCode != CmProbDisabled,
            ErrorCode = match.ErrorCode,
            EnabledDisplayCount = enabledCount,
        };
    }

    public static bool IsEcoModeActive() => File.Exists(EcoBackupPath);

    /// <summary>
    /// Lists user-mode processes currently holding VRAM on the discrete GPU
    /// LUID so the HUD can pinpoint what prevents true D3cold sleep.
    /// </summary>
    public static List<DgpuWakeProcess> FindDiscreteGpuProcesses(string discreteLuid)
    {
        List<DgpuWakeProcess> list = [];
        if (string.IsNullOrWhiteSpace(discreteLuid))
        {
            return list;
        }

        int selfPid;
        using (Process self = Process.GetCurrentProcess())
        {
            selfPid = self.Id;
        }

        Dictionary<int, double> memByPid = [];
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT Name, DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string inst = obj["Name"] as string ?? "";
                    Match m = ProcMemNameRegex.Match(inst);
                    if (!m.Success || !string.Equals(m.Groups[2].Value, discreteLuid, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) ||
                        pid <= 4 || pid == selfPid)
                    {
                        continue;
                    }

                    ulong ded = obj["DedicatedUsage"] is null ? 0UL : Convert.ToUInt64(obj["DedicatedUsage"], CultureInfo.InvariantCulture);
                    ulong shr = obj["SharedUsage"] is null ? 0UL : Convert.ToUInt64(obj["SharedUsage"], CultureInfo.InvariantCulture);
                    double mb = (ded + shr) / 1048576.0;
                    memByPid[pid] = memByPid.TryGetValue(pid, out double existing) ? existing + mb : mb;
                }
            }
        }
        catch { return list; }

        foreach (KeyValuePair<int, double> kv in memByPid.OrderByDescending(k => k.Value))
        {
            try
            {
                using Process proc = Process.GetProcessById(kv.Key);
                string name = proc.ProcessName ?? "";
                if (SystemProcs.Contains(name))
                {
                    continue;
                }
                string exe = "";
                try { exe = proc.MainModule?.FileName ?? ""; } catch { }
                list.Add(new DgpuWakeProcess
                {
                    Pid = kv.Key,
                    Name = name,
                    ExePath = exe,
                    MemoryMB = kv.Value,
                });
            }
            catch { }
        }
        return list;
    }

    /// <summary>
    /// Enables ECO mode: ensures the Arc/dGPU driver stays enabled (so it can
    /// execute ACPI _OFF into true D3cold / white LED), then pins all
    /// dGPU-preferring apps and current wake culprits to the iGPU while backing
    /// up their original <c>UserGpuPreferences</c> values.
    /// </summary>
    public static Task<DeviceToggleResult> EnableEcoModeAsync(
        string discreteLuid,
        GpuDeviceState currentGpu,
        IEnumerable<uint> knownDiscreteDeviceIds = null)
    {
        return Task.Run(() =>
        {
            // Ensure the driver is enabled so runtime PM can enter true D3cold (white LED).
            if (currentGpu is { Found: true, IsEnabled: false })
            {
                DeviceToggleResult enRes = RunPnpUtilToggle(currentGpu.InstanceId, enable: true);
                if (!enRes.Success)
                {
                    return enRes;
                }
            }

            List<DgpuWakeProcess> waking = FindDiscreteGpuProcesses(discreteLuid);
            HashSet<string> targets = new(StringComparer.OrdinalIgnoreCase);

            foreach (DgpuWakeProcess wp in waking)
            {
                if (!string.IsNullOrWhiteSpace(wp.ExePath))
                {
                    targets.Add(wp.ExePath);
                }
            }

            int pinned = 0;
            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(GpuPrefsKeyPath, writable: true);
                if (key is null)
                {
                    return new DeviceToggleResult { Success = false, Message = "Registry access failed" };
                }

                // Also catch any apps explicitly pinned to High Performance (GpuPreference=2).
                foreach (string valName in key.GetValueNames())
                {
                    if (string.IsNullOrWhiteSpace(valName)) continue;
                    string val = key.GetValue(valName) as string ?? "";
                    if (val.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        targets.Add(valName);
                    }
                }

                // Load existing backup if already present so repeated calls never clobber originals.
                Dictionary<string, string> backup = LoadEcoBackup();
                bool backupModified = !File.Exists(EcoBackupPath);

                foreach (string exePath in targets)
                {
                    object raw = key.GetValue(exePath);
                    string existing = raw as string;
                    bool existed = raw is not null;

                    if (!backup.ContainsKey(exePath))
                    {
                        backup[exePath] = existed ? existing ?? "" : null;
                        backupModified = true;
                    }

                    string next = SetGpuPreferenceToIgpu(existing);
                    if (!string.Equals(existing, next, StringComparison.Ordinal))
                    {
                        key.SetValue(exePath, next, RegistryValueKind.String);
                        pinned++;
                    }
                }

                if (backupModified)
                {
                    SaveEcoBackup(backup);
                }
            }
            catch (Exception ex)
            {
                return new DeviceToggleResult { Success = false, Message = ex.Message };
            }

            string msg = waking.Count > 0
                ? $"ECO • close {waking[0].Name}"
                : (pinned > 0 ? $"ECO • {pinned} pinned" : "ECO • D3 LOCK");
            return new DeviceToggleResult { Success = true, Message = msg };
        });
    }

    /// <summary>
    /// Restores backed-up <c>UserGpuPreferences</c> entries and exits ECO mode.
    /// </summary>
    public static Task<DeviceToggleResult> DisableEcoModeAsync()
    {
        return Task.Run(() =>
        {
            int restored = 0;
            try
            {
                Dictionary<string, string> backup = LoadEcoBackup();
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(GpuPrefsKeyPath, writable: true);
                if (key is not null)
                {
                    foreach (KeyValuePair<string, string> kv in backup)
                    {
                        if (kv.Value is null)
                        {
                            key.DeleteValue(kv.Key, throwOnMissingValue: false);
                        }
                        else
                        {
                            key.SetValue(kv.Key, kv.Value, RegistryValueKind.String);
                        }
                        restored++;
                    }
                }

                if (File.Exists(EcoBackupPath))
                {
                    File.Delete(EcoBackupPath);
                }
            }
            catch (Exception ex)
            {
                return new DeviceToggleResult { Success = false, Message = ex.Message };
            }

            return new DeviceToggleResult
            {
                Success = true,
                Message = restored > 0 ? $"GAMING • {restored} restored" : "GAMING",
            };
        });
    }

    private static string SetGpuPreferenceToIgpu(string existing)
    {
        if (string.IsNullOrWhiteSpace(existing))
        {
            return "GpuPreference=1;";
        }
        if (GpuPrefRegex.IsMatch(existing))
        {
            string replaced = GpuPrefRegex.Replace(existing, "GpuPreference=1");
            return replaced.EndsWith(";", StringComparison.Ordinal) ? replaced : replaced + ";";
        }
        string trimmed = existing.Trim();
        if (!trimmed.EndsWith(";", StringComparison.Ordinal))
        {
            trimmed += ";";
        }
        return trimmed + "GpuPreference=1;";
    }

    private static Dictionary<string, string> LoadEcoBackup()
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(EcoBackupPath))
        {
            return map;
        }
        try
        {
            foreach (string line in File.ReadAllLines(EcoBackupPath, Encoding.UTF8))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]))
                {
                    continue;
                }
                string path = parts[1];
                string val = parts[0] == "1" ? (parts.Length >= 3 ? parts[2] : "") : null;
                map[path] = val;
            }
        }
        catch { }
        return map;
    }

    private static void SaveEcoBackup(Dictionary<string, string> map)
    {
        string dir = Path.GetDirectoryName(EcoBackupPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        List<string> lines = new(map.Count);
        foreach (KeyValuePair<string, string> kv in map)
        {
            string safePath = kv.Key.Replace("\t", "").Replace("\r", "").Replace("\n", "");
            if (kv.Value is null)
            {
                lines.Add($"0\t{safePath}\t");
            }
            else
            {
                string safeVal = kv.Value.Replace("\t", "").Replace("\r", "").Replace("\n", "");
                lines.Add($"1\t{safePath}\t{safeVal}");
            }
        }
        File.WriteAllLines(EcoBackupPath, lines, Encoding.UTF8);
    }

    public static Task<DeviceToggleResult> SetDiscreteGpuEnabledAsync(
        string instanceId,
        bool enable,
        IEnumerable<uint> knownDiscreteDeviceIds = null)
    {
        return Task.Run(() =>
        {
            if (!enable)
            {
                GpuDeviceState current = QueryDiscreteGpu(knownDiscreteDeviceIds);
                if (!current.Found)
                {
                    return new DeviceToggleResult { Success = false, Message = "dGPU not found" };
                }
                if (current.EnabledDisplayCount <= 1)
                {
                    return new DeviceToggleResult
                    {
                        Success = false,
                        Message = "Blocked: sole display GPU",
                    };
                }
                instanceId = current.InstanceId;
            }

            return RunPnpUtilToggle(instanceId, enable);
        });
    }

    public static string FormatLinkSpeed(long mbps)
    {
        if (mbps <= 0)
        {
            return "";
        }
        return mbps >= 1000
            ? $"{mbps / 1000.0:F1} Gb"
            : $"{mbps} Mb";
    }

    private static DeviceToggleResult RunPnpUtilToggle(string instanceId, bool enable)
    {
        if (!IsSafeDeviceId(instanceId))
        {
            return new DeviceToggleResult { Success = false, Message = "Invalid device ID" };
        }

        string exe = PnPUtilPath;
        if (!File.Exists(exe))
        {
            return new DeviceToggleResult { Success = false, Message = "pnputil.exe missing" };
        }

        string verb = enable ? "/enable-device" : "/disable-device";
        ProcessStartInfo psi = new()
        {
            FileName = exe,
            Arguments = $"{verb} \"{instanceId}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        try
        {
            using Process proc = Process.Start(psi);
            if (proc is null)
            {
                return new DeviceToggleResult { Success = false, Message = "Failed to start pnputil" };
            }

            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(PnpTimeoutMs))
            {
                try { proc.Kill(); } catch { }
                return new DeviceToggleResult { Success = false, Message = "Operation timed out" };
            }

            string stdout = outTask.GetAwaiter().GetResult().Trim();
            string stderr = errTask.GetAwaiter().GetResult().Trim();
            int exit = proc.ExitCode;

            if (exit == 0)
            {
                return new DeviceToggleResult
                {
                    Success = true,
                    Message = enable ? "Enabled" : "Disabled",
                };
            }
            if (exit == 3010)
            {
                return new DeviceToggleResult
                {
                    Success = true,
                    RebootRequired = true,
                    Message = "Reboot required",
                };
            }

            string detail = !string.IsNullOrWhiteSpace(stderr) ? stderr : stdout;
            string firstLine = detail.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault()
                ?? $"Error {exit}";
            return new DeviceToggleResult
            {
                Success = false,
                Message = firstLine.Length > 34 ? firstLine.Substring(0, 34) : firstLine,
            };
        }
        catch (Exception ex)
        {
            return new DeviceToggleResult { Success = false, Message = ex.Message };
        }
    }

    private static bool IsSafeDeviceId(string id) =>
        !string.IsNullOrWhiteSpace(id) &&
        id.IndexOfAny(['"', '\r', '\n', '\0']) < 0;

    private static string FormatShortGpuName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "dGPU";
        }

        string s = name
            .Replace("Intel(R)", "")
            .Replace("(TM)", "")
            .Replace("(R)", "")
            .Replace("NVIDIA", "")
            .Replace("AMD", "")
            .Replace("Graphics", "")
            .Trim();
        s = Regex.Replace(s, @"\s{2,}", " ");
        return s.Length > 14 ? s.Substring(0, 14).TrimEnd() : s;
    }
}
