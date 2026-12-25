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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using YAMDCC.Common;
using YAMDCC.Common.UI;

namespace YAMDCC.ConfigEditor;

internal sealed class NvmeHealthSnapshot
{
    public bool Valid { get; set; }
    public string FriendlyName { get; set; } = "";
    public int TempC { get; set; }
    public int WearPercent { get; set; }
}

internal sealed class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool UpdateAvailable { get; set; }
    public string LatestTag { get; set; } = "";
    public string ReleaseUrl { get; set; } = "";
    public string Message { get; set; } = "";
}

/// <summary>
/// Renders a modern circular gauge tray icon: glowing temperature arc,
/// crisp centered CPU °C digits, and a tiny mode/dGPU status dot.
/// Properly destroys each superseded HICON to guarantee zero GDI leaks.
/// </summary>
internal sealed class DynamicTrayIconRenderer : IDisposable
{
    private IntPtr _lastHandle = IntPtr.Zero;
    private Icon _lastIcon;
    private int _lastTemp = -999;
    private Color _lastAccent = Color.Empty;
    private Color _lastDot = Color.Empty;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public Icon GetOrRender(int cpuTempC, Color accentColor) =>
        GetOrRender(cpuTempC, accentColor, Color.Empty);

    public Icon GetOrRender(int cpuTempC, Color accentColor, Color statusDotColor)
    {
        int clamped = Math.Max(0, Math.Min(99, cpuTempC));
        if (_lastIcon is not null &&
            clamped == _lastTemp &&
            accentColor == _lastAccent &&
            statusDotColor == _lastDot)
        {
            return _lastIcon;
        }

        // Supersample at 64x64 then downsample to 32x32 for razor-sharp taskbar edges.
        using Bitmap hi = new(64, 64);
        using (Graphics g = Graphics.FromImage(hi))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            // Dark circular glass badge
            RectangleF bgRect = new(2f, 2f, 60f, 60f);
            using (SolidBrush bgFill = new(Color.FromArgb(245, 0x10, 0x0C, 0x16)))
            {
                g.FillEllipse(bgFill, bgRect);
            }

            // Faint inner track ring
            RectangleF arcRect = new(5.5f, 5.5f, 53f, 53f);
            using (Pen trackPen = new(Color.FromArgb(95, 0x3A, 0x26, 0x32), 6.5f))
            {
                g.DrawEllipse(trackPen, arcRect);
            }

            // Active thermal load arc (30°C = 10%, 95°C = 100%)
            float frac = clamped <= 0 ? 0.12f : Math.Max(0.10f, Math.Min(1.0f, (clamped - 30f) / 65f));
            float sweep = frac * 270f;
            using (Pen glowPen = new(Color.FromArgb(80, accentColor), 9.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(glowPen, arcRect, 135f, sweep);
            }
            using (Pen arcPen = new(accentColor, 5.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(arcPen, arcRect, 135f, sweep);
            }

            // Crisp dead-center CPU °C digits
            string text = clamped > 0 ? clamped.ToString(CultureInfo.InvariantCulture) : "--";
            using Font font = new("Segoe UI", 27f, FontStyle.Bold, GraphicsUnit.Pixel);
            using StringFormat sf = new(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
            };
            using SolidBrush txtShadow = new(Color.FromArgb(140, 0, 0, 0));
            using SolidBrush txtBrush = new(Color.FromArgb(0xFA, 0xFB, 0xFE));
            RectangleF txtRect = new(0f, -1f, 64f, 60f);
            g.DrawString(text, font, txtShadow, new RectangleF(1f, 0.5f, 64f, 60f), sf);
            g.DrawString(text, font, txtBrush, txtRect, sf);

            // Bottom mode/dGPU status dot inside open gap of the 270° arc
            if (statusDotColor != Color.Empty)
            {
                using SolidBrush dotGlow = new(Color.FromArgb(100, statusDotColor));
                using SolidBrush dotFill = new(statusDotColor);
                g.FillEllipse(dotGlow, 24.5f, 48.5f, 15f, 15f);
                g.FillEllipse(dotFill, 27.5f, 51.5f, 9f, 9f);
            }
        }

        using Bitmap bmp = new(32, 32);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.DrawImage(hi, 0, 0, 32, 32);
        }

        IntPtr newHandle = bmp.GetHicon();
        Icon newIcon = Icon.FromHandle(newHandle);

        if (_lastHandle != IntPtr.Zero)
        {
            _lastIcon?.Dispose();
            _ = DestroyIcon(_lastHandle);
        }

        _lastHandle = newHandle;
        _lastIcon = newIcon;
        _lastTemp = clamped;
        _lastAccent = accentColor;
        _lastDot = statusDotColor;
        return newIcon;
    }

