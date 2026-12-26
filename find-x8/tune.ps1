<#
.SYNOPSIS
    Automated, non-destructive optimization script for OPPO Find X8 (ColorOS 15/17, Android 17).
.DESCRIPTION
    Applies safe, 100% reversible performance, privacy, and battery optimizations via ADB:
    - Preflight checks: single authorized device, User 0 isolation, MDM/Work-profile guard,
      and dynamic protected-role resolution (Launcher, Keyboard, Dialer, SMS, Camera, WebView)
    - Captures a pre-tuning state snapshot (state-snapshot.json) for exact rollback
    - Measures before/after metrics (/data storage, dexopt compilation state, PSS RAM)
    - Purges post-OTA temporary upgrade caches
    - Freezes verified telemetry, diagnostic, and promo packages (zero pm uninstall)
    - Silences non-Play app store notifications (pm revoke + USER_FIXED)
    - Tunes Quick-Doze deep sleep parameters & disables Perfetto kernel tracing probes
    - Enables system-wide AdGuard Private DNS
    - Restricts background churn on secondary apps via Standby Buckets (Level 45)
    - Pre-compiles hot paths with AOT speed-profile
    - Optional -CleanAppMarketUI to toggle off App Market install-ad & Hot Apps switches
    - Optional -DryRun to preview every check and action without changing anything
.EXAMPLE
    .\tune.ps1
    .\tune.ps1 -DryRun
    .\tune.ps1 -CleanAppMarketUI
    .\tune.ps1 -SkipAot
#>

[CmdletBinding()]
param(
    [switch]$DryRun,
    [switch]$SkipAot,
    [switch]$CleanAppMarketUI
)

$ErrorActionPreference = "Continue"
$Invariant = [Globalization.CultureInfo]::InvariantCulture
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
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
    throw "ADB was not found in PATH or standard directories. Install Google SDK Platform-Tools (e.g. 'winget install Google.PlatformTools')."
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

function Get-BucketName {
    param([string]$RawValue)
    switch ($RawValue.Trim()) {
        "5"  { return "exempted" }
        "10" { return "active" }
        "20" { return "working_set" }
        "30" { return "frequent" }
        "40" { return "rare" }
        "45" { return "restricted" }
        "50" { return "never" }
        default {
            if ($RawValue -match "^(active|working_set|frequent|rare|restricted)$") {
                return $Matches[1]
            }
            return $null
        }
    }
}

function Get-DataStorageKB {
    $lines = Invoke-AdbShell -Command "df /data" -AsLines
    foreach ($line in $lines) {
        if ($line -match "^Filesystem") { continue }
        $parts = ($line.Trim() -split "\s+")
        if ($parts.Count -ge 4 -and $parts[1] -match "^\d+$" -and $parts[2] -match "^\d+$" -and $parts[3] -match "^\d+$") {
            return [PSCustomObject]@{
                UsedKB  = [long]$parts[2]
                AvailKB = [long]$parts[3]
            }
        }
    }
    return $null
}

function Get-DexoptSummary {
    $lines = Invoke-AdbShell -Command "dumpsys package dexopt" -AsLines
    $counts = @{
        "speed-profile" = 0
        "speed"         = 0
        "verify"        = 0
        "other"         = 0
    }
    foreach ($line in $lines) {
        if ($line -match "\[status=([^\]]+)\]") {
            $status = $Matches[1]
            if ($counts.ContainsKey($status)) {
                $counts[$status]++
            } else {
                $counts["other"]++
            }
        }
    }
    return $counts
}

function Get-MeminfoPssMapKB {
    $lines = Invoke-AdbShell -Command "dumpsys meminfo" -AsLines
    $map = @{}
    $inPss = $false
    foreach ($line in $lines) {
        if ($line -match "Total PSS by process:") {
            $inPss = $true
            continue
        }
        if ($inPss) {
            if ($line -match "^\s*Total PSS by") { break }
            if ($line -match "^\s*([\d,]+)K:\s+([^\s(]+)") {
                $kb = [long]($Matches[1] -replace ",", "")
                $proc = $Matches[2]
                $pkg = ($proc -split ":")[0]
                if ($map.ContainsKey($pkg)) {
                    $map[$pkg] += $kb
                } else {
                    $map[$pkg] = $kb
                }
            }
        }
    }
    return $map
}

function Get-ProtectedPackages {
    param([int]$SdkVersion)
    $protected = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)

    # Hard denylist (core Android, Google services, ColorOS safety dependencies)
    @(
        "android", "com.android.systemui", "com.android.settings", "com.android.shell",
        "com.android.phone", "com.android.server.telecom", "com.android.vending",
        "com.google.android.gms", "com.google.android.gsf", "com.google.android.webview",
        "com.android.webview", "com.google.android.setupwizard", "com.android.provision",
        "com.coloros.pictorial",    # Unsafe on ColorOS: breaks lock-screen settings if removed/disabled
        "com.heytap.mcs",           # Dependency of HeyTap Cloud, App Market, and Quick Pairing
        "com.oplus.statistics.rom", # Dependency of com.oplus.mediacontroller on ColorOS
        "com.oplus.aiunit",         # Needed for ColorOS Gallery AI Editor & depth-effect wallpapers
        "com.oplus.metis",          # Core context/event engine (Calendar, Wallet, SystemUI widgets)
        "com.heytap.colorfulengine",# Needed for ColorOS 17 Wallpapers & style / Flux themes
        "com.oplus.healthservice"   # Required for built-in step counter widget / Shelf step tracking
    ) | ForEach-Object { [void]$protected.Add($_) }

    # Dynamic role resolution
    $homeOut = Invoke-AdbShell "cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.HOME"
    if ($homeOut -match "([a-zA-Z0-9_.]+)/") { [void]$protected.Add($Matches[1]) }

    $imeOut = Invoke-AdbShell "settings get secure default_input_method"
    if ($imeOut -match "([a-zA-Z0-9_.]+)/") { [void]$protected.Add($Matches[1]) }

    $camOut = Invoke-AdbShell "cmd package resolve-activity --brief -a android.media.action.IMAGE_CAPTURE"
    if ($camOut -match "([a-zA-Z0-9_.]+)/" -and $Matches[1] -notmatch "ResolverActivity") {
        [void]$protected.Add($Matches[1])
    }

    $webviewOut = Invoke-AdbShell "dumpsys webviewupdate"
    if ($webviewOut -match "Current WebView package\s*\(([^,)]+)") {
        [void]$protected.Add($Matches[1].Trim())
    }

    if ($SdkVersion -ge 29) {
        foreach ($role in @(
            "android.app.role.DIALER",
            "android.app.role.SMS",
            "android.app.role.BROWSER",
            "android.app.role.ASSISTANT"
        )) {
            $holders = Invoke-AdbShell "cmd role get-role-holders $role"
            if ($holders) {
                foreach ($h in ($holders -split "\s+")) {
                    if ($h -match "^[a-zA-Z0-9_.]+$") { [void]$protected.Add($h) }
                }
            }
        }
    }

    return $protected
}

