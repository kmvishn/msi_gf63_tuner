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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using MsiGf63Tuner.Common.Configs;
using MsiGf63Tuner.Common.Monitoring;

namespace MsiGf63Tuner.App;

/// <summary>
/// A borderless, click-through, always-on-top readout of the live sensors.
/// </summary>
/// <remarks>
/// <para>
/// This is a normal top-most window, not an injected overlay. RivaTuner
/// Statistics Server draws inside a game by injecting a DLL and hooking the
/// Direct3D present call; that is invasive and anti-cheat software treats it
/// as an attack, so it is deliberately not done here.
/// </para>
/// <para>
/// The practical consequence: this shows over the desktop and over windowed or
/// borderless-windowed games - which is how most modern titles run - but not
/// over a game in exclusive fullscreen, because nothing can draw above that
/// without hooking it.
/// </para>
/// </remarks>
internal sealed class OverlayForm : Form
{
    #region native
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;   // clicks pass through
    private const int WS_EX_TOOLWINDOW = 0x00000080;    // keep out of alt-tab
    private const int WS_EX_NOACTIVATE = 0x08000000;    // never steal focus

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    /// <summary>Never take focus when shown.</summary>
    protected override bool ShowWithoutActivation => true;
    #endregion

    // Cyberpunk Red & Black palette aligned with MainForm SENSOR HUD
    private static readonly Color ColSurface = Color.FromArgb(0x0B, 0x08, 0x0E);
    private static readonly Color ColGpu = Color.FromArgb(0xFF, 0x2E, 0x5B);
    private static readonly Color ColIGpu = Color.FromArgb(0xFF, 0xA8, 0x3A);
    private static readonly Color ColCpu = Color.FromArgb(0x00, 0xE5, 0xFF);
    private static readonly Color ColRam = Color.FromArgb(0x39, 0xFF, 0x88);
    private static readonly Color ColFan = Color.FromArgb(0xFF, 0x6B, 0x4A);
    private static readonly Color ColNet = Color.FromArgb(0xFF, 0x2E, 0x5B);
    private static readonly Color ColNetRx = Color.FromArgb(0x00, 0xE5, 0xFF);
    private static readonly Color ColNetTx = Color.FromArgb(0xFF, 0x8A, 0x5C);
    private static readonly Color ColNetPing = Color.FromArgb(0x3E, 0xE6, 0xA0);
    private static readonly Color ColFpsLabel = Color.FromArgb(0xFF, 0x2E, 0x5B);
    private static readonly Color ColFpsLow = Color.FromArgb(0x00, 0xE5, 0xFF);
    private static readonly Color ColValue = Color.FromArgb(0xF5, 0xF5, 0xF8);
    private static readonly Color ColUnit = Color.FromArgb(0x88, 0x82, 0x94);
    private static readonly Color ColStandby = Color.FromArgb(0x6E, 0x64, 0x76);

    private static readonly Pen s_borderPen = new(Color.FromArgb(0x5A, 0x16, 0x26), 1f);
    private static readonly Pen s_bracketPen = new(Color.FromArgb(0xFF, 0x1A, 0x3C), 2f);
    private static readonly Pen s_dividerPen = new(Color.FromArgb(0x28, 0x16, 0x1E), 1f);
    private static readonly SolidBrush s_topBarBrush = new(Color.FromArgb(0xFF, 0x1A, 0x3C));

    private readonly Font _labelFont = new("Consolas", 9.5F, FontStyle.Bold);
    private readonly Font _valueFont = new("Consolas", 9.5F, FontStyle.Bold);
    private readonly Font _unitFont = new("Consolas", 7.5F, FontStyle.Bold);

    private SensorSnapshot _snapshot;
    private OverlayCorner _corner = OverlayCorner.TopLeft;

    public OverlayForm(OverlayCorner corner = OverlayCorner.TopLeft)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;

        BackColor = ColSurface;
        Opacity = 0.88;

