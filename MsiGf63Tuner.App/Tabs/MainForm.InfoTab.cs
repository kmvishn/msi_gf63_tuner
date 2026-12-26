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
{    private void SetupModernInfoTab()
    {
        TabPage page = tabInfo;
        if (page == null) return;

        float scale = CurrentAutoScaleDimensions.Height / 96f;
        if (scale <= 0f) { scale = 1f; }
        int S(int px) => (int)Math.Round(px * scale);

        page.Controls.Clear();
        page.BackColor = ModernTheme.BackgroundDeep;
        page.Padding = new Padding(S(14), S(12), S(14), S(12));

        TableLayoutPanel infoLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = ModernTheme.BackgroundDeep,
        };
        infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60F));
        infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40F));
        infoLayout.Paint += (s, e) => ModernTheme.DrawDotGrid(e.Graphics, infoLayout.ClientRectangle, S(26));

        // Card 1: Hardware & Firmware Identity
        BufferedPanel idCard = CreateCardShell(
            ModernTheme.MsiRed,
            scale,
            new Padding(S(14), S(10), S(14), S(10)),
            new Padding(0, 0, 0, S(8)));
        idCard.Dock = DockStyle.Fill;

        TableLayoutPanel idGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 7,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        idGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(160)));
        idGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        idGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
        for (int i = 0; i < 5; i++)
        {
            idGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 20F));
        }
        idGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));

        Label idTitle = new()
        {
            Text = "05.1 // HARDWARE & FIRMWARE IDENTITY",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.MsiRed,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        idGrid.Controls.Add(idTitle, 0, 0);
        idGrid.SetColumnSpan(idTitle, 2);

        void AddInfoField(string caption, TextBox tb, int row)
        {
            Label cap = new()
            {
                Text = caption,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = ModernTheme.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft,
            };
            tb.Dock = DockStyle.Fill;
            tb.BackColor = Theme.SurfaceAlt;
            tb.ForeColor = ModernTheme.TextPrimary;
            tb.Font = new Font("Consolas", 9.5F, FontStyle.Bold);
            tb.BorderStyle = BorderStyle.None;
            tb.Margin = new Padding(0, S(4), 0, S(4));

            idGrid.Controls.Add(cap, 0, row);
            idGrid.Controls.Add(tb, 1, row);
        }

        AddInfoField("CONFIG AUTHOR", txtAuthor, 1);
        AddInfoField("MANUFACTURER", txtManufacturer, 2);
        AddInfoField("LAPTOP MODEL", txtModel, 3);
        AddInfoField("EC FIRMWARE", txtFirmVer, 4);
        AddInfoField("EC BUILD DATE", txtFirmDate, 5);

        btnGetModel.Text = "⚡ DETECT HARDWARE & EC";
        btnGetModel.FlatStyle = FlatStyle.Flat;
        btnGetModel.UseVisualStyleBackColor = false;
        btnGetModel.Size = new Size(S(210), S(28));
        btnGetModel.Anchor = AnchorStyles.Left;
        btnGetModel.BackColor = ModernTheme.SurfaceElevated;
        btnGetModel.ForeColor = ModernTheme.TextPrimary;
        btnGetModel.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        btnGetModel.FlatAppearance.BorderSize = 1;
        btnGetModel.FlatAppearance.BorderColor = ModernTheme.MsiRed;
        btnGetModel.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
        btnGetModel.FlatAppearance.MouseDownBackColor = ModernTheme.MsiRedPressed;
        btnGetModel.Cursor = Cursors.Hand;

        FlowLayoutPanel flwInfoBtns = new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        Button btnCheckUpdates = ModernTheme.CreateButton("CHECK UPDATES", false, S(130), S(28));
        btnCheckUpdates.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
        btnCheckUpdates.Margin = new Padding(S(8), 0, 0, 0);
        ttMain.SetToolTip(btnCheckUpdates, "On-demand check against GitHub Releases (no background telemetry).");
        btnCheckUpdates.Click += async (s, e) =>
        {
            btnCheckUpdates.Enabled = false;
            btnCheckUpdates.Text = "CHECKING...";
            Version curVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(3, 2, 0);
            UpdateCheckResult res = await UpdateChecker.CheckLatestAsync(curVer);
            if (!IsDisposed)
            {
                btnCheckUpdates.Enabled = true;
                btnCheckUpdates.Text = res.UpdateAvailable ? $"GET {res.LatestTag}" : "CHECK UPDATES";
                ProfileOsdToast.ShowToast(res.Message);
                if (res.UpdateAvailable && !string.IsNullOrEmpty(res.ReleaseUrl))
                {
                    try { Process.Start(new ProcessStartInfo(res.ReleaseUrl) { UseShellExecute = true }); }
                    catch { }
                }
            }
        };
        flwInfoBtns.Controls.Add(btnGetModel);
        flwInfoBtns.Controls.Add(btnCheckUpdates);
        idGrid.Controls.Add(flwInfoBtns, 1, 6);

        idCard.Controls.Add(idGrid);
        infoLayout.Controls.Add(idCard, 0, 0);

        // Card 2: Runtime & Engine Telemetry
        BufferedPanel rtCard = CreateCardShell(
            ModernTheme.MsiRedGlow,
            scale,
            new Padding(S(14), S(10), S(14), S(10)),
            new Padding(0));
        rtCard.Dock = DockStyle.Fill;

        TableLayoutPanel rtGrid = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(0),
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        rtGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(160)));
        rtGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rtGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
        for (int i = 0; i < 4; i++)
        {
            rtGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        }

        Label rtTitle = new()
        {
            Text = "05.2 // ENGINE & RUNTIME TELEMETRY",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.MsiRedGlow,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        rtGrid.Controls.Add(rtTitle, 0, 0);
        rtGrid.SetColumnSpan(rtTitle, 2);

        void AddRtRow(string caption, string val, Color valColor, int row)
        {
            Label cap = new()
            {
                Text = caption,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = ModernTheme.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft,
            };
            Label v = new()
            {
                Text = val,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9F, FontStyle.Bold),
                ForeColor = valColor,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
            };
            rtGrid.Controls.Add(cap, 0, row);
            rtGrid.Controls.Add(v, 1, row);
        }

        AddRtRow("EC TRANSPORT", "Embedded WMI2 (Zero Kernel Drivers)", ModernTheme.MsiRedGlow, 1);
        AddRtRow("APP VERSION", $"v{Utils.GetVerString()}", ModernTheme.TextPrimary, 2);
        AddRtRow("ACTIVE CONFIG", Paths.CurrentConfV2, ModernTheme.TextSecondary, 3);
        AddRtRow("TELEMETRY STACK", "Windows Counters • RAPL • Intel Level Zero • IGCL • DXGI • ETW FPS", ModernTheme.TextSecondary, 4);

        rtCard.Controls.Add(rtGrid);
        infoLayout.Controls.Add(rtCard, 0, 1);

        page.Controls.Add(infoLayout);
    }

    private sealed class CyberListView : ListView
    {
        private readonly Font _headerFont = new("Segoe UI", 7.5F, FontStyle.Bold);
        private readonly Font _monoBoldFont = new("Consolas", 8.25F, FontStyle.Bold);
        private readonly Font _itemFont = new("Segoe UI", 8.25F, FontStyle.Regular);
        private readonly SolidBrush _headerBg = new(Color.FromArgb(0x13, 0x0E, 0x17));
        private readonly SolidBrush _rowEvenBg = new(Color.FromArgb(0x0A, 0x0D, 0x12));
        private readonly SolidBrush _rowOddBg = new(Color.FromArgb(0x0D, 0x0A, 0x11));
        private readonly SolidBrush _selBg = new(Color.FromArgb(0x26, 0x12, 0x1B));
        private readonly SolidBrush _accentBar = new(ModernTheme.MsiRed);
        private readonly Pen _headerLine = new(Color.FromArgb(0x55, 0x18, 0x2B), 1f);
        private readonly Pen _rowGrid = new(Color.FromArgb(0x1D, 0x11, 0x18), 1f);

        public CyberListView()
        {
            DoubleBuffered = true;
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            BorderStyle = BorderStyle.None;
            OwnerDraw = true;
            BackColor = Color.FromArgb(0x0A, 0x0D, 0x12);
            ForeColor = ModernTheme.TextPrimary;
            Font = _itemFont;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            e.Graphics.FillRectangle(_headerBg, e.Bounds);
            e.Graphics.DrawLine(_headerLine, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            Rectangle textRect = new(e.Bounds.X + 4, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 6), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.Header?.Text ?? "",
                _headerFont,
                textRect,
                ModernTheme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            // SubItem drawing paints the full row per column cleanly.
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            bool selected = (e.ItemState & ListViewItemStates.Selected) != 0 || e.Item.Selected;
            SolidBrush bg = selected ? _selBg : (e.ItemIndex % 2 == 0 ? _rowEvenBg : _rowOddBg);
            e.Graphics.FillRectangle(bg, e.Bounds);
            e.Graphics.DrawLine(_rowGrid, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (selected && e.ColumnIndex == 0)
            {
                e.Graphics.FillRectangle(_accentBar, e.Bounds.X, e.Bounds.Y, 2, e.Bounds.Height);
            }

            string text = e.SubItem?.Text ?? "";
            Font font = (e.ColumnIndex == 0 || e.ColumnIndex == 3) ? _monoBoldFont : _itemFont;
            Color color = e.ColumnIndex == 3
                ? e.SubItem.ForeColor
                : (e.ColumnIndex == 0 ? ModernTheme.TextSecondary
                : (e.ColumnIndex == 1 ? ModernTheme.TextMuted
                : (e.ColumnIndex == 4 ? ModernTheme.TextSecondary : ModernTheme.TextPrimary)));

            Rectangle textRect = new(e.Bounds.X + 5, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                font,
                textRect,
                color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _headerFont.Dispose();
                _monoBoldFont.Dispose();
                _itemFont.Dispose();
                _headerBg.Dispose();
                _rowEvenBg.Dispose();
                _rowOddBg.Dispose();
                _selBg.Dispose();
                _accentBar.Dispose();
                _headerLine.Dispose();
                _rowGrid.Dispose();
            }
            base.Dispose(disposing);
        }
    }

}
