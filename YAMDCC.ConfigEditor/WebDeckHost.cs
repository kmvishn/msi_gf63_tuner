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
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using YAMDCC.Common;
using YAMDCC.Common.Configs;
using YAMDCC.Common.Monitoring;

namespace YAMDCC.ConfigEditor;

internal sealed partial class MainForm
{
    private WebView2 _webDeck;
    private bool _webDeckActive;
    private bool _webDeckReady;
    private bool _webDeckInitStarted;
    private bool _webDeckSuspended;
    private readonly JavaScriptSerializer _deckJson = new();

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private async void InitWebCommandDeck()
    {
        if (_webDeckInitStarted || IsDisposed)
        {
            return;
        }
        _webDeckInitStarted = true;

        try
        {
            string html = LoadEmbeddedDeckHtml();
            if (string.IsNullOrEmpty(html))
            {
                return;
            }

            string userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "msi_gf63_tuner",
                "WebView2");
            Directory.CreateDirectory(userData);

            CoreWebView2EnvironmentOptions opts = new(
                "--disable-features=Translate,OptimizationHints,MediaRouter,CalculateNativeWinOcclusion --disable-background-networking");
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userData, opts);

            if (IsDisposed) return;

            _webDeck = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(5, 5, 10),
                Visible = false,
            };
            Controls.Add(_webDeck);
            _webDeck.BringToFront();

            await _webDeck.EnsureCoreWebView2Async(env);
            if (IsDisposed) return;

            CoreWebView2Settings st = _webDeck.CoreWebView2.Settings;
            st.AreDefaultContextMenusEnabled = false;
            st.AreDevToolsEnabled = false;
            st.IsStatusBarEnabled = false;
            st.IsZoomControlEnabled = false;
            st.AreBrowserAcceleratorKeysEnabled = false;

            _webDeck.CoreWebView2.WebMessageReceived += OnWebDeckMessage;
            _webDeck.CoreWebView2.NavigateToString(html);

            // Suspend renderer + lower memory when hidden/minimized to tray
            VisibleChanged += (s, e) => UpdateWebDeckLifecycle();
            Resize += (s, e) => UpdateWebDeckLifecycle();

            // Switch seamlessly to frameless GPU Command Deck once WebView2 is ready
            FormBorderStyle = FormBorderStyle.None;
            if (MainMenuStrip != null) MainMenuStrip.Visible = false;
            if (tblMain != null) tblMain.Visible = false;
            _webDeck.Visible = true;
            _webDeckActive = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"WebView2 Command Deck fallback: {ex.Message}");
            SwitchToClassicWinForms();
        }
    }

    private void SwitchToClassicWinForms(TabPage selectTab = null)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => SwitchToClassicWinForms(selectTab)));
            return;
        }
        _webDeckActive = false;
        _webDeckReady = false;
        if (_webDeck != null) _webDeck.Visible = false;
        FormBorderStyle = FormBorderStyle.Sizable;
        if (MainMenuStrip != null) MainMenuStrip.Visible = true;
        if (tblMain != null) tblMain.Visible = true;
        if (selectTab != null && tcMain != null)
        {
            tcMain.SelectedTab = selectTab;
        }
    }

    private static string LoadEmbeddedDeckHtml()
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        using Stream stream = asm.GetManifestResourceStream("YAMDCC.ConfigEditor.command-deck.html");
        if (stream == null) return null;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private void OnWebDeckMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            Dictionary<string, object> msg = _deckJson.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
            if (msg == null || !msg.TryGetValue("type", out object typeObj)) return;
            string type = typeObj?.ToString() ?? "";

            switch (type)
            {
                case "ready":
                    _webDeckReady = true;
                    PushWebDeckState();
                    break;
                case "winDrag":
                    ReleaseCapture();
                    _ = SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                    break;
                case "winMin":
                    WindowState = FormWindowState.Minimized;
                    break;
                case "winMax":
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    break;
                case "winHide":
                    Hide();
                    break;
                case "setCoolerBoost":
                    if (chkFullBlast != null)
                    {
                        chkFullBlast.Checked = ReadBool(msg, "enabled");
                        PushWebDeckState();
                    }
                    break;
                case "setChargeLimit":
                {
                    bool on = ReadBool(msg, "enabled");
                    int val = Math.Max(40, Math.Min(100, ReadInt(msg, "value", 80)));
                    if (numChgLim != null && val >= numChgLim.Minimum && val <= numChgLim.Maximum)
                    {
                        numChgLim.Value = val;
                    }
                    if (chkChgLim != null) chkChgLim.Checked = on;
                    ApplyConf(this, EventArgs.Empty);
                    PushWebDeckState();
                    break;
                }
                case "setFnSwap":
                    if (chkWinFnSwap != null)
                    {
                        chkWinFnSwap.Checked = ReadBool(msg, "enabled");
                        ApplyConf(this, EventArgs.Empty);
                        PushWebDeckState();
                    }
                    break;
                case "setKeyLight":
                    if (tbKeyLight != null)
                    {
                        int lvl = Math.Max(tbKeyLight.Minimum, Math.Min(tbKeyLight.Maximum, ReadInt(msg, "level", 0)));
                        tbKeyLight.Value = lvl;
                        ApplyConf(this, EventArgs.Empty);
                        PushWebDeckState();
                    }
                    break;
                case "setFanProfile":
                {
                    int idx = ReadInt(msg, "index", 0);
                    if (cboProfSel != null && idx >= 0 && idx < cboProfSel.Items.Count)
                    {
                        cboProfSel.SelectedIndex = idx;
                        ApplyConf(this, EventArgs.Empty);
                        PushWebDeckState();
                    }
                    break;
                }
                case "applyCurve":
                    ApplyCurveFromWeb(msg);
                    break;
                case "setRefreshHz":
                {
                    int hz = ReadInt(msg, "hz", 144);
                    DeviceToggleResult res = DisplayPowerControls.SetRefreshRateHz(hz);
                    if (res.Success && Overlay is not null && !Overlay.IsDisposed)
                    {
                        Overlay.SetCorner(CommonConfig.GetOverlayCorner());
                    }
                    _cachedRailHz = DisplayPowerControls.GetCurrentRefreshRateHz();
                    SendDeckToast(res.Success ? $"Display set to {hz} Hz" : res.Message);
                    PushWebDeckState();
                    break;
                }
                case "setAutoHz":
                    _dispPowerSettings.AutoHzOnPower = ReadBool(msg, "enabled");
                    DisplayPowerControls.SaveSettings(_dispPowerSettings);
                    SendDeckToast(_dispPowerSettings.AutoHzOnPower ? "Auto AC/DC Hz enabled" : "Auto AC/DC Hz disabled");
                    PushWebDeckState();
                    break;
                case "toggleMpo":
                {
                    bool cur = AudioDisplayControls.IsMpoDisabled();
                    DeviceToggleResult res = AudioDisplayControls.SetMpoDisabled(!cur);
                    _cachedMpoOff = AudioDisplayControls.IsMpoDisabled();
                    SendDeckToast(res.Success ? (_cachedMpoOff ? "MPO OFF (reboot to apply)" : "MPO ON (reboot to apply)") : res.Message);
                    PushWebDeckState();
                    break;
                }
                case "setCpuPreset":
                {
                    string preset = msg.TryGetValue("preset", out object pObj) ? pObj?.ToString() : "BAL";
                    Guid ov = preset == "ECO"
                        ? DisplayPowerControls.OverlayBestEfficiency
                        : preset == "GAME"
                            ? DisplayPowerControls.OverlayBestPerformance
                            : DisplayPowerControls.OverlayBalanced;
                    int eppP = preset == "ECO" ? 80 : preset == "GAME" ? 10 : 45;
                    int eppE = preset == "ECO" ? 90 : preset == "GAME" ? 25 : 45;
                    int boost = preset == "ECO" ? 0 : preset == "GAME" ? 2 : 1;
                    DeviceToggleResult res = DisplayPowerControls.SetCpuPower(eppP, eppE, boost, overlayOverride: ov);
                    SendDeckToast(res.Success ? $"Hybrid CPU set to {preset}" : res.Message);
                    PushWebDeckState();
                    break;
                }
                case "setBoostMode":
                {
                    int idx = ReadInt(msg, "index", 1);
                    CpuPowerSnapshot cur = DisplayPowerControls.QueryCpuPower();
                    DeviceToggleResult res = DisplayPowerControls.SetCpuPower(cur.PCoreEpp, cur.ECoreEpp, idx);
                    SendDeckToast(res.Success ? "Turbo Boost mode updated" : res.Message);
                    PushWebDeckState();
                    break;
                }
                case "toggleGaming":
                    ToggleGamingMode(!_gamingSnap.Active);
                    PushWebDeckState();
                    break;
                case "setBgCalm":
                    _gamingSettings.BackgroundCalmEnabled = ReadBool(msg, "enabled");
                    GamingSuiteControls.SaveSettings(_gamingSettings);
                    if (!_gamingSettings.BackgroundCalmEnabled) _bgCalm.RestoreAll();
                    PushWebDeckState();
                    break;
                case "setAutoGame":
                    _gamingSettings.AutoGameRuleEnabled = ReadBool(msg, "enabled");
                    GamingSuiteControls.SaveSettings(_gamingSettings);
                    PushWebDeckState();
                    break;
                case "openRules":
                    GameRulesDialog.Show(this, _gamingSettings);
                    break;
                case "openHealth":
                    ShowSystemReadinessPopup(this);
                    break;
                case "toggleDgpuLock":
                    ToggleDeckDgpuAsync(!DeviceControls.IsEcoModeActive());
                    break;
                case "lockDgpu":
                    ToggleDeckDgpuAsync(true);
                    break;
                case "unlockDgpu":
                    ToggleDeckDgpuAsync(false);
                    break;
                case "diagDgpu":
                {
                    List<string> parts = [];
                    if (_dgpuPowerChain?.Nodes != null)
                    {
                        foreach (DgpuPowerNode n in _dgpuPowerChain.Nodes)
                        {
                            parts.Add($"{n.Label}: {n.StateText}");
                        }
                    }
                    List<DgpuWakeProcess> culprits = DeviceControls.FindDiscreteGpuProcesses(GetDiscreteLuid());
                    string msgTxt = parts.Count > 0 ? string.Join(" · ", parts) : "Chain unavailable";
                    if (culprits.Count > 0)
                    {
                        List<string> names = [];
                        foreach (DgpuWakeProcess wp in culprits) names.Add(wp.Name);
                        msgTxt += " | Active: " + string.Join(", ", names);
                    }
                    else
                    {
                        msgTxt += " | No wake culprits";
                    }
                    _webDeck?.CoreWebView2?.PostWebMessageAsJson(_deckJson.Serialize(new Dictionary<string, object>
                    {
                        ["type"] = "diag",
                        ["msg"] = msgTxt,
                    }));
                    SendDeckToast(_dgpuPowerChain?.AllInD3 == true ? "All PCIe nodes in D3 Cold" : "dGPU chain active — see diag");
                    break;
                }
                case "setPerfMode":
                {
                    int idx = ReadInt(msg, "index", 0);
                    if (cboPerfMode != null && idx >= 0 && idx < cboPerfMode.Items.Count)
                    {
                        cboPerfMode.SelectedIndex = idx;
                        ApplyConf(this, EventArgs.Empty);
                        SendDeckToast($"EC Profile: {cboPerfMode.SelectedItem}");
                        PushWebDeckState();
                    }
                    break;
                }
                case "toggleMicMute":
                {
                    DeviceToggleResult mr = MicMuteController.ToggleMute();
                    SendDeckToast(mr.Success ? mr.Message : "Mic control unavailable");
                    PushWebDeckState();
                    break;
                }
                case "setBrightness":
                {
                    int pct = Math.Max(0, Math.Min(100, ReadInt(msg, "value", 80)));
                    _ = BrightnessControls.SetBrightness(pct);
                    PushWebDeckState();
                    break;
                }
                case "gpuPin":
                {
                    string act = msg.TryGetValue("action", out object aObj) ? aObj?.ToString() : "Global";
                    GpuPinAction pa = act == "PerDevice" ? GpuPinAction.PerDevice
                        : act == "Lift" ? GpuPinAction.Lift
                        : act == "Revert" ? GpuPinAction.Revert
                        : GpuPinAction.Global;
                    try
                    {
                        SystemTuner.ApplyGpuPin(pa);
                        RefreshGpuPinUi();
                        SendDeckToast($"GPU driver pin: {act}");
                        PushWebDeckState();
                    }
                    catch (Exception ex)
                    {
                        SendDeckToast($"GPU pin failed: {ex.Message}");
                    }
                    break;
                }
                case "tuneRun":
                    RunDeckTuneAsync(msg);
                    break;
                case "openClassicTab":
                    SwitchToClassicWinForms(_tabTune);
                    break;
                case "switchClassic":
                    SwitchToClassicWinForms(TabMonitoring);
                    break;
                case "toggleOverlay":
                    if (tsiOverlay != null) tsiOverlay.Checked = !tsiOverlay.Checked;
                    break;
                case "cyclePerfMode":
                    if (cboPerfMode != null && cboPerfMode.Items.Count > 0)
                    {
                        cboPerfMode.SelectedIndex = (cboPerfMode.SelectedIndex + 1) % cboPerfMode.Items.Count;
                        ApplyConf(this, EventArgs.Empty);
                        PushWebDeckState();
                    }
                    break;
                case "checkUpdates":
                    CheckDeckUpdatesAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"WebDeck msg err: {ex.Message}");
        }
    }

    private async void ToggleDeckDgpuAsync(bool lockEco)
    {
        DeviceToggleResult res = lockEco
            ? await DeviceControls.EnableEcoModeAsync(GetDiscreteLuid(), _dgpuState, GetKnownDiscreteDeviceIds())
            : await DeviceControls.DisableEcoModeAsync();
        if (IsDisposed) return;
        _ecoModeActive = DeviceControls.IsEcoModeActive();
        SendDeckToast(res.Success ? (lockEco ? "dGPU Eco-Lock applied" : "dGPU unlocked for gaming") : res.Message);
        PushWebDeckState();
    }

    private async void RunDeckTuneAsync(Dictionary<string, object> msg)
    {
        if (!_webDeckReady || _webDeck?.CoreWebView2 == null) return;
        bool apply = ReadBool(msg, "apply");
        string group = msg.TryGetValue("group", out object gObj) ? gObj?.ToString() : "ALL";
        string itemId = msg.TryGetValue("itemId", out object iObj) ? iObj?.ToString() : null;
        if (string.IsNullOrWhiteSpace(itemId)) itemId = null;
        bool whatIf = ReadBool(msg, "whatIf");
        bool skipWifi = ReadBool(msg, "skipWifi");

        try
        {
            TuneRunReport rep = await SystemTuner.RunTuneAsync(apply, itemId == null ? group : null, itemId, whatIf, skipWifi);
            if (IsDisposed || !_webDeckReady || _webDeck?.CoreWebView2 == null) return;
            List<Dictionary<string, object>> rows = [];
            foreach (TuneItemResult r in rep.Items)
            {
                rows.Add(new Dictionary<string, object>
                {
                    ["id"] = r.Id,
                    ["group"] = r.Group,
                    ["name"] = r.Name,
                    ["status"] = r.Status,
                    ["details"] = r.Details,
                });
            }
            string json = _deckJson.Serialize(new Dictionary<string, object>
            {
                ["type"] = "tuneResult",
                ["partial"] = itemId != null,
                ["summary"] = string.IsNullOrEmpty(rep.Summary) ? $"Completed ({rows.Count} items)" : rep.Summary,
                ["items"] = rows,
            });
            _webDeck.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            SendDeckToast($"Tuner error: {ex.Message}");
        }
    }

    private void ApplyCurveFromWeb(Dictionary<string, object> msg)
    {
        if (Config?.CpuFan?.FanProfs == null || cboProfSel == null || cboProfSel.SelectedIndex < 0) return;
        if (!msg.TryGetValue("speeds", out object spdObj) || spdObj is not System.Collections.ArrayList arr) return;
        FanProf prof = Config.CpuFan.FanProfs[cboProfSel.SelectedIndex];
        if (prof?.Thresholds == null) return;
        int count = Math.Min(arr.Count, prof.Thresholds.Count);
        for (int i = 0; i < count; i++)
        {
            byte spd = (byte)Math.Max(0, Math.Min(100, Convert.ToInt32(arr[i], CultureInfo.InvariantCulture)));
            prof.Thresholds[i].Speed = spd;
            if (numFanSpds != null && i < numFanSpds.Length && numFanSpds[i] != null)
            {
                numFanSpds[i].Value = spd;
            }
        }
        ApplyConf(this, EventArgs.Empty);
        PushWebDeckState();
    }

    private async void CheckDeckUpdatesAsync()
    {
        Version curVer = new(Utils.GetVerString().Split('-')[0]);
        UpdateCheckResult res = await UpdateChecker.CheckLatestAsync(curVer);
        if (_webDeckReady && _webDeck?.CoreWebView2 != null)
        {
            string json = _deckJson.Serialize(new Dictionary<string, object>
            {
                ["type"] = "update",
                ["msg"] = res.Message,
            });
            _webDeck.CoreWebView2.PostWebMessageAsJson(json);
        }
    }

    private void SendDeckToast(string text)
    {
        if (!_webDeckReady || _webDeck?.CoreWebView2 == null) return;
        string json = _deckJson.Serialize(new Dictionary<string, object>
        {
            ["type"] = "toast",
            ["msg"] = text ?? "",
        });
        _webDeck.CoreWebView2.PostWebMessageAsJson(json);
    }

    private async void UpdateWebDeckLifecycle()
    {
        if (!_webDeckActive || _webDeck?.CoreWebView2 == null || IsDisposed) return;
        bool shouldSleep = !Visible || WindowState == FormWindowState.Minimized;
        try
        {
            if (shouldSleep && !_webDeckSuspended)
            {
                _webDeckSuspended = true;
                _webDeck.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
                await _webDeck.CoreWebView2.ExecuteScriptAsync("window.__setDeckVisible && window.__setDeckVisible(false);");
                _ = await _webDeck.CoreWebView2.TrySuspendAsync();
            }
            else if (!shouldSleep && _webDeckSuspended)
            {
                _webDeckSuspended = false;
                _webDeck.CoreWebView2.Resume();
                _webDeck.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                await _webDeck.CoreWebView2.ExecuteScriptAsync("window.__setDeckVisible && window.__setDeckVisible(true);");
                PushWebDeckState();
            }
        }
        catch { }
    }

    private void PushWebDeckState()
    {
        if (!_webDeckActive || !_webDeckReady || _webDeckSuspended || !Visible || WindowState == FormWindowState.Minimized || _webDeck?.CoreWebView2 == null || IsDisposed)
        {
            return;
        }

        try
        {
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

            List<string> fanProfs = [];
            List<int> cTemps = [];
            List<int> cSpds = [];
            int fanIdx = cboProfSel?.SelectedIndex ?? 0;
            if (Config?.CpuFan?.FanProfs != null)
            {
                foreach (FanProf fp in Config.CpuFan.FanProfs) fanProfs.Add(fp.Name);
                if (fanIdx >= 0 && fanIdx < Config.CpuFan.FanProfs.Count && Config.CpuFan.FanProfs[fanIdx].Thresholds != null)
                {
                    foreach (Threshold pt in Config.CpuFan.FanProfs[fanIdx].Thresholds)
                    {
                        cTemps.Add(pt.Tup);
                        cSpds.Add(pt.Speed);
                    }
                }
            }

            CpuPowerSnapshot cpuPwr = DisplayPowerControls.QueryCpuPower();
            string eppText = cpuPwr.Available
                ? $"{(cpuPwr.IsAc ? "AC" : "DC")}: EPP {cpuPwr.PCoreEpp}/{cpuPwr.ECoreEpp} • {DisplayPowerControls.GetEffectiveOverlayLabel()}"
                : "EPP --/--";

            string gpuVramText = "-- MB";
            string gpuPwrText = "-- W";
            int gpuLoadVal = 0;
            int igpuLoadVal = 0;
            string igpuPwrText = "-- W";
            string igpuVramText = "-- MB";
            if (_lastSnapshot?.Gpus != null)
            {
                foreach (GpuReading gr in _lastSnapshot.Gpus)
                {
                    if (gr.Discrete)
                    {
                        if (gr.VramUsedMB > 0) gpuVramText = $"{gr.VramUsedMB:F0} MB";
                        if (gr.Watts.HasValue) gpuPwrText = $"{gr.Watts.Value:F1} W";
                        gpuLoadVal = (int)Math.Round(gr.LoadPercent);
                    }
                    else
                    {
                        igpuLoadVal = (int)Math.Round(gr.LoadPercent);
                        if (gr.Watts.HasValue) igpuPwrText = $"{gr.Watts.Value:F1} W";
                        if (gr.VramUsedMB > 0) igpuVramText = $"{gr.VramUsedMB:F0} MB";
                    }
                }
            }

            List<string> perfModes = [];
            int perfIdx = cboPerfMode?.SelectedIndex ?? 0;
            if (cboPerfMode != null)
            {
                foreach (object item in cboPerfMode.Items) perfModes.Add(item?.ToString() ?? "");
            }

            double? batWatts = _lastSnapshot?.BatteryWatts;
            string batWattsText = batWatts.HasValue
                ? $"{Math.Abs(batWatts.Value):F1} W {(batWatts.Value < 0 ? "DISCHG" : "CHG")}"
                : (ps.PowerLineStatus == PowerLineStatus.Online ? "AC DIRECT" : "-- W");
            string batEtaText = DisplayPowerControls.FormatRuntimeEta(ps, batWatts, _batHealth);

            string nvmeText = _nvmeHealth is { Valid: true }
                ? $"{_nvmeHealth.TempC}°C · {_nvmeHealth.WearPercent}% wear"
                : "512 GB · PCIe 3.0 x4";

            string fpsText = _lastSnapshot?.Fps.HasValue == true
                ? $"{_lastSnapshot.Fps.Value:F0} FPS"
                : "";
            string coreWText = _lastSnapshot?.CpuCoresWatts.HasValue == true
                ? $"{_lastSnapshot.CpuCoresWatts.Value:F1} W"
                : "-- W";

            bool? micMuted = MicMuteController.GetMuted();
            int brightnessPct = BrightnessControls.GetBrightness();
            int keyLightMax = tbKeyLight?.Maximum > 0 ? tbKeyLight.Maximum : 3;

            GpuPinState pin = SystemTuner.GetGpuPinStatus();
            string pinLabel = (pin.GlobalExclude && pin.PerDeviceDeny) ? "PINNED · STRICT"
                : pin.GlobalExclude ? "PINNED · GLOBAL"
                : (pin.ExcludeWuDrivers == 1 || pin.SearchOrderConfig == 0 || pin.PerDeviceDeny) ? "PARTIAL PIN"
                : "UNPINNED";
            string pinDetail = $"WUExclude={(pin.ExcludeWuDrivers.HasValue ? pin.ExcludeWuDrivers.Value.ToString(CultureInfo.InvariantCulture) : "—")} · SearchOrder={(pin.SearchOrderConfig.HasValue ? pin.SearchOrderConfig.Value.ToString(CultureInfo.InvariantCulture) : "—")} · Deny={(pin.PerDeviceDeny ? string.Join(",", pin.DeniedIds) : "none")}";

            Dictionary<string, object> payload = new()
            {
                ["type"] = "state",
                ["version"] = $"v{Utils.GetVerString()}",
                ["pinLabel"] = pinLabel,
                ["pinDetail"] = pinDetail,
                ["pinStrict"] = pin.GlobalExclude && pin.PerDeviceDeny,
                ["pinGlobal"] = pin.GlobalExclude && !pin.PerDeviceDeny,
                ["pinCanLift"] = pin.PerDeviceDeny,
                ["perfModes"] = perfModes,
                ["perfIdx"] = perfIdx,
                ["batWatts"] = batWattsText,
                ["batEta"] = batEtaText ?? "",
                ["nvmeText"] = nvmeText,
                ["cpuCoreW"] = coreWText,
                ["fpsText"] = fpsText,
                ["micMuted"] = micMuted == true,
                ["brightness"] = brightnessPct,
                ["keyLightMax"] = keyLightMax,
                ["cpuTemp"] = _lastCpuTempC,
                ["gpuTemp"] = _lastGpuTempC,
                ["cpuLoad"] = _cpuLoadPct,
                ["cpuClk"] = lblCpuClock?.Text ?? "-- MHz",
                ["cpuPwr"] = lblCpuPkgW?.Text ?? "-- W",
                ["igpuLoad"] = igpuLoadVal,
                ["igpuPwr"] = igpuPwrText,
                ["igpuVram"] = igpuVramText,
                ["rpm"] = _lastFanRpm,
                ["fanPct"] = _fanSpeedPct,
                ["boost"] = chkFullBlast?.Checked ?? false,
                ["mode"] = modeLabel,
                ["dgpuActive"] = dgpuActive,
                ["ecoLocked"] = _ecoModeActive,
                ["gpuLoad"] = gpuLoadVal,
                ["gpuVram"] = gpuVramText,
                ["gpuPwr"] = gpuPwrText,
                ["ramPct"] = _ramLoadPct,
                ["ramText"] = lblRamUsed?.Text ?? "-- / 16 GB",
                ["batPct"] = batPct,
                ["onAc"] = ps.PowerLineStatus == PowerLineStatus.Online,
                ["batHealth"] = FormatBatteryHealthBadge(_batHealth),
                ["netRx"] = _prevNetRx ?? "↓ 0 KB/s",
                ["netTx"] = _prevNetTx ?? "↑ 0 KB/s",
                ["netPing"] = _lastPingMs >= 0 ? $"{_lastPingMs} ms" : "-- ms",
                ["netLink"] = _lblNetLink?.Text ?? "Wi-Fi 6 AX201",
                ["hz"] = _cachedRailHz > 0 ? _cachedRailHz : 144,
                ["mpoOff"] = _cachedMpoOff,
                ["autoHz"] = _dispPowerSettings.AutoHzOnPower,
                ["eppText"] = eppText,
                ["boostModes"] = DisplayPowerControls.BoostModeLabels,
                ["boostIdx"] = cpuPwr.BoostMode,
                ["chgLimOn"] = chkChgLim?.Checked ?? false,
                ["chgLimVal"] = (int)(numChgLim?.Value ?? 80),
                ["fnSwap"] = chkWinFnSwap?.Checked ?? false,
                ["keyLight"] = tbKeyLight?.Value ?? 0,
                ["gamingOn"] = _gamingSnap.Active,
                ["bgCalm"] = _gamingSettings.BackgroundCalmEnabled,
                ["autoGame"] = _gamingSettings.AutoGameRuleEnabled,
                ["fanProfiles"] = fanProfs,
                ["fanProfIdx"] = fanIdx,
                ["curveTemps"] = cTemps,
                ["curveSpds"] = cSpds,
            };

            if (_webDeck.CoreWebView2.MemoryUsageTargetLevel != CoreWebView2MemoryUsageTargetLevel.Normal)
            {
                _webDeck.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            _webDeck.CoreWebView2.PostWebMessageAsJson(_deckJson.Serialize(payload));
        }
        catch { }
    }

    private static bool ReadBool(Dictionary<string, object> msg, string key) =>
        msg.TryGetValue(key, out object v) && v is bool b && b;

    private static int ReadInt(Dictionary<string, object> msg, string key, int fallback)
    {
        if (!msg.TryGetValue(key, out object v) || v == null) return fallback;
        try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
        catch { return fallback; }
    }
}
