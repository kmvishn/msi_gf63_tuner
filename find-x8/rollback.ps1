<#
.SYNOPSIS
    Exact, state-aware rollback script for OPPO Find X8 tuning.
.DESCRIPTION
    Reverts all changes made by tune.ps1:
    - Verifies single authorized ADB device before modifying anything
    - If state-snapshot.json exists, restores the EXACT pre-tuning state:
      * Re-enables only packages newly disabled by tune.ps1 (preserves apps that were already off)
      * Restores each app's exact prior Standby Bucket
      * Clears POST_NOTIFICATIONS flags and re-grants only if originally granted
      * Restores exact prior Private DNS, Doze, error reporting, and tracing values
    - If state-snapshot.json is missing, safely falls back to stock defaults
    - Optional -DryRun to preview rollback actions without changing anything
.EXAMPLE
    .\rollback.ps1
    .\rollback.ps1 -DryRun
#>

[CmdletBinding()]
param(
    [switch]$DryRun
)

$ErrorActionPreference = "Continue"
$SnapshotPath = Join-Path $PSScriptRoot "state-snapshot.json"

function Find-Adb {
    if (Get-Command adb -ErrorAction SilentlyContinue) {
        return "adb"
    }
    $candidates = @(
        "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe",
        "$env:LOCALAPPDATA\Microsoft\WinGet\Links\adb.exe",
        "$env:ProgramFiles\Android\platform-tools\adb.exe",
        "$env:SystemDrive\platform-tools\adb.exe",
        "$env:USERPROFILE\platform-tools\adb.exe",
        "$env:USERPROFILE\Downloads\platform-tools\adb.exe",
        "$env:USERPROFILE\Desktop\platform-tools\adb.exe"
    )
    foreach ($path in $candidates) {
        if (Test-Path $path) {
            return $path
        }
    }
    throw "ADB was not found in PATH or standard directories."
}

function Invoke-Adb {
    param(
        [Parameter(Mandatory)][string[]]$Arguments,
        [switch]$RawOutput
    )
    $raw = & $script:Adb @Arguments 2>&1 | ForEach-Object { $_.ToString() }
    $clean = @($raw | Where-Object {
        $_ -notmatch "^\* daemon not running" -and
        $_ -notmatch "^\* daemon started successfully"
    })
    if ($RawOutput) {
        return $clean
    }
    return (($clean -join "`n").Trim())
}

function Invoke-AdbShell {
    param(
        [Parameter(Mandatory)][string]$Command,
        [switch]$AsLines
    )
    $res = Invoke-Adb -Arguments @("shell", $Command) -RawOutput
    if ($AsLines) {
        return @($res | Where-Object { $_ -ne "" })
    }
    return (($res -join "`n").Trim())
}

# =====================================================================
# PREFLIGHT CHECK
# =====================================================================
$script:Adb = Find-Adb
Write-Host "Using ADB: $script:Adb" -ForegroundColor Cyan
if ($DryRun) {
    Write-Host "[DRY RUN] No changes will be written to your phone." -ForegroundColor Magenta
}

$deviceLines = @(Invoke-Adb -Arguments @("devices", "-l") -RawOutput | Where-Object {
    $_ -and $_ -notmatch "^List of devices attached"
})
$readyDevices = @($deviceLines | Where-Object { $_ -match "\bdevice\b" })
if ($readyDevices.Count -eq 0) {
    Write-Error "No authorized device connected via ADB. Connect your phone, enable USB Debugging, and authorize this PC."
    return
}
if ($readyDevices.Count -gt 1) {
    Write-Error "Multiple ADB devices connected. Disconnect extra devices so only your Find X8 is attached."
    return
}

$installedPackages = @(Invoke-AdbShell "pm list packages --user 0 -u" -AsLines | ForEach-Object { ($_ -replace "^package:", "").Trim() })
$disabledNow       = @(Invoke-AdbShell "pm list packages --user 0 -d" -AsLines | ForEach-Object { ($_ -replace "^package:", "").Trim() })