function Invoke-AppMarketUICleanup {
    Write-Host "`n[Bonus] Cleaning App Market install-ad & Hot Apps UI switches..." -ForegroundColor Yellow
    $launch = Invoke-AdbShell "am start -n com.heytap.market/com.oplus.market.setting.ExpSettingActivity"
    if ($launch -match "Error|Exception|Permission Denial") {
        Write-Host "  Could not open App Market settings ($launch). Change manually in App Market > Settings." -ForegroundColor DarkYellow
        return
    }
    Start-Sleep -Seconds 2

    $titles = @(
        "Security test for apps not from App Market",
        "Hot apps & hot games"
    )
    foreach ($title in $titles) {
        $toggled = $false
        for ($scroll = 0; $scroll -lt 4; $scroll++) {
            $null = Invoke-AdbShell "uiautomator dump /sdcard/ui.xml"
            $xmlText = Invoke-AdbShell "cat /sdcard/ui.xml"
            $null = Invoke-AdbShell "rm -f /sdcard/ui.xml"
            if (-not $xmlText -or $xmlText -notmatch "<hierarchy") { break }

            try {
                [xml]$xml = $xmlText
            } catch {
                break
            }

            $nodes = $xml.SelectNodes("//node")
            $targetNode = $nodes | Where-Object { $_.text -eq $title } | Select-Object -First 1
            if ($targetNode -and $targetNode.bounds -match "\[(\d+),(\d+)\]\[(\d+),(\d+)\]") {
                $ty1 = [int]$Matches[2]; $ty2 = [int]$Matches[4]
                # Find the small checkable switch overlapping vertically with the title row
                $switchNode = $nodes | Where-Object {
                    $_.checkable -eq "true" -and
                    $_.bounds -match "\[(\d+),(\d+)\]\[(\d+),(\d+)\]" -and
                    ([int]$Matches[3] - [int]$Matches[1]) -lt 300 -and
                    ([int]$Matches[2] -le $ty2) -and ([int]$Matches[4] -ge $ty1)
                } | Select-Object -First 1

                if ($switchNode -and $switchNode.bounds -match "\[(\d+),(\d+)\]\[(\d+),(\d+)\]") {
                    if ($switchNode.checked -eq "false") {
                        Write-Host "  '$title' is already OFF." -ForegroundColor Gray
                        $toggled = $true
                        break
                    }
                    $cx = [int](([int]$Matches[1] + [int]$Matches[3]) / 2)
                    $cy = [int](([int]$Matches[2] + [int]$Matches[4]) / 2)
                    $null = Invoke-AdbShell "input tap $cx $cy"
                    Start-Sleep -Milliseconds 700
                    Write-Host "  Toggled OFF: '$title'" -ForegroundColor Green
                    $toggled = $true
                    break
                }
            }
            $null = Invoke-AdbShell "input swipe 540 1600 540 600 400"
            Start-Sleep -Milliseconds 600
        }
        if (-not $toggled) {
            Write-Host "  '$title' not found automatically (screen locked or localized). Toggle manually in App Market > Settings." -ForegroundColor DarkYellow
        }
    }
    $null = Invoke-AdbShell "input keyevent KEYCODE_HOME"
}

# =====================================================================
# PHASE 0: PREFLIGHT & DEVICE VERIFICATION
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
    if ($deviceLines | Where-Object { $_ -match "\bunauthorized\b" }) {
        Write-Error "Phone is unauthorized. Unlock the screen and tap 'Allow' on the USB debugging prompt."
    } else {
        Write-Error "No authorized device connected via ADB. Connect via USB, enable USB Debugging, and set mode to File Transfer."
    }
    return
}
if ($readyDevices.Count -gt 1) {
    Write-Error "Multiple ADB devices connected. Disconnect extra devices so only your Find X8 is attached."
    return
}

$brand = Invoke-AdbShell "getprop ro.product.brand"
$model = Invoke-AdbShell "getprop ro.product.model"
$marketName = Invoke-AdbShell "getprop ro.vendor.oplus.market.name"
$androidRel = Invoke-AdbShell "getprop ro.build.version.release"
$sdkRaw = Invoke-AdbShell "getprop ro.build.version.sdk"
$sdk = if ($sdkRaw -match "^\d+$") { [int]$sdkRaw } else { 37 }
$colorOs = Invoke-AdbShell "getprop ro.build.version.opporom"
if (-not $colorOs) { $colorOs = Invoke-AdbShell "getprop ro.build.version.oplusrom.display" }

