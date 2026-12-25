using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MsiGf63Tuner.Common.UI;

/// <summary>
/// A sleek, high-contrast dark theme CheckBox matching the MSI gaming aesthetic.
/// Features a vivid Neon Red filled square with crisp white checkmark when checked,
/// and a stealth recessed dark box when unchecked, making active/inactive state immediately clear.
/// </summary>
public class DarkCheckBox : CheckBox
{
    private static readonly Pen s_disabledBorderPen = new(Color.FromArgb(50, 40, 48), 1.5f);
    private static readonly SolidBrush s_disabledCheckedFill = new(Color.FromArgb(80, 20, 30));
    private static readonly SolidBrush s_disabledUncheckedFill = new(Color.FromArgb(20, 20, 26));

    private static readonly SolidBrush s_checkedHoverFill = new(Theme.AccentHover);
    private static readonly SolidBrush s_checkedFill = new(Theme.Accent);
    private static readonly Pen s_checkedHoverBorderPen = new(Color.FromArgb(255, 120, 145), 1.5f);
    private static readonly Pen s_checkedBorderPen = new(Theme.Accent, 1.5f);

    private static readonly SolidBrush s_uncheckedHoverFill = new(Theme.SurfaceHover);
    private static readonly SolidBrush s_uncheckedFill = new(Theme.SurfaceAlt);
    private static readonly Pen s_uncheckedHoverBorderPen = new(Theme.AccentHover, 1.5f);
    private static readonly Pen s_uncheckedBorderPen = new(Theme.Border, 1.5f);

    private static readonly Pen s_checkPen = CreateCheckPen(Color.White);
    private static readonly Pen s_checkDisabledPen = CreateCheckPen(Color.FromArgb(170, 170, 170));

    private static readonly Color s_disabledTextColor = Color.FromArgb(90, 90, 105);

    private static Pen CreateCheckPen(Color color) => new(color, 2.2f)
    {
        StartCap = LineCap.Round,
        EndCap = LineCap.Round,
        LineJoin = LineJoin.Round,
    };

    private static readonly SolidBrush s_knobOn = new(Color.White);
    private static readonly SolidBrush s_knobOff = new(Color.FromArgb(0xB8, 0xAC, 0xB4));
    private static readonly SolidBrush s_knobDisabled = new(Color.FromArgb(0x66, 0x5E, 0x64));
    private static readonly Pen s_glowOnPen = new(Color.FromArgb(75, 0xFF, 0x00, 0x3C), 2.5f);

    private bool IsHovered;
    private Color _cachedBackColor = Color.Empty;
    private SolidBrush _cachedBackBrush;
    private Rectangle _cachedBoxRect;
    private GraphicsPath _cachedBoxPath;

    public DarkCheckBox()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size textSize = TextRenderer.MeasureText(
            Text,
            Font,
            Size.Empty,
            TextFormatFlags.Left | TextFormatFlags.SingleLine);
        return new Size(46 + textSize.Width + 10, Math.Max(24, textSize.Height + 6));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cachedBackBrush?.Dispose();
            _cachedBackBrush = null;
            _cachedBoxPath?.Dispose();
            _cachedBoxPath = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs eventargs)
    {
        base.OnMouseEnter(eventargs);
        IsHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs eventargs)
    {
        base.OnMouseLeave(eventargs);
        IsHovered = false;
        Invalidate();
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Walk up parent chain to find an opaque background so transparent
        // container panels do not leave ghost pixels from previous tabs.
        Color bgColor = Theme.Background;
        Control p = Parent;
        while (p != null)
        {
            if (p.BackColor != Color.Transparent && p.BackColor.A == 255)
            {
                bgColor = p.BackColor;
                break;
            }
            p = p.Parent;
        }

        if (_cachedBackBrush == null || _cachedBackColor != bgColor)
        {
            _cachedBackBrush?.Dispose();
            _cachedBackColor = bgColor;
            _cachedBackBrush = new SolidBrush(bgColor);
        }
        g.FillRectangle(_cachedBackBrush, ClientRectangle);

        const int trackW = 36;
        const int trackH = 18;
        int trackY = (Height - trackH) / 2;
        Rectangle trackRect = new(2, trackY, trackW, trackH);

        if (_cachedBoxPath == null || _cachedBoxRect != trackRect)
        {
            _cachedBoxPath?.Dispose();
            _cachedBoxRect = trackRect;
            _cachedBoxPath = GetRoundedRect(trackRect, trackH / 2);
        }

        SolidBrush trackFill;
        Pen trackBorder;
        Brush knobBrush;

        if (!Enabled)
        {
            trackBorder = s_disabledBorderPen;
            trackFill = Checked ? s_disabledCheckedFill : s_disabledUncheckedFill;
            knobBrush = s_knobDisabled;
        }
        else if (Checked)
        {
            trackFill = IsHovered ? s_checkedHoverFill : s_checkedFill;
            trackBorder = IsHovered ? s_checkedHoverBorderPen : s_checkedBorderPen;
            knobBrush = s_knobOn;
        }
        else
        {
            trackFill = IsHovered ? s_uncheckedHoverFill : s_uncheckedFill;
            trackBorder = IsHovered ? s_uncheckedHoverBorderPen : s_uncheckedBorderPen;
            knobBrush = IsHovered ? s_knobOn : s_knobOff;
        }

        if (Enabled && Checked)
        {
            g.DrawPath(s_glowOnPen, _cachedBoxPath);
        }

        g.FillPath(trackFill, _cachedBoxPath);
        g.DrawPath(trackBorder, _cachedBoxPath);

        const int knobD = 12;
        int knobX = Checked ? trackRect.Right - knobD - 3 : trackRect.Left + 3;
        int knobY = trackRect.Top + ((trackH - knobD) / 2);
        g.FillEllipse(knobBrush, knobX, knobY, knobD, knobD);

        // Draw label text
        int textX = trackRect.Right + 10;
        Rectangle textRect = new(textX, 0, Math.Max(0, Width - textX), Height);

        Color textColor;
        if (!Enabled)
        {
            textColor = s_disabledTextColor;
        }
        else if (Checked)
        {
            // Highlight Full Blast in bold accent when active, other labels in crisp white
            textColor = (Name == "chkFullBlast") ? Theme.Accent : Color.White;
        }
        else
        {
            textColor = IsHovered ? Color.White : Theme.TextMuted; // #A0A0B2
        }

        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, Text, Font, textRect, textColor, flags);
    }

    private static GraphicsPath GetRoundedRect(Rectangle bounds, int radius)
    {
        GraphicsPath path = new();
        int diameter = radius * 2;
        Rectangle arc = new(bounds.X, bounds.Y, diameter, diameter);

        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }
}
