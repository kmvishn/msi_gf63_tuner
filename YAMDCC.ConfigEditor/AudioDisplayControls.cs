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
using System.ServiceProcess;
using System.Text;
using System.Threading.Tasks;
using YAMDCC.Common;

namespace YAMDCC.ConfigEditor;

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
    public bool SpeakerMode { get; set; } = true; // true = GF63 built-in speakers, false = headphones
    public string PresetName { get; set; } = "Music • Dynamic";
    public double VolumeBoostDb { get; set; } = 3.0;
    public double BassDb { get; set; } = 4.0;
    public double VocalsDb { get; set; } = 2.0;
    public double TrebleDb { get; set; } = 3.5;
    public int SurroundPercent { get; set; } = 20;
    public bool SafePreamp { get; set; }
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
/// Full Nahimic-replacement Audio Studio backend powered by Equalizer APO
/// (~0.2-5% CPU inside audiodg.exe, zero DXGI hook, zero background daemon).
///
/// Mirrors the real audio-processing stages inside Nahimic:
///   1. Speaker high-pass protection (75 Hz HPQ in Speaker mode)
///   2. Chassis acoustic correction (140/280 Hz body, -1.5 dB @ 700 Hz scoop)
///   3. Tone controls (Bass, Vocals, Treble) + 10-band Graphic EQ
///   4. Mode-aware Surround widening (subtle speaker-safe vs full headphone M/S)
///   5. Optional LoudMax VST2 brickwall limiter / Volume Stabilizer auto-hook
/// </summary>
internal static class AudioDisplayControls
{
    public static readonly int[] FreqBands = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    public static readonly string[] FreqLabels = ["32", "64", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    // 10-band curves derived from the MSI Thin GF63 12HW Nahimic presets,
    // tuned with punchy laptop-friendly volume boost and tone defaults.
    public static readonly IReadOnlyList<EqPreset> Presets =
    [
        new() { Name = "Flat (Bypass)",        VolumeBoostDb = 0, BassDb = 0,  VocalsDb = 0, TrebleDb = 0,   SurroundPercent = 0,  GainsDb = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0] },
        new() { Name = "GF63 • Punch",         VolumeBoostDb = 3, BassDb = 5,  VocalsDb = 2.5, TrebleDb = 4, SurroundPercent = 20, GainsDb = [0, 0, 2, 1, -1, 0, 1, 2, 3, 2] },
        new() { Name = "Music • Dynamic",      VolumeBoostDb = 3, BassDb = 4,  VocalsDb = 2, TrebleDb = 3.5, SurroundPercent = 25, GainsDb = [1, 5, 2, -2, -2, 0, 0, 1, 5, 2] },
        new() { Name = "Music • Heavy Bass",   VolumeBoostDb = 3, BassDb = 7,  VocalsDb = 1, TrebleDb = 2.5, SurroundPercent = 20, GainsDb = [2, 7, 5, 0, -1, 0, 0, 0, 2, 1] },
        new() { Name = "Music • Brilliant",    VolumeBoostDb = 3, BassDb = 1,  VocalsDb = 2, TrebleDb = 5,   SurroundPercent = 25, GainsDb = [0, 0, -1, -2, -2, 0, 1, 4, 6, 2] },
        new() { Name = "Music • Vocals",       VolumeBoostDb = 3, BassDb = 0,  VocalsDb = 5, TrebleDb = 2.5, SurroundPercent = 15, GainsDb = [-3, -3, -2, 1, 3, 4, 5, 3, 3, 1] },
        new() { Name = "Movie • Immersion",    VolumeBoostDb = 4, BassDb = 4,  VocalsDb = 3, TrebleDb = 3,   SurroundPercent = 65, GainsDb = [1, 4, 5, 0, -2, -1, 0, 3, 5, 3] },
        new() { Name = "Movie • Dialogues",    VolumeBoostDb = 4, BassDb = 0,  VocalsDb = 6, TrebleDb = 2,   SurroundPercent = 20, GainsDb = [-3, -3, -1, 1, 3, 4, 5, 3, 3, 1] },
        new() { Name = "Gaming • Atmospheric", VolumeBoostDb = 4, BassDb = 5,  VocalsDb = 2, TrebleDb = 3,   SurroundPercent = 75, GainsDb = [3, 8, 6, -1, -1, 0, 0, 1, 2, 3] },
        new() { Name = "Gaming • Fast-paced",  VolumeBoostDb = 4, BassDb = 2,  VocalsDb = 3, TrebleDb = 5,   SurroundPercent = 60, GainsDb = [-6, -1, 3, 1, 0, 0, 1, 5, 6, 5] },
        new() { Name = "Gaming • FPS Comp",    VolumeBoostDb = 4, BassDb = -1, VocalsDb = 4, TrebleDb = 5,   SurroundPercent = 80, GainsDb = [-10, -2, 6, 4, 0, -1, 2, 3, 2, 0] },
        new() { Name = "Gaming • Racing",      VolumeBoostDb = 4, BassDb = 5,  VocalsDb = 1, TrebleDb = 4,   SurroundPercent = 55, GainsDb = [1, 6, 7, 1, 0, 0, 0, 0, 3, 6] },
    ];

