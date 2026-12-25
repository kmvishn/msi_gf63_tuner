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
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using MsiGf63Tuner.Common.UI;

namespace MsiGf63Tuner.App;

/// <summary>
/// Sci-fi left vertical command rail that drives the hidden-header TabControl
/// while displaying a persistent live telemetry micro-deck at the bottom.
/// </summary>
internal sealed class CommandRailControl : Control
{
    public sealed class NavItem
    {
        public string Code { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public TabPage TargetPage { get; }
        public Color Accent { get; }

        public NavItem(string code, string title, string subtitle, TabPage targetPage, Color accent)
        {
            Code = code;
            Title = title;
            Subtitle = subtitle;
            TargetPage = targetPage;
            Accent = accent;
        }
    }

    private readonly List<NavItem> _items = [];
    private int _selectedIndex;
    private int _hoverIndex = -1;
    private float _scale = 1f;

    // Live micro-telemetry readout
    private int _cpuTemp;
    private int _gpuTemp;
    private string _dgpuState = "D3";
    private bool _dgpuActive;
    private string _hzText = "-- Hz";
    private string _mpoText = "OFF";
    private string _modeText = "BAL";
    private readonly int[] _cpuHist = new int[28];
    private int _histIdx;

    private static readonly Color s_bgTop = Color.FromArgb(0x09, 0x0A, 0x0D);
    private static readonly Color s_bgBot = Color.FromArgb(0x07, 0x08, 0x0A);
    private static readonly Color s_railBorder = Color.FromArgb(20, 255, 255, 255);
    private static readonly Color s_itemHover = Color.FromArgb(0x13, 0x15, 0x1C);
    private static readonly Color s_itemActiveTop = Color.FromArgb(0x16, 0x14, 0x1B);
    private static readonly Color s_itemActiveBot = Color.FromArgb(0x11, 0x12, 0x18);

    private static readonly SolidBrush s_segOffBrush = new(Color.FromArgb(0x22, 0x16, 0x1E));
    private static readonly SolidBrush s_segLoBrush = new(Color.FromArgb(0xFF, 0x00, 0x3C));
    private static readonly SolidBrush s_segMidBrush = new(Color.FromArgb(0xFF, 0x38, 0x64));
    private static readonly SolidBrush s_segHiBrush = new(Color.FromArgb(0xFF, 0x6B, 0x8A));

    // Cached fonts, brushes & pens for zero per-paint allocations
    private static readonly Font s_fHdr = new("Consolas", 7.2F, FontStyle.Bold);
    private static readonly Font s_fCode = new("Consolas", 7.5F, FontStyle.Bold);
    private static readonly Font s_fTitle = new("Segoe UI", 8.8F, FontStyle.Bold);
    private static readonly Font s_fSub = new("Segoe UI", 7.0F, FontStyle.Regular);
    private static readonly Font s_fCap = new("Consolas", 6.8F, FontStyle.Bold);
    private static readonly Font s_fVal = new("Consolas", 7.8F, FontStyle.Bold);
    private static readonly SolidBrush s_bHdr = new(Color.FromArgb(0x88, 0x6E, 0x7A));
    private static readonly SolidBrush s_bCap = new(Color.FromArgb(0x88, 0x70, 0x7C));
    private static readonly SolidBrush s_bLive = new(Color.FromArgb(0xFF, 0x1E, 0x56));
    private static readonly SolidBrush s_bDeckBg = new(Color.FromArgb(0x0D, 0x0A, 0x12));
    private static readonly SolidBrush s_bSpBg = new(Color.FromArgb(0x07, 0x05, 0x0A));
    private static readonly SolidBrush s_bHoverBg = new(s_itemHover);
    private static readonly Pen s_pBorder = new(s_railBorder, 1f);
    private static readonly Pen s_pAccentRail = new(Color.FromArgb(140, 0xFF, 0x00, 0x3C), 1.5f);
    private static readonly Pen s_pHoverBorder = new(Color.FromArgb(0x46, 0x22, 0x30), 1f);
    private static readonly Pen s_pDeckBorder = new(Color.FromArgb(0x34, 0x18, 0x24), 1f);
    private static readonly Pen s_pTopTick = new(ModernTheme.MsiRed, 1.5f);
    private static readonly Pen s_pSpGrid = new(Color.FromArgb(0x1E, 0x10, 0x18), 1f);
    private readonly PointF[] _sparkPts = new PointF[28];
    private readonly PointF[] _sparkFillPts = new PointF[30];

    public event EventHandler<NavItem> ItemSelected;

    public CommandRailControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = s_bgBot;
        Cursor = Cursors.Hand;
    }