    public void Dispose()
    {
        if (_lastHandle != IntPtr.Zero)
        {
            _lastIcon?.Dispose();
            _ = DestroyIcon(_lastHandle);
            _lastHandle = IntPtr.Zero;
            _lastIcon = null;
        }
    }
}

/// <summary>
/// Lightweight real-time bottleneck classification using existing HUD telemetry.
/// </summary>
internal static class BottleneckAnalyzer
{
    public static (string Tag, Color Color, string Detail) Classify(
        int fps,
        double cpuLoadPct,
        double? dgpuLoadPct,
        double? vramUsedMB,
        double? vramTotalMB,
        int cpuTempC,
        int gpuTempC)
    {
        if (fps <= 0)
        {
            return ("", Color.Empty, "");
        }
        if (cpuTempC >= 92 || gpuTempC >= 85)
        {
            return ("THERM", Color.FromArgb(0xFF, 0x7A, 0x2A), $"Thermal headroom tight (CPU {cpuTempC}°C / GPU {gpuTempC}°C)");
        }
        if (vramUsedMB.HasValue && vramTotalMB.HasValue && vramTotalMB.Value > 0 &&
            (vramUsedMB.Value / vramTotalMB.Value) >= 0.92)
        {
            return ("VRAM!", Color.FromArgb(0xFF, 0xA8, 0x3A), $"VRAM near full ({vramUsedMB.Value / 1024:F1}/{vramTotalMB.Value / 1024:F1} GB)");
        }
        if (dgpuLoadPct.HasValue && dgpuLoadPct.Value >= 88.0)
        {
            return ("GPU-BND", Color.FromArgb(0x3E, 0xE6, 0xA0), $"dGPU saturated ({dgpuLoadPct.Value:F0}%) — normal for gaming");
        }
        if (cpuLoadPct >= 85.0 && (!dgpuLoadPct.HasValue || dgpuLoadPct.Value < 75.0))
        {
            return ("CPU-BND", Color.FromArgb(0x00, 0xE5, 0xFF), $"CPU-limited (CPU {cpuLoadPct:F0}%, GPU {dgpuLoadPct ?? 0:F0}%)");
        }
        return ("BAL", Color.FromArgb(0x88, 0x70, 0x7A), "Balanced CPU/GPU pacing");
    }
}

