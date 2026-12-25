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

namespace YAMDCC.ConfigEditor;

/// <summary>
/// Zero-WebView, single-HWND, double-buffered native GDI+ live hardware blueprint
/// of the MSI Thin GF63 12HW-004IN (MS-16R7). Renders all 7 subsystems inside one
/// precision industrial matte-obsidian + neon-crimson CAD schematic at ~0.1% CPU.
/// </summary>
internal sealed class ChassisBlueprintView : Control
{
    public sealed class BlueprintState
    {
        public int CpuTempC { get; set; }
        public int CpuPeakC { get; set; }
        public int CpuLoadPct { get; set; }
        public string CpuClk { get; set; } = "--";
        public string CpuPwr { get; set; } = "--";
        public string Mode { get; set; } = "BAL";

        public int IgpuLoadPct { get; set; }
        public string IgpuPwr { get; set; } = "-- W";
        public string IgpuVram { get; set; } = "SHARED MEM";

        public bool DgpuActive { get; set; }
        public bool EcoLocked { get; set; }
        public int DgpuTempC { get; set; }
        public int DgpuLoadPct { get; set; }
        public string DgpuVram { get; set; } = "--";
        public string DgpuPwr { get; set; } = "--";

        public int FanRpm { get; set; }
        public int FanDutyPct { get; set; }
        public bool CoolerBoost { get; set; }

        public int RamPct { get; set; }
        public string RamText { get; set; } = "-- / 16.0 GB";

        public string NetRx { get; set; } = "RX 0 KB/s";
        public string NetTx { get; set; } = "TX 0 KB/s";
        public string NetPing { get; set; } = "-- ms";

        public string NvmeText { get; set; } = "512 GB · PCIe 3.0 x4";

        public int BatPct { get; set; }
        public bool OnAc { get; set; }
        public string BatWatts { get; set; } = "-- W";
        public string BatEta { get; set; } = "";
        public string BatHealth { get; set; } = "Health: --";
    }

    private static readonly Color s_bg = Color.FromArgb(0x07, 0x08, 0x0A);
    private static readonly Color s_chassis = Color.FromArgb(0x09, 0x0A, 0x0D);
    private static readonly Color s_card = Color.FromArgb(0x0D, 0x0F, 0x14);
    private static readonly Color s_cardInner = Color.FromArgb(0x12, 0x14, 0x1A);
    private static readonly Color s_crimson = Color.FromArgb(0xFF, 0x00, 0x3C);
    private static readonly Color s_crimsonSoft = Color.FromArgb(0xFF, 0x1E, 0x56);
    private static readonly Color s_ember = Color.FromArgb(0xFF, 0x4D, 0x2A);
    private static readonly Color s_amber = Color.FromArgb(0xEA, 0xB3, 0x08);
    private static readonly Color s_slate = Color.FromArgb(0x8A, 0x94, 0xA6);
    private static readonly Color s_dim = Color.FromArgb(0x5C, 0x63, 0x70);
    private static readonly Color s_text = Color.FromArgb(0xEE, 0xF0, 0xF4);
    private static readonly Color s_sub = Color.FromArgb(0x9C, 0xA3, 0xAF);
    private static readonly Color s_line = Color.FromArgb(20, 255, 255, 255);
    private static readonly Color s_lineHi = Color.FromArgb(46, 255, 255, 255);

    private BlueprintState _state = new();
    private float _bladeAngle;
    private RectangleF _turbineHit = new(606f, 48f, 226f, 250f);
    private RectangleF _dgpuBtnHit = new(746f, 12f, 110f, 22f);
    private float _lastScale = 1f, _lastOx, _lastOy;
    private bool _hoverTurbine, _hoverDgpuBtn;

    public event EventHandler TurbineClicked;
    public event EventHandler DgpuToggleClicked;

