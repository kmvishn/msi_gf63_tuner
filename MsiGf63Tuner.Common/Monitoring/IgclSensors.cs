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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace MsiGf63Tuner.Common.Monitoring;

/// <summary>
/// Power telemetry for one Intel GPU, as reported by IGCL.
/// </summary>
public sealed class IgclGpu
{
    /// <summary>IGCL's own device index.</summary>
    public int Index { get; set; }

    /// <summary>DXGI adapter LUID string (<c>luid_0xHHHHHHHH_0xLLLLLLLL</c>), when available.</summary>
    public string Luid { get; set; }

    /// <summary>PCI device ID, when available.</summary>
    public uint DeviceId { get; set; }

    /// <summary>Core clock in MHz, used as a fallback match when LUID/PCI ID is unavailable.</summary>
    public double? CoreMHz { get; set; }

    /// <summary>Graphics-tile power in watts, derived from the energy counter.</summary>
    public double? Watts { get; set; }

    /// <summary>Core voltage in volts.</summary>
    public double? Volts { get; set; }

    /// <summary>Die temperature in Celsius, where the adapter reports one.</summary>
    public double? TempC { get; set; }
}

/// <summary>
/// Reads Intel GPU power telemetry through the Intel Control Library (IGCL) -
/// the same user-mode API Intel's own Arc Control uses.
/// </summary>
/// <remarks>
/// <para>
/// <c>ControlLib.dll</c> ships inside the graphics driver store, so nothing
/// extra needs installing and no kernel driver is involved. It provides the
/// graphics tile's own energy counter, which neither Windows nor Level Zero
/// exposes: the integrated GPU has no RAPL power domain and no Level Zero
/// power domain, yet IGCL still reports its energy.
/// </para>
/// <para>
/// Power is a delta: the counter is cumulative joules alongside a timestamp in
/// seconds, so watts is the change in one divided by the change in the other.
/// </para>
/// </remarks>
public sealed class IgclSensors : IDisposable
{
    #region interop
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string path);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, BestFitMapping = false, ThrowOnUnmappableChar = true, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    [DllImport("kernel32.dll", EntryPoint = "RtlZeroMemory")]
    private static extern void ZeroMemory(IntPtr destination, UIntPtr length);

    [StructLayout(LayoutKind.Sequential)]
    private struct InitArgs
    {
        public uint Size;
        public byte Version;
        public uint AppVersion;
        public uint Flags;
        public uint SupportedVersion;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] AppUID;
    }

    /// <summary>
    /// ctl_oc_telemetry_item_t: a bool, two enums, then an 8-byte union at an
    /// 8-byte aligned offset. 24 bytes in total.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = ItemSize)]
    private struct TelemetryItem
    {
        [FieldOffset(0)] public byte Supported;
        [FieldOffset(4)] public int Units;
        [FieldOffset(8)] public int Type;
        [FieldOffset(16)] public sbyte Int8Value;
        [FieldOffset(16)] public byte UInt8Value;
        [FieldOffset(16)] public short Int16Value;
        [FieldOffset(16)] public ushort UInt16Value;
        [FieldOffset(16)] public int Int32Value;
        [FieldOffset(16)] public uint UInt32Value;
        [FieldOffset(16)] public long Int64Value;
        [FieldOffset(16)] public ulong UInt64Value;
        [FieldOffset(16)] public float FloatValue;
        [FieldOffset(16)] public double DoubleValue;
    }

    private const int ItemSize = 24;
    private const double MinEnergyWindowSec = 0.2;
    private const double MaxWattsHoldSec = 5.0;

    // ctl_power_telemetry_t begins with uint32 Size and uint8 Version, then
    // pads to the first 8-byte aligned telemetry item.
    private const int FirstItemOffset = 8;

    // item order at the head of the struct
    private const int IdxTimeStamp = 0;
    private const int IdxEnergy = 1;
    private const int IdxVoltage = 2;
    private const int IdxFrequency = 3;
    private const int IdxTemperature = 4;

    private delegate int CtlInit(ref InitArgs args, out IntPtr hApi);
    private delegate int CtlEnumerateDevices(IntPtr hApi, ref uint count, IntPtr[] devices);
    private delegate int CtlGetDeviceProperties(IntPtr device, IntPtr props);
    private delegate int CtlPowerTelemetryGet(IntPtr device, IntPtr telemetry);
    #endregion

    private const int TelemetryBufSize = 4096;
    private IntPtr _lib, _hApi, _telemetryBuf;
    private IntPtr[] _devices = [];
    private (string Luid, uint DeviceId)[] _deviceIds = [];
    private CtlPowerTelemetryGet _telemetry;
    private bool _tried, _unavailable, _disposed;

    // previous (energy joules, timestamp seconds) per device, for the delta
    private readonly Dictionary<int, (double Energy, double Time)> _last = [];
    private readonly Dictionary<int, (double Watts, long Stamp)> _lastWatts = [];
    private readonly List<IgclGpu> _result = [];

    /// <summary><see langword="true"/> if the last read returned data.</summary>
    public bool Available { get; private set; }

    private bool Init()
    {
        if (_tried)
        {
            return !_unavailable;
        }
        _tried = true;

        try
        {
            string dll = FindControlLib();
            if (dll is null)
            {
                _unavailable = true;
                return false;
            }

            _lib = LoadLibrary(dll);
            if (_lib == IntPtr.Zero)
            {
                _unavailable = true;
                return false;
            }

            CtlInit init = (CtlInit)GetDelegate("ctlInit", typeof(CtlInit));
            CtlEnumerateDevices enumerate =
                (CtlEnumerateDevices)GetDelegate("ctlEnumerateDevices", typeof(CtlEnumerateDevices));
            _telemetry = (CtlPowerTelemetryGet)GetDelegate("ctlPowerTelemetryGet", typeof(CtlPowerTelemetryGet));

            if (init is null || enumerate is null || _telemetry is null)
            {
                _unavailable = true;
                return false;
            }

            InitArgs args = new()
            {
                Size = (uint)Marshal.SizeOf<InitArgs>(),
                Version = 0,
                AppVersion = 0x00010002,   // targeting IGCL 1.2
                AppUID = new byte[16],
            };

            if (init(ref args, out _hApi) != 0 || _hApi == IntPtr.Zero)
            {
                _unavailable = true;
                return false;
            }

            uint count = 0;
            if (enumerate(_hApi, ref count, null) != 0 || count == 0)
            {
                _unavailable = true;
                return false;
            }

            _devices = new IntPtr[count];
            if (enumerate(_hApi, ref count, _devices) != 0)
            {
                _unavailable = true;
                return false;
            }

            ReadDeviceIds();
            _telemetryBuf = Marshal.AllocHGlobal(TelemetryBufSize);
            return true;
        }
        catch
        {
            _unavailable = true;
            return false;
        }
    }

    /// <summary>
    /// Reads LUID and PCI device ID for each IGCL adapter via <c>ctlGetDeviceProperties</c>.
    /// </summary>
    private void ReadDeviceIds()
    {
        _deviceIds = new (string Luid, uint DeviceId)[_devices.Length];
        if (GetDelegate("ctlGetDeviceProperties", typeof(CtlGetDeviceProperties)) is not CtlGetDeviceProperties getProps)
        {
            return;
        }

        const int PropsSizeV1 = 320;
        const int PropsSizeV0 = 208;
        IntPtr pbuf = Marshal.AllocHGlobal(PropsSizeV1);
        IntPtr luidBuf = Marshal.AllocHGlobal(8);
        try
        {
            for (int i = 0; i < _devices.Length; i++)
            {
                if (!TryReadProps(getProps, _devices[i], pbuf, luidBuf, PropsSizeV1, 1) &&
                    !TryReadProps(getProps, _devices[i], pbuf, luidBuf, PropsSizeV0, 0))
                {
                    continue;
                }

                long rawLuid = Marshal.ReadInt64(luidBuf, 0);
                string luid = rawLuid != 0
                    ? $"luid_0x{(int)(rawLuid >> 32):X8}_0x{(uint)(rawLuid & 0xFFFFFFFF):X8}"
                    : null;
                uint devId = (uint)Marshal.ReadInt32(pbuf, 68);
                _deviceIds[i] = (luid, devId);
            }
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(luidBuf);
            Marshal.FreeHGlobal(pbuf);
        }
    }

    private static bool TryReadProps(
        CtlGetDeviceProperties getProps, IntPtr device, IntPtr pbuf, IntPtr luidBuf, int size, byte version)
    {
        for (int z = 0; z < size; z += 8)
        {
            Marshal.WriteInt64(pbuf, z, 0);
        }
        Marshal.WriteInt64(luidBuf, 0, 0);
        Marshal.WriteInt32(pbuf, 0, size);
        Marshal.WriteByte(pbuf, 4, version);
        Marshal.WriteIntPtr(pbuf, 8, luidBuf);
        Marshal.WriteInt32(pbuf, 16, 8);
        return getProps(device, pbuf) == 0;
    }

    private Delegate GetDelegate(string name, Type type)
    {
        IntPtr p = GetProcAddress(_lib, name);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, type);
    }

    /// <summary>
    /// Finds the newest 64-bit ControlLib.dll in the driver store. It is not on
    /// the DLL search path, so it has to be located and loaded explicitly.
    /// </summary>
    private static string FindControlLib()
    {
        try
        {
            string repo = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "DriverStore", "FileRepository");
            if (!Directory.Exists(repo))
            {
                return null;
            }

            string driverStoreLib = Directory.GetDirectories(repo, "iigd_*")
                .Select(d => Path.Combine(d, "ControlLib.dll"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (driverStoreLib is not null)
            {
                return driverStoreLib;
            }

            string sysLib = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ControlLib.dll");
            return File.Exists(sysLib) ? sysLib : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Reads telemetry for every Intel GPU IGCL can see. Adapters that report
    /// nothing (a parked discrete GPU does) are skipped.
    /// </summary>
    /// <param name="skipDeviceIds">Optional PCI device IDs to skip (e.g. parked/disabled dGPU).</param>
    public List<IgclGpu> Read(ISet<uint> skipDeviceIds = null)
    {
        _result.Clear();
        if (_disposed || !Init() || _telemetryBuf == IntPtr.Zero)
        {
            Available = false;
            return _result;
        }

        try
        {
            for (int i = 0; i < _devices.Length; i++)
            {
                uint devId = i < _deviceIds.Length ? _deviceIds[i].DeviceId : 0;
                if (skipDeviceIds is not null && devId != 0 && skipDeviceIds.Contains(devId))
                {
                    continue;
                }

                ZeroMemory(_telemetryBuf, (UIntPtr)TelemetryBufSize);
                Marshal.WriteInt32(_telemetryBuf, 0, TelemetryBufSize);
                Marshal.WriteByte(_telemetryBuf, 4, 1);

                if (_telemetry(_devices[i], _telemetryBuf) != 0)
                {
                    continue;
                }

                double? time = ItemAt(_telemetryBuf, IdxTimeStamp);
                double? energy = ItemAt(_telemetryBuf, IdxEnergy);

                IgclGpu gpu = new()
                {
                    Index = i,
                    Luid = i < _deviceIds.Length ? _deviceIds[i].Luid : null,
                    DeviceId = i < _deviceIds.Length ? _deviceIds[i].DeviceId : 0,
                    CoreMHz = ItemAt(_telemetryBuf, IdxFrequency),
                    Volts = ItemAt(_telemetryBuf, IdxVoltage),
                    TempC = ItemAt(_telemetryBuf, IdxTemperature),
                };

                if (energy.HasValue && time.HasValue)
                {
                    if (_last.TryGetValue(i, out (double Energy, double Time) prev))
                    {
                        double dE = energy.Value - prev.Energy;
                        double dT = time.Value - prev.Time;
                        if (dE < 0)
                        {
                            _last[i] = (energy.Value, time.Value);
                            _lastWatts.Remove(i);
                        }
                        else if (dT < MinEnergyWindowSec)
                        {
                            gpu.Watts = GetHeldWatts(i);
                        }
                        else
                        {
                            _last[i] = (energy.Value, time.Value);
                            double w = dE / dT;
                            if (w is >= 0 and < 400)
                            {
                                gpu.Watts = w;
                                _lastWatts[i] = (w, Stopwatch.GetTimestamp());
                            }
                        }
                    }
                    else
                    {
                        _last[i] = (energy.Value, time.Value);
                    }
                }

                // an adapter reporting nothing at all is parked; skip it rather
                // than adding a row of nulls
                if (gpu.CoreMHz.HasValue || gpu.Watts.HasValue || gpu.TempC.HasValue || gpu.Volts.HasValue)
                {
                    _result.Add(gpu);
                }
            }
        }
        catch { }

        Available = _result.Count > 0;
        return _result;
    }

    private double? GetHeldWatts(int deviceIndex)
    {
        if (!_lastWatts.TryGetValue(deviceIndex, out var held))
        {
            return null;
        }
        double ageSec = (Stopwatch.GetTimestamp() - held.Stamp) / (double)Stopwatch.Frequency;
        if (ageSec <= MaxWattsHoldSec)
        {
            return held.Watts;
        }
        _lastWatts.Remove(deviceIndex);
        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (_telemetryBuf != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_telemetryBuf);
            _telemetryBuf = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Reads one telemetry item, returning <see langword="null"/> when the
    /// adapter marks it unsupported.
    /// </summary>
    private static double? ItemAt(IntPtr buf, int index)
    {
        TelemetryItem item = Marshal.PtrToStructure<TelemetryItem>(
            buf + FirstItemOffset + (index * ItemSize));
        if (item.Supported == 0)
        {
            return null;
        }

        // ctl_data_type_t: 0=int8, 1=uint8, 2=int16, 3=uint16, 4=int32,
        // 5=uint32, 6=int64, 7=uint64, 8=float, 9=double.
        return item.Type switch
        {
            0 => item.Int8Value,
            1 => item.UInt8Value,
            2 => item.Int16Value,
            3 => item.UInt16Value,
            4 => item.Int32Value,
            5 => item.UInt32Value,
            6 => item.Int64Value,
            7 => item.UInt64Value,
            8 => item.FloatValue,
            9 => item.DoubleValue,
            _ => item.DoubleValue,
        };
    }
}
