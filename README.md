# MSI GF63 Tuner (Thin 12HW / MS-16R7)

A lightweight, high-performance fan control, hardware tuning, system optimization, and telemetry suite built specifically for the **MSI Thin GF63 12HW** (`MS-16R7`), completely replacing MSI Center, Afterburner, and RTSS.

**~950 MB MSI Center bloat -> ~2.5 MB Standalone Single Binary (~2.9 MB Setup Installer). 100% Driverless. Zero Kernel Drivers. Zero Injection.**

---

## Screenshots

### Sensor HUD & FPS Telemetry
![Sensor HUD](Media/tuner-Monitoring.png)

### Fan Matrix (7-Stage Curve & Live Animated Turbine)
![Fan Matrix](Media/tuner-FanControl.png)

### System Tuner & GPU Driver Pin
![System Tuner](Media/tuner-SysTuner.png)

### Hardware Controls & Telemetry Info
| Hardware Controls | Engine & EC Telemetry |
|---|---|
| ![Hardware Controls](Media/tuner-Extras.png) | ![Telemetry Info](Media/tuner-Telemetry.png) |

### In-Game Cyberpunk Overlay (`Ctrl+Alt+O`)
![Cyberpunk Sensor Overlay](Media/tuner-Overlay.png)

---

## Key Highlights

* **Single Standalone Executable (`msi_gf63_tuner.exe`):** No loose companion DLLs, no extra EXEs, and no separate background Windows service needed. All dependencies and the embedded fan engine are ILRepacked into a ~2.5 MB portable executable (~2.9 MB Inno Setup installer, ~1.4 MB standalone ZIP).
* **100% Driverless ACPI Control (WMI2):** Talks to the Embedded Controller through MSI's native `MSI_ACPI` WMI interface (`root\WMI`). Zero kernel drivers (`WinRing0.sys` / `RTCore64.sys`), so Windows Defender and anti-cheat stay clean.
* **Zero-Injection ETW FPS & 1% Low Telemetry:** Tracks live foreground application **Average FPS**, **1% Low FPS**, and **Peak FPS** directly via native Windows ETW Present events (`Microsoft-Windows-DXGI` / `D3D9`) with zero RTSS/DLL hooking.
* **Low-Overhead Sensor Engine (`8-13 ms` Steady-State):**
  - **Win32 Native Core Sensors:** `GetSystemTimes` + `GlobalMemoryStatusEx` replace heavyweight `.NET PerformanceCounter` & startup WMI queries.
  - **Direct Win32 PDH GPU Telemetry:** Reads `\GPU Engine(*)\Utilization Percentage` and `\GPU Adapter Memory(*)\Dedicated & Shared Usage` via `pdh.dll` (double-buffered wildcard refresh) + lazy battery WMI query (skipped on AC).
  - **Intel Native Telemetry:** Enriches clocks, temperatures, and wattage via **Intel Level Zero** (`ze_loader.dll`) and **Intel Control Library (IGCL)** (`ControlLib.dll`) plus RAPL `Energy Meter` domains.
* **RPM-Driven Animated Fan Matrix:** 7-stage thermal curve with hysteresis up/down thresholds, five tuned presets (**Balanced**, **Performance**, **Sustained 35W**, **Silent**, **Super Battery**), and a live 9-blade animated turbine synced to EC RPM.
* **Built-In System Tuner (`SYS TUNER`):** Embeds the Windows tuning & debloat auditor (`[1]`-`[29]`, group filter, `WhatIf` dry-run, single-item & drifted apply) plus `[19]` **GPU Driver Update Pin** (`Pin Global`, `Pin Strict`, `Lift for Update`, `Revert Default`).
* **Cyberpunk Desktop / In-Game Overlay:** Translucent click-through Red & Black telemetry HUD toggled globally via **`Ctrl+Alt+O`**, with selectable screen corners under `Options -> Overlay position`.
* **Smart Power & Tray Automation:**
  - **AC / Battery Auto Profile Switch** (`Options -> Auto-switch profile (AC / Battery)`): automatically switches to `Super Battery` / `Silent` on battery and restores your last AC profile when plugged back in, with non-intrusive OSD toasts.
  - **Adaptive Polling & Lean Tray Idle:** Polls EC every `1000 ms` on active sensor/fan views and `2000 ms` elsewhere; pauses ETW & fan animation timers and trims cached bitmaps when minimized to tray.
  - **Logon Startup Toggle** (`Options -> Start minimized to tray at logon`): updates `--minimized` on the `\MSI GF63 Tuner` scheduled task.