$displayName = if ($marketName) { "$marketName ($model)" } else { "$brand $model" }
Write-Host "Connected: $displayName | Android $androidRel (SDK $sdk) | ColorOS $colorOs" -ForegroundColor Green

# MDM / Work Profile Check
$devicePolicy = Invoke-AdbShell "dumpsys device_policy"
if ($devicePolicy -match "Device Owner:|Profile Owner \(User 0\):") {
    Write-Error "Work/School Device Owner or Profile Owner detected on User 0. Aborting to protect managed device."
    return
}

# =====================================================================
# INVENTORY, SAFETY NET & BEFORE SNAPSHOT
# =====================================================================
Write-Host "`nScanning User 0 packages and capturing pre-tuning snapshot..." -ForegroundColor Gray
$installedPackages = @(Invoke-AdbShell "pm list packages --user 0 -u" -AsLines | ForEach-Object { ($_ -replace "^package:", "").Trim() })
$activePackages    = @(Invoke-AdbShell "pm list packages --user 0" -AsLines    | ForEach-Object { ($_ -replace "^package:", "").Trim() })
$disabledBefore    = @(Invoke-AdbShell "pm list packages --user 0 -d" -AsLines | ForEach-Object { ($_ -replace "^package:", "").Trim() })

$protectedPackages = Get-ProtectedPackages -SdkVersion $sdk
Write-Host ("User 0 packages: {0} active, {1} already disabled, {2} protected core/role packages" -f $activePackages.Count, $disabledBefore.Count, $protectedPackages.Count) -ForegroundColor Gray

# Before measurements
$storageBefore = Get-DataStorageKB
$dexoptBefore  = Get-DexoptSummary
$pssBeforeMap  = Get-MeminfoPssMapKB

# Define target lists
$telemetryPackages = @(
    # ColorOS / OPlus Diagnostics, Ad Engines & Telemetry
    # Protected/omitted: com.oplus.statistics.rom (mediacontroller), com.oplus.aiunit (Gallery AI Editor),
    # com.oplus.metis (context/event engine), com.oplus.obrain & com.oplus.powermonitor (Battery usage graphs)
    "com.oplus.logkit",
    "com.debug.loggerui",
    "com.oplus.postmanservice",
    "com.oplus.trafficmonitor",
    "com.oplus.onetrace",
    "com.oplus.crashbox",
    "com.oplus.dmp",
    "com.oplus.aimemory",
    "com.oplus.deepthinker",
    "com.opos.ads",
    "com.heytap.habit.analysis",
    "com.oppo.criticallog",
    "com.oppo.ScoreAppMonitor",

    # Preinstalled Meta & Windows Stubs (disable Link to Windows only if unused)
    "com.facebook.appmanager",
    "com.facebook.services",
    "com.facebook.system",
    "com.microsoft.appmanager",

    # Promotional Engines, Feeds & Partner Preloads
    "com.oplus.member",
    "com.oplus.tips",
    "com.oplus.contentportal",
    "com.oplus.upgradeguide",
    "com.coloros.operationManual",
    "com.redteamobile.roaming", # ORoaming virtual SIM data store
    "com.heytap.pictorial",     # Lock Screen Magazine feed (com.coloros.pictorial stays protected)
    "com.heytap.store",         # OPPO Store promo hub
    "com.nearme.gamecenter",    # Game Center (falls back to mute if ColorOS refuses disable)
    "com.finshell.fin",         # Preloaded FinShell Pay credit app

    # Google Telemetry & Background Scanners
    "com.google.android.feedback",
    "com.google.android.printservice.recommendation",
    "com.google.android.apps.wellbeing",
    "com.google.android.as",    # Android System Intelligence (Live Caption, Smart Reply, etc.)
    "com.google.ar.lens",       # Google Lens
    "com.oplus.aiassistant",    # OPPO AI Assistant

    # Fresh ColorOS 17.0.2 Preloads (remove any line you use)
    "com.facebook.katana",
    "com.myntra.android",
    "com.fitbit.FitbitMobile",
    "com.oneplus.brickmode",                  # Zen Space
    "com.google.android.apps.subscriptions.red", # Google One
    "com.google.android.apps.chromecast.app", # Google Home
    "com.google.android.apps.youtube.music",  # Stock YT Music
    "andes.oplus.documentsreader",            # OPPO Docs Reader
    "com.coloros.onekeylockscreen",           # One-key lock shortcut
    "com.coloros.translate",                  # OPPO Translate
    "com.oplus.ai.magicstudio",               # AI Studio (separate from Gallery AI Editor)

    # Optional Google & ColorOS Extras (comment out any you use)
    "com.android.hotwordenrollment.okgoogle",
    "com.android.hotwordenrollment.xgoogle",
    "com.google.android.apps.bard",           # Gemini
    "com.google.android.googlequicksearchbox",# Google app / Circle to Search
    "com.google.android.youtube",             # Stock YouTube
    "com.google.android.apps.photos",         # Google Photos
    "com.google.android.apps.tachyon",        # Google Meet
    "com.google.android.apps.nbu.files",      # Files by Google
    "com.google.android.apps.nbu.paisa.user", # Google Pay
    "com.google.android.apps.walletnfcrel",   # Google Wallet
    "com.google.android.apps.safetyhub",      # Personal Safety
    "com.google.android.apps.restore",        # Data Restore Tool
    "com.google.android.projection.gearhead", # Android Auto
    "com.google.ar.core",                     # ARCore
    "com.google.android.partnersetup",
    "com.coloros.childrenspace",              # Kid Space
    "com.coloros.floatassistant",             # Assistive Ball
    "com.oplus.omoji",                        # Omoji avatars
    "com.heytap.browser",                     # OPPO Browser
    "com.heytap.cloud",                       # HeyTap Cloud
    "com.heytap.market",                      # App Market (falls back to mute if refused)
    "com.oppo.quicksearchbox",                # Global Search
    "com.oplus.themestore",                   # Theme Store (kept if ColorOS refuses disable)

    # Extra ColorOS 17 AI & Unused Connectivity (com.oplus.cosa kept for gaming; com.oplus.aiunit stays protected)
    "com.google.android.aicore",              # Gemini Nano on-device runtime
    "com.google.android.as.oss",              # Private Compute Services (companion to com.google.android.as)
    "com.oplus.aiwriter",                     # AI Writer floating buttons
    "com.coloros.accessibilityassistant",     # Smart Sidebar AI scan assistant
    "com.coloros.colordirectservice",         # Direct Service contextual shortcuts
    "com.oplus.beaconlink",                   # Offline BT walkie-talkie

    # Remaining System Loggers & Ad Targeting APIs (leave com.google.mainline.* apex modules alone)
    "com.android.traceur",                    # System Tracing logger
    "com.android.devicediagnostics",          # Device Diagnostics reporter
    "com.mediatek.gnssdebugreport",           # MediaTek GNSS/GPS debug logger
    "com.google.android.adservices.api",      # Privacy Sandbox Ad Services

    # Orphaned AI Sensing, Diagnostics, Search Pre-Indexer & Unused ML/Enterprise Modules
    "com.oplus.gleanerservice",               # Smart Data Sensing (feeds disabled aimemory)
    "com.oplus.qualityprotect",               # Background stability/diagnostic uploader
    "com.oplus.tai.borderpresearch",          # Global/edge search pre-indexer
    "com.google.android.gms.location.history",# Google Maps Timeline / Location History
    "com.google.android.apps.work.clouddpc",  # Enterprise Work DPC (unused on personal phones)
    "com.google.android.federatedcompute",    # On-device federated ML model training
    "com.google.android.ondevicepersonalization.services", # Privacy Sandbox ad/ML personalization
    "com.oplus.owkservice",                   # Background work/sync scheduler
    "com.oplus.devicehub",                    # OPPO tablet/PC multi-screen collaboration
    "com.oplus.account"                       # OPPO ID account daemon
)

