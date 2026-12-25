# Audio Studio — Open-Source Nahimic Replacement for MSI Laptops

**Audio Studio** (built into **MSI GF63 Tuner `v2.9.0+`**) replaces bloated OEM audio suites like Nahimic (**~28–33% `audiodg.exe` CPU**, 30+ DLLs, DXGI hooks, telemetry) with a clean, **<1–5% CPU** open-source DSP pipeline powered by **Equalizer APO**.

## Benchmark (MSI Thin GF63 12HW / `MS-16R7`)

| Metric | Nahimic (`NahimicService` ON) | Audio Studio (`Equalizer APO`) |
|---|---|---|
| `audiodg.exe` live CPU | **~28–33%** (`1,137 s` / hr) | **~1–5%** |
| Background daemons | `NahimicService`, `Svc64`, `Svc32`, `APO4Volume`, `Nahimic3` | **None** |
| DXGI / game hooking | Yes (`SonicMapperGfxDaemonModule`) | **None** |
| Telemetry | `ns-sentry-db` | **None** |

## 6-Stage DSP Pipeline

1. **Excursion Protection High-Pass (`HPQ 75 Hz`)** — removes sub-bass tiny laptop drivers cannot move, stopping cone rattle and muddiness.
2. **Optional Psychoacoustic Bass (`PsychoBass` VST2)** — synthesizes missing-fundamental harmonics (`120–240 Hz`) when `PsychoBass64.dll` is installed.
3. **Chassis Acoustic Correction + 10-Band EQ** — warm `140/280 Hz` punch, `−1.5 dB @ 700 Hz` anti-boxiness scoop, `2.4 kHz` vocal presence, `5.5 kHz` air shelf.
4. **Mode-Aware Spatial Widening (`SPK` / `HP`)**:
   - **`SPK` (Built-in speakers)**: subtle `≤1.28×` widening (keeps center vocals/bass solid) + clamps `32/64 Hz` EQ boosts.
   - **`HP` (Headphones / Earbuds)**: full `32–16000 Hz` sub-bass + wide `≤1.85×` Mid/Side surround.
   - **Auto-Switch (`Auto SPK/HP`)**: detects default output changes (e.g., connecting Bluetooth earbuds) and switches DSP modes automatically.
5. **Optional Brickwall Limiter / Volume Stabilizer (`LoudMax64.dll`)** — auto-detected and hooked cleanly if present.
6. **Master `ON` / `OFF` Bypass** — instant raw A/B test without losing any slider or preset.

## Quick Setup (1-Time)

Run [`audio-setup.ps1`](audio-setup.ps1) (or click **`GET EqAPO`** inside the **`♪ AUDIO`** tab):

1. Install **[Equalizer APO](https://sourceforge.net/projects/equalizerapo/)** (GPL-2.0+, ~1 MB, signed).
2. In Equalizer APO **`DeviceSelector.exe`** (formerly `Configurator.exe`), check **`Speakers (Realtek(R) Audio)`** (and optionally your headphones).
3. Click **`STOP NAHIMIC`** in **`♪ AUDIO`** and reboot once so Windows unloads the old Nahimic APO from `audiodg.exe`.
4. *(Optional)* Drop these external plugins into `C:\Program Files\EqualizerAPO\VSTPlugins\` (or `plugins\`) — Audio Studio auto-detects them:
   - **`LoudMax64.dll`** (brickwall limiter / Volume Stabilizer) — https://loudmax.blogspot.com/
   - **`PsychoBass64.dll`** (psychoacoustic missing-fundamental bass) — https://github.com/FireDragon761138/PsychoBass

*(Note: We do **not** vendor any proprietary A-Volute/Nahimic DLLs or closed-source plugin binaries in this repository.)*

## Contributing a Profile for Your MSI Laptop

Add a JSON file under [`Configs-Audio/`](Configs-Audio/) named after your SMBIOS baseboard ID (check via `(Get-CimInstance Win32_BaseBoard).Product`):

```json
{
  "boardId": "MS-16R7",
  "marketingName": "MSI Thin GF63 12HW",
  "notes": "Short tuning summary",
  "speakerDsp": {
    "highPassHz": 75,
    "bodyLowHz": 140,
    "bodyMidHz": 280,
    "bodyMidGainDb": 1.0,
    "boxCutHz": 700,
    "boxCutGainDb": -1.2,
    "vocalHz": 2400,
    "airHz": 5500,
    "maxWidening": 0.20
  },
  "headphoneDsp": {
    "bassShelfHz": 105,
    "vocalHz": 2200,
    "airHz": 6500,
    "maxWidening": 0.85
  }
}
```

Open a PR and Audio Studio will auto-load it on matching hardware!
