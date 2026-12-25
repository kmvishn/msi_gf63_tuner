# MSI GF63 Tuner (`Thin 12HW / MS-16R7`)

A **pure native GDI+**, ultra-lightweight fan control, hardware tuning, system optimization, and telemetry suite built specifically for the **MSI Thin GF63 12HW** (`MS-16R7`) — replacing MSI Center, Afterburner, and RTSS in a single portable executable.

**~950 MB MSI Center bloat → 2.59 MiB single `.exe`. 100% Driverless. Zero WebView2. Zero Kernel Drivers. Zero Injection.**

---

## Screenshots

### v6.2.0 Live Chassis Blueprint Deck (`01 TELEMETRY`)
Matte obsidian & neon crimson precision deck rendered in pure native GDI+ with embedded `iGPU · IRIS Xe`, `dGPU D3 COLD / D0 ON` die state, explicit `LOCK / UNLOCK dGPU` ECO toggle, live `14 FPS` turbine impeller, RAM, Wi-Fi 6, NVMe, and battery health/wattage.

![v6.2.0 Live Chassis Blueprint Deck](Media/v6-telemetry-deck.png)

### Dynamic System Tray Icon States (Color-Coded Live CPU Temp + dGPU Bar)
Zero-allocation cached `32×32` tray badge: cool blue (`<50°C`), nominal white (`50–69°C`), warm orange (`70–84°C`), and hot red (`≥85°C`).

![v6.2.0 Dynamic Tray Icon States](Media/v6-tray-states.png)

### Additional Tabs & In-Game Overlay
*(Note: tab captures below are from an earlier release theme; the live v6.2.0 app applies the matte obsidian & neon crimson deck across all views.)*

| Fan Matrix (`02 THERMAL`) | System Tuner (`04 SYS TUNER`) |
|---|---|
| ![Fan Matrix](Media/tuner-FanControl.png) | ![System Tuner](Media/tuner-SysTuner.png) |

| Hardware Controls (`03 HARDWARE`) | System Telemetry (`05 SYSTEM`) |
|---|---|
| ![Hardware Controls](Media/tuner-Extras.png) | ![Telemetry Info](Media/tuner-Telemetry.png) |

![In-Game Cyberpunk Sensor Overlay](Media/tuner-Overlay.png)

---

## Performance & Resource Benchmarks (Measured on i5-12500H)

After testing a WebView2 UI (`v5.6.0`) live and measuring its memory/CPU overhead, v6.x reverted to **100% pure native GDI+** with cached static CAD layers, zero-allocation custom controls, and paused timers in tray:

| Metric | `v5.6.0` (WebView2, retired) | `v6.1.0` (Native GDI+, deployed baseline) | `v6.2.0` (Optimized Native GDI+) |
|---|---:|---:|---:|
| **Processes** | 7 (`gpu-process` alone `447.5 MB`) | **1** | **1** |
| **Working Set (RAM)** | `734.6 MB` | `65.1–67.3 MB` | **`60.6 MB` active / `8.5 MB` tray trimmed** |
| **Private Memory** | `496.6 MB` | `59.3–61.9 MB` | **`56.4–60.5 MB`** |
| **Handles** | — | `758–846` | **`726–765`** |
| **CPU (5s avg)** | `12.70%` | `1.64%` | **`0.94%` active / `0.00%` idle** |
| **Single `.exe` size** | Larger + WebView2 runtime | `2.61 MiB` | **`2.59 MiB` (`2,711,040` B)** |
| **Standalone ZIP** | Larger | `1.47 MiB` | **`1.46 MiB` (`1,534,820` B)** |