# Unnecessary entries to drop from the user Doze whitelist (re-added by rollback.ps1)
$dozeWhitelistToRemove = @(
    "app.revanced.manager.flutter",
    "com.azure.authenticator",
    "com.google.android.apps.authenticator2",
    "oracle.idm.mobile.authenticator",
    "com.oplus.vip",
    "com.coloros.activation",
    "com.android.providers.partnerbookmarks"
)

# Preinstalled non-Play app stores to silence (Notifications revoked + USER_FIXED + restricted bucket)
$storesToMute = @(
    "com.heytap.market",
    "com.oppo.market",
    "com.nearme.gamecenter",
    "com.indus.appstore"
)

$restrictedApps = @(
    # E-Commerce & Delivery
    "in.amazon.mShop.android.shopping", "com.flipkart.android", "com.zeptoconsumerapp",
    "com.grofers.customerapp", "com.jio.myjio", "com.olx.southasia", "com.localzi.nxtmeal",
    "waterwala.com.prime", "app.slikk.club", "com.firstclub.app",
    "com.application.zomato", "in.swiggy.android", "in.swiggy.android.instamart",

    # Travel & Rides
    "com.ubercab", "com.olacabs.customer", "com.rapido.passenger", "com.ownly.customer",
    "com.confirmtkt.lite", "org.cris.aikyam", "com.zoomcar", "com.nic.mparivahan",
    "in.gov.umang.negd.g2c", "com.digilocker.android", "com.cleartrip.android",
    "com.app.abhibus", "in.redbus.android", "com.makemytrip", "org.digiyatra.org",

    # Banking & Finance (Secondary)
    "com.sbi.lotusintouch", "com.ge.capital.konysbiapp", "com.iob.iobconnect",
    "com.dreamplug.androidapp", "com.mobikwik_new", "com.msf.angelmobile",
    "com.tvscs.tvscreditapp", "com.earlysalary.android", "com.paypal.android.p2pmobile",
    "com.Splitwise.SplitwiseMobile", "icici.lombard.ghi",

    # Professional & Job Search
    "com.indeed.android.jobsearch", "naukriApp.appModules.login",
    "com.internshala.app", "com.linkedin.android",

    # Authenticators
    "com.azure.authenticator", "oracle.idm.mobile.authenticator",
    "com.google.android.apps.authenticator2",

    # Games, Learning & Media
    "com.dts.freefiremax", "com.valvesoftware.android.steam.community",
    "com.njaistudio.jp_kanji_game", "com.njaistudio.japanese_kotoba",
    "com.mindtwisted.kanjistudy", "com.duolingo", "free.programming.programming",
    "com.udemy.android", "com.duckduckgo.mobile.android", "com.stremio.one",
    "org.videolan.vlc", "com.github.libretube", "org.schabi.newpipe",
    "com.wallpaperscraft.wallpaper", "in.startv.hotstar", "com.netflix.mediaclient",
    "com.openai.chatgpt", "com.github.android", "com.jndapp.cartoon.crayon.iconpack",
    "com.instagram.basel",

    # Utilities & Telecom
    "com.rma.bsnl", "com.act.mobile.apps", "com.tvsm.connect",
    "com.samsung.android.oneconnect", "com.msi.mymsi", "com.xsquarestudio.forcelte",
    "com.zoho.payroll", "com.greytip.ghress", "com.microsoft.office.officehubrow",
    "in.org.npci.upiapp", "com.google.android.keep", "com.mixplorer",
    "com.instagram.android", "org.telegram.messenger", "com.microsoft.office.outlook",
    "app.revanced.android.youtube", "app.revanced.manager.flutter"
)

