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

namespace MsiGf63Tuner.App;

/// <summary>
/// Flagship pure-native GDI+ single-HWND hardware telemetry deck for the
/// MSI Thin GF63 12HW-004IN (MS-16R7). Features anodized-obsidian card sheen,
/// precision chronograph turbine bezel, live non-crossing thermal pulse traces,
/// embedded CPU load sparkline, segmented LED meters, and zero-leak resource caching.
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

    private const float VW = 900f;
    private const float VH = 588f;
    private const int SparkCap = 24;

    private static readonly Color s_bg = Color.FromArgb(0x06, 0x07, 0x09);
    private static readonly Color s_chassisTop = Color.FromArgb(0x0A, 0x0C, 0x10);
    private static readonly Color s_chassisBot = Color.FromArgb(0x08, 0x09, 0x0C);
    private static readonly Color s_cardTop = Color.FromArgb(0x11, 0x15, 0x1D);
    private static readonly Color s_cardBot = Color.FromArgb(0x0C, 0x0F, 0x15);
    private static readonly Color s_crimson = Color.FromArgb(0xFF, 0x00, 0x3C);
    private static readonly Color s_crimsonSoft = Color.FromArgb(0xFF, 0x26, 0x58);
    private static readonly Color s_coolBlue = Color.FromArgb(0x38, 0xB6, 0xFF);
    private static readonly Color s_warmOrange = Color.FromArgb(0xFF, 0x8C, 0x2A);
    private static readonly Color s_amber = Color.FromArgb(0xF5, 0xB8, 0x14);
    private static readonly Color s_slate = Color.FromArgb(0x88, 0x93, 0xA6);
    private static readonly Color s_dim = Color.FromArgb(0x5E, 0x67, 0x78);
    private static readonly Color s_text = Color.FromArgb(0xF0, 0xF3, 0xF8);
    private static readonly Color s_sub = Color.FromArgb(0x9E, 0xA7, 0xB8);
    private static readonly Color s_line = Color.FromArgb(18, 255, 255, 255);
    private static readonly Color s_lineHi = Color.FromArgb(32, 255, 255, 255);
    private static readonly Color s_specTop = Color.FromArgb(24, 255, 255, 255);

    private BlueprintState _state = new();
    private float _bladeAngle;
    private float _pulseT;
    private readonly RectangleF _turbineHit = new(604f, 80f, 252f, 280f);
    private readonly RectangleF _dgpuBtnHit = new(686f, 9f, 190f, 30f);
    private float _lastScale = 1f, _lastOx, _lastOy;
    private bool _hoverTurbine, _hoverDgpuBtn;

    // Tiny zero-alloc CPU load history ring buffer for embedded sparkline
    private readonly float[] _cpuHist = new float[SparkCap];
    private int _cpuHistIdx;
    private int _cpuHistCount;
    private PointF[] _sparkPts = Array.Empty<PointF>();
    private PointF[] _sparkPoly = Array.Empty<PointF>();
    private static readonly PointF[] s_cpuPipePts = [new PointF(179f, 80f), new PointF(179f, 63f), new PointF(712f, 63f), new PointF(712f, 80f)];
    private static readonly PointF[] s_gpuPipePts = [new PointF(459f, 80f), new PointF(459f, 71f), new PointF(676f, 71f), new PointF(676f, 80f)];

    // Static CAD layer cache (rebuilt only on resize)
    private Bitmap _staticCache;
    private int _cacheW = -1, _cacheH = -1;
    private readonly GraphicsPath _dgpuBtnPath;
    private readonly GraphicsPath _turbineHoverPath;

    // Cached typography (Sans for titles/hero numbers + Mono for precision values)
    private readonly Font _fTitle = new("Segoe UI", 10.5f, FontStyle.Bold);
    private readonly Font _fCardTitle = new("Segoe UI", 8.8f, FontStyle.Bold);
    private readonly Font _fIdx = new("Consolas", 8.2f, FontStyle.Bold);
    private readonly Font _fTiny = new("Consolas", 7.1f, FontStyle.Regular);
    private readonly Font _fLabel = new("Consolas", 7.9f, FontStyle.Regular);
    private readonly Font _fVal = new("Consolas", 10.2f, FontStyle.Bold);
    private readonly Font _fValLg = new("Segoe UI", 12.0f, FontStyle.Bold);
    private readonly Font _fHero = new("Segoe UI", 31.0f, FontStyle.Bold);
    private readonly Font _fHeroUnit = new("Segoe UI", 11.5f, FontStyle.Bold);
    private readonly Font _fRpm = new("Segoe UI", 21.0f, FontStyle.Bold);
    private readonly Font _fRpmUnit = new("Consolas", 8.6f, FontStyle.Bold);
    private readonly Font _fBatHero = new("Segoe UI", 16.5f, FontStyle.Bold);
    private readonly Font _fArc = new("Consolas", 9.6f, FontStyle.Bold);

    private readonly SolidBrush _bText = new(s_text);
    private readonly SolidBrush _bSub = new(s_sub);
    private readonly SolidBrush _bDim = new(s_dim);
    private readonly SolidBrush _bCrimson = new(s_crimsonSoft);
    private readonly SolidBrush _bAmber = new(s_amber);
    private readonly SolidBrush _bWell = new(Color.FromArgb(0x09, 0x0B, 0x0F));
    private readonly SolidBrush _bBarBg = new(Color.FromArgb(20, 255, 255, 255));
    private readonly SolidBrush _bIgpuTint = new(Color.FromArgb(16, 0xFF, 0x00, 0x3C));
    private readonly SolidBrush _bBtnIdle = new(Color.FromArgb(0x13, 0x17, 0x20));
    private readonly SolidBrush _bBtnLocked = new(Color.FromArgb(0x22, 0x0B, 0x13));
    private readonly SolidBrush _bBtnHover = new(Color.FromArgb(0x30, 0x11, 0x1D));
    private readonly SolidBrush _bBadgeBg = new(Color.FromArgb(22, 255, 255, 255));
    private readonly SolidBrush _bSparkFill = new(Color.FromArgb(24, 0xFF, 0x26, 0x58));
    private readonly SolidBrush _bDyn = new(s_text);

    private readonly Pen _pLine = new(s_line, 1f);
    private readonly Pen _pLineHi = new(s_lineHi, 1f);
    private readonly Pen _pSpec = new(s_specTop, 1f);
    private readonly Pen _pBlade = new(Color.FromArgb(215, 0xFF, 0x26, 0x58), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    private readonly Pen _pBladeHi = new(Color.FromArgb(130, 0xFF, 0x80, 0x9C), 0.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    private readonly Pen _pHub = new(s_crimson, 1.5f);
    private readonly Pen _pArcBg = new(Color.FromArgb(26, 255, 255, 255), 3.8f);
    private readonly Pen _pDyn = new(s_crimson, 1.25f);
    private readonly Pen _pPipe = new(s_crimson, 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
    private readonly Pen _pSpark = new(Color.FromArgb(190, 0xFF, 0x26, 0x58), 1.3f) { LineJoin = LineJoin.Round };

    private readonly StringFormat _sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _sfLeft = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _sfRight = new() { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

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
        _dgpuBtnPath = RoundRect(_dgpuBtnHit, 6f);
        _turbineHoverPath = RoundRect(_turbineHit, 9f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _staticCache?.Dispose(); _staticCache = null;
            _dgpuBtnPath?.Dispose();
            _turbineHoverPath?.Dispose();
            _fTitle.Dispose(); _fCardTitle.Dispose(); _fIdx.Dispose(); _fTiny.Dispose();
            _fLabel.Dispose(); _fVal.Dispose(); _fValLg.Dispose(); _fHero.Dispose();
            _fHeroUnit.Dispose(); _fRpm.Dispose(); _fRpmUnit.Dispose(); _fBatHero.Dispose(); _fArc.Dispose();
            _bText.Dispose(); _bSub.Dispose(); _bDim.Dispose(); _bCrimson.Dispose(); _bAmber.Dispose();
            _bWell.Dispose(); _bBarBg.Dispose(); _bIgpuTint.Dispose();
            _bBtnIdle.Dispose(); _bBtnLocked.Dispose(); _bBtnHover.Dispose(); _bBadgeBg.Dispose();
            _bSparkFill.Dispose(); _bDyn.Dispose();
            _pLine.Dispose(); _pLineHi.Dispose(); _pSpec.Dispose();
            _pBlade.Dispose(); _pBladeHi.Dispose(); _pHub.Dispose();
            _pArcBg.Dispose(); _pDyn.Dispose(); _pPipe.Dispose(); _pSpark.Dispose();
            _sfCenter.Dispose(); _sfLeft.Dispose(); _sfRight.Dispose();
        }
        base.Dispose(disposing);
    }

    public void UpdateState(BlueprintState state)
    {
        if (state == null) return;
        _state = state;

        // Push CPU load into tiny ring buffer for live sparkline
        _cpuHist[_cpuHistIdx] = Math.Max(0f, Math.Min(100f, state.CpuLoadPct));
        _cpuHistIdx = (_cpuHistIdx + 1) % SparkCap;
        if (_cpuHistCount < SparkCap) _cpuHistCount++;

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
        float pulseSpeed = rpm > 200 ? Math.Min(1.2f, 0.25f + (rpm / 6500f)) : 0.22f;
        _pulseT = (_pulseT + (dtSeconds * pulseSpeed)) % 1f;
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

        // Ambient top-left obsidian vignette dot-grid
        using (SolidBrush dot = new(Color.FromArgb(14, 255, 255, 255)))
        {
            for (int x = 14; x < _cacheW; x += 26)
            {
                for (int y = 14; y < _cacheH; y += 26)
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

        // Minimalist flagship header (dynamically spaced — zero overlap at any DPI/font)
        g.FillRectangle(_bCrimson, 24f, 18f, 3f, 14f);
        g.DrawString("MS-16R7", _fTitle, _bText, 35f, 12f);
        float titleEnd = 35f + g.MeasureString("MS-16R7", _fTitle).Width + 14f;
        g.DrawString("LIVE HARDWARE TELEMETRY  ·  THIN GF63 12HW", _fTiny, _bSub, titleEnd, 18f);

        // Subtle anodized chassis enclosure
        RectangleF chRect = new(24f, 49f, 852f, 525f);
        using (GraphicsPath ch = RoundRect(chRect, 12f))
        using (LinearGradientBrush chBg = new(chRect, s_chassisTop, s_chassisBot, LinearGradientMode.Vertical))
        {
            g.FillPath(chBg, ch);
            g.DrawPath(_pLineHi, ch);
        }
        DrawCornerTicks(g, 24f, 49f, 876f, 574f, 9f);

        // === ROW 1: 3 Anodized Hero Cards (y=80..360, h=280, 20px gutters) ===
        // 01 · CPU + iGPU
        DrawCardShell(g, 44f, 80f, 270f, 280f);
        DrawCardHeader(g, 64f, 95f, "01", "PROCESSOR");
        g.DrawLine(_pLine, 62f, 122f, 296f, 122f);
        g.DrawString("LOAD", _fTiny, _bDim, new RectangleF(65f, 204f, 64f, 13f), _sfCenter);
        g.DrawString("i5-12500H · 12C / 16T", _fTiny, _bSub, 146f, 188f);
        g.DrawString("CLOCK", _fTiny, _bDim, 64f, 224f);
        g.DrawString("POWER", _fTiny, _bDim, 186f, 224f);
        g.DrawString("PEAK", _fTiny, _bDim, 64f, 261f);
        g.DrawString("LOAD", _fTiny, _bDim, 186f, 261f);
        // Subtle tinted iGPU silicon footer strip (left crimson bar, zero full box border)
        g.FillRectangle(_bIgpuTint, 62f, 304f, 234f, 40f);
        g.FillRectangle(_bCrimson, 62f, 304f, 2.5f, 40f);
        g.DrawString("iGPU · IRIS Xe", _fCardTitle, _bCrimson, 73f, 309f);

        // 02 · dGPU
        DrawCardShell(g, 334f, 80f, 250f, 280f);
        DrawCardHeader(g, 354f, 95f, "02", "GRAPHICS");
        g.DrawLine(_pLine, 352f, 122f, 566f, 122f);
        g.DrawString("STATE", _fTiny, _bDim, new RectangleF(353f, 204f, 64f, 13f), _sfCenter);
        g.DrawString("ARC A370M · 4 GB", _fTiny, _bSub, new RectangleF(432f, 188f, 136f, 16f), _sfLeft);
        g.DrawString("VRAM", _fTiny, _bDim, 354f, 224f);
        g.DrawString("POWER", _fTiny, _bDim, 472f, 224f);
        g.DrawString("LOAD", _fTiny, _bDim, 354f, 261f);
        g.DrawString("LINK", _fTiny, _bDim, 472f, 261f);
        g.DrawLine(_pLine, 352f, 304f, 566f, 304f);

        // 03 · TURBINE (precision chronograph bezel)
        DrawCardShell(g, 604f, 80f, 252f, 280f);
        DrawCardHeader(g, 624f, 95f, "03", "COOLING");
        g.DrawLine(_pLine, 622f, 122f, 838f, 122f);
        const float tcx = 730f, tcy = 194f;
        // Deep turbine well + concentric inner ring
        g.FillEllipse(_bWell, tcx - 58f, tcy - 58f, 116f, 116f);
        using (Pen pOuter = new(Color.FromArgb(46, 255, 255, 255), 1.2f))
        using (Pen pInner = new(Color.FromArgb(20, 255, 255, 255), 1f))
        {
            g.DrawEllipse(pOuter, tcx - 58f, tcy - 58f, 116f, 116f);
            g.DrawEllipse(pInner, tcx - 46f, tcy - 46f, 92f, 92f);
        }
        // Chronograph dial ticks (every 15°)
        using (Pen pTk = new(Color.FromArgb(50, 255, 255, 255), 1f))
        using (Pen pTkMaj = new(Color.FromArgb(115, 255, 255, 255), 1.4f))
        {
            for (int i = 0; i < 24; i++)
            {
                double rad = i * Math.PI / 12.0;
                bool major = (i % 6) == 0;
                float r1 = major ? 59f : 59f;
                float r2 = major ? 65f : 62.5f;
                g.DrawLine(major ? pTkMaj : pTk,
                    tcx + (float)(Math.Cos(rad) * r1), tcy + (float)(Math.Sin(rad) * r1),
                    tcx + (float)(Math.Cos(rad) * r2), tcy + (float)(Math.Sin(rad) * r2));
            }
        }
        g.DrawString("CURVE →", _fTiny, _bDim, 836f, 314f, _sfRight);

        // === ROW 2: 3 Balanced Secondary Tiles (y=382..474, h=92) ===
        DrawCardShell(g, 44f, 382f, 270f, 92f);
        DrawCardHeader(g, 64f, 396f, "04", "MEMORY");
        g.DrawString("DDR4-3200 DUAL CHANNEL", _fTiny, _bDim, 64f, 417f);

        DrawCardShell(g, 334f, 382f, 250f, 92f);
        DrawCardHeader(g, 354f, 396f, "05", "NETWORK");
        g.DrawString("INTEL WI-FI 6 AX201", _fTiny, _bDim, 354f, 417f);

        DrawCardShell(g, 604f, 382f, 252f, 92f);
        DrawCardHeader(g, 624f, 396f, "06", "STORAGE");
        g.DrawString("PCIe 3.0 x4", _fTiny, _bDim, 836f, 399f, _sfRight);
        g.DrawString("WDC PC SN540 · 512 GB", _fTiny, _bDim, 624f, 417f);

        // === ROW 3: Sleek Battery Telemetry Bar (y=496..556, h=60) ===
        DrawCardShell(g, 44f, 496f, 812f, 60f);
        DrawCardHeader(g, 64f, 504f, "07", "BATTERY");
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

        // Top-right clickable LOCK / UNLOCK dGPU pill
        _pDyn.Color = locked ? s_crimson : s_amber;
        _pDyn.Width = 1.25f;
        SolidBrush btnBg = _hoverDgpuBtn ? _bBtnHover : (locked ? _bBtnLocked : _bBtnIdle);
        g.FillPath(btnBg, _dgpuBtnPath);
        g.DrawPath(_pDyn, _dgpuBtnPath);
        _bDyn.Color = locked ? s_crimson : s_amber;
        g.FillEllipse(_bDyn, _dgpuBtnHit.X + 14f, _dgpuBtnHit.Y + 12f, 6f, 6f);
        g.DrawString(locked ? "UNLOCK dGPU · D3" : "LOCK dGPU · ECO", _fTiny, locked ? _bText : _bAmber,
            new RectangleF(_dgpuBtnHit.X + 18f, _dgpuBtnHit.Y, _dgpuBtnHit.Width - 22f, _dgpuBtnHit.Height), _sfCenter);

        // Non-crossing thermal routing traces in open top gutter + traveling energy pulse (zero-alloc)
        DrawHeatpipe(g, s_cpuPipePts, cpuCol, 2.2f, _pulseT);
        DrawHeatpipe(g, s_gpuPipePts, gpuCol, 1.8f, st.DgpuActive ? ((_pulseT + 0.35f) % 1f) : -1f);

        // === 01 · CPU + iGPU ===
        DrawTopAccent(g, 44f, 80f, 270f, cpuCol);
        DrawPill(g, 296f, 94f, st.Mode, s_crimsonSoft);
        DrawSoftHalo(g, 97f, 168f, 44f, cpuCol, st.CpuTempC >= 70 ? 22 : 12);
        DrawGaugeArc(g, 97f, 168f, 32f, st.CpuLoadPct, cpuCol);
        g.DrawString($"{st.CpuLoadPct}%", _fArc, _bText, new RectangleF(65f, 155f, 64f, 26f), _sfCenter);
        DrawSplitHero(g, 142f, 134f, st.CpuTempC > 0 ? st.CpuTempC.ToString(CultureInfo.InvariantCulture) : "--", "°C", cpuCol);
        // Subtle embedded live CPU load sparkline right under hero row (zero-alloc)
        DrawCpuSparkline(g, 146f, 202f, 146f, 14f, cpuCol);

        g.DrawString(st.CpuClk, _fVal, _bText, new RectangleF(64f, 237f, 114f, 20f), _sfLeft);
        g.DrawString(st.CpuPwr, _fVal, _bText, new RectangleF(186f, 237f, 110f, 20f), _sfLeft);
        g.DrawString(st.CpuPeakC > 0 ? $"{st.CpuPeakC}°C" : "--", _fVal, _bText, new RectangleF(64f, 274f, 114f, 20f), _sfLeft);
        g.DrawString($"{st.CpuLoadPct}%", _fVal, _bText, new RectangleF(186f, 274f, 110f, 20f), _sfLeft);
        // Integrated iGPU footer strip
        g.DrawString(st.IgpuVram, _fTiny, _bDim, new RectangleF(73f, 326f, 122f, 14f), _sfLeft);
        g.DrawString($"{st.IgpuLoadPct}% LOAD", _fVal, _bText, new RectangleF(192f, 309f, 96f, 18f), _sfRight);
        g.DrawString(st.IgpuPwr, _fTiny, _bSub, new RectangleF(198f, 326f, 90f, 14f), _sfRight);

        // === 02 · dGPU ===
        DrawTopAccent(g, 334f, 80f, 250f, gpuCol);
        DrawPill(g, 566f, 94f, st.DgpuActive ? "D0 ON" : "D3 COLD", gpuCol);
        if (st.DgpuActive) DrawSoftHalo(g, 385f, 168f, 44f, s_amber, 18);
        DrawGaugeArc(g, 385f, 168f, 32f, st.DgpuActive ? st.DgpuLoadPct : 0, gpuCol);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "D3", _fArc, _bText, new RectangleF(353f, 155f, 64f, 26f), _sfCenter);
        if (st.DgpuActive && st.DgpuTempC > 0)
            DrawSplitHero(g, 428f, 134f, st.DgpuTempC.ToString(CultureInfo.InvariantCulture), "°C", s_amber);
        else
            DrawSplitHero(g, 428f, 134f, "OFF", "", s_slate);

        g.DrawString(st.DgpuVram, _fVal, _bText, new RectangleF(354f, 237f, 110f, 20f), _sfLeft);
        g.DrawString(st.DgpuPwr, _fVal, _bText, new RectangleF(472f, 237f, 96f, 20f), _sfLeft);
        g.DrawString(st.DgpuActive ? $"{st.DgpuLoadPct}%" : "0%", _fVal, _bText, new RectangleF(354f, 274f, 110f, 20f), _sfLeft);
        _bDyn.Color = st.DgpuActive ? s_amber : s_slate;
        g.DrawString(locked ? "LOCKED" : (st.DgpuActive ? "ACTIVE" : "ECO"), _fVal, _bDyn, new RectangleF(472f, 274f, 96f, 20f), _sfLeft);
        string gpuFoot = st.DgpuActive ? "●  MUX-LESS · DIRECT RENDER ACTIVE" : (locked ? "●  MUX-LESS · D3 ECO LOCKED" : "●  MUX-LESS · STANDBY READY");
        g.DrawString(gpuFoot, _fTiny, _bDyn, new RectangleF(354f, 319f, 214f, 16f), _sfLeft);

        // === 03 · TURBINE (clickable → 02 THERMAL) ===
        Color turbCol = _hoverTurbine || st.CoolerBoost ? s_crimson : s_crimsonSoft;
        DrawTopAccent(g, 604f, 80f, 252f, turbCol);
        if (_hoverTurbine)
        {
            _pDyn.Color = Color.FromArgb(145, s_crimson);
            _pDyn.Width = 1.25f;
            g.DrawPath(_pDyn, _turbineHoverPath);
        }
        DrawPill(g, 838f, 94f, st.CoolerBoost ? "BOOST" : "AUTO", turbCol);

        const float tcx = 730f, tcy = 194f;
        if (st.CoolerBoost) DrawSoftHalo(g, tcx, tcy, 58f, s_crimson, 20);
        GraphicsState saved = g.Save();
        g.TranslateTransform(tcx, tcy);
        g.RotateTransform(_bladeAngle);
        for (int i = 0; i < 11; i++)
        {
            g.DrawBezier(_pBlade, 0f, -13f, 12f, -26f, 16f, -38f, 7f, -45f);
            g.DrawBezier(_pBladeHi, 1f, -14f, 11f, -25f, 15f, -37f, 7f, -44f);
            g.RotateTransform(360f / 11f);
        }
        g.Restore(saved);
        g.FillEllipse(_bWell, tcx - 12f, tcy - 12f, 24f, 24f);
        g.DrawEllipse(_pHub, tcx - 12f, tcy - 12f, 24f, 24f);
        _bDyn.Color = turbCol;
        g.FillEllipse(_bDyn, tcx - 3.5f, tcy - 3.5f, 7f, 7f);

        // Split RPM readout
        DrawCenteredSplit(g, 614f, 266f, 232f, st.FanRpm.ToString(CultureInfo.InvariantCulture), "RPM", _fRpm, _fRpmUnit);
        g.DrawString($"{st.FanDutyPct}% DUTY", _fTiny, _bSub, 624f, 314f);
        DrawSegmentedBar(g, 624f, 331f, 212f, 8f, 20, st.FanDutyPct / 100f, turbCol);

        // === 04 · MEMORY (16-segment meter, aligned baseline with 06) ===
        g.DrawString($"{st.RamPct}%", _fValLg, _bText, new RectangleF(200f, 392f, 94f, 24f), _sfRight);
        g.DrawString(st.RamText, _fVal, _bText, new RectangleF(64f, 432f, 230f, 18f), _sfLeft);
        DrawSegmentedBar(g, 64f, 456f, 230f, 5f, 16, st.RamPct / 100f, s_slate);

        // === 05 · NETWORK (dynamic ping dot hugged cleanly to text + RX/TX split) ===
        float pingW = g.MeasureString(st.NetPing, _fVal).Width;
        _bDyn.Color = s_crimsonSoft;
        g.FillEllipse(_bDyn, 566f - pingW - 9f, 402f, 5f, 5f);
        g.DrawString(st.NetPing, _fVal, _bCrimson, new RectangleF(492f, 395f, 74f, 20f), _sfRight);
        g.DrawString("↓ " + (st.NetRx ?? "0 KB/s").Replace("RX ", ""), _fVal, _bText, new RectangleF(354f, 442f, 108f, 18f), _sfLeft);
        g.DrawString("↑ " + (st.NetTx ?? "0 KB/s").Replace("TX ", ""), _fVal, _bSub, new RectangleF(460f, 442f, 106f, 18f), _sfRight);

        // === 06 · STORAGE (aligned baseline with 04 + clean gap above rail) ===
        g.DrawString(st.NvmeText, _fVal, _bText, new RectangleF(624f, 432f, 212f, 18f), _sfLeft);
        DrawBar(g, 624f, 457f, 212f, 3f, 0.96f, Color.FromArgb(95, s_slate));

        // === 07 · BATTERY STRIP (4 bounded non-overlapping columns + generous vertical clearance) ===
        string modeTag = st.OnAc ? "AC ONLINE" : "ON BATTERY";
        string shortHealth = st.BatHealth ?? "--";
        int pIdx = shortHealth.IndexOf('(');
        if (pIdx > 0) shortHealth = shortHealth.Substring(0, pIdx).Trim();
        shortHealth = shortHealth.Replace("Health: ", "");
        if (string.IsNullOrEmpty(shortHealth)) shortHealth = "--";

        g.DrawString(st.OnAc ? "CHARGING / DIRECT AC" : "DISCHARGING", _fTiny, _bDim, new RectangleF(64f, 523f, 190f, 16f), _sfLeft);
        g.DrawString(shortHealth, _fVal, _bText, new RectangleF(268f, 519f, 78f, 20f), _sfLeft);
        g.DrawString(st.BatCapacity ?? "51.3 Wh · 3-CELL", _fTiny, _bSub, new RectangleF(354f, 521f, 158f, 18f), _sfLeft);
        string pwrTxt = string.IsNullOrEmpty(st.BatEta) ? st.BatWatts : $"{st.BatWatts} · {st.BatEta}";
        g.DrawString(pwrTxt, _fVal, _bText, new RectangleF(520f, 519f, 224f, 20f), _sfLeft);
        g.DrawString($"{st.BatPct}%", _fBatHero, _bText, new RectangleF(748f, 500f, 88f, 28f), _sfRight);
        g.DrawString(modeTag, _fTiny, st.OnAc ? _bCrimson : _bSub, new RectangleF(744f, 530f, 92f, 14f), _sfRight);
        Color batCol = st.BatPct <= 20 ? s_crimson : (st.OnAc ? s_crimsonSoft : s_coolBlue);
        DrawBar(g, 64f, 547f, 772f, 3.5f, st.BatPct / 100f, batCol);
    }

    private void DrawCardShell(Graphics g, float x, float y, float w, float h)
    {
        RectangleF r = new(x, y, w, h);
        using GraphicsPath p = RoundRect(r, 9f);
        using LinearGradientBrush bg = new(r, s_cardTop, s_cardBot, LinearGradientMode.Vertical);
        g.FillPath(bg, p);
        g.DrawPath(_pLineHi, p);
        // Razor 1px machined top bevel highlight
        g.DrawLine(_pSpec, x + 12f, y + 1f, x + w - 12f, y + 1f);
    }

    private void DrawCardHeader(Graphics g, float x, float y, string idx, string title)
    {
        g.DrawString(idx, _fIdx, _bCrimson, x, y + 1f);
        g.DrawString("·  " + title, _fCardTitle, _bText, x + 22f, y);
    }

    private void DrawTopAccent(Graphics g, float x, float y, float w, Color col)
    {
        _bDyn.Color = col;
        g.FillRectangle(_bDyn, x + 24f, y, w - 48f, 2.2f);
    }

    private void DrawSoftHalo(Graphics g, float cx, float cy, float r, Color col, int alpha)
    {
        _bDyn.Color = Color.FromArgb(alpha, col);
        g.FillEllipse(_bDyn, cx - r, cy - r, r * 2f, r * 2f);
        _bDyn.Color = Color.FromArgb(Math.Max(3, alpha / 3), col);
        float r2 = r * 1.15f;
        g.FillEllipse(_bDyn, cx - r2, cy - r2, r2 * 2f, r2 * 2f);
    }

    private void DrawSplitHero(Graphics g, float x, float y, string main, string unit, Color col)
    {
        _bDyn.Color = col;
        g.DrawString(main, _fHero, _bDyn, x, y);
        if (!string.IsNullOrEmpty(unit))
        {
            float mw = g.MeasureString(main, _fHero).Width;
            g.DrawString(unit, _fHeroUnit, _bSub, x + mw - 6f, y + 9f);
        }
    }

    private void DrawCenteredSplit(Graphics g, float x, float y, float w, string main, string unit, Font fMain, Font fUnit)
    {
        SizeF s1 = g.MeasureString(main, fMain);
        SizeF s2 = g.MeasureString(unit, fUnit);
        float total = s1.Width + s2.Width - 6f;
        float sx = x + ((w - total) / 2f);
        g.DrawString(main, fMain, _bText, sx, y);
        g.DrawString(unit, fUnit, _bSub, sx + s1.Width - 6f, y + 13f);
    }

    private void DrawHeatpipe(Graphics g, PointF[] pts, Color col, float width, float pulseT)
    {
        float xStart = pts[0].X, yRail = pts[1].Y, xEnd = pts[2].X;
        _pPipe.Width = width;
        _pPipe.Color = Color.FromArgb(pulseT >= 0f ? 215 : 130, col);
        g.DrawLines(_pPipe, pts);
        // Anchor dots at entry/exit
        _bDyn.Color = col;
        g.FillEllipse(_bDyn, xStart - 2.6f, 77.4f, 5.2f, 5.2f);
        g.FillEllipse(_bDyn, xEnd - 2.6f, 77.4f, 5.2f, 5.2f);

        // Crisp glowing energy bead traveling from die to turbine
        if (pulseT >= 0f)
        {
            float d1 = 80f - yRail;
            float d2 = xEnd - xStart;
            float total = d1 + d2 + d1;
            float pos = pulseT * total;
            float px, py;
            if (pos < d1) { px = xStart; py = 80f - pos; }
            else if (pos < d1 + d2) { px = xStart + (pos - d1); py = yRail; }
            else { px = xEnd; py = yRail + (pos - d1 - d2); }
            _bDyn.Color = Color.FromArgb(95, col);
            g.FillEllipse(_bDyn, px - 5f, py - 5f, 10f, 10f);
            g.FillEllipse(_bText, px - 1.8f, py - 1.8f, 3.6f, 3.6f);
        }
    }

    private void DrawCpuSparkline(Graphics g, float x, float y, float w, float h, Color col)
    {
        if (_cpuHistCount < 2) return;
        int n = _cpuHistCount;
        // Allocate only when sample count grows (steady-state is 0 heap allocations/frame)
        if (_sparkPts.Length != n)
        {
            _sparkPts = new PointF[n];
            _sparkPoly = new PointF[n + 2];
        }
        int start = (_cpuHistIdx - n + SparkCap) % SparkCap;
        float step = w / (SparkCap - 1);
        float offsetX = x + ((SparkCap - n) * step);
        for (int i = 0; i < n; i++)
        {
            float v = _cpuHist[(start + i) % SparkCap];
            float px = offsetX + (i * step);
            float py = y + h - ((v / 100f) * h);
            _sparkPts[i] = new PointF(px, py);
            _sparkPoly[i] = _sparkPts[i];
        }
        _sparkPoly[n] = new PointF(_sparkPts[n - 1].X, y + h);
        _sparkPoly[n + 1] = new PointF(_sparkPts[0].X, y + h);

        _bDyn.Color = Color.FromArgb(24, col);
        g.FillPolygon(_bDyn, _sparkPoly);
        _pSpark.Color = Color.FromArgb(185, col);
        g.DrawLines(_pSpark, _sparkPts);
    }

    private void DrawPill(Graphics g, float rightX, float topY, string text, Color col)
    {
        float tw = Math.Max(46f, g.MeasureString(text, _fTiny).Width + 14f);
        RectangleF r = new(rightX - tw, topY, tw, 18f);
        g.FillRectangle(_bBadgeBg, r);
        g.DrawRectangle(_pLine, r.X, r.Y, r.Width, r.Height);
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

    private void DrawSegmentedBar(Graphics g, float x, float y, float w, float h, int segs, float frac, Color col)
    {
        const float gap = 2.5f;
        float sw = (w - (gap * (segs - 1))) / segs;
        int lit = (int)Math.Round(Math.Max(0f, Math.Min(1f, frac)) * segs);
        for (int i = 0; i < segs; i++)
        {
            float sx = x + (i * (sw + gap));
            if (i < lit)
            {
                _bDyn.Color = col;
                g.FillRectangle(_bDyn, sx, y, sw, h);
            }
            else
            {
                g.FillRectangle(_bBarBg, sx, y, sw, h);
            }
        }
    }

    private void DrawGaugeArc(Graphics g, float cx, float cy, float r, int pct, Color col)
    {
        RectangleF rect = new(cx - r, cy - r, r * 2f, r * 2f);
        _pDyn.Color = col;
        _pDyn.Width = 3.8f;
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
