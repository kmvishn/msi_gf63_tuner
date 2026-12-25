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
using System.Runtime.InteropServices;

namespace MsiGf63Tuner.Common.Monitoring;

/// <summary>
/// Telemetry for one Intel GPU, read through Level Zero.
/// </summary>
public sealed class ZeGpu
{
    /// <summary>PCI device ID, used to match this against a DXGI adapter.</summary>
    public uint DeviceId { get; set; }

    public string Name { get; set; }

    /// <summary>Core clock in MHz.</summary>
    public double? CoreMHz { get; set; }

    /// <summary>Memory clock in MHz, where the GPU has its own memory.</summary>
    public double? MemoryMHz { get; set; }

    /// <summary>Hottest reported sensor, in degrees Celsius.</summary>
    public double? TempC { get; set; }

    /// <summary>GPU power in watts, derived from the sysman energy counter.</summary>
    public double? Watts { get; set; }
}

/// <summary>
/// Reads Intel GPU telemetry through the Level Zero "sysman" API, with no
/// kernel driver and no third-party tool.
/// </summary>
/// <remarks>
/// <para>
/// <c>ze_loader.dll</c> ships with the Intel graphics driver and lives in
/// System32, so this needs nothing extra installed. It provides GPU core and
/// memory clocks, the discrete GPU's temperature, and energy-counter power on
/// drivers that advance the sysman energy timestamp.
/// </para>
/// <para>
/// When a driver leaves the energy counter timestamp stalled, <see cref="ZeGpu.Watts"/>
/// stays <see langword="null"/> so callers fall back to IGCL.
/// </para>
/// </remarks>
public sealed class LevelZeroSensors
{
    private const string Lib = "ze_loader.dll";

    // ZE_STRUCTURE_TYPE_DEVICE_PROPERTIES
    private const int DevicePropertiesStype = 1;
    // ZES_STRUCTURE_TYPE_FREQ_PROPERTIES
    private const int FreqPropertiesStype = 1;
    private const int FreqDomainGpu = 0;
    private const int FreqDomainMemory = 1;
    private const ulong MinEnergyWindowUs = 200_000;
    private const double MaxWattsHoldSec = 5.0;

