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
$modulesRoot = "C:\ProgramData\A-Volute\A-Volute.Nahimic\Modules"
$backupPath = "C:\ProgramData\kmvishn\msi_gf63_tuner\nahimic_debloat_backup.json"

# Standalone non-audio bloat & DXGI/input hook daemon DLLs only.
# Core APO4 / RPC / ProductInfo / SharedMemory / AudioDevProps2 DLLs stay untouched.
$bloatDllNames = @(
    "SonicMapperGfxDaemonModule.dll",
    "DynamicSonicMapperConfiguratorDaemonModule.dll",
    "DynamicSMProfileDaemonModule.dll",
    "DynamicSMShortcutsDaemonModule.dll",
    "SonicMapperProfileRpcDynamicDaemonModule.dll",
    "InputHookDaemonModule.dll",
    "KeyboardShortcutDaemonModule.dll",
    "CaptureDaemonModule.dll",
    "ShortcutEventSourceDaemonModule.dll",
    "ShortcutManagerDaemonModule.dll",
    "ActionTriggerDaemonModule.dll",
    "StreamingDashboardDaemonModule.dll",
    "ProductLauncherDaemonModule.dll",
    "BtLinkDaemonModule.dll",
    "MirroringDaemonModule.dll"
)

$virtualDeviceNames = @(
    "Nahimic Easy Surround device",
    "Nahimic mirroring device",
    "Nahimic Mirroring Component"
)

function Stop-NahimicStack {
    Stop-Service -Name NahimicService -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
    foreach ($pn in @("Nahimic3", "NahimicSvc64", "NahimicSvc32", "NahimicAPO4Volume")) {
        Get-Process -Name $pn -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    }
    Start-Sleep -Milliseconds 500
}

if ($Restore) {
    Write-Host "=== RESTORING NAHIMIC DEFAULTS ===" -ForegroundColor Cyan
    Stop-NahimicStack

    Get-ChildItem -Path $modulesRoot -Recurse -Filter "*.dll.bak" -ErrorAction SilentlyContinue | ForEach-Object {
        $orig = $_.FullName.Substring(0, $_.FullName.Length - 4)
        Rename-Item -Path $_.FullName -NewName ([System.IO.Path]::GetFileName($orig)) -Force -ErrorAction SilentlyContinue
        Write-Host "  [RESTORED] $($_.Name) -> $([System.IO.Path]::GetFileName($orig))" -ForegroundColor Cyan
    }

    if (Test-Path $backupPath) {
        $saved = Get-Content $backupPath -Raw | ConvertFrom-Json
        foreach ($id in $saved.DisabledDeviceIds) {
            & pnputil.exe /enable-device "$id" | Out-Null
            Write-Host "  [ENABLED] $id" -ForegroundColor Cyan
        }
    } else {
        foreach ($friendly in $virtualDeviceNames) {
            Get-PnpDevice -FriendlyName $friendly -ErrorAction SilentlyContinue | ForEach-Object {
                & pnputil.exe /enable-device "$($_.InstanceId)" | Out-Null
                Write-Host "  [ENABLED] $($_.FriendlyName)" -ForegroundColor Cyan
            }
        }
    }

    Set-Service -Name NahimicService -StartupType Automatic -ErrorAction SilentlyContinue
    Start-Service -Name NahimicService -ErrorAction SilentlyContinue
    Write-Host "Done." -ForegroundColor Green
    exit 0
}

Write-Host "==========================================================" -ForegroundColor Red
Write-Host "  NAHIMIC DEBLOAT (Keep 1462139B APO4, Block Bloat DLLs)" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Red

Write-Host "[1/4] Stopping NahimicService to release daemon DLL locks..." -ForegroundColor Cyan
Stop-NahimicStack

Write-Host "[2/4] Renaming bloat & DXGI/input hook daemon DLLs -> .dll.bak..." -ForegroundColor Cyan
$renamed = New-Object 'System.Collections.Generic.List[string]'
Get-ChildItem -Path $modulesRoot -Recurse -File -Filter "*.dll" -ErrorAction SilentlyContinue | ForEach-Object {
    if ($bloatDllNames -contains $_.Name) {
        $bakName = "$($_.Name).bak"
        try {
            Rename-Item -Path $_.FullName -NewName $bakName -Force -ErrorAction Stop
            $renamed.Add($_.FullName)
            Write-Host "  [BLOCKED] $($_.FullName)" -ForegroundColor Green
        } catch {
            Write-Host "  [WARN] Could not rename $($_.FullName): $_" -ForegroundColor Yellow
        }
    }
}

Write-Host "[3/4] Disabling Nahimic virtual audio devices..." -ForegroundColor Cyan
$disabledIds = New-Object 'System.Collections.Generic.List[string]'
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

# Save/update backup JSON for -Restore
$backupDir = [System.IO.Path]::GetDirectoryName($backupPath)
if (-not (Test-Path $backupDir)) { New-Item -ItemType Directory -Path $backupDir -Force | Out-Null }
$existingDisabledIds = @()
if (Test-Path $backupPath) {
    try {
        $old = Get-Content $backupPath -Raw | ConvertFrom-Json
        if ($old.DisabledDeviceIds) { $existingDisabledIds = @($old.DisabledDeviceIds) }
    } catch {}
}
$allDisabledIds = @($existingDisabledIds + $disabledIds | Sort-Object -Unique)
[pscustomobject]@{
    Timestamp = (Get-Date).ToString("o")
    RenamedDlls = $renamed
    DisabledDeviceIds = $allDisabledIds
} | ConvertTo-Json -Depth 4 | Set-Content -Path $backupPath -Encoding UTF8
Write-Host "  [OK] Backup updated: $backupPath ($($renamed.Count) DLLs blocked)" -ForegroundColor DarkGray

# Ensure Equalizer APO remains bypassed
$eqFile = "C:\Program Files\EqualizerAPO\config\msi_gf63_tuner_eq.txt"
if (Test-Path (Split-Path $eqFile)) {
    Set-Content -Path $eqFile -Value "# Bypassed (using debloated NahimicAPO4)" -Encoding ASCII
}

Write-Host "[4/4] Starting NahimicService (core APO4 DSP)..." -ForegroundColor Cyan
Set-Service -Name NahimicService -StartupType Automatic -ErrorAction SilentlyContinue
Start-Service -Name NahimicService -ErrorAction SilentlyContinue
Start-Sleep -Seconds 3
$svc = Get-Service -Name NahimicService -ErrorAction SilentlyContinue
Write-Host "  [OK] NahimicService: $($svc.Status) ($($svc.StartType))" -ForegroundColor Green
Write-Host "Done! Reboot recommended once to finish unloading virtual drivers & MPO OFF." -ForegroundColor Green
