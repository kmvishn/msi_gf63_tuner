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
using System.Windows.Forms;

namespace MsiGf63Tuner.Common.UI;

/// <summary>
/// A sleek, futuristic Cyberpunk Sci-Fi <see cref="TabControl"/> that paints
/// chamfered tactical HUD tabs, glowing laser highlights, and clean cyber aesthetics.
/// </summary>
public sealed class DarkTabControl : TabControl
{
    private int _hoveredIndex = -1;
    private bool _updatingTabSizes;
    private Font _tabFontReg;
    private Font _tabFontBold;
    private FontFamily _cachedFontFamily;
    private Rectangle _cachedSelRect, _cachedHoverRect;
    private GraphicsPath _cachedSelPath, _cachedHoverPath;
    private LinearGradientBrush _cachedSelBrush;

    private static readonly SolidBrush s_surfaceBrush = new(Theme.Surface);
    private static readonly SolidBrush s_accentBrush = new(Theme.Accent);
    private static readonly SolidBrush s_coreBrush = new(Color.FromArgb(255, 160, 180));
    private static readonly SolidBrush s_hoverBrush = new(Theme.SurfaceHover);
    private static readonly SolidBrush s_hoverGlowBrush = new(Theme.AccentHover);
    private static readonly Pen s_borderRailPen = new(Theme.Border, 1.5f);
    private static readonly Pen s_borderBrightPen = new(Theme.BorderBright, 1.2f);
    private static readonly Pen s_hoverBorderPen = new(Color.FromArgb(110, Theme.AccentHover), 1f);
    private static readonly Color s_tabTopColor = Color.FromArgb(34, 22, 28);

    public DarkTabControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);

        DrawMode = TabDrawMode.OwnerDrawFixed;
        Appearance = TabAppearance.Normal;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ItemSize = new Size(184, 34);
        SizeMode = TabSizeMode.Fixed;
    }

    private void UpdateTabSizes()
    {
        if (_updatingTabSizes || TabCount <= 0 || Width <= 32)
        {
            return;
        }

        // Subtract 12px for SysTabControl32 left/right border insets so all tabs
        // fit on one row without triggering the horizontal up-down scroller.
        int w = Math.Max(100, (Width - 12) / TabCount);
        if (ItemSize.Width != w)
        {
            _updatingTabSizes = true;
            try
            {
                ItemSize = new Size(w, ItemSize.Height);
            }
            finally
            {
                _updatingTabSizes = false;
            }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateTabSizes();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        UpdateTabSizes();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        UpdateTabSizes();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateTabSizes();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int newHover = -1;
        for (int i = 0; i < TabCount; i++)
        {
            if (GetTabRect(i).Contains(e.Location))
            {
                newHover = i;
                break;
            }
        }
        if (newHover != _hoveredIndex)
        {
            _hoveredIndex = newHover;
            Cursor = _hoveredIndex >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        pevent.Graphics.Clear(Theme.Background);
    }

    private static GraphicsPath GetChamferedTab(Rectangle r, int cut)
    {
        GraphicsPath path = new();
        path.AddLine(r.Left, r.Bottom, r.Left, r.Top + cut);
        path.AddLine(r.Left + cut, r.Top, r.Right - cut, r.Top);
        path.AddLine(r.Right, r.Top + cut, r.Right, r.Bottom);
        path.CloseFigure();
        return path;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        DisposeTabFonts();
    }

    private void EnsureTabFonts()
    {
        FontFamily ff = Font.FontFamily;
        if (_tabFontReg != null && _tabFontBold != null && Equals(_cachedFontFamily, ff))
        {
            return;
        }
        DisposeTabFonts();
        _cachedFontFamily = ff;
        _tabFontReg = new Font(ff, 8.25F, FontStyle.Regular);
        _tabFontBold = new Font(ff, 8.25F, FontStyle.Bold);
    }

    private void DisposeTabFonts()
    {
        _tabFontReg?.Dispose();
        _tabFontBold?.Dispose();
        _tabFontReg = null;
        _tabFontBold = null;
        _cachedFontFamily = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeTabFonts();
            _cachedSelPath?.Dispose(); _cachedSelPath = null;
            _cachedHoverPath?.Dispose(); _cachedHoverPath = null;
            _cachedSelBrush?.Dispose(); _cachedSelBrush = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        EnsureTabFonts();

        // Active page container background
        Rectangle display = DisplayRectangle;
        g.FillRectangle(s_surfaceBrush, display);

        // Cyberpunk laser rail dividing the tab strip from the page area
        g.DrawLine(s_borderRailPen, 0, display.Top, Width, display.Top);

        for (int i = 0; i < TabCount; i++)
        {
            Rectangle r = GetTabRect(i);
            bool selected = SelectedIndex == i;
            bool hovered = _hoveredIndex == i;

            if (selected)
            {
                // Sci-fi chamfered tab card with subtle cyber gradient
                Rectangle tabCard = new(r.X + 2, r.Y + 2, r.Width - 4, r.Height);
                if (_cachedSelPath == null || _cachedSelRect != tabCard)
                {
                    _cachedSelPath?.Dispose();
                    _cachedSelBrush?.Dispose();
                    _cachedSelRect = tabCard;
                    _cachedSelPath = GetChamferedTab(tabCard, 6);
                    _cachedSelBrush = new LinearGradientBrush(tabCard, s_tabTopColor, Theme.Surface, LinearGradientMode.Vertical);
                }
                g.FillPath(_cachedSelBrush, _cachedSelPath);
                g.DrawPath(s_borderBrightPen, _cachedSelPath);

                // Dual-core glowing neon crimson laser bar flush with the divider rail
                int railY = Math.Max(r.Bottom, display.Top);
                g.FillRectangle(s_accentBrush, r.Left + 2, railY - 3, r.Width - 4, 3);
                g.FillRectangle(s_coreBrush, r.Left + 6, railY - 3, r.Width - 12, 1);
            }
            else if (hovered)
            {
                // Hover highlight with crimson pulse accent
                Rectangle tabCard = new(r.X + 2, r.Y + 4, r.Width - 4, r.Height - 2);
                if (_cachedHoverPath == null || _cachedHoverRect != tabCard)
                {
                    _cachedHoverPath?.Dispose();
                    _cachedHoverRect = tabCard;
                    _cachedHoverPath = GetChamferedTab(tabCard, 5);
                }
                g.FillPath(s_hoverBrush, _cachedHoverPath);
                g.DrawPath(s_hoverBorderPen, _cachedHoverPath);

                // Neon crimson hover indicator
                int railY = Math.Max(r.Bottom, display.Top);
                g.FillRectangle(s_hoverGlowBrush, r.Left + 4, railY - 2, r.Width - 8, 2);
            }

            Color textColor = selected ? Color.White : (hovered ? Theme.Text : Theme.TextMuted);
            Font f = selected ? _tabFontBold : _tabFontReg;

            TextRenderer.DrawText(
                g, TabPages[i].Text.Trim(), f, r,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
