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
using YAMDCC.Common;
using YAMDCC.Common.Configs;
using YAMDCC.Common.Dialogs;
using YAMDCC.Common.Logs;
using YAMDCC.Common.Monitoring;
using YAMDCC.Common.UI;
using YAMDCC.IPC;

namespace YAMDCC.ConfigEditor;

internal sealed partial class MainForm : Form
{
    #region Fields
    private readonly Status AppStatus = new();

    /// <summary>
    /// The YAMDCC config that is currently open for editing.
    /// </summary>
    private YamdccCfg Config;

    /// <summary>
    /// The client that connects to the YAMDCC Service
    /// </summary>
    private readonly NamedPipeClient<ServiceResponse, ServiceCommand> IPCClient =
        new("YAMDCC-Server");

    private NumericUpDown[] numUpTs, numDownTs, numFanSpds;
    private DarkTrackBar[] tbFanSpds;

    private readonly ToolTip ttMain = new();

    private readonly Timer tmrPoll, tmrStatusReset, tmrSvcTimeout, tmrSlowPoll;

    private int Debug;

    #region Monitoring
    /// <summary>
    /// Driver-free system sensors (CPU power/clock/load, per-GPU load and
    /// VRAM, memory) shown on the Monitoring tab alongside the EC's readings.
    /// </summary>
    private SystemSensors Sensors;

