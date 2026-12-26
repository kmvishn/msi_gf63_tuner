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
using System.Windows.Forms;

namespace MsiGf63Tuner.Common.UI;

/// <summary>
/// Modern MSI Dragon theme extensions - adds card panels, glow effects, 
/// and MSI-branded styling on top of the base Theme.
/// </summary>
public static class ModernTheme
{
    #region Extended Palette

    // Flagship anodized obsidian palette (matches MS-16R7 Telemetry Deck)
    public static readonly Color BackgroundDeep = Color.FromArgb(0x06, 0x07, 0x09);
    public static readonly Color SurfaceCard = Color.FromArgb(0x0D, 0x10, 0x16);
    public static readonly Color SurfaceCardHover = Color.FromArgb(0x14, 0x19, 0x23);
    public static readonly Color SurfaceElevated = Color.FromArgb(0x11, 0x15, 0x1D);
    public static readonly Color SurfaceGlass = Color.FromArgb(0x15, 0x1A, 0x24);

    // MSI Dragon Red variants
    public static readonly Color MsiRed = Color.FromArgb(0xFF, 0x00, 0x3C);       // Primary MSI red
    public static readonly Color MsiRedGlow = Color.FromArgb(0xFF, 0x26, 0x58);   // Hover glow
    public static readonly Color MsiRedDim = Color.FromArgb(0x40, 0xFF, 0x00, 0x3C); // Subtle background tint
    public static readonly Color MsiRedPressed = Color.FromArgb(0xCC, 0x00, 0x30);

    // Accent colors for different data types (zero green — unified blue/white/orange/amber/crimson)
    public static readonly Color CpuCyan = Color.FromArgb(0x38, 0xB6, 0xFF);
    public static readonly Color GpuAmber = Color.FromArgb(0xF5, 0xB8, 0x14);
    public static readonly Color MemGreen = Color.FromArgb(0x88, 0x93, 0xA6);
    public static readonly Color FanRed = Color.FromArgb(0xFF, 0x26, 0x58);
    public static readonly Color BatteryBlue = Color.FromArgb(0x38, 0xB6, 0xFF);
    public static readonly Color CyberEmber = Color.FromArgb(0xFF, 0x8C, 0x2A);
    public static readonly Color CyberRuby = Color.FromArgb(0xFF, 0x26, 0x58);

    // Text hierarchy
    public static readonly Color TextPrimary = Color.FromArgb(0xF0, 0xF3, 0xF8);
    public static readonly Color TextSecondary = Color.FromArgb(0x9E, 0xA7, 0xB8);
    public static readonly Color TextMuted = Color.FromArgb(0x5E, 0x67, 0x78);
    public static readonly Color TextDisabled = Color.FromArgb(0x3B, 0x42, 0x50);

    // Borders
    public static readonly Color BorderSubtle = Color.FromArgb(0x18, 0x1D, 0x28);
    public static readonly Color BorderDefault = Color.FromArgb(0x20, 0x26, 0x33);
    public static readonly Color BorderBright = Color.FromArgb(0x3A, 0x43, 0x56);
    public static readonly Color BorderAccent = Color.FromArgb(0xFF, 0x00, 0x3C);

    #endregion

    #region Drawing Helpers

    /// <summary>Rounded rectangle path for modern cards.</summary>
    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        GraphicsPath path = new();
        