$hasSnapshot = Test-Path $SnapshotPath
$snapshot = $null
if ($hasSnapshot) {
    try {
        $snapshot = Get-Content -Path $SnapshotPath -Raw -Encoding UTF8 | ConvertFrom-Json
        Write-Host "Loaded pre-tuning snapshot from $($snapshot.capturedAt)." -ForegroundColor Green
    } catch {
        Write-Host "Snapshot file could not be parsed; falling back to stock defaults." -ForegroundColor DarkYellow
        $hasSnapshot = $false
    }
} else {
    Write-Host "No state-snapshot.json found; restoring safe stock defaults." -ForegroundColor DarkYellow
}

# =====================================================================
# [1/4] RE-ENABLE PACKAGES
# =====================================================================
Write-Host "`n[1/4] Re-enabling packages disabled by tuning..." -ForegroundColor Yellow
$packagesToEnable = if ($hasSnapshot) {
    @($snapshot.newlyDisabled)
} else {
    @(
        "com.oplus.logkit", "com.debug.loggerui",
        "com.oplus.postmanservice", "com.oplus.trafficmonitor", "com.oplus.onetrace",
        "com.oplus.crashbox", "com.oplus.obrain", "com.oplus.dmp", "com.oplus.aimemory",
        "com.oplus.deepthinker", "com.oplus.metis", "com.oplus.powermonitor",
        "com.opos.ads", "com.heytap.habit.analysis", "com.oppo.criticallog", "com.oppo.ScoreAppMonitor",
        "com.facebook.appmanager", "com.facebook.services", "com.facebook.system", "com.microsoft.appmanager",
        "com.oplus.member",
        "com.oplus.tips", "com.oplus.contentportal", "com.oplus.upgradeguide",
        "com.coloros.operationManual", "com.redteamobile.roaming",
        "com.heytap.colorfulengine", "com.heytap.pictorial", "com.heytap.store",
        "com.nearme.gamecenter", "com.finshell.fin",
        "com.google.android.feedback", "com.google.android.printservice.recommendation",
        "com.google.android.apps.wellbeing", "com.google.android.as",
        "com.facebook.katana", "com.myntra.android", "com.fitbit.FitbitMobile",
        "com.oneplus.brickmode", "com.google.android.apps.subscriptions.red",
        "com.google.android.apps.chromecast.app", "com.google.android.apps.youtube.music",
        "andes.oplus.documentsreader", "com.coloros.onekeylockscreen",
        "com.coloros.translate", "com.oplus.ai.magicstudio",
        "com.android.hotwordenrollment.okgoogle", "com.android.hotwordenrollment.xgoogle",
        "com.google.android.apps.bard", "com.google.android.googlequicksearchbox",
        "com.google.android.youtube", "com.google.android.apps.photos",
        "com.google.android.apps.tachyon", "com.google.android.apps.nbu.files",
        "com.google.android.apps.nbu.paisa.user", "com.google.android.apps.walletnfcrel",
        "com.google.android.apps.safetyhub", "com.google.android.apps.restore",
        "com.google.android.projection.gearhead", "com.google.ar.core",
        "com.google.android.partnersetup", "com.coloros.childrenspace",
        "com.coloros.floatassistant", "com.oplus.omoji", "com.heytap.browser",
        "com.heytap.cloud", "com.heytap.market", "com.oppo.quicksearchbox",
        "com.oplus.themestore",
        "com.google.android.aicore", "com.google.android.as.oss",
        "com.oplus.aiwriter", "com.coloros.accessibilityassistant",
        "com.coloros.colordirectservice", "com.oplus.beaconlink",
        "com.google.ar.lens", "com.oplus.aiassistant",
        "com.android.traceur", "com.android.devicediagnostics",
        "com.mediatek.gnssdebugreport", "com.google.android.adservices.api",
        "com.oplus.gleanerservice", "com.oplus.qualityprotect",
        "com.oplus.tai.borderpresearch", "com.google.android.gms.location.history",
        "com.google.android.apps.work.clouddpc", "com.google.android.federatedcompute",
        "com.google.android.ondevicepersonalization.services",
        "com.oplus.owkservice", "com.oplus.healthservice",
        "com.oplus.devicehub", "com.oplus.account"
    )
}

foreach ($pkg in $packagesToEnable) {
    if (-not $pkg) { continue }
    if (-not ($disabledNow -contains $pkg)) {
        Write-Host "  $pkg -> [SKIPPED] already enabled or not present" -ForegroundColor DarkGray
        continue
    }
    if ($DryRun) {
        Write-Host "  $pkg -> [DRY RUN] would enable" -ForegroundColor Gray
        continue
    }
    $res = Invoke-AdbShell "pm enable $pkg"
    Write-Host "  $pkg -> $res" -ForegroundColor Gray
}

