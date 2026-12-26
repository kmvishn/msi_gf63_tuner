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

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MsiGf63Tuner.Common;
using MsiGf63Tuner.Common.Configs;
using MsiGf63Tuner.Common.Dialogs;
using MsiGf63Tuner.Common.Logs;
using MsiGf63Tuner.Common.Monitoring;
using MsiGf63Tuner.Common.UI;
using MsiGf63Tuner.IPC;

namespace MsiGf63Tuner.App;

internal sealed partial class MainForm
{    private void SetupModernFanTab()
    {
        TabPage page = tcMain.TabPages["tabFC"];
        if (page == null) return;

        float scale = CurrentAutoScaleDimensions.Height / 96f;
        if (scale <= 0f) { scale = 1f; }
        int S(int px) => (int)Math.Round(px * scale);

        page.Controls.Clear();
        page.BackColor = ModernTheme.BackgroundDeep;
        page.Padding = new Padding(S(14), S(12), S(14), S(12));

        TableLayoutPanel fanLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = ModernTheme.BackgroundDeep,
        };
        fanLayout.Paint += (s, e) => ModernTheme.DrawDotGrid(e.Graphics, fanLayout.ClientRectangle, S(24));
        fanLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        fanLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(58)));
        fanLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Top Card: Profile selector bar
        BufferedPanel profCard = CreateCardShell(
            ModernTheme.MsiRed,
            scale,
            new Padding(S(14), S(6), S(14), S(6)),
            new Padding(0, 0, 0, S(10)));
        profCard.Dock = DockStyle.Fill;

        TableLayoutPanel profBar = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        profBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        profBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        profBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        profBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        profBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Label lblProf = new()
        {
            Text = "02 // THERMAL & FAN PROFILE",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font("Consolas", 8.6F, FontStyle.Bold),
            ForeColor = ModernTheme.MsiRed,
            Margin = new Padding(0, 0, S(12), 0),
        };

        cboProfSel.Anchor = AnchorStyles.Left;
        cboProfSel.Margin = new Padding(0, 0, S(6), 0);

        void StyleMiniCyberBtn(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.Size = new Size(S(26), S(24));
            b.Anchor = AnchorStyles.Left;
            b.Margin = new Padding(0, 0, S(4), 0);
            b.BackColor = Theme.SurfaceAlt;
            b.ForeColor = ModernTheme.TextPrimary;
            b.Font = new Font("Consolas", 9.5F, FontStyle.Bold);
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = ModernTheme.BorderDefault;
            b.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
            b.FlatAppearance.MouseDownBackColor = ModernTheme.MsiRedPressed;
            b.Cursor = Cursors.Hand;
        }
        StyleMiniCyberBtn(btnProfAdd);
        StyleMiniCyberBtn(btnProfDel);

        FlowLayoutPanel btnGroup = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        btnGroup.Controls.Add(btnProfAdd);
        btnGroup.Controls.Add(btnProfDel);

        Label hintLbl = new()
        {
            Text = "7-STAGE EC THERMAL RESPONSE",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            TextAlign = ContentAlignment.MiddleRight,
        };

        profBar.Controls.Add(lblProf, 0, 0);
        profBar.Controls.Add(cboProfSel, 1, 0);
        profBar.Controls.Add(btnGroup, 2, 0);
        profBar.Controls.Add(hintLbl, 3, 0);
        profCard.Controls.Add(profBar);
        fanLayout.Controls.Add(profCard, 0, 0);

        // Bottom Split: 7-stage thermal curve matrix (left) + live RPM Turbine Drive (right)
        TableLayoutPanel bottomSplit = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = ModernTheme.BackgroundDeep,
        };
        bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(228)));
        bottomSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        BufferedPanel curveCard = CreateCardShell(
            ModernTheme.MsiRed,
            scale,
            new Padding(S(10), S(10), S(10), S(10)),
            new Padding(0, 0, S(10), 0));
        curveCard.Dock = DockStyle.Fill;

        tblCurve.Dock = DockStyle.Fill;
        tblCurve.BackColor = Color.Transparent;
        curveCard.Controls.Add(tblCurve);
        bottomSplit.Controls.Add(curveCard, 0, 0);

        BufferedPanel turbineCard = CreateCardShell(
            ModernTheme.MsiRed,
            scale,
            new Padding(S(12), S(10), S(12), S(12)),
            new Padding(0));
        turbineCard.Dock = DockStyle.Fill;

        TableLayoutPanel turbineGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        turbineGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        turbineGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
        turbineGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        turbineGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(74)));
        turbineGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(62)));

        Label turbineTitle = new()
        {
            Text = "02 // TURBINE DRIVE · RPM",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.0F, FontStyle.Bold),
            ForeColor = ModernTheme.MsiRed,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _fanAnimPanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        _fanAnimPanel.Paint += (s, e) => DrawAnimatedFan(e.Graphics, _fanAnimPanel.ClientRectangle, scale);
        ttMain.SetToolTip(_fanAnimPanel, "Live cooling turbine spin speed scaled dynamically from EC fan RPM.");

        TableLayoutPanel turbineFooter = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        turbineFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        turbineFooter.RowStyles.Add(new RowStyle(SizeType.Absolute, S(14)));
        turbineFooter.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        turbineFooter.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));

        _fanDutyLedBar = new SegmentedLedBar
        {
            Dock = DockStyle.Fill,
            Segments = 14,
            Value = Math.Min(1f, _fanSpeedPct / 100f),
            Margin = new Padding(S(4), S(2), S(4), S(4)),
        };

        _lblFanAnimRpm = new Label
        {
            Text = "-- RPM",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 13F, FontStyle.Bold),
            ForeColor = ModernTheme.TextPrimary,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        _lblFanAnimMeta = new Label
        {
            Text = "0% • AUTO",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.2F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        turbineFooter.Controls.Add(_fanDutyLedBar, 0, 0);
        turbineFooter.Controls.Add(_lblFanAnimRpm, 0, 1);
        turbineFooter.Controls.Add(_lblFanAnimMeta, 0, 2);

        // Dedicated Manual Override box directly under the RPM meter hosting Cooler Boost pill toggle
        Panel boostZone = new()
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(0x13, 0x0C, 0x12),
            Margin = new Padding(0, S(6), 0, 0),
            Padding = new Padding(S(8), S(6), S(8), S(6)),
        };
        boostZone.Paint += (s, e) =>
        {
            using Pen bp = new(Color.FromArgb(0x48, 0x18, 0x26), 1f);
            e.Graphics.DrawRectangle(bp, 0, 0, boostZone.Width - 1, boostZone.Height - 1);
            using Pen tp = new(ModernTheme.MsiRed, 1.8f);
            e.Graphics.DrawLine(tp, 0, 0, boostZone.Width / 3, 0);
        };
        Label lblOverride = new()
        {
            Text = "MANUAL OVERRIDE",
            Dock = DockStyle.Top,
            Height = S(16),
            Font = new Font("Consolas", 6.8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        chkFullBlast.Dock = DockStyle.Fill;
        chkFullBlast.BackColor = Color.FromArgb(0x13, 0x0C, 0x12);
        chkFullBlast.Margin = new Padding(0);
        chkFullBlast.Text = "COOLER BOOST";
        chkFullBlast.Font = new Font("Consolas", 8.0F, FontStyle.Bold);
        boostZone.Controls.Add(chkFullBlast);
        boostZone.Controls.Add(lblOverride);

        turbineGrid.Controls.Add(turbineTitle, 0, 0);
        turbineGrid.Controls.Add(_fanAnimPanel, 0, 1);
        turbineGrid.Controls.Add(turbineFooter, 0, 2);
        turbineGrid.Controls.Add(boostZone, 0, 3);
        turbineCard.Controls.Add(turbineGrid);
        bottomSplit.Controls.Add(turbineCard, 1, 0);

        fanLayout.Controls.Add(bottomSplit, 0, 1);

        page.Controls.Add(fanLayout);
    }

    private static GraphicsPath BuildUnitRotorPath()
    {
        // Pre-bake all 9 swept impeller blades into one GraphicsPath at unit radius 100
        // so every 30 FPS paint draws the entire rotor with 1 FillPath + 1 DrawPath.
        GraphicsPath blade = new();
        blade.AddBezier(
            new PointF(0f, -22f),
            new PointF(20f, -44f),
            new PointF(30f, -70f),
            new PointF(14f, -86f));
        blade.AddArc(-86f, -86f, 172f, 172f, 279.25f, -17.29f);
        blade.AddBezier(
            new PointF(-12f, -85.16f),
            new PointF(5f, -66f),
            new PointF(2f, -42f),
            new PointF(-11f, -20f));
        blade.CloseFigure();

        GraphicsPath rotor = new(FillMode.Winding);
        using Matrix rot = new();
        for (int i = 0; i < 9; i++)
        {
            using GraphicsPath copy = (GraphicsPath)blade.Clone();
            if (i > 0)
            {
                rot.Reset();
                rot.Rotate(i * 40f);
                copy.Transform(rot);
            }
            rotor.AddPath(copy, false);
        }
        blade.Dispose();
        return rotor;
    }

    private void FanAnimTimer_Tick(object sender, EventArgs e)
    {
        float targetRpm = _hasFanRpm
            ? _lastFanRpm
            : (_fanSpeedPct * _maxFanRpm / 100f);

        _visualFanRpm += (targetRpm - _visualFanRpm) * 0.16f;
        if (_visualFanRpm < 5f && targetRpm <= 0f)
        {
            _visualFanRpm = 0f;
            _tmrFanAnim?.Stop();
        }
        else
        {
            // Optical sweep rate: fast enough to look responsive at high RPM without wagon-wheel aliasing.
            float degPerFrame = _visualFanRpm <= 1f
                ? 0f
                : (float)(1.2 + Math.Min(16.8, _visualFanRpm / 340.0));
            _fanBladeAngle = (_fanBladeAngle + degPerFrame) % 360f;
        }

        _fanAnimPanel?.Invalidate();
    }

    private void UpdateFanAnimationTimer()
    {
        if (_tmrFanAnim is null) return;

        bool visible = Visible && WindowState != FormWindowState.Minimized && tcMain.SelectedTab == TabFanControl;
        bool shouldSpin = visible && ((_hasFanRpm && _lastFanRpm > 0) || _fanSpeedPct > 0 || _visualFanRpm > 1f);
        if (shouldSpin && !_tmrFanAnim.Enabled)
        {
            _tmrFanAnim.Start();
        }
        else if (!shouldSpin && _tmrFanAnim.Enabled)
        {
            _tmrFanAnim.Stop();
        }
    }

    private void EnsureFanShroudCache(int width, int height, int pct, float scale)
    {
        if (_fanShroudCache != null &&
            _fanShroudCacheW == width &&
            _fanShroudCacheH == height &&
            _fanShroudCachePct == pct)
        {
            return;
        }

        _fanShroudCache?.Dispose();
        _fanShroudCache = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        _fanShroudCacheW = width;
        _fanShroudCacheH = height;
        _fanShroudCachePct = pct;

        int size = Math.Min(width, height) - Math.Max(8, (int)Math.Round(10 * scale));
        if (size <= 24) return;

        using Graphics cg = Graphics.FromImage(_fanShroudCache);
        cg.SmoothingMode = SmoothingMode.AntiAlias;
        cg.Clear(Color.Transparent);

        float cx = width / 2f;
        float cy = height / 2f;
        float radius = size / 2f;

        RectangleF shroudRect = new(cx - radius, cy - radius, size, size);
        cg.DrawEllipse(s_fanShroudBgPen, shroudRect);

        float innerR = radius * 0.87f;
        cg.DrawEllipse(s_fanInnerRingPen, cx - innerR, cy - innerR, innerR * 2f, innerR * 2f);

        if (pct > 0)
        {
            float sweep = pct * 3.6f;
            cg.DrawArc(s_fanArcGlowPen, shroudRect, -90f, sweep);
            cg.DrawArc(s_fanArcPen, shroudRect, -90f, sweep);
        }
    }

    private void DrawAnimatedFan(Graphics g, Rectangle rect, float scale)
    {
        if (rect.Width <= 24 || rect.Height <= 24) return;
        int size = Math.Min(rect.Width, rect.Height) - Math.Max(8, (int)Math.Round(10 * scale));
        if (size <= 24) return;

        int pct = Math.Max(0, Math.Min(100, _fanSpeedPct));
        EnsureFanShroudCache(rect.Width, rect.Height, pct, scale);

        // Blit pre-rendered shroud + duty arc (rebuilt only on resize or duty % change)
        g.DrawImageUnscaled(_fanShroudCache, rect.X, rect.Y);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = rect.X + rect.Width / 2f;
        float cy = rect.Y + rect.Height / 2f;
        float radius = size / 2f;
        float unitScale = (radius * 0.90f) / 100f;

        g.TranslateTransform(cx, cy);

        // Cached motion-blur ring above 2500 RPM (zero per-frame Pen/GraphicsState allocations)
        if (_visualFanRpm > 2500f)
        {
            float blurR = radius * 0.72f;
            float blurAngle = -_fanBladeAngle * 0.65f;
            g.RotateTransform(blurAngle);
            Pen blurPen = _visualFanRpm >= 4200f ? s_fanBlurHighPen : s_fanBlurMedPen;
            g.DrawEllipse(blurPen, -blurR, -blurR, blurR * 2f, blurR * 2f);
            g.RotateTransform(-blurAngle);
        }

        // Draw all 9 pre-baked blades in a single FillPath + DrawPath
        bool highSpeed = chkFullBlast.Checked || _visualFanRpm >= 4000f;
        SolidBrush bladeBrush = highSpeed ? s_fanBladeBoostBrush : s_fanBladeFillBrush;
        Pen bladePen = highSpeed ? s_fanBoostBladeEdgePen : s_fanBladeEdgePen;

        g.RotateTransform(_fanBladeAngle);
        g.ScaleTransform(unitScale, unitScale);
        g.FillPath(bladeBrush, s_fanRotorPath);
        g.DrawPath(bladePen, s_fanRotorPath);

        float invScale = 1f / unitScale;
        g.ScaleTransform(invScale, invScale);
        g.RotateTransform(-_fanBladeAngle);

        // Center hub + glowing MSI core dot
        float hubR = Math.Max(6f, radius * 0.22f);
        g.FillEllipse(s_fanHubBrush, -hubR, -hubR, hubR * 2f, hubR * 2f);
        g.DrawEllipse(s_fanHubBorderPen, -hubR, -hubR, hubR * 2f, hubR * 2f);

        float coreR = Math.Max(2.5f, hubR * 0.36f);
        g.FillEllipse(s_fanHubCoreBrush, -coreR, -coreR, coreR * 2f, coreR * 2f);

        g.TranslateTransform(-cx, -cy);
    }

}
