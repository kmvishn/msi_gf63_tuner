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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.ServiceProcess;
using System.Text;
using System.Threading.Tasks;
using YAMDCC.Common;

namespace YAMDCC.ConfigEditor;

[DataContract]
internal sealed class SpeakerDspProfile
{
    [DataMember(Name = "highPassHz")] public int HighPassHz { get; set; } = 75;
    [DataMember(Name = "bodyLowHz")] public int BodyLowHz { get; set; } = 140;
    [DataMember(Name = "bodyMidHz")] public int BodyMidHz { get; set; } = 280;
    [DataMember(Name = "bodyMidGainDb")] public double BodyMidGainDb { get; set; } = 1.0;
    [DataMember(Name = "boxCutHz")] public int BoxCutHz { get; set; } = 700;
    [DataMember(Name = "boxCutGainDb")] public double BoxCutGainDb { get; set; } = -1.2;
    [DataMember(Name = "vocalHz")] public int VocalHz { get; set; } = 2400;
    [DataMember(Name = "airHz")] public int AirHz { get; set; } = 5500;
    [DataMember(Name = "maxWidening")] public double MaxWidening { get; set; } = 0.20;
}

[DataContract]
internal sealed class HeadphoneDspProfile
{
    [DataMember(Name = "bassShelfHz")] public int BassShelfHz { get; set; } = 105;
    [DataMember(Name = "vocalHz")] public int VocalHz { get; set; } = 2200;
    [DataMember(Name = "airHz")] public int AirHz { get; set; } = 6500;
    [DataMember(Name = "maxWidening")] public double MaxWidening { get; set; } = 0.85;
}

[DataContract]
internal sealed class ChassisAudioProfile
{
    [DataMember(Name = "boardId")] public string BoardId { get; set; } = "MS-16R7";
    [DataMember(Name = "marketingName")] public string MarketingName { get; set; } = "MSI Thin GF63 12HW";
    [DataMember(Name = "notes")] public string Notes { get; set; } = "";
    [DataMember(Name = "speakerDsp")] public SpeakerDspProfile SpeakerDsp { get; set; } = new();
    [DataMember(Name = "headphoneDsp")] public HeadphoneDspProfile HeadphoneDsp { get; set; } = new();
}

internal sealed class EqApoHealthReport
{
    public bool Installed { get; set; }
    public bool Attached { get; set; }
    public bool NahimicConflict { get; set; }
    public bool HasLoudMax { get; set; }
    public bool HasPsychoBass { get; set; }
    public string ActiveEndpoint { get; set; } = "";

    public string FormatTooltip()
    {
        StringBuilder sb = new();
        sb.Append("Equalizer APO: ").AppendLine(Installed ? "Installed" : "Missing");
        sb.Append("Endpoint attached: ").AppendLine(Attached ? "Yes" : "No (run DeviceSelector.exe)");
        if (!string.IsNullOrEmpty(ActiveEndpoint))
        {
            sb.Append("Default output: ").AppendLine(ActiveEndpoint);
        }
        sb.Append("Nahimic conflict: ").AppendLine(NahimicConflict ? "YES (double-processing!)" : "None");
        sb.Append("VST2 PsychoBass: ").AppendLine(HasPsychoBass ? "Active" : "Not installed");
        sb.Append("VST2 LoudMax64: ").Append(HasLoudMax ? "Active" : "Not installed");
        return sb.ToString();
    }
}

internal sealed class EqPreset
{
    public string Name { get; set; } = "";
    public double[] GainsDb { get; set; } = new double[10];
    public double VolumeBoostDb { get; set; }
    public double BassDb { get; set; }
    public double VocalsDb { get; set; }
    public double TrebleDb { get; set; }
    public int SurroundPercent { get; set; }
    public override string ToString() => Name;
}

internal sealed class AudioStudioState
{
    public bool Enabled { get; set; } = true;
    public bool SpeakerMode { get; set; } = true; // true = built-in speakers, false = headphones
    public bool AutoSwitchMode { get; set; } = true;
    public string PresetName { get; set; } = "GF63 • Punch";
    public double VolumeBoostDb { get; set; }
    public double BassDb { get; set; }
    public double VocalsDb { get; set; }
    public double TrebleDb { get; set; }
    public int SurroundPercent { get; set; } = 15;
    public bool SafePreamp { get; set; } = true;
    public double[] EqBands { get; set; } = new double[10];

