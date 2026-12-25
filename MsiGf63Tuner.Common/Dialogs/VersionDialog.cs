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
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using MsiGf63Tuner.Common.UI;

namespace MsiGf63Tuner.Common.Dialogs;

public sealed partial class VersionDialog : Form
{
    private Bitmap _logoBmp;

    public VersionDialog()
    {
        InitializeComponent();

        // Load our own dragon-shield app icon (128x128) instead of legacy embedded bitmap
        try
        {
            using Stream s = typeof(VersionDialog).Assembly.GetManifestResourceStream("MsiGf63Tuner.App.fan.ico")
                ?? Assembly.GetEntryAssembly()?.GetManifestResourceStream("MsiGf63Tuner.App.fan.ico");
            if (s is not null)
            {
                using Icon ico = new(s, 128, 128);
                _logoBmp = ico.ToBitmap();
                picLogo.BackgroundImage = _logoBmp;
            }
        }
        catch { }

        FormClosed += (_, _) =>
        {
            picLogo.BackgroundImage = null;
            _logoBmp?.Dispose();
            _logoBmp = null;
        };

        // dark "MSI Dragon" theme (black + red)
        Theme.Apply(this);
        lblDesc.Text = Strings.GetString("abtDesc");
        lblCopyright.Text = Strings.GetString("abtCopyright");
        lblVersion.Text += Utils.GetVerString();

        string revision = Utils.GetRevision();

        if (string.IsNullOrEmpty(revision))
        {
            lblRevision.Hide();
        }
        else
        {
            lblRevision.Text += revision;
        }
    }

    private void btnLicense_Click(object sender, EventArgs e)
    {
        Process.Start("https://www.gnu.org/licenses/gpl-3.0.html#license-text");
    }

    private void btnSource_Click(object sender, EventArgs e)
    {
        Process.Start(Paths.ProjectPage);
    }

    private void btnFAQ_Click(object sender, EventArgs e)
    {
        Process.Start($"{Paths.ProjectPage}#readme");
    }

    private void btnIssues_Click(object sender, EventArgs e)
    {
        Process.Start($"{Paths.ProjectPage}/issues");
    }
}
