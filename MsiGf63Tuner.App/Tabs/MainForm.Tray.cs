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
{
    private Font _trayBoldFont;

    private Font GetTrayBoldFont() => _trayBoldFont ??= new Font(Font, FontStyle.Bold);

    private void InitSystemTray()
    {
        cmsTray = new ContextMenuStrip();
        Theme.Apply(cmsTray);

        ToolStripMenuItem tmiHeader = new("MSI GF63 Tuner")
        {
            Font = GetTrayBoldFont(),
            ForeColor = Theme.Accent,
            Enabled = false
        };
        cmsTray.Items.Add(tmiHeader);
        cmsTray.Items.Add(new ToolStripSeparator());

        tmiTrayProfiles = new ToolStripMenuItem("Fan Profile");
        cmsTray.Items.Add(tmiTrayProfiles);

        _tmiTrayGaming = new ToolStripMenuItem("Gaming Mode (Ctrl+Alt+G)", null, (s, e) => ToggleGamingMode(!_gamingSnap.Active));
        cmsTray.Items.Add(_tmiTrayGaming);

        _tmiTrayGameRules = new ToolStripMenuItem("Game Rules...", null, (s, e) => GameRulesDialog.Show(this, _gamingSettings));
        cmsTray.Items.Add(_tmiTrayGameRules);

        _tmiTrayDgpu = new ToolStripMenuItem("dGPU: ...", null, (s, e) => OnToggleDgpuClicked(this, EventArgs.Empty));
        cmsTray.Items.Add(_tmiTrayDgpu);

        _tmiTrayHz = new ToolStripMenuItem("Refresh Rate");
        cmsTray.Items.Add(_tmiTrayHz);

        _tmiTrayBrightness = new ToolStripMenuItem("Brightness");
        cmsTray.Items.Add(_tmiTrayBrightness);

        _tmiTrayMic = new ToolStripMenuItem("Microphone: ...", null, (s, e) =>
        {
            DeviceToggleResult res = MicMuteController.ToggleMute();
            ProfileOsdToast.ShowToast(res.Message);
        });
        cmsTray.Items.Add(_tmiTrayMic);

        _tmiTrayBattery = new ToolStripMenuItem("Battery Limit");
        cmsTray.Items.Add(_tmiTrayBattery);

        tmiTrayFullBlast = new ToolStripMenuItem("Cooler Boost (100% Fan)", null, (s, e) =>
        {
            chkFullBlast.Checked = !chkFullBlast.Checked;
            ProfileOsdToast.ShowToast(chkFullBlast.Checked ? "COOLER BOOST: ACTIVE" : "COOLER BOOST: DISABLED");
        });
        cmsTray.Items.Add(tmiTrayFullBlast);

        _tmiTrayOverlay = new ToolStripMenuItem("HUD Overlay (Ctrl+Alt+O)", null, (s, e) =>
        {
            if (tsiOverlay is not null) tsiOverlay.Checked = !tsiOverlay.Checked;
        });
        cmsTray.Items.Add(_tmiTrayOverlay);

        cmsTray.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem tmiOpen = new("Open Tuner", null, (s, e) => RestoreFromTray())
        {
            Font = GetTrayBoldFont()
        };
        cmsTray.Items.Add(tmiOpen);

        ToolStripMenuItem tmiExit = new("Exit", null, (s, e) =>
        {
            allowExplicitExit = true;
            Close();
        });
        cmsTray.Items.Add(tmiExit);

        notifyIcon = new NotifyIcon
        {
            Icon = this.Icon,
            ContextMenuStrip = cmsTray,
            Text = "MSI GF63 Tuner",
            Visible = true
        };

        notifyIcon.DoubleClick += (s, e) => RestoreFromTray();
        cmsTray.Opening += (s, e) => UpdateTrayMenuState();
    }

    private void UpdateTrayMenuState()
    {
        if (Config?.CpuFan?.FanProfs == null) { return; }

        tmiTrayProfiles.DropDownItems.Clear();
        for (int i = 0; i < Config.CpuFan.FanProfs.Count; i++)
        {
            int profIdx = i;
            string profName = Config.CpuFan.FanProfs[i].Name;
            ToolStripMenuItem item = new(profName, null, (s, e) =>
            {
                if (cboProfSel.Items.Count > profIdx)
                {
                    cboProfSel.SelectedIndex = profIdx;
                    ApplyConf(this, EventArgs.Empty);
                    ProfileOsdToast.ShowToast(profName);
                }
            })
            {
                Checked = (cboProfSel.SelectedIndex == profIdx)
            };
            tmiTrayProfiles.DropDownItems.Add(item);
        }

        tmiTrayFullBlast.Checked = chkFullBlast.Checked;

        if (_tmiTrayOverlay is not null)
        {
            _tmiTrayOverlay.Checked = tsiOverlay?.Checked ?? false;
        }
        if (_tmiTrayGaming is not null)
        {
            _tmiTrayGaming.Checked = _gamingSnap.Active;
            _tmiTrayGaming.Text = _gamingSnap.Active ? "Exit Gaming Mode (Ctrl+Alt+G)" : "Gaming Mode (Ctrl+Alt+G)";
        }
        if (_tmiTrayMic is not null)
        {
            bool? muted = MicMuteController.GetMuted();
            _tmiTrayMic.Enabled = muted.HasValue;
            _tmiTrayMic.Checked = muted == true;
            _tmiTrayMic.Text = !muted.HasValue ? "Microphone: N/A" : (muted.Value ? "Microphone: MUTED (click to unmute)" : "Microphone: LIVE (click to mute)");
        }
        if (_tmiTrayBrightness is not null)
        {
            _tmiTrayBrightness.DropDownItems.Clear();
            int curBr = BrightnessControls.GetBrightness();
            foreach (int pct in new[] { 25, 50, 75, 100 })
            {
                int target = pct;
                ToolStripMenuItem item = new($"{pct}%", null, (s, e) =>
                {
                    DeviceToggleResult res = BrightnessControls.SetBrightness(target);
                    ProfileOsdToast.ShowToast(res.Message);
                })
                {
                    Checked = curBr >= 0 && Math.Abs(curBr - pct) <= 6,
                };
                _tmiTrayBrightness.DropDownItems.Add(item);
            }
        }

        if (_tmiTrayDgpu is not null)
        {
            if (_dgpuState is null || !_dgpuState.Found)
            {
                _tmiTrayDgpu.Text = "dGPU: N/A";
                _tmiTrayDgpu.Enabled = false;
            }
            else if (_ecoModeActive)
            {
                string st = (_dgpuPowerChain?.AllInD3 ?? false) ? "D3" : "D0";
                _tmiTrayDgpu.Text = $"UNLOCK dGPU (Locked • {st})";
                _tmiTrayDgpu.Enabled = !_devToggleInFlight;
            }
            else if (!_dgpuState.IsEnabled)
            {
                _tmiTrayDgpu.Text = "ENABLE+PARK dGPU (Code 22)";
                _tmiTrayDgpu.Enabled = !_devToggleInFlight;
            }
            else
            {
                string st = (_dgpuPowerChain?.AllInD3 ?? false) ? "D3" : "D0";
                _tmiTrayDgpu.Text = $"PARK dGPU ({st})";
                _tmiTrayDgpu.Enabled = !_devToggleInFlight;
            }
        }

        if (_tmiTrayHz is not null)
        {
            _tmiTrayHz.DropDownItems.Clear();
            int curHz = DisplayPowerControls.GetCurrentRefreshRateHz();
            int[] rates = DisplayPowerControls.GetSupportedRefreshRates();
            if (rates.Length == 0) rates = [60, 144];
            foreach (int r in rates)
            {
                int target = r;
                ToolStripMenuItem item = new($"{r} Hz", null, (s, e) =>
                {
                    DeviceToggleResult res = DisplayPowerControls.SetRefreshRateHz(target);
                    if (res.Success && Overlay is not null && !Overlay.IsDisposed)
                    {
                        Overlay.SetCorner(CommonConfig.GetOverlayCorner());
                    }
                    _refreshHwPowerUi?.Invoke();
                    ProfileOsdToast.ShowToast(res.Success ? $"DISPLAY: {target} Hz" : res.Message);
                })
                {
                    Checked = (r == curHz),
                };
                _tmiTrayHz.DropDownItems.Add(item);
            }
        }

        if (_tmiTrayBattery is not null)
        {
            _tmiTrayBattery.DropDownItems.Clear();
            int curLim = chkChgLim.Checked ? (int)numChgLim.Value : 100;
            foreach (int lim in new[] { 60, 80, 100 })
            {
                int target = lim;
                string label = lim == 100 ? "100% (Full)" : (lim == 80 ? "80% (Balanced)" : "60% (Lifespan)");
                ToolStripMenuItem item = new(label, null, (s, e) =>
                {
                    chkChgLim.Checked = target < 100;
                    numChgLim.Value = target;
                    ApplyConf(this, EventArgs.Empty);
                    ProfileOsdToast.ShowToast($"BATTERY LIMIT: {target}%");
                })
                {
                    Checked = (curLim == target),
                };
                _tmiTrayBattery.DropDownItems.Add(item);
            }
        }
    }

    private void OnDgpuStatusDotClicked(object sender, EventArgs e)
    {
        if (_lblDevCtrlMsg is null || _lblDevCtrlMsg.IsDisposed) return;

        ContextMenuStrip pop = new();
        pop.Closed += (s, e) => { if (!IsDisposed) BeginInvoke((Action)pop.Dispose); else pop.Dispose(); };
        Theme.Apply(pop);

        string headerText = _dgpuState is { Found: true }
            ? $"{_dgpuState.ShortName} — {(_dgpuPowerChain?.AllInD3 == true ? "D3 SLEEP" : "D0 ACTIVE")}"
            : "dGPU Power Chain";
        pop.Items.Add(new ToolStripMenuItem(headerText) { Enabled = false, Font = GetTrayBoldFont() });
        pop.Items.Add(new ToolStripSeparator());

        if (_dgpuPowerChain is { Nodes.Count: > 0 })
        {
            foreach (DgpuPowerNode node in _dgpuPowerChain.Nodes)
            {
                pop.Items.Add(new ToolStripMenuItem($"PCIe: {node.Label} → {node.StateText}") { Enabled = false });
            }
            pop.Items.Add(new ToolStripSeparator());
        }

        if (_dgpuWakeProcs is { Count: > 0 })
        {
            pop.Items.Add(new ToolStripMenuItem("Holding dGPU awake:") { Enabled = false, Font = GetTrayBoldFont() });
            foreach (DgpuWakeProcess proc in _dgpuWakeProcs)
            {
                string line = $"• {proc.Name} (PID {proc.Pid}, {proc.MemoryMB:F1} MB)";
                pop.Items.Add(new ToolStripMenuItem(line) { Enabled = false });
            }
        }
        else
        {
            pop.Items.Add(new ToolStripMenuItem("No user apps holding dGPU.") { Enabled = false });
        }

        pop.Items.Add(new ToolStripSeparator());
        pop.Items.Add(new ToolStripMenuItem("Copy diagnostics", null, (s, ev) =>
        {
            try
            {
                StringBuilder sb = new();
                sb.AppendLine(headerText);
                if (_dgpuPowerChain is { Nodes.Count: > 0 })
                {
                    sb.AppendLine(_dgpuPowerChain.FormatTooltip());
                }
                if (_dgpuWakeProcs is { Count: > 0 })
                {
                    sb.AppendLine("Wake culprits:");
                    foreach (DgpuWakeProcess proc in _dgpuWakeProcs)
                    {
                        sb.AppendLine($"  - {proc.Name} (PID {proc.Pid}, {proc.MemoryMB:F1} MB)");
                    }
                }
                Clipboard.SetText(sb.ToString().TrimEnd());
                ProfileOsdToast.ShowToast("dGPU DIAGNOSTICS COPIED");
            }
            catch { }
        }));
        pop.Items.Add(new ToolStripMenuItem("Refresh now", null, (s, ev) => RefreshDeviceControlsAsync(force: true)));

        pop.Closed += (s, ev) => BeginInvoke(new Action(() => pop.Dispose()));
        pop.Show(_lblDevCtrlMsg, new Point(0, _lblDevCtrlMsg.Height + 2));
    }

    private async void ToggleGamingMode(bool enable, string toastOverride = null)
    {
        if (enable && !_gamingSnap.Active)
        {
            CpuPowerSnapshot curCpu = DisplayPowerControls.QueryCpuPower();
            Guid priorOv = DisplayPowerControls.OverlayBalanced;
            if (string.Equals(curCpu.OverlayLabel, "Eff", StringComparison.Ordinal)) priorOv = DisplayPowerControls.OverlayBestEfficiency;
            else if (string.Equals(curCpu.OverlayLabel, "Perf", StringComparison.Ordinal)) priorOv = DisplayPowerControls.OverlayBestPerformance;

            _gamingSnap.Active = true;
            _gamingSnap.WasEcoMode = _ecoModeActive;
            _gamingSnap.PriorIsAc = curCpu.IsAc;
            _gamingSnap.PriorHz = DisplayPowerControls.GetCurrentRefreshRateHz();
            _gamingSnap.PriorPCoreEpp = curCpu.PCoreEpp;
            _gamingSnap.PriorECoreEpp = curCpu.ECoreEpp;
            _gamingSnap.PriorBoostMode = curCpu.BoostMode;
            _gamingSnap.PriorOverlay = priorOv;
            _gamingSnap.PriorFanProfIdx = cboProfSel.SelectedIndex;

            if (_ecoModeActive)
            {
                DeviceToggleResult unlockRes = await DeviceControls.DisableEcoModeAsync();
                if (unlockRes.Success)
                {
                    _ecoModeActive = false;
                    if (Sensors is not null) Sensors.DiscreteGpuDisabled = false;
                }
            }

            DisplayPowerControls.SetRefreshRateHz(144);
            if (Overlay is not null && !Overlay.IsDisposed) Overlay.SetCorner(CommonConfig.GetOverlayCorner());
            DisplayPowerControls.SetCpuPower(10, 25, 2, overlayOverride: DisplayPowerControls.OverlayBestPerformance);

            int perfIdx = FindProfileIndex("Performance");
            if (perfIdx >= 0 && perfIdx < cboProfSel.Items.Count)
            {
                cboProfSel.SelectedIndex = perfIdx;
                ApplyConf(this, EventArgs.Empty);
            }

            GamingSuiteControls.SetKeepAwake(true);
            if (_btnGamingMode is not null)
            {
                _btnGamingMode.Text = "EXIT GAMING";
                StyleHudToggleBtn(
                    _btnGamingMode,
                    Color.FromArgb(0xB8, 0x0D, 0x35),
                    Color.FromArgb(0xFF, 0x4A, 0x74),
                    Color.White,
                    Color.FromArgb(0xD6, 0x12, 0x40));
            }
            _refreshHwPowerUi?.Invoke();
            RefreshDeviceControlsAsync(force: true);
            ProfileOsdToast.ShowToast(toastOverride ?? "GAMING MODE: ACTIVE (144Hz • dGPU • GAME)");
        }
        else if (!enable && _gamingSnap.Active)
        {
            _gamingSnap.Active = false;
            GamingSuiteControls.SetKeepAwake(false);
            _bgCalm.RestoreAll();

            if (_gamingSnap.PriorHz > 0)
            {
                DisplayPowerControls.SetRefreshRateHz(_gamingSnap.PriorHz);
                if (Overlay is not null && !Overlay.IsDisposed) Overlay.SetCorner(CommonConfig.GetOverlayCorner());
            }
            DisplayPowerControls.SetCpuPower(
                _gamingSnap.PriorPCoreEpp,
                _gamingSnap.PriorECoreEpp,
                _gamingSnap.PriorBoostMode,
                isAcOverride: _gamingSnap.PriorIsAc,
                overlayOverride: _gamingSnap.PriorOverlay);

            if (_gamingSnap.PriorFanProfIdx >= 0 && _gamingSnap.PriorFanProfIdx < cboProfSel.Items.Count)
            {
                cboProfSel.SelectedIndex = _gamingSnap.PriorFanProfIdx;
                ApplyConf(this, EventArgs.Empty);
            }

            if (_gamingSnap.WasEcoMode && !_ecoModeActive && _dgpuState is { Found: true })
            {
                DeviceToggleResult parkRes = await DeviceControls.EnableEcoModeAsync(
                    GetDiscreteLuid(), _dgpuState, GetKnownDiscreteDeviceIds());
                if (parkRes.Success)
                {
                    _ecoModeActive = true;
                    if (Sensors is not null) Sensors.DiscreteGpuDisabled = true;
                }
            }

            if (_btnGamingMode is not null)
            {
                _btnGamingMode.Text = "GAMING MODE";
                StyleHudToggleBtn(
                    _btnGamingMode,
                    Color.FromArgb(0x22, 0x0B, 0x12),
                    Color.FromArgb(0xFF, 0x2E, 0x5B),
                    Color.FromArgb(0xFF, 0x7A, 0x98),
                    Color.FromArgb(0x3A, 0x10, 0x1E));
            }
            _refreshHwPowerUi?.Invoke();
            RefreshDeviceControlsAsync(force: true);
            ProfileOsdToast.ShowToast(toastOverride ?? "GAMING MODE: EXITED (RESTORED)");
        }
    }

    private void ShowSystemReadinessPopup(Control anchor)
    {
        string fanName = (Config?.CpuFan?.FanProfs != null && cboProfSel.SelectedIndex >= 0 && cboProfSel.SelectedIndex < Config.CpuFan.FanProfs.Count)
            ? Config.CpuFan.FanProfs[cboProfSel.SelectedIndex].Name
            : "--";
        string ecName = cboPerfMode.SelectedItem?.ToString() ?? "--";

        List<ReadinessItem> items = GamingSuiteControls.QuerySystemReadiness(
            _ecoModeActive, _dgpuPowerChain, _batHealth, fanName, ecName);

        ContextMenuStrip pop = new();
        pop.Closed += (s, e) => { if (!IsDisposed) BeginInvoke((Action)pop.Dispose); else pop.Dispose(); };
        Theme.Apply(pop);
        pop.Items.Add(new ToolStripMenuItem("SYSTEM READINESS") { Enabled = false, Font = GetTrayBoldFont() });
        pop.Items.Add(new ToolStripSeparator());

        foreach (ReadinessItem it in items)
        {
            string prefix = it.Good ? "●" : "○";
            pop.Items.Add(new ToolStripMenuItem($"{prefix} {it.Label}: {it.Value}")
            {
                Enabled = false,
                ForeColor = it.Good ? Color.FromArgb(0x38, 0xB6, 0xFF) : Color.FromArgb(0xFF, 0x8C, 0x2A),
            });
        }

        pop.Items.Add(new ToolStripSeparator());
        pop.Items.Add(new ToolStripMenuItem($"Bg Calm: {_bgCalm.CalmedCount} calmed | E-core 0x{_bgCalm.ECoreMask.ToInt64():X}") { Enabled = false });
        if (_nvmeHealth is { Valid: true })
        {
            pop.Items.Add(new ToolStripMenuItem($"NVMe SSD: {_nvmeHealth.TempC}°C • Wear {_nvmeHealth.WearPercent}% ({_nvmeHealth.FriendlyName})") { Enabled = false });
        }
        int curBrNow = BrightnessControls.GetBrightness();
        bool? micMutedNow = MicMuteController.GetMuted();
        string extraLine = $"Panel: {(curBrNow >= 0 ? $"{curBrNow}%" : "n/a")} | Mic: {(!micMutedNow.HasValue ? "n/a" : (micMutedNow.Value ? "MUTED" : "LIVE"))}";
        pop.Items.Add(new ToolStripMenuItem(extraLine) { Enabled = false });
        pop.Items.Add(new ToolStripMenuItem($"Thermal Timeline: {_thermalTimeline.Count} samples") { Enabled = false });
        pop.Items.Add(new ToolStripSeparator());
        pop.Items.Add(new ToolStripMenuItem("Copy Markdown Report", null, (s, ev) =>
        {
            try
            {
                string md = GamingSuiteControls.FormatMarkdownReport(items, _thermalTimeline, _bgCalm.CalmedCount, _bgCalm.ECoreMask);
                Clipboard.SetText(md);
                ProfileOsdToast.ShowToast("READINESS REPORT COPIED");
            }
            catch { }
        }));

        pop.Closed += (s, ev) => BeginInvoke(new Action(() => pop.Dispose()));
        pop.Show(anchor, new Point(0, anchor.Height + 2));
    }

    private void HideToTray()
    {
        Hide();
        UpdatePolling();
        _fanShroudCache?.Dispose();
        _fanShroudCache = null;
        _fanShroudCachePct = -1;
        _fpsAreaBrush?.Dispose();
        _fpsAreaBrush = null;
        _hdrLaserBrush?.Dispose();
        _hdrLaserBrush = null;
        _hdrLaserW = -1;
        TrimMemory();

        if (!hasShownTrayBalloon && notifyIcon != null)
        {
            hasShownTrayBalloon = true;
            notifyIcon.ShowBalloonTip(
                1500,
                "MSI GF63 Tuner",
                "Running in background. Telemetry & fan control active.",
                ToolTipIcon.Info);
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        UpdatePolling();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    private static void TrimMemory()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
            using Process proc = Process.GetCurrentProcess();
            _ = SetProcessWorkingSetSize(proc.Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch
        {
        }
    }
}
