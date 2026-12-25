# Open-Source Audio Studio Setup & Health Check (MSI Laptops)
# Zero proprietary binaries bundled — verifies Equalizer APO, cleans default -6 dB sample
# attenuation, checks active FxProperties attachment, and lists optional VST2 plugins.

$ErrorActionPreference = 'Continue'
$eqDir = "C:\Program Files\EqualizerAPO\config"
$eqCfg = Join-Path $eqDir "config.txt"
$eqClsid = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}"

Write-Host "===================================================" -ForegroundColor Red
Write-Host "  MSI AUDIO STUDIO - SETUP & HEALTH CHECK" -ForegroundColor Cyan
Write-Host "===================================================" -ForegroundColor Red

$board = (Get-CimInstance Win32_BaseBoard -ErrorAction SilentlyContinue).Product
Write-Host "Board ID: $board" -ForegroundColor Gray

# 1. Equalizer APO check
if (-not (Test-Path $eqDir)) {
    Write-Host "[!] Equalizer APO not found at $eqDir" -ForegroundColor Yellow
    Write-Host "    Download: https://sourceforge.net/projects/equalizerapo/files/latest/download" -ForegroundColor White
    Write-Host "    During setup, check: Speakers (Realtek(R) Audio)" -ForegroundColor White
} else {
    Write-Host "[OK] Equalizer APO installed." -ForegroundColor Green

    # Clean default sample attenuation if present
    if (Test-Path $eqCfg) {
        $lines = Get-Content $eqCfg
        $cleaned = $lines | Where-Object {
            $t = $_.Trim()
            $t -ne "Preamp: -6 dB" -and
            $t -ne "Include: example.txt" -and
            -not $t.StartsWith("GraphicEQ: 25 0; 40 0;")
        }
        if ($cleaned -notmatch "msi_gf63_tuner_eq\.txt") {
            $cleaned += "Include: msi_gf63_tuner_eq.txt"
        }
        if ($cleaned.Count -ne $lines.Count) {
            try {
                Set-Content -Path $eqCfg -Value $cleaned -Encoding ASCII -ErrorAction Stop
                Write-Host "[OK] Removed default -6 dB / example.txt attenuation from config.txt." -ForegroundColor Green
            } catch {
                Write-Host "[!] Run as Administrator to clean $eqCfg" -ForegroundColor Yellow
            }
        } else {
            Write-Host "[OK] config.txt is clean." -ForegroundColor Green
        }
    }
}

# 2. Check active playback device attachment
$attached = $false
Get-ChildItem "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render" -ErrorAction SilentlyContinue | ForEach-Object {
    $st = (Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue).DeviceState
    if ($st -ne 1) { return }
    $pr = Get-ItemProperty (Join-Path $_.PSPath "Properties") -ErrorAction SilentlyContinue
    $fx = Get-ItemProperty (Join-Path $_.PSPath "FxProperties") -ErrorAction SilentlyContinue
    $name = $pr.'{a45c254e-df1c-4efd-8020-67d146a850e0},2'
    $desc = $pr.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6'
    $fx5 = $fx.'{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5'
    $fx6 = $fx.'{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6'
    $fx7 = $fx.'{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7'
    $hasEq = ($fx5 -eq $eqClsid) -or ($fx6 -eq $eqClsid) -or ($fx7 -eq $eqClsid)
    if ($hasEq) {
        $attached = $true
        Write-Host "[OK] EqAPO attached to active: $name ($desc)" -ForegroundColor Green
    } else {
        Write-Host "[!] Active endpoint missing EqAPO: $name ($desc)" -ForegroundColor Yellow
    }
}
if (-not $attached) {
    Write-Host "    Open 'C:\Program Files\EqualizerAPO\DeviceSelector.exe' and attach to Speakers." -ForegroundColor White
}

# 3. Nahimic conflict check
$nah = Get-Service -Name NahimicService -ErrorAction SilentlyContinue
if ($nah -and $nah.Status -eq 'Running') {
    Write-Host "[!] NahimicService is RUNNING (double-processing + high audiodg.exe CPU!)." -ForegroundColor Yellow
    Write-Host "    Use 'STOP NAHIMIC' inside MSI GF63 Tuner -> AUDIO tab, then reboot." -ForegroundColor White
} elseif ($nah) {
    Write-Host "[OK] NahimicService is $($nah.Status) ($($nah.StartType))." -ForegroundColor Green
} else {
    Write-Host "[OK] NahimicService not installed." -ForegroundColor Green
}

# 4. Optional VST2 plugins check
$pluginDirs = @("C:\Program Files\EqualizerAPO\VSTPlugins", "C:\Program Files\EqualizerAPO\plugins", "C:\Program Files\VstPlugins")
$loudMax = $pluginDirs | ForEach-Object { Join-Path $_ "LoudMax64.dll" } | Where-Object { Test-Path $_ } | Select-Object -First 1
$psycho = $pluginDirs | ForEach-Object { @(Join-Path $_ "PsychoBass64.dll"; Join-Path $_ "PsychoBass.dll") } | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($loudMax) { Write-Host "[OK] LoudMax64 limiter found: $loudMax" -ForegroundColor Green }
else { Write-Host "[--] Optional LoudMax64.dll not installed (Volume Stabilizer): https://loudmax.blogspot.com/" -ForegroundColor DarkGray }

if ($psycho) { Write-Host "[OK] PsychoBass found: $psycho" -ForegroundColor Green }
else { Write-Host "[--] Optional PsychoBass64.dll not installed (Virtual Bass): https://github.com/FireDragon761138/PsychoBass" -ForegroundColor DarkGray }

# 5. Live audiodg.exe CPU
$audiodg = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "Name='audiodg'" -ErrorAction SilentlyContinue
if ($audiodg) {
    $oneCore = [int]$audiodg.PercentProcessorTime
    $totalPct = [math]::Round($oneCore / [double][Environment]::ProcessorCount, 2)
    Write-Host "audiodg.exe live CPU: $totalPct% total ($oneCore% of 1 core, PID $($audiodg.IDProcess))" -ForegroundColor Cyan
}
