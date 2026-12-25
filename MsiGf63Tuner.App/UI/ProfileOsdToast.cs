using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using MsiGf63Tuner.Common.UI;

namespace MsiGf63Tuner.App;

/// <summary>
/// A sleek, non-activating, center-bottom on-screen display (OSD) toast
/// that mimics the original MSI Center profile switch notification.
/// Renders smoothly over games and desktop without stealing focus.
/// </summary>
internal sealed class ProfileOsdToast : Form
{
    private static ProfileOsdToast _instance;
    private static readonly object _syncLock = new();

    private string _profileName = "BALANCED";
    private string _detail = "FAN & POWER PROFILE ACTIVE";
    private readonly Timer _animTimer;
    private int _holdTicks;
    private const int HoldDurationTicks = 120; // ~1.8 seconds at 15ms ticks
    private enum AnimState { FadingIn, Holding, FadingOut, Hidden }
    private AnimState _state = AnimState.Hidden;

    #region Window Attributes (Never steal focus, click-through, topmost)
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;   // clicks pass through
    private const int WS_EX_TOOLWINDOW = 0x00000080;    // hide from alt-tab
    private const int WS_EX_NOACTIVATE = 0x08000000;    // never steal focus
    private const int WS_EX_TOPMOST = 0x00000008;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            return cp;
        }
    }
    #endregion

    public ProfileOsdToast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        TopMost = true;
        BackColor = Color.FromArgb(16, 16, 21);
        Opacity = 0.0;

        _animTimer = new Timer { Interval = 15 };
        _animTimer.Tick += OnAnimTick;

        UpdateDimensions();
    }

    private void UpdateDimensions()
    {
        float scale = 1.0f;
        try { scale = CurrentAutoScaleDimensions.Height / 96f; }
        catch { }
        if (scale < 1.0f) { scale = 1.0f; }

        Width = (int)(360 * scale);
        Height = (int)(76 * scale);

        // Position horizontally centered, ~80px above primary screen bottom
        Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
        int x = workArea.Left + (workArea.Width - Width) / 2;
        int y = workArea.Bottom - Height - (int)(70 * scale);
        Location = new Point(x, y);
    }

    public static void ShowToast(string profileName, string detail = null)
    {
        if (string.IsNullOrWhiteSpace(profileName)) { return; }

        lock (_syncLock)
        {
            if (_instance == null || _instance.IsDisposed)
            {
                _instance = new ProfileOsdToast();
            }

            if (_instance.InvokeRequired)
            {
                _instance.BeginInvoke(new Action(() => _instance.InternalShow(profileName, detail)));
            }
            else
            {
                _instance.InternalShow(profileName, detail);
            }
        }
    }

    private void InternalShow(string profileName, string detail)
    {
        _profileName = profileName.Trim().ToUpperInvariant();
        _detail = string.IsNullOrWhiteSpace(detail)
            ? "MSI GF63 TUNER • PROFILE ACTIVE"
            : detail.Trim().ToUpperInvariant();

        UpdateDimensions();
        _holdTicks = 0;
        _state = AnimState.FadingIn;

        if (!Visible)
        {
            Opacity = 0.0;
            Show();
        }

        Invalidate();
        _animTimer.Start();
    }

    private void OnAnimTick(object sender, EventArgs e)
    {
        switch (_state)
        {
            case AnimState.FadingIn:
                if (Opacity < 0.96)
                {
                    Opacity = Math.Min(0.96, Opacity + 0.16);
                }
                else
                {
                    Opacity = 0.96;
                    _state = AnimState.Holding;
                    _holdTicks = 0;
                }
                break;

            case AnimState.Holding:
                _holdTicks++;
                if (_holdTicks >= HoldDurationTicks)
                {
                    _state = AnimState.FadingOut;
                }
                break;

            case AnimState.FadingOut:
                if (Opacity > 0.05)
                {
                    Opacity = Math.Max(0.0, Opacity - 0.08);
                }
                else
                {
                    Opacity = 0.0;
                    _state = AnimState.Hidden;
                    _animTimer.Stop();
                    Hide();
                }
                break;

            case AnimState.Hidden:
                _animTimer.Stop();
                Hide();
                break;
        }
    }

    private static readonly SolidBrush s_bgBrush = new(Color.FromArgb(16, 16, 22));
    private static readonly Pen s_borderPen = new(Theme.Accent, 1.8f);
    private static readonly SolidBrush s_badgeBgBrush = new(Color.FromArgb(28, 20, 24));
    private static readonly Pen s_badgeBorderPen = new(Color.FromArgb(90, Theme.Accent), 1.2f);
    private static readonly SolidBrush s_titleBrush = new(Color.White);
    private static readonly SolidBrush s_subBrush = new(Theme.TextMuted);
    private static readonly Font s_symFont = new("Segoe UI Emoji", 16F, FontStyle.Bold);
    private static readonly Font s_titleFont = new("Segoe UI", 12.5F, FontStyle.Bold);
    private static readonly Font s_subFont = new("Segoe UI", 8.2F, FontStyle.Bold);
    private static readonly StringFormat s_sfSym = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
    };
    private static readonly StringFormat s_sfText = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
    };

    private int _paintW = -1, _paintH = -1;
    private GraphicsPath _outerPath, _badgePath, _stripePath;
    private LinearGradientBrush _shineBrush, _stripeBrush;

    private void EnsurePaintCache()
    {
        if (_outerPath != null && _paintW == Width && _paintH == Height)
        {
            return;
        }
        DisposePaintCache();
        _paintW = Width;
        _paintH = Height;

        Rectangle rect = new(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
        _outerPath = GetRoundedRect(rect, 14);
        Rectangle topShine = new(rect.X, rect.Y, rect.Width, Math.Max(1, rect.Height / 2));
        _shineBrush = new LinearGradientBrush(
            topShine,
            Color.FromArgb(40, 255, 255, 255),
            Color.FromArgb(0, 255, 255, 255),
            LinearGradientMode.Vertical);

        int badgeSize = Math.Max(8, Height - 24);
        _badgePath = GetRoundedRect(new Rectangle(14, 12, badgeSize, badgeSize), 8);

        const int stripeHeight = 3;
        const int stripeMargin = 40;
        Rectangle stripeRect = new(stripeMargin, Height - stripeHeight - 3, Math.Max(4, Width - (stripeMargin * 2)), stripeHeight);
        _stripePath = GetRoundedRect(stripeRect, 2);
        _stripeBrush = new LinearGradientBrush(
            stripeRect,
            Color.FromArgb(0, Theme.Accent),
            Theme.Accent,
            LinearGradientMode.Horizontal);
        _stripeBrush.SetBlendTriangularShape(0.5f);
    }

    private void DisposePaintCache()
    {
        _outerPath?.Dispose(); _outerPath = null;
        _badgePath?.Dispose(); _badgePath = null;
        _stripePath?.Dispose(); _stripePath = null;
        _shineBrush?.Dispose(); _shineBrush = null;
        _stripeBrush?.Dispose(); _stripeBrush = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer?.Stop();
            _animTimer?.Dispose();
            DisposePaintCache();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsurePaintCache();

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        // 1. Draw rounded capsule background (Obsidian dark glass)
        g.FillPath(s_bgBrush, _outerPath);

        Rectangle topShine = new(1, 1, Math.Max(4, Width - 3), Math.Max(1, (Height - 3) / 2));
        g.SetClip(_outerPath);
        g.FillRectangle(_shineBrush, topShine);
        g.ResetClip();

        // Neon Red gaming border
        g.DrawPath(s_borderPen, _outerPath);

        // 2. Icon Badge on Left
        int badgeSize = Height - 24;
        const int badgeX = 14, badgeY = 12;
        Rectangle badgeRect = new(badgeX, badgeY, badgeSize, badgeSize);

        g.FillPath(s_badgeBgBrush, _badgePath);
        g.DrawPath(s_badgeBorderPen, _badgePath);

        // Determine symbol and color based on active profile
        string symbol = "⚡";
        Color symColor = Theme.Accent;

        if (_profileName.Contains("COOLER BOOST"))
        {
            symbol = "🌪️";
            symColor = Color.FromArgb(0, 200, 255);
        }
        else if (_profileName.Contains("SILENT"))
        {
            symbol = "🌙";
            symColor = Color.FromArgb(100, 220, 255);
        }
        else if (_profileName.Contains("SUPER BATTERY") || _profileName.Contains("BATTERY"))
        {
            symbol = "🔋";
            symColor = Color.FromArgb(80, 240, 120);
        }
        else if (_profileName.Contains("BALANCED"))
        {
            symbol = "⚖️";
            symColor = Color.FromArgb(240, 240, 255);
        }
        else if (_profileName.Contains("SUSTAINED"))
        {
            symbol = "🔥";
            symColor = Color.FromArgb(255, 120, 40);
        }

        using (SolidBrush symBrush = new(symColor))
        {
            g.DrawString(symbol, s_symFont, symBrush, badgeRect, s_sfSym);
        }

        // 3. Text Layout (Title + Subtitle)
        int textX = badgeX + badgeSize + 14;
        int textWidth = Width - textX - 16;

        g.DrawString(_profileName, s_titleFont, s_titleBrush, new Rectangle(textX, 14, textWidth, 26), s_sfText);
        g.DrawString(_detail, s_subFont, s_subBrush, new Rectangle(textX, 41, textWidth, 18), s_sfText);

        // 4. Subtle bottom glowing red accent stripe
        g.FillPath(_stripeBrush, _stripePath);
    }

    private static GraphicsPath GetRoundedRect(Rectangle bounds, int radius)
    {
        GraphicsPath path = new();
        int diameter = radius * 2;
        Rectangle arc = new(bounds.X, bounds.Y, diameter, diameter);

        // top left
        path.AddArc(arc, 180, 90);

        // top right
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);

        // bottom right
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);

        // bottom left
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);

        path.CloseFigure();
        return path;
    }
}

