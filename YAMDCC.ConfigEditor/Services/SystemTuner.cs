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
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace YAMDCC.ConfigEditor;

internal enum GpuPinAction
{
    Global,
    PerDevice,
    Lift,
    Revert,
}

internal sealed class GpuPinState
{
    public bool GlobalExclude { get; set; }
    public int? ExcludeWuDrivers { get; set; }
    public int? SearchOrderConfig { get; set; }
    public bool PerDeviceDeny { get; set; }
    public string[] DeniedIds { get; set; } = [];
}

internal sealed class TuneItemResult
{
    public string Id { get; set; } = "";
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string Details { get; set; } = "";
}

internal sealed class TuneRunReport
{
    public int ExitCode { get; set; }
    public string Summary { get; set; } = "";
    public List<TuneItemResult> Items { get; } = [];
    public string RawOutput { get; set; } = "";
}

/// <summary>
/// Native registry control for item [19] (GPU driver update pinning) and
/// structured runner for the companion <c>tune.ps1</c> system-tuning suite.
/// </summary>
internal static class SystemTuner
{
    private const string WuKeyPath = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    private const string DsKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching";
    private const string ResKeyPath = @"SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions";
    private const string DenyKeyPath = @"SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions\DenyDeviceIDs";
    private const string EmbeddedTuneResource = "YAMDCC.ConfigEditor.tune.ps1";

    private static readonly string[] GpuHardwareIds =
    [
        @"PCI\VEN_8086&DEV_46A6", // Intel Iris Xe (Alder Lake-P iGPU)
        @"PCI\VEN_8086&DEV_5693", // Intel Arc A370M (dGPU)
    ];

    // Matches lines from tune.ps1 Verify/Apply output, e.g.:
    //   OK       [1] Pagefile 4 GB min / 16 GB max
    //   DRIFTED  [15] Memory Compression ON
    //   APPLIED  [29] Game Mode on (HKCU)
    //   SKIPPED  [4] Tailscale running  (not installed)
    private static readonly Regex ItemLineRegex = new(
        @"^\s*(OK|ok|DRIFTED|SKIPPED|skipped|APPLIED|FAILED|MANUAL|WOULD FIX)\s+\[([^\]]+)\]\s+(.+?)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex TrailingParenRegex = new(
        @"^(.+?)\s{2,}\(([^)]+)\)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex ArrowHintRegex = new(
        @"^(.+?)\s{2,}->\s*(.+)$",
        RegexOptions.Compiled);

    private static readonly Regex WouldFixNowRegex = new(
        @"^(.+?)\s{2,}\(now:\s*(.+)\)\s*$",
        RegexOptions.Compiled);