    #region interop
    [DllImport(Lib)] private static extern int zeInit(uint flags);
    [DllImport(Lib)] private static extern int zeDriverGet(ref uint count, IntPtr[] drivers);
    [DllImport(Lib)] private static extern int zeDeviceGet(IntPtr driver, ref uint count, IntPtr[] devices);
    [DllImport(Lib)] private static extern int zeDeviceGetProperties(IntPtr device, ref DeviceProperties props);
    [DllImport(Lib)] private static extern int zesDeviceEnumFrequencyDomains(IntPtr device, ref uint count, IntPtr[] handles);
    [DllImport(Lib)] private static extern int zesFrequencyGetProperties(IntPtr handle, ref FreqProperties props);
    [DllImport(Lib)] private static extern int zesFrequencyGetState(IntPtr handle, ref FrequencyState state);
    [DllImport(Lib)] private static extern int zesDeviceEnumTemperatureSensors(IntPtr device, ref uint count, IntPtr[] handles);
    [DllImport(Lib)] private static extern int zesTemperatureGetState(IntPtr handle, ref double celsius);
    [DllImport(Lib)] private static extern int zesDeviceEnumPowerDomains(IntPtr device, ref uint count, IntPtr[] handles);
    [DllImport(Lib)] private static extern int zesPowerGetEnergyCounter(IntPtr handle, ref EnergyCounter energy);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DeviceProperties
    {
        public int Stype;
        public IntPtr PNext;
        public int Type;
        public uint VendorId;
        public uint DeviceId;
        public uint Flags;
        public uint SubdeviceId;
        public uint CoreClockRate;
        public ulong MaxMemAllocSize;
        public uint MaxHardwareContexts;
        public uint MaxCommandQueuePriority;
        public uint NumThreadsPerEU;
        public uint PhysicalEUSimdWidth;
        public uint NumEUsPerSubslice;
        public uint NumSubslicesPerSlice;
        public uint NumSlices;
        public ulong TimerResolution;
        public uint TimestampValidBits;
        public uint KernelTimestampValidBits;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] Uuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FreqProperties
    {
        public int Stype;
        public IntPtr PNext;
        public int Type;
        public byte OnSubdevice;
        public uint SubdeviceId;
        public byte CanControl;
        public byte IsThrottleEventSupported;
        public double Min;
        public double Max;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnergyCounter
    {
        public ulong Energy;
        public ulong Timestamp;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrequencyState
    {
        public int Stype;
        public IntPtr PNext;
        public double CurrentVoltage;
        public double Request;
        public double Tdp;
        public double Efficient;
        public double Actual;
        public uint ThrottleReasons;
    }
    #endregion

    private sealed class CachedDevice
    {
        public uint DeviceId;
        public string Name;
        public (IntPtr Handle, int DomainType)[] FreqDomains;
        public IntPtr[] TempSensors;
        public IntPtr PowerDomain;
    }

    private bool _initialised;
    private bool _unavailable;
    private readonly List<CachedDevice> _cachedDevices = [];
    private readonly List<ZeGpu> _result = [];
    private readonly Dictionary<uint, (ulong Energy, ulong Time)> _lastEnergy = [];
    private readonly Dictionary<uint, (double Watts, long Stamp)> _lastWatts = [];

    /// <summary>
    /// <see langword="true"/> if the last <see cref="Read"/> returned data.
    /// </summary>
    public bool Available { get; private set; }

    /// <summary>
    /// Reads every Intel GPU Level Zero can see. Returns an empty list when the
    /// runtime is missing, rather than throwing.
    /// </summary>
    /// <param name="skipDeviceIds">Optional PCI device IDs to skip (e.g. parked/disabled dGPU).</param>
    public List<ZeGpu> Read(ISet<uint> skipDeviceIds = null)
    {
        _result.Clear();
        if (_unavailable)
        {
            return _result;
        }

        try
        {
            if (!_initialised)
            {
                // Older loaders gate sysman behind this; newer ones ignore it.
                // Harmless either way, and it must be set before zeInit().
                Environment.SetEnvironmentVariable("ZES_ENABLE_SYSMAN", "1");
                if (zeInit(0) != 0)
                {
                    _unavailable = true;
                    return _result;
                }
                CacheDevices();
                _initialised = true;
            }

            for (int i = 0; i < _cachedDevices.Count; i++)
            {
                CachedDevice dev = _cachedDevices[i];
                if (skipDeviceIds is not null && skipDeviceIds.Contains(dev.DeviceId))
                {
                    continue;
                }
                ZeGpu gpu = ReadDevice(dev);
                if (gpu is not null)
                {
                    _result.Add(gpu);
                }
            }
        }
        catch (DllNotFoundException)
        {
            // no Intel graphics runtime on this machine
            _unavailable = true;
        }
        catch (EntryPointNotFoundException)
        {
            // loader present but too old for the sysman entry points
            _unavailable = true;
        }
        catch { }

        Available = _result.Count > 0;
        return _result;
    }

    private void CacheDevices()
    {
        _cachedDevices.Clear();
        uint driverCount = 0;
        if (zeDriverGet(ref driverCount, null) != 0 || driverCount == 0)
        {
            return;
        }

        IntPtr[] drivers = new IntPtr[driverCount];
        if (zeDriverGet(ref driverCount, drivers) != 0)
        {
            return;
        }

        foreach (IntPtr driver in drivers)
        {
            uint deviceCount = 0;
            if (zeDeviceGet(driver, ref deviceCount, null) != 0 || deviceCount == 0)
            {
                continue;
            }

            IntPtr[] devices = new IntPtr[deviceCount];
            if (zeDeviceGet(driver, ref deviceCount, devices) != 0)
            {
                continue;
            }

            foreach (IntPtr device in devices)
            {
                DeviceProperties props = new() { Stype = DevicePropertiesStype };
                if (zeDeviceGetProperties(device, ref props) != 0)
                {
                    continue;
                }

                CachedDevice cd = new()
                {
                    DeviceId = props.DeviceId,
                    Name = props.Name?.Trim(),
                    FreqDomains = [],
                    TempSensors = [],
                };

                try
                {
                    uint count = 0;
                    if (zesDeviceEnumFrequencyDomains(device, ref count, null) == 0 && count > 0)
                    {
                        IntPtr[] handles = new IntPtr[count];
                        if (zesDeviceEnumFrequencyDomains(device, ref count, handles) == 0)
                        {
                            cd.FreqDomains = new (IntPtr, int)[count];
                            for (uint i = 0; i < count; i++)
                            {
                                FreqProperties fProps = new() { Stype = FreqPropertiesStype };
                                int type = zesFrequencyGetProperties(handles[i], ref fProps) == 0
                                    ? fProps.Type
                                    : -1;
                                cd.FreqDomains[i] = (handles[i], type);
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    uint count = 0;
                    if (zesDeviceEnumTemperatureSensors(device, ref count, null) == 0 && count > 0)
                    {
                        IntPtr[] handles = new IntPtr[count];
                        if (zesDeviceEnumTemperatureSensors(device, ref count, handles) == 0)
                        {
                            cd.TempSensors = handles;
                        }
                    }
                }
                catch { }

                try
                {
                    uint count = 0;
                    if (zesDeviceEnumPowerDomains(device, ref count, null) == 0 && count > 0)
                    {
                        IntPtr[] handles = new IntPtr[count];
                        if (zesDeviceEnumPowerDomains(device, ref count, handles) == 0)
                        {
                            cd.PowerDomain = handles[0];
                        }
                    }
                }
                catch { }

                _cachedDevices.Add(cd);
            }
        }
    }

    private ZeGpu ReadDevice(CachedDevice cd)
    {
        ZeGpu gpu = new()
        {
            DeviceId = cd.DeviceId,
            Name = cd.Name,
        };

        try
        {
            for (int i = 0; i < cd.FreqDomains.Length; i++)
            {
                FrequencyState state = new();
                if (zesFrequencyGetState(cd.FreqDomains[i].Handle, ref state) != 0 || state.Actual <= 0)
                {
                    continue;
                }

                int type = cd.FreqDomains[i].DomainType;
                if (type == FreqDomainGpu && !gpu.CoreMHz.HasValue)
                {
                    gpu.CoreMHz = state.Actual;
                    continue;
                }
                if (type == FreqDomainMemory && !gpu.MemoryMHz.HasValue)
                {
                    gpu.MemoryMHz = state.Actual;
                    continue;
                }

                if (i == 0 && !gpu.CoreMHz.HasValue)
                {
                    gpu.CoreMHz = state.Actual;
                }
                else if (!gpu.MemoryMHz.HasValue)
                {
                    gpu.MemoryMHz = state.Actual;
                }
            }
        }
        catch { }

        // Several sensors report for the same die; the hottest is the useful
        // one. An integrated GPU exposes none, since it sits on the CPU die.
        try
        {
            double hottest = 0;
            for (int i = 0; i < cd.TempSensors.Length; i++)
            {
                double t = 0;
                if (zesTemperatureGetState(cd.TempSensors[i], ref t) == 0 && t > hottest)
                {
                    hottest = t;
                }
            }
            if (hottest > 0)
            {
                gpu.TempC = hottest;
            }
        }
        catch { }

        gpu.Watts = ReadPower(cd.PowerDomain, cd.DeviceId);
        return gpu;
    }

    private double? ReadPower(IntPtr powerDomain, uint deviceId)
    {
        if (powerDomain == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            EnergyCounter ec = new();
            if (zesPowerGetEnergyCounter(powerDomain, ref ec) != 0 || (ec.Energy == 0 && ec.Timestamp == 0))
            {
                return null;
            }

            if (!_lastEnergy.TryGetValue(deviceId, out (ulong Energy, ulong Time) prev))
            {
                _lastEnergy[deviceId] = (ec.Energy, ec.Timestamp);
                return null;
            }

            if (ec.Timestamp <= prev.Time || ec.Energy < prev.Energy)
            {
                if (ec.Energy < prev.Energy)
                {
                    _lastEnergy[deviceId] = (ec.Energy, ec.Timestamp);
                    _lastWatts.Remove(deviceId);
                }
                return GetHeldWatts(deviceId);
            }

            ulong dT = ec.Timestamp - prev.Time;
            if (dT < MinEnergyWindowUs)
            {
                return GetHeldWatts(deviceId);
            }

            ulong dE = ec.Energy - prev.Energy;
            _lastEnergy[deviceId] = (ec.Energy, ec.Timestamp);

            // Energy is in microjoules and timestamp in microseconds, so dE / dT is watts.
            double watts = (double)dE / dT;
            if (watts is < 0 or >= 400)
            {
                return null;
            }

            _lastWatts[deviceId] = (watts, Stopwatch.GetTimestamp());
            return watts;
        }
        catch
        {
            return null;
        }
    }

    private double? GetHeldWatts(uint deviceId)
    {
        if (!_lastWatts.TryGetValue(deviceId, out var held))
        {
            return null;
        }
        double ageSec = (Stopwatch.GetTimestamp() - held.Stamp) / (double)Stopwatch.Frequency;
        if (ageSec <= MaxWattsHoldSec)
        {
            return held.Watts;
        }
        _lastWatts.Remove(deviceId);
        return null;
    }
}
