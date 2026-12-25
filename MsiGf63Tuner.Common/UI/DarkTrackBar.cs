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
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MsiGf63Tuner.Common.UI;

/// <summary>
/// A slider drawn entirely in managed code, styled to match <see cref="Theme"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TrackBar"/> is a thin wrapper over the Win32 common control,
/// which paints itself from the system theme and ignores
/// <see cref="Control.BackColor"/> completely - on a dark form it stays a
/// bright white box. There is no way to recolour it, so this reimplements the
/// parts of its API that MSI GF63 Tuner uses and does all the painting itself.
/// </para>
/// <para>
/// Like <see cref="TrackBar"/>, a vertical slider puts
/// <see cref="Maximum"/> at the top.
/// </para>
/// </remarks>
public sealed class DarkTrackBar : Control, ISupportInitialize
{
    // TrackBar implements ISupportInitialize, so the designer emits
    // BeginInit()/EndInit() around it. Implemented as no-ops so generated
    // designer code keeps compiling unchanged.
    void ISupportInitialize.BeginInit() { }
    void ISupportInitialize.EndInit() { }

    private static readonly SolidBrush s_trackOnBrush = new(Theme.SurfaceAlt);
    private static readonly SolidBrush s_trackOffBrush = new(Theme.Background);
    private static readonly Pen s_trackBorderPen = new(Theme.Border);
    private static readonly SolidBrush s_disabledFillBrush = new(Theme.TextDisabled);
    private static readonly SolidBrush s_thumbHighlightBrush = new(Color.FromArgb(38, 28, 36));
    private static readonly SolidBrush s_thumbOnBrush = new(Theme.SurfaceHover);
    private static readonly SolidBrush s_thumbOffBrush = new(Theme.Background);
    private static readonly Pen s_thumbHighlightPen = new(Theme.Accent, 1.5f);
    private static readonly Pen s_thumbOnPen = new(Theme.BorderBright, 1f);
    private static readonly Pen s_thumbOffPen = new(Theme.Border, 1f);
    private static readonly Pen s_gripHighlightPen = new(Color.FromArgb(0xFF, 0xD0, 0xDC), 2.2f);
    private static readonly Pen s_gripOnPen = new(Theme.Accent, 2.2f);
    private static readonly Pen s_gripOffPen = new(Theme.TextDisabled, 2.2f);
    private static readonly Pen s_tickOnPen = new(Theme.Border);
    private static readonly Pen s_tickOffPen = new(Theme.Background);

    private int _min, _max = 10, _value;
    private int _tickFrequency = 1;
    private Orientation _orientation = Orientation.Horizontal;
    private TickStyle _tickStyle = TickStyle.BottomRight;
    private bool _dragging;
    private bool _hovered;

    private Rectangle _cachedThumbRect;
    private GraphicsPath _cachedThumbPath;
    private Rectangle _cachedFillRect;
    private bool _cachedFillVertical;
    private LinearGradientBrush _cachedFillBrush;

    /// <summary>Raised when <see cref="Value"/> changes for any reason.</summary>
    public event EventHandler ValueChanged;

    /// <summary>Raised when the user moves the slider.</summary>
    public event EventHandler Scroll;