    public void SetScale(float scale)
    {
        _scale = scale > 0f ? scale : 1f;
        Invalidate();
    }

    public void SetItems(IEnumerable<NavItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        if (_selectedIndex >= _items.Count)
        {
            _selectedIndex = Math.Max(0, _items.Count - 1);
        }
        Invalidate();
    }

    public void SelectPage(TabPage page)
    {
        if (page == null) return;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].TargetPage == page)
            {
                if (_selectedIndex != i)
                {
                    _selectedIndex = i;
                    Invalidate();
                }
                return;
            }
        }
    }

    public void UpdateTelemetry(int cpuTempC, int gpuTempC, bool dgpuActive, string dgpuState, int refreshHz, bool mpoOff, string modeLabel)
    {
        bool changed = false;
        if (cpuTempC != _cpuTemp) { _cpuTemp = cpuTempC; changed = true; }
        if (gpuTempC != _gpuTemp) { _gpuTemp = gpuTempC; changed = true; }
        if (dgpuActive != _dgpuActive) { _dgpuActive = dgpuActive; changed = true; }
        string ds = string.IsNullOrEmpty(dgpuState) ? (dgpuActive ? "D0 ON" : "D3 COLD") : dgpuState;
        if (ds != _dgpuState) { _dgpuState = ds; changed = true; }
        string hz = refreshHz > 0 ? $"{refreshHz} Hz" : "-- Hz";
        if (hz != _hzText) { _hzText = hz; changed = true; }
        string mpo = mpoOff ? "OFF" : "ON";
        if (mpo != _mpoText) { _mpoText = mpo; changed = true; }
        string mode = string.IsNullOrEmpty(modeLabel) ? "BAL" : modeLabel.ToUpperInvariant();
        if (mode != _modeText) { _modeText = mode; changed = true; }

        if (cpuTempC > 0)
        {
            _cpuHist[_histIdx] = cpuTempC;
            _histIdx = (_histIdx + 1) % _cpuHist.Length;
            changed = true;
        }

        if (changed && Visible)
        {
            Invalidate();
        }
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private Rectangle GetItemRect(int index)
    {
        int padX = S(10);
        int topY = S(34);
        int itemH = S(50);
        int gap = S(6);
        return new Rectangle(padX, topY + (index * (itemH + gap)), Math.Max(10, Width - (padX * 2)), itemH);
    }

    private int HitTest(Point pt)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (GetItemRect(i).Contains(pt))
            {
                return i;
            }
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int hit = HitTest(e.Location);
        if (hit >= 0)
        {
            _selectedIndex = hit;
            Invalidate();
            ItemSelected?.Invoke(this, _items[hit]);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Rectangle full = ClientRectangle;
        if (full.Width <= 4 || full.Height <= 4) return;

        using (LinearGradientBrush bg = new(full, s_bgTop, s_bgBot, LinearGradientMode.Vertical))
        {
            g.FillRectangle(bg, full);
        }

        // Subtle micro-dot grid texture inside the command rail
        ModernTheme.DrawDotGrid(g, full, S(18));

        // Right structural divider + subtle crimson top segment
        g.DrawLine(s_pBorder, Width - 1, 0, Width - 1, Height);
        g.DrawLine(s_pAccentRail, Width - 1, 0, Width - 1, Math.Min(Height, S(90)));

        // Rail header label
        g.DrawString("// CMD CHANNELS", s_fHdr, s_bHdr, S(12), S(12));

        for (int i = 0; i < _items.Count; i++)
        {
            NavItem item = _items[i];
            Rectangle r = GetItemRect(i);
            bool active = i == _selectedIndex;
            bool hover = i == _hoverIndex;
            int cut = S(7);

            using GraphicsPath path = new();
            path.AddLine(r.Left, r.Top, r.Right - cut, r.Top);
            path.AddLine(r.Right - cut, r.Top, r.Right, r.Top + cut);
            path.AddLine(r.Right, r.Top + cut, r.Right, r.Bottom);
            path.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
            path.CloseFigure();

            if (active)
            {
                using LinearGradientBrush actBg = new(r, s_itemActiveTop, s_itemActiveBot, LinearGradientMode.Horizontal);
                g.FillPath(actBg, path);
                using Pen actBorder = new(Color.FromArgb(165, item.Accent), 1.2f);
                g.DrawPath(actBorder, path);

                using SolidBrush bar = new(item.Accent);
                g.FillRectangle(bar, r.Left, r.Top + S(2), S(3), r.Height - S(4));

                using Pen ch = new(item.Accent, 1.5f);
                g.DrawLine(ch, r.Right - cut, r.Top, r.Right, r.Top + cut);
            }
            else if (hover)
            {
                g.FillPath(s_bHoverBg, path);
                g.DrawPath(s_pHoverBorder, path);
            }

            Color codeCol = active ? item.Accent : Color.FromArgb(0x70, 0x5C, 0x66);
            Color titleCol = active ? Color.White : (hover ? Color.FromArgb(0xEC, 0xE6, 0xEA) : Color.FromArgb(0xB8, 0xAA, 0xB2));
            Color subCol = active ? Color.FromArgb(0xC8, 0xB6, 0xC0) : Color.FromArgb(0x6E, 0x5C, 0x66);

            using (SolidBrush bc = new(codeCol)) g.DrawString(item.Code, s_fCode, bc, r.Left + S(10), r.Top + S(8));
            using (SolidBrush bt = new(titleCol)) g.DrawString(item.Title, s_fTitle, bt, r.Left + S(32), r.Top + S(6));
            using (SolidBrush bs = new(subCol)) g.DrawString(item.Subtitle, s_fSub, bs, r.Left + S(32), r.Top + S(27));
        }

        // Bottom persistent LIVE LINK micro-telemetry deck
        int deckH = S(178);
        int deckTop = Height - deckH - S(10);
        if (deckTop > GetItemRect(Math.Max(0, _items.Count - 1)).Bottom + S(12))
        {
            Rectangle deck = new(S(10), deckTop, Width - S(20), deckH);
            int dCut = S(7);
            using GraphicsPath dPath = new();
            dPath.AddLine(deck.Left, deck.Top, deck.Right - dCut, deck.Top);
            dPath.AddLine(deck.Right - dCut, deck.Top, deck.Right, deck.Top + dCut);
            dPath.AddLine(deck.Right, deck.Top + dCut, deck.Right, deck.Bottom);
            dPath.AddLine(deck.Right, deck.Bottom, deck.Left, deck.Bottom);
            dPath.CloseFigure();

            g.FillPath(s_bDeckBg, dPath);
            g.DrawPath(s_pDeckBorder, dPath);
            g.DrawLine(s_pTopTick, deck.Left, deck.Top, deck.Left + S(18), deck.Top);

            int lx = deck.Left + S(10);
            int rx = deck.Right - S(10);
            int y = deck.Top + S(8);

            g.FillEllipse(s_bLive, lx, y + S(2), S(6), S(6));
            g.DrawString("LINK OK", s_fCap, s_bLive, lx + S(10), y);
            y += S(18);

            Color tempCol = _cpuTemp <= 0
                ? Color.FromArgb(0xC8, 0xD0, 0xDC)
                : _cpuTemp < 50
                    ? Color.FromArgb(0x38, 0xB6, 0xFF) // Cool blue
                    : _cpuTemp < 70
                        ? Color.FromArgb(0xE8, 0xEC, 0xF2) // Nominal white
                        : _cpuTemp < 85
                            ? Color.FromArgb(0xFF, 0x8C, 0x2A) // Warm orange
                            : Color.FromArgb(0xFF, 0x00, 0x3C); // Hot red
            string cpuTxt = _cpuTemp > 0 ? $"{_cpuTemp.ToString(CultureInfo.InvariantCulture)}°C" : "--°C";
            g.DrawString("CPU CORE", s_fCap, s_bCap, lx, y + S(1));
            using (SolidBrush tb = new(tempCol))
            {
                SizeF sz = g.MeasureString(cpuTxt, s_fVal);
                g.DrawString(cpuTxt, s_fVal, tb, rx - sz.Width + S(2), y);
            }
            y += S(17);

            Rectangle spRect = new(lx, y, rx - lx, S(28));
            g.FillRectangle(s_bSpBg, spRect);
            g.DrawRectangle(s_pSpGrid, spRect);
            g.DrawLine(s_pSpGrid, spRect.Left, spRect.Top + spRect.Height / 2, spRect.Right, spRect.Top + spRect.Height / 2);
            DrawSparkline(g, spRect, tempCol);
            y += S(35);

            float pct = Math.Max(0f, Math.Min(1f, (_cpuTemp - 30f) / 65f));
            DrawSegmentedBar(g, new Rectangle(lx, y, rx - lx, S(6)), pct, 12);
            y += S(15);

            void DrawRow(string key, string val, Color vCol)
            {
                g.DrawString(key, s_fCap, s_bCap, lx, y + S(1));
                using SolidBrush vb = new(vCol);
                SizeF sz = g.MeasureString(val, s_fVal);
                g.DrawString(val, s_fVal, vb, rx - sz.Width + S(2), y);
                y += S(18);
            }

            DrawRow("dGPU", _dgpuState, _dgpuActive ? Color.FromArgb(0xEA, 0xB3, 0x08) : Color.FromArgb(0xFF, 0x1E, 0x56));
            DrawRow("PANEL", _hzText, _hzText.StartsWith("144", StringComparison.Ordinal) ? Color.FromArgb(0xEE, 0xF0, 0xF4) : Color.FromArgb(0x8A, 0x94, 0xA6));
            DrawRow("MPO", _mpoText, _mpoText == "OFF" ? Color.FromArgb(0xFF, 0x1E, 0x56) : Color.FromArgb(0xEA, 0xB3, 0x08));
            DrawRow("MODE", _modeText, ModernTheme.MsiRedGlow);
        }
    }

    private void DrawSparkline(Graphics g, Rectangle rect, Color color)
    {
        int n = _cpuHist.Length;
        int valid = 0;
        for (int i = 0; i < n; i++)
        {
            if (_cpuHist[(_histIdx + i) % n] > 0) valid++;
        }
        if (valid < 2) return;

        int drawIdx = 0;
        for (int i = 0; i < n; i++)
        {
            int v = _cpuHist[(_histIdx + i) % n];
            if (v <= 0) continue;
            float x = rect.Left + 2 + ((rect.Width - 4f) * drawIdx / Math.Max(1, valid - 1));
            float norm = Math.Max(0f, Math.Min(1f, (v - 35f) / 60f));
            float y = rect.Bottom - 2 - ((rect.Height - 4f) * norm);
            _sparkPts[drawIdx] = new PointF(x, y);
            drawIdx++;
        }

        _sparkFillPts[0] = new PointF(_sparkPts[0].X, rect.Bottom - 1);
        for (int i = 0; i < drawIdx; i++) _sparkFillPts[i + 1] = _sparkPts[i];
        _sparkFillPts[drawIdx + 1] = new PointF(_sparkPts[drawIdx - 1].X, rect.Bottom - 1);

        using (GraphicsPath fill = new())
        {
            fill.AddPolygon(drawIdx + 2 == _sparkFillPts.Length ? _sparkFillPts : Slice(_sparkFillPts, drawIdx + 2));
            using SolidBrush fb = new(Color.FromArgb(42, color));
            g.FillPath(fb, fill);
        }
        using Pen lp = new(color, 1.4f) { LineJoin = LineJoin.Round };
        g.DrawLines(lp, drawIdx == _sparkPts.Length ? _sparkPts : Slice(_sparkPts, drawIdx));
    }

    private static PointF[] Slice(PointF[] src, int len)
    {
        PointF[] copy = new PointF[len];
        Array.Copy(src, copy, len);
        return copy;
    }

    internal static void DrawSegmentedBar(Graphics g, Rectangle rect, float fraction, int segments)
    {
        if (segments < 2 || rect.Width <= 0 || rect.Height <= 0) return;
        float gap = 2f;
        float segW = (rect.Width - (gap * (segments - 1))) / segments;
        if (segW < 2f) segW = 2f;
        int lit = (int)Math.Round(Math.Max(0f, Math.Min(1f, fraction)) * segments);

        for (int i = 0; i < segments; i++)
        {
            RectangleF seg = new(rect.Left + (i * (segW + gap)), rect.Top, segW, rect.Height);
            if (i < lit)
            {
                float ratio = (float)i / Math.Max(1, segments - 1);
                SolidBrush b = ratio < 0.65f ? s_segLoBrush : (ratio < 0.85f ? s_segMidBrush : s_segHiBrush);
                g.FillRectangle(b, seg);
            }
            else
            {
                g.FillRectangle(s_segOffBrush, seg);
            }
        }
    }
}

/// <summary>
/// Standalone discrete segmented LED indicator bar for battery, fan duty, or load.
/// </summary>
internal sealed class SegmentedLedBar : Control
{
    private float _value;
    private int _segments = 16;

    public float Value
    {
        get => _value;
        set
        {
            float c = Math.Max(0f, Math.Min(1f, value));
            if (Math.Abs(c - _value) > 0.005f)
            {
                _value = c;
                Invalidate();
            }
        }
    }

    public int Segments
    {
        get => _segments;
        set
        {
            int s = Math.Max(4, Math.Min(32, value));
            if (s != _segments)
            {
                _segments = s;
                Invalidate();
            }
        }
    }

    public SegmentedLedBar()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Size = new Size(180, 10);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        CommandRailControl.DrawSegmentedBar(e.Graphics, ClientRectangle, _value, _segments);
    }
}