# Capture pre-change settings & per-app states for exact rollback.
# If state-snapshot.json already exists, preserve the original pre-tuning baseline so re-runs stay idempotent.
$existingSnapshot = $null
if (Test-Path $SnapshotPath) {
    try {
        $existingSnapshot = Get-Content -Path $SnapshotPath -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        $existingSnapshot = $null
    }
}

$prevSettingsObj = if ($existingSnapshot -and $existingSnapshot.previousSettings) { $existingSnapshot.previousSettings } else { $null }
function Get-SavedOrLiveSetting {
    param(
        [string]$Key,
        [string]$ReadCommand
    )
    if ($prevSettingsObj -and $prevSettingsObj.PSObject.Properties[$Key]) {
        return $prevSettingsObj.$Key
    }
    return (Invoke-AdbShell $ReadCommand)
}

$snapshot = [ordered]@{
    capturedAt          = if ($existingSnapshot -and $existingSnapshot.capturedAt) { $existingSnapshot.capturedAt } else { (Get-Date).ToString("o") }
    lastUpdatedAt       = (Get-Date).ToString("o")
    device              = $displayName
    sdk                 = $sdk
    disabledBefore      = if ($existingSnapshot -and $existingSnapshot.disabledBefore) { @($existingSnapshot.disabledBefore) } else { $disabledBefore }
    newlyDisabled       = if ($existingSnapshot -and $existingSnapshot.newlyDisabled) { @($existingSnapshot.newlyDisabled) } else { @() }
    mutedNotifications  = @{}   # pkg -> $true if granted before
    previousBuckets     = @{}   # pkg -> prior bucket name
    previousAppOps      = @{}   # pkg -> @{ opName = priorMode }
    dozeWhitelistRemoved = if ($existingSnapshot -and $existingSnapshot.dozeWhitelistRemoved) { @($existingSnapshot.dozeWhitelistRemoved) } else { @() }
    previousSettings    = [ordered]@{
        device_idle_constants               = Get-SavedOrLiveSetting "device_idle_constants"               "settings get global device_idle_constants"
        send_action_app_error               = Get-SavedOrLiveSetting "send_action_app_error"               "settings get global send_action_app_error"
        wifi_scan_always_enabled            = Get-SavedOrLiveSetting "wifi_scan_always_enabled"            "settings get global wifi_scan_always_enabled"
        ble_scan_always_enabled             = Get-SavedOrLiveSetting "ble_scan_always_enabled"             "settings get global ble_scan_always_enabled"
        mobile_data_always_on               = Get-SavedOrLiveSetting "mobile_data_always_on"               "settings get global mobile_data_always_on"
        oplus_customize_wifi_smart_connect  = Get-SavedOrLiveSetting "oplus_customize_wifi_smart_connect"  "settings get global oplus_customize_wifi_smart_connect"
        auto_wifi                           = Get-SavedOrLiveSetting "auto_wifi"                           "settings get global auto_wifi"
        network_scoring_ui_enabled          = Get-SavedOrLiveSetting "network_scoring_ui_enabled"          "settings get global network_scoring_ui_enabled"
        cached_apps_freezer                 = Get-SavedOrLiveSetting "cached_apps_freezer"                 "settings get global cached_apps_freezer"
        activity_starts_logging_enabled     = Get-SavedOrLiveSetting "activity_starts_logging_enabled"     "settings get global activity_starts_logging_enabled"
        adaptive_battery_management_enabled = Get-SavedOrLiveSetting "adaptive_battery_management_enabled" "settings get global adaptive_battery_management_enabled"
        limit_ad_tracking                   = Get-SavedOrLiveSetting "limit_ad_tracking"                   "settings get secure limit_ad_tracking"
        advertising_id                      = Get-SavedOrLiveSetting "advertising_id"                      "settings get secure advertising_id"
        double_tap_to_wake                  = Get-SavedOrLiveSetting "double_tap_to_wake"                  "settings get secure double_tap_to_wake"
        double_wake_status                  = Get-SavedOrLiveSetting "double_wake_status"                  "settings get system double_wake_status"
        private_dns_mode                    = Get-SavedOrLiveSetting "private_dns_mode"                    "settings get global private_dns_mode"
        private_dns_specifier               = Get-SavedOrLiveSetting "private_dns_specifier"               "settings get global private_dns_specifier"
        persist_traced_enable               = Get-SavedOrLiveSetting "persist_traced_enable"               "getprop persist.traced.enable"
    }
}
if ($existingSnapshot -and $existingSnapshot.mutedNotifications) {
    foreach ($p in $existingSnapshot.mutedNotifications.PSObject.Properties) {
        $snapshot.mutedNotifications[$p.Name] = [bool]$p.Value
    }
}
if ($existingSnapshot -and $existingSnapshot.previousBuckets) {
    foreach ($p in $existingSnapshot.previousBuckets.PSObject.Properties) {
        $snapshot.previousBuckets[$p.Name] = $p.Value
    }
}
if ($existingSnapshot -and $existingSnapshot.previousAppOps) {
    foreach ($p in $existingSnapshot.previousAppOps.PSObject.Properties) {
        $opMap = @{}
        if ($p.Value) {
            foreach ($op in $p.Value.PSObject.Properties) {
                $opMap[$op.Name] = $op.Value
            }
        }
        $snapshot.previousAppOps[$p.Name] = $opMap
    }
}

# =====================================================================
# [1/7] POST-OTA CACHE SWEEP
# =====================================================================
Write-Host "`n[1/7] Purging post-OTA temporary upgrade caches..." -ForegroundColor Yellow
if ($DryRun) {
    Write-Host "  [DRY RUN] Would run: pm trim-caches 999G" -ForegroundColor DarkGray
} else {
    $res = Invoke-AdbShell "pm trim-caches 999G"
    Write-Host "  Cache sweep complete." -ForegroundColor Green
}