    public DarkTrackBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cachedThumbPath?.Dispose();
            _cachedThumbPath = null;
            _cachedFillBrush?.Dispose();
            _cachedFillBrush = null;
        }
        base.Dispose(disposing);
    }

    #region Properties
    [DefaultValue(0)]
    public int Minimum
    {
        get => _min;
        set
        {
            _min = value;
            if (_max < _min) { _max = _min; }
            Value = _value;
            Invalidate();
        }
    }

    [DefaultValue(10)]
    public int Maximum
    {
        get => _max;
        set
        {
            _max = value;
            if (_min > _max) { _min = _max; }
            Value = _value;
            Invalidate();
        }
    }

    [DefaultValue(0)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = value < _min ? _min : value > _max ? _max : value;
            if (clamped == _value)
            {
                return;
            }
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DefaultValue(Orientation.Horizontal)]
    public Orientation Orientation
    {
        get => _orientation;
        set { _orientation = value; Invalidate(); }
    }

    [DefaultValue(1)]
    public int TickFrequency
    {
        get => _tickFrequency;
        set { _tickFrequency = value < 1 ? 1 : value; Invalidate(); }
    }

    [DefaultValue(TickStyle.BottomRight)]
    public TickStyle TickStyle
    {
        get => _tickStyle;
        set { _tickStyle = value; Invalidate(); }
    }

    /// <summary>Step used by Page Up/Page Down and clicking the track.</summary>
    [DefaultValue(5)]
    public int LargeChange { get; set; } = 5;

    /// <summary>Step used by the arrow keys and the mouse wheel.</summary>
    [DefaultValue(1)]
    public int SmallChange { get; set; } = 1;
    #endregion

    #region Geometry
    private const int ThumbShort = 18;   // thumb size across the track
    private const int ThumbLong = 11;    // thumb size along the track
    private const int TrackThickness = 5;

    private bool Vertical => _orientation == Orientation.Vertical;

    /// <summary>Length of travel available to the centre of the thumb.</summary>
    private int TrackLength =>
        (Vertical ? Height : Width) - ThumbLong;

    /// <summary>Fraction of the way from <see cref="Minimum"/> to <see cref="Maximum"/>.</summary>
    private float Fraction => _max == _min ? 0f : (_value - _min) / (float)(_max - _min);

    private Rectangle TrackRect()
    {
        if (Vertical)
        {
            int x = (Width - TrackThickness) / 2;
            return new Rectangle(x, ThumbLong / 2, TrackThickness, TrackLength);
        }
        int y = (Height - TrackThickness) / 2;
        return new Rectangle(ThumbLong / 2, y, TrackLength, TrackThickness);
    }

    private Rectangle ThumbRect()
    {
        int travel = (int)Math.Round(Fraction * TrackLength);
        if (Vertical)
        {
            // Maximum at the top, matching TrackBar
            int y = ThumbLong / 2 + TrackLength - travel - (ThumbLong / 2);
            return new Rectangle((Width - ThumbShort) / 2, y, ThumbShort, ThumbLong);
        }
        int x = travel;
        return new Rectangle(x, (Height - ThumbShort) / 2, ThumbLong, ThumbShort);
    }

    private int ValueFromPoint(Point p)
    {
        int travel = Vertical
            ? TrackLength - (p.Y - (ThumbLong / 2))
            : p.X - (ThumbLong / 2);

        float frac = TrackLength <= 0 ? 0f : travel / (float)TrackLength;
        frac = frac < 0f ? 0f : frac > 1f ? 1f : frac;
        return _min + (int)Math.Round(frac * (_max - _min));
    }
    #endregion

    #region Painting
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        Rectangle track = TrackRect();
        Rectangle thumb = ThumbRect();
        bool on = Enabled;

        // unfilled stealth track
        g.FillRectangle(on ? s_trackOnBrush : s_trackOffBrush, track);
        g.DrawRectangle(s_trackBorderPen, track);

        // filled portion, in luminous Cyber Neon Red gradient
        Rectangle fill = Vertical
            ? Rectangle.FromLTRB(track.Left, thumb.Top + (ThumbLong / 2), track.Right, track.Bottom)
            : Rectangle.FromLTRB(track.Left, track.Top, thumb.Left + (ThumbLong / 2), track.Bottom);

        if (fill.Width > 0 && fill.Height > 0)
        {
            if (on)
            {
                if (_cachedFillBrush == null || _cachedFillRect != fill || _cachedFillVertical != Vertical)
                {
                    _cachedFillBrush?.Dispose();
                    _cachedFillRect = fill;
                    _cachedFillVertical = Vertical;
                    _cachedFillBrush = new LinearGradientBrush(
                        fill,
                        Vertical ? Theme.AccentHover : Theme.Accent,
                        Vertical ? Theme.Accent : Theme.AccentHover,
                        Vertical ? LinearGradientMode.Vertical : LinearGradientMode.Horizontal);
                }
                g.FillRectangle(_cachedFillBrush, fill);
            }
            else
            {
                g.FillRectangle(s_disabledFillBrush, fill);
            }
        }

        DrawTicks(g, track, on);

        // Sci-Fi Chamfered Thumb Puck
        bool highlight = on && (_dragging || Focused || _hovered);
        Rectangle thumbCard = new(thumb.X, thumb.Y, thumb.Width - 1, thumb.Height - 1);

        if (_cachedThumbPath == null || _cachedThumbRect != thumbCard)
        {
            _cachedThumbPath?.Dispose();
            _cachedThumbRect = thumbCard;
            _cachedThumbPath = GetChamferedRect(thumbCard, 3);
        }

        g.FillPath(
            highlight ? s_thumbHighlightBrush : (on ? s_thumbOnBrush : s_thumbOffBrush),
            _cachedThumbPath);
        g.DrawPath(
            highlight ? s_thumbHighlightPen : (on ? s_thumbOnPen : s_thumbOffPen),
            _cachedThumbPath);

        // Center glowing cyber LED indicator pip on thumb
        Pen pGrip = on ? (highlight ? s_gripHighlightPen : s_gripOnPen) : s_gripOffPen;
        if (Vertical)
        {
            int cy = thumb.Top + (thumb.Height / 2);
            g.DrawLine(pGrip, thumb.Left + 3, cy, thumb.Right - 4, cy);
        }
        else
        {
            int cx = thumb.Left + (thumb.Width / 2);
            g.DrawLine(pGrip, cx, thumb.Top + 3, cx, thumb.Bottom - 4);
        }
    }

    private static GraphicsPath GetChamferedRect(Rectangle r, int cut)
    {
        GraphicsPath path = new();
        path.AddLine(r.Left, r.Top + cut, r.Left + cut, r.Top);
        path.AddLine(r.Right - cut, r.Top, r.Right, r.Top + cut);
        path.AddLine(r.Right, r.Bottom - cut, r.Right - cut, r.Bottom);
        path.AddLine(r.Left + cut, r.Bottom, r.Left, r.Bottom - cut);
        path.CloseFigure();
        return path;
    }

    private void DrawTicks(Graphics g, Rectangle track, bool on)
    {
        if (_tickStyle == TickStyle.None || _max <= _min)
        {
            return;
        }

        int steps = (_max - _min) / _tickFrequency;
        if (steps <= 0 || steps > 200)
        {
            return;
        }

        bool before = _tickStyle is TickStyle.TopLeft or TickStyle.Both;
        bool after = _tickStyle is TickStyle.BottomRight or TickStyle.Both;

        Pen p = on ? s_tickOnPen : s_tickOffPen;
        const int len = 4, gap = 3;

        for (int i = 0; i <= steps; i++)
        {
            int travel = (int)Math.Round(i / (float)steps * TrackLength);
            if (Vertical)
            {
                int y = (ThumbLong / 2) + TrackLength - travel;
                if (before) { g.DrawLine(p, track.Left - gap - len, y, track.Left - gap, y); }
                if (after) { g.DrawLine(p, track.Right + gap, y, track.Right + gap + len, y); }
            }
            else
            {
                int x = (ThumbLong / 2) + travel;
                if (before) { g.DrawLine(p, x, track.Top - gap - len, x, track.Top - gap); }
                if (after) { g.DrawLine(p, x, track.Bottom + gap, x, track.Bottom + gap + len); }
            }
        }
    }
    #endregion

    #region Interaction
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        Focus();
        _dragging = true;
        SetFromUser(ValueFromPoint(e.Location));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            SetFromUser(ValueFromPoint(e.Location));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Enabled && e.Delta != 0)
        {
            SetFromUser(_value + (e.Delta > 0 ? SmallChange : -SmallChange));
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right
            or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled)
        {
            return;
        }

        int v = _value;
        switch (e.KeyCode)
        {
            case Keys.Up or Keys.Right: v += SmallChange; break;
            case Keys.Down or Keys.Left: v -= SmallChange; break;
            case Keys.PageUp: v += LargeChange; break;
            case Keys.PageDown: v -= LargeChange; break;
            case Keys.Home: v = _max; break;
            case Keys.End: v = _min; break;
            default: return;
        }
        e.Handled = true;
        SetFromUser(v);
    }

    private void SetFromUser(int newValue)
    {
        int old = _value;
        Value = newValue;
        if (_value != old)
        {
            Scroll?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (Enabled)
        {
            _hovered = true;
            Cursor = Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hovered)
        {
            _hovered = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    #endregion
}