**Verified `.NET Framework 4.8` GDI+ Stress & Leak Benchmarks (`v6.2.0`):**
- `DynamicTrayIconRenderer` (**1,000** distinct temp renders): **`114 ms` (`0.11 ms/op`)**, GDI handles **`17 → 17 → disp: 14`** (0 leak)
- `ChassisBlueprintView` (**200** full `920×620` frames): **`735 ms` (`3.68 ms/frame`)**, GDI handles **`17 → 17`** (0 leak)
- `CommandRailControl` (**200** full `192×660` paints): **`203 ms` (`1.02 ms/paint`)**, GDI handles **`17 → 17`** (0 leak)
- IPC loopback (`NamedPipeServer` ↔ `NamedPipeClient` MessagePack): **round-trip PASS** (`cmd=True, resp=True`)

---

## Key Features

### Five-Channel Command Deck
| Channel | Capabilities |
|---|---|
| **`01 TELEMETRY`** | Unified `MS-16R7` motherboard blueprint (`ChassisBlueprintView`): `CPU + iGPU DIE` (with embedded `IRIS Xe`), `dGPU DIE` (`Arc A370M` `D3 COLD` / `D0 ACTIVE`), explicit **`LOCK / UNLOCK dGPU`** ECO button, clickable `TURBINE` impeller (`14 FPS`), `DDR4-3200 RAM`, `WI-FI 6 AX201` RX/TX/ping, `NVMe PC SN540` temp/wear, and `BATTERY PACK` live watts, ETA, and health % |
| **`02 THERMAL`** | 7-stage thermal curve with hysteresis thresholds, 5 tuned presets (**Balanced**, **Performance**, **Sustained 35W**, **Silent**, **Super Battery**), **Cooler Boost** toggle & 14-segment LED duty bar beside the animated RPM turbine |
| **`03 HARDWARE`** | Battery charge thresholds (`60%` / `80%` / `100%`), Win/Fn hardware key swap, keyboard backlight level, global performance mode, MPO toggle |
| **`04 SYS TUNER`** | Embedded `tune.ps1` auditor (`[1]`–`[31]` — debloat, power, latency, audio, GPU), group filter, `WhatIf` dry-run, single-item & drifted apply, plus **GPU Driver Update Pin** (`Pin Global`, `Pin Strict`, `Lift for Update`, `Revert Default`) |
| **`05 SYSTEM`** | EC firmware identity, active config path, sensor stack diagnostics, version & `About` dialog (with native `128×128` dragon-shield icon) |

### Background Automation, Sensors & Hotkeys
- **100% Driverless ACPI Control (`WMI2`):** Uses MSI's native `MSI_ACPI` WMI interface (`root\WMI`). Zero `WinRing0.sys`, zero `RTCore64.sys`, zero `ECAccess` project — Windows Defender and anti-cheat stay completely clean.
- **Zero-Injection ETW FPS Telemetry:** Captures foreground **FPS**, **1% Low**, and **Peak FPS** directly via native Windows ETW Present events (`Microsoft-Windows-DXGI` / `D3D9`).
- **Low-Overhead Native Sensors:** `GetSystemTimes`, `GlobalMemoryStatusEx`, double-buffered `pdh.dll` GPU counters, **Intel Level Zero** (`ze_loader.dll`), **Intel IGCL** (`ControlLib.dll`), and RAPL `Energy Meter` domains.
- **Gaming Mode & Automation:** Global hotkeys **`Ctrl+Alt+G`** (Gaming Mode + Background Calm) and **`Ctrl+Alt+O`** (click-through sensor overlay with selectable corners), **Auto-Game detection**, **AC / Battery auto profile switching**, and **ACPI `Fn` key** fan-profile cycling.
- **Aggressive Idle Efficiency:** Stops the blueprint animation timer completely off-tab/hidden/minimized, skips hidden legacy control repaints behind the blueprint deck, pauses ETW when not viewing sensors or overlay, and calls `TrimMemory()` on hide to tray.
- **One-Time Safe Data Migration:** Automatically copies existing configs & backups (such as `CurrentConfigV2.xml`, `GlobalConfig.xml`, `dgpu_eco_backup.tsv`, and `nahimic_debloat_backup.json`) from legacy `C:\ProgramData\Sparronator9999\YAMDCC` to **`C:\ProgramData\kmvishn\msi_gf63_tuner`** while leaving the old folder untouched as a backup.

