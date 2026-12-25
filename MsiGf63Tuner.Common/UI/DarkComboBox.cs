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

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MsiGf63Tuner.Common.UI;

/// <summary>
/// A <see cref="ComboBox"/> whose drop-down button follows the dark theme.
/// </summary>
/// <remarks>
/// Even with <see cref="FlatStyle.Flat"/>, the drop-down button on the right
/// is painted by the system and stays a light grey square on a dark form.
/// There is no property for it, so this repaints that corner (and the border)
/// after the control has drawn itself.
/// </remarks>
public sealed class DarkComboBox : ComboBox
{
    private const int WM_PAINT = 0x000F;
    private const int ButtonWidth = 17;
    private bool _hovered;
    private Font _itemFontReg;
    private Font _itemFontBold;
    private Font _itemFontSource;
    private readonly Point[] _arrow = new Point[3];

    private static readonly SolidBrush s_accentBrush = new(Theme.Accent);
    private static readonly SolidBrush s_accentHoverBrush = new(Theme.AccentHover);
    private static readonly SolidBrush s_surfaceAltBrush = new(Theme.SurfaceAlt);
    private static readonly SolidBrush s_bgBrush = new(Theme.Background);
    private static readonly SolidBrush s_textBrush = new(Theme.Text);
    private static readonly SolidBrush s_disabledBrush = new(Theme.TextDisabled);
    private static readonly Pen s_borderPen = new(Theme.Border);
    private static readonly Pen s_accentPen = new(Theme.Accent);
    private static readonly Pen s_hoverPen = new(Theme.AccentHover);
    private static readonly Pen s_bracketPen = new(Theme.Accent, 1.5f);

    public DarkComboBox()
    {
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.SurfaceAlt;
        ForeColor = Theme.Text;
        DrawMode = DrawMode.OwnerDrawFixed;
    }

    protected override void OnMouseEnter(System.EventArgs e)
    {
        base.OnMouseEnter(e);
        if (Enabled)
        {
            _hovered = true;
            Cursor = Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(System.EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hovered)
        {
            _hovered = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    private Font GetItemFont(Font baseFont, bool bold)
    {
        if (!ReferenceEquals(baseFont, _itemFontSource))
        {
            _itemFontReg?.Dispose();
            _itemFontBold?.Dispose();
            _itemFontSource = baseFont;
            _itemFontReg = new Font(baseFont, FontStyle.Regular);
            _itemFontBold = new Font(baseFont, FontStyle.Bold);
        }
        return bold ? _itemFontBold : _itemFontReg;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _itemFontReg?.Dispose();
            _itemFontBold?.Dispose();
            _itemFontReg = null;
            _itemFontBold = null;
            _itemFontSource = null;
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Draws the list rows, which would otherwise use the system highlight.
    /// </summary>
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        bool selected = e.Index >= 0 &&
            (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        // Always paint the background, including when there is no selection
        // (e.Index < 0). Deferring to base.OnDrawItem() in that case left the
        // system's white background showing through on empty combo boxes.
        e.Graphics.FillRectangle(selected ? s_accentBrush : s_surfaceAltBrush, e.Bounds);

        if (e.Index < 0)
        {
            return;
        }

        Font f = GetItemFont(e.Font, selected);
        TextRenderer.DrawText(
            e.Graphics, GetItemText(Items[e.Index]), f, e.Bounds,
            selected ? Color.White : (Enabled ? Theme.Text : Theme.TextDisabled),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg != WM_PAINT)
        {
            return;
        }

        using Graphics g = Graphics.FromHwnd(Handle);
        SolidBrush backBrush = Enabled ? s_surfaceAltBrush : s_bgBrush;

        // paint over the system-drawn drop-down button
        Rectangle btn = new(Width - ButtonWidth - 1, 1, ButtonWidth, Height - 2);
        g.FillRectangle(backBrush, btn);

        // When disabled, Windows paints a light grey interior box over DropDownList;
        // repaint the text area in dark theme colors so it stays stealthy.
        if (!Enabled && DropDownStyle == ComboBoxStyle.DropDownList)
        {
            Rectangle textBoxRect = new(2, 2, System.Math.Max(0, Width - ButtonWidth - 3), System.Math.Max(0, Height - 4));
            g.FillRectangle(backBrush, textBoxRect);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(textBoxRect.X + 3, textBoxRect.Y, System.Math.Max(0, textBoxRect.Width - 4), textBoxRect.Height),
                Theme.TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // chevron
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cx = btn.Left + (btn.Width / 2);
        int cy = btn.Top + (btn.Height / 2);
        _arrow[0] = new Point(cx - 4, cy - 2);
        _arrow[1] = new Point(cx + 4, cy - 2);
        _arrow[2] = new Point(cx, cy + 3);

        bool active = Focused || DroppedDown || _hovered;
        SolidBrush arrowBrush = !Enabled ? s_disabledBrush
            : !active ? s_textBrush
            : (DroppedDown || !_hovered) ? s_accentBrush
            : s_accentHoverBrush;
        g.FillPolygon(arrowBrush, _arrow);

        // A flat border in the theme colour, instead of the 3D one.
        Pen borderPen = !active ? s_borderPen
            : (DroppedDown || !_hovered) ? s_accentPen
            : s_hoverPen;
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        g.DrawRectangle(borderPen, 1, 1, Width - 3, Height - 3);

        if (active && Enabled)
        {
            // Sci-Fi HUD corner bracket accents on top-left and bottom-right
            g.DrawLine(s_bracketPen, 0, 0, 5, 0);
            g.DrawLine(s_bracketPen, 0, 0, 0, 5);
            g.DrawLine(s_bracketPen, Width - 1, Height - 1, Width - 6, Height - 1);
            g.DrawLine(s_bracketPen, Width - 1, Height - 1, Width - 1, Height - 6);
        }
    }
}
