param(
    [switch]$Restore
)

# Self-elevate to Administrator
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $argsList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Restore) { $argsList += " -Restore" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $argsList
    exit
}

$ErrorActionPreference = 'Continue'
$flagValue = "{6F396E32-BD27-5A94-7BA7-B5719039459D}"
$nameValue = "{A4EF0EF3-CF72-AE04-2E29-FA4C9E26C584}"
$backupPath = "C:\ProgramData\Sparronator9999\YAMDCC\nahimic_debloat_backup.json"

$disableHkcu = @(
    "SonicMapperGfx",
    "SonicMapperProfile",
    "SonicMapperConfigurator",
    "SonicMapperShortcut",
    "InputHook",
    "KeyboardShortcut",
    "CaptureShortcut",
    "ShortcutEventSource",
    "ShortcutManager",
    "ActionTrigger",
    "StreamingDashboard",
    "ProductLauncher"
)

$disableHklm = @(
    "BTLink",
    "MirroringRPCServer",
    "SonicMapperProfileRPCServer"
)

$virtualDeviceNames = @(
    "Nahimic Easy Surround device",
    "Nahimic mirroring device",
    "Nahimic Mirroring Component"
)

function Set-NahimicModules([string]$rootPath, [string[]]$targets, [int]$newVal, [System.Collections.Generic.List[object]]$backupList) {
    if (-not (Test-Path $rootPath)) { return }
    Get-ChildItem $rootPath -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
        $p = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
        $modName = $p.$nameValue
        if ($modName -and ($targets -contains $modName)) {
            $oldVal = $p.$flagValue
            if ($null -ne $backupList) {
                $backupList.Add([pscustomobject]@{
                    Path = $_.PSPath
                    Name = $modName
                    OldValue = [int]$oldVal
                })
            }
            Set-ItemProperty -Path $_.PSPath -Name $flagValue -Value $newVal -Type DWord -ErrorAction SilentlyContinue
            Write-Host "  [$($newVal)] $modName" -ForegroundColor $(if ($newVal -eq 0) { 'Green' } else { 'Cyan' })
        }
    }
}

if ($Restore) {
    Write-Host "=== RESTORING NAHIMIC DEFAULTS ===" -ForegroundColor Cyan
    if (Test-Path $backupPath) {
        $saved = Get-Content $backupPath -Raw | ConvertFrom-Json
        foreach ($entry in $saved.Modules) {
            if (Test-Path $entry.Path) {
                Set-ItemProperty -Path $entry.Path -Name $flagValue -Value ([int]$entry.OldValue) -Type DWord -ErrorAction SilentlyContinue
                Write-Host "  [RESTORED $($entry.OldValue)] $($entry.Name)" -ForegroundColor Cyan
            }
        }
        foreach ($id in $saved.DisabledDeviceIds) {
            & pnputil.exe /enable-device "$id" | Out-Null
            Write-Host "  [ENABLED] $id" -ForegroundColor Cyan
        }
    } else {
        Set-NahimicModules "HKCU:\SOFTWARE\A-Volute\Nahimic" $disableHkcu 1 $null
        Set-NahimicModules "HKLM:\SOFTWARE\A-Volute\Nahimic" $disableHklm 1 $null
    }
    Set-Service -Name NahimicService -StartupType Automatic -ErrorAction SilentlyContinue
    Start-Service -Name NahimicService -ErrorAction SilentlyContinue
    Write-Host "Done." -ForegroundColor Green
    exit 0
}

Write-Host "==========================================================" -ForegroundColor Red
Write-Host "  NAHIMIC DEBLOAT (Keep 1462139B APO4, Strip Bloat/Hooks)" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Red

$backupModules = New-Object 'System.Collections.Generic.List[object]'
$disabledIds = New-Object 'System.Collections.Generic.List[string]'

Write-Host "[1/4] Disabling non-audio bloat & DXGI/input hook daemons..." -ForegroundColor Cyan
Set-NahimicModules "HKCU:\SOFTWARE\A-Volute\Nahimic" $disableHkcu 0 $backupModules
Set-NahimicModules "HKLM:\SOFTWARE\A-Volute\Nahimic" $disableHklm 0 $backupModules

Write-Host "[2/4] Disabling Nahimic virtual audio devices..." -ForegroundColor Cyan
foreach ($friendly in $virtualDeviceNames) {
    $devs = Get-PnpDevice -FriendlyName $friendly -ErrorAction SilentlyContinue
    foreach ($d in $devs) {
        if ($d.Status -eq 'OK') {
            $disabledIds.Add($d.InstanceId)
            & pnputil.exe /disable-device "$($d.InstanceId)" | Out-Null
            Write-Host "  [DISABLED] $($d.FriendlyName)" -ForegroundColor Green
        }
    }
}

$backupDir = [System.IO.Path]::GetDirectoryName($backupPath)
if (-not (Test-Path $backupDir)) { New-Item -ItemType Directory -Path $backupDir -Force | Out-Null }
if (-not (Test-Path $backupPath)) {
    [pscustomobject]@{
        Timestamp = (Get-Date).ToString("o")
        Modules = $backupModules
        DisabledDeviceIds = $disabledIds
    } | ConvertTo-Json -Depth 4 | Set-Content -Path $backupPath -Encoding UTF8
    Write-Host "  [OK] Backup saved to $backupPath" -ForegroundColor DarkGray
}

Write-Host "[3/4] Bypassing Equalizer APO (avoid double-DSP / -3 dB cut)..." -ForegroundColor Cyan
$eqFile = "C:\Program Files\EqualizerAPO\config\msi_gf63_tuner_eq.txt"
if (Test-Path (Split-Path $eqFile)) {
    Set-Content -Path $eqFile -Value "# Bypassed (using debloated NahimicAPO4)" -Encoding ASCII
    Write-Host "  [OK] Equalizer APO bypassed." -ForegroundColor Green
}

Write-Host "[4/4] Re-enabling NahimicService (core APO4 DSP)..." -ForegroundColor Cyan
Set-Service -Name NahimicService -StartupType Automatic -ErrorAction SilentlyContinue
Restart-Service -Name NahimicService -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2
$svc = Get-Service -Name NahimicService -ErrorAction SilentlyContinue
Write-Host "  [OK] NahimicService: $($svc.Status) ($($svc.StartType))" -ForegroundColor Green
Write-Host "Done! Reboot recommended once to fully unload disabled virtual drivers." -ForegroundColor Green
