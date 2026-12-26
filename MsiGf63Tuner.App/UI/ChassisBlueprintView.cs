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
/// Spacious, zero-WebView, single-HWND native GDI+ hardware overview deck for the
/// MSI Thin GF63 12HW-004IN (MS-16R7). Caches the static layout bitmap and all
/// GDI+ objects for zero per-frame allocations and 0 handle leaks at 14 FPS.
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
        public string BatHealth { get; set; } = "--";
        public string BatCapacity { get; set; } = "51.3 Wh · 3-CELL";
    }

    // Virtual layout constants (fills 928x660 cleanly with generous padding & gutters)
    private const float VW = 900f;
    private const float VH = 588f;

    private static readonly Color s_bg = Color.FromArgb(0x07, 0x08, 0x0A);
    private static readonly Color s_chassis = Color.FromArgb(0x09, 0x0B, 0x0E);
    private static readonly Color s_card = Color.FromArgb(0x0D, 0x10, 0x16);
    private static readonly Color s_crimson = Color.FromArgb(0xFF, 0x00, 0x3C);
    private static readonly Color s_crimsonSoft = Color.FromArgb(0xFF, 0x26, 0x58);
    private static readonly Color s_coolBlue = Color.FromArgb(0x38, 0xB6, 0xFF);
    private static readonly Color s_warmOrange = Color.FromArgb(0xFF, 0x8C, 0x2A);
    private static readonly Color s_amber = Color.FromArgb(0xEA, 0xB3, 0x08);
    private static readonly Color s_slate = Color.FromArgb(0x88, 0x92, 0xA4);
    private static readonly Color s_dim = Color.FromArgb(0x5E, 0x66, 0x76);
    private static readonly Color s_text = Color.FromArgb(0xEE, 0xF1, 0xF6);
    private static readonly Color s_sub = Color.FromArgb(0x9C, 0xA4, 0xB4);
    private static readonly Color s_line = Color.FromArgb(18, 255, 255, 255);
    private static readonly Color s_lineHi = Color.FromArgb(34, 255, 255, 255);

    private BlueprintState _state = new();
    private float _bladeAngle;
    private readonly RectangleF _turbineHit = new(604f, 80f, 252f, 280f);
    private readonly RectangleF _dgpuBtnHit = new(690f, 10f, 186f, 28f);
    private float _lastScale = 1f, _lastOx, _lastOy;
    private bool _hoverTurbine, _hoverDgpuBtn;

    // Static CAD layer cache (rebuilt only on resize)
    private Bitmap _staticCache;
    private int _cacheW = -1, _cacheH = -1;
    private readonly GraphicsPath _dgpuBtnPath;

    // Cached GDI+ resources (zero per-frame heap/handle churn)
    private readonly Font _fTitle = new("Segoe UI", 10.0f, FontStyle.Bold);
    private readonly Font _fSec = new("Consolas", 8.8f, FontStyle.Bold);
    private readonly Font _fTiny = new("Consolas", 7.3f, FontStyle.Regular);
    private readonly Font _fLabel = new("Consolas", 8.0f, FontStyle.Regular);
    private readonly Font _fVal = new("Consolas", 10.4f, FontStyle.Bold);
    private readonly Font _fValLg = new("Consolas", 13.0f, FontStyle.Bold);
    private readonly Font _fHero = new("Consolas", 31f, FontStyle.Bold);
    private readonly Font _fRpm = new("Consolas", 19.5f, FontStyle.Bold);
    private readonly Font _fArc = new("Consolas", 9.6f, FontStyle.Bold);

    private readonly SolidBrush _bText = new(s_text);
    private readonly SolidBrush _bSub = new(s_sub);
    private readonly SolidBrush _bDim = new(s_dim);
    private readonly SolidBrush _bCrimson = new(s_crimsonSoft);
    private readonly SolidBrush _bAmber = new(s_amber);
    private readonly SolidBrush _bCard = new(s_card);
    private readonly SolidBrush _bChassis = new(s_chassis);
    private readonly SolidBrush _bBarBg = new(Color.FromArgb(20, 255, 255, 255));
    private readonly SolidBrush _bBtnIdle = new(Color.FromArgb(0x13, 0x16, 0x1E));
    private readonly SolidBrush _bBtnLocked = new(Color.FromArgb(0x20, 0x0B, 0x13));
    private readonly SolidBrush _bBtnHover = new(Color.FromArgb(0x2E, 0x10, 0x1B));
    private readonly SolidBrush _bBadgeBg = new(Color.FromArgb(20, 255, 255, 255));
    private readonly SolidBrush _bDyn = new(s_text);

    private readonly Pen _pLine = new(s_line, 1f);
    private readonly Pen _pLineHi = new(s_lineHi, 1f);
    private readonly Pen _pTick = new(Color.FromArgb(62, 255, 255, 255), 1f);
    private readonly Pen _pBlade = new(Color.FromArgb(205, 0xFF, 0x26, 0x58), 1.45f);
    private readonly Pen _pHub = new(s_crimson, 1.5f);
    private readonly Pen _pShroud = new(Color.FromArgb(46, 255, 255, 255), 1.2f);
    private readonly Pen _pArcBg = new(Color.FromArgb(24, 255, 255, 255), 3.4f);
    private readonly Pen _pDyn = new(s_crimson, 1.25f);
    private readonly Pen _pPipe = new(s_crimson, 2.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

    private readonly StringFormat _sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _sfLeft = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _sfRight = new() { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _sfMidRight = new() { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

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
        _dgpuBtnPath = RoundRect(_dgpuBtnHit, 5f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _staticCache?.Dispose(); _staticCache = null;
            _dgpuBtnPath?.Dispose();
            _fTitle.Dispose(); _fSec.Dispose(); _fTiny.Dispose(); _fLabel.Dispose();
            _fVal.Dispose(); _fValLg.Dispose(); _fHero.Dispose(); _fRpm.Dispose(); _fArc.Dispose();
            _bText.Dispose(); _bSub.Dispose(); _bDim.Dispose(); _bCrimson.Dispose(); _bAmber.Dispose();
            _bCard.Dispose(); _bChassis.Dispose(); _bBarBg.Dispose();
            _bBtnIdle.Dispose(); _bBtnLocked.Dispose(); _bBtnHover.Dispose(); _bBadgeBg.Dispose();
            _bDyn.Dispose();
            _pLine.Dispose(); _pLineHi.Dispose(); _pTick.Dispose(); _pBlade.Dispose();
            _pHub.Dispose(); _pShroud.Dispose(); _pArcBg.Dispose(); _pDyn.Dispose(); _pPipe.Dispose();
            _sfCenter.Dispose(); _sfLeft.Dispose(); _sfRight.Dispose(); _sfMidRight.Dispose();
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

        // Whisper-quiet dot grid across obsidian background
        using (SolidBrush dot = new(Color.FromArgb(14, 255, 255, 255)))
        {
            for (int x = 16; x < _cacheW; x += 28)
            {
                for (int y = 16; y < _cacheH; y += 28)
                {
                    g.FillRectangle(dot, x, y, 1, 1);
                }
            }
        }

        const float pad = 12f;
        float scale = Math.Min(Math.Max(0.2f, (_cacheW - (pad * 2f)) / VW), Math.Max(0.2f, (_cacheH - (pad * 2f)) / VH));
        _lastScale = scale;
        _lastOx = (_cacheW - (VW * scale)) / 2f;
        _lastOy = (_cacheH - (VH * scale)) / 2f;

        g.TranslateTransform(_lastOx, _lastOy);
        g.ScaleTransform(scale, scale);

        // Clean header strip
        g.FillRectangle(_bCrimson, 24f, 19f, 6f, 6f);
        g.DrawString("MS-16R7", _fTitle, _bText, 37f, 12f);
        g.DrawString("·  SYSTEM TELEMETRY  ·  THIN GF63 12HW", _fLabel, _bDim, 108f, 16f);

        // Subtle outer chassis enclosure (no noisy inner dashed box)
        using (GraphicsPath ch = RoundRect(new RectangleF(24f, 50f, 852f, 524f), 12f))
        {
            g.FillPath(_bChassis, ch);
            g.DrawPath(_pLineHi, ch);
        }
        DrawCornerTicks(g, 24f, 50f, 876f, 574f, 9f);

        // --- Row 1: 3 spacious hero cards (y=80..360, h=280, 20px gutters) ---
        DrawCardShell(g, 44f, 80f, 270f, 280f);
        g.DrawString("01 · CPU", _fSec, _bText, 64f, 96f);
        g.DrawLine(_pLine, 62f, 122f, 296f, 122f);
        g.DrawString("LOAD", _fTiny, _bDim, new RectangleF(64f, 202f, 66f, 14f), _sfCenter);
        g.DrawString("i5-12500H · 12C / 16T", _fTiny, _bSub, 148f, 190f);
        g.DrawString("CLOCK", _fTiny, _bDim, 64f, 228f);
        g.DrawString("POWER", _fTiny, _bDim, 186f, 228f);
        g.DrawString("PEAK", _fTiny, _bDim, 64f, 266f);
        g.DrawString("LOAD", _fTiny, _bDim, 186f, 266f);
        g.DrawLine(_pLine, 62f, 304f, 296f, 304f);
        g.DrawString("iGPU · IRIS Xe", _fLabel, _bCrimson, 64f, 316f);

        DrawCardShell(g, 334f, 80f, 250f, 280f);
        g.DrawString("02 · dGPU", _fSec, _bText, 354f, 96f);
        g.DrawLine(_pLine, 352f, 122f, 566f, 122f);
        g.DrawString("STATE", _fTiny, _bDim, new RectangleF(352f, 202f, 66f, 14f), _sfCenter);
        g.DrawString("ARC A370M · 4 GB", _fTiny, _bSub, 434f, 190f);
        g.DrawString("VRAM", _fTiny, _bDim, 354f, 228f);
        g.DrawString("POWER", _fTiny, _bDim, 472f, 228f);
        g.DrawString("LOAD", _fTiny, _bDim, 354f, 266f);
        g.DrawString("LINK", _fTiny, _bDim, 472f, 266f);
        g.DrawLine(_pLine, 352f, 304f, 566f, 304f);

        DrawCardShell(g, 604f, 80f, 252f, 280f);
        g.DrawString("03 · TURBINE", _fSec, _bText, 624f, 96f);
        g.DrawLine(_pLine, 622f, 122f, 838f, 122f);
        g.FillEllipse(_bChassis, 672f, 138f, 116f, 116f);
        g.DrawEllipse(_pShroud, 672f, 138f, 116f, 116f);
        g.DrawString("CURVE →", _fTiny, _bDim, 836f, 314f, _sfRight);

        // --- Row 2: 3 balanced secondary tiles (y=382..474, h=92) ---
        DrawCardShell(g, 44f, 382f, 270f, 92f);
        g.DrawString("04 · MEMORY", _fSec, _bSub, 64f, 398f);
        g.DrawString("DDR4-3200 DUAL", _fTiny, _bDim, 64f, 420f);

        DrawCardShell(g, 334f, 382f, 250f, 92f);
        g.DrawString("05 · NETWORK", _fSec, _bSub, 354f, 398f);
        g.DrawString("WI-FI 6 AX201", _fTiny, _bDim, 354f, 420f);

        DrawCardShell(g, 604f, 382f, 252f, 92f);
        g.DrawString("06 · STORAGE", _fSec, _bSub, 624f, 398f);
        g.DrawString("PCIe 3.0", _fTiny, _bDim, 836f, 400f, _sfRight);
        g.DrawString("NVMe PC SN540 · 512 GB", _fTiny, _bDim, 624f, 420f);

        // --- Row 3: Sleek battery strip (y=496..556, h=60) ---
        DrawCardShell(g, 44f, 496f, 812f, 60f);
        g.DrawString("07 · BATTERY", _fSec, _bSub, 64f, 505f);
        g.DrawString("HEALTH", _fTiny, _bDim, 268f, 505f);
        g.DrawString("CAPACITY", _fTiny, _bDim, 354f, 505f);
        g.DrawString("POWER", _fTiny, _bDim, 520f, 505f);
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
        // Unified temp color ramp: Cool Blue (<50) → Nominal White (50-69) → Warm Orange (70-84) → Hot Red (>=85)
        Color cpuCol = st.CpuTempC <= 0 ? s_sub
            : st.CpuTempC < 50 ? s_coolBlue
            : st.CpuTempC < 70 ? s_text
            : st.CpuTempC < 85 ? s_warmOrange
            : s_crimson;
        Color gpuCol = st.DgpuActive ? s_amber : s_slate;
        bool locked = st.EcoLocked;

        // Top-right clickable LOCK / UNLOCK dGPU button
        _pDyn.Color = locked ? s_crimson : s_amber;
        _pDyn.Width = 1.2f;
        SolidBrush bg = _hoverDgpuBtn ? _bBtnHover : (locked ? _bBtnLocked : _bBtnIdle);
        g.FillPath(bg, _dgpuBtnPath);
        g.DrawPath(_pDyn, _dgpuBtnPath);
        g.DrawString(locked ? "UNLOCK dGPU · D3" : "LOCK dGPU · ECO", _fTiny, locked ? _bText : _bAmber, _dgpuBtnHit, _sfCenter);

        // Parallel non-crossing thermal routing traces in the open gutter above Row 1
        _pPipe.Width = 2.4f;
        _pPipe.Color = cpuCol;
        g.DrawLines(_pPipe, [new PointF(179f, 80f), new PointF(179f, 63f), new PointF(712f, 63f), new PointF(712f, 80f)]);
        _pPipe.Width = 1.8f;
        _pPipe.Color = gpuCol;
        g.DrawLines(_pPipe, [new PointF(459f, 80f), new PointF(459f, 71f), new PointF(676f, 71f), new PointF(676f, 80f)]);

        // === 01 · CPU + iGPU ===
        DrawTopAccent(g, 44f, 80f, 270f, cpuCol);
        DrawPill(g, 296f, 94f, st.Mode, s_crimsonSoft);
        DrawGaugeArc(g, 97f, 168f, 32f, st.CpuLoadPct, cpuCol);
        g.DrawString($"{st.CpuLoadPct}%", _fArc, _bText, new RectangleF(65f, 155f, 64f, 26f), _sfCenter);
        _bDyn.Color = cpuCol;
        g.DrawString(st.CpuTempC > 0 ? $"{st.CpuTempC}°" : "--°", _fHero, _bDyn, 144f, 138f);
        g.DrawString(st.CpuClk, _fVal, _bText, new RectangleF(64f, 241f, 114f, 20f), _sfLeft);
        g.DrawString(st.CpuPwr, _fVal, _bText, new RectangleF(186f, 241f, 110f, 20f), _sfLeft);
        g.DrawString(st.CpuPeakC > 0 ? $"{st.CpuPeakC}°C" : "--", _fVal, _bText, new RectangleF(64f, 279f, 114f, 20f), _sfLeft);
        g.DrawString($"{st.CpuLoadPct}%", _fVal, _bText, new RectangleF(186f, 279f, 110f, 20f), _sfLeft);
        // Integrated iGPU footer row (clean single line — no inner box)
        g.DrawString(st.IgpuVram, _fTiny, _bDim, new RectangleF(64f, 333f, 130f, 16f), _sfLeft);
        g.DrawString($"{st.IgpuLoadPct}% LOAD", _fVal, _bText, new RectangleF(194f, 314f, 102f, 20f), _sfRight);
        g.DrawString(st.IgpuPwr, _fTiny, _bSub, new RectangleF(204f, 333f, 92f, 16f), _sfRight);

        // === 02 · dGPU ===
        DrawTopAccent(g, 334f, 80f, 250f, gpuCol);
        DrawPill(g, 566f, 94f, st.DgpuActive ? "D0 ON" : "D3 COLD", gpuCol);
        DrawGaugeArc(g, 385f, 168f, 32f, st.DgpuActive ? st.DgpuLoadPct : 0, gpuCol);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "D3", _fArc, _bText, new RectangleF(353f, 155f, 64f, 26f), _sfCenter);
        _bDyn.Color = st.DgpuActive ? s_amber : s_slate;
        g.DrawString(st.DgpuActive && st.DgpuTempC > 0 ? $"{st.DgpuTempC}°" : "OFF", _fHero, _bDyn, 430f, 138f);
        g.DrawString(st.DgpuVram, _fVal, _bText, new RectangleF(354f, 241f, 110f, 20f), _sfLeft);
        g.DrawString(st.DgpuPwr, _fVal, _bText, new RectangleF(472f, 241f, 96f, 20f), _sfLeft);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "0%", _fVal, _bText, new RectangleF(354f, 279f, 110f, 20f), _sfLeft);
        g.DrawString(locked ? "LOCKED" : (st.DgpuActive ? "ACTIVE" : "ECO"), _fVal, _bDyn, new RectangleF(472f, 279f, 96f, 20f), _sfLeft);
        string gpuFoot = st.DgpuActive ? "MUX-LESS · DIRECT RENDER ACTIVE" : (locked ? "MUX-LESS · D3 ECO LOCKED" : "MUX-LESS · STANDBY READY");
        g.DrawString(gpuFoot, _fTiny, _bDyn, new RectangleF(354f, 323f, 214f, 16f), _sfLeft);

        // === 03 · TURBINE (clickable → 02 THERMAL) ===
        Color turbCol = _hoverTurbine || st.CoolerBoost ? s_crimson : s_crimsonSoft;
        DrawTopAccent(g, 604f, 80f, 252f, turbCol);
        if (_hoverTurbine)
        {
            _pDyn.Color = Color.FromArgb(140, s_crimson);
            _pDyn.Width = 1.2f;
            using GraphicsPath tp = RoundRect(_turbineHit, 8f);
            g.DrawPath(_pDyn, tp);
        }
        DrawPill(g, 838f, 94f, st.CoolerBoost ? "BOOST" : "AUTO", turbCol);

        const float tcx = 730f, tcy = 196f;
        GraphicsState saved = g.Save();
        g.TranslateTransform(tcx, tcy);
        g.RotateTransform(_bladeAngle);
        for (int i = 0; i < 11; i++)
        {
            g.DrawBezier(_pBlade, 0f, -12f, 12f, -26f, 16f, -40f, 7f, -48f);
            g.RotateTransform(360f / 11f);
        }
        g.Restore(saved);
        g.FillEllipse(_bCard, tcx - 11f, tcy - 11f, 22f, 22f);
        g.DrawEllipse(_pHub, tcx - 11f, tcy - 11f, 22f, 22f);

        g.DrawString($"{st.FanRpm} RPM", _fRpm, _bText, new RectangleF(614f, 268f, 232f, 32f), _sfCenter);
        g.DrawString($"{st.FanDutyPct}% DUTY", _fTiny, _bSub, 624f, 314f);
        DrawBar(g, 624f, 333f, 212f, 5f, st.FanDutyPct / 100f, turbCol);

        // === 04 · MEMORY ===
        g.DrawString($"{st.RamPct}%", _fValLg, _bText, new RectangleF(200f, 394f, 94f, 22f), _sfRight);
        g.DrawString(st.RamText, _fLabel, _bText, new RectangleF(64f, 434f, 230f, 18f), _sfLeft);
        DrawBar(g, 64f, 456f, 230f, 4f, st.RamPct / 100f, s_slate);

        // === 05 · NETWORK (bounded RX/TX halves — zero collision even at 4-digit KB/s) ===
        g.DrawString(st.NetPing, _fVal, _bCrimson, new RectangleF(476f, 397f, 90f, 20f), _sfRight);
        g.DrawString(st.NetRx, _fLabel, _bText, new RectangleF(354f, 444f, 105f, 18f), _sfLeft);
        g.DrawString(st.NetTx, _fLabel, _bSub, new RectangleF(461f, 444f, 105f, 18f), _sfRight);

        // === 06 · STORAGE ===
        g.DrawString(st.NvmeText, _fLabel, _bText, new RectangleF(624f, 444f, 212f, 18f), _sfLeft);

        // === 07 · BATTERY STRIP (4 bounded non-overlapping columns + sleek bottom bar) ===
        string modeTag = st.OnAc ? "AC" : "ON BATT";
        string shortHealth = st.BatHealth ?? "--";
        int pIdx = shortHealth.IndexOf('(');
        if (pIdx > 0) shortHealth = shortHealth.Substring(0, pIdx).Trim();
        shortHealth = shortHealth.Replace("Health: ", "");
        if (string.IsNullOrEmpty(shortHealth)) shortHealth = "--";

        g.DrawString(st.OnAc ? "CHARGING / AC" : "DISCHARGING", _fTiny, _bDim, new RectangleF(64f, 523f, 186f, 16f), _sfLeft);
        g.DrawString(shortHealth, _fVal, _bText, new RectangleF(268f, 519f, 78f, 20f), _sfLeft);
        g.DrawString(st.BatCapacity ?? "51.3 Wh · 3-CELL", _fTiny, _bSub, new RectangleF(354f, 521f, 158f, 18f), _sfLeft);
        string pwrTxt = string.IsNullOrEmpty(st.BatEta) ? st.BatWatts : $"{st.BatWatts} · {st.BatEta}";
        g.DrawString(pwrTxt, _fVal, _bText, new RectangleF(520f, 519f, 232f, 20f), _sfLeft);
        g.DrawString($"{st.BatPct}%", _fRpm, _bText, new RectangleF(752f, 505f, 84f, 28f), _sfRight);
        g.DrawString(modeTag, _fTiny, st.OnAc ? _bCrimson : _bSub, new RectangleF(752f, 532f, 84f, 14f), _sfRight);
        Color batCol = st.BatPct <= 20 ? s_crimson : (st.OnAc ? s_crimsonSoft : s_coolBlue);
        DrawBar(g, 64f, 545f, 772f, 3.5f, st.BatPct / 100f, batCol);
    }

    private void DrawCardShell(Graphics g, float x, float y, float w, float h)
    {
        using GraphicsPath p = RoundRect(new RectangleF(x, y, w, h), 8f);
        g.FillPath(_bCard, p);
        g.DrawPath(_pLineHi, p);
    }

    private void DrawTopAccent(Graphics g, float x, float y, float w, Color col)
    {
        _bDyn.Color = col;
        g.FillRectangle(_bDyn, x + 20f, y, w - 40f, 2f);
    }

    private void DrawPill(Graphics g, float rightX, float topY, string text, Color col)
    {
        float tw = Math.Max(46f, g.MeasureString(text, _fTiny).Width + 14f);
        RectangleF r = new(rightX - tw, topY, tw, 18f);
        using GraphicsPath p = RoundRect(r, 4f);
        g.FillPath(_bBadgeBg, p);
        _bDyn.Color = col;
        g.DrawString(text, _fTiny, _bDyn, r, _sfCenter);
    }

    private void DrawBar(Graphics g, float x, float y, float w, float h, float frac, Color col)
    {
        float clamped = Math.Max(0f, Math.Min(1f, frac));
        g.FillRectangle(_bBarBg, x, y, w, h);
        if (clamped > 0.005f)
        {
            _bDyn.Color = col;
            g.FillRectangle(_bDyn, x, y, Math.Max(h, w * clamped), h);
        }
    }

    private void DrawGaugeArc(Graphics g, float cx, float cy, float r, int pct, Color col)
    {
        RectangleF rect = new(cx - r, cy - r, r * 2f, r * 2f);
        _pDyn.Color = col;
        _pDyn.Width = 3.4f;
        _pDyn.StartCap = LineCap.Round;
        _pDyn.EndCap = LineCap.Round;
        g.DrawArc(_pArcBg, rect, 135f, 270f);
        float sweep = Math.Max(0f, Math.Min(100f, pct)) / 100f * 270f;
        if (sweep > 0.5f) g.DrawArc(_pDyn, rect, 135f, sweep);
        _pDyn.StartCap = LineCap.Flat;
        _pDyn.EndCap = LineCap.Flat;
    }

    private static void DrawCornerTicks(Graphics g, float l, float t, float r, float b, float arm)
    {
        using Pen p = new(Color.FromArgb(62, 255, 255, 255), 1f);
        g.DrawLine(p, l, t + arm, l, t); g.DrawLine(p, l, t, l + arm, t);
        g.DrawLine(p, r - arm, t, r, t); g.DrawLine(p, r, t, r, t + arm);
        g.DrawLine(p, l, b - arm, l, b); g.DrawLine(p, l, b, l + arm, b);
        g.DrawLine(p, r - arm, b, r, b); g.DrawLine(p, r, b, r, b - arm);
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