        _corner = corner;
        float scale = DeviceDpi / 96f;
        Size = new Size((int)Math.Ceiling(456 * scale), (int)Math.Ceiling(160 * scale));
        ApplyCornerPosition();
    }

    public OverlayCorner Corner => _corner;

    public void SetCorner(OverlayCorner corner)
    {
        _corner = corner;
        ApplyCornerPosition();
    }

    public void ApplyCornerPosition()
    {
        Rectangle area = IsHandleCreated
            ? Screen.FromHandle(Handle).WorkingArea
            : Screen.PrimaryScreen.WorkingArea;
        float scale = DeviceDpi / 96f;
        int margin = (int)Math.Ceiling(14 * scale);

        int x = _corner is OverlayCorner.TopRight or OverlayCorner.BottomRight
            ? area.Right - Width - margin
            : area.Left + margin;
        int y = _corner is OverlayCorner.BottomLeft or OverlayCorner.BottomRight
            ? area.Bottom - Height - margin
            : area.Top + margin;

        Location = new Point(x, y);
    }

    /// <summary>
    /// Hands the overlay a fresh reading and repaints.
    /// </summary>
    public void Update(SensorSnapshot snapshot)
    {
        _snapshot = snapshot;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float scale = DeviceDpi / 96f;
        int w = Width - 1;
        int h = Height - 1;

        // Sleek cyberpunk crimson frame + top accent stripe + corner brackets
        g.DrawRectangle(s_borderPen, 0, 0, w, h);
        g.FillRectangle(s_topBarBrush, 1, 1, Math.Max(0, w - 1), Math.Max(2, (int)Math.Round(2 * scale)));

        int bLen = (int)Math.Round(9 * scale);
        g.DrawLine(s_bracketPen, 1, 1, 1 + bLen, 1);
        g.DrawLine(s_bracketPen, 1, 1, 1, 1 + bLen);
        g.DrawLine(s_bracketPen, w - bLen, 1, w, 1);
        g.DrawLine(s_bracketPen, w, 1, w, 1 + bLen);
        g.DrawLine(s_bracketPen, 1, h, 1 + bLen, h);
        g.DrawLine(s_bracketPen, 1, h - bLen, 1, h);
        g.DrawLine(s_bracketPen, w - bLen, h, w, h);
        g.DrawLine(s_bracketPen, w, h - bLen, w, h);

        if (_snapshot is null)
        {
            TextRenderer.DrawText(
                g,
                "TELEMETRY SYNC...",
                _labelFont,
                new Point((int)Math.Round(12 * scale), (int)Math.Round(14 * scale)),
                ColGpu,
                TextFormatFlags.NoPadding);
            return;
        }

        int padX = (int)Math.Round(10 * scale);
        int y = (int)Math.Round(9 * scale);
        int rowHeight = (int)Math.Round(20 * scale);

        // Fixed columns: temperature, load, memory, clock, power. A missing
        // value leaves its column empty rather than shifting the rest left,
        // so the GPU, iGPU and CPU rows stay aligned with each other.
        foreach (GpuReading gpu in _snapshot.Gpus)
        {
            DrawRow(g, padX, y, gpu.Discrete ? "dGPU" : "iGPU",
                gpu.Discrete ? ColGpu : ColIGpu,
            [
                Cell(gpu.TempC, "°C", "F0"),
                Cell(gpu.LoadPercent, "%", "F0"),
                gpu.VramUsedMB > 0 ? Cell(gpu.VramUsedMB, "MB", "F0") : null,
                Cell(gpu.CoreMHz, "MHz", "F0"),
                Cell(gpu.Watts, "W", "F1"),
            ]);
            y += rowHeight;
        }

        DrawRow(g, padX, y, "CPU", ColCpu,
        [
            Cell(_snapshot.CpuTempC, "°C", "F0"),
            Cell(_snapshot.CpuLoadPercent, "%", "F0"),
            null,
            _snapshot.CpuMHz > 0 ? Cell(_snapshot.CpuMHz, "MHz", "F0") : null,
            Cell(_snapshot.CpuPackageWatts, "W", "F1"),
        ]);
        y += rowHeight;

        DrawRow(g, padX, y, "FAN", ColFan,
        [
            null,
            Cell((double)FanPercent, "%", "F0"),
            null,
            Cell((double)FanRpm, "RPM", "F0"),
            null,
        ]);
        y += rowHeight;

        double ramGb = _snapshot.RamUsedMB / 1024.0;
        double ramPct = _snapshot.RamTotalMB > 0
            ? Math.Max(0, Math.Min(100, _snapshot.RamUsedMB * 100.0 / _snapshot.RamTotalMB))
            : 0;
        DrawRow(g, padX, y, "RAM", ColRam,
        [
            null,
            Cell(ramPct, "%", "F0"),
            Cell(ramGb, "GB", "F1"),
            null,
            null,
        ]);
        y += rowHeight;

        DrawNetRow(g, padX, y, scale);
        y += rowHeight;

        g.DrawLine(s_dividerPen, padX, y - 1, Width - padX, y - 1);
        y += (int)Math.Round(3 * scale);

        if (_snapshot.Fps.HasValue)
        {
            DrawFpsRow(g, padX, y, _snapshot.Fps.Value, _snapshot.Fps1Low);
        }
        else
        {
            TextRenderer.DrawText(g, "FPS", _labelFont, new Point(padX, y), ColFpsLabel,
                TextFormatFlags.NoPadding);
            int valX = padX + (int)Math.Round(48 * scale);
            TextRenderer.DrawText(g, "STANDBY", _valueFont, new Point(valX, y), ColStandby,
                TextFormatFlags.NoPadding);
        }
    }

    private void DrawFpsRow(Graphics g, int padX, int y, double avgFps, double? low1Fps)
    {
        float scale = DeviceDpi / 96f;
        int labelWidth = (int)Math.Round(48 * scale);
        int unitOffsetY = (int)Math.Round(3 * scale);

        TextRenderer.DrawText(g, "FPS", _labelFont, new Point(padX, y), ColFpsLabel,
            TextFormatFlags.NoPadding);

        int x = padX + labelWidth;
        string fpsStr = avgFps.ToString("F0", CultureInfo.InvariantCulture);
        Size fpsSize = TextRenderer.MeasureText(g, fpsStr, _valueFont, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, fpsStr, _valueFont, new Point(x, y), ColFpsLabel, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "AVG", _unitFont, new Point(x + fpsSize.Width + 2, y + unitOffsetY),
            ColUnit, TextFormatFlags.NoPadding);

        if (low1Fps.HasValue)
        {
            int xLow = padX + labelWidth + (int)Math.Round(88 * scale);
            string lowStr = low1Fps.Value.ToString("F0", CultureInfo.InvariantCulture);
            Size lowSize = TextRenderer.MeasureText(g, lowStr, _valueFont, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, lowStr, _valueFont, new Point(xLow, y), ColFpsLow, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "1% LOW", _unitFont, new Point(xLow + lowSize.Width + 2, y + unitOffsetY),
                ColUnit, TextFormatFlags.NoPadding);
        }
    }

    /// <summary>
    /// Builds one cell, or <see langword="null"/> when the value is absent so
    /// the column is left blank.
    /// </summary>
    private static (string Text, string Unit)? Cell(double? value, string unit, string format) =>
        value.HasValue ? (value.Value.ToString(format, CultureInfo.InvariantCulture), unit) : null;

    private void DrawNetRow(Graphics g, int padX, int y, float scale)
    {
        int labelWidth = (int)Math.Round(48 * scale);
        TextRenderer.DrawText(g, "NET", _labelFont, new Point(padX, y), ColNet,
            TextFormatFlags.NoPadding);

        int x = padX + labelWidth;
        string rx = string.IsNullOrEmpty(NetRxText) ? "↓ --" : NetRxText;
        string tx = string.IsNullOrEmpty(NetTxText) ? "↑ --" : NetTxText;
        TextRenderer.DrawText(g, rx, _valueFont, new Point(x, y), ColNetRx, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, tx, _valueFont, new Point(x + (int)Math.Round(110 * scale), y), ColNetTx,
            TextFormatFlags.NoPadding);

        if (!string.IsNullOrEmpty(NetPingText))
        {
            TextRenderer.DrawText(g, NetPingText, _valueFont, new Point(x + (int)Math.Round(220 * scale), y),
                ColNetPing, TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Fan duty, supplied by the owner from the service's readings.</summary>
    public int FanPercent { get; set; }

    /// <summary>Fan speed in RPM, supplied by the owner.</summary>
    public int FanRpm { get; set; }

    /// <summary>Formatted live download rate (e.g. "↓ 1.2 MB/s").</summary>
    public string NetRxText { get; set; }

    /// <summary>Formatted live upload rate (e.g. "↑ 48 KB/s").</summary>
    public string NetTxText { get; set; }

    /// <summary>Formatted latency readout (e.g. "14 ms").</summary>
    public string NetPingText { get; set; }

    private void DrawRow(Graphics g, int padX, int y, string label, Color labelColour,
        (string Text, string Unit)?[] cells)
    {
        float scale = DeviceDpi / 96f;
        int labelWidth = (int)Math.Round(48 * scale);
        int cellWidth = (int)Math.Round(78 * scale);
        int unitOffsetY = (int)Math.Round(3 * scale);

        TextRenderer.DrawText(g, label, _labelFont, new Point(padX, y), labelColour,
            TextFormatFlags.NoPadding);

        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] is not (string text, string unit))
            {
                continue;   // column stays empty, but still occupies its slot
            }

            int x = padX + labelWidth + (i * cellWidth);
            Size size = TextRenderer.MeasureText(g, text, _valueFont, Size.Empty,
                TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, text, _valueFont, new Point(x, y), ColValue,
                TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, unit, _unitFont, new Point(x + size.Width + 1, y + unitOffsetY),
                ColUnit, TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _labelFont?.Dispose();
            _valueFont?.Dispose();
            _unitFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
