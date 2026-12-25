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
{    private void BuildMonitoringTab()
    {
        try { Sensors = new SystemSensors(); }
        catch { Sensors = null; }

        GpuLabels.Clear();
        _gpuLoadPct.Clear();
        _prevGpuValues.Clear();
        _prevCpuLoad = _prevCpuClock = _prevCpuPkgW = _prevCpuCoreW = "";
        _prevRamUsed = _prevRamPct = _prevBatPct = _prevBatState = _prevSysPower = _prevSensorTip = _prevCpuTemp = "";
        _cpuLoadPct = _ramLoadPct = _fanSpeedPct = _batLoadPct = 0;

        float scale = CurrentAutoScaleDimensions.Height / 96f;
        if (scale <= 0f) { scale = 1f; }
        int S(int px) => (int)Math.Round(px * scale);

        TabPage page = TabMonitoring;
        page.Controls.Clear();
        page.Padding = new Padding(S(14), S(12), S(14), S(12));
        page.BackColor = Color.FromArgb(0x05, 0x05, 0x08);

        // Unified Red & Black Cyberpunk HUD palette
        Color cyberVoid = Color.FromArgb(0x05, 0x05, 0x08);
        Color cyberCrimson = Color.FromArgb(0xFF, 0x00, 0x3C);
        Color cyberEmber = Color.FromArgb(0xFF, 0x4D, 0x2A);
        Color cyberRuby = Color.FromArgb(0xE0, 0x28, 0x58);
        Color cyberPulse = Color.FromArgb(0xFF, 0x2E, 0x5B);
        Color cyberWarmRed = Color.FromArgb(0xFF, 0x62, 0x42);
        Color cyberWhite = Color.FromArgb(0xF4, 0xF6, 0xFA);
        Color cyberSub = Color.FromArgb(0xC6, 0xB8, 0xC0);
        Color cyberMuted = Color.FromArgb(0x88, 0x70, 0x7A);

        // 2-column dashboard: Left = CPU + per-GPU instruments; Right = Fan/RAM/Batt tiles, Telemetry & FPS graph
        TableLayoutPanel mainLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = cyberVoid,
        };
        mainLayout.Paint += (s, e) => ModernTheme.DrawDotGrid(e.Graphics, mainLayout.ClientRectangle, S(24));
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // =====================================================================
        // LEFT COLUMN: CPU & PER-GPU INSTRUMENT MODULES (NO SCROLL FOR <= 3 CARDS)
        // =====================================================================
        _ecoModeActive = DeviceControls.IsEcoModeActive();
        if (Sensors is not null)
        {
            Sensors.DiscreteGpuDisabled = _ecoModeActive;
        }
        IReadOnlyList<GpuReading> adapters = Sensors?.Adapters ?? [];
        bool hasDiscreteAdapter = adapters.Any(a => a.Discrete);
        GpuDeviceState fallbackDgpu = hasDiscreteAdapter ? null : DeviceControls.QueryDiscreteGpu();
        if (fallbackDgpu is not null)
        {
            _dgpuState = fallbackDgpu;
        }
        bool showFallbackDgpuCard = !hasDiscreteAdapter && fallbackDgpu is { Found: true };
        int cardCount = 1 + Math.Max(1, adapters.Count + (showFallbackDgpuCard ? 1 : 0));
        bool needsScroll = cardCount > 3;

        TableLayoutPanel leftStack = new()
        {
            Dock = needsScroll ? DockStyle.Top : DockStyle.Fill,
            AutoSize = needsScroll,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = cardCount,
            Padding = new Padding(0),
            Margin = new Padding(0, 0, S(4), 0),
            BackColor = Color.Transparent,
        };
        leftStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        int leftRow = 0;
        int scrollCardHeight = S(116);

        void AddLeftModule(BufferedPanel module, bool isLast)
        {
            module.Margin = new Padding(0, 0, 0, isLast ? 0 : S(10));
            if (needsScroll)
            {
                module.Dock = DockStyle.Top;
                module.Height = scrollCardHeight;
                leftStack.RowStyles.Add(new RowStyle(SizeType.Absolute, scrollCardHeight + (isLast ? 0 : S(10))));
            }
            else
            {
                module.Dock = DockStyle.Fill;
                leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / cardCount));
            }
            leftStack.Controls.Add(module, 0, leftRow++);
        }

        // CPU MODULE (reuses Designer lblTempC so fast 1s EC temps update directly)
        StyleExistingMetricLabel(lblTempC, cyberPulse);
        lblCpuClock = CreateMetricValueLabel("-- MHz", cyberWhite);
        lblCpuPkgW = CreateMetricValueLabel("--", cyberWhite);
        lblCpuCoreW = CreateMetricValueLabel("--", cyberSub);

        BufferedPanel cpuModule = CreateInstrumentModule(
            "CPU • CORE MATRIX",
            "LOAD",
            cyberCrimson,
            scale,
            () => _cpuLoadPct,
            out lblCpuLoad,
            out _cpuGaugePanel,
            null,
            null,
            ("TEMP", lblTempC),
            ("CLOCK", lblCpuClock),
            ("PKG PWR", lblCpuPkgW),
            ("CORE PWR", lblCpuCoreW));
        AddLeftModule(cpuModule, isLast: false);

        // PER-GPU MODULES (iGPU + dGPU)
        if (adapters.Count > 0)
        {
            for (int i = 0; i < adapters.Count; i++)
            {
                GpuReading g = adapters[i];
                string luid = g.Luid;
                Color gpuAccent = g.Discrete ? cyberEmber : cyberRuby;
                string gpuTag = g.Discrete ? "dGPU" : "iGPU";
                string gpuTitle = $"{g.Name} ({gpuTag})";

                // Reuse Designer lblTempG for discrete GPU EC fallback
                Label gpuTemp = g.Discrete ? lblTempG : CreateMetricValueLabel("CPU die", cyberSub);
                if (g.Discrete)
                {
                    StyleExistingMetricLabel(lblTempG, cyberEmber);
                }
                else
                {
                    ttMain.SetToolTip(gpuTemp, "Integrated GPU shares the CPU silicon die; no separate user-mode sensor is exposed.");
                }
                Label gpuClk = CreateMetricValueLabel("--", cyberWhite);
                Label gpuVram = CreateMetricValueLabel(
                    g.VramTotalMB > 0 ? $"0 / {g.VramTotalMB:F0} MB" : "--",
                    cyberSub);
                Label gpuPwr = CreateMetricValueLabel("--", cyberWhite);
                if (!g.Discrete)
                {
                    ttMain.SetToolTip(gpuPwr,
                        "Integrated GPU graphics-slice power via RAPL PP1 (~0.0 W when idle; rises under iGPU 3D/media load). " +
                        "Note: IGCL/HWiNFO's higher ~10 W 'iGPU Power' figure reflects the full CPU package rail.");
                }

                _gpuLoadPct[luid] = 0;
                Label dgpuHdrStatus = null;
                Button dgpuHdrBtn = null;
                if (g.Discrete)
                {
                    (dgpuHdrStatus, dgpuHdrBtn) = BuildDgpuHeaderControls(scale, cyberMuted);
                }
                BufferedPanel gpuModule = CreateInstrumentModule(
                    gpuTitle,
                    gpuTag,
                    gpuAccent,
                    scale,
                    () => _gpuLoadPct.TryGetValue(luid, out int pct) ? pct : 0,
                    out Label gpuLoad,
                    out BufferedPanel gpuGauge,
                    dgpuHdrStatus,
                    dgpuHdrBtn,
                    ("TEMP", gpuTemp),
                    ("CLOCK", gpuClk),
                    ("VRAM", gpuVram),
                    ("POWER", gpuPwr));

                GpuLabels[luid] = (gpuLoad, gpuGauge, gpuClk, gpuVram, gpuPwr, gpuTemp);
                AddLeftModule(gpuModule, isLast: !showFallbackDgpuCard && i == adapters.Count - 1);
            }

            if (showFallbackDgpuCard)
            {
                Label offStatus = CreateMetricValueLabel("DISABLED", cyberMuted);
                Label offClk = CreateMetricValueLabel("off", cyberMuted);
                Label offVram = CreateMetricValueLabel("--", cyberMuted);
                Label offPwr = CreateMetricValueLabel("off", cyberMuted);
                var (dgpuHdrStatus, dgpuHdrBtn) = BuildDgpuHeaderControls(scale, cyberMuted);
                BufferedPanel offDgpuModule = CreateInstrumentModule(
                    $"{fallbackDgpu.Name} (dGPU)",
                    "dGPU",
                    cyberEmber,
                    scale,
                    () => 0,
                    out Label offLoad,
                    out _,
                    dgpuHdrStatus,
                    dgpuHdrBtn,
                    ("STATUS", offStatus),
                    ("CLOCK", offClk),
                    ("VRAM", offVram),
                    ("POWER", offPwr));
                offLoad.Text = "OFF";
                offLoad.ForeColor = cyberMuted;
                AddLeftModule(offDgpuModule, isLast: true);
            }
        }
        else if (showFallbackDgpuCard)
        {
            Label offStatus = CreateMetricValueLabel("DISABLED", cyberMuted);
            Label offClk = CreateMetricValueLabel("off", cyberMuted);
            Label offVram = CreateMetricValueLabel("--", cyberMuted);
            Label offPwr = CreateMetricValueLabel("off", cyberMuted);
            var (dgpuHdrStatus, dgpuHdrBtn) = BuildDgpuHeaderControls(scale, cyberMuted);
            BufferedPanel offDgpuModule = CreateInstrumentModule(
                $"{fallbackDgpu.Name} (dGPU)",
                "dGPU",
                cyberEmber,
                scale,
                () => 0,
                out Label offLoad,
                out _,
                dgpuHdrStatus,
                dgpuHdrBtn,
                ("STATUS", offStatus),
                ("CLOCK", offClk),
                ("VRAM", offVram),
                ("POWER", offPwr));
            offLoad.Text = "OFF";
            offLoad.ForeColor = cyberMuted;
            AddLeftModule(offDgpuModule, isLast: true);
        }
        else
        {
            Label noGpuTemp = CreateMetricValueLabel("--", cyberMuted);
            BufferedPanel noGpuModule = CreateInstrumentModule(
                "GPU (NONE)",
                "GPU",
                cyberEmber,
                scale,
                () => 0,
                out _,
                out _,
                null,
                null,
                ("STATUS", noGpuTemp));
            AddLeftModule(noGpuModule, isLast: true);
        }

        if (needsScroll)
        {
            Panel leftScroll = new()
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(0, 0, S(4), 0),
                Margin = new Padding(0, 0, S(4), 0),
                BackColor = cyberVoid,
            };
            leftScroll.Controls.Add(leftStack);
            mainLayout.Controls.Add(leftScroll, 0, 0);
        }
        else
        {
            mainLayout.Controls.Add(leftStack, 0, 0);
        }

        // =====================================================================
        // RIGHT COLUMN: 3-UP CIRCULAR GAUGES, NETWORK/dGPU & FPS TELEMETRY
        // =====================================================================
        TableLayoutPanel rightGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0),
            Margin = new Padding(S(4), 0, 0, 0),
            BackColor = cyberVoid,
        };
        rightGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rightGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(156))); // FAN + RAM + BATTERY tiles
        rightGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(112))); // NETWORK TELEMETRY + SPARKLINE + PING
        rightGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));    // FPS GRAPH

        TableLayoutPanel tileRow = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(0),
            Margin = new Padding(0, 0, 0, S(10)),
            BackColor = Color.Transparent,
        };
        tileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        tileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        tileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        tileRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // TILE 1: COOLING / FAN (circular % gauge reusing Designer lblFanSpdC & lblRPM1)
        lblFanSpdC.AutoSize = false;
        lblFanSpdC.Dock = DockStyle.Fill;
        lblFanSpdC.Font = new Font("Consolas", 10.5F, FontStyle.Bold);
        lblFanSpdC.ForeColor = cyberWhite;
        lblFanSpdC.BackColor = Color.Transparent;
        lblFanSpdC.TextAlign = ContentAlignment.MiddleCenter;
        lblFanSpdC.Margin = new Padding(0);

        lblRPM1.AutoSize = false;
        lblRPM1.Dock = DockStyle.Fill;
        lblRPM1.Font = new Font("Consolas", 8.5F, FontStyle.Bold);
        lblRPM1.ForeColor = cyberWhite;
        lblRPM1.BackColor = Color.Transparent;
        lblRPM1.TextAlign = ContentAlignment.MiddleCenter;
        lblRPM1.AutoEllipsis = true;
        lblRPM1.Margin = new Padding(0);

        _fanBoostLabel = new Label
        {
            Text = chkFullBlast.Checked ? "BOOST" : "AUTO",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            ForeColor = chkFullBlast.Checked ? cyberCrimson : cyberMuted,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0),
        };

        BufferedPanel fanTile = CreateCompactGaugeTile(
            "FAN",
            "SPD",
            cyberCrimson,
            scale,
            () => Math.Min(100, _fanSpeedPct),
            out _,
            out _fanGaugePanel,
            lblFanSpdC,
            lblRPM1,
            _fanBoostLabel,
            new Padding(0, 0, S(8), 0));
        fanTile.Cursor = Cursors.Hand;
        ttMain.SetToolTip(fanTile, "Click to open Fan Matrix & Cooler Boost override.");
        void JumpToFan(object s, EventArgs e) { if (TabFanControl != null) tcMain.SelectedTab = TabFanControl; }
        fanTile.Click += JumpToFan;
        if (_fanGaugePanel != null) _fanGaugePanel.Click += JumpToFan;
        tileRow.Controls.Add(fanTile, 0, 0);

        // TILE 2: MEMORY / RAM (circular % gauge)
        lblRamUsed = new Label
        {
            Text = "-- / -- GB",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8F, FontStyle.Bold),
            ForeColor = cyberWhite,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        Label ramSubLabel = new()
        {
            Text = "SYSTEM RAM",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0),
        };
        BufferedPanel ramTile = CreateCompactGaugeTile(
            "RAM",
            "MEM",
            cyberPulse,
            scale,
            () => _ramLoadPct,
            out _ramLoadLabel,
            out _ramGaugePanel,
            null,
            lblRamUsed,
            ramSubLabel,
            new Padding(0, 0, S(8), 0));
        tileRow.Controls.Add(ramTile, 1, 0);

        // TILE 3: BATTERY (circular charge % gauge)
        PowerStatus initPs = SystemInformation.PowerStatus;
        bool initHasBat = (initPs.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 &&
            initPs.BatteryLifePercent is >= 0f and <= 1f;
        _batLoadPct = initHasBat ? (int)Math.Round(initPs.BatteryLifePercent * 100f) : 0;

        lblSysPower = new Label
        {
            Text = initHasBat && initPs.PowerLineStatus == PowerLineStatus.Online ? "on AC" : "--",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F, FontStyle.Bold),
            ForeColor = cyberWhite,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        _batStateLabel = new Label
        {
            Text = !initHasBat ? "NO BATT"
                : (initPs.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 ? "CHARGING"
                : initPs.PowerLineStatus == PowerLineStatus.Online ? "AC ONLINE" : "ON BATT",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 7F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0),
        };
        BufferedPanel batTile = CreateCompactGaugeTile(
            "BATT",
            "CHG",
            cyberWarmRed,
            scale,
            () => _batLoadPct,
            out _batLoadLabel,
            out _batGaugePanel,
            null,
            lblSysPower,
            _batStateLabel,
            new Padding(0));
        if (initHasBat)
        {
            _batLoadLabel.Text = $"{_batLoadPct}%";
            _prevBatPct = _batLoadLabel.Text;
        }
        else
        {
            _batLoadLabel.Text = "--";
        }
        tileRow.Controls.Add(batTile, 2, 0);

        rightGrid.Controls.Add(tileRow, 0, 0);

        // LIVE NETWORK TELEMETRY CARD (ABOVE FPS TELEMETRY)
        BufferedPanel netCard = CreateCardShell(
            cyberCrimson,
            scale,
            new Padding(S(10), S(5), S(10), S(5)),
            new Padding(0, 0, 0, S(5)));
        netCard.Dock = DockStyle.Fill;

        TableLayoutPanel netLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        netLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
        netLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
        netLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
        netLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(17)));
        netLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
        netLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Label netTitle = new()
        {
            Text = "NETWORK",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = cyberCrimson,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
        };
        _lblNetPing = new Label
        {
            Text = "-- ms",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 7.5F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true,
            Margin = new Padding(0, 0, S(6), 0),
        };
        _lblNetLink = new Label
        {
            Text = "--",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 7.5F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        _lblNetRx = new Label
        {
            Text = "↓ 0 KB/s",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x00, 0xE5, 0xFF),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        _lblNetTx = new Label
        {
            Text = "↑ 0 KB/s",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0xFF, 0x8A, 0x5C),
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        _netGraphPanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, S(3), 0, 0),
            BackColor = Color.FromArgb(0x07, 0x06, 0x0A),
        };
        _netGraphPanel.Paint += (s, e) => DrawNetGraph(e.Graphics, _netGraphPanel.ClientRectangle, scale);

        netLayout.Controls.Add(netTitle, 0, 0);
        netLayout.Controls.Add(_lblNetPing, 1, 0);
        netLayout.Controls.Add(_lblNetLink, 2, 0);
        netLayout.Controls.Add(_lblNetRx, 0, 1);
        netLayout.Controls.Add(_lblNetTx, 1, 1);
        netLayout.SetColumnSpan(_lblNetTx, 2);
        netLayout.Controls.Add(_netGraphPanel, 0, 2);
        netLayout.SetColumnSpan(_netGraphPanel, 3);

        netCard.Controls.Add(netLayout);
        rightGrid.Controls.Add(netCard, 0, 1);

        if (!_netEventsHooked)
        {
            NetworkChange.NetworkAvailabilityChanged += OnNetworkStateChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkStateChanged;
            _netEventsHooked = true;
        }
        UpdateNetworkTelemetryUi();
        RefreshDeviceControlsAsync(force: true);

        // LIVE FPS GRAPH CARD
        BufferedPanel fpsCard = CreateCardShell(cyberCrimson, scale, new Padding(S(10), S(6), S(10), S(6)), new Padding(0));
        fpsCard.Dock = DockStyle.Fill;

        TableLayoutPanel fpsLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        fpsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
        fpsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66F));
        fpsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
        fpsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Label fpsTitle = new()
        {
            Text = "FPS TELEMETRY",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = cyberCrimson,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _fpsPeakLabel = new Label
        {
            Text = "STANDBY",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleRight,
        };
        fpsLayout.Controls.Add(fpsTitle, 0, 0);
        fpsLayout.Controls.Add(_fpsPeakLabel, 1, 0);

        _fpsGraphPanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, S(4), 0, 0),
            BackColor = Color.FromArgb(0x07, 0x06, 0x0A),
        };
        _fpsGraphPanel.Paint += (s, e) => DrawFpsGraph(e.Graphics, _fpsGraphPanel.ClientRectangle, scale);
        fpsLayout.Controls.Add(_fpsGraphPanel, 0, 1);
        fpsLayout.SetColumnSpan(_fpsGraphPanel, 2);

        fpsCard.Controls.Add(fpsLayout);
        rightGrid.Controls.Add(fpsCard, 0, 2);

        mainLayout.Controls.Add(rightGrid, 1, 0);
        page.Controls.Add(mainLayout);

        // Hide unused EC RPM / GPU-fan labels (still updated by service IPC)
        foreach (Label l in new[] { lblRPM2, lblRPM3, lblRPM4, lblFanSpdG })
        {
            l.Visible = false;
        }
    }

    private static BufferedPanel CreateCardShell(Color accent, float scale, Padding padding, Padding margin)
    {
        BufferedPanel card = new()
        {
            Padding = padding,
            Margin = margin,
            BackColor = ModernTheme.BackgroundDeep,
        };
        int cut = Math.Max(6, (int)Math.Round(8 * scale));
        int arm = Math.Max(6, (int)Math.Round(10 * scale));
        card.Paint += (s, e) =>
        {
            Panel p = (Panel)s;
            ModernTheme.DrawCyberCard(e.Graphics, p.Width, p.Height, accent, cut, arm);
        };
        return card;
    }

    private static BufferedPanel CreateCompactGaugeTile(
        string title,
        string ringTag,
        Color accent,
        float scale,
        Func<int> getPercent,
        out Label gaugeLabel,
        out BufferedPanel gaugePanel,
        Label existingGaugeLabel,
        Label primarySubLabel,
        Label secondarySubLabel,
        Padding margin)
    {
        int S(int px) => (int)Math.Round(px * scale);

        BufferedPanel tile = CreateCardShell(
            accent,
            scale,
            new Padding(S(6), S(5), S(6), S(5)),
            margin);
        tile.Dock = DockStyle.Fill;

        TableLayoutPanel grid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(16)));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(16)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(14)));

        Label titleLabel = new()
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            ForeColor = accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(S(2), 0, 0, 0),
        };
        grid.Controls.Add(titleLabel, 0, 0);

        gaugePanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, S(2), 0, S(2)),
            BackColor = Color.Transparent,
        };
        gaugeLabel = existingGaugeLabel ?? new Label
        {
            Text = "0%",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 10.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0xF4, 0xF6, 0xFA),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        BufferedPanel gp = gaugePanel;
        gp.Paint += (s, e) =>
        {
            DrawCircularGauge(e.Graphics, gp.ClientRectangle, getPercent(), accent, ringTag, scale);
        };
        gp.Controls.Add(gaugeLabel);
        grid.Controls.Add(gp, 0, 1);

        grid.Controls.Add(primarySubLabel, 0, 2);
        grid.Controls.Add(secondarySubLabel, 0, 3);

        tile.Controls.Add(grid);
        return tile;
    }

    private (Label Status, Button Action) BuildDgpuHeaderControls(float scale, Color cyberMuted)
    {
        int S(int px) => (int)Math.Round(px * scale);

        _lblDevCtrlMsg = new Label
        {
            Text = "",
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Font = new Font("Consolas", 7F, FontStyle.Bold),
            ForeColor = cyberMuted,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(S(4), 0, S(4), 0),
            Cursor = Cursors.Hand,
        };
        _lblDevCtrlMsg.Click += OnDgpuStatusDotClicked;

        _btnDgpuToggle = new Button
        {
            Text = "PARK dGPU",
            Dock = DockStyle.Fill,
            Margin = new Padding(S(2), 0, 0, S(1)),
            Enabled = false,
            Font = new Font("Consolas", 7.2F, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
        };
        StyleHudToggleBtn(
            _btnDgpuToggle,
            Color.FromArgb(0x22, 0x0B, 0x12),
            Color.FromArgb(0xFF, 0x2E, 0x5B),
            Color.FromArgb(0xFF, 0x6E, 0x8A),
            Color.FromArgb(0x36, 0x10, 0x1C));
        _btnDgpuToggle.Click += OnToggleDgpuClicked;

        return (_lblDevCtrlMsg, _btnDgpuToggle);
    }

    // Helper: Create instrument module with cockpit circular arc gauge and key/value metrics
    private static BufferedPanel CreateInstrumentModule(
        string title,
        string ringTag,
        Color accent,
        float scale,
        Func<int> getPercent,
        out Label gaugeLabel,
        out BufferedPanel gaugePanel,
        Label headerStatus,
        Button headerAction,
        params (string caption, Label valueLabel)[] metrics)
    {
        int S(int px) => (int)Math.Round(px * scale);

        BufferedPanel module = CreateCardShell(
            accent,
            scale,
            new Padding(S(10), S(5), S(10), S(5)),
            new Padding(0, 0, 0, S(5)));

        TableLayoutPanel grid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(84)));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, headerAction is null ? S(18) : S(22)));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Title (optionally with right-aligned action button in the header row)
        Label titleLabel = new()
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = accent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Padding = new Padding(S(2), 0, 0, 0),
            Margin = new Padding(0),
        };
        if (headerAction is not null)
        {
            TableLayoutPanel hdr = new()
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(0),
                Margin = new Padding(0),
            };
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(92)));
            hdr.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            hdr.Controls.Add(titleLabel, 0, 0);
            if (headerStatus is not null)
            {
                hdr.Controls.Add(headerStatus, 1, 0);
            }
            hdr.Controls.Add(headerAction, 2, 0);
            grid.Controls.Add(hdr, 0, 0);
            grid.SetColumnSpan(hdr, 2);
        }
        else
        {
            grid.Controls.Add(titleLabel, 0, 0);
            grid.SetColumnSpan(titleLabel, 2);
        }

        // Circular Gauge (left side)
        gaugePanel = new BufferedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, S(2), S(6), S(2)),
            BackColor = Color.Transparent,
        };
        gaugeLabel = new Label
        {
            Text = "0%",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 11F, FontStyle.Bold),
            ForeColor = Color.FromArgb(0xF4, 0xF6, 0xFA),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
        };
        BufferedPanel gp = gaugePanel;
        gp.Paint += (s, e) =>
        {
            DrawCircularGauge(e.Graphics, gp.ClientRectangle, getPercent(), accent, ringTag, scale);
        };
        gp.Controls.Add(gaugeLabel);
        grid.Controls.Add(gp, 0, 1);

        // Metrics (right side)
        TableLayoutPanel detailGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = Math.Max(1, metrics.Length),
            Padding = new Padding(S(4), 0, 0, 0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(66)));
        detailGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        for (int i = 0; i < metrics.Length; i++)
        {
            detailGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / metrics.Length));
            var (caption, valueLabel) = metrics[i];
            Label cap = new()
            {
                Text = caption,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0x88, 0x70, 0x7A),
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0),
            };
            detailGrid.Controls.Add(cap, 0, i);
            detailGrid.Controls.Add(valueLabel, 1, i);
        }

        grid.Controls.Add(detailGrid, 1, 1);
        module.Controls.Add(grid);
        return module;
    }

    // Helper: Create compact detail card for right column
    private static BufferedPanel CreateDetailPanel(string title, Color accent, float scale, params (string caption, Label valueLabel)[] items)
    {
        int S(int px) => (int)Math.Round(px * scale);

        BufferedPanel panel = CreateCardShell(
            accent,
            scale,
            new Padding(S(10), S(5), S(10), S(5)),
            new Padding(0, 0, 0, S(5)));
        panel.Dock = DockStyle.Top;
        panel.Height = S(20 + items.Length * 19 + 10);

        TableLayoutPanel grid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = items.Length + 1,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78)));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));

        Label titleLabel = new()
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(S(2), 0, 0, 0),
        };
        grid.Controls.Add(titleLabel, 0, 0);
        grid.SetColumnSpan(titleLabel, 2);

        for (int i = 0; i < items.Length; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / items.Length));
            var (caption, valueLabel) = items[i];
            Label cap = new()
            {
                Text = caption,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0x88, 0x70, 0x7A),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(S(2), 0, 0, 0),
                Margin = new Padding(0),
            };
            grid.Controls.Add(cap, 0, i + 1);
            grid.Controls.Add(valueLabel, 1, i + 1);
        }

        panel.Controls.Add(grid);
        return panel;
    }

    private static (Pen LitTick, Pen Bg, Pen Glow, Pen Fg) GetGaugePens(Color accentColor, float stroke, float scale)
    {
        int strokeKey = (int)Math.Round(stroke * 10f);
        var key = (accentColor.ToArgb(), strokeKey);
        if (!s_gaugePenCache.TryGetValue(key, out var pens))
        {
            pens = (
                new Pen(Color.FromArgb(200, accentColor), 1.2f),
                new Pen(s_gaugeBgArcColor, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round },
                new Pen(Color.FromArgb(52, accentColor), stroke + 3.5f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round },
                new Pen(accentColor, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round }
            );
            s_gaugePenCache[key] = pens;
        }
        return pens;
    }

    // Draw cyberpunk 270-degree cockpit HUD ring with outer ticks, neon halo, and glowing tip
    private static void DrawCircularGauge(Graphics g, Rectangle rect, int percent, Color accentColor, string tag, float scale)
    {
        int pad = Math.Max(8, (int)Math.Round(10 * scale));
        int size = Math.Min(rect.Width, rect.Height) - pad;
        if (size <= 12) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = rect.X + rect.Width / 2f;
        float cy = rect.Y + rect.Height / 2f;
        float radius = size / 2f;
        float x = cx - radius;
        float y = cy - radius;
        float stroke = Math.Max(3.5f, 4.2f * scale);
        var pens = GetGaugePens(accentColor, stroke, scale);

        const float startAngle = 135f;
        const float maxSweep = 270f;
        int clamped = Math.Max(0, Math.Min(100, percent));

        // Outer tactical radial tick marks (11 ticks across 270 deg)
        const int tickCount = 11;
        float tickInner = radius + stroke * 0.65f;
        float tickOuter = tickInner + Math.Max(2.5f, 3f * scale);
        for (int i = 0; i < tickCount; i++)
        {
            float frac = (float)i / (tickCount - 1);
            double rad = (startAngle + frac * maxSweep) * Math.PI / 180.0;
            bool lit = clamped > 0 && frac * 100f <= clamped + 0.5f;
            Pen tp = lit ? pens.LitTick : s_gaugeTickUnlitPen;
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            g.DrawLine(
                tp,
                cx + cos * tickInner,
                cy + sin * tickInner,
                cx + cos * tickOuter,
                cy + sin * tickOuter);
        }

        // Inner hairline ring
        float innerPad = stroke * 1.15f;
        if (size - innerPad * 2 > 8)
        {
            g.DrawArc(s_gaugeInnerPen, x + innerPad, y + innerPad, size - innerPad * 2, size - innerPad * 2, startAngle, maxSweep);
        }

        // Background track arc
        g.DrawArc(pens.Bg, x, y, size, size, startAngle, maxSweep);

        if (clamped > 0)
        {
            float sweep = clamped * (maxSweep / 100f);

            // Soft neon outer glow pass + crisp active arc
            g.DrawArc(pens.Glow, x, y, size, size, startAngle, sweep);
            g.DrawArc(pens.Fg, x, y, size, size, startAngle, sweep);

            // Hot tip node at leading edge
            double tipRad = (startAngle + sweep) * Math.PI / 180.0;
            float tx = cx + (float)Math.Cos(tipRad) * radius;
            float ty = cy + (float)Math.Sin(tipRad) * radius;
            float dotR = Math.Max(2f, 2.3f * scale);
            g.FillEllipse(s_gaugeHotTipBrush, tx - dotR, ty - dotR, dotR * 2, dotR * 2);
        }

        // Bottom-gap micro tag (LOAD / SPD / MEM / CHG)
        if (!string.IsNullOrEmpty(tag) && size >= 44)
        {
            Rectangle tagRect = new(
                (int)(cx - radius * 0.7f),
                (int)(cy + radius * 0.42f),
                (int)(radius * 1.4f),
                (int)Math.Max(11, 13 * scale));
            TextRenderer.DrawText(
                g,
                tag,
                s_gaugeTagFont,
                tagRect,
                s_gaugeTagColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // Draw cyberpunk crimson FPS telemetry sparkline
    private void DrawFpsGraph(Graphics g, Rectangle rect, float scale)
    {
        if (rect.Width <= 16 || rect.Height <= 16) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        int pad = (int)Math.Round(6 * scale);
        int ox = rect.X + pad;
        int oy = rect.Y + pad;
        int w = rect.Width - pad * 2;
        int h = rect.Height - pad * 2;
        if (w <= 4 || h <= 4) return;

        g.DrawRectangle(s_fpsBorderPen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        for (int i = 1; i < 4; i++)
        {
            int gy = oy + i * h / 4;
            g.DrawLine(s_fpsGridPen, ox, gy, ox + w, gy);
        }
        for (int i = 1; i < 6; i++)
        {
            int gx = ox + i * w / 6;
            g.DrawLine(s_fpsGridPen, gx, oy, gx, oy + h);
        }

        int count = _fpsHistory.Count;
        int maxSample = 0;
        for (int i = 0; i < count; i++)
        {
            if (_fpsHistory[i] > maxSample) maxSample = _fpsHistory[i];
        }

        if (count == 0 || maxSample <= 0)
        {
            int midY = oy + h / 2;
            g.DrawLine(s_fpsBaseLinePen, ox, midY, ox + w, midY);
            TextRenderer.DrawText(
                g,
                "AWAITING FOREGROUND FRAMES",
                s_fpsHintFont,
                rect,
                Color.FromArgb(0x7A, 0x5E, 0x68),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        int ceiling = Math.Max(60, ((maxSample + 29) / 30) * 30);
        if (_fpsPtsBuf.Length != count)
        {
            _fpsPtsBuf = new PointF[count];
        }
        for (int i = 0; i < count; i++)
        {
            float px = count == 1
                ? ox + w
                : ox + (float)i * w / (count - 1);
            float ratio = Math.Min(1f, Math.Max(0f, (float)_fpsHistory[i] / ceiling));
            float py = oy + h - ratio * h;
            _fpsPtsBuf[i] = new PointF(px, py);
        }

        if (count >= 2)
        {
            if (_fpsPolyBuf.Length != count + 2)
            {
                _fpsPolyBuf = new PointF[count + 2];
            }
            Array.Copy(_fpsPtsBuf, _fpsPolyBuf, count);
            _fpsPolyBuf[count] = new PointF(_fpsPtsBuf[count - 1].X, oy + h);
            _fpsPolyBuf[count + 1] = new PointF(_fpsPtsBuf[0].X, oy + h);

            Rectangle areaRect = new(ox, oy, w, h);
            if (_fpsAreaBrush == null || _fpsAreaRect != areaRect)
            {
                _fpsAreaBrush?.Dispose();
                _fpsAreaRect = areaRect;
                _fpsAreaBrush = new LinearGradientBrush(
                    areaRect,
                    Color.FromArgb(85, 0xFF, 0x00, 0x3C),
                    Color.FromArgb(5, 0xFF, 0x00, 0x3C),
                    LinearGradientMode.Vertical);
            }
            g.FillPolygon(_fpsAreaBrush, _fpsPolyBuf);

            g.DrawLines(s_fpsGlowPen, _fpsPtsBuf);
            g.DrawLines(s_fpsLinePen, _fpsPtsBuf);

            PointF last = _fpsPtsBuf[count - 1];
            g.FillEllipse(s_fpsTipGlowBrush, last.X - 5, last.Y - 5, 10, 10);
            g.FillEllipse(s_gaugeHotTipBrush, last.X - 2.2f, last.Y - 2.2f, 4.4f, 4.4f);
        }
        else
        {
            g.FillEllipse(s_fpsDotBrush, _fpsPtsBuf[0].X - 3, _fpsPtsBuf[0].Y - 3, 6, 6);
        }

        TextRenderer.DrawText(
            g,
            $"{ceiling}",
            s_fpsAxisFont,
            new Point(ox + 2, oy),
            Color.FromArgb(0x9A, 0x76, 0x82));
    }

}
