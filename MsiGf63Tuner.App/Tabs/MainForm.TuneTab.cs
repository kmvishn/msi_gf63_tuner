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
{    private void SetupModernTuneTab()
    {
        float scale = CurrentAutoScaleDimensions.Height / 96f;
        if (scale <= 0f) { scale = 1f; }
        int S(int px) => (int)Math.Round(px * scale);

        _tabTune = new TabPage
        {
            Name = "tabTune",
            Text = "  🛠 SYS TUNER  ",
            BackColor = ModernTheme.BackgroundDeep,
            ForeColor = ModernTheme.TextPrimary,
            Padding = new Padding(S(14), S(12), S(14), S(12)),
            UseVisualStyleBackColor = false,
        };

        // .NET Framework 4.8 silently ignores TabPages.Insert() before handle creation;
        // append via Add() around tabInfo so all 5 tabs exist in exact order.
        if (tcMain.TabPages.Contains(tabInfo))
        {
            tcMain.TabPages.Remove(tabInfo);
            tcMain.TabPages.Add(_tabTune);
            tcMain.TabPages.Add(tabInfo);
        }
        else
        {
            tcMain.TabPages.Add(_tabTune);
        }

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = ModernTheme.BackgroundDeep,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(104)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.Paint += (s, e) => ModernTheme.DrawDotGrid(e.Graphics, layout.ClientRectangle, S(26));

        Button MakeCyberBtn(string text, int width, bool primary = false)
        {
            Button b = new()
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Size = new Size(S(width), S(26)),
                Margin = new Padding(0, 0, S(6), 0),
                BackColor = primary ? ModernTheme.MsiRed : ModernTheme.SurfaceElevated,
                ForeColor = primary ? Color.White : ModernTheme.TextPrimary,
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = primary ? ModernTheme.MsiRedGlow : ModernTheme.BorderDefault;
            b.FlatAppearance.MouseOverBackColor = primary ? ModernTheme.MsiRedGlow : Theme.SurfaceHover;
            b.FlatAppearance.MouseDownBackColor = ModernTheme.MsiRedPressed;
            return b;
        }

        // =====================================================================
        // CARD 1: [19] NATIVE GPU DRIVER PIN vs WINDOWS UPDATE
        // =====================================================================
        BufferedPanel gpuCard = CreateCardShell(
            ModernTheme.MsiRed,
            scale,
            new Padding(S(12), S(7), S(12), S(7)),
            new Padding(0, 0, 0, S(6)));
        gpuCard.Dock = DockStyle.Fill;

        TableLayoutPanel gpuGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        gpuGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68F));
        gpuGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
        gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));
        gpuGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
        gpuGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        Label gpuTitle = new()
        {
            Text = "04 // GPU DRIVER UPDATE PIN  •  WINDOWS UPDATE SHIELD",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
            ForeColor = ModernTheme.MsiRed,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _lblGpuPinBadge = new Label
        {
            Text = "CHECKING...",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            TextAlign = ContentAlignment.MiddleRight,
        };
        _lblGpuPinDetail = new Label
        {
            Text = "Reads/writes HKLM WU Driver Exclude & DeviceInstall Deny directly (no reboot to toggle)",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 7.8F, FontStyle.Regular),
            ForeColor = ModernTheme.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
        };
        ttMain.SetToolTip(_lblGpuPinBadge,
            "PINNED · STRICT: Global WU block + per-device deny for Iris Xe & Arc A370M.\n" +
            "PINNED · GLOBAL: Global WU driver block only (manual Intel installers work).\n" +
            "DEFAULT · UNPINNED: Windows Update can push & downgrade GPU drivers.");
        ttMain.SetToolTip(_lblGpuPinDetail,
            "Live 64-bit HKLM registry values controlling Windows Update driver installs for PCI\\VEN_8086&DEV_46A6 & DEV_5693.");
        gpuGrid.Controls.Add(gpuTitle, 0, 0);
        gpuGrid.Controls.Add(_lblGpuPinBadge, 1, 0);
        gpuGrid.Controls.Add(_lblGpuPinDetail, 0, 1);
        gpuGrid.SetColumnSpan(_lblGpuPinDetail, 2);

        FlowLayoutPanel flwGpuBtns = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, S(4), 0, 0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        _btnPinGlobal = MakeCyberBtn("PIN GLOBAL (REC)", 134);
        ttMain.SetToolTip(_btnPinGlobal,
            "Blocks Windows Update from installing or downgrading drivers.\n" +
            "Your manual driver installs from intel.com continue to work normally.");
        _btnPinGlobal.Click += (s, e) => ApplyGpuPinAction(GpuPinAction.Global);

        _btnPinStrict = MakeCyberBtn("PIN STRICT (HOME)", 138);
        ttMain.SetToolTip(_btnPinStrict,
            "Applies Global block PLUS hardware DenyDeviceIDs for Iris Xe (46A6) and Arc A370M (5693).\n" +
            "Recommended on Windows Home so WU cannot bypass global policy.\n" +
            "Note: Also blocks manual Intel installers until you click LIFT FOR UPDATE.");
        _btnPinStrict.Click += (s, e) => ApplyGpuPinAction(GpuPinAction.PerDevice);

        _btnPinLift = MakeCyberBtn("LIFT FOR UPDATE", 118);
        ttMain.SetToolTip(_btnPinLift,
            "Temporarily removes ONLY the per-device GPU lock while keeping Global WU block active.\n" +
            "Click this before installing a new Intel driver manually, reboot, then click PIN STRICT (HOME).");
        _btnPinLift.Click += (s, e) => ApplyGpuPinAction(GpuPinAction.Lift);

        _btnPinRevert = MakeCyberBtn("REVERT DEFAULT", 116);
        ttMain.SetToolTip(_btnPinRevert,
            "Removes all GPU driver blocks (Global & Per-Device) and restores default Windows Update driver behavior.");
        _btnPinRevert.Click += (s, e) => ApplyGpuPinAction(GpuPinAction.Revert);

        Button btnPinRefresh = MakeCyberBtn("↻", 34);
        btnPinRefresh.Margin = new Padding(0);
        ttMain.SetToolTip(btnPinRefresh, "Re-read live registry status for [19] GPU Driver Pin.");
        btnPinRefresh.Click += (s, e) => RefreshGpuPinUi();

        flwGpuBtns.Controls.AddRange([_btnPinGlobal, _btnPinStrict, _btnPinLift, _btnPinRevert, btnPinRefresh]);
        gpuGrid.Controls.Add(flwGpuBtns, 0, 2);
        gpuGrid.SetColumnSpan(flwGpuBtns, 2);

        gpuCard.Controls.Add(gpuGrid);
        layout.Controls.Add(gpuCard, 0, 0);

        // =====================================================================
        // CARD 2: INTERACTIVE SYSTEM TUNING MATRIX [1]-[31] (tune.ps1)
        // =====================================================================
        BufferedPanel tuneCard = CreateCardShell(
            ModernTheme.CyberRuby,
            scale,
            new Padding(S(12), S(7), S(12), S(7)),
            new Padding(0));
        tuneCard.Dock = DockStyle.Fill;

        TableLayoutPanel tuneGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        tuneGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        tuneGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));
        tuneGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        tuneGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        tuneGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));

        Label tuneTitle = new()
        {
            Text = "SYSTEM TUNING MATRIX [1]-[31]  •  POWER, LATENCY, DEBLOAT & GAMING",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.2F, FontStyle.Bold),
            ForeColor = ModernTheme.CyberRuby,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        tuneGrid.Controls.Add(tuneTitle, 0, 0);

        FlowLayoutPanel flwTuneBar = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, S(3), 0, 0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };

        _cboTuneGroup = new DarkComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = S(104),
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            Margin = new Padding(0, S(1), S(8), 0),
        };
        _cboTuneGroup.Items.AddRange(["ALL", "core", "baseline", "advanced", "debloat", "gaming"]);
        _cboTuneGroup.SelectedIndex = 0;
        ttMain.SetToolTip(_cboTuneGroup,
            "Choose which tuning group to verify or apply:\n" +
            "ALL • core [1]-[9] • baseline [4.1]-[4.5] • advanced [10]-[18] • debloat [20]-[27],[30] • gaming [28]-[29],[31].");

        _chkTuneWhatIf = new DarkCheckBox
        {
            Text = "WhatIf",
            AutoSize = true,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextSecondary,
            Margin = new Padding(0, S(4), S(8), 0),
        };
        ttMain.SetToolTip(_chkTuneWhatIf,
            "Dry-run preview mode: shows WOULD FIX items when clicking Apply without changing any system setting.");

        _chkTuneSkipWifi = new DarkCheckBox
        {
            Text = "Skip Wi-Fi Restart",
            AutoSize = true,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextSecondary,
            Margin = new Padding(0, S(4), S(10), 0),
        };
        ttMain.SetToolTip(_chkTuneSkipWifi,
            "Skips the ~5 s Wi-Fi adapter restart after applying wireless tweaks (changes apply on next reconnect/reboot).");

        _btnTuneVerify = MakeCyberBtn("VERIFY", 82, primary: true);
        ttMain.SetToolTip(_btnTuneVerify,
            "Read-only scan of the selected group: checks current Windows settings and flags drifted items without making changes.");
        _btnTuneVerify.Click += async (s, e) => await RunTuneOperationAsync(apply: false);

        _btnTuneApply = MakeCyberBtn("APPLY DRIFTED", 112);
        ttMain.SetToolTip(_btnTuneApply,
            "Fixes every DRIFTED item in the selected group, then re-checks each fix to confirm it took.");
        _btnTuneApply.Click += async (s, e) => await RunTuneOperationAsync(apply: true);

        _btnTuneApplyItem = MakeCyberBtn("APPLY ITEM", 94);
        _btnTuneApplyItem.Enabled = false;
        _btnTuneApplyItem.Margin = new Padding(0);
        ttMain.SetToolTip(_btnTuneApplyItem,
            "Applies ONLY the currently selected row's item ID (you can also double-click a DRIFTED row).");
        _btnTuneApplyItem.Click += async (s, e) =>
        {
            if (_lvTuneItems.SelectedItems.Count > 0 &&
                _lvTuneItems.SelectedItems[0].Tag is TuneItemResult item &&
                !string.IsNullOrEmpty(item.Id))
            {
                await RunTuneOperationAsync(apply: true, itemOverride: item.Id);
            }
        };

        flwTuneBar.Controls.AddRange([_cboTuneGroup, _chkTuneWhatIf, _chkTuneSkipWifi, _btnTuneVerify, _btnTuneApply, _btnTuneApplyItem]);
        tuneGrid.Controls.Add(flwTuneBar, 0, 1);

        _lvTuneItems = new CyberListView
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, S(4), 0, S(4)),
        };
        _lvTuneItems.Columns.Add("ID", S(44));
        _lvTuneItems.Columns.Add("GROUP", S(70));
        _lvTuneItems.Columns.Add("TUNING SETTING", S(265));
        _lvTuneItems.Columns.Add("STATUS", S(84));
        _lvTuneItems.Columns.Add("DETAILS / ACTUAL", S(225));
        _lvTuneItems.SizeChanged += (s, e) =>
        {
            if (_lvTuneItems.Columns.Count == 5 && _lvTuneItems.ClientSize.Width > 500)
            {
                int fixedCols = 0;
                for (int i = 0; i < 4; i++) fixedCols += _lvTuneItems.Columns[i].Width;
                _lvTuneItems.Columns[4].Width = Math.Max(S(140), _lvTuneItems.ClientSize.Width - fixedCols - S(4));
            }
        };
        _lvTuneItems.SelectedIndexChanged += (s, e) => UpdateTuneApplyItemButton();
        _lvTuneItems.MouseMove += (s, e) =>
        {
            ListViewItem hit = _lvTuneItems.GetItemAt(e.X, e.Y);
            if (!ReferenceEquals(hit, _hoveredTuneRow))
            {
                _hoveredTuneRow = hit;
                ttMain.SetToolTip(
                    _lvTuneItems,
                    hit?.Tag is TuneItemResult item ? SystemTuner.GetItemTooltip(item) : null);
            }
        };
        _lvTuneItems.MouseLeave += (s, e) =>
        {
            if (_hoveredTuneRow is not null)
            {
                _hoveredTuneRow = null;
                ttMain.SetToolTip(_lvTuneItems, null);
            }
        };
        _lvTuneItems.DoubleClick += async (s, e) =>
        {
            if (!_tuneBusy &&
                _lvTuneItems.SelectedItems.Count > 0 &&
                _lvTuneItems.SelectedItems[0].Tag is TuneItemResult item &&
                item.Status == "DRIFTED")
            {
                await RunTuneOperationAsync(apply: true, itemOverride: item.Id);
            }
        };
        tuneGrid.Controls.Add(_lvTuneItems, 0, 2);

        _lblTuneSummary = new Label
        {
            Text = SystemTuner.HasTuneScriptAvailable()
                ? "Ready. Click VERIFY to audit system tuning without making changes."
                : "tune.ps1 not found next to app or embedded in build.",
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8F, FontStyle.Bold),
            ForeColor = ModernTheme.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        tuneGrid.Controls.Add(_lblTuneSummary, 0, 3);

        tuneCard.Controls.Add(tuneGrid);
        layout.Controls.Add(tuneCard, 0, 1);

        _tabTune.Controls.Add(layout);
        RefreshGpuPinUi();
    }

    private void RefreshGpuPinUi()
    {
        if (_lblGpuPinBadge is null || _lblGpuPinDetail is null) return;

        GpuPinState st = SystemTuner.GetGpuPinStatus();
        if (st.GlobalExclude && st.PerDeviceDeny)
        {
            _lblGpuPinBadge.Text = "● PINNED · STRICT";
            _lblGpuPinBadge.ForeColor = ModernTheme.CpuCyan;
        }
        else if (st.GlobalExclude)
        {
            _lblGpuPinBadge.Text = "● PINNED · GLOBAL";
            _lblGpuPinBadge.ForeColor = ModernTheme.MemGreen;
        }
        else if (st.ExcludeWuDrivers == 1 || st.SearchOrderConfig == 0 || st.PerDeviceDeny)
        {
            _lblGpuPinBadge.Text = "● PARTIAL PIN";
            _lblGpuPinBadge.ForeColor = ModernTheme.GpuAmber;
        }
        else
        {
            _lblGpuPinBadge.Text = "● DEFAULT · UNPINNED";
            _lblGpuPinBadge.ForeColor = ModernTheme.MsiRed;
        }

        string exStr = st.ExcludeWuDrivers.HasValue ? st.ExcludeWuDrivers.Value.ToString(CultureInfo.InvariantCulture) : "unset";
        string soStr = st.SearchOrderConfig.HasValue ? st.SearchOrderConfig.Value.ToString(CultureInfo.InvariantCulture) : "unset";
        string denyStr = st.PerDeviceDeny ? string.Join(", ", st.DeniedIds) : "none";
        _lblGpuPinDetail.Text = $"ExcludeWUDrivers={exStr} • SearchOrder={soStr} • PerDeviceDeny={denyStr}";

        bool strictActive = st.GlobalExclude && st.PerDeviceDeny;
        bool globalActive = st.GlobalExclude && !st.PerDeviceDeny;
        bool defaultActive = !st.GlobalExclude && !st.PerDeviceDeny && st.ExcludeWuDrivers != 1 && st.SearchOrderConfig != 0;

        SetPinBtnVisual(_btnPinGlobal, "PIN GLOBAL (REC)", globalActive, ModernTheme.MsiRed);
        SetPinBtnVisual(_btnPinStrict, "PIN STRICT (HOME)", strictActive, ModernTheme.MsiRed);
        if (_btnPinLift is not null)
        {
            _btnPinLift.Enabled = st.PerDeviceDeny;
            SetPinBtnVisual(_btnPinLift, "LIFT FOR UPDATE", false, ModernTheme.MsiRed);
        }
        SetPinBtnVisual(_btnPinRevert, "REVERT DEFAULT", defaultActive, Color.FromArgb(0x52, 0x1A, 0x28));
    }

    private static void SetPinBtnVisual(Button btn, string baseText, bool active, Color activeBg)
    {
        if (btn is null) return;
        btn.Text = active ? $"✓ {baseText}" : baseText;
        btn.BackColor = active ? activeBg : ModernTheme.SurfaceElevated;
        btn.ForeColor = active ? Color.White : (btn.Enabled ? ModernTheme.TextPrimary : ModernTheme.TextMuted);
        btn.FlatAppearance.BorderColor = active ? ModernTheme.MsiRedGlow : ModernTheme.BorderDefault;
        btn.FlatAppearance.MouseOverBackColor = active ? ModernTheme.MsiRedGlow : Theme.SurfaceHover;
    }

    private void ApplyGpuPinAction(GpuPinAction action)
    {
        try
        {
            SystemTuner.ApplyGpuPin(action);
            RefreshGpuPinUi();
            _lblTuneSummary.Text = action switch
            {
                GpuPinAction.Global => "GPU driver pin set to GLOBAL (WU driver pushes blocked; manual Intel installs work).",
                GpuPinAction.PerDevice => "GPU driver pin set to STRICT (per-device deny active for Iris Xe 46A6 & Arc A370M 5693).",
                GpuPinAction.Lift => "Per-device GPU deny lifted — install your Intel driver + reboot, then re-pin.",
                GpuPinAction.Revert => "GPU driver pin reverted to Windows Update default.",
                _ => _lblTuneSummary.Text,
            };
            _lblTuneSummary.ForeColor = action == GpuPinAction.Revert ? ModernTheme.GpuAmber : ModernTheme.MemGreen;
        }
        catch (Exception ex)
        {
            _lblTuneSummary.Text = $"GPU pin failed: {ex.Message}";
            _lblTuneSummary.ForeColor = ModernTheme.MsiRed;
        }
    }

    private void UpdateTuneApplyItemButton()
    {
        if (_btnTuneApplyItem is null || _lvTuneItems is null) return;
        _btnTuneApplyItem.Enabled = !_tuneBusy &&
            _lvTuneItems.SelectedItems.Count > 0 &&
            _lvTuneItems.SelectedItems[0].Tag is TuneItemResult item &&
            !string.IsNullOrEmpty(item.Id);
    }

    private async Task RunTuneOperationAsync(bool apply, string itemOverride = null)
    {
        if (_tuneBusy) return;
        _tuneBusy = true;

        string group = itemOverride is null ? (_cboTuneGroup?.SelectedItem as string ?? "ALL") : null;
        bool whatIf = _chkTuneWhatIf?.Checked ?? false;
        bool skipWifi = _chkTuneSkipWifi?.Checked ?? false;

        _btnTuneVerify.Enabled = false;
        _btnTuneApply.Enabled = false;
        _btnTuneApplyItem.Enabled = false;
        _cboTuneGroup.Enabled = false;

        _lblTuneSummary.Text = apply
            ? (whatIf ? "Running WhatIf dry-run..." : "Applying tuning changes...")
            : "Scanning system tuning status...";
        _lblTuneSummary.ForeColor = ModernTheme.CpuCyan;

        try
        {
            TuneRunReport report = await SystemTuner.RunTuneAsync(apply, group, itemOverride, whatIf, skipWifi);

            _lvTuneItems.BeginUpdate();
            try
            {
                if (itemOverride is null)
                {
                    _lvTuneItems.Items.Clear();
                    foreach (TuneItemResult r in report.Items)
                    {
                        _lvTuneItems.Items.Add(CreateTuneListViewItem(r));
                    }
                }
                else if (report.Items.Count > 0)
                {
                    // Update the matching rows in place when applying a single item ID
                    foreach (TuneItemResult updated in report.Items)
                    {
                        bool replaced = false;
                        for (int i = 0; i < _lvTuneItems.Items.Count; i++)
                        {
                            if (_lvTuneItems.Items[i].Tag is TuneItemResult existing &&
                                existing.Id == updated.Id &&
                                existing.Name == updated.Name)
                            {
                                _lvTuneItems.Items[i] = CreateTuneListViewItem(updated);
                                replaced = true;
                                break;
                            }
                        }
                        if (!replaced)
                        {
                            _lvTuneItems.Items.Add(CreateTuneListViewItem(updated));
                        }
                    }
                }
            }
            finally
            {
                _lvTuneItems.EndUpdate();
            }

            _lblTuneSummary.Text = string.IsNullOrEmpty(report.Summary)
                ? $"Completed (exit {report.ExitCode})."
                : report.Summary;

            bool hasIssues = report.ExitCode != 0 ||
                report.Items.Exists(i => i.Status is "DRIFTED" or "FAILED");
            _lblTuneSummary.ForeColor = hasIssues ? ModernTheme.GpuAmber : ModernTheme.MemGreen;
        }
        catch (Exception ex)
        {
            _lblTuneSummary.Text = $"Tune runner error: {ex.Message}";
            _lblTuneSummary.ForeColor = ModernTheme.MsiRed;
        }
        finally
        {
            _tuneBusy = false;
            _btnTuneVerify.Enabled = true;
            _btnTuneApply.Enabled = true;
            _cboTuneGroup.Enabled = true;
            UpdateTuneApplyItemButton();
        }
    }

    private static ListViewItem CreateTuneListViewItem(TuneItemResult r)
    {
        ListViewItem lvi = new(r.Id) { Tag = r };
        lvi.SubItems.Add(r.Group);
        lvi.SubItems.Add(r.Name);

        ListViewItem.ListViewSubItem statusSub = lvi.SubItems.Add(r.Status);
        statusSub.ForeColor = r.Status switch
        {
            "OK" => ModernTheme.MemGreen,
            "APPLIED" => ModernTheme.CpuCyan,
            "DRIFTED" or "FAILED" => ModernTheme.MsiRed,
            "MANUAL" or "WOULD FIX" => ModernTheme.GpuAmber,
            _ => ModernTheme.TextMuted,
        };

        lvi.SubItems.Add(r.Details);
        return lvi;
    }

}