    private const string EqApoConfigDir = @"C:\Program Files\EqualizerAPO\config";
    private const string EqIncludeFile = "msi_gf63_tuner_eq.txt";
    private const string IncludeDirective = "Include: " + EqIncludeFile;
    private const string NahimicServiceName = "NahimicService";
    private static readonly string[] NahimicHookProcs = ["NahimicSvc64", "NahimicSvc32", "NahimicAPO4Volume"];
    private static readonly string[] LoudMaxPaths =
    [
        @"C:\Program Files\EqualizerAPO\plugins\LoudMax64.dll",
        @"C:\Program Files\VstPlugins\LoudMax64.dll",
    ];
    private static readonly string StateFilePath = Path.Combine(Paths.Data, "audio_studio.ini");

    private const string DwmKeyPath = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string MpoValueName = "OverlayTestMode";
    private const int MpoDisableValue = 5;

    public static bool IsEqualizerApoInstalled() => Directory.Exists(EqApoConfigDir);

    public static string FindLoudMaxPath() =>
        LoudMaxPaths.FirstOrDefault(File.Exists);

    public static double ComputeEffectivePreampDb(AudioStudioState state)
    {
        if (state is null || !state.Enabled)
        {
            return 0.0;
        }
        if (!state.SafePreamp)
        {
            return Math.Round(Math.Max(-12.0, Math.Min(12.0, state.VolumeBoostDb)), 1);
        }

        double maxEq = 0.0;
        int startBand = state.SpeakerMode ? 2 : 0; // ignore sub-bass 32/64 Hz in Speaker mode
        for (int i = startBand; i < state.EqBands.Length; i++)
        {
            if (state.EqBands[i] > maxEq) maxEq = state.EqBands[i];
        }
        double maxTone = Math.Max(0, Math.Max(state.BassDb, Math.Max(state.VocalsDb, state.TrebleDb)));
        double compensation = (maxEq * 0.35) + (maxTone * 0.25);
        double effective = state.VolumeBoostDb - compensation;
        return Math.Round(Math.Max(-12.0, Math.Min(12.0, effective)), 1);
    }

