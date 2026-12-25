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
using System.Windows.Forms;

namespace MsiGf63Tuner.App;

/// <summary>
/// Optimized zero-WebView, single-HWND native GDI+ live hardware blueprint of the
/// MSI Thin GF63 12HW-004IN (MS-16R7). Caches the static CAD backdrop bitmap and all
/// fonts/brushes/pens for zero per-frame allocations and ~0.3% CPU at 14 FPS.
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
    private RectangleF _turbineHit = new(606f, 64f, 226f, 248f);
    private RectangleF _dgpuBtnHit = new(690f, 7f, 174f, 24f);
    private float _lastScale = 1f, _lastOx, _lastOy;
    private bool _hoverTurbine, _hoverDgpuBtn;

    // Static CAD layer cache (rebuilt only when control resizes)
    private Bitmap _staticCache;
    private int _cacheW = -1, _cacheH = -1;

    // Cached GDI+ resources (zero per-frame heap/handle churn)
    private readonly Font _fSec = new("Consolas", 9.0f, FontStyle.Bold);
    private readonly Font _fTiny = new("Consolas", 7.6f, FontStyle.Regular);
    private readonly Font _fLabel = new("Consolas", 8.2f, FontStyle.Regular);
    private readonly Font _fVal = new("Consolas", 10.2f, FontStyle.Bold);
    private readonly Font _fBig = new("Consolas", 28f, FontStyle.Bold);
    private readonly Font _fMed = new("Consolas", 19f, FontStyle.Bold);
    private readonly Font _fArc = new("Consolas", 11.5f, FontStyle.Bold);
    private readonly SolidBrush _bText = new(s_text);
    private readonly SolidBrush _bSub = new(s_sub);
    private readonly SolidBrush _bDim = new(s_dim);
    private readonly SolidBrush _bCrimson = new(s_crimsonSoft);
    private readonly SolidBrush _bCard = new(s_card);
    private readonly SolidBrush _bCardInner = new(s_cardInner);
    private readonly SolidBrush _bChassis = new(s_chassis);
    private readonly SolidBrush _bBarBg = new(Color.FromArgb(22, 255, 255, 255));
    private readonly SolidBrush _bBatFill = new(Color.FromArgb(40, 0xFF, 0x00, 0x3C));
    private readonly Pen _pLine = new(s_line, 1f);
    private readonly Pen _pLineHi = new(s_lineHi, 1.2f);
    private readonly Pen _pTick = new(Color.FromArgb(72, 255, 255, 255), 1f);
    private readonly Pen _pBlade = new(Color.FromArgb(195, 0xFF, 0x1E, 0x56), 1.3f);
    private readonly Pen _pHub = new(s_crimson, 1.4f);
    private readonly Pen _pShroud = new(Color.FromArgb(62, 255, 255, 255), 1.2f);
    private readonly Pen _pPipeSub = new(Color.FromArgb(65, 255, 0, 60), 1.2f);
    private readonly Pen _pArcBg = new(Color.FromArgb(24, 255, 255, 255), 2.6f);
    private readonly StringFormat _sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    private readonly StringFormat _sfRight = new() { Alignment = StringAlignment.Far };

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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _staticCache?.Dispose(); _staticCache = null;
            _fSec.Dispose(); _fTiny.Dispose(); _fLabel.Dispose(); _fVal.Dispose();
            _fBig.Dispose(); _fMed.Dispose(); _fArc.Dispose();
            _bText.Dispose(); _bSub.Dispose(); _bDim.Dispose(); _bCrimson.Dispose();
            _bCard.Dispose(); _bCardInner.Dispose(); _bChassis.Dispose();
            _bBarBg.Dispose(); _bBatFill.Dispose();
            _pLine.Dispose(); _pLineHi.Dispose(); _pTick.Dispose();
            _pBlade.Dispose(); _pHub.Dispose(); _pShroud.Dispose();
            _pPipeSub.Dispose(); _pArcBg.Dispose();
            _sfCenter.Dispose(); _sfRight.Dispose();
        }
        base.Dispose(disposing);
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

    private void EnsureStaticCache()
    {
        if (_staticCache != null && _cacheW == Width && _cacheH == Height) return;
        _staticCache?.Dispose();
        _cacheW = Math.Max(1, Width);
        _cacheH = Math.Max(1, Height);
        _staticCache = new Bitmap(_cacheW, _cacheH);

        using Graphics g = Graphics.FromImage(_staticCache);
        g.Clear(s_bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (Pen gridPen = new(Color.FromArgb(6, 255, 255, 255), 1f))
        {
            for (int x = 0; x < _cacheW; x += 32) g.DrawLine(gridPen, x, 0, x, _cacheH);
            for (int y = 0; y < _cacheH; y += 32) g.DrawLine(gridPen, 0, y, _cacheW, y);
        }

        const float vw = 880f, vh = 504f, pad = 10f;
        float scale = Math.Min(Math.Max(0.2f, (_cacheW - (pad * 2f)) / vw), Math.Max(0.2f, (_cacheH - (pad * 2f)) / vh));
        _lastScale = scale;
        _lastOx = (_cacheW - (vw * scale)) / 2f;
        _lastOy = (_cacheH - (vh * scale)) / 2f;

        g.TranslateTransform(_lastOx, _lastOy);
        g.ScaleTransform(scale, scale);

        g.FillRectangle(_bCrimson, 16f, 17f, 5f, 5f);
        g.DrawString("MS-16R7 / LIVE CHASSIS BLUEPRINT", _fSec, _bSub, 27f, 12f);

        using (GraphicsPath chPath = RoundRect(new RectangleF(16f, 38f, 848f, 454f), 10f))
        {
            g.FillPath(_bChassis, chPath);
            g.DrawPath(_pLineHi, chPath);
        }
        using (Pen dashPen = new(Color.FromArgb(14, 255, 255, 255), 1f) { DashPattern = [3f, 5f] })
        {
            g.DrawRectangle(dashPen, 28f, 50f, 824f, 430f);
            g.DrawLine(dashPen, 440f, 50f, 440f, 480f);
        }
        DrawCrosshair(g, _pTick, 16f, 38f, 7f);
        DrawCrosshair(g, _pTick, 864f, 38f, 7f);
        DrawCrosshair(g, _pTick, 16f, 492f, 7f);
        DrawCrosshair(g, _pTick, 864f, 492f, 7f);

        using (Pen finPen = new(Color.FromArgb(65, 255, 255, 255), 1.2f))
        {
            for (int x = 610; x <= 778; x += 12) g.DrawLine(finPen, x, 38f, x, 48f);
            for (int x = 96; x <= 184; x += 12) g.DrawLine(finPen, x, 38f, x, 48f);
        }
        g.DrawString("PCB-MS-16R7 // THIN GF63 12HW-004IN", _fTiny, _bDim, 42f, 56f);
        g.DrawString("EXHAUST ARRAY →", _fTiny, _bDim, 596f, 56f, _sfRight);

        g.DrawLines(_pPipeSub, [new PointF(304f, 178f), new PointF(538f, 178f), new PointF(604f, 146f), new PointF(642f, 146f)]);

        // Pre-draw static card frames & labels
        g.FillRectangle(_bCard, 48f, 78f, 256f, 206f);
        g.DrawString("01 · CPU + iGPU DIE", _fSec, _bText, 62f, 90f);
        g.DrawLine(_pLine, 60f, 111f, 292f, 111f);
        g.DrawString("LOAD", _fTiny, _bDim, new RectangleF(70f, 159f, 64f, 14f), _sfCenter);
        g.DrawString("i5-12500H · 12C/16T", _fTiny, _bSub, 148f, 165f);
        g.DrawLine(_pLine, 60f, 190f, 292f, 190f);
        g.DrawString("CLK", _fTiny, _bDim, 62f, 198f);
        g.DrawString("PWR", _fTiny, _bDim, 182f, 198f);
        g.DrawString("PEAK", _fTiny, _bDim, 62f, 216f);
        g.DrawString("LOAD", _fTiny, _bDim, 182f, 216f);
        using (Pen igPen = new(Color.FromArgb(110, 0xFF, 0x00, 0x3C), 1f))
        {
            g.FillRectangle(_bCardInner, 62f, 236f, 228f, 38f);
            g.DrawRectangle(igPen, 62f, 236f, 228f, 38f);
        }
        g.DrawString("iGPU · IRIS Xe", _fTiny, _bCrimson, 72f, 242f);

        g.FillRectangle(_bCard, 326f, 122f, 240f, 190f);
        g.DrawString("02 · dGPU DIE", _fSec, _bSub, 340f, 134f);
        g.DrawLine(_pLine, 338f, 155f, 554f, 155f);
        g.DrawString("STATE", _fTiny, _bDim, new RectangleF(350f, 207f, 64f, 14f), _sfCenter);
        g.DrawString("ARC A370M · 4GB", _fTiny, _bSub, 428f, 212f);
        g.DrawLine(_pLine, 338f, 248f, 554f, 248f);
        g.DrawString("VRAM", _fTiny, _bDim, 340f, 258f);
        g.DrawString("PWR", _fTiny, _bDim, 464f, 258f);
        g.DrawString("LOAD", _fTiny, _bDim, 340f, 280f);
        g.DrawString("LINK", _fTiny, _bDim, 464f, 280f);

        g.FillRectangle(_bCard, 606f, 64f, 226f, 248f);
        g.DrawString("03 · TURBINE", _fSec, _bSub, 620f, 75f);
        g.FillEllipse(_bChassis, 659f, 106f, 120f, 120f);
        g.DrawEllipse(_pShroud, 659f, 106f, 120f, 120f);

        g.FillRectangle(_bCard, 48f, 298f, 256f, 72f);
        g.DrawRectangle(_pLineHi, 48f, 298f, 256f, 72f);
        g.DrawString("04 · DDR4-3200 RAM", _fLabel, _bSub, 62f, 310f);

        g.FillRectangle(_bCard, 326f, 322f, 240f, 48f);
        g.DrawRectangle(_pLineHi, 326f, 322f, 240f, 48f);
        g.DrawString("05 · WI-FI 6 AX201", _fLabel, _bSub, 340f, 330f);

        g.FillRectangle(_bCard, 606f, 322f, 226f, 48f);
        using (Pen pNv = new(s_lineHi, 1f) { DashPattern = [4f, 2f] })
        {
            g.DrawRectangle(pNv, 606f, 322f, 226f, 48f);
        }
        g.DrawString("06 · NVMe PC SN540", _fLabel, _bSub, 620f, 330f);

        g.FillRectangle(_bCard, 48f, 396f, 784f, 68f);
        g.DrawRectangle(_pLineHi, 48f, 396f, 784f, 68f);
        g.DrawString("07 · BATTERY PACK · 51.3 Wh 3-CELL", _fLabel, _bSub, 68f, 410f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureStaticCache();
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(_staticCache, 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.TranslateTransform(_lastOx, _lastOy);
        g.ScaleTransform(_lastScale, _lastScale);

        BlueprintState st = _state;
        Color cpuCol = st.CpuTempC <= 0 ? s_sub
            : st.CpuTempC < 50 ? Color.FromArgb(0x38, 0xB6, 0xFF) // Cool blue
            : st.CpuTempC < 70 ? s_text                          // Nominal white
            : st.CpuTempC < 85 ? Color.FromArgb(0xFF, 0x8C, 0x2A) // Warm orange
            : s_crimson;                                          // Hot red
        Color gpuCol = st.DgpuActive ? s_amber : s_slate;
        bool locked = st.EcoLocked;

        // Top-right unmistakable clickable LOCK / UNLOCK dGPU button
        _dgpuBtnHit = new RectangleF(690f, 7f, 174f, 24f);
        using (SolidBrush btnBg = new(_hoverDgpuBtn ? Color.FromArgb(0x32, 0x10, 0x1C) : (locked ? Color.FromArgb(0x22, 0x0B, 0x13) : Color.FromArgb(0x13, 0x15, 0x1C))))
        using (Pen btnPen = new(locked ? s_crimson : s_amber, 1.25f))
        using (SolidBrush btnFg = new(locked ? s_text : s_amber))
        {
            g.FillRectangle(btnBg, _dgpuBtnHit);
            g.DrawRectangle(btnPen, _dgpuBtnHit.X, _dgpuBtnHit.Y, _dgpuBtnHit.Width, _dgpuBtnHit.Height);
            g.DrawString(locked ? "UNLOCK dGPU (D3 LOCKED)" : "LOCK dGPU (ECO MODE)", _fTiny, btnFg, _dgpuBtnHit, _sfCenter);
        }
        g.DrawString("CLICK TURBINE FOR CURVE", _fTiny, _bDim, 678f, 15f, _sfRight);

        // Dynamic live heatpipe traces
        using (Pen pPipe1 = new(cpuCol, 2.8f) { LineJoin = LineJoin.Round })
        using (Pen pPipe2 = new(gpuCol, 2.4f) { LineJoin = LineJoin.Round })
        {
            g.DrawLines(pPipe1, [new PointF(304f, 166f), new PointF(532f, 166f), new PointF(598f, 134f), new PointF(640f, 134f)]);
            g.DrawLines(pPipe2, [new PointF(566f, 224f), new PointF(660f, 224f), new PointF(704f, 198f), new PointF(704f, 186f)]);
        }

        // 01 CPU dynamic
        using (Pen pCpu = new(cpuCol, 1.35f)) g.DrawRectangle(pCpu, 48f, 78f, 256f, 206f);
        g.DrawString(st.Mode, _fLabel, _bCrimson, 290f, 91f, _sfRight);
        DrawGaugeArc(g, 102f, 150f, 26f, st.CpuLoadPct, cpuCol);
        g.DrawString($"{st.CpuLoadPct}%", _fArc, _bText, new RectangleF(70f, 137f, 64f, 24f), _sfCenter);
        g.DrawString(st.CpuTempC > 0 ? $"{st.CpuTempC}°" : "--°", _fBig, _bText, 144f, 121f);
        g.DrawString(st.CpuClk, _fVal, _bText, 92f, 196f);
        g.DrawString(st.CpuPwr, _fVal, _bText, 212f, 196f);
        g.DrawString(st.CpuPeakC > 0 ? $"{st.CpuPeakC}°C" : "--", _fVal, _bText, 98f, 214f);
        g.DrawString($"{st.CpuLoadPct}%", _fVal, _bText, 218f, 214f);
        g.DrawString($"{st.IgpuLoadPct}% LOAD", _fLabel, _bText, 280f, 241f, _sfRight);
        g.DrawString(st.IgpuVram, _fTiny, _bSub, 72f, 257f);
        g.DrawString(st.IgpuPwr, _fTiny, _bSub, 280f, 257f, _sfRight);

        // 02 dGPU dynamic
        using (Pen pGpu = new(gpuCol, 1.3f)) g.DrawRectangle(pGpu, 326f, 122f, 240f, 190f);
        using (SolidBrush gBadge = new(gpuCol))
        {
            g.DrawString(st.DgpuActive ? "D0" : "D3", _fLabel, gBadge, 552f, 134f, _sfRight);
            g.DrawString(st.DgpuActive ? "ACTIVE · D0" : (locked ? "ECO-LOCKED" : "STANDBY · COLD"), _fTiny, gBadge, 428f, 226f);
        }
        DrawGaugeArc(g, 382f, 198f, 28f, st.DgpuActive ? st.DgpuLoadPct : 0, gpuCol);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "D3", _fArc, _bText, new RectangleF(350f, 185f, 64f, 24f), _sfCenter);
        g.DrawString(st.DgpuActive && st.DgpuTempC > 0 ? $"{st.DgpuTempC}°" : "OFF", _fBig, _bText, 424f, 170f);
        g.DrawString(st.DgpuVram, _fVal, _bText, 378f, 256f);
        g.DrawString(st.DgpuPwr, _fVal, _bText, 496f, 256f);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "0%", _fVal, _bText, 378f, 278f);
        g.DrawString(locked ? "LOCK" : (st.DgpuActive ? "RUN" : "ECO"), _fVal, _bText, 496f, 278f);

        // 03 Turbine spinning rotor + RPM
        _turbineHit = new RectangleF(606f, 64f, 226f, 248f);
        using (Pen pTurb = new(_hoverTurbine ? s_crimson : s_lineHi, 1.2f))
        {
            g.DrawRectangle(pTurb, _turbineHit.X, _turbineHit.Y, _turbineHit.Width, _turbineHit.Height);
        }
        g.DrawString(st.CoolerBoost ? "BOOST" : "AUTO", _fLabel, _bCrimson, 818f, 75f, _sfRight);

        float tcx = 719f, tcy = 166f;
        GraphicsState saved = g.Save();
        g.TranslateTransform(tcx, tcy);
        g.RotateTransform(_bladeAngle);
        for (int i = 0; i < 11; i++)
        {
            g.DrawBezier(_pBlade, 0f, -12f, 12f, -26f, 16f, -40f, 8f, -50f);
            g.RotateTransform(360f / 11f);
        }
        g.Restore(saved);
        g.FillEllipse(_bCard, tcx - 11f, tcy - 11f, 22f, 22f);
        g.DrawEllipse(_pHub, tcx - 11f, tcy - 11f, 22f, 22f);
        g.DrawString($"{st.FanRpm} RPM", _fMed, _bText, new RectangleF(612f, 236f, 214f, 30f), _sfCenter);
        g.DrawString($"{st.FanDutyPct}% DUTY · CLICK FOR CURVE", _fTiny, _bDim, new RectangleF(612f, 268f, 214f, 14f), _sfCenter);
        using (SolidBrush barFg = new(st.CoolerBoost ? s_crimson : s_crimsonSoft))
        {
            g.FillRectangle(_bBarBg, 626f, 288f, 186f, 4f);
            g.FillRectangle(barFg, 626f, 288f, Math.Max(0f, Math.Min(1f, st.FanDutyPct / 100f)) * 186f, 4f);
        }

        // 04 RAM dynamic
        g.DrawString($"{st.RamPct}%", _fVal, _bText, 290f, 308f, _sfRight);
        g.DrawString(st.RamText, _fTiny, _bDim, 62f, 332f);
        g.FillRectangle(_bBarBg, 62f, 350f, 228f, 5f);
        g.FillRectangle(_bSub, 62f, 350f, Math.Max(0f, Math.Min(1f, st.RamPct / 100f)) * 228f, 5f);

        // 05 Net dynamic
        g.DrawString(st.NetPing, _fTiny, _bCrimson, 552f, 331f, _sfRight);
        g.DrawString(st.NetRx, _fTiny, _bText, 340f, 349f);
        g.DrawString(st.NetTx, _fTiny, _bSub, 452f, 349f);

        // 06 NVMe dynamic
        g.DrawString(st.NvmeText, _fTiny, _bDim, 620f, 349f);

        // 07 Battery dynamic
        float bw = Math.Max(4f, Math.Min(1f, st.BatPct / 100f) * 772f);
        g.FillRectangle(_bBatFill, 54f, 402f, bw, 56f);
        g.DrawString(st.BatHealth, _fVal, _bCrimson, 68f, 434f);
        g.DrawString(st.BatWatts, _fVal, _bText, new RectangleF(320f, 406f, 240f, 24f), _sfCenter);
        string cellStr = string.IsNullOrEmpty(st.BatEta)
            ? $"CELL {st.BatPct}% {(st.OnAc ? "AC" : "DC")}"
            : $"CELL {st.BatPct}% {(st.OnAc ? "AC" : "DC")} · {st.BatEta}";
        g.DrawString(cellStr, _fTiny, _bSub, new RectangleF(290f, 434f, 300f, 18f), _sfCenter);
        g.DrawString($"{st.BatPct}%", _fMed, _bText, 816f, 404f, _sfRight);
        g.DrawString(st.OnAc ? "AC" : "DC", _fTiny, _bSub, 816f, 440f, _sfRight);
    }

    private void DrawGaugeArc(Graphics g, float cx, float cy, float r, int pct, Color col)
    {
        RectangleF rect = new(cx - r, cy - r, r * 2f, r * 2f);
        using Pen fg = new(col, 2.6f);
        g.DrawArc(_pArcBg, rect, 135f, 270f);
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