        // Handle edge cases: rect too small or negative
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            // Return a simple rect path as fallback
            path.AddRectangle(new Rectangle(0, 0, Math.Max(1, rect.Width), Math.Max(1, rect.Height)));
            return path;
        }
        
        int d = radius * 2;
        
        // Clamp radius to not exceed half width/height
        int maxRadius = Math.Min(rect.Width, rect.Height) / 2;
        if (radius > maxRadius)
        {
            radius = maxRadius;
            d = radius * 2;
        }
        
        if (d <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }
        
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Draw a modern card panel with optional glow border.</summary>
    public static void DrawCard(Graphics g, Rectangle rect, bool highlighted = false, bool hasGlow = false)
    {
        using GraphicsPath path = RoundedRect(rect, 8);
        
        // Background
        using (SolidBrush bg = new(SurfaceCard))
        {
            g.FillPath(bg, path);
        }

        // Border
        using (Pen border = new(highlighted ? BorderAccent : BorderDefault, highlighted ? 2 : 1))
        {
            g.DrawPath(border, path);
        }

        // Subtle inner highlight
        Rectangle inner = Rectangle.Inflate(rect, -1, -1);
        using GraphicsPath innerPath = RoundedRect(inner, 7);
        using (Pen innerHighlight = new(Color.FromArgb(30, 255, 255, 255), 1))
        {
            g.DrawPath(innerHighlight, innerPath);
        }

        // Accent glow on hover/focus
        if (hasGlow)
        {
            using (Pen glow = new(Color.FromArgb(60, MsiRed.R, MsiRed.G, MsiRed.B), 3))
            {
                g.DrawPath(glow, path);
            }
        }
    }

    /// <summary>Draw a gradient accent bar (for progress, sliders, etc.)</summary>
    public static void DrawAccentBar(Graphics g, Rectangle rect, float progress, Color startColor, Color endColor, int radius = 4)
    {
        if (progress <= 0) return;
        float clamped = progress < 0 ? 0 : (progress > 1 ? 1 : progress);
        int w = (int)(rect.Width * clamped);
        if (w < 2) w = 2;
        
        Rectangle barRect = new(rect.X, rect.Y, w, rect.Height);
        using GraphicsPath path = RoundedRect(barRect, radius);
        
        using LinearGradientBrush brush = new(barRect, startColor, endColor, LinearGradientMode.Horizontal);
        g.FillPath(brush, path);
    }

    /// <summary>Draw text with subtle glow effect for headers.</summary>
    public static void DrawGlowText(Graphics g, string text, Font font, Point location, Color textColor, Color glowColor, int glowRadius = 4)
    {
        // Draw glow layers
        for (int i = glowRadius; i > 0; i--)
        {
            using (SolidBrush glowBrush = new(Color.FromArgb(20 * (glowRadius - i + 1) / glowRadius, glowColor)))
            {
                g.DrawString(text, font, glowBrush, location.X + i, location.Y + i);
                g.DrawString(text, font, glowBrush, location.X - i, location.Y - i);
                g.DrawString(text, font, glowBrush, location.X + i, location.Y - i);
                g.DrawString(text, font, glowBrush, location.X - i, location.Y + i);
            }
        }
        
        // Draw main text
        using (SolidBrush mainBrush = new(textColor))
        {
            g.DrawString(text, font, mainBrush, location);
        }
    }

    /// <summary>Create a vertical gradient brush for card backgrounds.</summary>
    public static LinearGradientBrush VerticalCardBrush(Rectangle rect)
    {
        return new LinearGradientBrush(
            rect,
            Color.FromArgb(0x12, 0x16, 0x20),
            Color.FromArgb(0x0A, 0x0D, 0x14),
            LinearGradientMode.Vertical);
    }

    #endregion

    #region Control Factories

    /// <summary>Double-buffered panel that caches its chamfered geometry and background gradient.</summary>
    public sealed class CyberPanel : Panel
    {
        private int _cachedW = -1, _cachedH = -1, _cachedCut = -1;
        private GraphicsPath _cachedPath;
        private LinearGradientBrush _cachedBgBrush;

        public CyberPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        internal void DrawCachedCard(Graphics g, Color accent, int cut, int arm)
        {
            if (Width <= cut + 4 || Height <= cut + 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_cachedPath == null || _cachedW != Width || _cachedH != Height || _cachedCut != cut)
            {
                _cachedPath?.Dispose();
                _cachedBgBrush?.Dispose();
                _cachedW = Width;
                _cachedH = Height;
                _cachedCut = cut;

                int r = Width - 1;
                int b = Height - 1;
                int cutBl = Math.Max(4, cut - 2);
                GraphicsPath path = new();
                path.AddLine(0, 0, r - cut, 0);
                path.AddLine(r - cut, 0, r, cut);
                path.AddLine(r, cut, r, b);
                path.AddLine(r, b, cutBl, b);
                path.AddLine(cutBl, b, 0, b - cutBl);
                path.CloseFigure();
                _cachedPath = path;

                _cachedBgBrush = new LinearGradientBrush(
                    new Rectangle(0, 0, Width, Height),
                    Color.FromArgb(0x14, 0x10, 0x19),
                    Color.FromArgb(0x09, 0x08, 0x0D),
                    LinearGradientMode.Vertical);
            }

            g.FillPath(_cachedBgBrush, _cachedPath);
            // Faint top edge inner specular highlight for armored cockpit depth
            g.DrawLine(s_cyberTopSpecPen, 2, 1, Math.Max(2, Width - cut - 4), 1);
            g.DrawPath(s_cyberBorderPen, _cachedPath);
            DrawCyberCardAccents(g, Width - 1, Height - 1, accent, cut, arm);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cachedPath?.Dispose();
                _cachedPath = null;
                _cachedBgBrush?.Dispose();
                _cachedBgBrush = null;
            }
            base.Dispose(disposing);
        }
    }

    private static readonly Pen s_cyberBorderPen = new(BorderDefault, 1f);
    private static readonly Pen s_cyberTopSpecPen = new(Color.FromArgb(26, 255, 255, 255), 1f);
    private static readonly Color s_dotGridColor = Color.FromArgb(22, 0xFF, 0x20, 0x4E);
    private static readonly Dictionary<int, TextureBrush> s_dotGridBrushes = [];
    private static readonly Dictionary<int, Pen> s_cyberAccentPens = [];

    /// <summary>Draws a faint sci-fi micro-dot grid backdrop using a cached TextureBrush (1 blit).</summary>
    public static void DrawDotGrid(Graphics g, Rectangle rect, int step = 22)
    {
        if (step < 8 || rect.Width <= 0 || rect.Height <= 0) return;
        if (!s_dotGridBrushes.TryGetValue(step, out TextureBrush brush))
        {
            using Bitmap tile = new(step, step);
            tile.SetPixel(step / 2, step / 2, s_dotGridColor);
            brush = new TextureBrush(tile, WrapMode.Tile);
            s_dotGridBrushes[step] = brush;
        }
        g.FillRectangle(brush, rect);
    }

    private static void DrawCyberCardAccents(Graphics g, int r, int b, Color accent, int cut, int arm)
    {
        int key = accent.ToArgb();
        if (!s_cyberAccentPens.TryGetValue(key, out Pen hudPen))
        {
            hudPen = new Pen(accent, 1.8f);
            s_cyberAccentPens[key] = hudPen;
        }
        int cutBl = Math.Max(4, cut - 2);
        // Top-left tactical bracket
        g.DrawLine(hudPen, 0, 0, arm + 6, 0);
        g.DrawLine(hudPen, 0, 0, 0, arm);
        // Top-right chamfer laser highlight
        g.DrawLine(hudPen, r - cut, 0, r, cut);
        // Bottom-left chamfer accent
        g.DrawLine(hudPen, 0, b - cutBl, cutBl, b);
        // Bottom-right corner bracket
        g.DrawLine(hudPen, r - arm / 2 - 2, b, r, b);
        g.DrawLine(hudPen, r, b - arm / 2 - 2, r, b);
    }

    /// <summary>Draw a chamfered Red &amp; Black cyberpunk card silhouette.</summary>
    public static void DrawCyberCard(Graphics g, int width, int height, Color accent, int cut = 8, int arm = 10)
    {
        if (width <= cut + 4 || height <= cut + 4) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int r = width - 1;
        int b = height - 1;

        using GraphicsPath path = new();
        path.AddLine(0, 0, r - cut, 0);
        path.AddLine(r - cut, 0, r, cut);
        path.AddLine(r, cut, r, b);
        path.AddLine(r, b, 0, b);
        path.CloseFigure();

        using (LinearGradientBrush bg = new(
            new Rectangle(0, 0, width, height),
            Color.FromArgb(0x12, 0x10, 0x16),
            Color.FromArgb(0x08, 0x07, 0x0B),
            LinearGradientMode.Vertical))
        {
            g.FillPath(bg, path);
        }

        g.DrawPath(s_cyberBorderPen, path);
        DrawCyberCardAccents(g, r, b, accent, cut, arm);
    }

    /// <summary>Create a modern chamfered cyberpunk card panel.</summary>
    public static Panel CreateCard(string title = null, string subtitle = null, Color? accentColor = null)
    {
        Color accent = accentColor ?? MsiRed;
        CyberPanel card = new()
        {
            BackColor = BackgroundDeep,
            Padding = new Padding(14, 10, 14, 12),
            Margin = new Padding(0, 0, 0, 10),
            AutoSize = true,
            MaximumSize = new Size(0, 0),
        };

        card.Paint += (s, e) =>
        {
            ((CyberPanel)s).DrawCachedCard(e.Graphics, accent, 8, 10);
        };

        if (!string.IsNullOrEmpty(subtitle))
        {
            Label lblSub = new()
            {
                Text = subtitle,
                AutoSize = true,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                ForeColor = TextMuted,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 6),
                Dock = DockStyle.Top,
            };
            card.Controls.Add(lblSub);
        }

        if (!string.IsNullOrEmpty(title))
        {
            Label lblTitle = new()
            {
                Text = title.ToUpperInvariant(),
                AutoSize = true,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = accent,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, subtitle != null ? 2 : 6),
                Dock = DockStyle.Top,
            };
            card.Controls.Add(lblTitle);
        }

        // In WinForms, DockStyle.Top docks from highest index to 0; BringToFront()
        // places newly added content at index 0 so it docks BELOW the headers.
        card.ControlAdded += (s, e) =>
        {
            if (e.Control is not null && e.Control.Dock == DockStyle.Top)
            {
                e.Control.BringToFront();
            }
        };

        return card;
    }

    /// <summary>
    /// Create a chamfered cyberpunk card with a TableLayoutPanel-stacked header and body
    /// so titles, subtitles, and controls never overlap or reorder.
    /// </summary>
    public static CyberPanel CreateCyberCard(string title, string subtitle, Color accent, Control body, Padding? padding = null)
    {
        CyberPanel card = new()
        {
            BackColor = BackgroundDeep,
            Padding = padding ?? new Padding(12, 8, 12, 8),
            Margin = new Padding(0),
        };

        card.Paint += (s, e) =>
        {
            ((CyberPanel)s).DrawCachedCard(e.Graphics, accent, 8, 10);
        };

        bool hasSub = !string.IsNullOrEmpty(subtitle);
        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = hasSub ? 3 : 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (hasSub)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        int row = 0;
        Label lblTitle = new()
        {
            Text = title.ToUpperInvariant(),
            AutoSize = true,
            UseMnemonic = false,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = accent,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, hasSub ? 1 : 4),
        };
        layout.Controls.Add(lblTitle, 0, row++);

        if (hasSub)
        {
            Label lblSub = new()
            {
                Text = subtitle,
                AutoSize = true,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Regular),
                ForeColor = TextMuted,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 6),
            };
            layout.Controls.Add(lblSub, 0, row++);
        }

        if (body != null)
        {
            body.Dock = DockStyle.Fill;
            layout.Controls.Add(body, 0, row);
        }

        card.Controls.Add(layout);
        return card;
    }

    /// <summary>Create a modern metric display (label + value).</summary>
    public static (Label Caption, Label Value) CreateMetricRow(string caption, string initialValue = "--", Color? valueColor = null, bool isLarge = false)
    {
        Label lblCaption = new()
        {
            Text = caption,
            AutoSize = true,
            Font = new Font("Segoe UI", isLarge ? 9F : 8.5F, FontStyle.Regular),
            ForeColor = TextSecondary,
            Margin = new Padding(0, 4, 8, 4),
            Anchor = AnchorStyles.Left,
        };

        Label lblValue = new()
        {
            Text = initialValue,
            AutoSize = true,
            Font = new Font("Consolas", isLarge ? 11F : 9.5F, FontStyle.Bold),
            ForeColor = valueColor ?? TextPrimary,
            Margin = new Padding(0, 4, 0, 4),
            Anchor = AnchorStyles.Right,
        };

        return (lblCaption, lblValue);
    }

    /// <summary>Create a modern button with MSI styling.</summary>
    public static Button CreateButton(string text, bool isPrimary = false, int width = 120, int height = 36)
    {
        Button btn = new()
        {
            Text = text,
            Width = width,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };

        if (isPrimary)
        {
            btn.BackColor = MsiRed;
            btn.ForeColor = Color.White;
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = MsiRedGlow;
            btn.FlatAppearance.MouseDownBackColor = MsiRedPressed;
        }
        else
        {
            btn.BackColor = SurfaceCard;
            btn.ForeColor = TextPrimary;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = BorderDefault;
            btn.FlatAppearance.MouseOverBackColor = SurfaceCardHover;
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(0x20, MsiRed.R, MsiRed.G, MsiRed.B);
        }

        btn.MouseEnter += (s, e) => 
        {
            Button b = (Button)s;
            if (!isPrimary) b.FlatAppearance.BorderColor = MsiRed;
        };
        btn.MouseLeave += (s, e) => 
        {
            Button b = (Button)s;
            if (!isPrimary) b.FlatAppearance.BorderColor = BorderDefault;
        };

        return btn;
    }

    /// <summary>Create a modern numeric up/down with dark styling.</summary>
    public static NumericUpDown CreateNumericUpDown(int min, int max, int value, int width = 80)
    {
        NumericUpDown nud = new()
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Width = width,
            Font = new Font("Consolas", 10F, FontStyle.Bold),
            TextAlign = HorizontalAlignment.Center,
            BorderStyle = BorderStyle.None,
            BackColor = SurfaceCard,
            ForeColor = TextPrimary,
        };

        // Style the internal textbox
        foreach (Control c in nud.Controls)
        {
            c.BackColor = SurfaceCard;
            c.ForeColor = TextPrimary;
        }

        nud.EnabledChanged += (s, e) =>
        {
            NumericUpDown n = (NumericUpDown)s;
            n.BackColor = n.Enabled ? SurfaceCard : BackgroundDeep;
            n.ForeColor = n.Enabled ? TextPrimary : TextDisabled;
            foreach (Control c in n.Controls)
            {
                c.BackColor = n.BackColor;
                c.ForeColor = n.ForeColor;
            }
        };

        return nud;
    }

    /// <summary>Create a modern trackbar with custom rendering.</summary>
    public static TrackBar CreateTrackBar(int min, int max, int value, int width = 200)
    {
        TrackBar tb = new()
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Width = width,
            Height = 24,
            TickStyle = TickStyle.None,
            BackColor = Color.Transparent,
        };

        tb.Paint += (s, e) =>
        {
            TrackBar t = (TrackBar)s;
            Rectangle trackRect = new Rectangle(8, 10, t.Width - 16, 4);
            
            // Background track
            using (SolidBrush bg = new(SurfaceCard))
            {
                e.Graphics.FillRectangle(bg, trackRect);
            }
            using (Pen border = new(BorderDefault, 1))
            {
                e.Graphics.DrawRectangle(border, trackRect);
            }

            // Filled portion
            float progress = (float)(t.Value - t.Minimum) / (t.Maximum - t.Minimum);
            int fillWidth = (int)(trackRect.Width * progress);
            Rectangle fillRect = new Rectangle(trackRect.X, trackRect.Y, fillWidth, trackRect.Height);
            
            using LinearGradientBrush brush = new(fillRect, MsiRed, MsiRedGlow, LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, fillRect);

            // Thumb
            int thumbX = trackRect.X + fillWidth - 6;
            Rectangle thumbRect = new Rectangle(thumbX, 6, 12, 12);
            using (SolidBrush thumbBrush = new(MsiRed))
            {
                e.Graphics.FillEllipse(thumbBrush, thumbRect);
            }
            using (Pen thumbBorder = new(Color.White, 2))
            {
                e.Graphics.DrawEllipse(thumbBorder, thumbRect);
            }
        };

        return tb;
    }

    #endregion

    #region Form-Level Styling

    /// <summary>Apply modern MSI styling to a form after Theme.Apply().</summary>
    public static void ApplyModern(Form form)
    {
        if (form is null) return;

        // Even deeper background
        form.BackColor = BackgroundDeep;
        
        // Ensure dark title bar
        Theme.UseDarkTitleBar(form);
        form.HandleCreated += (s, e) => Theme.UseDarkTitleBar((Form)s);

        // Add subtle form border glow
        form.Paint += (s, e) =>
        {
            Form f = (Form)s;
            Rectangle rect = new Rectangle(0, 0, f.Width - 1, f.Height - 1);
            using GraphicsPath path = RoundedRect(rect, 0); // Sharp corners for main form
            
            // Very subtle outer glow
            using (Pen glow = new(Color.FromArgb(30, MsiRed.R, MsiRed.G, MsiRed.B), 1))
            {
                e.Graphics.DrawRectangle(glow, rect);
            }
        };
    }

    /// <summary>Apply modern MSI styling to a generic control (TabPage, Panel, etc.).</summary>
    public static void ApplyModern(Control control)
    {
        if (control is null) return;
        control.BackColor = BackgroundDeep;
        control.ForeColor = TextPrimary;
    }

    /// <summary>Apply modern styling to a NumericUpDown.</summary>
    public static void ApplyModern(NumericUpDown nud)
    {
        if (nud is null) return;
        nud.BackColor = nud.Enabled ? SurfaceCard : BackgroundDeep;
        nud.ForeColor = nud.Enabled ? TextPrimary : TextDisabled;
        nud.BorderStyle = BorderStyle.None;
        foreach (Control c in nud.Controls)
        {
            c.BackColor = nud.BackColor;
            c.ForeColor = nud.ForeColor;
        }
        nud.EnabledChanged += (s, e) =>
        {
            NumericUpDown n = (NumericUpDown)s;
            n.BackColor = n.Enabled ? SurfaceCard : BackgroundDeep;
            n.ForeColor = n.Enabled ? TextPrimary : TextDisabled;
            foreach (Control c in n.Controls)
            {
                c.BackColor = n.BackColor;
                c.ForeColor = n.ForeColor;
            }
        };
    }

    /// <summary>Apply modern styling to a CheckBox/DarkCheckBox.</summary>
    public static void ApplyModern(CheckBox cb)
    {
        if (cb is null) return;
        cb.FlatStyle = FlatStyle.Flat;
        cb.ForeColor = TextPrimary;
        cb.FlatAppearance.BorderColor = BorderDefault;
        cb.FlatAppearance.CheckedBackColor = MsiRed;
        cb.Cursor = Cursors.Hand;
    }

    /// <summary>Apply modern styling to a ComboBox/DarkComboBox.</summary>
    public static void ApplyModern(ComboBox cb)
    {
        if (cb is null) return;
        cb.FlatStyle = FlatStyle.Flat;
        cb.BackColor = Theme.SurfaceAlt;
        cb.ForeColor = TextPrimary;
    }

    /// <summary>Style a TabControl with modern MSI cyberpunk tabs.</summary>
    public static void StyleModernTabs(TabControl tc)
    {
        if (tc is null) return;

        tc.BackColor = BackgroundDeep;
        tc.ForeColor = TextPrimary;

        if (tc is not DarkTabControl)
        {
            tc.DrawMode = TabDrawMode.OwnerDrawFixed;
            tc.ItemSize = new Size(165, 36);
            tc.SizeMode = TabSizeMode.Fixed;
            tc.Padding = new Point(12, 6);

            tc.DrawItem -= ModernTabDrawItem;
            tc.DrawItem += ModernTabDrawItem;
        }

        foreach (TabPage page in tc.TabPages)
        {
            page.BackColor = BackgroundDeep;
            page.ForeColor = TextPrimary;
            page.Padding = new Padding(12, 8, 12, 10);
        }
    }

    private static readonly SolidBrush s_tabBgSelectedBrush = new(SurfaceCard);
    private static readonly SolidBrush s_tabBgIdleBrush = new(BackgroundDeep);
    private static readonly SolidBrush s_tabAccentBrush = new(MsiRed);
    private static readonly Pen s_tabGlowPen = new(Color.FromArgb(40, MsiRed.R, MsiRed.G, MsiRed.B), 2);
    private static readonly Font s_tabFontReg = new("Segoe UI", 9F, FontStyle.Regular);
    private static readonly Font s_tabFontBold = new("Segoe UI", 9F, FontStyle.Bold);

    private static void ModernTabDrawItem(object sender, DrawItemEventArgs e)
    {
        TabControl tc = (TabControl)sender;
        if (e.Index < 0 || e.Index >= tc.TabPages.Count) return;

        TabPage page = tc.TabPages[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Rectangle r = e.Bounds;
        r.Inflate(-4, -2); // Padding inside tab

        // Background
        e.Graphics.FillRectangle(selected ? s_tabBgSelectedBrush : s_tabBgIdleBrush, r);

        // Bottom accent line for selected
        if (selected)
        {
            e.Graphics.FillRectangle(s_tabAccentBrush, r.Left, r.Bottom - 3, r.Width, 3);
            e.Graphics.DrawLine(s_tabGlowPen, r.Left, r.Bottom - 3, r.Right, r.Bottom - 3);
        }

        // Text
        TextRenderer.DrawText(
            e.Graphics, page.Text, selected ? s_tabFontBold : s_tabFontReg, r,
            selected ? TextPrimary : TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    #endregion
}