    public static string BuildEqApoConfig(AudioStudioState state)
    {
        StringBuilder sb = new();
        if (state is null || !state.Enabled)
        {
            sb.AppendLine("# MSI GF63 Tuner Audio Studio: OFF (Master Bypass)");
            return sb.ToString();
        }

        string modeLabel = state.SpeakerMode ? "SPEAKERS" : "HEADPHONES";
        sb.Append("# Preset: ").Append(state.PresetName).Append(" [").Append(modeLabel).AppendLine("]");
        sb.AppendLine("# Generated by MSI GF63 Tuner Audio Studio (Equalizer APO)");

        double preamp = ComputeEffectivePreampDb(state);
        if (Math.Abs(preamp) >= 0.05)
        {
            sb.Append("Preamp: ")
              .Append(preamp.ToString("0.0", CultureInfo.InvariantCulture))
              .AppendLine(" dB");
        }

        if (state.SpeakerMode)
        {
            // Laptop speaker DSP pipeline (prevents hollow M/S & sub-bass rattle):
            // 1. High-pass protection below 75 Hz
            sb.AppendLine("Filter: ON HPQ Fc 75 Hz Q 0.707");
            // 2. Warm punch at 140 Hz + chassis body at 280 Hz
            double punch140 = Math.Max(-4.0, Math.Min(10.0, state.BassDb));
            if (Math.Abs(punch140) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc 140 Hz Gain ")
                  .Append(punch140.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.0");
            }
            sb.AppendLine("Filter: ON PK Fc 280 Hz Gain 1.5 dB Q 1.2");
            // 3. Anti-boxiness mid scoop (removes plastic chassis resonance)
            sb.AppendLine("Filter: ON PK Fc 700 Hz Gain -1.5 dB Q 1.2");
            // 4. Vocal clarity & air shelf
            if (Math.Abs(state.VocalsDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc 2400 Hz Gain ")
                  .Append(state.VocalsDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.0");
            }
            if (Math.Abs(state.TrebleDb) >= 0.05)
            {
                sb.Append("Filter: ON HS Fc 5500 Hz Gain ")
                  .Append(state.TrebleDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
            // 5. Speaker-safe subtle widening (capped at 1.28 so center vocals/bass stay solid)
            if (state.SurroundPercent > 0)
            {
                double width = 1.0 + (Math.Min(100, state.SurroundPercent) / 100.0) * 0.28;
                string wStr = width.ToString("0.00", CultureInfo.InvariantCulture);
                sb.AppendLine("Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R");
                sb.Append("Copy: L=M+").Append(wStr).Append("*S R=M-").Append(wStr).AppendLine("*S");
            }
        }
        else
        {
            // Headphone DSP pipeline (full sub-bass + wide Mid/Side soundstage)
            if (state.SurroundPercent > 0)
            {
                double width = 1.0 + (Math.Min(100, state.SurroundPercent) / 100.0) * 0.85;
                string wStr = width.ToString("0.00", CultureInfo.InvariantCulture);
                sb.AppendLine("Copy: M=0.5*L+0.5*R S=0.5*L-0.5*R");
                sb.Append("Copy: L=M+").Append(wStr).Append("*S R=M-").Append(wStr).AppendLine("*S");
            }
            if (Math.Abs(state.BassDb) >= 0.05)
            {
                sb.Append("Filter: ON LS Fc 105 Hz Gain ")
                  .Append(state.BassDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
            if (Math.Abs(state.VocalsDb) >= 0.05)
            {
                sb.Append("Filter: ON PK Fc 2200 Hz Gain ")
                  .Append(state.VocalsDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB Q 1.1");
            }
            if (Math.Abs(state.TrebleDb) >= 0.05)
            {
                sb.Append("Filter: ON HS Fc 6500 Hz Gain ")
                  .Append(state.TrebleDb.ToString("0.0", CultureInfo.InvariantCulture))
                  .AppendLine(" dB");
            }
        }

        // 10-band Graphic EQ (in Speaker mode, zero out 32/64 Hz boosts so small drivers stay clean)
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

        // Optional brickwall limiter / Volume Stabilizer if LoudMax VST2 is installed.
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
                    // Strip Equalizer APO's default sample attenuation and 20 Hz boost
                    // so our Audio Studio presets don't get cut by -6 dB or muddied.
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
                Message = $"LIVE [{mode}] • {state.PresetName}",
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
                        state.Enabled = !string.Equals(val, "0", StringComparison.Ordinal) &&
                            !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "SpeakerMode":
                        state.SpeakerMode = !string.Equals(val, "0", StringComparison.Ordinal) &&
                            !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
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
                        state.SafePreamp = !string.Equals(val, "0", StringComparison.Ordinal) &&
                            !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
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
                    disabled = startVal == 4; // SERVICE_DISABLED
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

                // Clear lingering companion hook processes so audiodg.exe releases Nahimic APO cleanly.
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