---

## Target Hardware & Verified Specifications

| Component | Specification |
|---|---|
| **Laptop Model** | MSI Thin GF63 12HW / MS-16R7 |
| **EC Firmware** | `16R7IMS1.104` |
| **CPU** | Intel Core i5-12500H (12 Cores, 16 Threads) |
| **Integrated GPU** | Intel Iris Xe Graphics |
| **Discrete GPU** | Intel Arc A370M |
| **Fan Architecture** | Single shared high-speed blower fan (synchronized CPU/GPU EC tables) |
| **EC Interface** | Driverless WMI2 (`root\WMI` -> `MSI_ACPI`) |
| **Kernel Drivers / Hooks** | **None** (Zero WinRing0, Zero RTCore64, Zero RTSS/DLL injection) |

---

## Tabs & Feature Overview

| Tab | Capabilities |
|---|---|
| **SENSOR HUD** | CPU, Iris Xe iGPU, Arc A370M dGPU circular gauges, RAM & Battery meters, FPS + 1% Low sparkline |
| **FAN MATRIX** | 7-stage fan curve sliders with hysteresis thresholds, profile management, Cooler Boost, live RPM turbine |
| **HARDWARE** | Battery charge thresholds (`60%` / `80%` / `100%`), Win/Fn hardware key swap, keyboard backlight, Global Profile |
| **SYS TUNER** | `[19]` GPU Driver Update Pin (`HKLM` 64-bit) + `[1]`-`[29]` Windows tuning audit/apply (`Verify` / `Apply Drifted` / `Apply Item`) |
| **TELEMETRY** | EC firmware identity, config path, active sensor stack diagnostics |

---

## Quick Start & Deployment

### Option 1: 1-Click Deployment (Recommended)
1. Download or build the package.
2. Run `.\deploy.cmd` or run `.\deploy.ps1` in an **Administrator PowerShell** prompt:
   - Stops any running instances cleanly
   - Installs `msi_gf63_tuner.exe` to `C:\Program Files\kmvishn\msi_gf63_tuner\`
   - Configures driverless `UseWMI2` mode in `ProgramData`
   - Registers the logon scheduled task (`\MSI GF63 Tuner`), Desktop shortcut, and launches the tuner

### Option 2: Portable Mode
Run `msi_gf63_tuner.exe` directly as Administrator.

> **Note:** Do not run MSI Center simultaneously with MSI GF63 Tuner, as both interact with the same ACPI EC registers.

---

## Building from Source

Requires the **.NET SDK** targeting `.NET Framework 4.8`:

```powershell
# Single-binary Release build + release_pkg + standalone archive
.\build.ps1

# Or full solution Release build
dotnet build YAMDCC.sln -c Release -p:Platform="Any CPU"

# Deploy (Administrator PowerShell)
.\deploy.ps1
```

Compiled standalone executable output:
`YAMDCC.ConfigEditor\bin\Release\net48\msi_gf63_tuner.exe`

---

## Credits & License

* Originally based on [YAMDCC](https://codeberg.org/Sparronator9999/YAMDCC) by **Sparronator9999**.
* Single-binary architecture, WMI2 driverless enforcement, Win32/PDH/Level Zero/IGCL/ETW telemetry stack, 1% low FPS, animated fan matrix, embedded System Tuner, Cyberpunk HUD & Overlay, and MSI Thin GF63 (`MS-16R7`) retargeting by **kmvishn** ([jztchl](https://github.com/jztchl)).
* Licensed under **GPL-3.0-or-later**. See [LICENSE.md](LICENSE.md).