    public void ApplyPreset(EqPreset preset)
    {
        PresetName = preset.Name;
        VolumeBoostDb = preset.VolumeBoostDb;
        BassDb = preset.BassDb;
        VocalsDb = preset.VocalsDb;
        TrebleDb = preset.TrebleDb;
        SurroundPercent = preset.SurroundPercent;
        for (int i = 0; i < 10 && i < preset.GainsDb.Length; i++)
        {
            EqBands[i] = preset.GainsDb[i];
        }
    }
}

internal sealed class NahimicStatus
{
    public bool Installed { get; set; }
    public bool Running { get; set; }
    public bool Disabled { get; set; }
}

/// <summary>
/// Full open-source Nahimic-replacement Audio Studio backend powered by
/// Equalizer APO (~1-5% CPU inside audiodg.exe, zero DXGI hook, zero daemon).
/// Supports community per-board chassis profiles (Configs-Audio/*.json),
/// automatic SPK/HP switching, Equalizer APO health verification, and
/// auto-hooked external VST2 plugins (PsychoBass + LoudMax64).
/// </summary>
internal static class AudioDisplayControls
{
    public static readonly int[] FreqBands = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    public static readonly string[] FreqLabels = ["32", "64", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    // Presets store their full tonal curve in GainsDb[] only; tone sliders (Vol/Bass/Vocals/Treble)
    // remain at 0 dB as clean relative user trims so filters never double-stack and clip.
    public static readonly IReadOnlyList<EqPreset> Presets =
    [
        new() { Name = "Flat (Bypass)",        VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 0,  GainsDb = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0] },
        new() { Name = "GF63 • Punch",         VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 15, GainsDb = [0, 0, 2.5, 1.0, -1.0, 0, 1.5, 2.0, 2.5, 1.5] },
        new() { Name = "Music • Dynamic",      VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 15, GainsDb = [1.0, 2.5, 2.0, -1.0, -1.5, 0, 0.5, 1.5, 3.0, 1.5] },
        new() { Name = "Music • Heavy Bass",   VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 10, GainsDb = [2.0, 4.0, 3.0, 0.5, -1.0, -0.5, 0, 0.5, 1.5, 1.0] },
        new() { Name = "Music • Brilliant",    VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 15, GainsDb = [0, 0, -0.5, -1.0, -1.5, 0, 1.0, 2.5, 3.5, 2.0] },
        new() { Name = "Music • Vocals",       VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 10, GainsDb = [-1.5, -1.5, -1.0, 0.5, 2.0, 2.5, 3.0, 2.0, 1.5, 0.5] },
        new() { Name = "Movie • Immersion",    VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 40, GainsDb = [1.0, 2.5, 2.5, 0, -1.0, -0.5, 1.0, 2.0, 2.5, 1.5] },
        new() { Name = "Movie • Dialogues",    VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 10, GainsDb = [-2.0, -1.5, -0.5, 1.0, 2.0, 2.5, 3.5, 2.0, 1.5, 0.5] },
        new() { Name = "Gaming • Atmospheric", VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 50, GainsDb = [1.5, 3.5, 3.0, -0.5, -1.0, 0, 0.5, 1.0, 1.5, 2.0] },
        new() { Name = "Gaming • Fast-paced",  VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 40, GainsDb = [-3.0, -0.5, 2.0, 1.0, 0, 0, 1.0, 2.5, 3.0, 2.0] },
        new() { Name = "Gaming • FPS Comp",    VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 55, GainsDb = [-5.0, -1.0, 3.0, 2.0, 0, -0.5, 2.0, 2.5, 2.0, 0] },
        new() { Name = "Gaming • Racing",      VolumeBoostDb = 0, BassDb = 0, VocalsDb = 0, TrebleDb = 0, SurroundPercent = 35, GainsDb = [1.0, 3.0, 3.5, 1.0, 0, 0, 0.5, 0.5, 2.0, 3.0] },
    ];