---

## Engineering Problems & Solutions

| Problem Encountered | Root Cause | Solution Implemented |
|---|---|---|
| **WebView2 UI used `734 MB` RAM & `12.7%` CPU** | Chromium multi-process overhead (`gpu-process` alone took `447.5 MB`) | Removed `Microsoft.Web.WebView2` completely; built pure native GDI+ `ChassisBlueprintView` + `CommandRailControl` in a single `2.59 MiB` `.exe` (`~60–67 MB` WS, `~1.6%` active CPU in `v6.1.0`, further optimized in `v6.2.0`) |
| **WinForms flicker & tearing on tab switch** | `SysTabControl32` + non-double-buffered nested `TableLayoutPanel`s | Enabled recursive `DoubleBuffered` on all nested containers, wrapped tab switching in `WM_SETREDRAW`, and consolidated the dashboard into a single-HWND cached-layer blueprint canvas |
| **MUX-less dGPU (`Arc A370M`) randomly waking on battery** | Hardware lacks a MUX switch; background apps & desktop helpers hold D0 awake | Added explicit **`LOCK dGPU (ECO MODE)` / `UNLOCK dGPU (D3 LOCKED)`** toggle, D3cold/D0 power-chain readout, process blame list in tray menu, and Iris Xe app pinning — while letting games use Arc A370M when unlocked |
| **Speakers sound flat/quiet without Nahimic** | Realtek `ALC256` (`SUBSYS_1462139B`) relies heavily on Nahimic's closed-source tuning/APO chain | Removed our experimental audio tab (moved MPO toggle to `HARDWARE`) and kept Nahimic intact while debloating it via [`nahimic-debloat.ps1`](nahimic-debloat.ps1) (shrunk `NahimicSvc64` footprint to `~6.7 MB` with full JSON backup) |
| **MPO (Multi-Plane Overlay) visual glitches vs overhead** | Windows DWM MPO plane composition can flicker on some hybrid-GPU configs | Exposed a clean MPO toggle (`OverlayTestMode=5` OFF / default ON) so users can choose between maximum stability or slightly lower composition overhead |
| **Windows Defender flags & anti-cheat risk** | Legacy `WinRing0.sys` kernel driver shipped in upstream forks | Removed `MsiGf63Tuner.ECAccess`, `Ring0FanController`, and `WinRing0.sys` completely — `FanControlService` binds directly to the driverless `Wmi2FanController` |
| **Legacy YAMDCC residue & dead tools (~21.5K lines)** | Unused upstream `CLI`, `ECInspector`, `HotkeyHandler`, `Updater`, `Installer`, `Tools/InnoSetup`, old gray blower logo | Removed all unused projects, dead `.resx` files, obsolete `Updater.exe`/`Codeberg` strings, replaced the About logo with our `128×128` dragon-shield icon, and consolidated into 3 clean `MsiGf63Tuner.*` projects |
| **Logon task drifted after re-deploys** | `deploy.ps1` refreshed shortcuts but did not register/update `\MSI GF63 Tuner` | Added step `[7/8]` in `deploy.ps1` to create/update the `\MSI GF63 Tuner` `AtLogOn` task (`RunLevel: Highest`), automatically preserving `--minimized` if enabled |
| **Processes killed when launched from tooling shells** | Windows Job Objects terminate direct child processes on shell exit | Launch deployed elevated app via Explorer/Start Menu shortcut or the `\MSI GF63 Tuner` scheduled task |

---

## Clean 3-Project Architecture

```text
MSI-GF63-Tuner.sln
├── MsiGf63Tuner.App      # WinForms UI, Blueprint Deck, Tabs, Services, Embedded FanControlService (WMI2)
├── MsiGf63Tuner.Common   # Shared configs (TunerCfg w/ [XmlRoot("YamdccCfg")]), sensors, dialogs, theme, Paths
└── MsiGf63Tuner.IPC      # Strongly-typed MessagePack named-pipe wrapper ("MSI-GF63-Tuner-IPC")
```