/// <summary>
/// Default capture endpoint mute toggle via Windows Core Audio COM interfaces.
/// </summary>
internal static class MicMuteController
{
    private static readonly Guid IID_IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private sealed class MMDeviceEnumeratorCom { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int Slot0();
        [PreserveSig] int Slot1();
        [PreserveSig] int Slot2();
        [PreserveSig] int Slot3();
        [PreserveSig] int Slot4();
        [PreserveSig] int Slot5();
        [PreserveSig] int Slot6();
        [PreserveSig] int Slot7();
        [PreserveSig] int Slot8();
        [PreserveSig] int Slot9();
        [PreserveSig] int Slot10();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    private static bool TryOpenEndpoint(out IAudioEndpointVolume vol, out object enumObj, out IMMDevice dev)
    {
        vol = null;
        enumObj = null;
        dev = null;
        try
        {
            enumObj = new MMDeviceEnumeratorCom();
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)enumObj;
            // eCapture = 1, eCommunications = 2 (fallback to eConsole = 0)
            if (en.GetDefaultAudioEndpoint(1, 2, out dev) != 0 || dev is null)
            {
                if (en.GetDefaultAudioEndpoint(1, 0, out dev) != 0 || dev is null)
                {
                    return false;
                }
            }
            Guid iid = IID_IAudioEndpointVolume;
            if (dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object volObj) != 0 || volObj is null)
            {
                return false;
            }
            vol = (IAudioEndpointVolume)volObj;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool? GetMuted()
    {
        IAudioEndpointVolume vol = null;
        object enumObj = null;
        IMMDevice dev = null;
        try
        {
            if (!TryOpenEndpoint(out vol, out enumObj, out dev)) return null;
            return vol.GetMute(out bool muted) == 0 ? muted : null;
        }
        catch { return null; }
        finally
        {
            if (vol is not null) Marshal.ReleaseComObject(vol);
            if (dev is not null) Marshal.ReleaseComObject(dev);
            if (enumObj is not null) Marshal.ReleaseComObject(enumObj);
        }
    }

    public static DeviceToggleResult ToggleMute()
    {
        IAudioEndpointVolume vol = null;
        object enumObj = null;
        IMMDevice dev = null;
        try
        {
            if (!TryOpenEndpoint(out vol, out enumObj, out dev))
            {
                return new DeviceToggleResult { Success = false, Message = "No microphone found" };
            }
            if (vol.GetMute(out bool cur) != 0)
            {
                return new DeviceToggleResult { Success = false, Message = "Mic read failed" };
            }
            Guid ctx = Guid.Empty;
            bool next = !cur;
            if (vol.SetMute(next, ref ctx) != 0)
            {
                return new DeviceToggleResult { Success = false, Message = "Mic toggle failed" };
            }
            return new DeviceToggleResult { Success = true, Message = next ? "MIC MUTED" : "MIC LIVE" };
        }
        catch (Exception ex)
        {
            return new DeviceToggleResult { Success = false, Message = ex.Message };
        }
        finally
        {
            if (vol is not null) Marshal.ReleaseComObject(vol);
            if (dev is not null) Marshal.ReleaseComObject(dev);
            if (enumObj is not null) Marshal.ReleaseComObject(enumObj);
        }
    }
}

/// <summary>
/// Built-in panel brightness helper using Windows WMI monitor methods.
/// </summary>
internal static class BrightnessControls
{
    public static int GetBrightness()
    {
        try
        {
            using ManagementObjectSearcher searcher = new(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using ManagementObjectCollection col = searcher.Get();
            foreach (ManagementBaseObject obj in col)
            {
                using (obj)
                {
                    if (obj["CurrentBrightness"] is byte b) return b;
                    if (obj["CurrentBrightness"] != null) return Convert.ToInt32(obj["CurrentBrightness"], CultureInfo.InvariantCulture);
                }
            }
        }
        catch { }
        return -1;
    }

    public static DeviceToggleResult SetBrightness(int percent)
    {
        int clamped = Math.Max(0, Math.Min(100, percent));
        try
        {
            using ManagementObjectSearcher searcher = new(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            using ManagementObjectCollection col = searcher.Get();
            foreach (ManagementObject obj in col)
            {
                using (obj)
                {
                    _ = obj.InvokeMethod("WmiSetBrightness", [1u, (byte)clamped]);
                    return new DeviceToggleResult { Success = true, Message = $"Brightness: {clamped}%" };
                }
            }
        }
        catch { }
        return new DeviceToggleResult { Success = false, Message = "Brightness unavailable" };
    }
}

/// <summary>
/// Reads NVMe/SSD temperature and wear percentage from Windows Storage WMI.
/// </summary>
internal static class NvmeHealthReader
{
    public static NvmeHealthSnapshot Query()
    {
        try
        {
            string model = "";
            using (ManagementObjectSearcher diskQ = new(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName FROM MSFT_PhysicalDisk"))
            using (ManagementObjectCollection disks = diskQ.Get())
            {
                foreach (ManagementBaseObject d in disks)
                {
                    using (d)
                    {
                        model = (d["FriendlyName"] as string ?? "").Trim();
                        break;
                    }
                }
            }

            using ManagementObjectSearcher relQ = new(@"root\Microsoft\Windows\Storage", "SELECT Temperature, Wear FROM MSFT_StorageReliabilityCounter");
            using ManagementObjectCollection rels = relQ.Get();
            foreach (ManagementBaseObject r in rels)
            {
                using (r)
                {
                    int temp = r["Temperature"] != null ? Convert.ToInt32(r["Temperature"], CultureInfo.InvariantCulture) : 0;
                    int wear = r["Wear"] != null ? Convert.ToInt32(r["Wear"], CultureInfo.InvariantCulture) : 0;
                    if (temp > 0 || wear > 0)
                    {
                        return new NvmeHealthSnapshot
                        {
                            Valid = true,
                            FriendlyName = model,
                            TempC = temp,
                            WearPercent = wear,
                        };
                    }
                }
            }
        }
        catch { }
        return new NvmeHealthSnapshot();
    }
}

/// <summary>
/// On-demand GitHub Releases version checker (zero background traffic).
/// </summary>
internal static class UpdateChecker
{
    private const string ApiUrl = "https://api.github.com/repos/kmvishn/msi_gf63_tuner/releases/latest";
    private const string ReleasesPage = "https://github.com/kmvishn/msi_gf63_tuner/releases/latest";

    public static Task<UpdateCheckResult> CheckLatestAsync(Version currentVersion)
    {
        return Task.Run(() =>
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiUrl);
                req.Method = "GET";
                req.UserAgent = $"msi_gf63_tuner/{currentVersion}";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;

                using HttpWebResponse resp = (HttpWebResponse)req.GetResponse();
                using Stream stream = resp.GetResponseStream();
                if (stream is null)
                {
                    return new UpdateCheckResult { Success = false, Message = "Empty response" };
                }
                using StreamReader sr = new(stream);
                string json = sr.ReadToEnd();

                Match tagMatch = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                Match urlMatch = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");
                string tag = tagMatch.Success ? tagMatch.Groups[1].Value : "";
                string url = urlMatch.Success ? urlMatch.Groups[1].Value : ReleasesPage;

                string clean = tag.TrimStart('v', 'V');
                if (Version.TryParse(clean, out Version latest) && latest > currentVersion)
                {
                    return new UpdateCheckResult
                    {
                        Success = true,
                        UpdateAvailable = true,
                        LatestTag = tag,
                        ReleaseUrl = url,
                        Message = $"Update available: {tag}",
                    };
                }

                return new UpdateCheckResult
                {
                    Success = true,
                    UpdateAvailable = false,
                    LatestTag = tag,
                    ReleaseUrl = url,
                    Message = $"Up to date ({tag})",
                };
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult { Success = false, Message = ex.Message };
            }
        });
    }
}

/// <summary>
/// Minimal dark-themed dialog for managing Auto-Game rules without editing ini files.
/// </summary>
internal static class GameRulesDialog
{
    public static void Show(IWin32Window owner, GamingSuiteSettings settings)
    {
        using Form dlg = new()
        {
            Text = "Auto-Game Rules Manager",
            Size = new Size(460, 360),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ModernTheme.BackgroundDeep,
            ForeColor = ModernTheme.TextPrimary,
        };

        Label lblTop = new()
        {
            Text = "Watched game executables (Auto-Game enables Gaming Mode while running):",
            Location = new Point(14, 12),
            Size = new Size(420, 20),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.TextSecondary,
        };

        ListBox lstRules = new()
        {
            Location = new Point(14, 36),
            Size = new Size(320, 120),
            BackColor = Color.FromArgb(0x10, 0x0C, 0x14),
            ForeColor = ModernTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9F),
        };
        foreach (string exe in settings.GameExes) lstRules.Items.Add(exe);