    private const string EqApoConfigDir = @"C:\Program Files\EqualizerAPO\config";
    private const string EqApoClsid = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}";
    private const string EqIncludeFile = "msi_gf63_tuner_eq.txt";
    private const string IncludeDirective = "Include: " + EqIncludeFile;
    private const string NahimicServiceName = "NahimicService";
    private static readonly string[] NahimicHookProcs = ["NahimicSvc64", "NahimicSvc32", "NahimicAPO4Volume"];
    private static readonly string[] LoudMaxPaths =
    [
        @"C:\Program Files\EqualizerAPO\VSTPlugins\LoudMax64.dll",
        @"C:\Program Files\EqualizerAPO\plugins\LoudMax64.dll",
        @"C:\Program Files\VstPlugins\LoudMax64.dll",
    ];
    private static readonly string[] PsychoBassPaths =
    [
        @"C:\Program Files\EqualizerAPO\VSTPlugins\PsychoBass64.dll",
        @"C:\Program Files\EqualizerAPO\VSTPlugins\PsychoBass.dll",
        @"C:\Program Files\EqualizerAPO\plugins\PsychoBass64.dll",
        @"C:\Program Files\EqualizerAPO\plugins\PsychoBass.dll",
        @"C:\Program Files\VstPlugins\PsychoBass64.dll",
        @"C:\Program Files\VstPlugins\PsychoBass.dll",
    ];
    private static readonly string[] HeadphoneKeywords =
    [
        "headphone", "headset", "earbud", "buds", "airpod", "earphone", "bluetooth", "hands-free",
    ];
    private static readonly string StateFilePath = Path.Combine(Paths.Data, "audio_studio.ini");

    private const string DwmKeyPath = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string MpoValueName = "OverlayTestMode";
    private const int MpoDisableValue = 5;

    private static ChassisAudioProfile s_cachedProfile;

    public static ChassisAudioProfile ActiveProfile => s_cachedProfile ??= LoadActiveBoardProfile();

    public static string ReadBaseBoardId()
    {
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT Product FROM Win32_BaseBoard");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string prod = (obj["Product"] as string ?? "").Trim();
                    if (!string.IsNullOrEmpty(prod))
                    {
                        return prod;
                    }
                }
            }
        }
        catch { }
        return "MS-16R7";
    }

    public static ChassisAudioProfile LoadActiveBoardProfile(string boardIdOverride = null)
    {
        string boardId = string.IsNullOrWhiteSpace(boardIdOverride) ? ReadBaseBoardId() : boardIdOverride.Trim();
        string[] searchDirs =
        [
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs-Audio"),
            Path.Combine(Paths.Data, "Configs-Audio"),
        ];

        foreach (string dir in searchDirs)
        {
            string file = Path.Combine(dir, $"{boardId}.json");
            if (!File.Exists(file))
            {
                continue;
            }
            try
            {
                using FileStream fs = File.OpenRead(file);
                DataContractJsonSerializer ser = new(typeof(ChassisAudioProfile));
                if (ser.ReadObject(fs) is ChassisAudioProfile loaded)
                {
                    loaded.SpeakerDsp ??= new SpeakerDspProfile();
                    loaded.HeadphoneDsp ??= new HeadphoneDspProfile();
                    return loaded;
                }
            }
            catch { }
        }

        return new ChassisAudioProfile { BoardId = boardId };
    }

    public static bool IsEqualizerApoInstalled() => Directory.Exists(EqApoConfigDir);

    public static string FindLoudMaxPath() => LoudMaxPaths.FirstOrDefault(File.Exists);

    public static string FindPsychoBassPath() => PsychoBassPaths.FirstOrDefault(File.Exists);

    public static bool IsHeadphoneEndpoint(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return false;
        }
        for (int i = 0; i < HeadphoneKeywords.Length; i++)
        {
            if (deviceName.IndexOf(HeadphoneKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private sealed class MMDeviceEnumeratorComObject { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, out IntPtr ppInterface);

        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
    }

    private static string GetDefaultPlaybackEndpointGuid()
    {
        object enumeratorObj = null;
        IMMDevice device = null;
        try
        {
            enumeratorObj = new MMDeviceEnumeratorComObject();
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)enumeratorObj;
            // eRender = 0, eMultimedia = 1
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device is null)
            {
                return "";
            }
            if (device.GetId(out string id) != 0 || string.IsNullOrEmpty(id))
            {
                return "";
            }
            int braceIdx = id.LastIndexOf('{');
            return braceIdx >= 0 ? id.Substring(braceIdx) : id;
        }
        catch
        {
            return "";
        }
        finally
        {
            if (device is not null) Marshal.ReleaseComObject(device);
            if (enumeratorObj is not null) Marshal.ReleaseComObject(enumeratorObj);
        }
    }

    private static string FormatEndpointName(RegistryKey devKey)
    {
        using RegistryKey props = devKey?.OpenSubKey("Properties");
        if (props is null) return "";
        string name = props.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string ?? "";
        string desc = props.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string ?? "";
        return string.IsNullOrEmpty(desc) ? name : $"{name} ({desc})";
    }

    public static string GetDefaultPlaybackDeviceName()
    {
        try
        {
            using RegistryKey renderKey = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
            if (renderKey is null) return "";

            string defaultGuid = GetDefaultPlaybackEndpointGuid();
            if (!string.IsNullOrEmpty(defaultGuid))
            {
                using RegistryKey defaultKey = renderKey.OpenSubKey(defaultGuid);
                if (defaultKey is not null)
                {
                    string exact = FormatEndpointName(defaultKey);
                    if (!string.IsNullOrEmpty(exact)) return exact;
                }
            }

            foreach (string sub in renderKey.GetSubKeyNames())
            {
                using RegistryKey devKey = renderKey.OpenSubKey(sub);
                if (devKey is null || devKey.GetValue("DeviceState") is not int state || state != 1)
                {
                    continue;
                }
                string full = FormatEndpointName(devKey);
                if (!string.IsNullOrEmpty(full)) return full;
            }
            return "";
        }
        catch { return ""; }
    }

    private static bool IsEqApoAttachedToKey(RegistryKey devKey)
    {
        using RegistryKey fx = devKey?.OpenSubKey("FxProperties");
        if (fx is null) return false;
        string f5 = fx.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5") as string ?? "";
        string f6 = fx.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6") as string ?? "";
        string f7 = fx.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7") as string ?? "";
        return string.Equals(f5, EqApoClsid, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(f6, EqApoClsid, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(f7, EqApoClsid, StringComparison.OrdinalIgnoreCase);
    }

    public static EqApoHealthReport CheckEqApoHealth()
    {
        bool installed = IsEqualizerApoInstalled();
        bool attached = false;
        if (installed)
        {
            try
            {
                using RegistryKey renderKey = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
                if (renderKey is not null)
                {
                    string defaultGuid = GetDefaultPlaybackEndpointGuid();
                    if (!string.IsNullOrEmpty(defaultGuid))
                    {
                        using RegistryKey defaultKey = renderKey.OpenSubKey(defaultGuid);
                        attached = IsEqApoAttachedToKey(defaultKey);
                    }
                    else
                    {
                        foreach (string sub in renderKey.GetSubKeyNames())
                        {
                            using RegistryKey devKey = renderKey.OpenSubKey(sub);
                            if (devKey is null || devKey.GetValue("DeviceState") is not int st || st != 1)
                            {
                                continue;
                            }
                            if (IsEqApoAttachedToKey(devKey))
                            {
                                attached = true;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        NahimicStatus nah = GetNahimicStatus();
        return new EqApoHealthReport
        {
            Installed = installed,
            Attached = attached,
            NahimicConflict = nah.Running,
            HasLoudMax = !string.IsNullOrEmpty(FindLoudMaxPath()),
            HasPsychoBass = !string.IsNullOrEmpty(FindPsychoBassPath()),
            ActiveEndpoint = GetDefaultPlaybackDeviceName(),
        };
    }

    public static double ComputeEffectivePreampDb(AudioStudioState state, ChassisAudioProfile profile = null)
    {
        if (state is null || !state.Enabled)
        {
            return 0.0;
        }
        if (!state.SafePreamp)
        {
            return Math.Round(Math.Max(-12.0, Math.Min(12.0, state.VolumeBoostDb)), 1);
        }

        ChassisAudioProfile prof = profile ?? ActiveProfile;
        SpeakerDspProfile spk = prof.SpeakerDsp ?? new SpeakerDspProfile();
        HeadphoneDspProfile hp = prof.HeadphoneDsp ?? new HeadphoneDspProfile();

        double Band(int i) => (state.EqBands is not null && i < state.EqBands.Length) ? state.EqBands[i] : 0.0;
        double lowEq = state.SpeakerMode ? Band(2) : Math.Max(Band(0), Math.Max(Band(1), Band(2)));
        double midEq = Math.Max(Band(3), Math.Max(Band(4), Band(5)));
        double vocalEq = Math.Max(Band(6), Band(7));
        double airEq = Math.Max(Band(7), Math.Max(Band(8), Band(9)));

        double bodyMid = state.SpeakerMode ? Math.Max(0.0, spk.BodyMidGainDb) : 0.0;
        double lowPeak = state.BassDb + lowEq;
        double midPeak = bodyMid + midEq;
        double vocalPeak = state.VocalsDb + vocalEq;
        double airPeak = state.TrebleDb + airEq;

        double eqPeak = Math.Max(0.0, Math.Max(Math.Max(lowPeak, midPeak), Math.Max(vocalPeak, airPeak)));
        double maxW = state.SpeakerMode ? spk.MaxWidening : hp.MaxWidening;
        double widenHeadroom = state.SurroundPercent > 0
            ? (Math.Min(100, state.SurroundPercent) / 100.0) * maxW * 1.5
            : 0.0;

        bool hasLimiter = !string.IsNullOrEmpty(FindLoudMaxPath());
        double effective;
        if (hasLimiter)
        {
            // With LoudMax64 brickwall limiter active, allow user volume boost while trimming heavy EQ peaks.
            effective = state.VolumeBoostDb - (eqPeak * 0.4);
            return Math.Round(Math.Max(-12.0, Math.Min(12.0, effective)), 1);
        }

        // Without a limiter, guarantee worst-case peak stays <= -0.5 dBFS (or 0.0 dBFS when completely flat).
        double safetyMargin = (eqPeak > 0.05 || widenHeadroom > 0.05) ? 0.5 : 0.0;
        double maxSafePreamp = -(eqPeak + widenHeadroom + safetyMargin);
        effective = Math.Min(maxSafePreamp, state.VolumeBoostDb - (eqPeak + widenHeadroom + safetyMargin));
        return Math.Round(Math.Max(-15.0, Math.Min(0.0, effective)), 1);
    }

    public static string BuildEqApoConfig(AudioStudioState state, ChassisAudioProfile profile = null)
    {
        StringBuilder sb = new();
        if (state is null || !state.Enabled)
        {
            sb.AppendLine("# MSI GF63 Tuner Audio Studio: OFF (Master Bypass)");
            return sb.ToString();
        }

        ChassisAudioProfile prof = profile ?? ActiveProfile;
        SpeakerDspProfile spk = prof.SpeakerDsp ?? new SpeakerDspProfile();
        HeadphoneDspProfile hp = prof.HeadphoneDsp ?? new HeadphoneDspProfile();

        string modeLabel = state.SpeakerMode ? "SPEAKERS" : "HEADPHONES";
        sb.Append("# Preset: ").Append(state.PresetName)
          .Append(" [").Append(modeLabel)
          .Append(" • ").Append(prof.BoardId).AppendLine("]");
        sb.AppendLine("# Generated by MSI GF63 Tuner Audio Studio (Equalizer APO)");

        double preamp = ComputeEffectivePreampDb(state, prof);
        if (Math.Abs(preamp) >= 0.05)
        {
            sb.Append("Preamp: ")
              .Append(preamp.ToString("0.0", CultureInfo.InvariantCulture))
              .AppendLine(" dB");
        }

        if (state.SpeakerMode)
        {
            sb.Append("Filter: ON HPQ Fc ").Append(spk.HighPassHz.ToString(CultureInfo.InvariantCulture))
              .AppendLine(" Hz Q 0.707");

            string psycho = FindPsychoBassPath();
            if (!string.IsNullOrEmpty(psycho) && state.BassDb > 0)
            {
                sb.Append("VSTPlugin: Library \"").Append(psycho).AppendLine("\"");
            }

            double punch = Math.Max(-4.0, Math.Min(10.0, state.BassDb));
            if (Math.Abs(punch) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc ").Append(spk.BodyLowHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(punch.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.0");
            }
            if (Math.Abs(spk.BodyMidGainDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc ").Append(spk.BodyMidHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(spk.BodyMidGainDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.2");
            }
            if (Math.Abs(spk.BoxCutGainDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc ").Append(spk.BoxCutHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(spk.BoxCutGainDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.2");
            }
            if (Math.Abs(state.VocalsDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc ").Append(spk.VocalHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(state.VocalsDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.0");
            }
            if (Math.Abs(state.TrebleDb) >= 0.05)
            {
                sb.Append("Filter: ON HS Fc ").Append(spk.AirHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(state.TrebleDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
            if (state.SurroundPercent > 0)
            {
                double width = 1.0 + (Math.Min(100, state.SurroundPercent) / 100.0) * spk.MaxWidening;
                string wStr = width.ToString("0.00", CultureInfo.InvariantCulture);
                sb.AppendLine("Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R");
                sb.Append("Copy: L=M+").Append(wStr).Append("*S R=M-").Append(wStr).AppendLine("*S");
            }
        }
        else
        {
            if (state.SurroundPercent > 0)
            {
                double width = 1.0 + (Math.Min(100, state.SurroundPercent) / 100.0) * hp.MaxWidening;
                string wStr = width.ToString("0.00", CultureInfo.InvariantCulture);
                sb.AppendLine("Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R");
                sb.Append("Copy: L=M+").Append(wStr).Append("*S R=M-").Append(wStr).AppendLine("*S");
            }
            if (Math.Abs(state.BassDb) >= 0.05)
            {
                sb.Append("Filter: ON LS Fc ").Append(hp.BassShelfHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(state.BassDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
            if (Math.Abs(state.VocalsDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc ").Append(hp.VocalHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(state.VocalsDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.1");
            }
            if (Math.Abs(state.TrebleDb) >= 0.05)
            {
                sb.Append("Filter: ON HS Fc ").Append(hp.AirHz.ToString(CultureInfo.InvariantCulture))
                  .Append(" Hz Gain ").Append(state.TrebleDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
        }

        bool anyBand = false;
        for (int i = 0; i < FreqBands.Length && i < state.EqBands.Length; i++)
        {
            double g = (state.SpeakerMode && i < 2 && state.EqBands[i] > 0) ? 0.0 : state.EqBands[i];
            if (Math.Abs(g) >= 0.05) { anyBand = true; break; }
        }
        if (anyBand)
        {
            sb.Append("GraphicEQ:");
            for (int i = 0; i < FreqBands.Length && i < state.EqBands.Length; i++)
            {
                double g = (state.SpeakerMode && i < 2 && state.EqBands[i] > 0) ? 0.0 : state.EqBands[i];
                if (i > 0) sb.Append(';');
                sb.Append(' ')
                  .Append(FreqBands[i].ToString(CultureInfo.InvariantCulture))
                  .Append(' ')
                  .Append(g.ToString("0.0", CultureInfo.InvariantCulture));
            }
            sb.AppendLine();
        }

        string loudMax = FindLoudMaxPath();
        if (!string.IsNullOrEmpty(loudMax))
        {
            sb.Append("VSTPlugin: Library \"").Append(loudMax).AppendLine("\"");
        }

        return sb.ToString();
    }

    public static DeviceToggleResult ApplyState(AudioStudioState state)
    {
        if (state is null)
        {
            return new DeviceToggleResult { Success = false, Message = "No audio state" };
        }

        SaveState(state);

        if (!IsEqualizerApoInstalled())
        {
            return new DeviceToggleResult
            {
                Success = false,
                Message = "Saved — install EqAPO to apply live",
            };
        }

        try
        {
            string eqPath = Path.Combine(EqApoConfigDir, EqIncludeFile);
            string cfgText = BuildEqApoConfig(state);
            UTF8Encoding utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
            File.WriteAllText(eqPath, cfgText, utf8NoBom);

            string mainCfg = Path.Combine(EqApoConfigDir, "config.txt");
            if (File.Exists(mainCfg))
            {
                string[] lines = File.ReadAllLines(mainCfg, Encoding.UTF8);
                bool hasInclude = false;
                List<string> cleaned = new(lines.Length + 1);
                foreach (string line in lines)
                {
                    string trim = line.Trim();
                    if (string.Equals(trim, "Preamp: -6 dB", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trim, "Include: example.txt", StringComparison.OrdinalIgnoreCase) ||
                        trim.StartsWith("GraphicEQ: 25 0; 40 0;", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (trim.IndexOf(EqIncludeFile, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasInclude = true;
                    }
                    cleaned.Add(line);
                }
                if (!hasInclude)
                {
                    cleaned.Add(IncludeDirective);
                }
                File.WriteAllText(mainCfg, string.Join(Environment.NewLine, cleaned) + Environment.NewLine, utf8NoBom);
            }
            else
            {
                File.WriteAllText(mainCfg, IncludeDirective + Environment.NewLine, utf8NoBom);
            }

            if (!state.Enabled)
            {
                return new DeviceToggleResult
                {
                    Success = true,
                    Message = "BYPASSED (RAW AUDIO)",
                };
            }

            string mode = state.SpeakerMode ? "SPK" : "HP";
            return new DeviceToggleResult
            {
                Success = true,
                Message = $"LIVE [{mode} • {ActiveProfile.BoardId}] {state.PresetName}",
            };
        }
        catch (Exception ex)
        {
            return new DeviceToggleResult { Success = false, Message = ex.Message };
        }
    }

    public static AudioStudioState LoadState()
    {
        AudioStudioState state = new();
        state.ApplyPreset(Presets[1]); // default: GF63 • Punch

        if (!File.Exists(StateFilePath))
        {
            return state;
        }

        try
        {
            foreach (string rawLine in File.ReadAllLines(StateFilePath, Encoding.UTF8))
            {
                int eqIdx = rawLine.IndexOf('=');
                if (eqIdx <= 0) continue;
                string key = rawLine.Substring(0, eqIdx).Trim();
                string val = rawLine.Substring(eqIdx + 1).Trim();

                switch (key)
                {
                    case "Enabled":
                        state.Enabled = ParseBool(val);
                        break;
                    case "SpeakerMode":
                        state.SpeakerMode = ParseBool(val);
                        break;
                    case "AutoSwitchMode":
                        state.AutoSwitchMode = ParseBool(val);
                        break;
                    case "Preset":
                        state.PresetName = val;
                        break;
                    case "VolumeBoost":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double vb))
                            state.VolumeBoostDb = Clamp(vb, 0, 12);
                        break;
                    case "Bass":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
                            state.BassDb = Clamp(b, -6, 12);
                        break;
                    case "Vocals":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                            state.VocalsDb = Clamp(v, -6, 10);
                        break;
                    case "Treble":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double t))
                            state.TrebleDb = Clamp(t, -6, 10);
                        break;
                    case "Surround":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sr))
                            state.SurroundPercent = Math.Max(0, Math.Min(100, sr));
                        break;
                    case "SafePreamp":
                        state.SafePreamp = ParseBool(val);
                        break;
                    case "Eq":
                        string[] parts = val.Split(',');
                        for (int i = 0; i < 10 && i < parts.Length; i++)
                        {
                            if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double g))
                                state.EqBands[i] = Clamp(g, -12, 12);
                        }
                        break;
                }
            }
        }
        catch { }

        return state;
    }

    public static void SaveState(AudioStudioState state)
    {
        try
        {
            string dir = Path.GetDirectoryName(StateFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string eqStr = string.Join(",", state.EqBands.Select(g => g.ToString("0.0", CultureInfo.InvariantCulture)));
            string[] lines =
            [
                $"Enabled={(state.Enabled ? "1" : "0")}",
                $"SpeakerMode={(state.SpeakerMode ? "1" : "0")}",
                $"AutoSwitchMode={(state.AutoSwitchMode ? "1" : "0")}",
                $"Preset={state.PresetName}",
                $"VolumeBoost={state.VolumeBoostDb.ToString("0.0", CultureInfo.InvariantCulture)}",
                $"Bass={state.BassDb.ToString("0.0", CultureInfo.InvariantCulture)}",
                $"Vocals={state.VocalsDb.ToString("0.0", CultureInfo.InvariantCulture)}",
                $"Treble={state.TrebleDb.ToString("0.0", CultureInfo.InvariantCulture)}",
                $"Surround={state.SurroundPercent.ToString(CultureInfo.InvariantCulture)}",
                $"SafePreamp={(state.SafePreamp ? "1" : "0")}",
                $"Eq={eqStr}",
            ];
            File.WriteAllLines(StateFilePath, lines, Encoding.UTF8);
        }
        catch { }
    }

    private static bool ParseBool(string val) =>
        !string.Equals(val, "0", StringComparison.Ordinal) &&
        !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);

    private static double Clamp(double val, double min, double max) =>
        val < min ? min : (val > max ? max : val);

    public static void OpenEqualizerApoDownload()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://sourceforge.net/projects/equalizerapo/files/latest/download",
                UseShellExecute = true,
            });
        }
        catch { }
    }

    public static NahimicStatus GetNahimicStatus()
    {
        try
        {
            using ServiceController sc = new(NahimicServiceName);
            ServiceControllerStatus status = sc.Status;
            bool disabled = false;
            try
            {
                using RegistryKey k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{NahimicServiceName}");
                if (k?.GetValue("Start") is int startVal)
                {
                    disabled = startVal == 4;
                }
            }
            catch { }
            return new NahimicStatus
            {
                Installed = true,
                Running = status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending,
                Disabled = disabled,
            };
        }
        catch
        {
            return new NahimicStatus { Installed = false };
        }
    }

    public static Task<DeviceToggleResult> SetNahimicEnabledAsync(bool enable)
    {
        return Task.Run(() =>
        {
            string scExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");
            string startMode = enable ? "auto" : "disabled";

            try
            {
                RunSc(scExe, $"config {NahimicServiceName} start= {startMode}");
                using ServiceController sc = new(NahimicServiceName);
                if (enable)
                {
                    if (sc.Status != ServiceControllerStatus.Running)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(8));
                    }
                    return new DeviceToggleResult { Success = true, Message = "Nahimic ON" };
                }

                if (sc.Status is not ServiceControllerStatus.Stopped and not ServiceControllerStatus.StopPending)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
                }

                foreach (string procName in NahimicHookProcs)
                {
                    foreach (Process p in Process.GetProcessesByName(procName))
                    {
                        using (p)
                        {
                            try { p.Kill(); } catch { }
                        }
                    }
                }
                return new DeviceToggleResult { Success = true, Message = "Nahimic OFF" };
            }
            catch (Exception ex)
            {
                return new DeviceToggleResult { Success = false, Message = ex.Message };
            }
        });
    }

    private static void RunSc(string scExe, string args)
    {
        using Process proc = Process.Start(new ProcessStartInfo
        {
            FileName = scExe,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        proc?.WaitForExit(5000);
    }

    public static bool IsMpoDisabled()
    {
        try
        {
            using RegistryKey k = Registry.LocalMachine.OpenSubKey(DwmKeyPath);
            if (k?.GetValue(MpoValueName) is int val)
            {
                return val == MpoDisableValue;
            }
        }
        catch { }
        return false;
    }

    public static DeviceToggleResult SetMpoDisabled(bool disable)
    {
        try
        {
            using RegistryKey k = Registry.LocalMachine.CreateSubKey(DwmKeyPath, writable: true);
            if (k is null)
            {
                return new DeviceToggleResult { Success = false, Message = "Registry access failed" };
            }

            if (disable)
            {
                k.SetValue(MpoValueName, MpoDisableValue, RegistryValueKind.DWord);
                return new DeviceToggleResult { Success = true, RebootRequired = true, Message = "MPO OFF (reboot)" };
            }

            k.DeleteValue(MpoValueName, throwOnMissingValue: false);
            return new DeviceToggleResult { Success = true, RebootRequired = true, Message = "MPO ON (reboot)" };
        }
        catch (Exception ex)
        {
            return new DeviceToggleResult { Success = false, Message = ex.Message };
        }
    }
}