**Additional repo components:**
- `Configs-V2/MSI-Thin-GF63-12HW.xml` — 5-profile 7-stage thermal curve matrix for `MS-16R7`
- `nahimic-debloat.ps1` — reversible Nahimic service/component debloat script (backs up to `C:\ProgramData\kmvishn\msi_gf63_tuner\`)
- `Docs/MSI EC Research.md` & `BUILD-NOTES-MS16R7.md` — EC register and build notes

---

## Target Hardware Specifications

| Component | Specification |
|---|---|
| **Model** | MSI Thin GF63 12HW-004IN (`MS-16R7`) |
| **EC Firmware** | `16R7IMS1.104` |
| **CPU** | Intel Core i5-12500H (12C/16T — P-cores `0–7`, E-cores `8–15`) |
| **Integrated GPU** | Intel Iris Xe Graphics |
| **Discrete GPU** | Intel Arc A370M (4 GB GDDR6, MUX-less) |
| **Display** | FHD 144 Hz / 60 Hz (on Iris Xe) |
| **Audio** | Realtek ALC256 (`SUBSYS_1462139B`) |
| **Storage / Wi-Fi** | `WDC PC SN540` 512 GB NVMe / Intel Wi-Fi 6 AX201 |
| **Cooling** | Single shared high-speed blower turbine (synchronized CPU/GPU EC tables) |
| **EC Interface** | Driverless WMI2 (`root\WMI` → `MSI_ACPI`) |

---

## Quick Start & Deployment

### Option 1: 1-Click Deployment (Recommended)
Run `.\deploy.cmd` or execute `.\deploy.ps1` in an **Administrator PowerShell** prompt:
1. Stops any running tuner or legacy `yamdccsvc` instances/services
2. Installs `msi_gf63_tuner.exe`, config, and `fan.ico` to `C:\Program Files\kmvishn\msi_gf63_tuner\`
3. Writes `Configs-V2\MSI-Thin-GF63-12HW.xml` and clean driverless `GlobalConfig.xml` to `C:\ProgramData\kmvishn\msi_gf63_tuner\`
4. Refreshes Desktop & Start Menu shortcuts and flushes the Shell icon cache
5. **Creates or updates the `\MSI GF63 Tuner` logon scheduled task** (`RunLevel: Highest`, preserves `--minimized` if enabled)
6. Launches MSI GF63 Tuner

### Option 2: Portable Mode
Extract `MSI-GF63-Tuner-v6.2.0-Standalone.zip` and run `msi_gf63_tuner.exe` as Administrator.

> **Warning:** Do not run MSI Center simultaneously with MSI GF63 Tuner — both write to the same ACPI EC registers.

---

## Building from Source

Requires the **.NET SDK** targeting `.NET Framework 4.8`:

```powershell
# Single-binary Release build + release_pkg + standalone ZIP
.\build.ps1

# Full clean restore & 3-project solution build
.\build.ps1 -Restore -Full

# Or directly via dotnet CLI
dotnet build MSI-GF63-Tuner.sln -c Release -p:Platform="Any CPU"

# Deploy (Administrator PowerShell)
.\deploy.ps1
```

Output single executable: `MsiGf63Tuner.App\bin\Release\net48\msi_gf63_tuner.exe`

---

## Credits & License

- Originally forked from [YAMDCC](https://codeberg.org/Sparronator9999/YAMDCC) by **Sparronator9999** (and contributors).
- Single-binary architecture, full rebrand & driverless `WMI2`-only cleanup, pure native GDI+ `MS-16R7` Chassis Blueprint Deck, zero-allocation custom controls, Win32/PDH/Level Zero/IGCL/ETW telemetry stack, 1% low FPS, embedded `System Tuner` (`[1]`–`[31]`), Gaming Mode / Auto-Game, and scheduled task deployment by **kmvishn** ([jztchl](https://github.com/jztchl)).
- Licensed under **GPL-3.0-or-later**. See [LICENSE.md](LICENSE.md).