# =====================================================================
# [2/7] FREEZE TELEMETRY, FEEDS & PROMO BLOATWARE
# =====================================================================
Write-Host "`n[2/7] Freezing telemetry, feeds, and promotional packages..." -ForegroundColor Yellow
$disabledThisRun = New-Object System.Collections.Generic.List[string]
$refusedDisable  = New-Object System.Collections.Generic.List[string]

foreach ($pkg in $telemetryPackages) {
    if ($protectedPackages.Contains($pkg)) {
        Write-Host "  $pkg -> [PROTECTED] skipped for safety" -ForegroundColor DarkCyan
        continue
    }
    if (-not ($installedPackages -contains $pkg)) {
        Write-Host "  $pkg -> [SKIPPED] not installed" -ForegroundColor DarkGray
        continue
    }
    if ($disabledBefore -contains $pkg) {
        Write-Host "  $pkg -> [ALREADY OFF]" -ForegroundColor DarkGray
        continue
    }
    if ($DryRun) {
        Write-Host "  $pkg -> [DRY RUN] would disable for user 0" -ForegroundColor Gray
        continue
    }

    $res = Invoke-AdbShell "pm disable-user --user 0 $pkg"
    if ($res -match "new state:\s*disabled-user") {
        $disabledThisRun.Add($pkg)
        Write-Host "  $pkg -> disabled" -ForegroundColor Green
    } else {
        $refusedDisable.Add($pkg)
        Write-Host "  $pkg -> [REFUSED] ($res)" -ForegroundColor DarkYellow
    }
}
$mergedDisabled = New-Object System.Collections.Generic.List[string]
foreach ($p in $snapshot.newlyDisabled) {
    if ($p -and -not $mergedDisabled.Contains($p)) { $mergedDisabled.Add($p) }
}
foreach ($p in $disabledThisRun) {
    if ($p -and -not $mergedDisabled.Contains($p)) { $mergedDisabled.Add($p) }
}
$snapshot.newlyDisabled = @($mergedDisabled)

# =====================================================================
# [3/7] SILENCE NON-PLAY APP STORES (NOTIFICATIONS + STANDBY)
# =====================================================================
Write-Host "`n[3/7] Silencing non-Play app store notifications..." -ForegroundColor Yellow
foreach ($store in $storesToMute) {
    if (-not ($activePackages -contains $store)) {
        continue
    }
    if ($disabledThisRun -contains $store -or $disabledBefore -contains $store) {
        Write-Host "  $store -> already disabled, no mute needed" -ForegroundColor DarkGray
        continue
    }
    if ($sdk -lt 33) {
        Write-Host "  $store -> SDK $sdk < 33; turn off notifications manually in Settings > Apps." -ForegroundColor DarkYellow
        continue
    }

    $pkgDump = Invoke-AdbShell "dumpsys package $store"
    $wasGranted = $pkgDump -match "android\.permission\.POST_NOTIFICATIONS:\s*granted=true"

    if ($DryRun) {
        Write-Host "  $store -> [DRY RUN] would revoke & lock POST_NOTIFICATIONS (wasGranted=$wasGranted)" -ForegroundColor Gray
        continue
    }

    if (-not $snapshot.mutedNotifications.ContainsKey($store)) {
        $snapshot.mutedNotifications[$store] = $wasGranted
    }
    $revRes = Invoke-AdbShell "pm revoke $store android.permission.POST_NOTIFICATIONS"
    $flgRes = Invoke-AdbShell "pm set-permission-flags $store android.permission.POST_NOTIFICATIONS user-set user-fixed"
    $verify = Invoke-AdbShell "dumpsys package $store"
    if ($verify -match "android\.permission\.POST_NOTIFICATIONS:\s*granted=false[^\r\n]*USER_FIXED") {
        Write-Host "  $store -> notifications revoked & USER_FIXED" -ForegroundColor Green
    } else {
        Write-Host "  $store -> [WARN] flag verification incomplete ($revRes $flgRes)" -ForegroundColor DarkYellow
    }

    if ($sdk -ge 30) {
        $curBucket = Get-BucketName (Invoke-AdbShell "am get-standby-bucket $store")
        if ($curBucket -and $curBucket -notin @("exempted", "never", "restricted")) {
            if (-not $snapshot.previousBuckets.ContainsKey($store)) {
                $snapshot.previousBuckets[$store] = $curBucket
            }
            $null = Invoke-AdbShell "am set-standby-bucket $store restricted"
            Write-Host "  $store -> Standby: Restricted (45) [was: $curBucket]" -ForegroundColor Gray
        }
    }
}

