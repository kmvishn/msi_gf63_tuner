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
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace YAMDCC.Common.Monitoring;

/// <summary>
/// One GPU's live readings.
/// </summary>
public sealed class GpuReading
{
    /// <summary>Adapter name, e.g. "Intel(R) Arc(TM) A370M Graphics".</summary>
    public string Name { get; set; }

    /// <summary>Perf-counter LUID key, e.g. <c>luid_0x00000000_0x0000F5DF</c>.</summary>
    public string Luid { get; set; }

    /// <summary>PCI device ID, used to match Level Zero's device list.</summary>
    public uint DeviceId { get; set; }

    /// <summary>Memory clock in MHz, where the adapter has its own memory.</summary>
    public double? MemoryMHz { get; set; }

    /// <summary>Die temperature in Celsius, when the GPU reports one.</summary>
    public double? TempC { get; set; }

    /// <summary>Core voltage in volts, when the GPU reports one.</summary>
    public double? Volts { get; set; }

    /// <summary><see langword="true"/> for a discrete GPU.</summary>
    public bool Discrete { get; set; }

    /// <summary>Busy percentage, summed across the adapter's engines.</summary>
    public double LoadPercent { get; set; }

    /// <summary>Video memory in use, in MB.</summary>
    public double VramUsedMB { get; set; }

    /// <summary>Video memory the adapter reports as dedicated, in MB.</summary>
    public double VramTotalMB { get; set; }

    /// <summary>
    /// Package power in watts, or <see langword="null"/> when unavailable.
    /// </summary>
    /// <remarks>
    /// On hybrid systems, the integrated GPU shares the CPU package RAPL PP1
    /// domain, while the discrete GPU reports power via Intel Level Zero or
    /// IGCL when awake.
    /// </remarks>
    public double? Watts { get; set; }

    /// <summary>
    /// Core clock in MHz, or <see langword="null"/> when unavailable
    /// (populated via Intel Level Zero / IGCL when supported).
    /// </summary>
    public double? CoreMHz { get; set; }

    /// <summary>
    /// <see langword="true"/> when this GPU has no power figure of its own
    /// because it shares the CPU package's power budget.
    /// </summary>
    public bool PowerOnCpuPackage { get; set; }
}

/// <summary>
/// A single set of system readings.
/// </summary>
public sealed class SensorSnapshot
{
    public double? CpuPackageWatts { get; set; }
    public double? CpuCoresWatts { get; set; }
    public double CpuLoadPercent { get; set; }
    public double CpuMHz { get; set; }
    public double RamUsedMB { get; set; }
    public double RamTotalMB { get; set; }
    public double? BatteryWatts { get; set; }

    /// <summary>CPU package temperature in °C, or <see langword="null"/> when supplied by the EC.</summary>
    public double? CpuTempC { get; set; }

    /// <summary>Frames per second of the foreground app via native Windows ETW Present events.</summary>
    public double? Fps { get; set; }

    /// <summary>1% low FPS of the foreground app (slowest 1% frame intervals in the window).</summary>
    public double? Fps1Low { get; set; }

    /// <summary>
    /// <see langword="true"/> when the Intel Control Library supplied GPU
    /// power telemetry. Needs no third-party tool.
    /// </summary>
    public bool IgclActive { get; set; }

    /// <summary>
    /// <see langword="true"/> when Intel Level Zero supplied GPU telemetry.
    /// This needs no third-party tool.
    /// </summary>
    public bool LevelZeroActive { get; set; }

    /// <summary>
    /// <see langword="true"/> when native Windows ETW Present monitoring is
    /// active to measure live foreground FPS without external tools.
    /// </summary>
    public bool EtwFpsActive { get; set; }

    public List<GpuReading> Gpus { get; set; } = [];
}

/// <summary>
/// Reads CPU power, clocks, memory and per-GPU load without a kernel driver.
/// </summary>
/// <remarks>
/// <para>
/// Power comes from the Windows "Energy Meter" performance counters, which
/// surface the CPU's RAPL energy domains through the in-box Energy Meter
/// Interface. <c>Energy</c> is a running total in picowatt-hours (pWh, where
/// 1 pWh = 3.6 nJ) and <c>Time</c> is in milliseconds, making
/// <c>watts = (dEnergy * 3.6) / dTime / 1e6</c>.
/// </para>
/// <para>
/// This deliberately avoids MSR reads. Tools like HWiNFO get per-component
/// power (including discrete GPU wattage and VRM temperatures) by installing a
/// ring-0 driver; that is the same class of driver as WinRing0, which this
/// build removes because Defender flags it.
/// </para>
/// </remarks>
public sealed class SystemSensors : IDisposable
{
    private const string EnergyCat = "Energy Meter";

