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
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using YAMDCC.Common.Monitoring;

namespace YAMDCC.ConfigEditor;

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

    // colours picked to stay readable over arbitrary game content
    private static readonly Color ColGpu = Color.FromArgb(0x6E, 0xE7, 0x7B);
    private static readonly Color ColIGpu = Color.FromArgb(0x7A, 0xC8, 0xFF);
    private static readonly Color ColCpu = Color.FromArgb(0x6E, 0xD8, 0xE7);
    private static readonly Color ColRam = Color.FromArgb(0xE7, 0xD1, 0x6E);
    private static readonly Color ColFan = Color.FromArgb(0xFF, 0x9F, 0x5A);
    private static readonly Color ColValue = Color.FromArgb(0xFF, 0xBF, 0x3F);
    private static readonly Color ColUnit = Color.FromArgb(0xB0, 0xB0, 0xB0);

    private readonly Font _labelFont = new("Consolas", 11F, FontStyle.Bold);
    private readonly Font _valueFont = new("Consolas", 11F, FontStyle.Bold);
    private readonly Font _unitFont = new("Consolas", 8F, FontStyle.Bold);

    private SensorSnapshot _snapshot;

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;

        // pure black is keyed out, leaving just the text floating
        BackColor = Color.Black;
        TransparencyKey = Color.Black;

        float scale = DeviceDpi / 96f;
        Size = new Size((int)Math.Ceiling(500 * scale), (int)Math.Ceiling(132 * scale));
        Location = new Point((int)Math.Ceiling(12 * scale), (int)Math.Ceiling(12 * scale));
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
        if (_snapshot is null)
        {
            return;
        }

        Graphics g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float scale = DeviceDpi / 96f;
        int y = (int)Math.Round(2 * scale);
        int rowHeight = (int)Math.Round(21 * scale);

        // Fixed columns: temperature, load, memory, clock, power. A missing
        // value leaves its column empty rather than shifting the rest left,
        // so the GPU, iGPU and CPU rows stay aligned with each other.
        foreach (GpuReading gpu in _snapshot.Gpus)
        {
            DrawRow(g, y, gpu.Discrete ? "GPU" : "iGPU",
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

        DrawRow(g, y, "CPU", ColCpu,
        [
            Cell(_snapshot.CpuTempC, "°C", "F0"),
            Cell(_snapshot.CpuLoadPercent, "%", "F0"),
            null,
            _snapshot.CpuMHz > 0 ? Cell(_snapshot.CpuMHz, "MHz", "F0") : null,
            Cell(_snapshot.CpuPackageWatts, "W", "F1"),
        ]);
        y += rowHeight;

        DrawRow(g, y, "FAN", ColFan,
        [
            null,
            Cell((double)FanPercent, "%", "F0"),
            null,
            Cell((double)FanRpm, "RPM", "F0"),
            null,
        ]);
        y += rowHeight;

        DrawRow(g, y, "RAM", ColRam,
        [
            null,
            null,
            Cell(_snapshot.RamUsedMB, "MB", "F0"),
            null,
            null,
        ]);
        y += rowHeight;

        if (_snapshot.Fps.HasValue)
        {
            DrawRow(g, y, "FPS", Color.White,
            [
                null,
                null,
                null,
                Cell(_snapshot.Fps, "FPS", "F0"),
                null,
            ]);
        }
    }

    /// <summary>
    /// Builds one cell, or <see langword="null"/> when the value is absent so
    /// the column is left blank.
    /// </summary>
    private static (string Text, string Unit)? Cell(double? value, string unit, string format) =>
        value.HasValue ? (value.Value.ToString(format, CultureInfo.InvariantCulture), unit) : null;

    /// <summary>Fan duty, supplied by the owner from the service's readings.</summary>
    public int FanPercent { get; set; }

    /// <summary>Fan speed in RPM, supplied by the owner.</summary>
    public int FanRpm { get; set; }

    private void DrawRow(Graphics g, int y, string label, Color labelColour,
        (string Text, string Unit)?[] cells)
    {
        float scale = DeviceDpi / 96f;
        int padX = (int)Math.Round(4 * scale);
        int labelWidth = (int)Math.Round(52 * scale);
        int cellWidth = (int)Math.Round(78 * scale);
        int unitOffsetY = (int)Math.Round(4 * scale);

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
