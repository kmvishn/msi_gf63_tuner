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
{    /// <summary>
    /// Replaces the Extras tab with chamfered Red &amp; Black cyberpunk hardware control cards.
    /// Grouped into Battery Health Master, Keyboard &amp; Hardware Input, System Power.
    /// </summary>
    private void SetupModernExtrasTab()
    {
        TabPage page = tcMain.TabPages["tabExtra"];
        if (page == null) return;

        float scale = CurrentAutoScaleDimensions.Height / 96f;
        if (scale <= 0f) { scale = 1f; }
        int S(int px) => (int)Math.Round(px * scale);

        page.Controls.Clear();
        page.BackColor = ModernTheme.BackgroundDeep;
        page.Padding = new Padding(S(14), S(12), S(14), S(12));

        // 2-row spacious Bento grid:
        //   Row 0 (40%): [ Battery Health Master (52%) | Keyboard & Hardware Input (48%) ]
        //   Row 1 (60%): [ System Power & Gaming Command Deck (100%) ]
        TableLayoutPanel mainLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = ModernTheme.BackgroundDeep,
        };
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 39F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 61F));
        mainLayout.Paint += (s, e) => ModernTheme.DrawDotGrid(e.Graphics, mainLayout.ClientRectangle, S(24));

        TableLayoutPanel topRow = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0, 0, 0, S(12)),
            BackColor = Color.Transparent,
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
        topRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Padding cardPad = new(S(18), S(12), S(18), S(12));
        Color cardSurface = Color.FromArgb(0x0D, 0x0B, 0x10);

        // =====================================================================
        // CARD 1: BATTERY HEALTH MASTER (top-left)
        // =====================================================================
        TableLayoutPanel batGrid = new()
        {
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        batGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        batGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 36F));
        batGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 26F));
        batGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 38F));

        FlowLayoutPanel flwBatControls = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        chkChgLim.Text = "Charge Cap:";
        chkChgLim.Font = new Font("Segoe UI", 9.2F, FontStyle.Bold);
        chkChgLim.Margin = new Padding(0, S(6), S(8), 0);
        chkChgLim.AutoSize = true;
        chkChgLim.BackColor = cardSurface;
        Theme.ApplyTo(chkChgLim);

        numChgLim.Margin = new Padding(0, S(5), S(4), 0);
        numChgLim.Width = S(62);
        numChgLim.Font = new Font("Consolas", 10F, FontStyle.Bold);
        numChgLim.TextAlign = HorizontalAlignment.Center;
        Theme.ApplyTo(numChgLim);

        Label lblBatPct = new()
        {
            Text = "%",
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = ModernTheme.TextPrimary,
            AutoSize = true,
            Margin = new Padding(0, S(8), S(10), 0),
        };

        flwBatControls.Controls.Add(chkChgLim);
        flwBatControls.Controls.Add(numChgLim);
        flwBatControls.Controls.Add(lblBatPct);
        batGrid.Controls.Add(flwBatControls, 0, 0);

        // Segmented LED battery cap bar + health badge
        TableLayoutPanel batBarRow = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        batBarRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
        batBarRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));

        SegmentedLedBar batLedBar = new()
        {
            Dock = DockStyle.Fill,
            Segments = 16,
            Value = (float)(numChgLim.Value / 100m),
            Margin = new Padding(0, S(10), S(12), S(10)),
        };
        numChgLim.ValueChanged += (s, e) => batLedBar.Value = (float)(numChgLim.Value / 100m);

        _lblHwBatHealth = new Label
        {
            Text = FormatBatteryHealthBadge(_batHealth),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Consolas", 8.0F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x3E, 0xE6, 0xA0),
            Margin = new Padding(0),
        };
        batBarRow.Controls.Add(batLedBar, 0, 0);
        batBarRow.Controls.Add(_lblHwBatHealth, 1, 0);
        batGrid.Controls.Add(batBarRow, 0, 1);

        FlowLayoutPanel flwBatPresets = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        Button btnBat60 = ModernTheme.CreateButton("60% LIFESPAN", false, S(122), S(30));
        btnBat60.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
        btnBat60.Margin = new Padding(0, S(4), S(8), 0);
        btnBat60.Click += (s, e) => { chkChgLim.Checked = true; numChgLim.Value = 60; };

        Button btnBat80 = ModernTheme.CreateButton("80% BALANCED", true, S(126), S(30));
        btnBat80.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
        btnBat80.Margin = new Padding(0, S(4), S(8), 0);
        btnBat80.Click += (s, e) => { chkChgLim.Checked = true; numChgLim.Value = 80; };

        Button btnBat100 = ModernTheme.CreateButton("100% FULL", false, S(104), S(30));
        btnBat100.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
        btnBat100.Margin = new Padding(0, S(4), 0, 0);
        btnBat100.Click += (s, e) => { chkChgLim.Checked = false; numChgLim.Value = 100; };

        flwBatPresets.Controls.Add(btnBat60);
        flwBatPresets.Controls.Add(btnBat80);
        flwBatPresets.Controls.Add(btnBat100);
        batGrid.Controls.Add(flwBatPresets, 0, 2);

        ModernTheme.CyberPanel batCard = ModernTheme.CreateCyberCard(
            "01 // BATTERY HEALTH MASTER",
            "EC charge threshold limits lithium-ion wear",
            Color.FromArgb(0xFF, 0x62, 0x42),
            batGrid,
            cardPad);
        batCard.Dock = DockStyle.Fill;
        batCard.Margin = new Padding(0, 0, S(12), 0);
        topRow.Controls.Add(batCard, 0, 0);

        // =====================================================================
        // CARD 2: KEYBOARD & HARDWARE INPUT (top-right)
        // =====================================================================
        TableLayoutPanel inputGrid = new()
        {
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        inputGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        inputGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 38F));
        inputGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 24F));
        inputGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 38F));

        chkWinFnSwap.Text = "Swap Fn / Windows Keys (EC)";
        chkWinFnSwap.Font = new Font("Segoe UI", 9.0F, FontStyle.Regular);
        chkWinFnSwap.AutoSize = true;
        chkWinFnSwap.Anchor = AnchorStyles.Left;
        chkWinFnSwap.Margin = new Padding(0, S(4), 0, 0);
        chkWinFnSwap.BackColor = cardSurface;
        Theme.ApplyTo(chkWinFnSwap);
        inputGrid.Controls.Add(chkWinFnSwap, 0, 0);

        Label lblKbDesc = new()
        {
            Text = "KEYBOARD BACKLIGHT LEVEL",
            Font = new Font("Consolas", 7.6F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0, 0, 0, S(2)),
        };
        inputGrid.Controls.Add(lblKbDesc, 0, 1);

        FlowLayoutPanel flwLight = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        tbKeyLight.Width = S(210);
        tbKeyLight.Height = S(26);
        tbKeyLight.Margin = new Padding(0, S(2), S(8), 0);
        tbKeyLight.TickStyle = TickStyle.None;
        tbKeyLight.BackColor = cardSurface;

        lblKeyLightLow.Text = "OFF";
        lblKeyLightLow.Font = new Font("Consolas", 8.0F, FontStyle.Bold);
        lblKeyLightLow.ForeColor = ModernTheme.TextMuted;
        lblKeyLightLow.Margin = new Padding(0, S(6), S(8), 0);

        lblKeyLightHigh.Text = "MAX";
        lblKeyLightHigh.Font = new Font("Consolas", 8.0F, FontStyle.Bold);
        lblKeyLightHigh.ForeColor = ModernTheme.TextMuted;
        lblKeyLightHigh.Margin = new Padding(S(2), S(6), 0, 0);

        flwLight.Controls.Add(lblKeyLightLow);
        flwLight.Controls.Add(tbKeyLight);
        flwLight.Controls.Add(lblKeyLightHigh);
        inputGrid.Controls.Add(flwLight, 0, 2);

        ModernTheme.CyberPanel inputCard = ModernTheme.CreateCyberCard(
            "02 // KEYBOARD & INPUT",
            "Hardware EC Fn/Win remap & backlight",
            ModernTheme.MsiRed,
            inputGrid,
            cardPad);
        inputCard.Dock = DockStyle.Fill;
        inputCard.Margin = new Padding(0);
        topRow.Controls.Add(inputCard, 1, 0);
        mainLayout.Controls.Add(topRow, 0, 0);

        // =====================================================================
        // CARD 3: SYSTEM POWER, DISPLAY REFRESH, HYBRID CPU & MPO
        // =====================================================================
        Label MakePowerCaption(string txt) => new()
        {
            Text = txt,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.TextPrimary,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        // Row 0: Global Performance Profile
        cboPerfMode.Width = S(220);
        cboPerfMode.Anchor = AnchorStyles.Left;
        cboPerfMode.Margin = new Padding(0);
        cboPerfMode.Font = new Font("Segoe UI", 9F, FontStyle.Regular);

        // Row 1: Display Refresh Rate (60 Hz / 144 Hz + opt-in Auto AC/DC)
        FlowLayoutPanel flwHz = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        int[] supportedRates = DisplayPowerControls.GetSupportedRefreshRates();
        if (supportedRates.Length == 0) supportedRates = [60, 144];
        int curHz = DisplayPowerControls.GetCurrentRefreshRateHz();
        Label lblHzState = new()
        {
            Text = curHz > 0 ? $"Active: {curHz} Hz" : "Active: --",
            AutoSize = true,
            Font = new Font("Consolas", 8.0F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x3E, 0xE6, 0xA0),
            Margin = new Padding(S(4), S(6), S(10), 0),
        };

        List<Button> hzButtons = [];
        void RefreshHzButtons()
        {
            int now = DisplayPowerControls.GetCurrentRefreshRateHz();
            lblHzState.Text = now > 0 ? $"Active: {now} Hz" : "Active: --";
            for (int i = 0; i < hzButtons.Count; i++)
            {
                int r = (int)hzButtons[i].Tag;
                bool active = r == now;
                StyleHudToggleBtn(
                    hzButtons[i],
                    active ? Color.FromArgb(0x09, 0x1F, 0x17) : Color.FromArgb(0x16, 0x11, 0x1A),
                    active ? Color.FromArgb(0x22, 0xD3, 0x8B) : Color.FromArgb(0x3E, 0x26, 0x32),
                    active ? Color.FromArgb(0x52, 0xF2, 0xB0) : ModernTheme.TextSecondary,
                    Color.FromArgb(0x10, 0x33, 0x26));
            }
        }

        foreach (int rate in supportedRates)
        {
            int targetRate = rate;
            Button btnRate = new()
            {
                Text = $"{rate} Hz",
                Tag = rate,
                Size = new Size(S(66), S(24)),
                Font = new Font("Consolas", 7.8F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, S(1), S(5), 0),
            };
            btnRate.Click += (s, e) =>
            {
                DeviceToggleResult res = DisplayPowerControls.SetRefreshRateHz(targetRate);
                if (res.Success && Overlay is not null && !Overlay.IsDisposed)
                {
                    Overlay.SetCorner(CommonConfig.GetOverlayCorner());
                }
                RefreshHzButtons();
                lblHzState.Text = res.Success ? $"Active: {targetRate} Hz" : res.Message;
                lblHzState.ForeColor = res.Success ? Color.FromArgb(0x3E, 0xE6, 0xA0) : ModernTheme.CyberEmber;
            };
            hzButtons.Add(btnRate);
            flwHz.Controls.Add(btnRate);
        }

        PillToggleSwitch chkAutoHz = new()
        {
            Text = "Auto (AC/DC)",
            Checked = _dispPowerSettings.AutoHzOnPower,
            OnColor = Color.FromArgb(0x22, 0xD3, 0x8B),
            BackColor = cardSurface,
            Height = S(24),
            Margin = new Padding(S(4), S(1), 0, 0),
        };
        chkAutoHz.AutoFitWidth();
        ttMain.SetToolTip(chkAutoHz, "Opt-in: automatically switch to 60 Hz on battery and 144 Hz when plugged in.");
        chkAutoHz.CheckedChanged += (s, e) =>
        {
            _dispPowerSettings.AutoHzOnPower = chkAutoHz.Checked;
            DisplayPowerControls.SaveSettings(_dispPowerSettings);
        };

        flwHz.Controls.Add(lblHzState);
        flwHz.Controls.Add(chkAutoHz);
        RefreshHzButtons();

        // Row 2: Hybrid CPU Tuning (P-core/E-core EPP + Turbo Boost Mode)
        FlowLayoutPanel flwCpu = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        bool suppressCpuEvents = false;
        DarkComboBox cboBoost = new()
        {
            Width = S(138),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 8F, FontStyle.Regular),
            Margin = new Padding(S(4), S(1), S(8), 0),
        };
        foreach (string bm in DisplayPowerControls.BoostModeLabels)
        {
            cboBoost.Items.Add(bm);
        }
        ttMain.SetToolTip(cboBoost,
            "Intel Turbo Boost Mode (Windows / powrprof.dll — instant, no EC write):\n" +
            "• Disabled — locks CPU to base clock (coolest, quietest, longest battery)\n" +
            "• Enabled — standard Windows turbo boosting\n" +
            "• Aggressive — ramps to max turbo immediately (best for gaming)\n" +
            "• Efficient Enabled — turbos only when workload justifies power\n" +
            "• Efficient Aggressive — balanced fast response without needless spikes");

        Label lblCpuState = new()
        {
            Text = "EPP --/--",
            AutoSize = true,
            Font = new Font("Consolas", 7.8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            Margin = new Padding(0, S(6), 0, 0),
        };
        ttMain.SetToolTip(lblCpuState,
            "Live Intel Speed Shift EPP for the active power source (AC or DC):\n" +
            "• Format: P-core EPP / E-core EPP (range 0–100)\n" +
            "• Lower (0–25) = faster clocks & max performance\n" +
            "• Higher (70–100) = favors E-cores, cooler & longer battery life");

        List<(string Label, Button Btn, string Ov, int Boost)> cpuBtns = [];
        void RefreshCpuUi()
        {
            CpuPowerSnapshot snap = DisplayPowerControls.QueryCpuPower();
            suppressCpuEvents = true;
            try
            {
                if (snap.Available)
                {
                    if (snap.BoostMode >= 0 && snap.BoostMode < cboBoost.Items.Count)
                    {
                        cboBoost.SelectedIndex = snap.BoostMode;
                    }
                    string ovTag = string.IsNullOrEmpty(snap.OverlayLabel) ? "" : $" • {snap.OverlayLabel}";
                    lblCpuState.Text = $"{(snap.IsAc ? "AC" : "DC")}: EPP {snap.PCoreEpp}/{snap.ECoreEpp}{ovTag}";
                    lblCpuState.ForeColor = snap.BoostMode == 0
                        ? Color.FromArgb(0x3E, 0xE6, 0xA0)
                        : (snap.OverlayLabel == "Perf" ? Color.FromArgb(0xFF, 0x6E, 0x8A) : ModernTheme.TextSecondary);

                    foreach (var (lbl, b, ov, bst) in cpuBtns)
                    {
                        bool active = string.Equals(snap.OverlayLabel, ov, StringComparison.Ordinal) &&
                            (lbl == "BAL" || snap.BoostMode == bst);
                        Color bg = active
                            ? (lbl == "ECO" ? Color.FromArgb(0x09, 0x1F, 0x17) : (lbl == "GAME" ? Color.FromArgb(0x28, 0x0B, 0x14) : Color.FromArgb(0x0D, 0x1B, 0x26)))
                            : Color.FromArgb(0x16, 0x11, 0x1A);
                        Color brd = active
                            ? (lbl == "ECO" ? Color.FromArgb(0x22, 0xD3, 0x8B) : (lbl == "GAME" ? Color.FromArgb(0xFF, 0x2E, 0x5B) : Color.FromArgb(0x00, 0xC8, 0xF0)))
                            : Color.FromArgb(0x3E, 0x26, 0x32);
                        Color fg = active
                            ? (lbl == "ECO" ? Color.FromArgb(0x52, 0xF2, 0xB0) : (lbl == "GAME" ? Color.FromArgb(0xFF, 0x7A, 0x98) : Color.FromArgb(0x6E, 0xE7, 0xFF)))
                            : ModernTheme.TextSecondary;
                        StyleHudToggleBtn(b, bg, brd, fg, Color.FromArgb(0x24, 0x1A, 0x2A));
                    }
                }
                else
                {
                    lblCpuState.Text = "N/A";
                }
            }
            finally
            {
                suppressCpuEvents = false;
            }
        }

        (string Label, int PEpp, int EEpp, int Boost, Guid Overlay, string OvTag, string Tip)[] cpuPresets =
        [
            ("ECO",  75, 85, 0, DisplayPowerControls.OverlayBestEfficiency, "Eff",
                "ECO Preset — Cool, Silent & Max Battery:\n" +
                "• Win11 Power Mode: Best Power Efficiency\n" +
                "• P-core EPP: 75 | E-core EPP: 85 (prefers E-cores)\n" +
                "• Turbo Boost: Disabled (stops heat & fan spikes while browsing)"),
            ("BAL",  40, 60, 4, DisplayPowerControls.OverlayBalanced, "Bal",
                "BAL Preset — Everyday Responsiveness:\n" +
                "• Win11 Power Mode: Balanced\n" +
                "• P-core EPP: 40 | E-core EPP: 60\n" +
                "• Turbo Boost: Efficient Aggressive (snappy without wasting idle power)"),
            ("GAME", 10, 25, 2, DisplayPowerControls.OverlayBestPerformance, "Perf",
                "GAME Preset — Peak Performance:\n" +
                "• Win11 Power Mode: Best Performance\n" +
                "• P-core EPP: 10 | E-core EPP: 25 (fast P-core ramp-up)\n" +
                "• Turbo Boost: Aggressive (max sustained gaming FPS / responsiveness)"),
        ];
        foreach (var (label, pEpp, eEpp, boost, overlay, ovTag, tip) in cpuPresets)
        {
            int lp = pEpp, le = eEpp, lb = boost;
            Guid lov = overlay;
            Button btnCpu = new()
            {
                Text = label,
                Size = new Size(S(50), S(24)),
                Font = new Font("Consolas", 7.5F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, S(1), S(4), 0),
            };
            ttMain.SetToolTip(btnCpu, tip);
            btnCpu.Click += (s, e) =>
            {
                DeviceToggleResult res = DisplayPowerControls.SetCpuPower(lp, le, lb, overlayOverride: lov);
                RefreshCpuUi();
                if (!res.Success)
                {
                    lblCpuState.Text = res.Message;
                    lblCpuState.ForeColor = ModernTheme.CyberEmber;
                }
            };
            cpuBtns.Add((label, btnCpu, ovTag, boost));
            flwCpu.Controls.Add(btnCpu);
        }

        cboBoost.SelectedIndexChanged += (s, e) =>
        {
            if (suppressCpuEvents || cboBoost.SelectedIndex < 0) return;
            CpuPowerSnapshot cur = DisplayPowerControls.QueryCpuPower();
            if (!cur.Available) return;
            DeviceToggleResult res = DisplayPowerControls.SetCpuPower(cur.PCoreEpp, cur.ECoreEpp, cboBoost.SelectedIndex);
            RefreshCpuUi();
            if (!res.Success)
            {
                lblCpuState.Text = res.Message;
                lblCpuState.ForeColor = ModernTheme.CyberEmber;
            }
        };

        flwCpu.Controls.Add(cboBoost);
        flwCpu.Controls.Add(lblCpuState);
        RefreshCpuUi();

        _refreshHwPowerUi = () =>
        {
            if (IsDisposed) return;
            RefreshHzButtons();
            RefreshCpuUi();
            if (_lblHwBatHealth is not null && !_lblHwBatHealth.IsDisposed)
            {
                _lblHwBatHealth.Text = FormatBatteryHealthBadge(_batHealth);
            }
        };

        // Row 3: Display Compositor (MPO)
        FlowLayoutPanel flwMpo = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        bool initMpoOff = AudioDisplayControls.IsMpoDisabled();
        Button btnMpo = new()
        {
            Text = initMpoOff ? "ENABLE MPO" : "DISABLE MPO",
            Size = new Size(S(108), S(24)),
            Font = new Font("Consolas", 7.5F, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, S(1), S(10), 0),
        };
        void StyleMpoBtn(bool isOff)
        {
            StyleHudToggleBtn(
                btnMpo,
                isOff ? Color.FromArgb(0x09, 0x1F, 0x17) : Color.FromArgb(0x22, 0x0B, 0x12),
                isOff ? Color.FromArgb(0x22, 0xD3, 0x8B) : Color.FromArgb(0xFF, 0x2E, 0x5B),
                isOff ? Color.FromArgb(0x52, 0xF2, 0xB0) : Color.FromArgb(0xFF, 0x7A, 0x98),
                Color.FromArgb(0x10, 0x33, 0x26));
        }
        StyleMpoBtn(initMpoOff);
        ttMain.SetToolTip(btnMpo,
            "Toggle Win11 DWM Multi-Plane Overlay (OverlayTestMode=5).\nDisabling fixes Iris Xe 144Hz Alt-Tab and video micro-stutter (reboot required).");

        Label lblMpoState = new()
        {
            Text = initMpoOff ? "MPO: OFF" : "MPO: ON",
            AutoSize = true,
            Font = new Font("Consolas", 8.0F, FontStyle.Bold),
            ForeColor = initMpoOff ? Color.FromArgb(0x3E, 0xE6, 0xA0) : ModernTheme.TextMuted,
            Margin = new Padding(0, S(6), 0, 0),
        };

        btnMpo.Click += (s, e) =>
        {
            bool curOff = AudioDisplayControls.IsMpoDisabled();
            DeviceToggleResult res = AudioDisplayControls.SetMpoDisabled(!curOff);
            if (res.Success)
            {
                bool nowOff = !curOff;
                btnMpo.Text = nowOff ? "ENABLE MPO" : "DISABLE MPO";
                StyleMpoBtn(nowOff);
                lblMpoState.Text = nowOff ? "MPO: OFF (reboot)" : "MPO: ON (reboot)";
                lblMpoState.ForeColor = nowOff ? Color.FromArgb(0x3E, 0xE6, 0xA0) : ModernTheme.TextMuted;
            }
            else
            {
                lblMpoState.Text = res.Message;
                lblMpoState.ForeColor = ModernTheme.CyberEmber;
            }
        };

        flwMpo.Controls.Add(btnMpo);
        flwMpo.Controls.Add(lblMpoState);

        // Row 4: v3.1 Gaming Mode Macro, Background Calm, Auto-Game & System Readiness
        FlowLayoutPanel flwSuite = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        _btnGamingMode = new Button
        {
            Text = "GAMING MODE",
            Size = new Size(S(108), S(24)),
            Font = new Font("Consolas", 7.4F, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, S(1), S(8), 0),
        };
        StyleHudToggleBtn(
            _btnGamingMode,
            Color.FromArgb(0x22, 0x0B, 0x12),
            Color.FromArgb(0xFF, 0x2E, 0x5B),
            Color.FromArgb(0xFF, 0x7A, 0x98),
            Color.FromArgb(0x3A, 0x10, 0x1E));
        ttMain.SetToolTip(_btnGamingMode,
            "1-Click Gaming Mode (RedMagic/LLT style):\n" +
            "• Unlocks Arc A370M • Switches to 144 Hz • GAME (Best Perf + EPP 10/25 + Aggressive)\n" +
            "• Sets Performance Fan Profile • Enables Keep-Awake\n" +
            "Click again to cleanly restore your exact prior state.");
        _btnGamingMode.Click += (s, e) => ToggleGamingMode(!_gamingSnap.Active);

        PillToggleSwitch chkBgCalm = new()
        {
            Text = "Bg Calm",
            Checked = _gamingSettings.BackgroundCalmEnabled,
            OnColor = Color.FromArgb(0x00, 0xC8, 0xF0),
            BackColor = cardSurface,
            Height = S(24),
            Margin = new Padding(0, S(1), S(8), 0),
        };
        chkBgCalm.AutoFitWidth();
        ttMain.SetToolTip(chkBgCalm,
            "Opt-in Mini-ProBalance while Gaming Mode is active:\n" +
            "Never kills apps. Lowers heavy (>12% CPU) background hogs to BelowNormal\n" +
            "and pins them to i5-12500H E-cores. Restores everything on exit.");
        chkBgCalm.CheckedChanged += (s, e) =>
        {
            _gamingSettings.BackgroundCalmEnabled = chkBgCalm.Checked;
            GamingSuiteControls.SaveSettings(_gamingSettings);
            if (!chkBgCalm.Checked) _bgCalm.RestoreAll();
        };

        PillToggleSwitch chkAutoGame = new()
        {
            Text = "Auto-Game",
            Checked = _gamingSettings.AutoGameRuleEnabled,
            OnColor = Color.FromArgb(0xFF, 0x2E, 0x5B),
            BackColor = cardSurface,
            Height = S(24),
            Margin = new Padding(0, S(1), S(8), 0),
        };
        chkAutoGame.AutoFitWidth();
        ttMain.SetToolTip(chkAutoGame,
            "Opt-in per-game rule (gaming_suite.ini):\n" +
            "Auto-enables Gaming Mode when FortniteClient-Win64-Shipping.exe launches,\n" +
            "and restores your exact prior state when it exits.");
        chkAutoGame.CheckedChanged += (s, e) =>
        {
            _gamingSettings.AutoGameRuleEnabled = chkAutoGame.Checked;
            GamingSuiteControls.SaveSettings(_gamingSettings);
        };

        Button btnRules = ModernTheme.CreateButton("GAMES...", false, S(68), S(24));
        btnRules.Font = new Font("Consolas", 7.1F, FontStyle.Bold);
        btnRules.Margin = new Padding(0, S(1), S(6), 0);
        ttMain.SetToolTip(btnRules, "Manage watched game executables for Auto-Game mode.");
        btnRules.Click += (s, e) => GameRulesDialog.Show(this, _gamingSettings);

        Button btnHealth = ModernTheme.CreateButton("HEALTH", false, S(62), S(24));
        btnHealth.Font = new Font("Consolas", 7.3F, FontStyle.Bold);
        btnHealth.Margin = new Padding(0, S(1), 0, 0);
        ttMain.SetToolTip(btnHealth,
            "Open CapFrameX-style System Readiness check + NVMe SSD health + Thermal Timeline\n" +
            "with 1-click Copy Markdown Report.");
        btnHealth.Click += (s, e) => ShowSystemReadinessPopup(btnHealth);

        flwSuite.Controls.Add(_btnGamingMode);
        flwSuite.Controls.Add(chkBgCalm);
        flwSuite.Controls.Add(chkAutoGame);
        flwSuite.Controls.Add(btnRules);
        flwSuite.Controls.Add(btnHealth);

        Label lblCpuCaption = MakePowerCaption("HYBRID CPU (EPP / BOOST)");
        lblCpuCaption.Font = new Font("Consolas", 7.6F, FontStyle.Bold);
        lblCpuCaption.ForeColor = Color.FromArgb(0xFF, 0x9F, 0x1C);
        ttMain.SetToolTip(lblCpuCaption,
            "Controls Windows / Intel Speed Shift settings for the active AC or DC power slot.\n" +
            "Works independently of your Fan Profile & MSI EC mode (instant, zero reboot).\n" +
            "• EPP (0–100): Energy Performance Preference (0 = max speed, 100 = max efficiency)\n" +
            "• Boost: controls whether i5-12500H Turbo Boost is allowed to engage.");

        Label MakeSectionTag(string txt, Color col) => new()
        {
            Text = txt,
            Font = new Font("Consolas", 7.6F, FontStyle.Bold),
            ForeColor = col,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0, 0, 0, S(3)),
        };

        // Balanced 2-column cockpit deck inside 03 // SYSTEM POWER & GAMING DECK
        TableLayoutPanel deckSplit = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        deckSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        deckSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
        deckSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        TableLayoutPanel leftCol = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(0, 0, S(18), 0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        leftCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 14F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 19F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 14F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 20F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 14F));
        leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 19F));

        leftCol.Controls.Add(MakeSectionTag("GLOBAL PERFORMANCE PROFILE", ModernTheme.CyberEmber), 0, 0);
        cboPerfMode.Width = S(260);
        leftCol.Controls.Add(cboPerfMode, 0, 1);
        leftCol.Controls.Add(MakeSectionTag("DISPLAY REFRESH RATE", Color.FromArgb(0x3E, 0xE6, 0xA0)), 0, 2);
        leftCol.Controls.Add(flwHz, 0, 3);
        leftCol.Controls.Add(MakeSectionTag("DISPLAY COMPOSITOR (MPO)", ModernTheme.TextMuted), 0, 4);
        leftCol.Controls.Add(flwMpo, 0, 5);

        TableLayoutPanel rightCol = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(S(20), 0, 0, 0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        rightCol.Paint += (s, e) =>
        {
            using Pen div = new(Color.FromArgb(0x32, 0x16, 0x22), 1f);
            e.Graphics.DrawLine(div, 0, S(8), 0, rightCol.Height - S(8));
        };
        rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 18F));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 32F));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 18F));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 32F));

        flwCpu.WrapContents = true;
        flwSuite.WrapContents = true;
        lblCpuCaption.TextAlign = ContentAlignment.BottomLeft;
        lblCpuCaption.Margin = new Padding(0, 0, 0, S(3));

        rightCol.Controls.Add(lblCpuCaption, 0, 0);
        rightCol.Controls.Add(flwCpu, 0, 1);
        rightCol.Controls.Add(MakeSectionTag("GAMING SUITE MACRO // CTRL+ALT+G", ModernTheme.MsiRed), 0, 2);
        rightCol.Controls.Add(flwSuite, 0, 3);

        deckSplit.Controls.Add(leftCol, 0, 0);
        deckSplit.Controls.Add(rightCol, 1, 0);

        ModernTheme.CyberPanel powerCard = ModernTheme.CreateCyberCard(
            "03 // SYSTEM POWER & GAMING DECK",
            "EC profile • 60/144 Hz • P/E-core EPP & Boost • MPO • Gaming Mode & Health",
            ModernTheme.CyberEmber,
            deckSplit,
            cardPad);
        powerCard.Dock = DockStyle.Fill;
        powerCard.Margin = new Padding(0);
        mainLayout.Controls.Add(powerCard, 0, 1);

        page.Controls.Add(mainLayout);
    }

}