    public ChassisBlueprintView()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = s_bg;
    }

    public void UpdateState(BlueprintState state)
    {
        if (state == null) return;
        _state = state;
        if (Visible)
        {
            Invalidate();
        }
    }

    public void AdvanceRotor(float dtSeconds)
    {
        if (!Visible) return;
        int rpm = _state.FanRpm;
        float degPerSec = rpm > 200 ? Math.Min(420f, rpm / 14f) : 16f;
        _bladeAngle = (_bladeAngle + (degPerSec * dtSeconds)) % 360f;
        Invalidate();
    }

    private PointF ToVirtual(Point pt) =>
        new((pt.X - _lastOx) / Math.Max(0.01f, _lastScale), (pt.Y - _lastOy) / Math.Max(0.01f, _lastScale));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointF vp = ToVirtual(e.Location);
        bool ht = _turbineHit.Contains(vp);
        bool hb = _dgpuBtnHit.Contains(vp);
        if (ht != _hoverTurbine || hb != _hoverDgpuBtn)
        {
            _hoverTurbine = ht;
            _hoverDgpuBtn = hb;
            Cursor = (ht || hb) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        PointF vp = ToVirtual(e.Location);
        if (_dgpuBtnHit.Contains(vp))
        {
            DgpuToggleClicked?.Invoke(this, EventArgs.Empty);
        }
        else if (_turbineHit.Contains(vp))
        {
            TurbineClicked?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(s_bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Subtle 32px technical grid backdrop
        using (Pen gridPen = new(Color.FromArgb(6, 255, 255, 255), 1f))
        {
            for (int x = 0; x < Width; x += 32) g.DrawLine(gridPen, x, 0, x, Height);
            for (int y = 0; y < Height; y += 32) g.DrawLine(gridPen, 0, y, Width, y);
        }

        const float vw = 880f;
        const float vh = 504f;
        float pad = 10f;
        float sx = Math.Max(0.2f, (Width - (pad * 2f)) / vw);
        float sy = Math.Max(0.2f, (Height - (pad * 2f)) / vh);
        float scale = Math.Min(sx, sy);
        float ox = (Width - (vw * scale)) / 2f;
        float oy = (Height - (vh * scale)) / 2f;
        _lastScale = scale;
        _lastOx = ox;
        _lastOy = oy;

        g.TranslateTransform(ox, oy);
        g.ScaleTransform(scale, scale);

        BlueprintState st = _state;
        Color cpuCol = st.CpuTempC <= 0 ? s_sub : st.CpuTempC < 70 ? s_crimson : st.CpuTempC < 85 ? s_ember : Color.FromArgb(0xFF, 0x2E, 0x5B);
        Color gpuCol = st.DgpuActive ? s_amber : s_slate;

        using Font fSec = new("Consolas", 9.0f, FontStyle.Bold);
        using Font fTiny = new("Consolas", 7.6f, FontStyle.Regular);
        using Font fLabel = new("Consolas", 8.2f, FontStyle.Regular);
        using Font fVal = new("Consolas", 10.2f, FontStyle.Bold);
        using Font fBig = new("Consolas", 28f, FontStyle.Bold);
        using Font fMed = new("Consolas", 19f, FontStyle.Bold);
        using Font fArc = new("Consolas", 11.5f, FontStyle.Bold);
        using SolidBrush bText = new(s_text);
        using SolidBrush bSub = new(s_sub);
        using SolidBrush bDim = new(s_dim);
        using SolidBrush bCrimson = new(s_crimsonSoft);
        using SolidBrush bCard = new(s_card);
        using Pen pLine = new(s_line, 1f);
        using Pen pLineHi = new(s_lineHi, 1.2f);
        using Pen pTick = new(Color.FromArgb(72, 255, 255, 255), 1f);
        using StringFormat sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using StringFormat sfRight = new() { Alignment = StringAlignment.Far };

        // Header bar inside blueprint canvas
        g.FillRectangle(bCrimson, 16f, 17f, 5f, 5f);
        g.DrawString("MS-16R7 / LIVE CHASSIS BLUEPRINT", fSec, bSub, 27f, 12f);
        g.DrawString("CLICK TURBINE FOR CURVE", fTiny, bDim, 736f, 15f, sfRight);

        // Top-right clickable D3/D0 toggle pill
        _dgpuBtnHit = new RectangleF(750f, 8f, 114f, 22f);
        using (SolidBrush btnBg = new(_hoverDgpuBtn ? Color.FromArgb(0x20, 0x16, 0x1C) : Color.FromArgb(0x13, 0x15, 0x1C)))
        using (Pen btnPen = new(st.DgpuActive ? s_amber : s_crimson, 1f))
        using (SolidBrush btnFg = new(st.DgpuActive ? s_amber : s_text))
        {
            g.FillRectangle(btnBg, _dgpuBtnHit);
            g.DrawRectangle(btnPen, _dgpuBtnHit.X, _dgpuBtnHit.Y, _dgpuBtnHit.Width, _dgpuBtnHit.Height);
            g.DrawString(st.DgpuActive ? "D0 ACTIVE" : (st.EcoLocked ? "D3 LOCKED" : "D3 COLD"), fTiny, btnFg, _dgpuBtnHit, sfCenter);
        }

        // Outer CAD Chassis Frame
        using (SolidBrush chBg = new(s_chassis))
        using (GraphicsPath chPath = RoundRect(new RectangleF(16f, 38f, 848f, 454f), 10f))
        {
            g.FillPath(chBg, chPath);
            g.DrawPath(pLineHi, chPath);
        }
        using (Pen dashPen = new(Color.FromArgb(14, 255, 255, 255), 1f) { DashPattern = [3f, 5f] })
        {
            g.DrawRectangle(dashPen, 28f, 50f, 824f, 430f);
            g.DrawLine(dashPen, 440f, 50f, 440f, 480f);
        }
        // Corner registration crosshairs
        DrawCrosshair(g, pTick, 16f, 38f, 7f);
        DrawCrosshair(g, pTick, 864f, 38f, 7f);
        DrawCrosshair(g, pTick, 16f, 492f, 7f);
        DrawCrosshair(g, pTick, 864f, 492f, 7f);

        // Exhaust vent fin array
        using (Pen finPen = new(Color.FromArgb(65, 255, 255, 255), 1.2f))
        {
            for (int x = 610; x <= 778; x += 12) g.DrawLine(finPen, x, 38f, x, 48f);
            for (int x = 96; x <= 184; x += 12) g.DrawLine(finPen, x, 38f, x, 48f);
        }
        g.DrawString("PCB-MS-16R7 // THIN GF63 12HW-004IN", fTiny, bDim, 42f, 56f);
        g.DrawString("EXHAUST ARRAY →", fTiny, bDim, 596f, 56f, sfRight);

        // Copper Heatpipe traces (live thermal neon crimson)
        using (Pen pPipe1 = new(cpuCol, 2.8f) { LineJoin = LineJoin.Round })
        using (Pen pPipe1Sub = new(Color.FromArgb(65, 255, 0, 60), 1.2f))
        using (Pen pPipe2 = new(gpuCol, 2.4f) { LineJoin = LineJoin.Round })
        {
            g.DrawLines(pPipe1, [new PointF(304f, 166f), new PointF(532f, 166f), new PointF(598f, 134f), new PointF(640f, 134f)]);
            g.DrawLines(pPipe1Sub, [new PointF(304f, 178f), new PointF(538f, 178f), new PointF(604f, 146f), new PointF(642f, 146f)]);
            g.DrawLines(pPipe2, [new PointF(566f, 224f), new PointF(660f, 224f), new PointF(704f, 198f), new PointF(704f, 186f)]);
        }

        // ===== 01 · CPU + INTEGRATED IRIS Xe iGPU DIE =====
        RectangleF cpuBox = new(48f, 78f, 256f, 206f);
        using (Pen pCpu = new(cpuCol, 1.35f))
        {
            g.FillRectangle(bCard, cpuBox);
            g.DrawRectangle(pCpu, cpuBox.X, cpuBox.Y, cpuBox.Width, cpuBox.Height);
        }
        g.DrawString("01 · CPU + iGPU DIE", fSec, bText, 62f, 90f);
        g.DrawString(st.Mode, fLabel, bCrimson, 290f, 91f, sfRight);
        g.DrawLine(pLine, 60f, 111f, 292f, 111f);

        // Mini CPU load arc
        DrawGaugeArc(g, 102f, 150f, 26f, st.CpuLoadPct, cpuCol);
        g.DrawString($"{st.CpuLoadPct}%", fArc, bText, new RectangleF(70f, 137f, 64f, 24f), sfCenter);
        g.DrawString("LOAD", fTiny, bDim, new RectangleF(70f, 159f, 64f, 14f), sfCenter);

        string cpuTempTxt = st.CpuTempC > 0 ? $"{st.CpuTempC}°" : "--°";
        g.DrawString(cpuTempTxt, fBig, bText, 144f, 121f);
        g.DrawString("i5-12500H · 12C/16T", fTiny, bSub, 148f, 165f);
        g.DrawLine(pLine, 60f, 190f, 292f, 190f);

        g.DrawString("CLK", fTiny, bDim, 62f, 198f);
        g.DrawString(st.CpuClk, fVal, bText, 92f, 196f);
        g.DrawString("PWR", fTiny, bDim, 182f, 198f);
        g.DrawString(st.CpuPwr, fVal, bText, 212f, 196f);
        g.DrawString("PEAK", fTiny, bDim, 62f, 216f);
        g.DrawString(st.CpuPeakC > 0 ? $"{st.CpuPeakC}°C" : "--", fVal, bText, 98f, 214f);
        g.DrawString("LOAD", fTiny, bDim, 182f, 216f);
        g.DrawString($"{st.CpuLoadPct}%", fVal, bText, 218f, 214f);

        // Embedded Iris Xe sub-die inside CPU package
        RectangleF igpuBox = new(62f, 236f, 228f, 38f);
        using (SolidBrush igBg = new(s_cardInner))
        using (Pen igPen = new(Color.FromArgb(110, 0xFF, 0x00, 0x3C), 1f))
        {
            g.FillRectangle(igBg, igpuBox);
            g.DrawRectangle(igPen, igpuBox.X, igpuBox.Y, igpuBox.Width, igpuBox.Height);
        }
        g.DrawString("iGPU · IRIS Xe", fTiny, bCrimson, 72f, 242f);
        g.DrawString($"{st.IgpuLoadPct}% LOAD", fLabel, bText, 280f, 241f, sfRight);
        g.DrawString(st.IgpuVram, fTiny, bSub, 72f, 257f);
        g.DrawString(st.IgpuPwr, fTiny, bSub, 280f, 257f, sfRight);

        // ===== 02 · dGPU DIE (ARC A370M) =====
        RectangleF gpuBox = new(326f, 122f, 240f, 190f);
        using (Pen pGpu = new(gpuCol, 1.3f))
        {
            g.FillRectangle(bCard, gpuBox);
            g.DrawRectangle(pGpu, gpuBox.X, gpuBox.Y, gpuBox.Width, gpuBox.Height);
        }
        g.DrawString("02 · dGPU DIE", fSec, bSub, 340f, 134f);
        using (SolidBrush gBadge = new(gpuCol))
        {
            g.DrawString(st.DgpuActive ? "D0" : "D3", fLabel, gBadge, 552f, 134f, sfRight);
        }
        g.DrawLine(pLine, 338f, 155f, 554f, 155f);

        DrawGaugeArc(g, 382f, 198f, 28f, st.DgpuActive ? st.DgpuLoadPct : 0, gpuCol);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "D3", fArc, bText, new RectangleF(350f, 185f, 64f, 24f), sfCenter);
        g.DrawString("STATE", fTiny, bDim, new RectangleF(350f, 207f, 64f, 14f), sfCenter);

        string gpuTempTxt = st.DgpuActive && st.DgpuTempC > 0 ? $"{st.DgpuTempC}°" : "OFF";
        g.DrawString(gpuTempTxt, fBig, bText, 424f, 170f);
        g.DrawString("ARC A370M · 4GB", fTiny, bSub, 428f, 212f);
        using (SolidBrush gSub = new(gpuCol))
        {
            g.DrawString(st.DgpuActive ? "ACTIVE · D0" : (st.EcoLocked ? "ECO-LOCKED" : "STANDBY · COLD"), fTiny, gSub, 428f, 226f);
        }
        g.DrawLine(pLine, 338f, 248f, 554f, 248f);

        g.DrawString("VRAM", fTiny, bDim, 340f, 258f);
        g.DrawString(st.DgpuVram, fVal, bText, 378f, 256f);
        g.DrawString("PWR", fTiny, bDim, 464f, 258f);
        g.DrawString(st.DgpuPwr, fVal, bText, 496f, 256f);
        g.DrawString("LOAD", fTiny, bDim, 340f, 280f);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "0%", fVal, bText, 378f, 278f);
        g.DrawString("LINK", fTiny, bDim, 464f, 280f);
        g.DrawString(st.EcoLocked ? "LOCK" : (st.DgpuActive ? "RUN" : "ECO"), fVal, bText, 496f, 278f);

        // ===== 03 · COOLING TURBINE (CLICKABLE → 02 THERMAL) =====
        _turbineHit = new RectangleF(606f, 64f, 226f, 248f);
        using (Pen pTurb = new(_hoverTurbine ? s_crimson : s_lineHi, 1.2f))
        {
            g.FillRectangle(bCard, _turbineHit);
            g.DrawRectangle(pTurb, _turbineHit.X, _turbineHit.Y, _turbineHit.Width, _turbineHit.Height);
        }
        g.DrawString("03 · TURBINE", fSec, bSub, 620f, 75f);
        g.DrawString(st.CoolerBoost ? "BOOST" : "AUTO", fLabel, bCrimson, 818f, 75f, sfRight);

        float tcx = 719f, tcy = 166f;
        using (SolidBrush shBg = new(s_chassis))
        using (Pen shPen = new(Color.FromArgb(62, 255, 255, 255), 1.2f))
        {
            g.FillEllipse(shBg, tcx - 60f, tcy - 60f, 120f, 120f);
            g.DrawEllipse(shPen, tcx - 60f, tcy - 60f, 120f, 120f);
        }
        // 11-blade wireframe impeller
        GraphicsState saved = g.Save();
        g.TranslateTransform(tcx, tcy);
        g.RotateTransform(_bladeAngle);
        using (Pen bPen = new(Color.FromArgb(195, 0xFF, 0x1E, 0x56), 1.3f))
        {
            for (int i = 0; i < 11; i++)
            {
                g.DrawBezier(bPen, 0f, -12f, 12f, -26f, 16f, -40f, 8f, -50f);
                g.RotateTransform(360f / 11f);
            }
        }
        g.Restore(saved);
        using (Pen hubPen = new(s_crimson, 1.4f))
        {
            g.FillEllipse(bCard, tcx - 11f, tcy - 11f, 22f, 22f);
            g.DrawEllipse(hubPen, tcx - 11f, tcy - 11f, 22f, 22f);
        }

        g.DrawString($"{st.FanRpm} RPM", fMed, bText, new RectangleF(612f, 236f, 214f, 30f), sfCenter);
        g.DrawString($"{st.FanDutyPct}% DUTY · CLICK FOR CURVE", fTiny, bDim, new RectangleF(612f, 268f, 214f, 14f), sfCenter);
        using (SolidBrush barBg = new(Color.FromArgb(24, 255, 255, 255)))
        using (SolidBrush barFg = new(st.CoolerBoost ? s_crimson : s_crimsonSoft))
        {
            g.FillRectangle(barBg, 626f, 288f, 186f, 4f);
            g.FillRectangle(barFg, 626f, 288f, Math.Max(0f, Math.Min(1f, st.FanDutyPct / 100f)) * 186f, 4f);
        }

        // ===== 04 · DDR4-3200 RAM =====
        RectangleF ramBox = new(48f, 298f, 256f, 72f);
        g.FillRectangle(bCard, ramBox);
        g.DrawRectangle(pLineHi, ramBox.X, ramBox.Y, ramBox.Width, ramBox.Height);
        g.DrawString("04 · DDR4-3200 RAM", fLabel, bSub, 62f, 310f);
        g.DrawString($"{st.RamPct}%", fVal, bText, 290f, 308f, sfRight);
        g.DrawString(st.RamText, fTiny, bDim, 62f, 332f);
        using (SolidBrush barBg = new(Color.FromArgb(20, 255, 255, 255)))
        using (SolidBrush barFg = new(s_sub))
        {
            g.FillRectangle(barBg, 62f, 350f, 228f, 5f);
            g.FillRectangle(barFg, 62f, 350f, Math.Max(0f, Math.Min(1f, st.RamPct / 100f)) * 228f, 5f);
        }

        // ===== 05 · WI-FI 6 AX201 =====
        RectangleF netBox = new(326f, 322f, 240f, 48f);
        g.FillRectangle(bCard, netBox);
        g.DrawRectangle(pLineHi, netBox.X, netBox.Y, netBox.Width, netBox.Height);
        g.DrawString("05 · WI-FI 6 AX201", fLabel, bSub, 340f, 330f);
        g.DrawString(st.NetPing, fTiny, bCrimson, 552f, 331f, sfRight);
        g.DrawString(st.NetRx, fTiny, bText, 340f, 349f);
        g.DrawString(st.NetTx, fTiny, bSub, 452f, 349f);

        // ===== 06 · NVMe PC SN540 =====
        RectangleF nvBox = new(606f, 322f, 226f, 48f);
        g.FillRectangle(bCard, nvBox);
        using (Pen pNv = new(s_lineHi, 1f) { DashPattern = [4f, 2f] })
        {
            g.DrawRectangle(pNv, nvBox.X, nvBox.Y, nvBox.Width, nvBox.Height);
        }
        g.DrawString("06 · NVMe PC SN540", fLabel, bSub, 620f, 330f);
        g.DrawString(st.NvmeText, fTiny, bDim, 620f, 349f);

        // ===== 07 · BATTERY PACK (51.3 Wh + LIVE WATTS & ETA) =====
        RectangleF batBox = new(48f, 396f, 784f, 68f);
        g.FillRectangle(bCard, batBox);
        g.DrawRectangle(pLineHi, batBox.X, batBox.Y, batBox.Width, batBox.Height);
        using (SolidBrush batFill = new(Color.FromArgb(40, 0xFF, 0x00, 0x3C)))
        {
            float bw = Math.Max(4f, Math.Min(1f, st.BatPct / 100f) * 772f);
            g.FillRectangle(batFill, 54f, 402f, bw, 56f);
        }
        g.DrawString("07 · BATTERY PACK · 51.3 Wh 3-CELL", fLabel, bSub, 68f, 410f);
        g.DrawString(st.BatHealth, fVal, bCrimson, 68f, 434f);

        g.DrawString(st.BatWatts, fVal, bText, new RectangleF(320f, 406f, 240f, 24f), sfCenter);
        string cellStr = string.IsNullOrEmpty(st.BatEta)
            ? $"CELL {st.BatPct}% {(st.OnAc ? "AC" : "DC")}"
            : $"CELL {st.BatPct}% {(st.OnAc ? "AC" : "DC")} · {st.BatEta}";
        g.DrawString(cellStr, fTiny, bSub, new RectangleF(290f, 434f, 300f, 18f), sfCenter);

        g.DrawString($"{st.BatPct}%", fMed, bText, 816f, 404f, sfRight);
        g.DrawString(st.OnAc ? "AC" : "DC", fTiny, bSub, 816f, 440f, sfRight);
    }

    private static void DrawGaugeArc(Graphics g, float cx, float cy, float r, int pct, Color col)
    {
        RectangleF rect = new(cx - r, cy - r, r * 2f, r * 2f);
        using Pen bg = new(Color.FromArgb(24, 255, 255, 255), 2.6f);
        using Pen fg = new(col, 2.6f);
        g.DrawArc(bg, rect, 135f, 270f);
        float sweep = Math.Max(0f, Math.Min(100f, pct)) / 100f * 270f;
        if (sweep > 0.5f) g.DrawArc(fg, rect, 135f, sweep);
    }

    private static void DrawCrosshair(Graphics g, Pen p, float x, float y, float arm)
    {
        g.DrawLine(p, x - arm, y, x + arm, y);
        g.DrawLine(p, x, y - arm, x, y + arm);
    }

    private static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        float d = rad * 2f;
        GraphicsPath p = new();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