# =====================================================================
# [4/7] QUICK-DOZE, SCANNING, AD PRIVACY & KERNEL PROFILING OVERHEAD
# =====================================================================
Write-Host "`n[4/7] Applying Quick-Doze, background scanning, ad-tracking & tracing tweaks..." -ForegroundColor Yellow
$dozeConfig = "light_after_inactive_to=60000,light_pre_idle_to=180000,light_idle_to=300000,light_max_idle_to=900000,inactive_to=300000,sensing_to=0,locating_to=0,motion_inactive_to=120000,idle_after_inactive_to=120000"
if ($DryRun) {
    Write-Host "  [DRY RUN] Would set device_idle_constants, send_action_app_error=0, persist.traced.enable=0" -ForegroundColor DarkGray
    Write-Host "  [DRY RUN] Would set wifi_scan_always_enabled=0, ble_scan_always_enabled=0" -ForegroundColor DarkGray
    Write-Host "  [DRY RUN] Would set mobile_data_always_on=0, oplus_customize_wifi_smart_connect=0, auto_wifi=0" -ForegroundColor DarkGray
    Write-Host "  [DRY RUN] Would set cached_apps_freezer=enabled, activity_starts_logging_enabled=0, adaptive_battery_management_enabled=1" -ForegroundColor DarkGray
    Write-Host "  [DRY RUN] Would set secure limit_ad_tracking=1, advertising_id=00000000-0000-0000-0000-000000000000" -ForegroundColor DarkGray
    Write-Host "  [DRY RUN] Would set secure double_tap_to_wake=0, system double_wake_status=0" -ForegroundColor DarkGray
} else {
    $null = Invoke-AdbShell "settings put global device_idle_constants $dozeConfig"
    $null = Invoke-AdbShell "settings put global send_action_app_error 0"
    $null = Invoke-AdbShell "settings put global wifi_scan_always_enabled 0"
    $null = Invoke-AdbShell "settings put global ble_scan_always_enabled 0"
    $null = Invoke-AdbShell "settings put global mobile_data_always_on 0"
    $null = Invoke-AdbShell "settings put global oplus_customize_wifi_smart_connect 0"
    $null = Invoke-AdbShell "settings put global auto_wifi 0"
    $null = Invoke-AdbShell "settings put global network_scoring_ui_enabled 0"
    $null = Invoke-AdbShell "settings put global cached_apps_freezer enabled"
    $null = Invoke-AdbShell "settings put global activity_starts_logging_enabled 0"
    $null = Invoke-AdbShell "settings put global adaptive_battery_management_enabled 1"
    $null = Invoke-AdbShell "settings put secure limit_ad_tracking 1"
    $null = Invoke-AdbShell "settings put secure advertising_id 00000000-0000-0000-0000-000000000000"
    $null = Invoke-AdbShell "settings put secure double_tap_to_wake 0"
    $null = Invoke-AdbShell "settings put system double_wake_status 0"
    $null = Invoke-AdbShell "setprop persist.traced.enable 0"
    Write-Host "  Quick-Doze, scanning, freezer, ad-tracking, and kernel tracing tweaks applied." -ForegroundColor Green

    $wlLines = Invoke-AdbShell "dumpsys deviceidle whitelist" -AsLines
    $removedWl = New-Object System.Collections.Generic.List[string]
    foreach ($p in $snapshot.dozeWhitelistRemoved) {
        if ($p -and -not $removedWl.Contains($p)) { $removedWl.Add($p) }
    }
    foreach ($wlPkg in $dozeWhitelistToRemove) {
        if ($wlLines | Where-Object { $_ -match "^user,$([regex]::Escape($wlPkg))," }) {
            $null = Invoke-AdbShell "dumpsys deviceidle whitelist -$wlPkg"
            if (-not $removedWl.Contains($wlPkg)) { $removedWl.Add($wlPkg) }
            Write-Host "  Doze whitelist removed: $wlPkg" -ForegroundColor Gray
        }
    }
    $snapshot.dozeWhitelistRemoved = @($removedWl)
}

# =====================================================================
# [5/7] SYSTEM-WIDE ADGUARD PRIVATE DNS
# =====================================================================
Write-Host "`n[5/7] Enabling AdGuard Private DNS..." -ForegroundColor Yellow
if ($DryRun) {
    Write-Host "  [DRY RUN] Would set private_dns_mode=hostname (dns.adguard-dns.com)" -ForegroundColor DarkGray
} else {
    $null = Invoke-AdbShell "settings put global private_dns_mode hostname"
    $null = Invoke-AdbShell "settings put global private_dns_specifier dns.adguard-dns.com"
    Write-Host "  Private DNS active: dns.adguard-dns.com" -ForegroundColor Green
}

# =====================================================================
# [6/7] RESTRICT BACKGROUND CHURN ON SECONDARY APPS (BUCKET 45 + APPOPS)
# =====================================================================
Write-Host "`n[6/7] Restricting background execution & AppOps on secondary apps..." -ForegroundColor Yellow
$restrictedCount = 0
$appOpsUpdatedCount = 0
$targetAppOps = @("RUN_ANY_IN_BACKGROUND")
$bootOpOut = Invoke-AdbShell "cmd appops get android BOOT_COMPLETED"
if ($bootOpOut -notmatch "Unknown operation|Error|Exception") {
    $targetAppOps += "BOOT_COMPLETED"
} else {
    Write-Host "  BOOT_COMPLETED AppOp not supported on this ROM; using RUN_ANY_IN_BACKGROUND." -ForegroundColor DarkGray
}

function Get-AppOpMode {
    param(
        [string]$Package,
        [string]$Op
    )
    $out = Invoke-AdbShell "cmd appops get $Package $Op"
    if ($out -match "(?m)(?:^|:\s*)$([regex]::Escape($Op)):\s*(allow|ignore|deny|default|foreground)") {
        return $Matches[1]
    }
    return "default"
}

