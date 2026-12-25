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
using System.Runtime.InteropServices;
using System.Text;
using MsiGf63Tuner.Common;

namespace MsiGf63Tuner.App;

internal sealed class GamingModeSnapshot
{
    public bool Active { get; set; }
    public bool WasEcoMode { get; set; }
    public bool PriorIsAc { get; set; } = true;
    public int PriorHz { get; set; } = 144;
    public int PriorPCoreEpp { get; set; } = 45;
    public int PriorECoreEpp { get; set; } = 45;
    public int PriorBoostMode { get; set; } = 2;
    public Guid PriorOverlay { get; set; } = DisplayPowerControls.OverlayBalanced;
    public int PriorFanProfIdx { get; set; } = -1;
}

internal sealed class GamingSuiteSettings
{
    public bool BackgroundCalmEnabled { get; set; }
    public bool AutoGameRuleEnabled { get; set; }
    public List<string> GameExes { get; set; } = ["FortniteClient-Win64-Shipping.exe"];
}

internal sealed class ReadinessItem
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public bool Good { get; set; }
}

internal sealed class ThermalSample
{
    public DateTime Time { get; set; }
    public int CpuTempC { get; set; }
    public int GpuTempC { get; set; }
    public double TotalWatts { get; set; }
    public int FanRpm { get; set; }
}

