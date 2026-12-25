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
using MsiGf63Tuner.Common;
using MsiGf63Tuner.Common.UI;

namespace MsiGf63Tuner.App;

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
/// <summary>
/// Core Temp / HWiNFO-grade razor-sharp tray temperature icon:
/// solid dark rounded pill backing with crisp integer-aligned Tahoma Bold digits
/// (4-tier thermal color coding) and a crisp bottom status bar for dGPU/Gaming state.
/// Legible at 16x16 and 24x24 on BOTH dark and light Windows 11 taskbars.
/// </summary>
internal sealed class DynamicTrayIconRenderer : IDisposable
{
    private static readonly SolidBrush _bgBrush = new(Color.FromArgb(248, 0x09, 0x0A, 0x0D));
    private static readonly Font _digitFont = new("Tahoma", 18.5f, FontStyle.Bold, GraphicsUnit.Pixel);
    private static readonly StringFormat _digitFmt = new(StringFormat.GenericTypographic)
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    private static readonly GraphicsPath _pillPath = CreateRoundedRect(new RectangleF(0.5f, 1.5f, 31f, 29f), 4f);
    private static readonly GraphicsPath _barPath = CreateRoundedRect(new RectangleF(5f, 25.5f, 22f, 3f), 1.5f);
    private static readonly RectangleF _digitRect = new(1f, 2.5f, 30f, 22f);

    private Bitmap _bmp;
    private Graphics _gfx;
    private SolidBrush _fgBrush = new(Color.FromArgb(0xC8, 0xD0, 0xDC));
    private SolidBrush _barBrush = new(Color.FromArgb(0xC8, 0xD0, 0xDC));
    private Pen _rimPen = new(Color.FromArgb(135, 0xC8, 0xD0, 0xDC), 1.2f);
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

        // Unified Precision Industrial MSI palette (matches Command Deck — zero green)
        Color digitColor = clamped <= 0
            ? Color.FromArgb(0xC8, 0xD0, 0xDC)
            : clamped < 50
                ? Color.FromArgb(0xE8, 0xEC, 0xF2) // Cool crisp white
                : clamped < 70
                    ? Color.FromArgb(0xFF, 0x1E, 0x56) // Nominal neon crimson
                    : clamped < 85
                        ? Color.FromArgb(0xFF, 0x6B, 0x2A) // Warm ember
                        : Color.FromArgb(0xFF, 0x00, 0x3C); // Hot signal red

        Color barCol = statusDotColor != Color.Empty ? statusDotColor : digitColor;

        // Reuse 32x32 surface + cached GDI+ objects (zero per-temp-change heap/GDI churn)
        if (_bmp is null)
        {
            _bmp = new Bitmap(32, 32);
            _gfx = Graphics.FromImage(_bmp);
            _gfx.SmoothingMode = SmoothingMode.AntiAlias;
            _gfx.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _gfx.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        _gfx.Clear(Color.Transparent);

        // Matte obsidian technical badge (sharp 4px radius matches Command Deck cards)
        _gfx.FillPath(_bgBrush, _pillPath);
        _rimPen.Color = Color.FromArgb(135, digitColor);
        _gfx.DrawPath(_rimPen, _pillPath);

        // Crisp Tahoma Bold digits — no stretching or heavy outline blur
        string text = clamped > 0 ? clamped.ToString(CultureInfo.InvariantCulture) : "--";
        _fgBrush.Color = digitColor;
        _gfx.DrawString(text, _digitFont, _fgBrush, _digitRect, _digitFmt);

        // Crisp bottom status bar (dGPU D0 orange / D3 cool / Gaming crimson)
        _barBrush.Color = barCol;
        _gfx.FillPath(_barBrush, _barPath);

        IntPtr newHandle = _bmp.GetHicon();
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

    private static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2f;
        GraphicsPath p = new();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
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
        _gfx?.Dispose();
        _gfx = null;
        _bmp?.Dispose();
        _bmp = null;
        _fgBrush?.Dispose();
        _barBrush?.Dispose();
        _rimPen?.Dispose();
    }
}

/// <summary>
/// Crisp rounded pill ON/OFF toggle switch for the modern cyberpunk UI.
/// </summary>
internal sealed class PillToggleSwitch : Control
{
    private bool _checked;
    private bool _hovered;

    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Color OnColor { get; set; } = Color.FromArgb(0x22, 0xD3, 0x8B);
    public Color OffTrackColor { get; set; } = Color.FromArgb(0x1B, 0x13, 0x1F);
    public Color OffBorderColor { get; set; } = Color.FromArgb(0x52, 0x35, 0x45);
    public Color LabelColor { get; set; } = Color.FromArgb(0xE8, 0xE2, 0xEA);

    public PillToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
        Height = 24;
        Width = 110;
    }

    public void AutoFitWidth()
    {
        int textW = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font).Width + 6;
        Width = 38 + textW;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AutoFitWidth();
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Checked = !Checked;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        int trackW = 32;
        int trackH = 16;
        int trackY = (Height - trackH) / 2;
        Rectangle trackRect = new(1, trackY, trackW, trackH);

        using GraphicsPath trackPath = RoundedRect(trackRect, trackH / 2);
        Color fill = _checked
            ? Color.FromArgb(_hovered ? 235 : 210, OnColor)
            : (_hovered ? Color.FromArgb(0x28, 0x1B, 0x2E) : OffTrackColor);
        Color border = _checked
            ? ControlPaint.Light(OnColor, 0.25f)
            : (_hovered ? Color.FromArgb(0x88, 0x55, 0x6E) : OffBorderColor);

        using (SolidBrush br = new(fill)) g.FillPath(br, trackPath);
        using (Pen pen = new(border, 1.2f)) g.DrawPath(pen, trackPath);

        int knobSize = trackH - 4;
        int knobX = _checked ? (trackRect.Right - knobSize - 2) : (trackRect.Left + 2);
        int knobY = trackRect.Top + 2;
        using (SolidBrush knob = new(_checked ? Color.White : Color.FromArgb(0xC2, 0xB4, 0xBE)))
        {
            g.FillEllipse(knob, knobX, knobY, knobSize, knobSize);
        }

        if (!string.IsNullOrEmpty(Text))
        {
            Rectangle txtRect = new(trackW + 7, 0, Width - trackW - 7, Height);
            TextRenderer.DrawText(g, Text, Font, txtRect,
                _checked ? Color.White : LabelColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        GraphicsPath p = new();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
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