if ($sdk -lt 30) {
    Write-Host "  SDK $sdk < 30; restricted standby bucket requires Android 11+. Skipping." -ForegroundColor DarkYellow
} else {
    foreach ($app in $restrictedApps) {
        if ($protectedPackages.Contains($app)) {
            Write-Host "  $app -> [PROTECTED] skipped" -ForegroundColor DarkCyan
            continue
        }
        if (-not ($activePackages -contains $app)) {
            continue
        }
        $curBucket = Get-BucketName (Invoke-AdbShell "am get-standby-bucket $app")
        if ($curBucket -in @("exempted", "never")) {
            Write-Host "  $app -> [SKIPPED] bucket is '$curBucket'" -ForegroundColor DarkGray
            continue
        }

        if ($curBucket -eq "restricted") {
            Write-Host "  $app -> already restricted (45)" -ForegroundColor DarkGray
        } elseif ($DryRun) {
            Write-Host "  $app -> [DRY RUN] would restrict (currently: $curBucket) + AppOps ($($targetAppOps -join ', '))" -ForegroundColor Gray
            continue
        } else {
            if ($curBucket -and -not $snapshot.previousBuckets.ContainsKey($app)) {
                $snapshot.previousBuckets[$app] = $curBucket
            }
            $setRes = Invoke-AdbShell "am set-standby-bucket $app restricted"
            if ($setRes -match "Exception|Error") {
                Write-Host "  $app -> [WARN] $setRes" -ForegroundColor DarkYellow
            } else {
                $restrictedCount++
                Write-Host "  $app -> Restricted (45) [was: $curBucket]" -ForegroundColor Gray
            }
        }

        if (-not $DryRun) {
            if (-not $snapshot.previousAppOps.ContainsKey($app)) {
                $snapshot.previousAppOps[$app] = @{}
            }
            foreach ($op in $targetAppOps) {
                $priorMode = Get-AppOpMode -Package $app -Op $op
                if (-not $snapshot.previousAppOps[$app].ContainsKey($op)) {
                    $snapshot.previousAppOps[$app][$op] = $priorMode
                }
                if ($priorMode -ne "ignore") {
                    $opRes = Invoke-AdbShell "cmd appops set $app $op ignore"
                    if ($opRes -match "Unknown operation|Exception|Error") {
                        Write-Host "  $app -> [WARN] AppOp $op ($opRes)" -ForegroundColor DarkYellow
                    } else {
                        $appOpsUpdatedCount++
                    }
                }
            }
        }
    }
}

# Persist snapshot before AOT (in case user interrupts AOT)
if (-not $DryRun) {
    $json = $snapshot | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText($SnapshotPath, $json, $Utf8NoBom)
    Write-Host "`nSaved exact pre-tuning state snapshot to: $SnapshotPath" -ForegroundColor Cyan
}

# Optional App Market UI switch cleanup
if ($CleanAppMarketUI -and -not $DryRun -and ($activePackages -contains "com.heytap.market")) {
    Invoke-AppMarketUICleanup
}

# =====================================================================
# [7/7] AOT BYTECODE RECOMPILATION (SPEED-PROFILE)
# =====================================================================
Write-Host "`n[7/7] Executing AOT Compilation (speed-profile)..." -ForegroundColor Yellow
if ($SkipAot) {
    Write-Host "  Skipped (-SkipAot specified)." -ForegroundColor DarkGray
} elseif ($DryRun) {
    Write-Host "  [DRY RUN] Would run: cmd package compile -m speed-profile -a" -ForegroundColor DarkGray
} else {
    Write-Host "  Optimizing installed packages natively for Dimensity 9400 (this may take a few minutes)..." -ForegroundColor Gray
    $compRes = Invoke-AdbShell "cmd package compile -m speed-profile -a"
    if ($compRes -match "Failure|Error") {
        Write-Host "  Compilation finished with notes: $compRes" -ForegroundColor DarkYellow
    } else {
        Write-Host "  AOT compilation completed." -ForegroundColor Green
    }
}

# =====================================================================
# VERIFICATION & BEFORE/AFTER REPORT
# =====================================================================
if (-not $DryRun) {
    $disabledAfter = @(Invoke-AdbShell "pm list packages --user 0 -d" -AsLines | ForEach-Object { ($_ -replace "^package:", "").Trim() })
    $storageAfter  = Get-DataStorageKB
    $dexoptAfter   = Get-DexoptSummary

    $pssFreedKB = 0L
    foreach ($pkg in $disabledThisRun) {
        if ($pssBeforeMap.ContainsKey($pkg)) {
            $pssFreedKB += $pssBeforeMap[$pkg]
        }
    }

    $unverifiedDisables = @($disabledThisRun | Where-Object { $disabledAfter -notcontains $_ })

    Write-Host "`n====================== VERIFICATION SUMMARY ======================" -ForegroundColor Cyan
    Write-Host ("  Newly disabled packages : {0} (verified disabled: {1})" -f $disabledThisRun.Count, ($disabledThisRun.Count - $unverifiedDisables.Count))
    if ($refusedDisable.Count -gt 0) {
        Write-Host ("  Refused disable (kept)  : {0}" -f ($refusedDisable -join ", ")) -ForegroundColor DarkYellow
    }
    if ($unverifiedDisables.Count -gt 0) {
        Write-Host ("  Re-enabled by OS?       : {0}" -f ($unverifiedDisables -join ", ")) -ForegroundColor Red
    }
    Write-Host ("  Muted app stores        : {0}" -f $snapshot.mutedNotifications.Count)
    Write-Host ("  Restricted standby apps : {0}" -f $restrictedCount)
    Write-Host ("  AppOps set to ignore    : {0} ({1})" -f $appOpsUpdatedCount, ($targetAppOps -join ", "))
    Write-Host ("  PSS RAM of disabled apps: {0} MB" -f ([math]::Round($pssFreedKB / 1024, 1)).ToString("N1", $Invariant))
    if ($storageBefore -and $storageAfter) {
        $availDeltaMB = [math]::Round(($storageAfter.AvailKB - $storageBefore.AvailKB) / 1024, 1)
        Write-Host ("  /data free space change : {0:+0.0;-0.0;0.0} MB (free now: {1} GB)" -f $availDeltaMB, ([math]::Round($storageAfter.AvailKB / 1048576, 2)).ToString("N2", $Invariant))
    }
    Write-Host ("  Dexopt (before -> after): speed-profile {0} -> {1} | verify {2} -> {3}" -f `
        $dexoptBefore["speed-profile"], $dexoptAfter["speed-profile"], `
        $dexoptBefore["verify"], $dexoptAfter["verify"])
    Write-Host "==================================================================" -ForegroundColor Cyan
    Write-Host "Tuning Complete! Restart your phone once, then verify calls, SMS, biometrics, and banking apps." -ForegroundColor Cyan
}