        Button btnRemove = ModernTheme.CreateButton("REMOVE", false, 90, 28);
        btnRemove.Location = new Point(344, 36);
        btnRemove.Click += (s, e) =>
        {
            if (lstRules.SelectedIndex >= 0) lstRules.Items.RemoveAt(lstRules.SelectedIndex);
        };

        Label lblRun = new()
        {
            Text = "Add from currently running apps:",
            Location = new Point(14, 166),
            Size = new Size(320, 18),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.TextSecondary,
        };

        ListBox lstRunning = new()
        {
            Location = new Point(14, 188),
            Size = new Size(320, 86),
            BackColor = Color.FromArgb(0x10, 0x0C, 0x14),
            ForeColor = ModernTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 8.5F),
        };

        try
        {
            IEnumerable<string> running = Process.GetProcesses()
                .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch { return false; } })
                .Select(p => { try { return p.ProcessName + ".exe"; } catch { return null; } })
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n);
            foreach (string r in running) lstRunning.Items.Add(r);
        }
        catch { }

        Button btnAddRunning = ModernTheme.CreateButton("ADD", true, 90, 28);
        btnAddRunning.Location = new Point(344, 188);
        btnAddRunning.Click += (s, e) =>
        {
            if (lstRunning.SelectedItem is string sel &&
                !lstRules.Items.Cast<string>().Any(x => string.Equals(x, sel, StringComparison.OrdinalIgnoreCase)))
            {
                lstRules.Items.Add(sel);
            }
        };

        Button btnSave = ModernTheme.CreateButton("SAVE", true, 96, 28);
        btnSave.Location = new Point(238, 286);
        btnSave.Click += (s, e) =>
        {
            settings.GameExes = lstRules.Items.Cast<string>().ToList();
            GamingSuiteControls.SaveSettings(settings);
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };

        Button btnCancel = ModernTheme.CreateButton("CANCEL", false, 90, 28);
        btnCancel.Location = new Point(344, 286);
        btnCancel.Click += (s, e) => dlg.Close();

        dlg.Controls.AddRange([lblTop, lstRules, btnRemove, lblRun, lstRunning, btnAddRunning, btnSave, btnCancel]);
        _ = dlg.ShowDialog(owner);
    }
}