# =====================================================================
# [2/4] RESTORE APP STORE NOTIFICATION PERMISSIONS
# =====================================================================
Write-Host "`n[2/4] Restoring app store notification permissions..." -ForegroundColor Yellow
if ($hasSnapshot -and $snapshot.mutedNotifications) {
    foreach ($prop in $snapshot.mutedNotifications.PSObject.Properties) {
        $store = $prop.Name
        $wasGranted = [bool]$prop.Value
        if (-not ($installedPackages -contains $store)) { continue }
        if ($DryRun) {
            Write-Host "  $store -> [DRY RUN] would clear USER_FIXED flags (grant=$wasGranted)" -ForegroundColor Gray
            continue
        }
        $null = Invoke-AdbShell "pm clear-permission-flags $store android.permission.POST_NOTIFICATIONS user-set user-fixed"
        if ($wasGranted) {
            $null = Invoke-AdbShell "pm grant $store android.permission.POST_NOTIFICATIONS"
        }
        Write-Host "  $store -> notification permission restored (wasGranted=$wasGranted)" -ForegroundColor Gray
    }
} else {
    foreach ($store in @("com.heytap.market", "com.oppo.market", "com.nearme.gamecenter", "com.indus.appstore")) {
        if (-not ($installedPackages -contains $store)) { continue }
        if ($DryRun) {
            Write-Host "  $store -> [DRY RUN] would clear USER_FIXED flags" -ForegroundColor Gray
            continue
        }
        $null = Invoke-AdbShell "pm clear-permission-flags $store android.permission.POST_NOTIFICATIONS user-set user-fixed"
        Write-Host "  $store -> permission flags cleared" -ForegroundColor Gray
    }
}

