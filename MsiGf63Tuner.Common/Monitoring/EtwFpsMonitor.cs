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
using System.Threading;

namespace MsiGf63Tuner.Common.Monitoring;

/// <summary>
/// Measures live foreground application FPS directly from Windows ETW graphics
/// Present events (<c>Microsoft-Windows-DXGI</c> and <c>Microsoft-Windows-D3D9</c>),
/// without DLL injection, RTSS, Afterburner, or any kernel driver.
/// </summary>
internal sealed class EtwFpsMonitor : IDisposable
{
    private const string SessionName = "MSI-GF63-Tuner-FPS-ETW";

    // Microsoft-Windows-DXGI {CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    // Microsoft-Windows-D3D9 {783ACA0A-790E-4D7F-8451-AA850511C6B9}
    private static readonly Guid D3d9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");

    private static readonly long DxgiGuidLo = BitConverter.ToInt64(DxgiProvider.ToByteArray(), 0);
    private static readonly long DxgiGuidHi = BitConverter.ToInt64(DxgiProvider.ToByteArray(), 8);
    private static readonly long D3d9GuidLo = BitConverter.ToInt64(D3d9Provider.ToByteArray(), 0);
    private static readonly long D3d9GuidHi = BitConverter.ToInt64(D3d9Provider.ToByteArray(), 8);

    // Byte offsets within Win32 EVENT_RECORD.EventHeader (EVENT_HEADER)
    private const int OffsetProcessId = 12;
    private const int OffsetTimeStamp = 16;
    private const int OffsetProviderIdLo = 24;
    private const int OffsetProviderIdHi = 32;
    private const int OffsetEventId = 40;

    private const ushort EventDxgiPresentStart = 42;
    private const ushort EventDxgiPresentMpoStart = 55;
    private const ushort EventD3d9PresentStart = 1;
    private const ulong PresentKeyword = 0x8000000000000002UL;

    private const uint WnodeFlagTracedGuid = 0x00020000;
    private const uint EventTraceRealTimeMode = 0x00000100;
    private const uint EventTraceControlStop = 1;
    private const uint EventControlCodeEnableProvider = 1;
    private const byte TraceLevelInformation = 4;
    private const uint ProcessTraceModeRealTime = 0x00000100;
    private const uint ProcessTraceModeEventRecord = 0x10000000;
    private static readonly ulong InvalidTraceHandle = ulong.MaxValue;

    // 100-nanosecond ticks per second (FILETIME / ClientContext = 2)
    private const long TicksPerSecond = 10_000_000L;
    private const long WindowTicks = 15_000_000L; // 1.5s rolling window
    private const long StickyGameTicks = 30_000_000L; // 3s grace when glancing at tuner UI

