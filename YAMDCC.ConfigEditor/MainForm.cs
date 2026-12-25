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
                        if (lblHeaderCpu != null) { lblHeaderCpu.Text = $"CPU {cpuTemp}°C{rpmStr}"; lblHeaderCpu.Invalidate(); }
                        if (lblHeaderGpu != null) { lblHeaderGpu.Text = $"GPU {shownGpuTemp}°C"; lblHeaderGpu.Invalidate(); }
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

    private void SetupModernFanTab()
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
            Text = "02 // FAN PROFILE",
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
            Text = "TURBINE DRIVE // RPM",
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

    private void SetupModernInfoTab()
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
            Text = "HARDWARE & FIRMWARE IDENTITY",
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
        btnGetModel.BackColor = Color.FromArgb(0x16, 0x10, 0x18);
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
            ModernTheme.CyberEmber,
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
            Text = "ENGINE & RUNTIME TELEMETRY",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = ModernTheme.CyberEmber,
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
        private readonly SolidBrush _rowEvenBg = new(Color.FromArgb(0x09, 0x07, 0x0C));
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
            BackColor = Color.FromArgb(0x09, 0x07, 0x0C);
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

    private void SetupModernTuneTab()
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
            Padding = new Padding(S(8), S(6), S(8), S(6)),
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

        Button MakeCyberBtn(string text, int width, bool primary = false)
        {
            Button b = new()
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Size = new Size(S(width), S(26)),
                Margin = new Padding(0, 0, S(6), 0),
                BackColor = primary ? ModernTheme.MsiRed : Color.FromArgb(0x16, 0x10, 0x18),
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
            Text = "[19] GPU DRIVER UPDATE PIN  •  WINDOWS UPDATE SHIELD",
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
        btn.BackColor = active ? activeBg : Color.FromArgb(0x16, 0x10, 0x18);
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

    private void BuildMonitoringTab()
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

    /// <summary>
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

    private void InstallNativeBlueprintAndAntiFlicker()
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

            // Lightweight ~14 FPS impeller tick — runs ONLY when visible & on Tab 01 (< 0.5% CPU)
            _tmrBlueprintAnim = new Timer { Interval = 72 };
            _tmrBlueprintAnim.Tick += (s, e) =>
            {
                if (Visible && WindowState != FormWindowState.Minimized && tcMain?.SelectedTab == TabMonitoring)
                {
                    _blueprintView?.AdvanceRotor(0.072f);
                }
            };
            _tmrBlueprintAnim.Start();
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

        _blueprintView.UpdateState(new ChassisBlueprintView.BlueprintState
        {
            CpuTempC = _lastCpuTempC,
            CpuPeakC = _cpuPeakTempC,
            CpuLoadPct = _cpuLoadPct,
            CpuClk = lblCpuClock?.Text ?? "--",
            CpuPwr = lblCpuPkgW?.Text ?? "--",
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
            RamText = lblRamUsed?.Text ?? "-- / 16.0 GB",
            NetRx = (_prevNetRx ?? "↓ 0 KB/s").Replace("↓", "RX"),
            NetTx = (_prevNetTx ?? "↑ 0 KB/s").Replace("↑", "TX"),
            NetPing = _lastPingMs >= 0 ? $"{_lastPingMs} ms" : "-- ms",
            NvmeText = nvmeText,
            BatPct = batPct,
            OnAc = ps.PowerLineStatus == PowerLineStatus.Online,
            BatWatts = batWattsText,
            BatEta = batEta,
            BatHealth = FormatBatteryHealthBadge(_batHealth),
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

        // --- CPU metrics ---
        int cpuPct = (int)Math.Round(Math.Max(0, Math.Min(100, s.CpuLoadPercent)));
        UpdateLabelIfChanged(lblCpuLoad, ref _prevCpuLoad, $"{cpuPct}%");
        if (_cpuLoadPct != cpuPct)
        {
            _cpuLoadPct = cpuPct;
            _cpuGaugePanel?.Invalidate();
        }
        UpdateLabelIfChanged(lblCpuClock, ref _prevCpuClock, s.CpuMHz > 0 ? $"{s.CpuMHz:F0} MHz" : "--");
        UpdateLabelIfChanged(lblCpuPkgW, ref _prevCpuPkgW, FormatWatts(s.CpuPackageWatts));
        UpdateLabelIfChanged(lblCpuCoreW, ref _prevCpuCoreW, FormatWatts(s.CpuCoresWatts));

        // Memory (usage % gauge + GB + battery)
        int ramPct = s.RamTotalMB > 0
            ? (int)Math.Round(Math.Max(0, Math.Min(100, s.RamUsedMB * 100.0 / s.RamTotalMB)))
            : 0;
        UpdateLabelIfChanged(_ramLoadLabel, ref _prevRamPct, s.RamTotalMB > 0 ? $"{ramPct}%" : "--");
        if (_ramLoadPct != ramPct)
        {
            _ramLoadPct = ramPct;
            _ramGaugePanel?.Invalidate();
        }
        UpdateLabelIfChanged(lblRamUsed, ref _prevRamUsed,
            s.RamTotalMB > 0 ? $"{s.RamUsedMB / 1024:F1} / {s.RamTotalMB / 1024:F1} GB" : "--");

        // Battery charge % gauge + draw + power state
        PowerStatus ps = SystemInformation.PowerStatus;
        bool hasBat = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 &&
            ps.BatteryLifePercent is >= 0f and <= 1f;
        int batPct = hasBat ? (int)Math.Round(ps.BatteryLifePercent * 100f) : 0;
        UpdateLabelIfChanged(_batLoadLabel, ref _prevBatPct, hasBat ? $"{batPct}%" : "--");
        if (_batLoadPct != batPct)
        {
            _batLoadPct = batPct;
            _batGaugePanel?.Invalidate();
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

        // CPU Temperature
        if (s.CpuTempC.HasValue)
        {
            UpdateLabelIfChanged(lblTempC, ref _prevCpuTemp, $"{s.CpuTempC.Value:F0}°C");
        }

        // --- Per-GPU metrics with diffing ---
        foreach (GpuReading g in s.Gpus)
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

        tmrPoll.Interval = fastEc ? 1000 : 2000;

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

    private void InitSystemTray()
    {
        cmsTray = new ContextMenuStrip();
        Theme.Apply(cmsTray);

        ToolStripMenuItem tmiHeader = new("MSI GF63 Tuner")
        {
            Font = new Font(Font, FontStyle.Bold),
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
            Font = new Font(Font, FontStyle.Bold)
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
        Theme.Apply(pop);

        string headerText = _dgpuState is { Found: true }
            ? $"{_dgpuState.ShortName} — {(_dgpuPowerChain?.AllInD3 == true ? "D3 SLEEP" : "D0 ACTIVE")}"
            : "dGPU Power Chain";
        pop.Items.Add(new ToolStripMenuItem(headerText) { Enabled = false, Font = new Font(Font, FontStyle.Bold) });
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
            pop.Items.Add(new ToolStripMenuItem("Holding dGPU awake:") { Enabled = false, Font = new Font(Font, FontStyle.Bold) });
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
        Theme.Apply(pop);
        pop.Items.Add(new ToolStripMenuItem("SYSTEM READINESS (v3.1)") { Enabled = false, Font = new Font(Font, FontStyle.Bold) });
        pop.Items.Add(new ToolStripSeparator());

        foreach (ReadinessItem it in items)
        {
            string prefix = it.Good ? "●" : "○";
            pop.Items.Add(new ToolStripMenuItem($"{prefix} {it.Label}: {it.Value}")
            {
                Enabled = false,
                ForeColor = it.Good ? Color.FromArgb(0x3E, 0xE6, 0xA0) : Color.FromArgb(0xFF, 0xA8, 0x3A),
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
#endregion  // Private methods