# =====================================================================
# [3/4] RESTORE STANDBY BUCKETS & APPOPS
# =====================================================================
Write-Host "`n[3/4] Restoring App Standby Buckets & AppOps..." -ForegroundColor Yellow
if ($hasSnapshot -and $snapshot.previousBuckets) {
    foreach ($prop in $snapshot.previousBuckets.PSObject.Properties) {
        $app = $prop.Name
        $priorBucket = $prop.Value
        if (-not ($installedPackages -contains $app) -or -not $priorBucket) { continue }
        if ($DryRun) {
            Write-Host "  $app -> [DRY RUN] would restore bucket '$priorBucket'" -ForegroundColor Gray
            continue
        }
        $null = Invoke-AdbShell "am set-standby-bucket $app $priorBucket"
        Write-Host "  $app -> $priorBucket" -ForegroundColor Gray
    }
}
if ($hasSnapshot -and $snapshot.previousAppOps) {
    foreach ($prop in $snapshot.previousAppOps.PSObject.Properties) {
        $app = $prop.Name
        if (-not ($installedPackages -contains $app) -or -not $prop.Value) { continue }
        foreach ($opProp in $prop.Value.PSObject.Properties) {
            $op = $opProp.Name
            $priorMode = $opProp.Value
            if (-not $priorMode) { continue }
            if ($DryRun) {
                Write-Host "  $app -> [DRY RUN] would restore AppOp $op='$priorMode'" -ForegroundColor Gray
                continue
            }
            $null = Invoke-AdbShell "cmd appops set $app $op $priorMode"
            Write-Host "  $app -> AppOp $op=$priorMode" -ForegroundColor Gray
        }
    }
}
if (-not ($hasSnapshot -and $snapshot.previousBuckets)) {
    $fallbackApps = @(
        "in.amazon.mShop.android.shopping", "com.flipkart.android", "com.zeptoconsumerapp",
        "com.grofers.customerapp", "com.jio.myjio", "com.olx.southasia", "com.localzi.nxtmeal",
        "waterwala.com.prime", "app.slikk.club", "com.firstclub.app", "com.ubercab",
        "com.olacabs.customer", "com.rapido.passenger", "com.ownly.customer", "com.confirmtkt.lite",
        "org.cris.aikyam", "com.zoomcar", "com.nic.mparivahan", "in.gov.umang.negd.g2c",
        "com.digilocker.android", "com.cleartrip.android", "com.app.abhibus", "in.redbus.android",
        "com.sbi.lotusintouch", "com.ge.capital.konysbiapp", "com.iob.iobconnect",
        "com.dreamplug.androidapp", "com.mobikwik_new", "com.msf.angelmobile", "com.tvscs.tvscreditapp",
        "com.earlysalary.android", "com.paypal.android.p2pmobile", "com.Splitwise.SplitwiseMobile",
        "icici.lombard.ghi", "com.indeed.android.jobsearch", "naukriApp.appModules.login",
        "com.internshala.app", "com.linkedin.android", "com.azure.authenticator",
        "oracle.idm.mobile.authenticator", "com.google.android.apps.authenticator2",
        "com.dts.freefiremax", "com.valvesoftware.android.steam.community",
        "com.njaistudio.jp_kanji_game", "com.njaistudio.japanese_kotoba", "com.mindtwisted.kanjistudy",
        "com.duolingo", "free.programming.programming", "com.udemy.android",
        "com.duckduckgo.mobile.android", "com.stremio.one", "org.videolan.vlc",
        "com.github.libretube", "org.schabi.newpipe", "com.wallpaperscraft.wallpaper",
        "com.rma.bsnl", "com.act.mobile.apps", "com.tvsm.connect", "com.samsung.android.oneconnect",
        "com.msi.mymsi", "com.xsquarestudio.forcelte", "com.zoho.payroll", "com.greytip.ghress",
        "com.microsoft.office.officehubrow", "com.heytap.market", "com.oppo.market",
        "com.nearme.gamecenter", "com.indus.appstore",
        "com.application.zomato", "in.swiggy.android", "in.swiggy.android.instamart",
        "com.makemytrip", "org.digiyatra.org", "in.startv.hotstar", "com.netflix.mediaclient",
        "com.openai.chatgpt", "com.github.android", "com.jndapp.cartoon.crayon.iconpack",
        "com.instagram.basel", "in.org.npci.upiapp", "com.google.android.keep",
        "com.mixplorer", "com.instagram.android", "org.telegram.messenger",
        "com.microsoft.office.outlook", "app.revanced.android.youtube",
        "app.revanced.manager.flutter"
    )
    foreach ($app in $fallbackApps) {
        if (-not ($installedPackages -contains $app)) { continue }
        if ($DryRun) { continue }
        $null = Invoke-AdbShell "am set-standby-bucket $app active"
        $null = Invoke-AdbShell "cmd appops set $app RUN_ANY_IN_BACKGROUND default"
    }
    Write-Host "  Standby buckets & AppOps reset to default." -ForegroundColor Green
}