    #region Win32 ETW & Foreground P/Invoke
    [StructLayout(LayoutKind.Sequential)]
    private struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_HEADER
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public byte Type;
        public byte Level;
        public ushort Version;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE
    {
        public EVENT_TRACE_HEADER Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength;
        public uint ClientContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TIME_ZONE_INFORMATION
    {
        public int Bias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string StandardName;
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DaylightName;
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACE_LOGFILE_HEADER
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TIME_ZONE_INFORMATION TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_LOGFILEW
    {
        public IntPtr LogFileName;
        public IntPtr LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EVENT_TRACE CurrentEvent;
        public TRACE_LOGFILE_HEADER LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallbackDelegate(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(
        ulong sessionHandle,
        ref Guid providerId,
        uint controlCode,
        byte level,
        ulong matchAnyKeyword,
        ulong matchAllKeyword,
        uint timeout,
        IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    #endregion

    private sealed class PidRing
    {
        private long[] _buf = new long[256];
        private long[] _deltaScratch = new long[256];
        private int _head;
        private int _count;

        public int Count => _count;
        public long Last => _buf[(_head + _count - 1) % _buf.Length];

        public void Add(long timestamp, long cutoff)
        {
            // Evict expired timestamps in O(1) per entry without array shifting.
            while (_count > 0 && _buf[_head] < cutoff)
            {
                _head = (_head + 1) % _buf.Length;
                _count--;
            }

            if (_count == _buf.Length)
            {
                if (_buf.Length < 4096)
                {
                    long[] grown = new long[_buf.Length * 2];
                    for (int i = 0; i < _count; i++)
                    {
                        grown[i] = _buf[(_head + i) % _buf.Length];
                    }
                    _buf = grown;
                    _head = 0;
                }
                else
                {
                    _head = (_head + 1) % _buf.Length;
                    _count--;
                }
            }

            int tail = (_head + _count) % _buf.Length;
            _buf[tail] = timestamp;
            _count++;
        }

        public (double Avg, double? Low1Percent)? ComputeFps(long minTick)
        {
            if (_count < 2)
            {
                return null;
            }

            int cap = _buf.Length;
            int firstOffset = -1;
            for (int i = 0; i < _count; i++)
            {
                if (_buf[(_head + i) % cap] >= minTick)
                {
                    firstOffset = i;
                    break;
                }
            }

            if (firstOffset < 0 || _count - firstOffset < 2)
            {
                return null;
            }

            long firstTick = _buf[(_head + firstOffset) % cap];
            long lastTick = _buf[(_head + _count - 1) % cap];
            long spanTicks = lastTick - firstTick;
            if (spanTicks < TicksPerSecond / 10)
            {
                return null;
            }

            int frames = _count - firstOffset - 1;
            double fps = frames * (double)TicksPerSecond / spanTicks;
            if (fps is < 1.0 or >= 1000.0)
            {
                return null;
            }

            double? low1 = ComputeLow1Percent(cap, firstOffset, frames, fps);
            return (fps, low1);
        }

        private double? ComputeLow1Percent(int cap, int firstOffset, int maxDeltas, double avgFps)
        {
            if (maxDeltas < 10)
            {
                return null;
            }

            if (_deltaScratch.Length < maxDeltas)
            {
                int newLen = _deltaScratch.Length;
                while (newLen < maxDeltas)
                {
                    newLen *= 2;
                }
                _deltaScratch = new long[newLen];
            }

            int deltaCount = 0;
            long prev = _buf[(_head + firstOffset) % cap];
            for (int i = firstOffset + 1; i < _count; i++)
            {
                long cur = _buf[(_head + i) % cap];
                long delta = cur - prev;
                prev = cur;
                if (delta > 0)
                {
                    _deltaScratch[deltaCount++] = delta;
                }
            }

            if (deltaCount < 10)
            {
                return null;
            }

            Array.Sort(_deltaScratch, 0, deltaCount);
            // Average the slowest 1% frame intervals (at least 1 interval)
            int slowCount = Math.Max(1, deltaCount / 100);
            long slowSum = 0;
            for (int i = deltaCount - slowCount; i < deltaCount; i++)
            {
                slowSum += _deltaScratch[i];
            }

            if (slowSum <= 0)
            {
                return null;
            }

            double low = (double)TicksPerSecond * slowCount / slowSum;
            if (low > avgFps)
            {
                low = avgFps;
            }
            return low is >= 1.0 and < 1000.0 ? low : null;
        }
    }

    private readonly object _lock = new();
    private readonly object _lifecycleLock = new();
    private readonly Dictionary<uint, PidRing> _presentsByPid = [];
    private readonly Dictionary<uint, bool> _shellCache = [];
    private readonly List<uint> _deadPids = [];
    private readonly uint _selfPid;
    private EventRecordCallbackDelegate _callbackDelegate;
    private ulong _sessionHandle;
    private ulong _traceHandle = InvalidTraceHandle;
    private Thread _traceThread;
    private uint _lastActivePid;
    private long _lastActiveTick;
    private volatile bool _desiredActive;
    private bool _disposed;

    public bool Available { get; private set; }

    public EtwFpsMonitor()
    {
        using (Process p = Process.GetCurrentProcess())
        {
            _selfPid = (uint)p.Id;
        }
    }

    /// <summary>
    /// Starts or stops the real-time ETW Present trace session so idle tray/other-tab
    /// states incur zero background ETW callback overhead.
    /// </summary>
    public void SetActive(bool active)
    {
        _desiredActive = active;
        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return;
            }
            if (_desiredActive)
            {
                if (!Available && _sessionHandle == 0)
                {
                    TryStart();
                }
            }
            else if (Available || _sessionHandle != 0 || _traceHandle != InvalidTraceHandle)
            {
                Available = false;
                StopSession();
                try { _traceThread?.Join(300); } catch { }
                _traceThread = null;
                lock (_lock)
                {
                    _presentsByPid.Clear();
                    _shellCache.Clear();
                    _lastActivePid = 0;
                    _lastActiveTick = 0;
                }
            }
        }
    }

    private void TryStart()
    {
        try
        {
            // Clean up any leftover session with the same name from a prior crash
            StopNamedSession();

            IntPtr propsMem = AllocSessionProperties();
            try
            {
                uint rc = StartTraceW(out _sessionHandle, SessionName, propsMem);
                if (rc != 0)
                {
                    _sessionHandle = 0;
                    return;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(propsMem);
            }

            Guid dxgi = DxgiProvider;
            Guid d3d9 = D3d9Provider;
            uint dxgiErr = EnableTraceEx2(_sessionHandle, ref dxgi, EventControlCodeEnableProvider, TraceLevelInformation, PresentKeyword, 0, 0, IntPtr.Zero);
            uint d3d9Err = EnableTraceEx2(_sessionHandle, ref d3d9, EventControlCodeEnableProvider, TraceLevelInformation, PresentKeyword, 0, 0, IntPtr.Zero);
            if (dxgiErr != 0 && d3d9Err != 0)
            {
                StopSession();
                return;
            }

            _callbackDelegate = OnEventRecord;
            IntPtr loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);

            EVENT_TRACE_LOGFILEW logfile = new()
            {
                LogFileName = IntPtr.Zero,
                LoggerName = loggerNamePtr,
                ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord,
                EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_callbackDelegate),
            };

            _traceHandle = OpenTraceW(ref logfile);
            Marshal.FreeHGlobal(loggerNamePtr);

            if (_traceHandle == InvalidTraceHandle)
            {
                StopSession();
                return;
            }

            Available = true;
            _traceThread = new Thread(RunTraceLoop)
            {
                Name = "MSI-GF63-Tuner-ETW-FPS",
                IsBackground = true,
            };
            _traceThread.Start();
        }
        catch
        {
            Available = false;
            StopSession();
        }
    }

    private void RunTraceLoop()
    {
        try
        {
            ulong[] handles = [_traceHandle];
            _ = ProcessTrace(handles, 1, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    private void OnEventRecord(IntPtr recordPtr)
    {
        if (recordPtr == IntPtr.Zero) return;

        // Filter by EventDescriptor.Id first with a single 16-bit read before
        // touching any other header fields.
        ushort id = unchecked((ushort)Marshal.ReadInt16(recordPtr, OffsetEventId));
        if (id != EventDxgiPresentStart && id != EventDxgiPresentMpoStart && id != EventD3d9PresentStart)
        {
            return;
        }

        uint pid = unchecked((uint)Marshal.ReadInt32(recordPtr, OffsetProcessId));
        if (pid == 0 || pid == _selfPid)
        {
            return;
        }

        long guidLo = Marshal.ReadInt64(recordPtr, OffsetProviderIdLo);
        long guidHi = Marshal.ReadInt64(recordPtr, OffsetProviderIdHi);
        bool isPresent =
            (guidLo == DxgiGuidLo && guidHi == DxgiGuidHi && (id == EventDxgiPresentStart || id == EventDxgiPresentMpoStart)) ||
            (guidLo == D3d9GuidLo && guidHi == D3d9GuidHi && id == EventD3d9PresentStart);

        if (!isPresent)
        {
            return;
        }

        long timestamp = Marshal.ReadInt64(recordPtr, OffsetTimeStamp);
        long cutoff = timestamp - (WindowTicks * 2);

        lock (_lock)
        {
            if (!_presentsByPid.TryGetValue(pid, out PidRing ring))
            {
                ring = new PidRing();
                _presentsByPid[pid] = ring;
            }
            ring.Add(timestamp, cutoff);
        }
    }

    /// <summary>
    /// Computes the foreground window's live average FPS and 1% low FPS over
    /// the recent Present window, or <see langword="null"/> when idle.
    /// </summary>
    public (double Avg, double? Low1Percent)? ReadFps()
    {
        if (!Available)
        {
            return null;
        }

        uint fgPid = 0;
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out uint pid) != 0)
            {
                fgPid = pid;
            }
        }
        catch { }

        long now = DateTime.UtcNow.ToFileTimeUtc();
        long minTick = now - WindowTicks;

        lock (_lock)
        {
            // Periodically drop stale PIDs that haven't presented in > 5s
            PruneStalePids(now - (TicksPerSecond * 5));

            uint targetPid = fgPid != 0 && fgPid != _selfPid && !IsShellProcessCached(fgPid)
                ? fgPid
                : 0;

            var fps = targetPid != 0 && _presentsByPid.TryGetValue(targetPid, out PidRing ring)
                ? ring.ComputeFps(minTick)
                : null;
            if (fps.HasValue)
            {
                _lastActivePid = targetPid;
                _lastActiveTick = now;
                return fps;
            }

            // When user briefly switches to the tuner window itself, hold the last
            // active foreground game's live stream for a short grace period.
            if (fgPid == _selfPid && _lastActivePid != 0 && (now - _lastActiveTick) <= StickyGameTicks)
            {
                var held = _presentsByPid.TryGetValue(_lastActivePid, out PidRing heldRing)
                    ? heldRing.ComputeFps(minTick)
                    : null;
                if (held.HasValue)
                {
                    _lastActiveTick = now;
                    return held;
                }
            }

            // Fallback for multi-process apps (Chrome/Brave/Edge/Electron GPU
            // subprocesses) or when viewing the tuner alongside an active app:
            // pick the busiest non-shell DXGI/D3D9-presenting PID in the window.
            uint bestPid = 0;
            int bestCount = 0;
            (double Avg, double? Low1Percent)? bestFps = null;
            foreach (KeyValuePair<uint, PidRing> kv in _presentsByPid)
            {
                uint candPid = kv.Key;
                if (candPid == _selfPid || kv.Value.Count < 2 || kv.Value.Last < minTick || IsShellProcessCached(candPid))
                {
                    continue;
                }

                var candFps = kv.Value.ComputeFps(minTick);
                if (candFps.HasValue && kv.Value.Count > bestCount)
                {
                    bestPid = candPid;
                    bestCount = kv.Value.Count;
                    bestFps = candFps;
                }
            }

            if (bestFps.HasValue)
            {
                _lastActivePid = bestPid;
                _lastActiveTick = now;
                return bestFps;
            }

            return null;
        }
    }

    private void PruneStalePids(long staleBefore)
    {
        if (_presentsByPid.Count <= 4)
        {
            return;
        }

        _deadPids.Clear();
        foreach (KeyValuePair<uint, PidRing> kv in _presentsByPid)
        {
            if (kv.Value.Count == 0 || kv.Value.Last < staleBefore)
            {
                _deadPids.Add(kv.Key);
            }
        }
        for (int i = 0; i < _deadPids.Count; i++)
        {
            uint dead = _deadPids[i];
            _presentsByPid.Remove(dead);
            _shellCache.Remove(dead);
        }
    }

    private bool IsShellProcessCached(uint pid)
    {
        if (_shellCache.TryGetValue(pid, out bool cached))
        {
            return cached;
        }

        if (_shellCache.Count >= 64)
        {
            _shellCache.Clear();
        }

        bool isShell = IsShellProcess(pid);
        _shellCache[pid] = isShell;
        return isShell;
    }

    private static bool IsShellProcess(uint pid)
    {
        try
        {
            using Process p = Process.GetProcessById((int)pid);
            string name = p.ProcessName;
            return string.Equals(name, "dwm", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "SearchHost", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr AllocSessionProperties()
    {
        int propsSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
        int nameBytes = (SessionName.Length + 1) * 2;
        int totalSize = propsSize + nameBytes;
        IntPtr mem = Marshal.AllocHGlobal(totalSize);
        for (int i = 0; i < totalSize; i++)
        {
            Marshal.WriteByte(mem, i, 0);
        }

        EVENT_TRACE_PROPERTIES props = new()
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = (uint)totalSize,
                Guid = Guid.NewGuid(),
                ClientContext = 2, // FILETIME / system time (100ns)
                Flags = WnodeFlagTracedGuid,
            },
            BufferSize = 64,
            MinimumBuffers = 4,
            MaximumBuffers = 16,
            LogFileMode = EventTraceRealTimeMode,
            FlushTimer = 1,
            LoggerNameOffset = (uint)propsSize,
        };
        Marshal.StructureToPtr(props, mem, false);
        return mem;
    }

    private static void StopNamedSession()
    {
        IntPtr propsMem = AllocSessionProperties();
        try
        {
            _ = ControlTraceW(0, SessionName, propsMem, EventTraceControlStop);
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(propsMem);
        }
    }

    private void StopSession()
    {
        if (_traceHandle != InvalidTraceHandle)
        {
            try { _ = CloseTrace(_traceHandle); } catch { }
            _traceHandle = InvalidTraceHandle;
        }
        if (_sessionHandle != 0)
        {
            IntPtr propsMem = AllocSessionProperties();
            try { _ = ControlTraceW(_sessionHandle, null, propsMem, EventTraceControlStop); } catch { }
            finally { Marshal.FreeHGlobal(propsMem); }
            _sessionHandle = 0;
        }
        else
        {
            StopNamedSession();
        }
    }

    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Available = false;
            StopSession();
            try { _traceThread?.Join(500); } catch { }
            _traceThread = null;
        }
    }
}