    // RAPL domain instance names. PKG is the whole package, PP0 the cores,
    // PP1 the integrated GPU.
    private const string RaplPkg = "RAPL_Package0_PKG";
    private const string RaplPP0 = "RAPL_Package0_PP0";
    private const string RaplPP1 = "RAPL_Package0_PP1";

    private readonly Dictionary<string, (double Energy, double Time)> _lastEnergy = [];

    /// <summary>
    /// Last good wattage per RAPL domain, held while a new sample accumulates.
    /// </summary>
    private readonly Dictionary<string, double> _lastWatts = [];

    /// <summary>
    /// Shortest energy window that yields a correct figure, in counter
    /// milliseconds.
    /// </summary>
    /// <remarks>
    /// The Energy Meter counter only advances about once a second, so a
    /// shorter window catches a partial update and under-reports badly -
    /// measured 7.0 W over 250 ms against 16.8 W over 1000 ms for the same
    /// load. Sampling on a 1 s timer sat right on that boundary, so ordinary
    /// timer jitter was enough to produce the wrong answer.
    /// </remarks>
    private const double MinEnergyWindowMs = 900;

    private PerformanceCounter _cpuPerf;
    private readonly Dictionary<string, (PerformanceCounter Energy, PerformanceCounter Time)> _raplCounters = new(StringComparer.Ordinal);
    private double _ramTotalMB;
    private double _baseMHz;
    private long _prevIdleTime, _prevKernelTime, _prevUserTime;
    private bool _hasCpuTimes;

    private readonly Dictionary<string, (ulong RunningTime, ulong Timestamp)> _lastGpuEngineSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (ulong RunningTime, ulong Timestamp)> _nextGpuEngineSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, double>> _engineLoadByLuid = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (double Load, double DedicatedVram, double SharedVram)> _gpuPerfResult = new(StringComparer.OrdinalIgnoreCase);

    private ManagementObjectSearcher _gpuEngineSearcher;
    private ManagementObjectSearcher _gpuMemSearcher;
    private ManagementObjectSearcher _batterySearcher;

    // Direct Win32 PDH queries for low-overhead GPU Engine utilization and VRAM.
    private IntPtr _pdhMemQuery;
    private IntPtr _pdhDedicatedCounter;
    private IntPtr _pdhSharedCounter;
    private IntPtr _pdhEngQuery;
    private IntPtr _pdhEngCounter;
    private IntPtr _pdhEngStagingQuery;
    private IntPtr _pdhEngStagingCounter;
    private long _lastEngRefreshStamp;
    private IntPtr _pdhBuf;
    private uint _pdhBufSize;

    private List<GpuReading> _adapters = [];
    private readonly HashSet<uint> _skipDiscreteIds = [];
    private readonly Dictionary<uint, long> _dgpuIdleSince = [];
    private const double DgpuIdleGuardSec = 10.0;
    private readonly EtwFpsMonitor _etwFps = new();
    private readonly LevelZeroSensors _ze = new();
    private readonly IgclSensors _igcl = new();
    private bool _disposed;

    /// <summary>
    /// When <see langword="true"/>, skips Level Zero / IGCL polling for discrete
    /// GPUs so a disabled dGPU is never probed or woken.
    /// </summary>
    public bool DiscreteGpuDisabled { get; set; }

