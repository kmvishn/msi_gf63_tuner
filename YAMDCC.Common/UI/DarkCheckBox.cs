using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace YAMDCC.Common.UI;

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

    private bool IsHovered;
    private Color _cachedBackColor = Color.Empty;
    private SolidBrush _cachedBackBrush;
    private Rectangle _cachedBoxRect;
    private GraphicsPath _cachedBoxPath;
    private readonly PointF[] _checkPoints = new PointF[3];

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
        return new Size(25 + textSize.Width + 8, Math.Max(20, textSize.Height + 4));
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

        const int boxSize = 16;
        int boxY = (Height - boxSize) / 2;
        Rectangle boxRect = new(1, boxY, boxSize, boxSize);

        if (_cachedBoxPath == null || _cachedBoxRect != boxRect)
        {
            _cachedBoxPath?.Dispose();
            _cachedBoxRect = boxRect;
            _cachedBoxPath = GetRoundedRect(boxRect, 3);
        }

        SolidBrush boxFill;
        Pen boxBorder;

        if (!Enabled)
        {
            boxBorder = s_disabledBorderPen;
            boxFill = Checked ? s_disabledCheckedFill : s_disabledUncheckedFill;
        }
        else if (Checked)
        {
            // Vivid Neon Red fill when enabled
            boxFill = IsHovered ? s_checkedHoverFill : s_checkedFill;
            boxBorder = IsHovered ? s_checkedHoverBorderPen : s_checkedBorderPen;
        }
        else
        {
            // Recessed dark charcoal fill when unchecked
            boxFill = IsHovered ? s_uncheckedHoverFill : s_uncheckedFill;
            boxBorder = IsHovered ? s_uncheckedHoverBorderPen : s_uncheckedBorderPen;
        }

        // Draw box with subtle 3px rounded corners
        g.FillPath(boxFill, _cachedBoxPath);
        g.DrawPath(boxBorder, _cachedBoxPath);

        // Draw crisp checkmark when Checked
        if (Checked)
        {
            _checkPoints[0] = new PointF(boxRect.Left + 3.5f, boxRect.Top + 8.5f);
            _checkPoints[1] = new PointF(boxRect.Left + 6.5f, boxRect.Top + 12.0f);
            _checkPoints[2] = new PointF(boxRect.Left + 12.5f, boxRect.Top + 4.5f);
            g.DrawLines(Enabled ? s_checkPen : s_checkDisabledPen, _checkPoints);
        }

        // Draw label text
        int textX = boxRect.Right + 8;
        Rectangle textRect = new(textX, 0, Width - textX, Height);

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