# =====================================================================
# [4/4] RESTORE SYSTEM SETTINGS & TRACING
# =====================================================================
Write-Host "`n[4/4] Restoring system settings & kernel tracing..." -ForegroundColor Yellow
if ($DryRun) {
    Write-Host "  [DRY RUN] Would restore device_idle_constants, send_action_app_error, private_dns, persist.traced.enable" -ForegroundColor DarkGray
} else {
    if ($hasSnapshot -and $snapshot.previousSettings) {
        $prev = $snapshot.previousSettings
        if ([string]::IsNullOrWhiteSpace($prev.device_idle_constants) -or $prev.device_idle_constants -eq "null") {
            $null = Invoke-AdbShell "settings delete global device_idle_constants"
        } else {
            $null = Invoke-AdbShell "settings put global device_idle_constants $($prev.device_idle_constants)"
        }

        if ([string]::IsNullOrWhiteSpace($prev.send_action_app_error) -or $prev.send_action_app_error -eq "null") {
            $null = Invoke-AdbShell "settings delete global send_action_app_error"
        } else {
            $null = Invoke-AdbShell "settings put global send_action_app_error $($prev.send_action_app_error)"
        }

        if ([string]::IsNullOrWhiteSpace($prev.private_dns_mode) -or $prev.private_dns_mode -eq "null") {
            $null = Invoke-AdbShell "settings put global private_dns_mode opportunistic"
        } else {
            $null = Invoke-AdbShell "settings put global private_dns_mode $($prev.private_dns_mode)"
        }

        if ([string]::IsNullOrWhiteSpace($prev.private_dns_specifier) -or $prev.private_dns_specifier -eq "null") {
            $null = Invoke-AdbShell "settings delete global private_dns_specifier"
        } else {
            $null = Invoke-AdbShell "settings put global private_dns_specifier $($prev.private_dns_specifier)"
        }

        if ($prev.PSObject.Properties["wifi_scan_always_enabled"]) {
            if ([string]::IsNullOrWhiteSpace($prev.wifi_scan_always_enabled) -or $prev.wifi_scan_always_enabled -eq "null") {
                $null = Invoke-AdbShell "settings delete global wifi_scan_always_enabled"
            } else {
                $null = Invoke-AdbShell "settings put global wifi_scan_always_enabled $($prev.wifi_scan_always_enabled)"
            }
        }

        if ($prev.PSObject.Properties["ble_scan_always_enabled"]) {
            if ([string]::IsNullOrWhiteSpace($prev.ble_scan_always_enabled) -or $prev.ble_scan_always_enabled -eq "null") {
                $null = Invoke-AdbShell "settings delete global ble_scan_always_enabled"
            } else {
                $null = Invoke-AdbShell "settings put global ble_scan_always_enabled $($prev.ble_scan_always_enabled)"
            }
        }

        if ($prev.PSObject.Properties["mobile_data_always_on"]) {
            if ([string]::IsNullOrWhiteSpace($prev.mobile_data_always_on) -or $prev.mobile_data_always_on -eq "null") {
                $null = Invoke-AdbShell "settings delete global mobile_data_always_on"
            } else {
                $null = Invoke-AdbShell "settings put global mobile_data_always_on $($prev.mobile_data_always_on)"
            }
        }

        if ($prev.PSObject.Properties["oplus_customize_wifi_smart_connect"]) {
            if ([string]::IsNullOrWhiteSpace($prev.oplus_customize_wifi_smart_connect) -or $prev.oplus_customize_wifi_smart_connect -eq "null") {
                $null = Invoke-AdbShell "settings delete global oplus_customize_wifi_smart_connect"
            } else {
                $null = Invoke-AdbShell "settings put global oplus_customize_wifi_smart_connect $($prev.oplus_customize_wifi_smart_connect)"
            }
        }

        if ($prev.PSObject.Properties["auto_wifi"]) {
            if ([string]::IsNullOrWhiteSpace($prev.auto_wifi) -or $prev.auto_wifi -eq "null") {
                $null = Invoke-AdbShell "settings delete global auto_wifi"
            } else {
                $null = Invoke-AdbShell "settings put global auto_wifi $($prev.auto_wifi)"
            }
        }

        if ($prev.PSObject.Properties["network_scoring_ui_enabled"]) {
            if ([string]::IsNullOrWhiteSpace($prev.network_scoring_ui_enabled) -or $prev.network_scoring_ui_enabled -eq "null") {
                $null = Invoke-AdbShell "settings delete global network_scoring_ui_enabled"
            } else {
                $null = Invoke-AdbShell "settings put global network_scoring_ui_enabled $($prev.network_scoring_ui_enabled)"
            }
        }

        if ($prev.PSObject.Properties["cached_apps_freezer"]) {
            if ([string]::IsNullOrWhiteSpace($prev.cached_apps_freezer) -or $prev.cached_apps_freezer -eq "null") {
                $null = Invoke-AdbShell "settings delete global cached_apps_freezer"
            } else {
                $null = Invoke-AdbShell "settings put global cached_apps_freezer $($prev.cached_apps_freezer)"
            }
        }

        if ($prev.PSObject.Properties["activity_starts_logging_enabled"]) {
            if ([string]::IsNullOrWhiteSpace($prev.activity_starts_logging_enabled) -or $prev.activity_starts_logging_enabled -eq "null") {
                $null = Invoke-AdbShell "settings delete global activity_starts_logging_enabled"
            } else {
                $null = Invoke-AdbShell "settings put global activity_starts_logging_enabled $($prev.activity_starts_logging_enabled)"
            }
        }

        if ($prev.PSObject.Properties["adaptive_battery_management_enabled"]) {
            if ([string]::IsNullOrWhiteSpace($prev.adaptive_battery_management_enabled) -or $prev.adaptive_battery_management_enabled -eq "null") {
                $null = Invoke-AdbShell "settings delete global adaptive_battery_management_enabled"
            } else {
                $null = Invoke-AdbShell "settings put global adaptive_battery_management_enabled $($prev.adaptive_battery_management_enabled)"
            }
        }

        if ($prev.PSObject.Properties["limit_ad_tracking"]) {
            if ([string]::IsNullOrWhiteSpace($prev.limit_ad_tracking) -or $prev.limit_ad_tracking -eq "null") {
                $null = Invoke-AdbShell "settings delete secure limit_ad_tracking"
            } else {
                $null = Invoke-AdbShell "settings put secure limit_ad_tracking $($prev.limit_ad_tracking)"
            }
        }

        if ($prev.PSObject.Properties["advertising_id"]) {
            if ([string]::IsNullOrWhiteSpace($prev.advertising_id) -or $prev.advertising_id -eq "null") {
                $null = Invoke-AdbShell "settings delete secure advertising_id"
            } else {
                $null = Invoke-AdbShell "settings put secure advertising_id $($prev.advertising_id)"
            }
        }

        if ($prev.PSObject.Properties["double_tap_to_wake"]) {
            if ([string]::IsNullOrWhiteSpace($prev.double_tap_to_wake) -or $prev.double_tap_to_wake -eq "null") {
                $null = Invoke-AdbShell "settings delete secure double_tap_to_wake"
            } else {
                $null = Invoke-AdbShell "settings put secure double_tap_to_wake $($prev.double_tap_to_wake)"
            }
        }

        if ($prev.PSObject.Properties["double_wake_status"]) {
            if ([string]::IsNullOrWhiteSpace($prev.double_wake_status) -or $prev.double_wake_status -eq "null") {
                $null = Invoke-AdbShell "settings delete system double_wake_status"
            } else {
                $null = Invoke-AdbShell "settings put system double_wake_status $($prev.double_wake_status)"
            }
        }

        $tracedVal = if ([string]::IsNullOrWhiteSpace($prev.persist_traced_enable)) { "1" } else { $prev.persist_traced_enable }
        $null = Invoke-AdbShell "setprop persist.traced.enable $tracedVal"
    }
    if ($hasSnapshot -and $snapshot.dozeWhitelistRemoved) {
        foreach ($wlPkg in @($snapshot.dozeWhitelistRemoved)) {
            if ($wlPkg -and ($installedPackages -contains $wlPkg)) {
                $null = Invoke-AdbShell "dumpsys deviceidle whitelist +$wlPkg"
            }
        }
    }
    if (-not ($hasSnapshot -and $snapshot.previousSettings)) {
        $null = Invoke-AdbShell "settings delete global device_idle_constants"
        $null = Invoke-AdbShell "settings delete global send_action_app_error"
        $null = Invoke-AdbShell "settings put global private_dns_mode opportunistic"
        $null = Invoke-AdbShell "settings delete global private_dns_specifier"
        $null = Invoke-AdbShell "settings put global wifi_scan_always_enabled 1"
        $null = Invoke-AdbShell "settings put global ble_scan_always_enabled 1"
        $null = Invoke-AdbShell "settings put global mobile_data_always_on 1"
        $null = Invoke-AdbShell "settings put global oplus_customize_wifi_smart_connect 1"
        $null = Invoke-AdbShell "settings put global auto_wifi 1"
        $null = Invoke-AdbShell "settings put global network_scoring_ui_enabled 1"
        $null = Invoke-AdbShell "settings delete global cached_apps_freezer"
        $null = Invoke-AdbShell "settings delete global activity_starts_logging_enabled"
        $null = Invoke-AdbShell "settings delete global adaptive_battery_management_enabled"
        $null = Invoke-AdbShell "settings delete secure limit_ad_tracking"
        $null = Invoke-AdbShell "settings delete secure advertising_id"
        $null = Invoke-AdbShell "settings put secure double_tap_to_wake 1"
        $null = Invoke-AdbShell "settings put system double_wake_status 1"
        $null = Invoke-AdbShell "setprop persist.traced.enable 1"
    }
    Write-Host "  Settings and kernel tracing restored." -ForegroundColor Green
}

Write-Host "`nRollback Complete! Please restart your phone." -ForegroundColor Cyan