    private const uint PdhFmtDouble = 0x00000200;
    private const int PdhMoreData = unchecked((int)0x800007D2);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)]
        public uint CStatus;

        [FieldOffset(8)]
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr szName;
        public PDH_FMT_COUNTERVALUE FmtValue;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArrayW(
        IntPtr hCounter,
        uint dwFormat,
        ref uint lpdwBufferSize,
        out uint lpdwItemCount,
        IntPtr ItemBuffer);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr hQuery);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    /// <summary>
    /// <see langword="true"/> once at least one prior sample exists, so power
    /// deltas are meaningful. The first <see cref="Read"/> returns no wattage.
    /// </summary>
    public bool HasPowerBaseline { get; private set; }

    /// <summary>
    /// Display adapters discovered during initialization, without performing
    /// a live telemetry read.
    /// </summary>
    public IReadOnlyList<GpuReading> Adapters => _adapters;

    public SystemSensors()
    {
        TryInit();
    }

    private void TryInit()
    {
        // Prime Win32 CPU time baseline and physical RAM capacity with zero
        // WMI or PerformanceCounter overhead.
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            _prevIdleTime = idle;
            _prevKernelTime = kernel;
            _prevUserTime = user;
            _hasCpuTimes = true;
        }

        MEMORYSTATUSEX mem = new() { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            _ramTotalMB = mem.ullTotalPhys / 1048576.0;
        }

        try
        {
            _cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
            _cpuPerf.NextValue();
        }
        catch { _cpuPerf = null; }

        try
        {
            using RegistryKey k = Registry.LocalMachine.OpenSubKey(
                @"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            _baseMHz = Convert.ToDouble(k?.GetValue("~MHz") ?? 0, CultureInfo.InvariantCulture);
        }
        catch { _baseMHz = 0; }

        _adapters = EnumerateAdapters();

        // Prime RAPL baselines and initialize fast native PDH GPU counters
        // (falling back to WMI searchers only if PDH is unavailable; battery WMI
        // searcher is deferred until actually running on DC).
        SampleEnergy(RaplPkg);
        SampleEnergy(RaplPP0);
        SampleEnergy(RaplPP1);
        InitPdhGpuCounters();
        if (_pdhMemQuery == IntPtr.Zero || _pdhEngQuery == IntPtr.Zero)
        {
            EnsureWmiGpuFallback();
        }
    }

    /// <summary>
    /// Enumerates display adapters and their LUIDs via DXGI, skipping software
    /// adapters like the Microsoft Basic Render Driver.
    /// </summary>
    private static List<GpuReading> EnumerateAdapters()
    {
        List<GpuReading> list = [];
        try
        {
            foreach (Dxgi.AdapterInfo a in Dxgi.EnumAdapters())
            {
                // software adapter: no vendor silicon behind it
                if (a.Name.IndexOf("Basic Render", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                bool discrete = a.DedicatedVideoMemory > 512L * 1024 * 1024;
                list.Add(new GpuReading
                {
                    Name = a.Name,
                    Luid = a.Luid,
                    DeviceId = a.DeviceId,
                    // an integrated GPU carves a small aperture out of system
                    // RAM; a discrete card reports its own large pool
                    Discrete = discrete,
                    // For an integrated GPU the dedicated figure is a token
                    // 128 MB it never actually fills, while its real working
                    // set comes out of shared system memory - so show that as
                    // the capacity instead.
                    VramTotalMB = (discrete ? a.DedicatedVideoMemory : a.SharedSystemMemory) / 1048576.0,
                });
            }
        }
        catch { }
        return list;
    }

    /// <summary>
    /// Enables or pauses the real-time ETW FPS session when telemetry consumers
    /// become visible or go idle.
    /// </summary>
    public void SetFpsMonitoringActive(bool active) => _etwFps.SetActive(active);

    /// <summary>
    /// Reads one snapshot of every available sensor.
    /// </summary>
    public SensorSnapshot Read()
    {
        SensorSnapshot s = new();

        bool hadBaseline = HasPowerBaseline;
        s.CpuPackageWatts = ReadWatts(RaplPkg);
        s.CpuCoresWatts = ReadWatts(RaplPP0);
        double? igpuWatts = ReadWatts(RaplPP1);
        HasPowerBaseline = true;

        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            if (_hasCpuTimes)
            {
                long dIdle = idle - _prevIdleTime;
                long dTotal = (kernel - _prevKernelTime) + (user - _prevUserTime);
                if (dTotal > 0)
                {
                    double pct = (dTotal - dIdle) * 100.0 / dTotal;
                    s.CpuLoadPercent = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
                }
            }
            _prevIdleTime = idle;
            _prevKernelTime = kernel;
            _prevUserTime = user;
            _hasCpuTimes = true;
        }
        try
        {
            // "% Processor Performance" is a percentage of the base clock, and
            // goes above 100 when boosting.
            double perf = _cpuPerf?.NextValue() ?? 0;
            s.CpuMHz = _baseMHz * perf / 100.0;
        }
        catch { }

        MEMORYSTATUSEX mem = new() { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            double totalMb = mem.ullTotalPhys / 1048576.0;
            double availMb = mem.ullAvailPhys / 1048576.0;
            _ramTotalMB = totalMb;
            s.RamTotalMB = totalMb;
            s.RamUsedMB = totalMb > availMb ? totalMb - availMb : 0;
        }

        s.BatteryWatts = ReadBatteryWatts();

        Dictionary<string, (double Load, double DedicatedVram, double SharedVram)> gpuPerf = ReadGpuCounters();
        foreach (GpuReading a in _adapters)
        {
            GpuReading g = new()
            {
                Name = a.Name,
                Luid = a.Luid,
                DeviceId = a.DeviceId,
                Discrete = a.Discrete,
                VramTotalMB = a.VramTotalMB,
                // only the iGPU has a RAPL domain
                Watts = a.Discrete ? null : igpuWatts,
                PowerOnCpuPackage = !a.Discrete && hadBaseline && !igpuWatts.HasValue,
            };
            if (gpuPerf.TryGetValue(a.Luid, out (double Load, double DedicatedVram, double SharedVram) v))
            {
                g.LoadPercent = v.Load;
                double vramBytes = a.Discrete
                    ? (v.DedicatedVram > 0 || v.SharedVram == 0 ? v.DedicatedVram : v.SharedVram)
                    : (v.DedicatedVram + v.SharedVram);
                g.VramUsedMB = vramBytes / 1048576.0;
            }
            s.Gpus.Add(g);
        }

        _skipDiscreteIds.Clear();
        long nowStamp = Stopwatch.GetTimestamp();
        foreach (GpuReading g in s.Gpus)
        {
            if (!g.Discrete || g.DeviceId == 0)
            {
                continue;
            }
            if (DiscreteGpuDisabled)
            {
                _skipDiscreteIds.Add(g.DeviceId);
                continue;
            }
            if (g.LoadPercent > 0.1)
            {
                _dgpuIdleSince.Remove(g.DeviceId);
            }
            else if (!_dgpuIdleSince.TryGetValue(g.DeviceId, out long idleStart))
            {
                _dgpuIdleSince[g.DeviceId] = nowStamp;
            }
            else if ((nowStamp - idleStart) / (double)Stopwatch.Frequency >= DgpuIdleGuardSec)
            {
                _skipDiscreteIds.Add(g.DeviceId);
            }
        }

        ISet<uint> skip = _skipDiscreteIds.Count > 0 ? _skipDiscreteIds : null;
        EnrichFromLevelZero(s, skip);
        EnrichFromIgcl(s, skip);
        s.EtwFpsActive = _etwFps.Available;
        var fps = _etwFps.ReadFps();
        s.Fps = fps?.Avg;
        s.Fps1Low = fps?.Low1Percent;
        return s;
    }

    /// <summary>
    /// Overlays Intel Level Zero's readings: GPU clocks and discrete-GPU
    /// temperature, neither of which Windows exposes, with no extra software.
    /// </summary>
    private void EnrichFromLevelZero(SensorSnapshot s, ISet<uint> skipDeviceIds)
    {
        List<ZeGpu> gpus = _ze.Read(skipDeviceIds);
        s.LevelZeroActive = _ze.Available;
        if (!_ze.Available)
        {
            return;
        }

        foreach (ZeGpu z in gpus)
        {
            foreach (GpuReading g in s.Gpus)
            {
                // match on PCI device ID rather than list order, which Level
                // Zero and DXGI do not necessarily agree on
                if (g.DeviceId != z.DeviceId)
                {
                    continue;
                }

                g.CoreMHz ??= z.CoreMHz;
                g.MemoryMHz ??= z.MemoryMHz;
                g.TempC ??= z.TempC;
                if (g.Discrete)
                {
                    g.Watts ??= z.Watts;
                }
                break;
            }
        }
    }

    /// <summary>
    /// Overlays Intel Control Library telemetry: discrete GPU power (when
    /// Level Zero does not supply it), voltage, and fallback clocks/temps.
    /// </summary>
    private void EnrichFromIgcl(SensorSnapshot s, ISet<uint> skipDeviceIds)
    {
        List<IgclGpu> gpus = _igcl.Read(skipDeviceIds);
        s.IgclActive = _igcl.Available;
        if (!_igcl.Available)
        {
            return;
        }

        foreach (IgclGpu ig in gpus)
        {
            GpuReading match = MatchIgclAdapter(s.Gpus, ig);
            if (match is null)
            {
                continue;
            }

            match.CoreMHz ??= ig.CoreMHz;
            match.Volts ??= ig.Volts;
            match.TempC ??= ig.TempC;

            // Only apply IGCL energy-counter wattage to discrete GPUs. On hybrid
            // systems the iGPU's IGCL energy counter tracks platform/package draw
            // (~8-16 W idle) rather than the iGPU rail (RAPL PP1).
            if (match.Discrete)
            {
                match.Watts ??= ig.Watts;
                if (match.Watts.HasValue)
                {
                    match.PowerOnCpuPackage = false;
                }
            }
        }
    }

    private static GpuReading MatchIgclAdapter(List<GpuReading> gpus, IgclGpu ig)
    {
        if (!string.IsNullOrEmpty(ig.Luid))
        {
            foreach (GpuReading g in gpus)
            {
                if (string.Equals(g.Luid, ig.Luid, StringComparison.OrdinalIgnoreCase))
                {
                    return g;
                }
            }
        }

        if (ig.DeviceId != 0)
        {
            GpuReading devMatch = null;
            int devMatches = 0;
            foreach (GpuReading g in gpus)
            {
                if (g.DeviceId == ig.DeviceId)
                {
                    devMatch = g;
                    devMatches++;
                }
            }
            if (devMatches == 1)
            {
                return devMatch;
            }
        }

        // Last-resort fallback only when IGCL did not report adapter identity.
        if (string.IsNullOrEmpty(ig.Luid) && ig.DeviceId == 0 && ig.CoreMHz.HasValue)
        {
            GpuReading clkMatch = null;
            int clkMatches = 0;
            foreach (GpuReading g in gpus)
            {
                if (g.CoreMHz.HasValue && Math.Abs(g.CoreMHz.Value - ig.CoreMHz.Value) < 1.0)
                {
                    clkMatch = g;
                    clkMatches++;
                }
            }
            if (clkMatches == 1)
            {
                return clkMatch;
            }
        }

        return null;
    }

    #region RAPL
    private (PerformanceCounter Energy, PerformanceCounter Time)? GetRaplCounters(string instance)
    {
        if (_raplCounters.TryGetValue(instance, out var existing))
        {
            return existing;
        }
        try
        {
            PerformanceCounter e = new(EnergyCat, "Energy", instance);
            PerformanceCounter t = new(EnergyCat, "Time", instance);
            var pair = (e, t);
            _raplCounters[instance] = pair;
            return pair;
        }
        catch
        {
            return null;
        }
    }

    private (double Energy, double Time)? SampleEnergy(string instance)
    {
        try
        {
            var pair = GetRaplCounters(instance);
            if (!pair.HasValue)
            {
                return null;
            }
            (double, double) sample = (pair.Value.Energy.RawValue, pair.Value.Time.RawValue);
            _lastEnergy[instance] = sample;
            return sample;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Power for a RAPL domain, from the change in its energy counter.
    /// </summary>
    private double? ReadWatts(string instance)
    {
        if (!_lastEnergy.TryGetValue(instance, out (double Energy, double Time) prev))
        {
            SampleEnergy(instance);
            return null;
        }

        try
        {
            var pair = GetRaplCounters(instance);
            if (!pair.HasValue)
            {
                return null;
            }

            double energy = pair.Value.Energy.RawValue;
            double time = pair.Value.Time.RawValue;

            double dE = energy - prev.Energy;
            double dT = time - prev.Time;

            // Not enough counter time has passed for a trustworthy figure:
            // keep the baseline where it is so the window keeps growing, and
            // report the last good value rather than a wrong one.
            if (dT < MinEnergyWindowMs)
            {
                return _lastWatts.TryGetValue(instance, out double held) ? held : null;
            }

            _lastEnergy[instance] = (energy, time);

            if (dT <= 0 || dE < 0)
            {
                return null;
            }

            // Energy is in picowatt-hours (pWh = 3.6e-9 J), time in milliseconds:
            //   (dE pWh) / (dT ms) = (dE * 3.6e-9 J) / (dT * 1e-3 s)
            //                      = (dE * 3.6 / dT) * 1e-6 W
            double watts = dE * 3.6 / dT / 1e6;

            // a counter wrap or a stall produces nonsense; drop it rather than
            // display a spike
            if (watts is < 0 or >= 400)
            {
                return null;
            }

            _lastWatts[instance] = watts;
            return watts;
        }
        catch
        {
            if (_raplCounters.TryGetValue(instance, out var bad))
            {
                bad.Energy?.Dispose();
                bad.Time?.Dispose();
                _raplCounters.Remove(instance);
            }
            return null;
        }
    }
    #endregion

    #region GPU
    /// <summary>
    /// Per-adapter load (max across engines) and dedicated/shared memory, keyed by LUID.
    /// </summary>
    /// <remarks>
    /// Computes per-engine utilization from <c>Win32_PerfRawData_GPUPerformanceCounters_GPUEngine</c>
    /// deltas (<c>dRunningTime / dTimestamp_Sys100NS</c>) because one-shot queries on the
    /// <c>PerfFormattedData</c> class return 0 without a WbemRefresher.
    /// </remarks>
    private void PrimeGpuEngineSamples()
    {
        if (_gpuEngineSearcher is null) return;
        try
        {
            using ManagementObjectCollection results = _gpuEngineSearcher.Get();
            foreach (ManagementBaseObject o in results)
            {
                using (o)
                {
                    string name = o["Name"] as string;
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }
                    ulong runTime = Convert.ToUInt64(o["RunningTime"], CultureInfo.InvariantCulture);
                    ulong ts = Convert.ToUInt64(o["Timestamp_Sys100NS"], CultureInfo.InvariantCulture);
                    _lastGpuEngineSamples[name] = (runTime, ts);
                }
            }
        }
        catch { }
    }

    private void InitPdhGpuCounters()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out IntPtr memQ) == 0)
        {
            if (PdhAddEnglishCounterW(memQ, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out IntPtr dedC) == 0 &&
                PdhAddEnglishCounterW(memQ, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out IntPtr shrC) == 0 &&
                PdhCollectQueryData(memQ) == 0)
            {
                _pdhMemQuery = memQ;
                _pdhDedicatedCounter = dedC;
                _pdhSharedCounter = shrC;
            }
            else
            {
                _ = PdhCloseQuery(memQ);
            }
        }

        if (TryOpenPdhEngineQuery(out IntPtr engQ, out IntPtr engC))
        {
            _pdhEngQuery = engQ;
            _pdhEngCounter = engC;
            _lastEngRefreshStamp = Stopwatch.GetTimestamp();
        }
    }

    private static bool TryOpenPdhEngineQuery(out IntPtr query, out IntPtr counter)
    {
        query = IntPtr.Zero;
        counter = IntPtr.Zero;
        if (PdhOpenQueryW(null, IntPtr.Zero, out IntPtr q) != 0)
        {
            return false;
        }
        if (PdhAddEnglishCounterW(q, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out IntPtr c) != 0 ||
            PdhCollectQueryData(q) != 0)
        {
            _ = PdhCloseQuery(q);
            return false;
        }
        query = q;
        counter = c;
        return true;
    }

    private void EnsureWmiGpuFallback()
    {
        EnumerationOptions fastEnum = new()
        {
            Rewindable = false,
            ReturnImmediately = true,
        };
        if (_gpuEngineSearcher is null)
        {
            _gpuEngineSearcher = new ManagementObjectSearcher(
                new ManagementScope(@"root\CIMV2"),
                new ObjectQuery("SELECT Name, RunningTime, Timestamp_Sys100NS FROM Win32_PerfRawData_GPUPerformanceCounters_GPUEngine"),
                fastEnum);
            PrimeGpuEngineSamples();
        }
        _gpuMemSearcher ??= new ManagementObjectSearcher(
            new ManagementScope(@"root\CIMV2"),
            new ObjectQuery("SELECT Name, DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory"),
            fastEnum);
    }

    private bool TryFetchPdhArray(IntPtr counter, out uint count, out int stride)
    {
        stride = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
        uint size = _pdhBufSize;
        int rc = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out count, _pdhBuf);
        if (rc == PdhMoreData || (_pdhBuf == IntPtr.Zero && size > 0))
        {
            uint allocSize = Math.Max(size, 4096u);
            IntPtr next = _pdhBuf == IntPtr.Zero
                ? Marshal.AllocHGlobal((int)allocSize)
                : Marshal.ReAllocHGlobal(_pdhBuf, (IntPtr)allocSize);
            _pdhBuf = next;
            _pdhBufSize = allocSize;
            size = allocSize;
            rc = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out count, _pdhBuf);
        }
        return rc == 0 && _pdhBuf != IntPtr.Zero;
    }

    private static bool TryReadPdhEntry(IntPtr itemPtr, out IntPtr namePtr, out double value)
    {
        namePtr = Marshal.ReadIntPtr(itemPtr, 0);
        uint cStatus = unchecked((uint)Marshal.ReadInt32(itemPtr, IntPtr.Size));
        if (namePtr == IntPtr.Zero || cStatus > 1)
        {
            value = 0;
            return false;
        }
        value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(itemPtr, IntPtr.Size + 8));
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private bool TryReadPdhGpuEngine()
    {
        if (_pdhEngQuery == IntPtr.Zero)
        {
            return false;
        }

        // Swap in a previously primed staging query (picks up new game PIDs
        // with zero dropped frames across the 1-2s poll delta).
        if (_pdhEngStagingQuery != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_pdhEngQuery);
            _pdhEngQuery = _pdhEngStagingQuery;
            _pdhEngCounter = _pdhEngStagingCounter;
            _pdhEngStagingQuery = IntPtr.Zero;
            _pdhEngStagingCounter = IntPtr.Zero;
            _lastEngRefreshStamp = Stopwatch.GetTimestamp();
        }

        if (PdhCollectQueryData(_pdhEngQuery) != 0 ||
            !TryFetchPdhArray(_pdhEngCounter, out uint count, out int stride))
        {
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            IntPtr itemPtr = IntPtr.Add(_pdhBuf, (int)(i * (uint)stride));
            if (!TryReadPdhEntry(itemPtr, out IntPtr namePtr, out double util) || util <= 0)
            {
                continue;
            }
            string name = Marshal.PtrToStringUni(namePtr);
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }
            string luid = LuidOf(name);
            if (luid is null)
            {
                continue;
            }
            string engine = EngineOf(name);
            if (!_engineLoadByLuid.TryGetValue(luid, out Dictionary<string, double> engines))
            {
                engines = new(StringComparer.OrdinalIgnoreCase);
                _engineLoadByLuid[luid] = engines;
            }
            engines.TryGetValue(engine, out double curEng);
            engines[engine] = curEng + util;
        }

        foreach (KeyValuePair<string, Dictionary<string, double>> kv in _engineLoadByLuid)
        {
            if (kv.Value.Count == 0) continue;
            double maxEngine = 0;
            foreach (double engLoad in kv.Value.Values)
            {
                if (engLoad > maxEngine)
                {
                    maxEngine = engLoad;
                }
            }
            _gpuPerfResult[kv.Key] = (Math.Min(maxEngine, 100.0), 0, 0);
        }

        // Periodically stage a fresh wildcard expansion so newly launched games
        // appear without resetting the active sample baseline.
        if (Stopwatch.GetTimestamp() - _lastEngRefreshStamp >= Stopwatch.Frequency * 12)
        {
            if (TryOpenPdhEngineQuery(out IntPtr stgQ, out IntPtr stgC))
            {
                _pdhEngStagingQuery = stgQ;
                _pdhEngStagingCounter = stgC;
            }
        }
        return true;
    }

    private bool TryReadPdhGpuMemory()
    {
        if (_pdhMemQuery == IntPtr.Zero || PdhCollectQueryData(_pdhMemQuery) != 0)
        {
            return false;
        }

        if (!TryFetchPdhArray(_pdhDedicatedCounter, out uint dedCount, out int stride))
        {
            return false;
        }
        for (uint i = 0; i < dedCount; i++)
        {
            IntPtr itemPtr = IntPtr.Add(_pdhBuf, (int)(i * (uint)stride));
            if (!TryReadPdhEntry(itemPtr, out IntPtr namePtr, out double ded))
            {
                continue;
            }
            string name = Marshal.PtrToStringUni(namePtr);
            string luid = string.IsNullOrEmpty(name) ? null : LuidOf(name);
            if (luid is null) continue;
            _gpuPerfResult.TryGetValue(luid, out (double Load, double DedicatedVram, double SharedVram) cur);
            _gpuPerfResult[luid] = (cur.Load, cur.DedicatedVram + ded, cur.SharedVram);
        }

        if (!TryFetchPdhArray(_pdhSharedCounter, out uint shrCount, out stride))
        {
            return false;
        }
        for (uint i = 0; i < shrCount; i++)
        {
            IntPtr itemPtr = IntPtr.Add(_pdhBuf, (int)(i * (uint)stride));
            if (!TryReadPdhEntry(itemPtr, out IntPtr namePtr, out double shr))
            {
                continue;
            }
            string name = Marshal.PtrToStringUni(namePtr);
            string luid = string.IsNullOrEmpty(name) ? null : LuidOf(name);
            if (luid is null) continue;
            _gpuPerfResult.TryGetValue(luid, out (double Load, double DedicatedVram, double SharedVram) cur);
            _gpuPerfResult[luid] = (cur.Load, cur.DedicatedVram, cur.SharedVram + shr);
        }

        return true;
    }

    private Dictionary<string, (double Load, double DedicatedVram, double SharedVram)> ReadGpuCounters()
    {
        _gpuPerfResult.Clear();
        _nextGpuEngineSamples.Clear();
        foreach (Dictionary<string, double> engDict in _engineLoadByLuid.Values)
        {
            engDict.Clear();
        }

        bool engineOk = TryReadPdhGpuEngine();
        if (!engineOk)
        {
            EnsureWmiGpuFallback();
        }

        if (!engineOk && _gpuEngineSearcher is not null)
        {
            try
            {
                using ManagementObjectCollection results = _gpuEngineSearcher.Get();
                foreach (ManagementBaseObject o in results)
                {
                    using (o)
                    {
                        string name = o["Name"] as string;
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        ulong runTime = Convert.ToUInt64(o["RunningTime"], CultureInfo.InvariantCulture);
                        ulong ts = Convert.ToUInt64(o["Timestamp_Sys100NS"], CultureInfo.InvariantCulture);
                        _nextGpuEngineSamples[name] = (runTime, ts);

                        if (!_lastGpuEngineSamples.TryGetValue(name, out (ulong RunningTime, ulong Timestamp) prev) ||
                            ts <= prev.Timestamp || runTime < prev.RunningTime)
                        {
                            continue;
                        }

                        string luid = LuidOf(name);
                        if (luid is null)
                        {
                            continue;
                        }

                        double dt = ts - prev.Timestamp;
                        double dr = runTime - prev.RunningTime;
                        double util = Math.Min(100.0, 100.0 * dr / dt);
                        if (util <= 0)
                        {
                            continue;
                        }

                        string engine = EngineOf(name);
                        if (!_engineLoadByLuid.TryGetValue(luid, out Dictionary<string, double> engines))
                        {
                            engines = new(StringComparer.OrdinalIgnoreCase);
                            _engineLoadByLuid[luid] = engines;
                        }
                        engines.TryGetValue(engine, out double curEng);
                        engines[engine] = curEng + util;
                    }
                }

                _lastGpuEngineSamples.Clear();
                foreach (KeyValuePair<string, (ulong RunningTime, ulong Timestamp)> kv in _nextGpuEngineSamples)
                {
                    _lastGpuEngineSamples[kv.Key] = kv.Value;
                }

                foreach (KeyValuePair<string, Dictionary<string, double>> kv in _engineLoadByLuid)
                {
                    if (kv.Value.Count == 0) continue;
                    double maxEngine = 0;
                    foreach (double engLoad in kv.Value.Values)
                    {
                        if (engLoad > maxEngine)
                        {
                            maxEngine = engLoad;
                        }
                    }
                    _gpuPerfResult[kv.Key] = (Math.Min(maxEngine, 100.0), 0, 0);
                }
            }
            catch { }
        }

        bool memOk = TryReadPdhGpuMemory();
        if (!memOk)
        {
            EnsureWmiGpuFallback();
        }

        if (!memOk && _gpuMemSearcher is not null)
        {
            try
            {
                using ManagementObjectCollection results = _gpuMemSearcher.Get();
                foreach (ManagementBaseObject o in results)
                {
                    using (o)
                    {
                        string name = o["Name"] as string;
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        string luid = LuidOf(name);
                        if (luid is null)
                        {
                            continue;
                        }

                        double ded = Convert.ToDouble(o["DedicatedUsage"], CultureInfo.InvariantCulture);
                        double shr = Convert.ToDouble(o["SharedUsage"], CultureInfo.InvariantCulture);
                        _gpuPerfResult.TryGetValue(luid, out (double Load, double DedicatedVram, double SharedVram) cur);
                        _gpuPerfResult[luid] = (cur.Load, cur.DedicatedVram + ded, cur.SharedVram + shr);
                    }
                }
            }
            catch { }
        }

        return _gpuPerfResult;
    }

    private static string EngineOf(string instanceName)
    {
        int i = instanceName.IndexOf("phys_", StringComparison.Ordinal);
        return i >= 0 ? instanceName.Substring(i) : "_default";
    }

    /// <summary>
    /// Pulls the <c>luid_0xHHHHHHHH_0xLLLLLLLL</c> prefix out of a GPU
    /// performance counter instance name without intermediate array allocations.
    /// </summary>
    private string LuidOf(string instanceName)
    {
        int i = instanceName.IndexOf("luid_", StringComparison.Ordinal);
        if (i < 0)
        {
            return null;
        }

        // Fast path: match directly against known adapter LUIDs with zero allocations.
        for (int a = 0; a < _adapters.Count; a++)
        {
            string known = _adapters[a].Luid;
            if (!string.IsNullOrEmpty(known) &&
                instanceName.Length - i >= known.Length &&
                string.Compare(instanceName, i, known, 0, known.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
                (instanceName.Length == i + known.Length || instanceName[i + known.Length] == '_'))
            {
                return known;
            }
        }

        int sep1 = instanceName.IndexOf('_', i + 5);
        if (sep1 < 0) return null;
        int sep2 = instanceName.IndexOf('_', sep1 + 1);
        return sep2 < 0
            ? instanceName.Substring(i)
            : instanceName.Substring(i, sep2 - i);
    }
    #endregion

    /// <summary>
    /// Whole-system draw while on battery, in watts. Returns
    /// <see langword="null"/> on AC, skipping the WMI query completely.
    /// </summary>
    private double? ReadBatteryWatts()
    {
        if (GetSystemPowerStatus(out SYSTEM_POWER_STATUS status) && status.ACLineStatus == 1)
        {
            return null;
        }
        _batterySearcher ??= new ManagementObjectSearcher(
            new ManagementScope(@"root\WMI"),
            new ObjectQuery("SELECT DischargeRate, Discharging FROM BatteryStatus"),
            new EnumerationOptions { Rewindable = false, ReturnImmediately = true });

        try
        {
            using ManagementObjectCollection results = _batterySearcher.Get();
            foreach (ManagementBaseObject o in results)
            {
                using (o)
                {
                    if (o["Discharging"] is bool d && d)
                    {
                        double mW = Convert.ToDouble(o["DischargeRate"], CultureInfo.InvariantCulture);
                        if (mW > 0)
                        {
                            return mW / 1000.0;
                        }
                    }
                }
            }
        }
        catch { }
        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _cpuPerf?.Dispose();
        foreach (var pair in _raplCounters.Values)
        {
            pair.Energy?.Dispose();
            pair.Time?.Dispose();
        }
        _raplCounters.Clear();
        _gpuEngineSearcher?.Dispose();
        _gpuMemSearcher?.Dispose();
        _batterySearcher?.Dispose();
        if (_pdhMemQuery != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_pdhMemQuery);
            _pdhMemQuery = IntPtr.Zero;
        }
        if (_pdhEngQuery != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_pdhEngQuery);
            _pdhEngQuery = IntPtr.Zero;
        }
        if (_pdhEngStagingQuery != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_pdhEngStagingQuery);
            _pdhEngStagingQuery = IntPtr.Zero;
        }
        if (_pdhBuf != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_pdhBuf);
            _pdhBuf = IntPtr.Zero;
            _pdhBufSize = 0;
        }
        _igcl?.Dispose();
        _etwFps?.Dispose();
    }
}