/// <summary>
/// Safe Background Calm ("Mini-ProBalance"): never kills processes.
/// When active during Gaming Mode, drops sustained background CPU hogs
/// from Normal to BelowNormal and optionally pins them to E-cores on
/// Intel hybrid CPUs (restoring exact original state on exit).
/// </summary>
internal sealed class BackgroundCalmController
{
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "Memory Compression",
        "csrss", "smss", "wininit", "winlogon", "services", "lsass",
        "svchost", "dwm", "explorer", "audiodg", "fontdrvhost",
        "MsMpEng", "NisSrv", "SecurityHealthService",
        "NahimicService", "NahimicSvc64", "NahimicSvc32", "NahimicAPO4Volume",
        "RtkAudUService64", "IntelAudioService",
        "msi_gf63_tuner", "ConfigEditor",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "vgk", "vgc",
        "FortniteClient-Win64-Shipping", "FortniteClient-Win64-Shipping_EAC_EOS", "FortniteLauncher",
    };

    private sealed class SavedProcState
    {
        public ProcessPriorityClass Priority { get; set; }
        public IntPtr Affinity { get; set; }
    }

    private readonly Dictionary<int, SavedProcState> _modified = [];
    private readonly Dictionary<int, TimeSpan> _prevCpu = [];
    private DateTime _lastTickUtc = DateTime.MinValue;
    private readonly IntPtr _eCoreMask;
    private readonly IntPtr _allCoreMask;

    public int CalmedCount => _modified.Count;
    public IntPtr ECoreMask => _eCoreMask;

    public BackgroundCalmController()
    {
        (_eCoreMask, _allCoreMask) = DetectHybridECoreMask();
    }

    public static (IntPtr ECoreMask, IntPtr AllMask) DetectHybridECoreMask()
    {
        int count = Math.Min(IntPtr.Size * 8, Environment.ProcessorCount);
        long allMask = count >= 63 ? long.MaxValue : ((1L << count) - 1);

        try
        {
            uint len = 0;
            GetLogicalProcessorInformationEx(0 /* RelationProcessorCore */, IntPtr.Zero, ref len);
            if (len == 0)
            {
                return (IntPtr.Zero, new IntPtr(allMask));
            }

            IntPtr buf = Marshal.AllocHGlobal((int)len);
            try
            {
                if (!GetLogicalProcessorInformationEx(0, buf, ref len))
                {
                    return (IntPtr.Zero, new IntPtr(allMask));
                }

                List<(byte EffClass, long Mask)> cores = [];
                int offset = 0;
                while (offset < len)
                {
                    IntPtr ptr = IntPtr.Add(buf, offset);
                    int relationship = Marshal.ReadInt32(ptr, 0);
                    int size = Marshal.ReadInt32(ptr, 4);
                    if (size <= 0) break;

                    if (relationship == 0) // RelationProcessorCore
                    {
                        byte effClass = Marshal.ReadByte(ptr, 9);
                        ushort groupCount = (ushort)Marshal.ReadInt16(ptr, 30);
                        if (groupCount > 0)
                        {
                            long groupMask = Marshal.ReadInt64(ptr, 32);
                            cores.Add((effClass, groupMask));
                        }
                    }
                    offset += size;
                }

                if (cores.Count > 0)
                {
                    byte minEff = cores.Min(c => c.EffClass);
                    byte maxEff = cores.Max(c => c.EffClass);
                    if (maxEff > minEff)
                    {
                        long eMask = 0;
                        foreach (var c in cores)
                        {
                            if (c.EffClass == minEff) eMask |= c.Mask;
                        }
                        if (eMask != 0)
                        {
                            return (new IntPtr(eMask), new IntPtr(allMask));
                        }
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        catch { }

        return (IntPtr.Zero, new IntPtr(allMask));
    }

    public void Tick(bool active, string foregroundExeName = null)
    {
        if (!active)
        {
            if (_modified.Count > 0) RestoreAll();
            _prevCpu.Clear();
            return;
        }

        DateTime now = DateTime.UtcNow;
        double elapsedSec = (now - _lastTickUtc).TotalSeconds;
        bool sampleReady = _lastTickUtc != DateTime.MinValue && elapsedSec >= 1.5;
        _lastTickUtc = now;

        int selfPid = Process.GetCurrentProcess().Id;
        int coreCount = Math.Max(1, Environment.ProcessorCount);
        HashSet<int> alivePids = [];

        try
        {
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    int pid;
                    string name;
                    try
                    {
                        pid = p.Id;
                        if (pid <= 4 || pid == selfPid) continue;
                        name = p.ProcessName;
                    }
                    catch { continue; }

                    alivePids.Add(pid);
                    if (ProtectedNames.Contains(name)) continue;
                    if (!string.IsNullOrEmpty(foregroundExeName) &&
                        string.Equals(name, foregroundExeName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    TimeSpan cpuNow;
                    try { cpuNow = p.TotalProcessorTime; }
                    catch { continue; }

                    if (sampleReady && _prevCpu.TryGetValue(pid, out TimeSpan cpuPrev))
                    {
                        double pct = (cpuNow - cpuPrev).TotalSeconds / elapsedSec * 100.0 / coreCount;
                        if (pct >= 12.0 && !_modified.ContainsKey(pid))
                        {
                            try
                            {
                                ProcessPriorityClass origPri = p.PriorityClass;
                                if (origPri is ProcessPriorityClass.Normal or ProcessPriorityClass.AboveNormal)
                                {
                                    IntPtr origAff = p.ProcessorAffinity;
                                    _modified[pid] = new SavedProcState { Priority = origPri, Affinity = origAff };
                                    p.PriorityClass = ProcessPriorityClass.BelowNormal;
                                    if (_eCoreMask != IntPtr.Zero)
                                    {
                                        p.ProcessorAffinity = _eCoreMask;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    _prevCpu[pid] = cpuNow;
                }
            }

            // Drop exited PIDs
            foreach (int oldPid in _prevCpu.Keys.Where(id => !alivePids.Contains(id)).ToList())
            {
                _prevCpu.Remove(oldPid);
                _modified.Remove(oldPid);
            }
        }
        catch { }
    }

    public void RestoreAll()
    {
        foreach (var kv in _modified.ToList())
        {
            try
            {
                using Process p = Process.GetProcessById(kv.Key);
                p.PriorityClass = kv.Value.Priority;
                if (kv.Value.Affinity != IntPtr.Zero)
                {
                    p.ProcessorAffinity = kv.Value.Affinity;
                }
            }
            catch { }
        }
        _modified.Clear();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(
        int relationshipType,
        IntPtr buffer,
        ref uint returnedLength);
}

/// <summary>
/// Rolling in-memory Thermal Guardian timeline (zero disk writes, ~32 KB RAM).
/// </summary>
internal sealed class ThermalTimelineRecorder
{
    private const int MaxSamples = 900; // ~30 min at 2s polling
    private readonly Queue<ThermalSample> _samples = new(MaxSamples + 1);

    public int Count => _samples.Count;

    public void Add(int cpuTempC, int gpuTempC, double totalWatts, int fanRpm)
    {
        if (cpuTempC <= 0 && gpuTempC <= 0 && totalWatts <= 0)
        {
            return;
        }
        if (_samples.Count >= MaxSamples)
        {
            _samples.Dequeue();
        }
        _samples.Enqueue(new ThermalSample
        {
            Time = DateTime.Now,
            CpuTempC = cpuTempC,
            GpuTempC = gpuTempC,
            TotalWatts = totalWatts,
            FanRpm = fanRpm,
        });
    }

    public string FormatSummary()
    {
        if (_samples.Count == 0)
        {
            return "Timeline: collecting samples...";
        }

        ThermalSample peakCpu = null;
        ThermalSample peakGpu = null;
        ThermalSample peakW = null;
        foreach (ThermalSample s in _samples)
        {
            if (peakCpu is null || s.CpuTempC > peakCpu.CpuTempC) peakCpu = s;
            if (peakGpu is null || s.GpuTempC > peakGpu.GpuTempC) peakGpu = s;
            if (peakW is null || s.TotalWatts > peakW.TotalWatts) peakW = s;
        }

        StringBuilder sb = new();
        sb.Append("Rolling window: ").Append(_samples.Count).AppendLine(" samples");
        if (peakCpu is not null)
        {
            sb.Append("Peak CPU: ").Append(peakCpu.CpuTempC).Append("°C at ")
              .AppendLine(peakCpu.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        }
        if (peakGpu is { GpuTempC: > 0 })
        {
            sb.Append("Peak GPU: ").Append(peakGpu.GpuTempC).Append("°C at ")
              .AppendLine(peakGpu.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        }
        if (peakW is { TotalWatts: > 0 })
        {
            sb.Append("Peak Total Power: ").Append(peakW.TotalWatts.ToString("F1", CultureInfo.InvariantCulture)).Append(" W at ")
              .Append(peakW.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}

/// <summary>
/// v3.1 Gaming Suite helpers: Keep-Awake, per-game rules, and CapFrameX-style
/// System Readiness diagnostics + Markdown report generator.
/// </summary>
internal static class GamingSuiteControls
{
    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;
    private const uint ES_DISPLAY_REQUIRED = 0x00000002;
    private const string NahimicModulesRoot = @"C:\ProgramData\A-Volute\A-Volute.Nahimic\Modules";
    private static readonly string SettingsPath = Path.Combine(Paths.Data, "gaming_suite.ini");

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint esFlags);

    public static void SetKeepAwake(bool enable)
    {
        try
        {
            _ = enable
                ? SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)
                : SetThreadExecutionState(ES_CONTINUOUS);
        }
        catch { }
    }

    public static string DetectRunningGameExe(IEnumerable<string> targetExes)
    {
        if (targetExes is null) return null;
        HashSet<string> wanted = new(
            targetExes.Select(x => Path.GetFileNameWithoutExtension(x?.Trim() ?? ""))
                      .Where(x => !string.IsNullOrEmpty(x)),
            StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return null;

        try
        {
            foreach (Process p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (wanted.Contains(p.ProcessName))
                        {
                            return p.ProcessName;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        return null;
    }

    public static List<ReadinessItem> QuerySystemReadiness(
        bool ecoModeActive,
        DgpuPowerChainState dgpuChain,
        BatteryHealthSnapshot batHealth,
        string fanProfileName,
        string ecModeName)
    {
        List<ReadinessItem> items = [];

        // 1. Game Mode
        int gameMode = ReadHkcuDword(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", -1);
        items.Add(new ReadinessItem
        {
            Label = "Windows Game Mode",
            Value = gameMode == 1 ? "ON" : (gameMode == 0 ? "OFF" : "Default (ON)"),
            Good = gameMode != 0,
        });

        // 2. MPO
        bool mpoOff = AudioDisplayControls.IsMpoDisabled();
        items.Add(new ReadinessItem
        {
            Label = "Win11 MPO",
            Value = mpoOff ? "OFF (anti-stutter)" : "ON (default)",
            Good = mpoOff,
        });

        // 3. HAGS
        int hags = ReadHklmDword(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", -1);
        items.Add(new ReadinessItem
        {
            Label = "HAGS (GPU Sched)",
            Value = hags == 2 ? "ON" : (hags == 1 ? "OFF" : "Windows Default"),
            Good = true,
        });

        // 4. HVCI (Memory Integrity)
        int hvci = ReadHklmDword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
        items.Add(new ReadinessItem
        {
            Label = "Memory Integrity (HVCI)",
            Value = hvci == 0 ? "OFF" : "ON",
            Good = hvci == 0,
        });

        // 5. Nahimic Debloat
        int bakCount = 0;
        if (Directory.Exists(NahimicModulesRoot))
        {
            try
            {
                bakCount = Directory.EnumerateFiles(NahimicModulesRoot, "*.dll.bak", SearchOption.AllDirectories).Count();
            }
            catch { }
        }
        items.Add(new ReadinessItem
        {
            Label = "Nahimic Debloat",
            Value = bakCount > 0 ? $"{bakCount} bloat DLLs blocked" : "Not applied",
            Good = bakCount >= 15,
        });

        // 6. dGPU / PCIe D-State
        string dgpuVal = ecoModeActive
            ? (dgpuChain?.AllInD3 == true ? "PARKED (D3 COLD)" : "PARKED (D0)")
            : (dgpuChain?.AllInD3 == true ? "UNLOCKED (D3 SLEEP)" : "UNLOCKED (D0 ON)");
        items.Add(new ReadinessItem
        {
            Label = "Arc A370M State",
            Value = dgpuVal,
            Good = true,
        });

        // 7. Display Refresh Rate
        int hz = DisplayPowerControls.GetCurrentRefreshRateHz();
        items.Add(new ReadinessItem
        {
            Label = "Display Refresh",
            Value = hz > 0 ? $"{hz} Hz" : "Unknown",
            Good = hz > 0,
        });

        // 8. Hybrid CPU Power / Overlay
        CpuPowerSnapshot cpu = DisplayPowerControls.QueryCpuPower();
        items.Add(new ReadinessItem
        {
            Label = "Hybrid CPU",
            Value = cpu.Available
                ? $"{(cpu.IsAc ? "AC" : "DC")} • {cpu.OverlayLabel} • EPP {cpu.PCoreEpp}/{cpu.ECoreEpp} • {DisplayPowerControls.BoostModeLabels[cpu.BoostMode]}"
                : "Unavailable",
            Good = cpu.Available,
        });

        // 9. Fan / EC Mode
        items.Add(new ReadinessItem
        {
            Label = "Fan / EC Profile",
            Value = $"{fanProfileName} ({ecModeName})",
            Good = true,
        });

        // 10. Battery Health
        if (batHealth is { Valid: true })
        {
            items.Add(new ReadinessItem
            {
                Label = "Battery Health",
                Value = $"{batHealth.HealthPercent:F1}% ({batHealth.FullChargedCapacityMWh / 1000.0:F1}/{batHealth.DesignedCapacityMWh / 1000.0:F1} Wh)",
                Good = batHealth.HealthPercent >= 80.0,
            });
        }

        return items;
    }

    public static string FormatMarkdownReport(
        List<ReadinessItem> items,
        ThermalTimelineRecorder timeline,
        int calmedCount,
        IntPtr eCoreMask)
    {
        StringBuilder sb = new();
        sb.AppendLine("# MSI GF63 Tuner — System Readiness Report");
        sb.Append("Generated: ").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.AppendLine();
        foreach (ReadinessItem it in items)
        {
            sb.Append("- **").Append(it.Label).Append("**: ").AppendLine(it.Value);
        }
        sb.Append("- **Hybrid E-core Mask**: ")
          .AppendLine(eCoreMask != IntPtr.Zero ? $"0x{eCoreMask.ToInt64():X}" : "Uniform CPU");
        sb.Append("- **Background Calm Active**: ").Append(calmedCount).AppendLine(" process(es)");
        if (timeline is not null)
        {
            sb.AppendLine();
            sb.AppendLine("## Thermal Timeline");
            sb.AppendLine(timeline.FormatSummary());
        }
        return sb.ToString().TrimEnd();
    }

    public static GamingSuiteSettings LoadSettings()
    {
        GamingSuiteSettings s = new();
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
                    case "BackgroundCalmEnabled":
                        s.BackgroundCalmEnabled = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "AutoGameRuleEnabled":
                        s.AutoGameRuleEnabled = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "GameExes":
                        List<string> parsed = v.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                        if (parsed.Count > 0) s.GameExes = parsed;
                        break;
                }
            }
        }
        catch { }
        return s;
    }

    public static void SaveSettings(GamingSuiteSettings s)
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
                $"BackgroundCalmEnabled={(s.BackgroundCalmEnabled ? "1" : "0")}",
                $"AutoGameRuleEnabled={(s.AutoGameRuleEnabled ? "1" : "0")}",
                $"GameExes={string.Join(",", s.GameExes)}",
            ];
            File.WriteAllLines(SettingsPath, lines, Encoding.UTF8);
        }
        catch { }
    }

    private static int ReadHkcuDword(string path, string name, int fallback)
    {
        try
        {
            using RegistryKey k = Registry.CurrentUser.OpenSubKey(path);
            if (k?.GetValue(name) is int v) return v;
        }
        catch { }
        return fallback;
    }

    private static int ReadHklmDword(string path, string name, int fallback)
    {
        try
        {
            using RegistryKey k = Registry.LocalMachine.OpenSubKey(path);
            if (k?.GetValue(name) is int v) return v;
        }
        catch { }
        return fallback;
    }
}