    private static readonly Dictionary<string, string> ItemDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1"] = "Fixes virtual memory pagefile at 4 GB min / 16 GB max on C: to stop dynamic pagefile resize stutters.",
        ["2"] = "Keeps AC maximum processor state at 100% so turbo boost is never capped while plugged in.",
        ["3"] = "Keeps Hibernation available for emergency sleep while disabling Fast Startup for clean full reboots.",
        ["4"] = "Ensures IP Helper (iphlpsvc) and Tailscale stay running properly without unexpected pauses.",
        ["5"] = "Caps System Restore shadow copy storage at 10 GB and keeps restore points enabled.",
        ["6"] = "Removes Intel Computing Improvement Program telemetry scheduled tasks/services.",
        ["7"] = "Excludes dev/build caches from Defender real-time scanning to cut compile/install CPU spikes.",
        ["8"] = "Turns off Cross-Device Resume background sync for your Windows account.",
        ["9"] = "Sets Wi-Fi MIMO Power Save to No SMPS to prevent antenna sleep latency spikes.",
        ["4.1"] = "Disables NTFS 8.3 short-name creation and raises NTFS paged-pool memory cache.",
        ["4.2"] = "Sets Windows visual effects to Best Performance to reduce DWM compositor overhead.",
        ["4.3"] = "Sets AC wireless adapter power mode to Maximum Performance to prevent Wi-Fi ping spikes.",
        ["4.5"] = "Keeps unused bloat services disabled as configured in the baseline profile.",
        ["10"] = "Keeps Wi-Fi preferred band on No Preference so 5 GHz/2.4 GHz roaming works naturally.",
        ["11"] = "Disables NTFS Last-Access timestamp writes to reduce unnecessary SSD metadata I/O.",
        ["12"] = "Turns off PCIe Link State Power Management (ASPM) on AC for lower GPU/NVMe wake latency.",
        ["13"] = "Prevents hard disk / NVMe idle spin-down timeouts while plugged into AC power.",
        ["14"] = "Disables hidden Intel Wi-Fi registry power-saving timers for consistent online ping.",
        ["15"] = "Keeps Windows Memory Compression ON while managing the SysMain conflict cleanly.",
        ["16"] = "Disables Windows diagnostic telemetry scheduled tasks.",
        ["17"] = "Turns off Realtek Ethernet EEE / Green Ethernet power saving for stable wired latency.",
        ["18"] = "Checks WSL2 .wslconfig memory cap hygiene (manual edit reminder if drifted).",
        ["20"] = "Disables Downloaded Maps Manager service.",
        ["21"] = "Sets Internet Connection Sharing (ICS) startup to Manual.",
        ["22"] = "Disables leftover scheduled tasks whose Windows features are already turned off.",
        ["23"] = "Turns off Microsoft Edge Startup Boost and background pre-launch.",
        ["24"] = "Disables Windows Update Delivery Optimization peer-to-peer uploads (HTTP-only).",
        ["25"] = "Turns off Game DVR background screen recording/capture hooks.",
        ["26"] = "Hides the taskbar Search box to trim shell UI memory and clutter.",
        ["27"] = "Keeps Nahimic audio service enabled (explicitly preserved).",
        ["28"] = "Pins Fortnite to High Performance GPU (Intel Arc A370M) instead of Iris Xe.",
        ["29"] = "Enables Windows Game Mode to prioritize active game threads and block background updates.",
    };

    public static string GetItemTooltip(TuneItemResult item)
    {
        if (item is null) return string.Empty;
        StringBuilder sb = new();
        if (ItemDescriptions.TryGetValue(item.Id, out string desc))
        {
            sb.Append(desc);
        }
        else
        {
            sb.Append(item.Name);
        }

        if (!string.IsNullOrEmpty(item.Details))
        {
            sb.AppendLine();
            sb.Append("Details: ").Append(item.Details);
        }
        if (item.Status == "DRIFTED")
        {
            sb.AppendLine();
            sb.Append("Tip: Double-click row or click APPLY ITEM to fix just this setting.");
        }
        return sb.ToString();
    }

    public static GpuPinState GetGpuPinStatus()
    {
        GpuPinState state = new();
        using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        using (RegistryKey wu = hklm.OpenSubKey(WuKeyPath, writable: false))
        {
            if (wu?.GetValue("ExcludeWUDriversInQualityUpdate") is int ex)
            {
                state.ExcludeWuDrivers = ex;
            }
        }

        using (RegistryKey ds = hklm.OpenSubKey(DsKeyPath, writable: false))
        {
            if (ds?.GetValue("SearchOrderConfig") is int so)
            {
                state.SearchOrderConfig = so;
            }
        }

        state.GlobalExclude = state.ExcludeWuDrivers == 1 && state.SearchOrderConfig == 0;

        bool denyFlag = false;
        using (RegistryKey res = hklm.OpenSubKey(ResKeyPath, writable: false))
        {
            if (res?.GetValue("DenyDeviceIDs") is int d && d == 1)
            {
                denyFlag = true;
            }
        }

        List<string> denied = [];
        using (RegistryKey deny = hklm.OpenSubKey(DenyKeyPath, writable: false))
        {
            if (deny is not null)
            {
                foreach (string name in deny.GetValueNames())
                {
                    if (deny.GetValue(name) is string id && !string.IsNullOrWhiteSpace(id))
                    {
                        denied.Add(id);
                    }
                }
            }
        }

        state.DeniedIds = [.. denied];
        state.PerDeviceDeny = denyFlag && denied.Count > 0;
        return state;
    }

    public static GpuPinState ApplyGpuPin(GpuPinAction action)
    {
        using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        switch (action)
        {
            case GpuPinAction.Revert:
                using (RegistryKey wu = hklm.OpenSubKey(WuKeyPath, writable: true))
                {
                    wu?.DeleteValue("ExcludeWUDriversInQualityUpdate", throwOnMissingValue: false);
                }
                using (RegistryKey ds = hklm.CreateSubKey(DsKeyPath, writable: true))
                {
                    ds?.SetValue("SearchOrderConfig", 1, RegistryValueKind.DWord);
                }
                hklm.DeleteSubKeyTree(ResKeyPath, throwOnMissingSubKey: false);
                break;

            case GpuPinAction.Lift:
                hklm.DeleteSubKeyTree(ResKeyPath, throwOnMissingSubKey: false);
                break;

            case GpuPinAction.Global:
            case GpuPinAction.PerDevice:
                using (RegistryKey wu = hklm.CreateSubKey(WuKeyPath, writable: true))
                {
                    wu?.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
                }
                using (RegistryKey ds = hklm.CreateSubKey(DsKeyPath, writable: true))
                {
                    ds?.SetValue("SearchOrderConfig", 0, RegistryValueKind.DWord);
                }

                if (action == GpuPinAction.Global)
                {
                    // Switching from Strict -> Global clears any per-device deny while keeping WU driver block.
                    hklm.DeleteSubKeyTree(ResKeyPath, throwOnMissingSubKey: false);
                }
                else if (action == GpuPinAction.PerDevice)
                {
                    using (RegistryKey res = hklm.CreateSubKey(ResKeyPath, writable: true))
                    {
                        res?.SetValue("DenyDeviceIDs", 1, RegistryValueKind.DWord);
                        // Keep current installed driver untouched; block new installs only
                        res?.SetValue("DenyDeviceIDsRetroactive", 0, RegistryValueKind.DWord);
                    }
                    hklm.DeleteSubKeyTree(DenyKeyPath, throwOnMissingSubKey: false);
                    using RegistryKey deny = hklm.CreateSubKey(DenyKeyPath, writable: true);
                    if (deny is not null)
                    {
                        for (int i = 0; i < GpuHardwareIds.Length; i++)
                        {
                            deny.SetValue((i + 1).ToString(CultureInfo.InvariantCulture), GpuHardwareIds[i], RegistryValueKind.String);
                        }
                    }
                }
                break;
        }

        return GetGpuPinStatus();
    }

    public static bool HasTuneScriptAvailable()
    {
        if (FindExternalTuneScript() is not null)
        {
            return true;
        }
        using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedTuneResource);
        return s is not null;
    }

    public static Task<TuneRunReport> RunTuneAsync(
        bool apply,
        string group,
        string itemIds,
        bool whatIf,
        bool skipWifiRestart)
    {
        return Task.Run(() => RunTuneSync(apply, group, itemIds, whatIf, skipWifiRestart));
    }

    private static TuneRunReport RunTuneSync(
        bool apply,
        string group,
        string itemIds,
        bool whatIf,
        bool skipWifiRestart)
    {
        string externalPath = FindExternalTuneScript();
        string tempPath = null;
        string scriptPath = externalPath;

        if (scriptPath is null)
        {
            tempPath = ExtractEmbeddedScript();
            scriptPath = tempPath;
        }

        if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath))
        {
            return new TuneRunReport
            {
                ExitCode = -1,
                Summary = "tune.ps1 was not found next to the app or inside the binary.",
                RawOutput = "tune.ps1 missing.",
            };
        }

        try
        {
            StringBuilder args = new();
            args.Append("-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"");
            args.Append(scriptPath);
            args.Append('"');
            args.Append(apply ? " Apply" : " Verify");

            if (!string.IsNullOrWhiteSpace(group) && !string.Equals(group, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                args.Append(" -Group ");
                args.Append(group);
            }
            if (!string.IsNullOrWhiteSpace(itemIds))
            {
                args.Append(" -Item ");
                args.Append(itemIds.Trim());
            }
            if (apply && whatIf)
            {
                args.Append(" -WhatIf");
            }
            if (apply && skipWifiRestart)
            {
                args.Append(" -SkipWiFiRestart");
            }

            ProcessStartInfo psi = new()
            {
                FileName = "powershell.exe",
                Arguments = args.ToString(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            using Process proc = Process.Start(psi);
            if (proc is null)
            {
                return new TuneRunReport
                {
                    ExitCode = -1,
                    Summary = "Failed to launch powershell.exe.",
                };
            }

            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            string stdout = stdoutTask.GetAwaiter().GetResult();
            string stderr = stderrTask.GetAwaiter().GetResult();

            TuneRunReport report = ParseOutput(stdout);
            report.ExitCode = proc.ExitCode;
            if (!string.IsNullOrWhiteSpace(stderr))
            {
                report.RawOutput = string.IsNullOrEmpty(report.RawOutput)
                    ? stderr
                    : report.RawOutput + Environment.NewLine + "--- STDERR ---" + Environment.NewLine + stderr;
            }
            return report;
        }
        finally
        {
            if (tempPath is not null)
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static TuneRunReport ParseOutput(string output)
    {
        TuneRunReport report = new()
        {
            RawOutput = output ?? string.Empty,
        };
        if (string.IsNullOrEmpty(output))
        {
            report.Summary = "No output received from tune.ps1.";
            return report;
        }

        string currentGroup = "";
        TuneItemResult lastItem = null;
        string[] lines = output.Split(["\r\n", "\n"], StringSplitOptions.None);

        foreach (string rawLine in lines)
        {
            string line = rawLine.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string trimmed = line.Trim();
            if (trimmed.StartsWith("--- ", StringComparison.Ordinal) &&
                trimmed.EndsWith(" ---", StringComparison.Ordinal) &&
                trimmed.Length > 8)
            {
                currentGroup = trimmed.Substring(4, trimmed.Length - 8).Trim();
                lastItem = null;
                continue;
            }

            if (trimmed.StartsWith("RESULT:", StringComparison.OrdinalIgnoreCase))
            {
                report.Summary = trimmed;
                lastItem = null;
                continue;
            }

            Match m = ItemLineRegex.Match(line);
            if (m.Success)
            {
                string rawStatus = m.Groups[1].Value;
                string status = rawStatus.ToUpperInvariant();
                string id = m.Groups[2].Value.Trim();
                string rest = m.Groups[3].Value.Trim();
                string name = rest;
                string details = "";

                if (status == "SKIPPED")
                {
                    Match pm = TrailingParenRegex.Match(rest);
                    if (pm.Success)
                    {
                        name = pm.Groups[1].Value.Trim();
                        details = pm.Groups[2].Value.Trim();
                    }
                }
                else if (status == "MANUAL")
                {
                    Match hm = ArrowHintRegex.Match(rest);
                    if (hm.Success)
                    {
                        name = hm.Groups[1].Value.Trim();
                        details = hm.Groups[2].Value.Trim();
                    }
                }
                else if (status == "WOULD FIX")
                {
                    Match wm = WouldFixNowRegex.Match(rest);
                    if (wm.Success)
                    {
                        name = wm.Groups[1].Value.Trim();
                        details = wm.Groups[2].Value.Trim();
                    }
                }
                else if (status == "FAILED")
                {
                    int colonIdx = rest.IndexOf(": ", StringComparison.Ordinal);
                    if (colonIdx > 0)
                    {
                        name = rest.Substring(0, colonIdx).Trim();
                        details = rest.Substring(colonIdx + 2).Trim();
                    }
                }

                lastItem = new TuneItemResult
                {
                    Id = id,
                    Group = currentGroup,
                    Name = name,
                    Status = status,
                    Details = details,
                };
                report.Items.Add(lastItem);
                continue;
            }

            if (lastItem is not null)
            {
                if (trimmed.StartsWith("actual", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = trimmed.IndexOf(':');
                    if (colon >= 0)
                    {
                        lastItem.Details = trimmed.Substring(colon + 1).Trim();
                    }
                }
                else if (trimmed.StartsWith("fix", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(lastItem.Details))
                {
                    int colon = trimmed.IndexOf(':');
                    if (colon >= 0)
                    {
                        lastItem.Details = trimmed.Substring(colon + 1).Trim();
                    }
                }
            }
        }

        if (string.IsNullOrEmpty(report.Summary) && report.Items.Count > 0)
        {
            report.Summary = $"{report.Items.Count} items processed.";
        }
        return report;
    }

    private static string FindExternalTuneScript()
    {
        try
        {
            string dir = AppContext.BaseDirectory;
            for (int depth = 0; depth < 5 && !string.IsNullOrEmpty(dir); depth++)
            {
                string candidate = Path.Combine(dir, "tune.ps1");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch { }
        return null;
    }

    private static string ExtractEmbeddedScript()
    {
        try
        {
            using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedTuneResource);
            if (s is null)
            {
                return null;
            }
            string tempFile = Path.Combine(Path.GetTempPath(), $"yamdcc-tune-{Guid.NewGuid():N}.ps1");
            using FileStream fs = File.Create(tempFile);
            s.CopyTo(fs);
            return tempFile;
        }
        catch
        {
            return null;
        }
    }
}