    private Label lblCpuLoad, lblCpuClock, lblCpuPkgW, lblCpuCoreW, lblRamUsed, lblSysPower;
    private BufferedPanel _cpuGaugePanel, _ramGaugePanel, _fanGaugePanel, _batGaugePanel, _fpsGraphPanel;
    private Label _ramLoadLabel, _batLoadLabel, _batStateLabel, _fanBoostLabel, _fpsPeakLabel;
    private Label _lblDevCtrlMsg, _lblNetRx, _lblNetTx, _lblNetLink, _lblNetPing;
    private BufferedPanel _netGraphPanel;
    private Button _btnDgpuToggle;
    private readonly NetTelemetryReader _netTelemetry = new();
    private readonly List<double> _netRxHistory = [];
    private readonly List<double> _netTxHistory = [];
    private const int MaxNetHistory = 60;
    private PointF[] _netRxPtsBuf = new PointF[MaxNetHistory];
    private PointF[] _netTxPtsBuf = new PointF[MaxNetHistory];
    private PointF[] _netRxPolyBuf = new PointF[MaxNetHistory + 2];
    private static readonly Pen s_netRxGlowPen = new(Color.FromArgb(45, 0x00, 0xE5, 0xFF), 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static readonly Pen s_netRxLinePen = new(Color.FromArgb(0x00, 0xE5, 0xFF), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static readonly Pen s_netTxLinePen = new(Color.FromArgb(0xFF, 0x8A, 0x5C), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static readonly SolidBrush s_netRxFillBrush = new(Color.FromArgb(36, 0x00, 0xE5, 0xFF));
    private GpuDeviceState _dgpuState;
    private DgpuPowerChainState _dgpuPowerChain;
    private bool _ecoModeActive;
    private List<DgpuWakeProcess> _dgpuWakeProcs = [];
    private bool _devRefreshInFlight, _devToggleInFlight, _netEventsHooked, _pingInFlight;
    private DateTime _lastDevRefreshUtc = DateTime.MinValue;
    private DateTime _lastPingUtc = DateTime.MinValue;
    private long _lastPingMs = -1;
    private string _prevNetRx = "", _prevNetTx = "", _prevNetLink = "", _prevNetTip = "", _prevNetPing = "";
    private int _cpuLoadPct, _ramLoadPct, _fanSpeedPct, _batLoadPct;
    private int _lastFanRpm, _maxFanRpm = 5700, _lastCpuTempC, _lastGpuTempC;
    private bool _hasFanRpm;
    private byte _lastCpuFanTarget, _lastGpuFanTarget;
    private string _prevFanTip = "";
    private readonly List<int> _fpsHistory = [];
    private const int MaxFpsHistory = 60;
    private PointF[] _fpsPtsBuf = new PointF[MaxFpsHistory];
    private PointF[] _fpsPolyBuf = new PointF[MaxFpsHistory + 2];

    // Cached immutable GDI+ resources for high-frequency HUD gauge & graph repaints
    private static readonly Pen s_gaugeTickUnlitPen = new(Color.FromArgb(0x30, 0x18, 0x22), 1.2f);
    private static readonly Pen s_gaugeInnerPen = new(Color.FromArgb(0x28, 0x14, 0x1D), 1f);
    private static readonly SolidBrush s_gaugeHotTipBrush = new(Color.FromArgb(0xFF, 0xEA, 0xEF));
    private static readonly Font s_gaugeTagFont = new("Segoe UI", 6.5F, FontStyle.Bold);
    private static readonly Color s_gaugeTagColor = Color.FromArgb(0x88, 0x70, 0x7A);
    private static readonly Color s_gaugeBgArcColor = Color.FromArgb(0x1E, 0x10, 0x16);

    private static readonly Pen s_fpsBorderPen = new(Color.FromArgb(0x28, 0x14, 0x1C), 1);
    private static readonly Pen s_fpsGridPen = new(Color.FromArgb(0x24, 0x12, 0x19), 1) { DashStyle = DashStyle.Dot };
    private static readonly Pen s_fpsBaseLinePen = new(Color.FromArgb(0x45, 0x16, 0x24), 1f);
    private static readonly Pen s_fpsGlowPen = new(Color.FromArgb(55, 0xFF, 0x00, 0x3C), 4.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static readonly Pen s_fpsLinePen = new(Color.FromArgb(0xFF, 0x38, 0x64), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static readonly SolidBrush s_fpsTipGlowBrush = new(Color.FromArgb(90, 0xFF, 0x00, 0x3C));
    private static readonly SolidBrush s_fpsDotBrush = new(Color.FromArgb(0xFF, 0x38, 0x64));
    private static readonly Font s_fpsHintFont = new("Consolas", 8F, FontStyle.Bold);
    private static readonly Font s_fpsAxisFont = new("Consolas", 7.5F, FontStyle.Bold);
    private static readonly Dictionary<(int Argb, int StrokeKey), (Pen LitTick, Pen Bg, Pen Glow, Pen Fg)> s_gaugePenCache = [];
    private static readonly Pen s_hdrMarkPen = new(Color.FromArgb(0x66, 0x1E, 0x32), 1.3f);
    private static readonly Pen s_hdrRailPen = new(Color.FromArgb(0x32, 0x16, 0x20), 1.2f);
    private LinearGradientBrush _fpsAreaBrush, _hdrLaserBrush;
    private Rectangle _fpsAreaRect;
    private int _hdrLaserW = -1;

    /// <summary>
    /// Whether the Monitoring tab was on screen at the previous poll, so the
    /// power baseline can be reset when it comes back into view.
    /// </summary>
    private bool MonitorWasVisible;

    /// <summary>
    /// Tracks whether the form has completed initial load, to prevent
    /// OnResize from hiding the window during early layout passes.
    /// </summary>
    private bool _isFormLoaded;

    /// <summary>
    /// Latest discrete GPU die temperature from Level Zero / IGCL when active,
    /// used to avoid flickering or displaying 0°C from the EC when parked.
    /// </summary>
    private double? LastDiscreteGpuTempC;

    /// <summary>The always-on-top sensor readout, when enabled.</summary>
    private OverlayForm Overlay;

    /// <summary>Menu entries added under Options.</summary>
    private ToolStripMenuItem tsiOverlay, _tsiOverlayCornerMenu, _tsiAutoPowerSwitch, _tsiStartMinimized;

    private PowerLineStatus _lastPowerLine = SystemInformation.PowerStatus.PowerLineStatus;
    private bool _updatingTaskOption;
    private bool _hotkeyRegistered, _gamingHotkeyRegistered;

    private const int HotKeyOverlayId = 0x4F4C;
    private const int HotKeyGamingId = 0x474D;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    /// <summary>
    /// Per-GPU value labels and gauge panel, keyed by adapter LUID.
    /// </summary>
    private readonly Dictionary<string, (Label Load, BufferedPanel Gauge, Label Clock, Label Vram, Label Watts, Label Temp)> GpuLabels = [];

    /// <summary>
    /// The Monitoring tab page. The designer keeps it as a local inside
    /// InitializeComponent(), so it is resolved by name rather than by field.
    /// </summary>
    private TabPage TabMonitoring => tcMain.TabPages["tabECMon"];
    private TabPage TabFanControl => tcMain.TabPages["tabFC"];

    // --- Animated fan turbine widget (FAN MATRIX tab) ---
    private BufferedPanel _fanAnimPanel;
    private SegmentedLedBar _fanDutyLedBar;
    private Label _lblFanAnimRpm, _lblFanAnimMeta;
    private Timer _tmrFanAnim;
    private float _fanBladeAngle, _visualFanRpm;
    private Bitmap _fanShroudCache;
    private int _fanShroudCacheW, _fanShroudCacheH, _fanShroudCachePct = -1;

    private static readonly GraphicsPath s_fanRotorPath = BuildUnitRotorPath();
    private static readonly SolidBrush s_fanBladeFillBrush = new(Color.FromArgb(0x28, 0x18, 0x22));
    private static readonly SolidBrush s_fanBladeBoostBrush = new(Color.FromArgb(0x4A, 0x16, 0x26));
    private static readonly SolidBrush s_fanHubBrush = new(Color.FromArgb(0x16, 0x12, 0x1B));
    private static readonly SolidBrush s_fanHubCoreBrush = new(Color.FromArgb(0xFF, 0x00, 0x3C));
    private static readonly Pen s_fanShroudBgPen = new(Color.FromArgb(0x24, 0x13, 0x1C), 2.5f);
    private static readonly Pen s_fanInnerRingPen = new(Color.FromArgb(0x36, 0x18, 0x24), 1f);
    private static readonly Pen s_fanBladeEdgePen = new(Color.FromArgb(0xC8, 0x38, 0x64), 1.15f);
    private static readonly Pen s_fanBoostBladeEdgePen = new(Color.FromArgb(0xFF, 0x2E, 0x5B), 1.35f);
    private static readonly Pen s_fanBlurMedPen = new(Color.FromArgb(48, 0xFF, 0x2E, 0x5B), 2f) { DashStyle = DashStyle.Dash };
    private static readonly Pen s_fanBlurHighPen = new(Color.FromArgb(88, 0xFF, 0x2E, 0x5B), 2.4f) { DashStyle = DashStyle.Dash };
    private static readonly Pen s_fanArcGlowPen = new(Color.FromArgb(55, 0xFF, 0x00, 0x3C), 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    private static readonly Pen s_fanArcPen = new(Color.FromArgb(0xFF, 0x00, 0x3C), 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
    private static readonly Pen s_fanHubBorderPen = new(Color.FromArgb(0x70, 0x24, 0x3A), 1.4f);

    // --- Sci-fi Command Deck rail & native MS-16R7 blueprint ---
    private CommandRailControl _cmdRail;
    private ChassisBlueprintView _blueprintView;
    private Timer _tmrBlueprintAnim;
    private int _cpuPeakTempC;
    private bool _cachedMpoOff;
    private int _cachedRailHz;
    private DateTime _lastRailMetaPoll = DateTime.MinValue;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static void EnableDoubleBufferRecursive(Control root)
    {
        if (root == null) return;
        System.Reflection.PropertyInfo pi = typeof(Control).GetProperty(
            "DoubleBuffered",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (pi != null && root is TableLayoutPanel or FlowLayoutPanel or Panel or ListView)
        {
            try { pi.SetValue(root, true, null); } catch { }
        }
        foreach (Control c in root.Controls)
        {
            EnableDoubleBufferRecursive(c);
        }
    }

    // --- System Tuner tab state ---
    private TabPage _tabTune;
    private Label _lblGpuPinBadge, _lblGpuPinDetail, _lblTuneSummary;
    private DarkComboBox _cboTuneGroup;
    private DarkCheckBox _chkTuneWhatIf, _chkTuneSkipWifi;
    private Button _btnTuneVerify, _btnTuneApply, _btnTuneApplyItem;
    private Button _btnPinGlobal, _btnPinStrict, _btnPinLift, _btnPinRevert;
    private ListView _lvTuneItems;
    private ListViewItem _hoveredTuneRow;
    private bool _tuneBusy;

    // --- Optimized monitoring state ---
    private readonly object _sensorLock = new();
    private SensorSnapshot _lastSnapshot;
    private Task<SensorSnapshot> _readTask;
    private DateTime _lastSlowPoll = DateTime.MinValue;
    private volatile bool _isReading;

    // Cached previous values for diffing (avoid unnecessary UI updates)
    private string _prevCpuLoad = "", _prevCpuClock = "", _prevCpuPkgW = "", _prevCpuCoreW = "";
    private string _prevRamUsed = "", _prevRamPct = "", _prevBatPct = "", _prevBatState = "", _prevSysPower = "";
    private string _prevSensorTip = "";
    private string _prevCpuTemp = "";
    private readonly Dictionary<string, int> _gpuLoadPct = [];
    private readonly Dictionary<string, (string Load, string Clock, string Vram, string Watts, string Temp)> _prevGpuValues = [];

    // --- v3.0 Display, Hybrid CPU, Battery Health & Tray Quick-Menu state ---
    private DisplayPowerSettings _dispPowerSettings = new();
    private BatteryHealthSnapshot _batHealth;
    private DateTime _lastBatHealthUtc = DateTime.MinValue;
    private Action _refreshHwPowerUi;
    private ToolStripMenuItem _tmiTrayDgpu, _tmiTrayHz, _tmiTrayBattery, _tmiTrayOverlay;
    private Label _lblHwBatHealth;

    // --- v3.1 Gaming Mode, Background Calm, Auto-Game & Thermal Timeline ---
    private GamingSuiteSettings _gamingSettings = new();
    private readonly GamingModeSnapshot _gamingSnap = new();
    private readonly BackgroundCalmController _bgCalm = new();
    private readonly ThermalTimelineRecorder _thermalTimeline = new();
    private ToolStripMenuItem _tmiTrayGaming;
    private Button _btnGamingMode;
    private DateTime _lastGamingPollUtc = DateTime.MinValue;
    private string _autoMatchedGameExe;

    // --- v3.2 Dynamic Tray Icon, Mic, Brightness, NVMe & Update Checker ---
    private readonly DynamicTrayIconRenderer _trayIconRenderer = new();
    private NvmeHealthSnapshot _nvmeHealth;
    private DateTime _lastNvmeUtc = DateTime.MinValue;
    private ToolStripMenuItem _tmiTrayMic, _tmiTrayBrightness, _tmiTrayGameRules;
    #endregion
    #endregion

    /// <summary>Requested by --overlay / --minimized, applied once the form loads.</summary>
    private readonly bool StartOverlay, StartMinimized;

    #region System Tray
    private NotifyIcon notifyIcon;
    private ContextMenuStrip cmsTray;
    private ToolStripMenuItem tmiTrayProfiles;
    private ToolStripMenuItem tmiTrayFullBlast;
    private bool allowExplicitExit;
    private bool hasShownTrayBalloon;
    #endregion

    public MainForm() : this(false, false) { }

    public MainForm(bool startOverlay, bool startMinimized = false)
    {
        StartOverlay = startOverlay;
        StartMinimized = startMinimized;

        InitializeComponent();

        // dark "MSI Dragon" theme (black + red). Must run after
        // InitializeComponent(), since it restyles the controls it creates.
        Theme.Apply(this);
        // Apply modern MSI styling on top of base theme
        ModernTheme.ApplyModern(this);
        // ToolTip is a component, not a child control, so it needs theming
        // separately or it pops up as a white box on the dark form.
        Theme.Apply(ttMain);
        ttMain.AutoPopDelay = 12000;
        ttMain.InitialDelay = 250;
        ttMain.ReshowDelay = 100;

        // Apply modern tab styling first so per-tab padding below is preserved
        ModernTheme.StyleModernTabs(tcMain);
        _dispPowerSettings = DisplayPowerControls.LoadSettings();
        _gamingSettings = GamingSuiteControls.LoadSettings();
        _batHealth = DisplayPowerControls.QueryBatteryHealth();
        _lastBatHealthUtc = DateTime.UtcNow;

        // rebuild all tabs with unified Red & Black Cyberpunk HUD cards
        SetupModernFanTab();
        BuildMonitoringTab();
        SetupModernExtrasTab();
        SetupModernInfoTab();
        SetupModernTuneTab();
        UnifyProfileControls();
        AddOverlayMenuItem();
        SetupCyberHud();
        InstallNativeBlueprintAndAntiFlicker();

        // Set the window and taskbar icon directly from embedded red dragon icon
        Icon = LoadEmbeddedAppIcon();

        // set title text to include program version
        Text = $"MSI GF63 Tuner v{Utils.GetVerString()}";

        // set literally every tooltip
        tsiLoadConf.ToolTipText = Strings.GetString("ttLoadConf");
        tsiSaveConf.ToolTipText = Strings.GetString("ttSaveConf");
        tsiApply.ToolTipText = Strings.GetString("ttApply");
        tsiRevert.ToolTipText = Strings.GetString("ttRevert");
        tsiExit.ToolTipText = Strings.GetString("ttExit");
        tsiProfAdd.ToolTipText = Strings.GetString("ttProfAdd");
        tsiProfRen.ToolTipText = Strings.GetString("ttProfRen");
        tsiProfChangeDesc.ToolTipText = Strings.GetString("ttProfChangeDesc");
        tsiECtoConf.ToolTipText = Strings.GetString("ttECtoConf");
        tsiProfDel.ToolTipText = Strings.GetString("ttProfDel");
        //tsiECMon.ToolTipText = Strings.GetString("ttECMon");
        tsiLogDebug.ToolTipText = Strings.GetString("ttLogLevel");
        tsiLogInfo.ToolTipText = Strings.GetString("ttLogLevel");
        tsiLogWarn.ToolTipText = Strings.GetString("ttLogLevel");
        tsiLogError.ToolTipText = Strings.GetString("ttLogLevel");
        tsiLogFatal.ToolTipText = Strings.GetString("ttLogLevel");
        tsiLogNone.ToolTipText = Strings.GetString("ttLogLevel");
        tsiStopSvc.ToolTipText = Strings.GetString("ttStopSvc");
        tsiUninstall.ToolTipText = Strings.GetString("ttUninstall");
        tsiAbout.ToolTipText = Strings.GetString("ttAbout");
        tsiSource.ToolTipText = Strings.GetString("ttSource");
        ttMain.SetToolTip(btnProfAdd, Strings.GetString("ttProfAdd"));
        ttMain.SetToolTip(btnProfDel, Strings.GetString("ttProfDel"));
        ttMain.SetToolTip(btnApply, Strings.GetString("ttApply"));
        ttMain.SetToolTip(btnRevert, Strings.GetString("ttRevert"));

        tmrPoll = new()
        {
            Interval = 1000,
        };
        tmrPoll.Tick += new EventHandler(tmrPoll_Tick);

        // Slow poll timer for heavy sensors (Level Zero, IGCL, RAPL) - 2 second interval
        tmrSlowPoll = new()
        {
            Interval = 2000,
        };
        tmrSlowPoll.Tick += new EventHandler(tmrSlowPoll_Tick);

        // Smooth ~30 FPS turbine animation timer (active only when FAN MATRIX is visible)
        _tmrFanAnim = new()
        {
            Interval = 33,
        };
        _tmrFanAnim.Tick += FanAnimTimer_Tick;

        tmrStatusReset = new()
        {
            Interval = 5000,
        };
        tmrStatusReset.Tick += new EventHandler(tmrStatusReset_Tick);

        tmrSvcTimeout = new()
        {
            Interval = 10000,
        };
        tmrSvcTimeout.Tick += new EventHandler(tmrSvcTimeout_Tick);

        tsiFBExit.Checked = CommonConfig.GetDisableFBOnExit();

        switch (CommonConfig.GetLogLevel())
        {
            case LogLevel.None:
                tsiLogNone.Checked = true;
                break;
            case LogLevel.Fatal:
                tsiLogFatal.Checked = true;
                break;
            case LogLevel.Error:
                tsiLogError.Checked = true;
                break;
            case LogLevel.Warn:
                tsiLogWarn.Checked = true;
                break;
            case LogLevel.Info:
                tsiLogInfo.Checked = true;
                break;
            case LogLevel.Debug:
                tsiLogDebug.Checked = true;
                break;
        }

        if (!CommonConfig.GetAutoUpdateAsked() && File.Exists("./Updater.exe"))
        {
            if (Utils.ShowInfo(Strings.GetString("dlgAutoUpdate"),
                "Check for updates?", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                RunUpdater("--setautoupdate true");
            }
            CommonConfig.SetAutoUpdateAsked(true);
        }
        InitSystemTray();
        DisableAll();
    }

    #region Events
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        IPCClient.ServerMessage += new EventHandler<PipeMessageEventArgs<ServiceResponse, ServiceCommand>>(IPCMessage);
        IPCClient.Error += new EventHandler<PipeErrorEventArgs<ServiceResponse, ServiceCommand>>(IPCError);
        IPCClient.Start();

        ProgressDialog<bool> dlg = new()
        {
            Caption = "Connecting to MSI GF63 Tuner engine...",
            DoWork = () =>
            {
                if (!IPCClient.WaitForConnection(2000))
                {
                    Program.StartEmbeddedService();
                    return !IPCClient.WaitForConnection(4000);
                }
                return false;
            }
        };
        dlg.ShowDialog();

        if (dlg.Result)
        {
            throw new TimeoutException(Strings.GetString("exSvcTimeout"));
        }
        AppDomain.CurrentDomain.ProcessExit += new EventHandler(OnProcessExit);

        LoadConf(Paths.CurrentConfV2);

        ttMain.SetToolTip(tbKeyLight, Strings.GetString("ttNotSupported"));
        SendSvcMessage(new ServiceCommand(Command.GetKeyLightSupported));

        // honour the startup switches now the form is live
        if (StartOverlay) { tsiOverlay.Checked = true; }
        UpdatePolling();
        if (StartMinimized)
        {
            BeginInvoke(new Action(() =>
            {
                HideToTray();
            }));
        }

        switch (CommonConfig.GetECtoConfState())
        {
            case ECtoConfState.Fail:
                Utils.ShowError(Strings.GetString("dlgECtoConfErr", Paths.Logs));
                CommonConfig.SetECtoConfState(ECtoConfState.None);
                break;
            case ECtoConfState.Success:
                Utils.ShowInfo(Strings.GetString("dlgECtoConfSuccess"), "Success");
                CommonConfig.SetECtoConfState(ECtoConfState.None);
                break;
        }
        _isFormLoaded = true;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        TrimMemory();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Don't hide to tray during initial form load - wait until fully loaded
        if (!_isFormLoaded)
        {
            return;
        }
        if (WindowState == FormWindowState.Minimized)
        {
            HideToTray();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowExplicitExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        base.OnFormClosing(e);

        if (notifyIcon != null)
        {
            notifyIcon.Visible = false;
            notifyIcon.Dispose();
            notifyIcon = null;
        }

        // drop the overlay and stop background sensor monitors (including ETW)
        if (_hotkeyRegistered && IsHandleCreated)
        {
            _ = UnregisterHotKey(Handle, HotKeyOverlayId);
            _hotkeyRegistered = false;
        }
        if (_gamingHotkeyRegistered && IsHandleCreated)
        {
            _ = UnregisterHotKey(Handle, HotKeyGamingId);
            _gamingHotkeyRegistered = false;
        }
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        if (_netEventsHooked)
        {
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkStateChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkStateChanged;
            _netEventsHooked = false;
        }
        _tmrFanAnim?.Stop();
        _tmrFanAnim?.Dispose();
        _tmrBlueprintAnim?.Stop();
        _tmrBlueprintAnim?.Dispose();
        _fanShroudCache?.Dispose();
        _fanShroudCache = null;
        _fpsAreaBrush?.Dispose();
        _fpsAreaBrush = null;
        _hdrLaserBrush?.Dispose();
        _hdrLaserBrush = null;
        Overlay?.Close();
        Sensors?.Dispose();
        GamingSuiteControls.SetKeepAwake(false);
        _bgCalm.RestoreAll();
        _trayIconRenderer.Dispose();
        // Disable Full Blast if it was enabled while the program
        // was running and the user wants it disabled on exit:
        if (chkFullBlast.Checked && CommonConfig.GetDisableFBOnExit())
        {
            SendSvcMessage(new ServiceCommand(Command.SetFullBlast, 0));
        }
    }

    private void OnProcessExit(object sender, EventArgs e)
    {
        // Close the connection to the YAMDCC
        // Service before exiting the program:
        tmrPoll.Stop();
        tmrSlowPoll.Stop();
        _tmrFanAnim?.Stop();
        _tmrBlueprintAnim?.Stop();
        Sensors?.Dispose();
        IPCClient.Stop();
        Program.StopEmbeddedService();
    }

    private void IPCMessage(object sender, PipeMessageEventArgs<ServiceResponse, ServiceCommand> e)
    {
        tmrSvcTimeout.Stop();
        Invoke(() =>
        {
            object[] args = e.Message.Value;
            switch (e.Message.Response)
            {
                case Response.Nothing:
                {
                    UpdateStatus(StatusCode.ServiceResponseEmpty);
                    break;
                }
                case Response.Success:
                {
                    if (args.Length != 1 || args[0] is not int cmd)
                    {
                        break;
                    }
                    switch ((Command)cmd)
                    {
                        case Command.ApplyConf:
                            ToggleSvcCmds(true);
                            UpdateStatus(StatusCode.ConfApplied);
                            SendSvcMessage(new ServiceCommand(Command.GetKeyLightSupported));
                            break;
                        case Command.SetFullBlast:
                            ToggleSvcCmds(true);
                            UpdateStatus(StatusCode.FullBlastToggled);
                            break;
                    }
                    break;
                }
                case Response.Error:
                {
                    if (args.Length == 1 && args[0] is int cmd)
                    {
                        UpdateStatus(StatusCode.ServiceCommandFail, cmd);
                    }
                    break;
                }
                case Response.Temps:
                {
                    if (args.Length == 2 && args[0] is byte cpuTemp && args[1] is byte gpuTemp)
                    {
                        int shownGpuTemp = LastDiscreteGpuTempC.HasValue && (MonitorWasVisible || gpuTemp == 0)
                            ? (int)Math.Round(LastDiscreteGpuTempC.Value)
                            : gpuTemp;
                        lblTempC.Text = $"{cpuTemp}°C";
                        lblTempG.Text = $"{shownGpuTemp}°C";
                        _lastCpuTempC = cpuTemp;
                        _lastGpuTempC = shownGpuTemp;
                        string rpmStr = lblRPM1 != null && !string.IsNullOrEmpty(lblRPM1.Text) && lblRPM1.Text != "0 RPM"
                            ? $" • {lblRPM1.Text}"
                            : "";
                        if (lblHeaderCpu != null)
                        {
                            string hdrCpu = $"CPU {cpuTemp}°C{rpmStr}";
                            if (lblHeaderCpu.Text != hdrCpu) { lblHeaderCpu.Text = hdrCpu; lblHeaderCpu.Invalidate(); }
                        }
                        if (lblHeaderGpu != null)
                        {
                            string hdrGpu = $"GPU {shownGpuTemp}°C";
                            if (lblHeaderGpu.Text != hdrGpu) { lblHeaderGpu.Text = hdrGpu; lblHeaderGpu.Invalidate(); }
                        }
                        if (notifyIcon != null)
                        {
                            string tip = $"MSI GF63 Tuner: CPU {cpuTemp}°C | GPU {shownGpuTemp}°C";
                            if (tip.Length < 64) { notifyIcon.Text = tip; }
                            Color modeAccent = _gamingSnap.Active
                                ? Color.FromArgb(0xFF, 0x2E, 0x5B)
                                : cpuTemp >= 80
                                    ? Color.FromArgb(0xFF, 0x5A, 0x36)
                                    : cpuTemp >= 65
                                        ? Color.FromArgb(0xFF, 0xB0, 0x3A)
                                        : Color.FromArgb(0x2E, 0xE6, 0xA0);
                            Color dotColor = _gamingSnap.Active
                                ? Color.FromArgb(0xFF, 0x2E, 0x5B)
                                : (_dgpuPowerChain?.AllInD3 == true
                                    ? Color.FromArgb(0xE8, 0xEE, 0xF5)
                                    : Color.FromArgb(0xFF, 0x8A, 0x2A));
                            notifyIcon.Icon = _trayIconRenderer.GetOrRender(cpuTemp, modeAccent, dotColor);
                        }
                        if (_cmdRail != null)
                        {
                            if ((DateTime.UtcNow - _lastRailMetaPoll).TotalSeconds >= 5)
                            {
                                _lastRailMetaPoll = DateTime.UtcNow;
                                _cachedMpoOff = AudioDisplayControls.IsMpoDisabled();
                                _cachedRailHz = DisplayPowerControls.GetCurrentRefreshRateHz();
                            }
                            bool dgpuOn = _dgpuPowerChain != null && !_dgpuPowerChain.AllInD3;
                            string dgpuLbl = _dgpuPowerChain?.AllInD3 == true ? "D3 COLD" : "D0 ON";
                            string modeShort = _gamingSnap.Active
                                ? "GAME"
                                : (cboPerfMode?.SelectedItem?.ToString() ?? "BAL").ToUpperInvariant();
                            if (modeShort.Length > 7) modeShort = modeShort.Substring(0, 7);
                            _cmdRail.UpdateTelemetry(cpuTemp, shownGpuTemp, dgpuOn, dgpuLbl, _cachedRailHz, _cachedMpoOff, modeShort);
                        }
                        PushBlueprintState();
                    }
                    break;
                }
                case Response.FanSpeeds:
                {
                    if (args.Length == 2 && args[0] is byte cpuSpeed && args[1] is byte gpuSpeed)
                    {
                        _lastCpuFanTarget = cpuSpeed;
                        _lastGpuFanTarget = gpuSpeed;
                        UpdateEffectiveFanSpeedDisplay();
                    }
                    break;
                }
                case Response.FanRPMs:
                {
                    if (args.Length == 1 && args[0] is object[] rpmObj)
                    {
                        // https://stackoverflow.com/a/14080191
                        // converts the object array returned by the service
                        // to an int array, catching non-int values that other
                        // programs may send (if such a program even exists...)
                        int[] rpms = Array.ConvertAll(rpmObj,
                            (o) => int.TryParse(o.ToString(), out int val) ? val : -1);

                        Label[] rpmLabels =
                        [
                            lblRPM1,
                            lblRPM2,
                            lblRPM3,
                            lblRPM4,
                        ];

                        int rpmCount = Math.Min(rpms.Length, rpmLabels.Length);
                        for (int i = 0; i < rpmCount; i++)
                        {
                            rpmLabels[i].Text = $"{(rpms[i] > -1 ? rpms[i] : 0)} RPM";
                        }

                        // Clear any labels the service did not report so stale
                        // RPM values are not left on screen.
                        for (int i = rpmCount; i < rpmLabels.Length; i++)
                        {
                            rpmLabels[i].Text = "0 RPM";
                        }

                        if (rpms.Length > 0)
                        {
                            _hasFanRpm = true;
                            _lastFanRpm = rpms[0] > 0 ? rpms[0] : 0;
                            if (_lastFanRpm > _maxFanRpm)
                            {
                                _maxFanRpm = _lastFanRpm;
                            }
                            UpdateEffectiveFanSpeedDisplay();
                        }

                        if (rpms.Length > 0 && rpms[0] > 0 && lblHeaderCpu != null)
                        {
                            lblHeaderCpu.Text = $"CPU {lblTempC.Text} • {rpms[0]} RPM";
                            lblHeaderCpu.Invalidate();
                        }
                    }
                    break;
                }
                case Response.KeyLightSupported:
                {
                    if (args.Length == 1 && args[0] is bool supported)
                    {
                        if (supported)
                        {
                            ttMain.SetToolTip(tbKeyLight, Strings.GetString("ttKeyLight"));
                            tbKeyLight.Enabled = true;
                            lblKeyLightHigh.Enabled = true;
                            lblKeyLightLow.Enabled = true;
                            SendSvcMessage(new ServiceCommand(Command.GetKeyLightBright));
                        }
                        else
                        {
                            ttMain.SetToolTip(tbKeyLight, Strings.GetString("ttNotSupported"));
                            tbKeyLight.Enabled = false;
                            lblKeyLightHigh.Enabled = false;
                            lblKeyLightLow.Enabled = false;
                        }
                    }
                    break;
                }
                case Response.KeyLightBright:
                {
                    if (args.Length == 1 && args[0] is byte brightness)
                    {
                        // value received from service should be valid,
                        // but let's check anyway to avoid potential crashes
                        // from non-official YAMDCC services
                        if (brightness < 0 || brightness > 4)
                        {
                            break;
                        }

                        tbKeyLight.Value = brightness;
                        ttMain.SetToolTip(tbKeyLight, Strings.GetString("ttKeyLight"));
                    }
                    break;
                }
                case Response.KeySwapSupported:
                {
                    if (args.Length == 1 && args[0] is bool supported)
                    {
                        if (supported)
                        {
                            chkWinFnSwap.Checked = Config.KeySwapEnabled;
                            ttMain.SetToolTip(chkWinFnSwap, Strings.GetString("ttKeySwap"));
                            chkWinFnSwap.Enabled = true;
                        }
                    }
                    break;
                }
                case Response.FirmVer:
                {
                    // no idea how the EcInfo class became a nested
                    // object array, but this works so keeping it
                    if (args[0] is object[] obj && obj.Length == 2 &&
                        obj[0] is string ver && obj[1] is DateTime date)
                    {
                        Config.FirmVer = ver;
                        Config.FirmDate = date;
                        txtFirmVer.Text = Config.FirmVer;
                        txtFirmDate.Text = $"{Config.FirmDate:G}";
                    }
                    break;
                }
                case Response.ConfLoaded:
                {
                    LoadConf(Paths.CurrentConfV2);
                    if (Config?.CpuFan?.FanProfs != null && Config.CpuFan.ProfSel < Config.CpuFan.FanProfs.Count)
                    {
                        string pName = Config.CpuFan.FanProfs[Config.CpuFan.ProfSel].Name;
                        if (!Visible || WindowState == FormWindowState.Minimized || !Focused)
                        {
                            ProfileOsdToast.ShowToast(pName);
                        }
                    }
                    break;
                }
            }
        });
    }

    private void IPCError(object sender, PipeErrorEventArgs<ServiceResponse, ServiceCommand> e)
    {
        new CrashDialog(e.Exception).ShowDialog();
    }

    #region Tool strip menu items

    #region File
    private void tsiLoadConf_Click(object sender, EventArgs e)
    {
        OpenFileDialog ofd = new()
        {
            AddExtension = true,
            CheckFileExists = true,
            Filter = "MSI GF63 Tuner config files|*.xml",
            Title = "Load config",
        };

        if (ofd.ShowDialog() == DialogResult.OK)
        {
            if (LoadConf(ofd.FileName))
            {
                CommonConfig.SetLastConf(ofd.FileName);
            }
            else
            {
                Utils.ShowError(Strings.GetString("dlgLoadConfFail"));
            }
        }
    }

    private void tsiSaveConf_Click(object sender, EventArgs e)
    {
        SaveFileDialog sfd = new()
        {
            AddExtension = true,
            Filter = "MSI GF63 Tuner config files|*.xml",
            FileName = Config.Model.Replace(' ', '-'),
            Title = "Save config",
        };

        if (sfd.ShowDialog() == DialogResult.OK)
        {
            SyncGpuFanProfiles();
            Config.ChargeLim = (byte)(chkChgLim.Checked ? numChgLim.Value : 0);
            Config.Save(sfd.FileName);
            CommonConfig.SetLastConf(sfd.FileName);
        }
    }

    private void tsiExit_Click(object sender, EventArgs e)
    {
        allowExplicitExit = true;
        Close();
    }
    #endregion

    #region Options
    private void ProfRename(object sender, EventArgs e)
    {
        FanConf cfg = Config.CpuFan;
        FanProf curveCfg = cfg.FanProfs[cfg.ProfSel];

        TextInputDialog dlg = new(
            Strings.GetString("dlgProfRen"),
            "Change Profile Name", curveCfg.Name);
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            curveCfg.Name = dlg.Result;
            if (Config.GpuFan?.FanProfs != null && cfg.ProfSel < Config.GpuFan.FanProfs.Count)
            {
                Config.GpuFan.FanProfs[cfg.ProfSel].Name = dlg.Result;
            }
            cboProfSel.Items[cboProfSel.SelectedIndex] = dlg.Result;
        }
    }

    private void ProfChangeDesc(object sender, EventArgs e)
    {
        FanConf cfg = Config.CpuFan;
        FanProf curveCfg = cfg.FanProfs[cfg.ProfSel];

        TextInputDialog dlg = new(
            Strings.GetString("dlgProfChangeDesc"),
            "Change Profile Description", curveCfg.Desc, true);
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            curveCfg.Desc = dlg.Result;
            if (Config.GpuFan?.FanProfs != null && cfg.ProfSel < Config.GpuFan.FanProfs.Count)
            {
                Config.GpuFan.FanProfs[cfg.ProfSel].Desc = dlg.Result;
            }
            ttMain.SetToolTip(cboProfSel, Strings.GetString(
                "ttProfSel", dlg.Result));
        }
    }

    private void ECtoConf(object sender, EventArgs e)
    {
        if (Utils.ShowInfo(Strings.GetString("dlgECtoConfStart"),
            "Default fan profile from EC?", MessageBoxButtons.YesNo) == DialogResult.Yes)
        {
            Application.Exit();
            CommonConfig.SetECtoConfState(ECtoConfState.PendingReboot);
        }
    }

    private void tsiLogNone_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.None);
        tsiLogNone.Checked = true;
        tsiLogDebug.Checked = false;
        tsiLogInfo.Checked = false;
        tsiLogWarn.Checked = false;
        tsiLogError.Checked = false;
        tsiLogFatal.Checked = false;
    }

    private void tsiLogDebug_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.Debug);
        tsiLogNone.Checked = false;
        tsiLogDebug.Checked = true;
        tsiLogInfo.Checked = false;
        tsiLogWarn.Checked = false;
        tsiLogError.Checked = false;
        tsiLogFatal.Checked = false;
    }

    private void tsiLogInfo_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.Info);
        tsiLogNone.Checked = false;
        tsiLogDebug.Checked = false;
        tsiLogInfo.Checked = true;
        tsiLogWarn.Checked = false;
        tsiLogError.Checked = false;
        tsiLogFatal.Checked = false;
    }

    private void tsiLogWarn_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.Warn);
        tsiLogNone.Checked = false;
        tsiLogDebug.Checked = false;
        tsiLogInfo.Checked = false;
        tsiLogWarn.Checked = true;
        tsiLogError.Checked = false;
        tsiLogFatal.Checked = false;
    }

    private void tsiLogError_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.Error);
        tsiLogNone.Checked = false;
        tsiLogDebug.Checked = false;
        tsiLogInfo.Checked = false;
        tsiLogWarn.Checked = false;
        tsiLogError.Checked = true;
        tsiLogFatal.Checked = false;
    }

    private void tsiLogFatal_Click(object sender, EventArgs e)
    {
        CommonConfig.SetLogLevel(LogLevel.Fatal);
        tsiLogNone.Checked = false;
        tsiLogDebug.Checked = false;
        tsiLogInfo.Checked = false;
        tsiLogWarn.Checked = false;
        tsiLogError.Checked = false;
        tsiLogFatal.Checked = true;
    }

    private void tsiFBExit_Click(object sender, EventArgs e)
    {
        CommonConfig.SetDisableFBOnExit(((ToolStripMenuItem)sender).Checked);
    }

    private void tsiStopSvc_Click(object sender, EventArgs e)
    {
        if (Utils.ShowWarning(Strings.GetString("dlgSvcStop"),
            "Stop Service") == DialogResult.Yes)
        {
            tmrPoll.Stop();
            IPCClient.Stop();
            Hide();

            if (Program.EmbeddedService != null)
            {
                Program.StopEmbeddedService();
                Utils.ShowInfo(Strings.GetString("dlgSvcStopped"), "Success");
            }
            else if (Utils.ServiceExists("yamdccsvc"))
            {
                ProgressDialog<bool> dlg = new()
                {
                    Caption = Strings.GetString("dlgSvcStopping"),
                    DoWork = static () =>
                    {
                        if (!Utils.StopService("yamdccsvc"))
                        {
                            Utils.ShowError(Strings.GetString("dlgSvcStopErr"));
                            return false;
                        }
                        Utils.ShowInfo(Strings.GetString("dlgSvcStopped"), "Success");
                        return true;
                    }
                };
                dlg.ShowDialog();
            }

            allowExplicitExit = true;
            Close();
        }
    }

    private void tsiUninstall_Click(object sender, EventArgs e)
    {
        if (Utils.ShowWarning(Strings.GetString("dlgUninstall"),
            "Uninstall?") == DialogResult.Yes)
        {
            bool delData = Utils.ShowWarning(
                Strings.GetString("dlgSvcDelData", Paths.Data),
                "Delete configuration data?") == DialogResult.No;

            tmrPoll.Stop();
            IPCClient.Stop();
            Hide();

            if (Program.EmbeddedService != null)
            {
                Program.StopEmbeddedService();
            }

            ProgressDialog<bool> dlg = new()
            {
                Caption = Strings.GetString("dlgSvcUninstalling"),
                DoWork = () =>
                {
                    if (Utils.ServiceExists("yamdccsvc"))
                    {
                        if (!Utils.StopService("yamdccsvc"))
                        {
                            Utils.ShowError(Strings.GetString("dlgSvcStopErr"));
                            return false;
                        }
                        if (!Utils.UninstallService("yamdccsvc"))
                        {
                            Utils.ShowError(Strings.GetString("dlgUninstallErr"));
                            return false;
                        }
                    }

                    // Delete the auto-update scheduled task
                    try
                    {
                        Process.Start(Path.GetFullPath(@".\Updater.exe"), "--setautoupdate false");
                    }
                    catch (Win32Exception ex)
                    {
                        // catch the exception that occurs if the Updater is missing
                        // no need to show the "Updater not found" window during
                        // uninstall (it might not be installed in the first place)
                        if (ex.ErrorCode != -2147467259 || ex.NativeErrorCode != 2)
                        {
                            throw;
                        }
                    }

                    // Only delete service data if the
                    // service uninstalled successfully
                    if (delData)
                    {
                        Directory.Delete(Paths.Data, true);
                    }
                    Utils.ShowInfo(Strings.GetString("dlgSvcUninstalled"), "Success");
                    return true;
                }
            };
            dlg.ShowDialog();
            allowExplicitExit = true;
            Close();
        }
    }
    #endregion

    #region Help
    private void tsiAbout_Click(object sender, EventArgs e)
    {
        new VersionDialog().ShowDialog();
    }

    private void tsiSrc_Click(object sender, EventArgs e)
    {
        Process.Start(Paths.CodebergPage);
    }

    private void tsiCheckUpdate_Click(object sender, EventArgs e)
    {
        RunUpdater("--checkupdate");
    }
    #endregion

    #endregion

    private static Icon LoadEmbeddedAppIcon()
    {
        try
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            foreach (string res in asm.GetManifestResourceNames())
            {
                if (res.EndsWith("fan.ico", StringComparison.OrdinalIgnoreCase))
                {
                    using Stream s = asm.GetManifestResourceStream(res);
                    if (s != null)
                    {
                        return new Icon(s);
                    }
                }
            }
        }
        catch { }
        return Utils.GetEntryAssemblyIcon();
    }

    private void SetupCyberHud()
    {
        Color cyberVoid = Color.FromArgb(0x05, 0x05, 0x08);
        Color cyberCrimson = Color.FromArgb(0xFF, 0x00, 0x3C);
        Color cyberEmber = Color.FromArgb(0xFF, 0x4D, 0x2A);
        Color cyberPulse = Color.FromArgb(0xFF, 0x38, 0x64);

        if (pnlHeader != null)
        {
            pnlHeader.BackColor = Color.FromArgb(0x07, 0x06, 0x0A);
            pnlHeader.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 1. Top glowing crimson laser line
                if (pnlHeader.Width > 10)
                {
                    Rectangle topLaser = new(0, 0, pnlHeader.Width, 2);
                    if (_hdrLaserBrush == null || _hdrLaserW != pnlHeader.Width)
                    {
                        _hdrLaserBrush?.Dispose();
                        _hdrLaserW = pnlHeader.Width;
                        _hdrLaserBrush = new LinearGradientBrush(
                            topLaser,
                            cyberCrimson,
                            cyberEmber,
                            LinearGradientMode.Horizontal);
                    }
                    g.FillRectangle(_hdrLaserBrush, topLaser);
                }

                // 2. Angled tactical hazard ticks on left
                const int startX = 14;
                for (int i = 0; i < 4; i++)
                {
                    int x = startX + (i * 5);
                    g.DrawLine(s_hdrMarkPen, x, 38, x + 3, 44);
                }

                // 3. Bottom tech rail dividing header from tabs
                g.DrawLine(s_hdrRailPen, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
            };
        }

        if (lblHeaderSubtitle != null)
        {
            lblHeaderSubtitle.Text = "MS-16R7 // COMMAND DECK v4.0  ● ONLINE";
            lblHeaderSubtitle.ForeColor = cyberPulse;
        }

        void StyleHudPod(Label lbl, Color accentColor)
        {
            if (lbl == null) return;
            lbl.BackColor = Color.FromArgb(0x10, 0x0D, 0x14);
            lbl.ForeColor = Color.White;
            lbl.Font = new Font("Consolas", 8.5F, FontStyle.Bold);
            lbl.Padding = new Padding(10, 4, 10, 4);
            lbl.Paint += (s, e) =>
            {
                Label l = (Label)s;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new(0, 0, l.Width - 1, l.Height - 1);

                using (SolidBrush b = new(Color.FromArgb(0x10, 0x0D, 0x14)))
                {
                    g.FillRectangle(b, r);
                }

                using (Pen p = new(Color.FromArgb(0x32, 0x16, 0x20)))
                {
                    g.DrawRectangle(p, r);
                }

                // Sci-Fi HUD bracket corners [  ]
                using (Pen pBracket = new(accentColor, 1.8f))
                {
                    const int arm = 5;
                    g.DrawLine(pBracket, 0, 0, arm, 0);
                    g.DrawLine(pBracket, 0, 0, 0, arm);
                    g.DrawLine(pBracket, 0, r.Bottom, arm, r.Bottom);
                    g.DrawLine(pBracket, 0, r.Bottom, 0, r.Bottom - arm);
                    g.DrawLine(pBracket, r.Right, 0, r.Right - arm, 0);
                    g.DrawLine(pBracket, r.Right, 0, r.Right, arm);
                    g.DrawLine(pBracket, r.Right, r.Bottom, r.Right - arm, r.Bottom);
                    g.DrawLine(pBracket, r.Right, r.Bottom, r.Right, r.Bottom - arm);
                }

                TextRenderer.DrawText(
                    g, l.Text, l.Font, r,
                    Color.FromArgb(0xF4, 0xF6, 0xFA),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
        }

        StyleHudPod(lblHeaderCpu, cyberCrimson);
        StyleHudPod(lblHeaderGpu, cyberEmber);
        StyleHudPod(lblHeaderProf, cyberPulse);

        float uiScale = CurrentAutoScaleDimensions.Height / 96f;
        if (uiScale <= 0f) { uiScale = 1f; }
        if (tblMain != null)
        {
            tblMain.BackColor = cyberVoid;
            if (tblMain.RowStyles.Count > 3)
            {
                tblMain.RowStyles[3].Height = 0F;
            }
        }
        if (lblStatus != null)
        {
            lblStatus.Text = string.Empty;
            if (lblStatus.Parent != null)
            {
                lblStatus.Parent.Visible = false;
            }
        }
        if (btnApply?.Parent is FlowLayoutPanel flwActions)
        {
            flwActions.WrapContents = false;
            flwActions.AutoSize = true;
            flwActions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }
        if (btnApply != null)
        {
            btnApply.Text = "⚡ COMMIT";
            btnApply.AutoSize = false;
            btnApply.Size = new Size((int)Math.Round(124 * uiScale), (int)Math.Round(28 * uiScale));
            btnApply.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnApply.FlatStyle = FlatStyle.Flat;
            btnApply.BackColor = cyberCrimson;
            btnApply.ForeColor = Color.White;
            btnApply.FlatAppearance.BorderSize = 1;
            btnApply.FlatAppearance.BorderColor = cyberPulse;
            btnApply.FlatAppearance.MouseOverBackColor = ModernTheme.MsiRedGlow;
            btnApply.FlatAppearance.MouseDownBackColor = ModernTheme.MsiRedPressed;
        }
        if (btnRevert != null)
        {
            btnRevert.Text = "↺ REVERT";
            btnRevert.AutoSize = false;
            btnRevert.Size = new Size((int)Math.Round(90 * uiScale), (int)Math.Round(28 * uiScale));
            btnRevert.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            btnRevert.FlatStyle = FlatStyle.Flat;
            btnRevert.BackColor = Color.FromArgb(0x14, 0x10, 0x18);
            btnRevert.ForeColor = ModernTheme.TextPrimary;
            btnRevert.FlatAppearance.BorderSize = 1;
            btnRevert.FlatAppearance.BorderColor = ModernTheme.BorderDefault;
            btnRevert.FlatAppearance.MouseOverBackColor = Theme.SurfaceHover;
            btnRevert.FlatAppearance.MouseDownBackColor = ModernTheme.MsiRedPressed;
        }
        if (chkFullBlast != null)
        {
            chkFullBlast.AutoSize = true;
            chkFullBlast.Text = "COOLER BOOST";
            chkFullBlast.Font = new Font("Consolas", 8.2F, FontStyle.Bold);
            ttMain.SetToolTip(chkFullBlast, "Override EC fan curve and lock cooling turbine to 100% max RPM.");
        }

        // Populate footer slot 0 with a subtle sci-fi status rail since Cooler Boost now lives beside the RPM turbine
        if (btnApply?.Parent?.Parent is TableLayoutPanel tblFooter)
        {
            Label footerRail = new()
            {
                Text = "// MS-16R7  •  EC LINK: ONLINE  •  CTRL+ALT+G: GAMING MODE",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = new Font("Consolas", 7.8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0x78, 0x64, 0x70),
                Margin = new Padding((int)Math.Round(14 * uiScale), 0, 0, 0),
            };
            tblFooter.Controls.Add(footerRail, 0, 0);
        }

        // Replace native top tab bar with the sci-fi left Command Rail
        if (tblMain != null && tcMain != null && _cmdRail == null)
        {
            int S(int px) => (int)Math.Round(px * uiScale);

            tcMain.Appearance = TabAppearance.FlatButtons;
            tcMain.ItemSize = new Size(0, 1);
            tcMain.SizeMode = TabSizeMode.Fixed;
            tcMain.Padding = new Point(0, 0);
            tcMain.Margin = new Padding(0);

            _cmdRail = new CommandRailControl
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            _cmdRail.SetScale(uiScale);

            List<CommandRailControl.NavItem> nav = [];
            if (TabMonitoring != null)
                nav.Add(new("01", "TELEMETRY", "CHASSIS • iGPU • dGPU", TabMonitoring, Color.FromArgb(0xFF, 0x00, 0x3C)));
            if (TabFanControl != null)
                nav.Add(new("02", "THERMAL", "CURVE • TURBINE", TabFanControl, Color.FromArgb(0xFF, 0x1E, 0x56)));
            if (tcMain.TabPages["tabExtra"] is TabPage tpExtra)
                nav.Add(new("03", "HARDWARE", "POWER • DISPLAY", tpExtra, Color.FromArgb(0xFF, 0x00, 0x3C)));
            if (_tabTune != null)
                nav.Add(new("04", "TUNER", "dGPU • [1]–[31]", _tabTune, Color.FromArgb(0xFF, 0x1E, 0x56)));
            if (tabInfo != null)
                nav.Add(new("05", "SYSTEM", "SPEC • UPDATES", tabInfo, Color.FromArgb(0xFF, 0x00, 0x3C)));

            _cmdRail.SetItems(nav);
            _cmdRail.SelectPage(tcMain.SelectedTab);
            _cmdRail.ItemSelected += (s, item) =>
            {
                if (item?.TargetPage != null && tcMain.SelectedTab != item.TargetPage)
                {
                    // Atomic WM_SETREDRAW lock eliminates WinForms tab-switch tearing & flashes
                    _ = SendMessage(tcMain.Handle, 0x0B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
                    try
                    {
                        tcMain.SelectedTab = item.TargetPage;
                    }
                    finally
                    {
                        _ = SendMessage(tcMain.Handle, 0x0B /* WM_SETREDRAW */, (IntPtr)1, IntPtr.Zero);
                        tcMain.Invalidate(true);
                        tcMain.Update();
                    }
                }
            };
            tcMain.SelectedIndexChanged += (s, e) => _cmdRail?.SelectPage(tcMain.SelectedTab);

            TableLayoutPanel deckShell = new()
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = cyberVoid,
            };
            deckShell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(194)));
            deckShell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            deckShell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            tblMain.SuspendLayout();
            tblMain.Controls.Remove(tcMain);
            deckShell.Controls.Add(_cmdRail, 0, 0);
            deckShell.Controls.Add(tcMain, 1, 0);
            tblMain.Controls.Add(deckShell, 0, 1);
            tblMain.ResumeLayout(true);

            // Seed initial rail telemetry immediately
            _cachedMpoOff = AudioDisplayControls.IsMpoDisabled();
            _cachedRailHz = DisplayPowerControls.GetCurrentRefreshRateHz();
            _lastRailMetaPoll = DateTime.UtcNow;
            _cmdRail.UpdateTelemetry(
                _lastCpuTempC,
                _lastGpuTempC,
                _dgpuPowerChain != null && !_dgpuPowerChain.AllInD3,
                _dgpuPowerChain?.AllInD3 == true ? "D3 COLD" : "D0 ON",
                _cachedRailHz,
                _cachedMpoOff,
                _gamingSnap.Active ? "GAME" : "BAL");
        }
    }

    private void UnifyProfileControls()
    {
        if (cboProfPerfMode != null) cboProfPerfMode.Visible = false;
        if (cboProfSel != null)
        {
            float scale = CurrentAutoScaleDimensions.Height / 96f;
            if (scale <= 0f) { scale = 1f; }
            cboProfSel.Width = (int)(240 * scale);
            cboProfSel.DropDownWidth = (int)(270 * scale);
        }
    }

    private void RefreshFanProf()
    {
        FanConf cfg = Config.CpuFan;

        cboProfSel.Items.Clear();
        foreach (FanProf curve in cfg.FanProfs)
        {
            cboProfSel.Items.Add(curve.Name);
        }

        if (numFanSpds is null)
        {
            float scale = CurrentAutoScaleDimensions.Height / 96;

            tblCurve.SuspendLayout();
            tblCurve.Controls.Clear();
            numUpTs = new NumericUpDown[6];
            numDownTs = new NumericUpDown[6];
            numFanSpds = new NumericUpDown[7];
            tbFanSpds = new DarkTrackBar[7];

            tblCurve.ColumnStyles.Clear();
            tblCurve.ColumnCount = numFanSpds.Length + 1;

            tblCurve.RowCount = 5;
            tblCurve.RowStyles.Clear();
            tblCurve.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(26 * scale)));
            tblCurve.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(30 * scale)));
            tblCurve.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tblCurve.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(30 * scale)));
            tblCurve.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(30 * scale)));

            // labels on left side
            tblCurve.ColumnStyles.Add(new ColumnStyle());
            tblCurve.Controls.Add(FanCurveLabel("[STAGE]", scale, 0, ContentAlignment.MiddleCenter, Theme.TextMuted), 0, 0);
            tblCurve.Controls.Add(FanCurveLabel("⚡ Speed (%)", scale, 0, ContentAlignment.MiddleRight, ModernTheme.MsiRed), 0, 1);
            tblCurve.Controls.Add(FanCurveLabel("▲ Up (°C)", scale, (numFanSpds.Length + 1) * 2, ContentAlignment.MiddleRight, ModernTheme.CyberEmber), 0, 3);
            tblCurve.Controls.Add(FanCurveLabel("▼ Down (°C)", scale, (numFanSpds.Length + 1) * 3, ContentAlignment.MiddleRight, ModernTheme.TextSecondary), 0, 4);

            for (int i = 0; i < numFanSpds.Length; i++)
            {
                tblCurve.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / numFanSpds.Length));

                // Row 0: Point header card
                string ptName = i == numFanSpds.Length - 1 ? $"[P{i + 1} MAX]" : $"[NODE {i + 1}]";
                Color ptColor = i == numFanSpds.Length - 1 ? ModernTheme.MsiRed : ModernTheme.TextPrimary;
                tblCurve.Controls.Add(FanCurveLabel(ptName, scale, 0, ContentAlignment.MiddleCenter, ptColor), i + 1, 0);

                // Row 1: Speed NUD
                numFanSpds[i] = FanCurveNUD(i, scale, i + 1);
                ttMain.SetToolTip(numFanSpds[i], Strings.GetString("ttFanSpd"));
                numFanSpds[i].ValueChanged += new EventHandler(FanSpdChange);
                tblCurve.Controls.Add(numFanSpds[i], i + 1, 1);

                // Row 2: Precision Slider
                tbFanSpds[i] = new DarkTrackBar()
                {
                    Dock = DockStyle.Fill,
                    LargeChange = 10,
                    Margin = new Padding((int)(12 * scale), 0, (int)(12 * scale), 0),
                    Orientation = Orientation.Vertical,
                    TabIndex = i + numFanSpds.Length + 2,
                    TabStop = false,
                    Tag = i,
                    TickFrequency = 5,
                    TickStyle = TickStyle.Both,
                };
                ttMain.SetToolTip(tbFanSpds[i], Strings.GetString("ttFanSpd"));
                tbFanSpds[i].ValueChanged += new EventHandler(FanSpdChange);
                tblCurve.Controls.Add(tbFanSpds[i], i + 1, 2);

                // Row 3: Up temp
                if (i != 0)
                {
                    numUpTs[i - 1] = FanCurveNUD(i - 1, scale, i + (numFanSpds.Length * 2) + 3);
                    ttMain.SetToolTip(numUpTs[i - 1], Strings.GetString("ttUpT"));
                    numUpTs[i - 1].ValueChanged += new EventHandler(UpTChange);
                    tblCurve.Controls.Add(numUpTs[i - 1], i + 1, 3);
                }
                else
                {
                    tblCurve.Controls.Add(FanCurveLabel("Default", scale, i + (numFanSpds.Length * 2) + 3, ContentAlignment.MiddleCenter, Theme.TextMuted), i + 1, 3);
                }

                // Row 4: Down temp
                if (i != numFanSpds.Length - 1)
                {
                    numDownTs[i] = FanCurveNUD(i, scale, i + (numFanSpds.Length * 3) + 4);
                    ttMain.SetToolTip(numDownTs[i], Strings.GetString("ttDownT"));
                    numDownTs[i].ValueChanged += new EventHandler(DownTChange);
                    tblCurve.Controls.Add(numDownTs[i], i + 1, 4);
                }
                else
                {
                    tblCurve.Controls.Add(FanCurveLabel("Max", scale, i + (numFanSpds.Length * 3) + 4, ContentAlignment.MiddleCenter, Theme.Accent), i + 1, 4);
                }
            }
            tblCurve.ResumeLayout(true);
        }

        for (int i = 0; i < numFanSpds.Length; i++)
        {
            numFanSpds[i].Maximum = tbFanSpds[i].Maximum = 150;
        }

        cboProfSel.Enabled = true;
        cboProfSel.SelectedIndex = cfg.ProfSel;

        tmrPoll.Stop();
        UpdatePolling();
    }

    private void ProfSelChanged(object sender, EventArgs e)
    {
        FanConf cfg = Config.CpuFan;
        FanProf curveCfg = cfg.FanProfs[cboProfSel.SelectedIndex];

        Config.CpuFan.ProfSel = cboProfSel.SelectedIndex;
        if (Config.GpuFan?.FanProfs != null && cboProfSel.SelectedIndex < Config.GpuFan.FanProfs.Count)
        {
            Config.GpuFan.ProfSel = cboProfSel.SelectedIndex;
        }

        ttMain.SetToolTip(cboProfSel, Strings.GetString(
            "ttProfSel", cfg.FanProfs[cfg.ProfSel].Desc));

        if (lblHeaderProf != null && cboProfSel.SelectedIndex >= 0 && cboProfSel.SelectedIndex < cfg.FanProfs.Count)
        {
            lblHeaderProf.Text = $"PROFILE: {cfg.FanProfs[cboProfSel.SelectedIndex].Name.ToUpperInvariant()}";
            lblHeaderProf.Invalidate();
        }

        if (Config?.CpuFan?.FanProfs != null &&
            cboProfSel.SelectedIndex >= 0 &&
            cboProfSel.SelectedIndex < Config.CpuFan.FanProfs.Count)
        {
            string selectedName = Config.CpuFan.FanProfs[cboProfSel.SelectedIndex].Name;
            if (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online &&
                !IsBatteryProfileName(selectedName))
            {
                CommonConfig.SetLastAcProfile(selectedName);
            }
        }

        if (!Visible || WindowState == FormWindowState.Minimized || !Focused)
        {
            ProfileOsdToast.ShowToast(curveCfg.Name);
        }

        int targetPerfIdx = (int)Config.CpuFan.FanProfs[cfg.ProfSel].PerfMode + 1;
        if (targetPerfIdx >= 0 && targetPerfIdx < cboProfPerfMode.Items.Count)
        {
            cboProfPerfMode.SelectedIndex = targetPerfIdx;
        }
        cboProfPerfMode.Enabled = true;

        if (curveCfg.PerfMode != PerfMode.Default)
        {
            Config.PerfMode = curveCfg.PerfMode;
            int modeIdx = (int)curveCfg.PerfMode;
            if (modeIdx >= 0 && modeIdx < cboPerfMode.Items.Count)
            {
                cboPerfMode.SelectedIndex = modeIdx;
            }
        }

        bool enable = true;
        for (int i = 0; i < numFanSpds.Length; i++)
        {
            // Fan profile
            Threshold t = curveCfg.Thresholds[i];
            numFanSpds[i].Value = tbFanSpds[i].Value = t.Speed;
            numFanSpds[i].Enabled = enable;
            tbFanSpds[i].Enabled = enable;

            // Temp thresholds
            if (i < numUpTs.Length)
            {
                t = curveCfg.Thresholds[i + 1];
                numUpTs[i].Value = t.Tup;
                numDownTs[i].Value = t.Tdown;
                numUpTs[i].Enabled = enable;
                numDownTs[i].Enabled = enable;
            }
        }
        btnProfDel.Enabled = cfg.FanProfs.Count > 1;
        tsiProfDel.Enabled = cfg.FanProfs.Count > 1;
    }

    private void ProfPerfModeChanged(object sender, EventArgs e)
    {
        int perfIdx = cboProfPerfMode.SelectedIndex;
        if (perfIdx >= 0 && cboProfSel.SelectedIndex >= 0 && cboProfSel.SelectedIndex < Config.CpuFan.FanProfs.Count)
        {
            PerfMode mode = (PerfMode)(perfIdx - 1);
            Config.CpuFan.FanProfs[cboProfSel.SelectedIndex].PerfMode = mode;
            if (Config.GpuFan?.FanProfs != null && cboProfSel.SelectedIndex < Config.GpuFan.FanProfs.Count)
            {
                Config.GpuFan.FanProfs[cboProfSel.SelectedIndex].PerfMode = mode;
            }
            if (mode != PerfMode.Default)
            {
                Config.PerfMode = mode;
                int modeIdx = (int)mode;
                if (modeIdx >= 0 && modeIdx < cboPerfMode.Items.Count)
                {
                    cboPerfMode.SelectedIndex = modeIdx;
                }
            }
        }

        /*if (i > 0)
        {
            ttMain.SetToolTip(cboProfPerfMode,
                Strings.GetString("ttProfPerfMode", pModeCfg.PerfModes[i - 1].Desc));
        }
        else    // use default performance mode description
        {
            ttMain.SetToolTip(cboProfPerfMode,
                Strings.GetString("ttProfPerfMode", pModeCfg.PerfModes[pModeCfg.ModeSel].Desc));
        }*/
    }

    private void ProfAdd(object sender, EventArgs e)
    {
        FanConf cfg = Config.CpuFan;

        TextInputDialog dlg = new(
            Strings.GetString("dlgProfAdd"), "New Profile",
            $"Copy of {cfg.FanProfs[cfg.ProfSel].Name}");

        if (dlg.ShowDialog() == DialogResult.OK)
        {
            CloneFanProf(Config.CpuFan, dlg.Result);
            if (Config.GpuFan != null)
            {
                CloneFanProf(Config.GpuFan, dlg.Result);
            }

            // Add the new fan profile to the UI's profile list and select it:
            cboProfSel.Items.Add(dlg.Result);
            cboProfSel.SelectedIndex = cfg.ProfSel;
        }
    }

    private static void CloneFanProf(FanConf cfg, string newName)
    {
        // Create a copy of the currently selected fan profile
        // and add it to the config's list:
        FanProf oldCurveCfg = cfg.FanProfs[cfg.ProfSel];
        cfg.FanProfs.Add(oldCurveCfg.Copy());
        cfg.ProfSel = cfg.FanProfs.Count - 1;

        // Name it according to what the user specified
        cfg.FanProfs[cfg.ProfSel].Name = newName;
        cfg.FanProfs[cfg.ProfSel].Desc = $"(Copy of {oldCurveCfg.Name})\n{oldCurveCfg.Desc}";
    }

    private void btnProfAdd_KeyPress(object sender, KeyPressEventArgs e)
    {
        // hidden crash test
        switch (e.KeyChar)
        {
            case 'e':
                Debug++;
                if (Debug == 5)
                {
                    Debug = 0;
                    throw new InvalidOperationException(
                        "You pressed 'E' too many times (crash test triggered).");
                }
                break;
            default:
                Debug = 0;
                break;
        }
    }

    private void ProfDel(object sender, EventArgs e)
    {
        FanConf cfg = Config.CpuFan;
        int profIdx = cfg.ProfSel;
        FanProf curveCfg = cfg.FanProfs[profIdx];

        if (curveCfg.Name != "Default" && Utils.ShowWarning(
            Strings.GetString("dlgProfDel", curveCfg.Name),
            $"Delete fan profile?") == DialogResult.Yes)
        {
            // Remove each equivalent fan profile from the config's list
            Config.CpuFan.FanProfs.RemoveAt(profIdx);
            Config.CpuFan.ProfSel = Math.Max(0, Config.CpuFan.ProfSel - 1);
            if (Config.GpuFan?.FanProfs != null && profIdx < Config.GpuFan.FanProfs.Count)
            {
                Config.GpuFan.FanProfs.RemoveAt(profIdx);
                Config.GpuFan.ProfSel = Math.Max(0, Config.GpuFan.ProfSel - 1);
            }

            // Remove from the list client-side, and select a different fan profile
            cboProfSel.Items.RemoveAt(cboProfSel.SelectedIndex);
            cboProfSel.SelectedIndex = Config.CpuFan.ProfSel;
        }
    }

    private void FanSpdChange(object sender, EventArgs e)
    {
        Control c = (Control)sender;
        int i = (int)c.Tag;

        if (c is NumericUpDown)
        {
            tbFanSpds[i].Value = (int)numFanSpds[i].Value;
        }
        else if (c is DarkTrackBar)
        {
            numFanSpds[i].Value = tbFanSpds[i].Value;
        }

        if (cboProfSel.SelectedIndex != -1)
        {
            byte spd = (byte)tbFanSpds[i].Value;
            Config.CpuFan.FanProfs[cboProfSel.SelectedIndex]
                .Thresholds[i].Speed = spd;
            if (Config.GpuFan?.FanProfs != null && cboProfSel.SelectedIndex < Config.GpuFan.FanProfs.Count)
            {
                Config.GpuFan.FanProfs[cboProfSel.SelectedIndex]
                    .Thresholds[i].Speed = spd;
            }
        }
    }

    private void UpTChange(object sender, EventArgs e)
    {
        NumericUpDown nud = (NumericUpDown)sender;
        int i = (int)nud.Tag;

        Threshold threshold = Config.CpuFan
            .FanProfs[cboProfSel.SelectedIndex].Thresholds[i + 1];

        // Update associated down threshold slider
        numDownTs[i].Value += nud.Value - threshold.Tup;

        byte val = (byte)numUpTs[i].Value;
        threshold.Tup = val;
        if (Config.GpuFan?.FanProfs != null && cboProfSel.SelectedIndex < Config.GpuFan.FanProfs.Count)
        {
            Config.GpuFan.FanProfs[cboProfSel.SelectedIndex].Thresholds[i + 1].Tup = val;
        }
    }

    private void DownTChange(object sender, EventArgs e)
    {
        NumericUpDown nud = (NumericUpDown)sender;
        int i = (int)nud.Tag;

        byte val = (byte)numDownTs[i].Value;
        Config.CpuFan.FanProfs[cboProfSel.SelectedIndex].Thresholds[i + 1]
            .Tdown = val;
        if (Config.GpuFan?.FanProfs != null && cboProfSel.SelectedIndex < Config.GpuFan.FanProfs.Count)
        {
            Config.GpuFan.FanProfs[cboProfSel.SelectedIndex].Thresholds[i + 1].Tdown = val;
        }
    }

    private void ChgLimToggle(object sender, EventArgs e)
    {
        numChgLim.Enabled = chkChgLim.Checked;
    }

    private void PerfModeChange(object sender, EventArgs e)
    {
        int i = cboPerfMode.SelectedIndex;
        Config.PerfMode = (PerfMode)i;
        //ttMain.SetToolTip(cboPerfMode, Strings.GetString("ttPerfMode", Config.PerfModeConf.PerfModes[i].Desc));

        cboProfPerfMode.Items[0] = $"Default ({Config.PerfMode})";
    }

    private void WinFnSwapToggle(object sender, EventArgs e)
    {
        Config.KeySwapEnabled = chkWinFnSwap.Checked;
    }

    private void KeyLightChange(object sender, EventArgs e)
    {
        SendSvcMessage(new ServiceCommand(Command.SetKeyLightBright, (byte)tbKeyLight.Value));
    }

    private void FanModeChange(object sender, EventArgs e)
    {
        int i = cboFanMode.SelectedIndex;
        Config.FanMode = (FanMode)i;
        //ttMain.SetToolTip(cboFanMode, Strings.GetString("ttFanMode", Config.FanMode));
    }

    private void txtAuthor_Validating(object sender, CancelEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(txtAuthor.Text))
        {
            MessageBox.Show("Author must not be empty", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            txtAuthor.Text = Config.Author;
        }
        else
        {
            Config.Author = txtAuthor.Text.Trim();
        }
    }

    private void btnGetModel_Click(object sender, EventArgs e)
    {
        string pcManufacturer = Utils.GetPCManufacturer(),
            pcModel = Utils.GetPCModel();

        if (!string.IsNullOrEmpty(pcManufacturer))
        {
            txtManufacturer.Text = pcManufacturer;
            Config.Manufacturer = pcManufacturer;
        }
        if (!string.IsNullOrEmpty(pcModel))
        {
            txtModel.Text = pcModel;
            Config.Model = pcModel;
        }

        SendSvcMessage(new ServiceCommand(Command.GetFirmVer));
    }

    private void FullBlastToggle(object sender, EventArgs e)
    {
        ToggleSvcCmds(false);
        SendSvcMessage(new ServiceCommand(Command.SetFullBlast, chkFullBlast.Checked ? 1 : 0));
        if (_fanBoostLabel != null)
        {
            _fanBoostLabel.Text = chkFullBlast.Checked ? "BOOST" : "AUTO";
            _fanBoostLabel.ForeColor = chkFullBlast.Checked ? ModernTheme.FanRed : ModernTheme.TextSecondary;
        }
        UpdateEffectiveFanSpeedDisplay();
        if (!Visible || WindowState == FormWindowState.Minimized || !Focused)
        {
            ProfileOsdToast.ShowToast(chkFullBlast.Checked ? "COOLER BOOST: ACTIVE" : "COOLER BOOST: DISABLED");
        }
    }

    private void UpdateEffectiveFanSpeedDisplay()
    {
        int effective = _hasFanRpm
            ? (int)Math.Round(Math.Min(100.0, _lastFanRpm * 100.0 / _maxFanRpm))
            : (chkFullBlast.Checked ? 100 : Math.Max(_lastCpuFanTarget, _lastGpuFanTarget));

        lblFanSpdC.Text = $"{effective}%";
        lblFanSpdG.Text = $"{_lastGpuFanTarget}%";

        if (_fanSpeedPct != effective)
        {
            _fanSpeedPct = effective;
            _fanGaugePanel?.Invalidate();
        }

        if (_lblFanAnimRpm != null)
        {
            string rpmText = _hasFanRpm ? $"{_lastFanRpm} RPM" : "0 RPM";
            if (_lblFanAnimRpm.Text != rpmText) _lblFanAnimRpm.Text = rpmText;
        }
        if (_lblFanAnimMeta != null)
        {
            string mode = chkFullBlast.Checked ? "BOOST" : "AUTO";
            string metaText = $"{effective}% • {mode}";
            if (_lblFanAnimMeta.Text != metaText) _lblFanAnimMeta.Text = metaText;
            if (_fanDutyLedBar != null) _fanDutyLedBar.Value = Math.Max(0f, Math.Min(1f, _fanSpeedPct / 100f));
            _lblFanAnimMeta.ForeColor = chkFullBlast.Checked ? ModernTheme.MsiRed : ModernTheme.TextMuted;
        }

        string tip = _hasFanRpm
            ? $"RPM-based: {effective}% ({_lastFanRpm} / {_maxFanRpm} RPM) • EC targets: CPU {_lastCpuFanTarget}%, GPU {_lastGpuFanTarget}%"
            : $"EC target: {effective}% (CPU {_lastCpuFanTarget}%, GPU {_lastGpuFanTarget}%)";
        if (_prevFanTip != tip)
        {
            _prevFanTip = tip;
            ttMain.SetToolTip(lblFanSpdC, tip);
        }

        UpdateFanAnimationTimer();
    }

    private void RevertConf(object sender, EventArgs e)
    {
        if (Utils.ShowWarning(Strings.GetString("dlgRevert"),
            "Revert?") == DialogResult.Yes)
        {
            try
            {
                Config = YamdccCfg.Load(CommonConfig.GetLastConf());
                LoadConf(Config);
                ApplyConf(sender, e);
            }
            catch (Exception ex)
            {
                if (ex is FileNotFoundException)
                {
                    Utils.ShowError(Strings.GetString("dlgOldConfMissing"));
                }
                else if (ex is InvalidConfigException or InvalidOperationException)
                {
                    Utils.ShowError(Strings.GetString("dlgOldConfInvalid"));
                }
                else
                {
                    throw;
                }
            }
        }
    }

    private void SyncGpuFanProfiles()
    {
        if (Config?.CpuFan?.FanProfs == null) return;
        if (Config.GpuFan == null)
        {
            Config.GpuFan = new FanConf();
        }

        Config.GpuFan.ProfSel = Config.CpuFan.ProfSel;
        Config.GpuFan.FanProfs = new List<FanProf>();
        foreach (FanProf p in Config.CpuFan.FanProfs)
        {
            FanProf clone = new()
            {
                Name = p.Name,
                Desc = p.Desc,
                PerfMode = p.PerfMode,
                Thresholds = new List<Threshold>()
            };
            foreach (Threshold t in p.Thresholds)
            {
                clone.Thresholds.Add(new Threshold { Tup = t.Tup, Tdown = t.Tdown, Speed = t.Speed });
            }
            Config.GpuFan.FanProfs.Add(clone);
        }
    }

    private void ApplyConf(object sender, EventArgs e)
    {
        ToggleSvcCmds(false);

        // Ensure GPU hardware thermal table mirrors CPU profile for unified single-fan cooling
        SyncGpuFanProfiles();

        // Save the updated config
        Config.ChargeLim = (byte)(chkChgLim.Checked ? numChgLim.Value : 0);
        Config.Save(Paths.CurrentConfV2);

        // Tell the service to reload and apply the updated config
        SendSvcMessage(new ServiceCommand(Command.ApplyConf));
    }

    private void tmrPoll_Tick(object sender, EventArgs e)
    {
        // Fast poll (1s): EC temps, fan speeds, fan RPMs - lightweight IPC
        PollEC();

        // Harvest completed background snapshot promptly, then schedule next read (~2s cadence)
        UpdateSensorsFromBackground();
        TriggerBackgroundSensorRead();
        bool overlayUp = Overlay is not null && !Overlay.IsDisposed && Overlay.Visible;
        if (tcMain.SelectedTab == TabMonitoring || overlayUp)
        {
            UpdateNetworkTelemetryUi();
        }
    }

    private void tmrSlowPoll_Tick(object sender, EventArgs e)
    {
        // Slow poll (2s): Harvest and kick off next background sensor snapshot
        UpdateSensorsFromBackground();
        TriggerBackgroundSensorRead();
        if (tcMain.SelectedTab == TabMonitoring)
        {
            UpdateDgpuPowerChainFast();
            if ((DateTime.UtcNow - _lastDevRefreshUtc).TotalSeconds >= 10)
            {
                RefreshDeviceControlsAsync();
            }
        }
        if ((DateTime.UtcNow - _lastNvmeUtc).TotalSeconds >= 60)
        {
            _lastNvmeUtc = DateTime.UtcNow;
            _ = Task.Run(() =>
            {
                NvmeHealthSnapshot snap = NvmeHealthReader.Query();
                if (!IsDisposed) _nvmeHealth = snap;
            });
        }
        if ((DateTime.UtcNow - _lastGamingPollUtc).TotalSeconds >= 2)
        {
            _lastGamingPollUtc = DateTime.UtcNow;
            double totalW = _lastSnapshot?.BatteryWatts ?? 0.0;
            _thermalTimeline.Add(_lastCpuTempC, _lastGpuTempC, totalW, _lastFanRpm);

            if (_gamingSettings.AutoGameRuleEnabled)
            {
                string runningExe = GamingSuiteControls.DetectRunningGameExe(_gamingSettings.GameExes);
                if (!string.IsNullOrEmpty(runningExe) && _autoMatchedGameExe is null && !_gamingSnap.Active)
                {
                    _autoMatchedGameExe = runningExe;
                    ToggleGamingMode(true, $"AUTO-GAME: {runningExe}");
                }
                else if (string.IsNullOrEmpty(runningExe) && _autoMatchedGameExe is not null)
                {
                    _autoMatchedGameExe = null;
                    if (_gamingSnap.Active)
                    {
                        ToggleGamingMode(false, "GAME CLOSED • RESTORED");
                    }
                }
            }

            _bgCalm.Tick(_gamingSnap.Active && _gamingSettings.BackgroundCalmEnabled, _autoMatchedGameExe);
        }
    }

    private void TriggerBackgroundSensorRead(bool force = false)
    {
        bool tabVisible = tcMain.SelectedTab == TabMonitoring;
        bool overlayUp = Overlay is not null && !Overlay.IsDisposed && Overlay.Visible;
        if (Sensors is null || (!tabVisible && !overlayUp))
        {
            return;
        }

        lock (_sensorLock)
        {
            if (_isReading || (_readTask != null && !_readTask.IsCompleted))
            {
                return;
            }
            if (!force && (DateTime.UtcNow - _lastSlowPoll).TotalMilliseconds < 1800)
            {
                return;
            }

            _isReading = true;
            _lastSlowPoll = DateTime.UtcNow;
            _readTask = Task.Run(() => Sensors?.Read());
        }
    }

    private void tmrStatusReset_Tick(object sender, EventArgs e)
    {
        UpdateStatus(StatusCode.None);
        tmrStatusReset.Stop();
    }

    private void tmrSvcTimeout_Tick(object sender, EventArgs e)
    {
        UpdateStatus(StatusCode.ServiceTimeout);
        tmrSvcTimeout.Stop();
    }

    #endregion  // Events

    #region Private methods
    private bool LoadConf(string confPath)
    {
        UpdateStatus(StatusCode.ConfLoading);

        try
        {
            Config = YamdccCfg.Load(confPath);
            LoadConf(Config);
            return true;
        }
        catch (Exception ex)
        {
            if (ex is InvalidConfigException or InvalidOperationException or FileNotFoundException)
            {
                UpdateStatus(StatusCode.NoConfig);
                return false;
            }
            else
            {
                throw;
            }
        }
    }

    private void LoadConf(YamdccCfg cfg)
    {
        DisableAll();

        tsiSaveConf.Enabled = true;

        txtAuthor.Text = cfg.Author;
        txtManufacturer.Text = cfg.Manufacturer;
        txtModel.Text = cfg.Model;
        txtFirmVer.Text = cfg.FirmVer;
        txtFirmDate.Text = $"{cfg.FirmDate:G}";

        txtAuthor.Enabled = true;
        btnGetModel.Enabled = true;

        ttMain.SetToolTip(chkFullBlast, Strings.GetString("ttFullBlast"));
        chkFullBlast.Enabled = true;

        ttMain.SetToolTip(numChgLim, Strings.GetString("ttChgLim"));
        ttMain.SetToolTip(numChgLim, Strings.GetString("ttChgLim"));
        chkChgLim.Enabled = true;
        if (Config.ChargeLim == 0)
        {
            chkChgLim.Checked = false;
            numChgLim.Enabled = false;
            numChgLim.Value = 80;
        }
        else
        {
            chkChgLim.Checked = true;
            numChgLim.Enabled = true;
            numChgLim.Value = Config.ChargeLim;
        }

        cboPerfMode.Items.Clear();
        cboProfPerfMode.Items.Clear();

        cboProfPerfMode.Items.Add($"Default ({Config.PerfMode})");
        foreach (PerfMode pMode in Enum.GetValues(typeof(PerfMode)))
        {
            if (pMode != PerfMode.Default)
            {
                cboPerfMode.Items.Add(pMode);
                cboProfPerfMode.Items.Add(pMode);
            }
        }

        int currPerf = (int)Config.PerfMode;
        if (currPerf >= 0 && currPerf < cboPerfMode.Items.Count)
        {
            cboPerfMode.SelectedIndex = currPerf;
        }
        cboPerfMode.Enabled = true;

        cboFanMode.Items.Clear();
        foreach (FanMode fMode in Enum.GetValues(typeof(FanMode)))
        {
            cboFanMode.Items.Add(fMode);
        }

        cboFanMode.SelectedIndex = (int)Config.FanMode;
        cboFanMode.Enabled = false;

        IPCClient.PushMessage(new ServiceCommand(Command.GetKeySwapSupported));
        ttMain.SetToolTip(chkWinFnSwap, Strings.GetString("ttNotSupported"));
        chkWinFnSwap.Checked = false;
        chkWinFnSwap.Enabled = false;

        RefreshFanProf();

        if (lblHeaderProf != null && Config?.CpuFan?.FanProfs != null && Config.CpuFan.ProfSel < Config.CpuFan.FanProfs.Count)
        {
            lblHeaderProf.Text = $"PROFILE: {Config.CpuFan.FanProfs[Config.CpuFan.ProfSel].Name.ToUpperInvariant()}";
            lblHeaderProf.Invalidate();
        }

        btnProfAdd.Enabled = true;
        tsiProfAdd.Enabled = true;
        tsiProfEdit.Enabled = true;
        tsiECtoConf.Enabled = true;

        UpdateStatus(StatusCode.None);
        ToggleSvcCmds(true);
    }

    private void PollEC()
    {
        // Fast poll (1s): EC temps, fan speeds, fan RPMs - lightweight IPC
        SendSvcMessage(new ServiceCommand(Command.GetTemps));
        SendSvcMessage(new ServiceCommand(Command.GetFanSpeeds));
        SendSvcMessage(new ServiceCommand(Command.GetFanRPMs));
        // Note: Heavy sensor reading is now done in background via tmrSlowPoll_Tick
    }

    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    private static Label CreateMetricValueLabel(string initialText, Color color, Font font = null)
    {
        return new Label
        {
            Text = initialText,
            Dock = DockStyle.Fill,
            Font = font ?? new Font("Consolas", 9F, FontStyle.Bold),
            ForeColor = color,
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
    }

    private static void StyleExistingMetricLabel(Label label, Color color)
    {
        label.AutoSize = false;
        label.Dock = DockStyle.Fill;
        label.Font = new Font("Consolas", 9F, FontStyle.Bold);
        label.ForeColor = color;
        label.BackColor = Color.Transparent;
        label.TextAlign = ContentAlignment.MiddleRight;
        label.AutoEllipsis = true;
        label.Margin = new Padding(0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Seamless Win11 DWM matte-obsidian caption bar (#08090C) — keeps native Snap Layouts & Aero resize
        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref useDark, sizeof(int));
            int capCol = 0x000C0908; // BGR for #08090C
            _ = DwmSetWindowAttribute(Handle, 35 /* DWMWA_CAPTION_COLOR */, ref capCol, sizeof(int));
            int borderCol = 0x00242020;
            _ = DwmSetWindowAttribute(Handle, 34 /* DWMWA_BORDER_COLOR */, ref borderCol, sizeof(int));
        }
        catch { }
        if (!_hotkeyRegistered)
        {
            _hotkeyRegistered = RegisterHotKey(
                Handle,
                HotKeyOverlayId,
                ModControl | ModAlt | ModNoRepeat,
                (uint)Keys.O);
        }
        if (!_gamingHotkeyRegistered)
        {
            _gamingHotkeyRegistered = RegisterHotKey(
                Handle,
                HotKeyGamingId,
                ModControl | ModAlt | ModNoRepeat,
                (uint)Keys.G);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            int hkId = m.WParam.ToInt32();
            if (hkId == HotKeyOverlayId && tsiOverlay != null)
            {
                tsiOverlay.Checked = !tsiOverlay.Checked;
                return;
            }
            if (hkId == HotKeyGamingId)
            {
                ToggleGamingMode(!_gamingSnap.Active);
                return;
            }
        }
        base.WndProc(ref m);
    }

    /// <summary>
    /// Adds the overlay, corner, AC/Battery auto-switch, and logon-minimized
    /// entries to the Options menu.
    /// </summary>
    private void AddOverlayMenuItem()
    {
        tsiOverlay = new ToolStripMenuItem("Show &overlay\tCtrl+Alt+O")
        {
            CheckOnClick = true,
            ToolTipText = "Toggle the live cyberpunk sensor overlay (Ctrl+Alt+O global hotkey). " +
                "Works over the desktop and windowed or borderless games.",
        };
        tsiOverlay.CheckedChanged += ToggleOverlay;

        OverlayCorner savedCorner = CommonConfig.GetOverlayCorner();
        _tsiOverlayCornerMenu = new ToolStripMenuItem("Overlay &position")
        {
            ToolTipText = "Choose which screen corner anchors the overlay.",
        };
        (string Label, OverlayCorner Corner)[] corners =
        [
            ("Top-Left", OverlayCorner.TopLeft),
            ("Top-Right", OverlayCorner.TopRight),
            ("Bottom-Left", OverlayCorner.BottomLeft),
            ("Bottom-Right", OverlayCorner.BottomRight),
        ];
        foreach (var (label, corner) in corners)
        {
            ToolStripMenuItem item = new(label)
            {
                Tag = corner,
                Checked = savedCorner == corner,
            };
            item.Click += OnOverlayCornerSelected;
            _tsiOverlayCornerMenu.DropDownItems.Add(item);
        }

        _tsiAutoPowerSwitch = new ToolStripMenuItem("Auto-switch profile (AC / Battery)")
        {
            CheckOnClick = true,
            Checked = CommonConfig.GetAutoSwitchProfile(),
            ToolTipText = "Automatically switch to Super Battery / Silent when unplugged, " +
                "and restore your active AC profile when plugged back in.",
        };
        _tsiAutoPowerSwitch.CheckedChanged += OnAutoPowerSwitchChanged;

        _tsiStartMinimized = new ToolStripMenuItem("Start minimized to tray at logon")
        {
            CheckOnClick = true,
            ToolTipText = "Update the Windows logon scheduled task (\\MSI GF63 Tuner) " +
                "to launch minimized in the system tray (--minimized).",
        };
        RefreshStartMinimizedMenuState();
        _tsiStartMinimized.CheckedChanged += OnStartMinimizedChanged;

        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        if (tsiOptions?.DropDownItems is not null)
        {
            tsiOptions.DropDownItems.Insert(0, tsiOverlay);
            tsiOptions.DropDownItems.Insert(1, _tsiOverlayCornerMenu);
            tsiOptions.DropDownItems.Insert(2, _tsiAutoPowerSwitch);
            tsiOptions.DropDownItems.Insert(3, _tsiStartMinimized);
            tsiOptions.DropDownItems.Insert(4, new ToolStripSeparator());
        }
    }

    private void OnOverlayCornerSelected(object sender, EventArgs e)
    {
        if (sender is not ToolStripMenuItem clicked || clicked.Tag is not OverlayCorner corner)
        {
            return;
        }
        foreach (ToolStripItem child in _tsiOverlayCornerMenu.DropDownItems)
        {
            if (child is ToolStripMenuItem mi)
            {
                mi.Checked = ReferenceEquals(mi, clicked);
            }
        }
        CommonConfig.SetOverlayCorner(corner);
        if (Overlay is not null && !Overlay.IsDisposed)
        {
            Overlay.SetCorner(corner);
        }
    }

    private void OnAutoPowerSwitchChanged(object sender, EventArgs e)
    {
        bool enabled = _tsiAutoPowerSwitch.Checked;
        CommonConfig.SetAutoSwitchProfile(enabled);
        _lastPowerLine = SystemInformation.PowerStatus.PowerLineStatus;
        if (enabled)
        {
            ApplyAutoPowerProfile(_lastPowerLine);
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange || IsDisposed)
        {
            return;
        }
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(HandlePowerLineTransition)); }
            catch { }
            return;
        }
        HandlePowerLineTransition();
    }

    private void HandlePowerLineTransition()
    {
        PowerLineStatus line = SystemInformation.PowerStatus.PowerLineStatus;
        if (line == _lastPowerLine)
        {
            return;
        }
        _lastPowerLine = line;
        if (_dispPowerSettings is { AutoHzOnPower: true })
        {
            int targetHz = line == PowerLineStatus.Offline
                ? _dispPowerSettings.DcRefreshHz
                : _dispPowerSettings.AcRefreshHz;
            DeviceToggleResult hzRes = DisplayPowerControls.SetRefreshRateHz(targetHz);
            if (hzRes.Success && Overlay is not null && !Overlay.IsDisposed)
            {
                Overlay.SetCorner(CommonConfig.GetOverlayCorner());
            }
        }
        _refreshHwPowerUi?.Invoke();
        if (_tsiAutoPowerSwitch is not null && _tsiAutoPowerSwitch.Checked)
        {
            ApplyAutoPowerProfile(line);
        }
    }

    private void ApplyAutoPowerProfile(PowerLineStatus line)
    {
        if (Config?.CpuFan?.FanProfs == null || Config.CpuFan.FanProfs.Count == 0 || cboProfSel.Items.Count == 0)
        {
            return;
        }

        int curIdx = cboProfSel.SelectedIndex;
        string curName = curIdx >= 0 && curIdx < Config.CpuFan.FanProfs.Count
            ? Config.CpuFan.FanProfs[curIdx].Name
            : null;

        int targetIdx = -1;
        string suffix;
        if (line == PowerLineStatus.Offline)
        {
            if (!string.IsNullOrEmpty(curName) && !IsBatteryProfileName(curName))
            {
                CommonConfig.SetLastAcProfile(curName);
            }
            targetIdx = FindProfileIndex("Super Battery");
            if (targetIdx < 0) { targetIdx = FindProfileIndex("Silent"); }
            suffix = "Battery";
        }
        else if (line == PowerLineStatus.Online)
        {
            string savedAc = CommonConfig.GetLastAcProfile();
            if (!string.IsNullOrEmpty(savedAc))
            {
                targetIdx = FindProfileIndex(savedAc);
            }
            if (targetIdx < 0) { targetIdx = FindProfileIndex("Balanced"); }
            if (targetIdx < 0) { targetIdx = FindProfileIndex("Performance"); }
            suffix = "AC";
        }
        else
        {
            return;
        }

        if (targetIdx >= 0 && targetIdx != curIdx && targetIdx < cboProfSel.Items.Count)
        {
            cboProfSel.SelectedIndex = targetIdx;
            ApplyConf(this, EventArgs.Empty);
            string targetName = Config.CpuFan.FanProfs[targetIdx].Name;
            ProfileOsdToast.ShowToast($"{targetName} ({suffix})");
        }
    }

    private int FindProfileIndex(string name)
    {
        if (string.IsNullOrEmpty(name) || Config?.CpuFan?.FanProfs == null)
        {
            return -1;
        }
        for (int i = 0; i < Config.CpuFan.FanProfs.Count; i++)
        {
            if (string.Equals(Config.CpuFan.FanProfs[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private static bool IsBatteryProfileName(string name) =>
        string.Equals(name, "Super Battery", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "Silent", StringComparison.OrdinalIgnoreCase);

    private void RefreshStartMinimizedMenuState()
    {
        _updatingTaskOption = true;
        try
        {
            if (TryGetLogonTaskMinimized(out bool isMin))
            {
                _tsiStartMinimized.Enabled = true;
                _tsiStartMinimized.Checked = isMin;
            }
            else
            {
                _tsiStartMinimized.Enabled = false;
                _tsiStartMinimized.Checked = false;
                _tsiStartMinimized.ToolTipText = "Scheduled task '\\MSI GF63 Tuner' not found.";
            }
        }
        finally
        {
            _updatingTaskOption = false;
        }
    }

    private void OnStartMinimizedChanged(object sender, EventArgs e)
    {
        if (_updatingTaskOption)
        {
            return;
        }
        bool wantMinimized = _tsiStartMinimized.Checked;
        if (!TrySetLogonTaskMinimized(wantMinimized, out string error))
        {
            _updatingTaskOption = true;
            _tsiStartMinimized.Checked = !wantMinimized;
            _updatingTaskOption = false;
            Utils.ShowError($"Unable to update logon task '\\MSI GF63 Tuner': {error}");
        }
    }

    private static bool TryGetLogonTaskMinimized(out bool isMinimized)
    {
        isMinimized = false;
        try
        {
            if (!TryOpenLogonTask(out object folder, out object def, out object action, out string args))
            {
                return false;
            }
            isMinimized = ContainsArgToken(args, "--minimized");
            ReleaseCom(action, def, folder);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static object ComInvoke(object target, string name, BindingFlags flags, params object[] args) =>
        target.GetType().InvokeMember(name, flags, null, target, args, CultureInfo.InvariantCulture);

    private static bool TrySetLogonTaskMinimized(bool minimized, out string error)
    {
        error = null;
        try
        {
            if (!TryOpenLogonTask(out object folder, out object def, out object action, out string args))
            {
                error = "Scheduled task not found.";
                return false;
            }

            string updated = SetArgToken(args, "--minimized", minimized);
            _ = ComInvoke(action, "Arguments", BindingFlags.SetProperty, updated);

            object principal = ComInvoke(def, "Principal", BindingFlags.GetProperty);
            int logonType = Convert.ToInt32(
                ComInvoke(principal, "LogonType", BindingFlags.GetProperty),
                CultureInfo.InvariantCulture);

            _ = ComInvoke(
                folder,
                "RegisterTaskDefinition",
                BindingFlags.InvokeMethod,
                "MSI GF63 Tuner", def, 6 /* TASK_CREATE_OR_UPDATE */, null, null, logonType);

            ReleaseCom(principal, action, def, folder);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.InnerException?.Message ?? ex.Message;
            return false;
        }
    }

    private static bool TryOpenLogonTask(out object folder, out object def, out object action, out string args)
    {
        folder = null;
        def = null;
        action = null;
        args = string.Empty;

        Type tsType = Type.GetTypeFromProgID("Schedule.Service");
        if (tsType == null)
        {
            return false;
        }

        object svc = Activator.CreateInstance(tsType);
        object task = null;
        object actions = null;
        try
        {
            _ = ComInvoke(svc, "Connect", BindingFlags.InvokeMethod);
            folder = ComInvoke(svc, "GetFolder", BindingFlags.InvokeMethod, @"\");
            task = ComInvoke(folder, "GetTask", BindingFlags.InvokeMethod, "MSI GF63 Tuner");
            def = ComInvoke(task, "Definition", BindingFlags.GetProperty);
            actions = ComInvoke(def, "Actions", BindingFlags.GetProperty);
            action = ComInvoke(actions, "Item", BindingFlags.GetProperty, 1);
            args = ComInvoke(action, "Arguments", BindingFlags.GetProperty) as string ?? string.Empty;
            return true;
        }
        catch
        {
            ReleaseCom(action, actions, def, task, folder);
            folder = null;
            def = null;
            action = null;
            return false;
        }
        finally
        {
            ReleaseCom(actions, task, svc);
        }
    }

    private static bool ContainsArgToken(string args, string token)
    {
        if (string.IsNullOrWhiteSpace(args))
        {
            return false;
        }
        foreach (string part in args.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(part, token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static string SetArgToken(string args, string token, bool present)
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(args))
        {
            foreach (string part in args.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (!string.Equals(part, token, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(part);
                }
            }
        }
        if (present)
        {
            parts.Add(token);
        }
        return string.Join(" ", parts);
    }

    private static void ReleaseCom(params object[] objects)
    {
        foreach (object o in objects)
        {
            if (o != null && Marshal.IsComObject(o))
            {
                _ = Marshal.FinalReleaseComObject(o);
            }
        }
    }

    private void ToggleOverlay(object sender, EventArgs e)
    {
        if (tsiOverlay.Checked)
        {
            Overlay ??= new OverlayForm(CommonConfig.GetOverlayCorner());
            Overlay.ApplyCornerPosition();
            Overlay.Show();
        }
        else
        {
            Overlay?.Hide();
        }
        UpdatePolling();
    }

    /// <summary>
    /// Pulls the number off the front of a formatted label such as "43%" or
    /// "2515 RPM", for reuse in the overlay.
    /// </summary>
    private static int ParseLeadingInt(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        int end = 0;
        while (end < text.Length && char.IsDigit(text[end]))
        {
            end++;
        }
        return end == 0 ? 0 : int.Parse(text.Substring(0, end), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Updates the Monitoring tab and Overlay from the completed
    /// background sensor read. Uses diffing to avoid unnecessary UI updates.
    /// </summary>
    private void UpdateSensorsFromBackground()
    {
        bool tabVisible = tcMain.SelectedTab == TabMonitoring;
        bool overlayUp = Overlay is not null && !Overlay.IsDisposed && Overlay.Visible;

        if (Sensors is null || (!tabVisible && !overlayUp))
        {
            MonitorWasVisible = false;
            LastDiscreteGpuTempC = null;
            return;
        }

        SensorSnapshot s;
        try
        {
            lock (_sensorLock)
            {
                if (_readTask == null || !_readTask.IsCompleted)
                {
                    return;
                }
                s = _readTask.Result;
                _readTask = null;
                _isReading = false;
            }
        }
        catch
        {
            lock (_sensorLock)
            {
                _readTask = null;
                _isReading = false;
            }
            return;
        }

        if (s is null)
        {
            return;
        }

        // EC temperature fallbacks when Level Zero / IGCL cannot supply one
        if (!s.CpuTempC.HasValue)
        {
            int ecTemp = ParseLeadingInt(lblTempC.Text);
            if (ecTemp > 0)
            {
                s.CpuTempC = ecTemp;
            }
        }

        foreach (GpuReading gpu in s.Gpus)
        {
            if (gpu.Discrete)
            {
                if (gpu.TempC.HasValue)
                {
                    LastDiscreteGpuTempC = gpu.TempC.Value;
                    if (lblHeaderGpu != null)
                    {
                        lblHeaderGpu.Text = $"GPU {gpu.TempC.Value:F0}°C";
                        lblHeaderGpu.Invalidate();
                    }
                }
                else
                {
                    int ecGpu = ParseLeadingInt(lblTempG.Text);
                    if (ecGpu > 0)
                    {
                        gpu.TempC = ecGpu;
                    }
                }
            }
        }

        if (overlayUp)
        {
            int fanPct = ParseLeadingInt(lblFanSpdC.Text);
            int fanRpm = ParseLeadingInt(lblRPM1.Text);
            Overlay.FanPercent = fanPct;
            Overlay.FanRpm = fanRpm;
            Overlay.NetRxText = _prevNetRx;
            Overlay.NetTxText = _prevNetTx;
            Overlay.NetPingText = _lastPingMs >= 0 ? $"{_lastPingMs} ms" : "";
            Overlay.Update(s);
        }

        if (!tabVisible)
        {
            return;
        }

        MonitorWasVisible = true;
        // Skip hidden legacy WinForms gauge/tooltip/label repaints when native blueprint covers TabMonitoring
        bool blueprintCovering = _blueprintView is not null && !_blueprintView.IsDisposed && _blueprintView.Visible;

        // --- CPU metrics ---
        int cpuPct = (int)Math.Round(Math.Max(0, Math.Min(100, s.CpuLoadPercent)));
        if (!blueprintCovering) UpdateLabelIfChanged(lblCpuLoad, ref _prevCpuLoad, $"{cpuPct}%");
        if (_cpuLoadPct != cpuPct)
        {
            _cpuLoadPct = cpuPct;
            if (!blueprintCovering) _cpuGaugePanel?.Invalidate();
        }
        UpdateLabelIfChanged(lblCpuClock, ref _prevCpuClock, s.CpuMHz > 0 ? $"{s.CpuMHz:F0} MHz" : "--");
        UpdateLabelIfChanged(lblCpuPkgW, ref _prevCpuPkgW, FormatWatts(s.CpuPackageWatts));
        if (!blueprintCovering) UpdateLabelIfChanged(lblCpuCoreW, ref _prevCpuCoreW, FormatWatts(s.CpuCoresWatts));

        // Memory (usage % gauge + GB + battery)
        int ramPct = s.RamTotalMB > 0
            ? (int)Math.Round(Math.Max(0, Math.Min(100, s.RamUsedMB * 100.0 / s.RamTotalMB)))
            : 0;
        if (!blueprintCovering)
        {
            UpdateLabelIfChanged(_ramLoadLabel, ref _prevRamPct, s.RamTotalMB > 0 ? $"{ramPct}%" : "--");
            if (_ramLoadPct != ramPct)
            {
                _ramLoadPct = ramPct;
                _ramGaugePanel?.Invalidate();
            }
            UpdateLabelIfChanged(lblRamUsed, ref _prevRamUsed,
                s.RamTotalMB > 0 ? $"{s.RamUsedMB / 1024:F1} / {s.RamTotalMB / 1024:F1} GB" : "--");
        }
        else
        {
            _ramLoadPct = ramPct;
        }

        // Battery charge % gauge + draw + power state
        PowerStatus ps = SystemInformation.PowerStatus;
        bool hasBat = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 &&
            ps.BatteryLifePercent is >= 0f and <= 1f;
        int batPct = hasBat ? (int)Math.Round(ps.BatteryLifePercent * 100f) : 0;
        if (!blueprintCovering)
        {
            UpdateLabelIfChanged(_batLoadLabel, ref _prevBatPct, hasBat ? $"{batPct}%" : "--");
            if (_batLoadPct != batPct)
            {
                _batLoadPct = batPct;
                _batGaugePanel?.Invalidate();
            }
        }
        else
        {
            _batLoadPct = batPct;
        }
        if ((DateTime.UtcNow - _lastBatHealthUtc).TotalSeconds >= 60)
        {
            _lastBatHealthUtc = DateTime.UtcNow;
            _batHealth = DisplayPowerControls.QueryBatteryHealth();
            if (_lblHwBatHealth is not null && !_lblHwBatHealth.IsDisposed)
            {
                _lblHwBatHealth.Text = FormatBatteryHealthBadge(_batHealth);
            }
        }
        if (!blueprintCovering)
        {
            string eta = DisplayPowerControls.FormatRuntimeEta(ps, s.BatteryWatts, _batHealth);
            string batState = !hasBat ? "NO BATT"
                : (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 ? "CHARGING"
                : ps.PowerLineStatus == PowerLineStatus.Online ? "AC ONLINE"
                : !string.IsNullOrEmpty(eta) ? $"ON BATT • {eta}" : "ON BATT";
            UpdateLabelIfChanged(_batStateLabel, ref _prevBatState, batState);
            if (_batHealth is { Valid: true } && _batStateLabel is not null)
            {
                string hTip = FormatBatteryHealthBadge(_batHealth);
                if (!string.IsNullOrEmpty(eta)) hTip += $"\nEst. runtime: {eta}";
                ttMain.SetToolTip(_batStateLabel, hTip);
            }
            UpdateLabelIfChanged(lblSysPower, ref _prevSysPower,
                s.BatteryWatts.HasValue ? $"{s.BatteryWatts.Value:F1} W"
                : (hasBat && ps.PowerLineStatus == PowerLineStatus.Online ? "on AC" : "--"));

            // FPS + 1% Low + sparkline history
            int fpsSample = s.Fps.HasValue && s.Fps.Value > 0 ? (int)Math.Round(s.Fps.Value) : 0;
            int fps1Low = s.Fps1Low.HasValue && s.Fps1Low.Value > 0 ? (int)Math.Round(s.Fps1Low.Value) : 0;
            if (fpsSample > 0 || _fpsHistory.Exists(v => v > 0))
            {
                _fpsHistory.Add(fpsSample);
                if (_fpsHistory.Count > MaxFpsHistory)
                {
                    _fpsHistory.RemoveAt(0);
                }
                int peak = 0;
                for (int i = 0; i < _fpsHistory.Count; i++)
                {
                    if (_fpsHistory[i] > peak) peak = _fpsHistory[i];
                }
                if (_fpsPeakLabel != null)
                {
                    GpuReading dgpu = s.Gpus?.FirstOrDefault(a => a.Discrete);
                    var bn = BottleneckAnalyzer.Classify(
                        fpsSample,
                        s.CpuLoadPercent,
                        dgpu?.LoadPercent,
                        dgpu?.VramUsedMB,
                        dgpu?.VramTotalMB,
                        _lastCpuTempC,
                        _lastGpuTempC);
                    string bnTag = string.IsNullOrEmpty(bn.Tag) ? string.Empty : $" • {bn.Tag}";
                    string lowPart = fps1Low > 0 ? $" • 1% {fps1Low}" : string.Empty;
                    _fpsPeakLabel.Text = fpsSample > 0
                        ? $"{fpsSample} FPS{lowPart} • PK {peak}{bnTag}"
                        : (s.EtwFpsActive ? $"STANDBY • PK {peak}" : "ETW UNAVAIL");
                    _fpsPeakLabel.ForeColor = fpsSample > 0
                        ? (bn.Tag is "THERM" or "VRAM!" ? bn.Color : Color.FromArgb(0xFF, 0x2E, 0x5B))
                        : (s.EtwFpsActive ? Color.FromArgb(0x88, 0x70, 0x7A) : Color.FromArgb(0xFF, 0x4D, 0x2A));
                }
                _fpsGraphPanel?.Invalidate();
            }
            else if (_fpsPeakLabel != null)
            {
                _fpsPeakLabel.Text = s.EtwFpsActive ? "STANDBY • ETW ON" : "ETW UNAVAIL";
                _fpsPeakLabel.ForeColor = s.EtwFpsActive
                    ? Color.FromArgb(0x88, 0x70, 0x7A)
                    : Color.FromArgb(0xFF, 0x4D, 0x2A);
            }

            // Sensor sources tooltip attached to FPS header
            string sensorTip = "Sources: Windows counters" +
                (s.LevelZeroActive ? " + Intel Level Zero" : "") +
                (s.IgclActive ? " + Intel IGCL" : "") +
                (s.EtwFpsActive ? " + ETW Present (FPS)" : " (ETW inactive)") +
                " (no kernel driver)";
            if (_prevSensorTip != sensorTip && _fpsPeakLabel != null)
            {
                _prevSensorTip = sensorTip;
                ttMain.SetToolTip(_fpsPeakLabel, sensorTip);
            }
        }

        // CPU Temperature
        if (s.CpuTempC.HasValue)
        {
            UpdateLabelIfChanged(lblTempC, ref _prevCpuTemp, $"{s.CpuTempC.Value:F0}°C");
        }

        // --- Per-GPU metrics with diffing (skip hidden legacy panels when blueprint covers TabMonitoring) ---
        if (!blueprintCovering) foreach (GpuReading g in s.Gpus)
        {
            if (!GpuLabels.TryGetValue(g.Luid, out var l))
            {
                continue;
            }

            if (!_prevGpuValues.TryGetValue(g.Luid, out var prev))
            {
                prev = (Load: "", Clock: "", Vram: "", Watts: "", Temp: "");
                _prevGpuValues[g.Luid] = prev;
            }

            int gpuPct = (int)Math.Round(Math.Max(0, Math.Min(100, g.LoadPercent)));
            UpdateLabelIfChanged(l.Load, ref prev.Load, $"{gpuPct}%");
            if (!_gpuLoadPct.TryGetValue(g.Luid, out int oldGpuPct) || oldGpuPct != gpuPct)
            {
                _gpuLoadPct[g.Luid] = gpuPct;
                l.Gauge?.Invalidate();
            }

            UpdateLabelIfChanged(l.Clock, ref prev.Clock,
                g.CoreMHz.HasValue
                    ? (g.MemoryMHz.HasValue ? $"{g.CoreMHz:F0} MHz (mem {g.MemoryMHz:F0})" : $"{g.CoreMHz:F0} MHz")
                    : "--");

            UpdateLabelIfChanged(l.Vram, ref prev.Vram,
                g.VramTotalMB > 0 ? $"{g.VramUsedMB:F0} / {g.VramTotalMB:F0} MB" : "--");

            if (g.TempC.HasValue && l.Temp is not null)
            {
                if (!g.Discrete)
                {
                    l.Temp.ForeColor = Color.FromArgb(0xF4, 0xF6, 0xFA);
                }
                UpdateLabelIfChanged(l.Temp, ref prev.Temp, $"{g.TempC.Value:F0}°C");
            }

            string wattsStr = g.Watts.HasValue ? $"{g.Watts.Value:F1} W"
                : g.PowerOnCpuPackage ? "shared CPU"
                : g.Discrete ? "parked / idle"
                : (s.LevelZeroActive || s.IgclActive) ? (Sensors.HasPowerBaseline ? "parked / idle" : "--")
                : "--";
            UpdateLabelIfChanged(l.Watts, ref prev.Watts, wattsStr);

            _prevGpuValues[g.Luid] = prev;
        }

        if (_dgpuState is { Found: true, IsEnabled: false })
        {
            SyncDisabledDgpuLabels();
        }

        _lastSnapshot = s;
    }

    private static void StyleHudToggleBtn(Button btn, Color back, Color border, Color fore, Color hover)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.UseVisualStyleBackColor = false;
        btn.BackColor = back;
        btn.ForeColor = fore;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = border;
        btn.FlatAppearance.MouseOverBackColor = hover;
        btn.FlatAppearance.MouseDownBackColor = border;
    }

    private IEnumerable<uint> GetKnownDiscreteDeviceIds() =>
        Sensors?.Adapters?.Where(a => a.Discrete).Select(a => a.DeviceId);

    private void OnNetworkStateChanged(object sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && tcMain.SelectedTab == TabMonitoring)
                {
                    UpdateNetworkTelemetryUi();
                }
            }));
        }
        catch { }
    }

    private void UpdateNetworkTelemetryUi()
    {
        if (_lblNetRx is null || _lblNetTx is null || _lblNetLink is null || IsDisposed)
        {
            return;
        }

        NetTelemetrySnapshot snap = _netTelemetry.Read();
        string rxText = $"↓ {NetTelemetryReader.FormatRate(snap.RxBytesPerSec)}";
        string txText = $"↑ {NetTelemetryReader.FormatRate(snap.TxBytesPerSec)}";
        string linkText;
        Color linkColor;

        if (!snap.Connected)
        {
            linkText = "OFFLINE";
            linkColor = Color.FromArgb(0xFF, 0x4D, 0x2A);
            _lastPingMs = -1;
        }
        else
        {
            string spd = DeviceControls.FormatLinkSpeed(snap.LinkSpeedMbps);
            linkText = string.IsNullOrEmpty(spd) ? $"{snap.Kind} • UP" : $"{snap.Kind} • {spd}";
            linkColor = Color.FromArgb(0x3E, 0xE6, 0xA0);
            MaybeRefreshPingAsync();
        }

        _netRxHistory.Add(snap.RxBytesPerSec);
        _netTxHistory.Add(snap.TxBytesPerSec);
        if (_netRxHistory.Count > MaxNetHistory) _netRxHistory.RemoveAt(0);
        if (_netTxHistory.Count > MaxNetHistory) _netTxHistory.RemoveAt(0);
        if (tcMain.SelectedTab == TabMonitoring)
        {
            _netGraphPanel?.Invalidate();
        }

        string pingText = _lastPingMs >= 0 ? $"{_lastPingMs} ms" : "-- ms";
        Color pingColor = _lastPingMs < 0 ? Color.FromArgb(0x88, 0x70, 0x7A)
            : _lastPingMs < 50 ? Color.FromArgb(0x3E, 0xE6, 0xA0)
            : _lastPingMs < 120 ? Color.FromArgb(0xFF, 0xA8, 0x3A)
            : Color.FromArgb(0xFF, 0x4D, 0x2A);

        UpdateLabelIfChanged(_lblNetRx, ref _prevNetRx, rxText);
        UpdateLabelIfChanged(_lblNetTx, ref _prevNetTx, txText);
        if (_prevNetPing != pingText && _lblNetPing is not null)
        {
            _prevNetPing = pingText;
            _lblNetPing.Text = pingText;
            _lblNetPing.ForeColor = pingColor;
        }
        if (_prevNetLink != linkText)
        {
            _prevNetLink = linkText;
            _lblNetLink.Text = linkText;
            _lblNetLink.ForeColor = linkColor;
        }
        if (_prevNetTip != snap.Tooltip)
        {
            _prevNetTip = snap.Tooltip;
            ttMain.SetToolTip(_lblNetRx, snap.Tooltip);
            ttMain.SetToolTip(_lblNetTx, snap.Tooltip);
            ttMain.SetToolTip(_lblNetLink, snap.Tooltip);
            if (_lblNetPing is not null)
            {
                ttMain.SetToolTip(_lblNetPing, "ICMP ping latency to 1.1.1.1");
            }
        }
    }

    private async void MaybeRefreshPingAsync()
    {
        if (_pingInFlight || IsDisposed || (DateTime.UtcNow - _lastPingUtc).TotalSeconds < 4)
        {
            return;
        }

        _pingInFlight = true;
        _lastPingUtc = DateTime.UtcNow;
        try
        {
            using Ping pinger = new();
            PingReply reply = await pinger.SendPingAsync("1.1.1.1", 1000);
            _lastPingMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : -1;
        }
        catch
        {
            _lastPingMs = -1;
        }
        finally
        {
            _pingInFlight = false;
        }
    }

    private void DrawNetGraph(Graphics g, Rectangle rect, float scale)
    {
        if (rect.Width <= 12 || rect.Height <= 10) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawRectangle(s_fpsBorderPen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        int pad = Math.Max(2, (int)Math.Round(3 * scale));
        int ox = rect.X + pad;
        int oy = rect.Y + pad;
        int w = rect.Width - pad * 2;
        int h = rect.Height - pad * 2;
        if (w <= 4 || h <= 4) return;

        int midY = oy + h / 2;
        g.DrawLine(s_fpsGridPen, ox, midY, ox + w, midY);

        int count = _netRxHistory.Count;
        if (count < 2) return;

        double maxBps = 64 * 1024; // 64 KB/s floor so idle noise stays flat
        for (int i = 0; i < count; i++)
        {
            if (_netRxHistory[i] > maxBps) maxBps = _netRxHistory[i];
            if (_netTxHistory[i] > maxBps) maxBps = _netTxHistory[i];
        }

        if (_netRxPtsBuf.Length != count)
        {
            _netRxPtsBuf = new PointF[count];
            _netTxPtsBuf = new PointF[count];
            _netRxPolyBuf = new PointF[count + 2];
        }

        for (int i = 0; i < count; i++)
        {
            float px = ox + (float)i * w / (count - 1);
            float rxY = oy + h - (float)Math.Min(1.0, _netRxHistory[i] / maxBps) * h;
            float txY = oy + h - (float)Math.Min(1.0, _netTxHistory[i] / maxBps) * h;
            _netRxPtsBuf[i] = new PointF(px, rxY);
            _netTxPtsBuf[i] = new PointF(px, txY);
        }

        Array.Copy(_netRxPtsBuf, _netRxPolyBuf, count);
        _netRxPolyBuf[count] = new PointF(_netRxPtsBuf[count - 1].X, oy + h);
        _netRxPolyBuf[count + 1] = new PointF(_netRxPtsBuf[0].X, oy + h);

        g.FillPolygon(s_netRxFillBrush, _netRxPolyBuf);
        g.DrawLines(s_netRxGlowPen, _netRxPtsBuf);
        g.DrawLines(s_netRxLinePen, _netRxPtsBuf);
        g.DrawLines(s_netTxLinePen, _netTxPtsBuf);
    }

    private void SetDevCtrlStatus(string text, Color color)
    {
        if (_lblDevCtrlMsg is null || _lblDevCtrlMsg.IsDisposed)
        {
            return;
        }
        _lblDevCtrlMsg.Text = text;
        _lblDevCtrlMsg.ForeColor = color;
    }

    private string GetDiscreteLuid() =>
        Sensors?.Adapters?.FirstOrDefault(a => a.Discrete)?.Luid ?? "";

    private void UpdateDgpuPowerChainFast()
    {
        if (_devToggleInFlight || _dgpuState is null || !_dgpuState.Found || IsDisposed)
        {
            return;
        }
        DgpuPowerChainState next = DeviceControls.QueryDgpuPowerChain(_dgpuState.InstanceId);
        bool prevD3 = _dgpuPowerChain?.AllInD3 ?? false;
        bool prevD0 = _dgpuPowerChain?.AnyD0 ?? false;
        _dgpuPowerChain = next;
        if (next.AllInD3 != prevD3 || next.AnyD0 != prevD0)
        {
            ApplyDeviceControlsUi();
        }
    }

    private async void RefreshDeviceControlsAsync(bool force = false)
    {
        if (_devRefreshInFlight || _devToggleInFlight || IsDisposed)
        {
            return;
        }
        if (!force && (DateTime.UtcNow - _lastDevRefreshUtc).TotalSeconds < 5)
        {
            return;
        }

        _devRefreshInFlight = true;
        _lastDevRefreshUtc = DateTime.UtcNow;
        uint[] knownIds = GetKnownDiscreteDeviceIds()?.ToArray();
        string dgpuLuid = GetDiscreteLuid();

        try
        {
            var res = await Task.Run(() =>
            {
                GpuDeviceState gpu = DeviceControls.QueryDiscreteGpu(knownIds);
                bool eco = DeviceControls.IsEcoModeActive();
                DgpuPowerChainState chain = gpu.Found
                    ? DeviceControls.QueryDgpuPowerChain(gpu.InstanceId)
                    : null;
                List<DgpuWakeProcess> wake = gpu.Found && gpu.IsEnabled && !string.IsNullOrEmpty(dgpuLuid)
                    ? DeviceControls.FindDiscreteGpuProcesses(dgpuLuid)
                    : [];
                return (gpu, eco, chain, wake);
            });
            if (IsDisposed)
            {
                return;
            }

            _dgpuState = res.gpu;
            _ecoModeActive = res.eco;
            _dgpuPowerChain = res.chain;
            _dgpuWakeProcs = res.wake;
            ApplyDeviceControlsUi();
        }
        catch
        {
            if (!IsDisposed)
            {
                SetDevCtrlStatus("QUERY ERR", Color.FromArgb(0xFF, 0x4D, 0x2A));
            }
        }
        finally
        {
            _devRefreshInFlight = false;
        }
    }

    private void ApplyDeviceControlsUi()
    {
        if (_btnDgpuToggle is null)
        {
            return;
        }

        Color colMuted = Color.FromArgb(0x88, 0x70, 0x7A);
        Color colOk = Color.FromArgb(0x3E, 0xE6, 0xA0);
        Color colWhiteLed = Color.FromArgb(0xE8, 0xEE, 0xF5);
        Color colWarn = Color.FromArgb(0xFF, 0x7A, 0x2A);

        if (Sensors is not null)
        {
            Sensors.DiscreteGpuDisabled = _ecoModeActive || (_dgpuState is { Found: true, IsEnabled: false });
        }

        if (_dgpuState is null || !_dgpuState.Found)
        {
            _btnDgpuToggle.Text = "N/A";
            _btnDgpuToggle.Enabled = false;
            StyleHudToggleBtn(
                _btnDgpuToggle,
                Color.FromArgb(0x12, 0x0E, 0x14),
                Color.FromArgb(0x34, 0x20, 0x28),
                colMuted,
                Color.FromArgb(0x18, 0x12, 0x1B));
            ttMain.SetToolTip(_btnDgpuToggle, "No discrete GPU available to control.");
            return;
        }

        bool allInD3 = _dgpuPowerChain?.AllInD3 ?? false;
        string chainTip = _dgpuPowerChain?.FormatTooltip() ?? "";
        string chainBlock = string.IsNullOrEmpty(chainTip) ? "" : $"\n\n{chainTip}";

        string wakeTip = _dgpuWakeProcs.Count > 0
            ? "\n\nHolding dGPU awake:\n" + string.Join("\n",
                _dgpuWakeProcs.Select(p => $"• {p.Name} (PID {p.Pid}, {p.MemoryMB:F0} MB)"))
            : "\n\nNo user apps holding dGPU.";

        string statusTip = $"{chainTip}{(string.IsNullOrEmpty(chainTip) ? "" : "\n")}{wakeTip.TrimStart('\r', '\n')}";
        if (_lblDevCtrlMsg is not null)
        {
            ttMain.SetToolTip(_lblDevCtrlMsg, statusTip);
        }

        if (_ecoModeActive)
        {
            _btnDgpuToggle.Text = "UNLOCK dGPU";
            _btnDgpuToggle.Enabled = !_devToggleInFlight;
            StyleHudToggleBtn(
                _btnDgpuToggle,
                Color.FromArgb(0x09, 0x1F, 0x17),
                Color.FromArgb(0x22, 0xD3, 0x8B),
                Color.FromArgb(0x52, 0xF2, 0xB0),
                Color.FromArgb(0x10, 0x33, 0x26));
            ttMain.SetToolTip(_btnDgpuToggle,
                $"dGPU is LOCKED to sleep (apps pinned to Iris Xe, polling paused).\nClick to unlock {_dgpuState.ShortName} and restore app GPU preferences.{chainBlock}{wakeTip}");

            if (!_devToggleInFlight)
            {
                if (_dgpuWakeProcs.Count > 0)
                {
                    SetDevCtrlStatus($"● CLOSE {_dgpuWakeProcs[0].Name}", colWarn);
                }
                else if (allInD3)
                {
                    SetDevCtrlStatus("● LOCKED • D3", colOk);
                }
                else
                {
                    SetDevCtrlStatus("● LOCKED • D0", colWarn);
                }
            }
        }
        else if (!_dgpuState.IsEnabled)
        {
            // Legacy Code 22 disabled state: clicking ENABLE+PARK re-enables driver + pins apps for true D3cold.
            _btnDgpuToggle.Text = "ENABLE+PARK";
            _btnDgpuToggle.Enabled = !_devToggleInFlight;
            StyleHudToggleBtn(
                _btnDgpuToggle,
                Color.FromArgb(0x1E, 0x17, 0x0A),
                Color.FromArgb(0xFF, 0xA8, 0x3A),
                Color.FromArgb(0xFF, 0xC6, 0x6E),
                Color.FromArgb(0x2E, 0x23, 0x0F));
            ttMain.SetToolTip(_btnDgpuToggle,
                $"{_dgpuState.Name} driver is disabled (Code 22 / D3hot).\nClick to re-enable the driver & lock apps to Iris Xe for true D3cold (white LED).{chainBlock}");
            SyncDisabledDgpuLabels();
            if (!_devToggleInFlight)
            {
                SetDevCtrlStatus("● D3 HOT", colWarn);
            }
        }
        else
        {
            _btnDgpuToggle.Text = "PARK dGPU";
            _btnDgpuToggle.Enabled = !_devToggleInFlight;
            StyleHudToggleBtn(
                _btnDgpuToggle,
                Color.FromArgb(0x22, 0x0B, 0x12),
                Color.FromArgb(0xFF, 0x2E, 0x5B),
                Color.FromArgb(0xFF, 0x6E, 0x8A),
                Color.FromArgb(0x36, 0x10, 0x1C));
            ttMain.SetToolTip(_btnDgpuToggle,
                $"Click to pin dGPU apps to Iris Xe & pause tuner polling so {_dgpuState.ShortName} sleeps in D3cold (white LED).{chainBlock}{wakeTip}");

            if (!_devToggleInFlight)
            {
                if (_dgpuWakeProcs.Count > 0)
                {
                    SetDevCtrlStatus($"● AWAKE: {_dgpuWakeProcs[0].Name}", colWarn);
                }
                else if (allInD3)
                {
                    SetDevCtrlStatus("● D3 COLD", colWhiteLed);
                }
                else
                {
                    SetDevCtrlStatus("● D0 ON", colWarn);
                }
            }
        }
    }

    private void SyncDisabledDgpuLabels()
    {
        if (Sensors?.Adapters is null)
        {
            return;
        }
        foreach (GpuReading a in Sensors.Adapters)
        {
            if (!a.Discrete || !GpuLabels.TryGetValue(a.Luid, out var l))
            {
                continue;
            }
            if (!_prevGpuValues.TryGetValue(a.Luid, out var prev))
            {
                prev = ("", "", "", "", "");
            }
            UpdateLabelIfChanged(l.Load, ref prev.Load, "0%");
            if (!_gpuLoadPct.TryGetValue(a.Luid, out int oldPct) || oldPct != 0)
            {
                _gpuLoadPct[a.Luid] = 0;
                l.Gauge?.Invalidate();
            }
            UpdateLabelIfChanged(l.Clock, ref prev.Clock, "disabled");
            UpdateLabelIfChanged(l.Vram, ref prev.Vram, "--");
            UpdateLabelIfChanged(l.Watts, ref prev.Watts, "off");
            _prevGpuValues[a.Luid] = prev;
        }
    }

    private async void OnToggleDgpuClicked(object sender, EventArgs e)
    {
        if (_devToggleInFlight || _dgpuState is null || !_dgpuState.Found)
        {
            return;
        }

        bool enterEco = !_ecoModeActive;
        _devToggleInFlight = true;
        _btnDgpuToggle.Enabled = false;
        SetDevCtrlStatus(enterEco ? "PARKING..." : "UNLOCKING...", Color.FromArgb(0xFF, 0xA8, 0x3A));

        try
        {
            DeviceToggleResult res = enterEco
                ? await DeviceControls.EnableEcoModeAsync(GetDiscreteLuid(), _dgpuState, GetKnownDiscreteDeviceIds())
                : await DeviceControls.DisableEcoModeAsync();

            if (IsDisposed)
            {
                return;
            }

            if (res.Success)
            {
                _ecoModeActive = enterEco;
                if (Sensors is not null)
                {
                    Sensors.DiscreteGpuDisabled = enterEco;
                }
                SetDevCtrlStatus(res.Message,
                    enterEco ? Color.FromArgb(0x3E, 0xE6, 0xA0) : Color.FromArgb(0xFF, 0x6E, 0x8A));
                if (!enterEco)
                {
                    // Non-intrusive reminder when unlocking for gaming while display/CPU are still capped.
                    List<string> tips = [];
                    int curHz = DisplayPowerControls.GetCurrentRefreshRateHz();
                    if (curHz > 0 && curHz < 120) tips.Add($"{curHz} Hz");
                    CpuPowerSnapshot cpu = DisplayPowerControls.QueryCpuPower();
                    if (cpu.Available && cpu.BoostMode == 0) tips.Add("Boost OFF");
                    if (tips.Count > 0)
                    {
                        ProfileOsdToast.ShowToast($"dGPU UNLOCKED (tip: {string.Join(" • ", tips)})");
                    }
                }
                await Task.Delay(500);
            }
            else
            {
                SetDevCtrlStatus(res.Message, Color.FromArgb(0xFF, 0x4D, 0x2A));
            }
        }
        finally
        {
            _devToggleInFlight = false;
            if (!IsDisposed)
            {
                RefreshDeviceControlsAsync(force: true);
            }
        }
    }

    /// <summary>
    /// Helper to update a label only if the text actually changed.
    /// </summary>
    private static void UpdateLabelIfChanged(Label label, ref string prevValue, string newValue)
    {
        if (label is null) return;
        if (prevValue != newValue)
        {
            prevValue = newValue;
            label.Text = newValue;
        }
    }

    /// <summary>
    /// Format watts with "n/a" for null.
    /// </summary>
    private static string FormatWatts(double? w) => w.HasValue ? $"{w.Value:F1} W" : "n/a";

    private static Label FanCurveLabel(string text, float scale, int tabIdx, ContentAlignment align = ContentAlignment.MiddleRight, Color? foreColor = null)
    {
        Label lbl = new()
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding((int)(3 * scale)),
            Padding = new Padding(0, 0, 0, (int)(3 * scale)),
            TabIndex = tabIdx,
            Text = text,
            TextAlign = align,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        // created after Theme.Apply() ran, so theme it here
        Theme.ApplyTo(lbl);
        if (foreColor.HasValue)
        {
            lbl.ForeColor = foreColor.Value;
        }
        return lbl;
    }

    private NumericUpDown FanCurveNUD(int tag, float scale, int tabIdx)
    {
        NumericUpDown nud = new()
        {
            Dock = DockStyle.Fill,
            Height = (int)(24 * scale),
            Margin = new Padding((int)(3 * scale)),
            TabIndex = tabIdx,
            Tag = tag,
            TextAlign = HorizontalAlignment.Center,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        nud.KeyDown += new KeyEventHandler(NUDKeyDown);
        // the fan curve controls are built long after Theme.Apply() ran in the
        // constructor, so they have to be themed as they are created
        Theme.ApplyTo(nud);
        return nud;
    }

    private void NUDKeyDown(object sender, KeyEventArgs e)
    {
        NumericUpDown nud = (NumericUpDown)sender;
        if (nud.Focused)
        {
            switch (e.KeyCode)
            {
                case Keys.PageUp:
                    nud.Value += Math.Min(10, nud.Maximum - nud.Value);
                    break;
                case Keys.PageDown:
                    nud.Value -= Math.Min(10, nud.Value - nud.Minimum);
                    break;
            }
        }
    }

    private void DisableAll()
    {
        ToggleSvcCmds(false);
        tsiSaveConf.Enabled = false;
        tsiProfAdd.Enabled = false;
        tsiProfEdit.Enabled = false;
        tsiProfDel.Enabled = false;
        tsiECtoConf.Enabled = false;

        btnProfAdd.Enabled = false;
        btnProfDel.Enabled = false;
        cboProfSel.Enabled = false;
        cboProfPerfMode.Enabled = false;
        if (tbFanSpds is not null)
        {
            for (int i = 0; i < tbFanSpds.Length; i++)
            {
                tbFanSpds[i].Enabled = false;
                numFanSpds[i].Enabled = false;
                if (i != 0)
                {
                    numUpTs[i - 1].Enabled = false;
                    numDownTs[i - 1].Enabled = false;
                }
            }
        }

        cboPerfMode.Enabled = false;
        cboFanMode.Enabled = false;
        chkWinFnSwap.Enabled = false;
        chkChgLim.Enabled = false;
        numChgLim.Enabled = false;
        lblKeyLightLow.Enabled = false;
        lblKeyLightHigh.Enabled = false;
        tbKeyLight.Enabled = false;

        txtAuthor.Enabled = false;
        btnGetModel.Enabled = false;
    }

    private void tcMain_SelectedIndexChanged(object sender, EventArgs e)
    {
        TabPage active = tcMain.SelectedTab;
        if (active != null)
        {
            active.Invalidate(true);
            active.Update();
        }
        if (active == TabMonitoring)
        {
            UpdateSensorsFromBackground();
        }
        else if (active == _tabTune)
        {
            RefreshGpuPinUi();
        }
        UpdatePolling();
    }

    /// <summary>
    /// Runs the sensor poll whenever anything needs it.
    /// </summary>
    /// <remarks>
    /// This used to start the timer only on the Monitoring tab and stop it
    /// everywhere else, which was fine when that tab was the only consumer.
    /// The overlay is used precisely when the window is NOT in front, so that
    /// gating stopped feeding it the moment you switched tabs or alt-tabbed.
    /// </remarks>
    private void UpdatePolling()
    {
        bool formVisible = Visible && WindowState != FormWindowState.Minimized;
        bool overlayUp = Overlay is not null && !Overlay.IsDisposed && Overlay.Visible;
        bool needSensors = (formVisible && tcMain.SelectedTab == TabMonitoring) || overlayUp;
        bool fastEc = needSensors || (formVisible && tcMain.SelectedTab == TabFanControl);

        // Slow down background tray polling to 3s to reduce EC/IPC wakeups & maximize battery C-state residency
        tmrPoll.Interval = fastEc ? 1000 : ((formVisible || overlayUp) ? 2000 : 3000);

        if (Sensors is not null)
        {
            bool enableFps = needSensors;
            _ = Task.Run(() => Sensors?.SetFpsMonitoringActive(enableFps));
        }

        if (formVisible || overlayUp)
        {
            PollEC();
            tmrPoll.Start();
            if (needSensors)
            {
                TriggerBackgroundSensorRead(force: true);
                if (formVisible && tcMain.SelectedTab == TabMonitoring)
                {
                    RefreshDeviceControlsAsync();
                }
                tmrSlowPoll.Start();
            }
            else
            {
                tmrSlowPoll.Stop();
            }
        }
        else
        {
            tmrPoll.Stop();
            tmrSlowPoll.Stop();
        }
        UpdateFanAnimationTimer();
    }

    private void ToggleSvcCmds(bool enable)
    {
        tsiApply.Enabled = enable;
        tsiRevert.Enabled = enable;
        chkFullBlast.Enabled = enable;
        btnApply.Enabled = enable;
        btnRevert.Enabled = enable;
    }

    private void UpdateStatus(StatusCode status, int data = 0)
    {
        if (AppStatus.Code == status)
        {
            AppStatus.Repeats++;
        }
        else
        {
            AppStatus.Code = status;
            AppStatus.Repeats = 0;
        }

        lblStatus.ForeColor = AppStatus.Code switch
        {
            StatusCode.ServiceCommandFail or StatusCode.ServiceTimeout => Theme.Accent,
            StatusCode.ConfApplied or StatusCode.FullBlastToggled => Theme.AccentHover,
            _ => Theme.TextMuted,
        };

        // set status text
        bool persist = false;
        switch (AppStatus.Code)
        {
            case StatusCode.ServiceCommandFail:
                persist = true;
                lblStatus.Text = Strings.GetString("statSvcErr", (Command)data);
                break;
            case StatusCode.ServiceResponseEmpty:
                lblStatus.Text = Strings.GetString("statResponseEmpty");
                break;
            case StatusCode.ServiceTimeout:
                persist = true;
                lblStatus.Text = Strings.GetString("statSvcTimeout");
                break;
            case StatusCode.NoConfig:
                persist = true;
                lblStatus.Text = Strings.GetString("statNoConf");
                break;
            case StatusCode.ConfLoading:
                lblStatus.Text = Strings.GetString("statConfLoading");
                break;
            case StatusCode.ConfApplied:
                lblStatus.Text = Strings.GetString("statConfApplied");
                break;
            case StatusCode.FullBlastToggled:
                lblStatus.Text = Strings.GetString("statFBToggled");
                break;
            default:
                persist = true;
                AppStatus.Repeats = 0;
                lblStatus.Text = string.Empty;
                break;
        }

        if (AppStatus.Repeats > 0 && !string.IsNullOrEmpty(lblStatus.Text))
        {
            lblStatus.Text += $" (x{AppStatus.Repeats + 1})";
        }

        bool hasText = !string.IsNullOrEmpty(lblStatus.Text);
        if (lblStatus.Parent != null)
        {
            lblStatus.Parent.Visible = hasText;
        }
        if (tblMain != null && tblMain.RowStyles.Count > 3)
        {
            float uiScale = CurrentAutoScaleDimensions.Height / 96f;
            if (uiScale <= 0f) { uiScale = 1f; }
            tblMain.RowStyles[3].Height = hasText ? 20F * uiScale : 0F;
        }

        tmrStatusReset.Stop();
        if (!persist)
        {
            tmrStatusReset.Start();
        }
    }

    private void SendSvcMessage(ServiceCommand command)
    {
        IPCClient.PushMessage(command);
        tmrSvcTimeout.Start();
    }

    private static void RunUpdater(string args)
    {
        string path = Path.GetFullPath(@".\Updater.exe");
        try
        {
            Process.Start(path, args);
        }
        catch (Win32Exception ex)
        {
            // catch the exception that occurs if the Updater is not found
            if (ex.ErrorCode == -2147467259 && ex.NativeErrorCode == 2)
            {
                Utils.ShowError(
                    "Updater.exe not found!\n" +
                    $"MSI GF63 Tuner expected it to be located at: {path}\n\n" +
                    "This is likely a bug; please report it along with what you were doing before this message appeared.");
            }
            else
            {
                throw;
            }
        }
    }
}
#endregion  // Private methods
