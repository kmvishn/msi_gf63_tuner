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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace YAMDCC.ConfigEditor;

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

    public NetTelemetrySnapshot Read()
    {
        long totalRx = 0;
        long totalTx = 0;
        NetworkInterface primary = null;
        string primaryKind = "NET";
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

                string desc = ni.Description ?? "";
                if (desc.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("TAP-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    desc.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0)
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

                long speedMbps = ni.Speed > 0 && ni.Speed < 1_000_000_000_000L
                    ? Math.Max(1, ni.Speed / 1_000_000L)
                    : 0;

                if (primary is null || (primaryKind != "ETH" && kind == "ETH") ||
                    (primaryKind == kind && speedMbps > GetMbps(primary.Speed)))
                {
                    primary = ni;
                    primaryKind = kind;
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
