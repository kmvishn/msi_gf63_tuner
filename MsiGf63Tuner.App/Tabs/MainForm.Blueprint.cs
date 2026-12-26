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
{    private void InstallNativeBlueprintAndAntiFlicker()
    {
        // Recursively enable DoubleBuffered on all nested WinForms containers to eliminate tearing
        EnableDoubleBufferRecursive(this);

        TabPage hudPage = TabMonitoring;
        if (hudPage != null && _blueprintView == null)
        {
            _blueprintView = new ChassisBlueprintView
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            _blueprintView.TurbineClicked += (s, e) =>
            {
                if (TabFanControl != null && tcMain != null)
                {
                    tcMain.SelectedTab = TabFanControl;
                }
            };
            _blueprintView.DgpuToggleClicked += async (s, e) =>
            {
                bool lockEco = !DeviceControls.IsEcoModeActive();
                DeviceToggleResult res = lockEco
                    ? await DeviceControls.EnableEcoModeAsync(GetDiscreteLuid(), _dgpuState, GetKnownDiscreteDeviceIds())
                    : await DeviceControls.DisableEcoModeAsync();
                if (IsDisposed) return;
                _ecoModeActive = DeviceControls.IsEcoModeActive();
                PushBlueprintState();
                _ = res;
            };

            hudPage.Padding = new Padding(0);
            hudPage.BackColor = Color.FromArgb(0x07, 0x08, 0x0A);
            hudPage.Controls.Add(_blueprintView);
            _blueprintView.BringToFront();

            // Lightweight ~14 FPS impeller timer — STOPPED completely when hidden/minimized/off-tab (0 timer wakeups in tray)
            _tmrBlueprintAnim = new Timer { Interval = 72 };
            _tmrBlueprintAnim.Tick += (s, e) => _blueprintView?.AdvanceRotor(0.072f);

            void SyncBlueprintTimer(object s, EventArgs e)
            {
                bool active = Visible && WindowState != FormWindowState.Minimized && tcMain?.SelectedTab == TabMonitoring;
                if (active && !_tmrBlueprintAnim.Enabled) _tmrBlueprintAnim.Start();
                else if (!active && _tmrBlueprintAnim.Enabled) _tmrBlueprintAnim.Stop();
                if (!Visible) TrimMemory();
            }
            VisibleChanged += SyncBlueprintTimer;
            Resize += SyncBlueprintTimer;
            if (tcMain != null) tcMain.SelectedIndexChanged += SyncBlueprintTimer;
            SyncBlueprintTimer(this, EventArgs.Empty);
            PushBlueprintState();
        }
    }

    private void PushBlueprintState()
    {
        if (_blueprintView == null || _blueprintView.IsDisposed) return;
        if (_lastCpuTempC > _cpuPeakTempC) _cpuPeakTempC = _lastCpuTempC;

        PowerStatus ps = SystemInformation.PowerStatus;
        int batPct = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 &&
            ps.BatteryLifePercent is >= 0f and <= 1f
            ? (int)Math.Round(ps.BatteryLifePercent * 100f)
            : 0;

        bool dgpuActive = _dgpuPowerChain != null && !_dgpuPowerChain.AllInD3;
        string modeLabel = _gamingSnap.Active
            ? "GAME"
            : (cboPerfMode?.SelectedItem?.ToString() ?? "BAL").ToUpperInvariant();
        if (modeLabel.Length > 8) modeLabel = modeLabel.Substring(0, 8);

        int igpuLoad = 0, dgpuLoad = 0;
        string igpuPwr = "-- W", igpuVram = "SHARED MEM";
        string dgpuVram = "--", dgpuPwr = "--";
        if (_lastSnapshot?.Gpus != null)
        {
            foreach (GpuReading gr in _lastSnapshot.Gpus)
            {
                if (gr.Discrete)
                {
                    dgpuLoad = (int)Math.Round(gr.LoadPercent);
                    if (gr.VramUsedMB > 0) dgpuVram = $"{gr.VramUsedMB:F0} MB";
                    if (gr.Watts.HasValue) dgpuPwr = $"{gr.Watts.Value:F1} W";
                }
                else
                {
                    igpuLoad = (int)Math.Round(gr.LoadPercent);
                    if (gr.Watts.HasValue) igpuPwr = $"{gr.Watts.Value:F1} W";
                    if (gr.VramUsedMB > 0) igpuVram = $"VRAM {gr.VramUsedMB:F0} MB";
                }
            }
        }

        double? batW = _lastSnapshot?.BatteryWatts;
        string batWattsText = batW.HasValue
            ? $"{Math.Abs(batW.Value):F1} W {(batW.Value < 0 ? "DISCHG" : "CHG")}"
            : (ps.PowerLineStatus == PowerLineStatus.Online ? "AC DIRECT" : "-- W");
        string batEta = DisplayPowerControls.FormatRuntimeEta(ps, batW, _batHealth) ?? "";
        string nvmeText = _nvmeHealth is { Valid: true }
            ? $"{_nvmeHealth.TempC}°C · {_nvmeHealth.WearPercent}% wear"
            : "512 GB · PCIe 3.0 x4";

        string batHealthPct = _batHealth is { Valid: true } ? $"{_batHealth.HealthPercent:F1}%" : "--";
        string batCapText = _batHealth is { Valid: true }
            ? $"{_batHealth.FullChargedCapacityMWh / 1000.0:F1} / {_batHealth.DesignedCapacityMWh / 1000.0:F1} Wh" +
              (_batHealth.CycleCount > 0 ? $" · {_batHealth.CycleCount} cyc" : "")
            : "51.3 Wh · 3-CELL";

        _blueprintView.UpdateState(new ChassisBlueprintView.BlueprintState
        {
            CpuTempC = _lastCpuTempC,
            CpuPeakC = _cpuPeakTempC,
            CpuLoadPct = _cpuLoadPct,
            CpuClk = !string.IsNullOrEmpty(_prevCpuClock) ? _prevCpuClock : (lblCpuClock?.Text ?? "--"),
            CpuPwr = !string.IsNullOrEmpty(_prevCpuPkgW) ? _prevCpuPkgW : (lblCpuPkgW?.Text ?? "--"),
            Mode = modeLabel,
            IgpuLoadPct = igpuLoad,
            IgpuPwr = igpuPwr,
            IgpuVram = igpuVram,
            DgpuActive = dgpuActive,
            EcoLocked = _ecoModeActive,
            DgpuTempC = _lastGpuTempC,
            DgpuLoadPct = dgpuLoad,
            DgpuVram = dgpuVram,
            DgpuPwr = dgpuPwr,
            FanRpm = _lastFanRpm,
            FanDutyPct = _fanSpeedPct,
            CoolerBoost = chkFullBlast?.Checked ?? false,
            RamPct = _ramLoadPct,
            RamText = !string.IsNullOrEmpty(_prevRamUsed) ? _prevRamUsed : (lblRamUsed?.Text ?? "-- / 16.0 GB"),
            NetRx = (_prevNetRx ?? "↓ 0 KB/s").Replace("↓", "RX"),
            NetTx = (_prevNetTx ?? "↑ 0 KB/s").Replace("↑", "TX"),
            NetPing = _lastPingMs >= 0 ? $"{_lastPingMs} ms" : "-- ms",
            NvmeText = nvmeText,
            BatPct = batPct,
            OnAc = ps.PowerLineStatus == PowerLineStatus.Online,
            BatWatts = batWattsText,
            BatEta = batEta,
            BatHealth = batHealthPct,
            BatCapacity = batCapText,
        });
    }

    private static string FormatBatteryHealthBadge(BatteryHealthSnapshot h)
    {
        if (h is not { Valid: true })
        {
            return "";
        }
        double fullWh = h.FullChargedCapacityMWh / 1000.0;
        double desWh = h.DesignedCapacityMWh / 1000.0;
        string cyc = h.CycleCount > 0 ? $" • {h.CycleCount} cyc" : "";
        return $"Health: {h.HealthPercent:F1}% ({fullWh:F1}/{desWh:F1} Wh{cyc})";
    }

}
