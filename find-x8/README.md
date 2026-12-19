# OPPO Find X8 Optimization Guide (ColorOS 15 / ColorOS 17 / Android 17)

A battle-tested, non-destructive, zero-risk optimization guide and automation script for the **OPPO Find X8** (MediaTek Dimensity 9400, ColorOS 15/17, Android 17).

Designed specifically for **daily-driver devices upgraded over-the-air (OTA) across major Android releases without a factory reset**, maintaining 100% stability, flawless banking/UPI app compatibility, full biometric security, and zero lost data.

---

## 📋 Table of Contents
- [Target Hardware & Platform](#-target-hardware--platform)
- [Core Philosophy & Safety Net](#-core-philosophy--safety-net)
- [Summary of Optimizations](#-summary-of-optimizations)
- [1. Ahead-Of-Time (AOT) ART Compilation](#1-ahead-of-time-aot-art-compilation)
- [2. Post-OTA Temporary Cache Purge](#2-post-ota-temporary-cache-purge)
- [3. Bloatware, Feeds & Telemetry Freezing](#3-bloatware-feeds--telemetry-freezing)
- [4. Silencing Non-Play App Stores (ColorOS 17 Fix)](#4-silencing-non-play-app-stores-coloros-17-fix)
- [5. Quick-Doze & Standby Battery Tuning](#5-quick-doze--standby-battery-tuning)
- [6. App Standby Buckets (Restricted Mode)](#6-app-standby-buckets-restricted-mode)
- [7. Network, Scanning & Ad-Blocking (Private DNS)](#7-network-scanning--ad-blocking-private-dns)
- [8. Kernel, Freezer & Profiling Overhead Suppression](#8-kernel-freezer--profiling-overhead-suppression)
- [9. Hardware & ColorOS Settings Recommendations](#9-hardware--coloros-settings-recommendations)
- [10. Automated Scripts (`tune.ps1` & `rollback.ps1`)](#10-automated-scripts-tuneps1--rollbackps1)
- [11. Post-Reboot Verification Checklist](#11-post-reboot-verification-checklist)
- [12. Complete Rollback Reference](#12-complete-rollback-reference)

---

## 📱 Target Hardware & Platform
- **Device:** OPPO Find X8 (CPH2651 / Global & Indian variants)
- **SoC:** MediaTek Dimensity 9400 (TSMC 3nm, 1x Cortex-X925, 3x Cortex-X4, 4x Cortex-A720)
- **Memory & Storage:** 12GB / 16GB LPDDR5X RAM + UFS 4.0 Storage
- **Battery:** 5630 mAh Silicon-Carbon Glacier Battery
- **OS Baseline:** Android 17 / ColorOS 17 (Target SDK 37, Linux Kernel 6.6)
- **Upgrade History:** Verified across both ColorOS 15 → 17 OTA upgrades and a clean ColorOS 17.0.2 factory reset (`CPH2651IN`).

---

## 🛡️ Core Philosophy & Safety Net
1. **Zero `pm uninstall`:** No packages are permanently uninstalled. Everything is managed through `pm disable-user --user 0`, permission flags, or Android Standby Buckets. (On Android 17 / SDK 37, the OS also blocks `pm uninstall --user 0` on preinstalled system apps anyway.)
2. **User 0 Isolation:** All package queries and disables target `--user 0` so App Clone / Dual Apps / Work Profiles are never disturbed or miscounted.
3. **Dynamic Role & Dependency Protection:** Before changing anything, `tune.ps1` checks `dumpsys device_policy` (aborts on work/school MDM devices) and dynamically resolves your active **Launcher, Keyboard, Dialer, SMS, Browser, Assistant, Camera, and WebView** so core roles can never be touched.
4. **ColorOS Dependency Guards:**
   - `com.coloros.pictorial` is explicitly protected (disabling/removing it breaks ColorOS lock-screen settings).
   - `com.heytap.mcs` is explicitly protected (required by HeyTap Cloud, Quick Pairing, and App Market).
   - `com.oplus.statistics.rom` is intentionally left enabled because `com.oplus.mediacontroller` declares it as a dependency on ColorOS.
   - `com.oplus.aiunit` is explicitly protected (required for ColorOS Gallery AI Editor and lockscreen depth-effect wallpapers).
   - `com.heytap.colorfulengine` is explicitly protected (required for ColorOS 17 Wallpapers & style / Flux themes).
   - `com.oplus.metis` is explicitly protected (core context/event engine tied to Calendar, Wallet, and SystemUI widgets).
   - `com.oplus.obrain` & `com.oplus.powermonitor` are intentionally omitted so ColorOS **Settings → Battery** usage graphs stay accurate.
   - `com.oplus.cosa` is left enabled for Game Space / gaming frame & touch hooks (e.g., Free Fire MAX).
5. **Exact State-Snapshot Rollback:** `tune.ps1` writes `state-snapshot.json` (preserving prior keys across re-runs) before modifying settings, standby buckets, AppOps, Doze whitelist entries, or notification permissions—so `rollback.ps1` never re-enables apps that were already off beforehand and restores your exact prior state.

---

## ⚡ Summary of Optimizations

| Category | Action | Benefit |
| :--- | :--- | :--- |
| **Performance** | Force AOT Compilation (`speed-profile`) | Eradicates JIT CPU overhead and micro-stutters post-OTA upgrade |
| **Storage** | Safe Cache Trim (`pm trim-caches 999G`) | Purges stale OS upgrade temporary caches and extraction blobs |
| **Standby Battery** | Quick-Doze Acceleration + Whitelist Trim | Enters light sleep in 1 min, deep sleep in 1–5 min, drops unused Doze whitelist entries |
| **Background Churn** | Standby Bucket 45 + `RUN_ANY_IN_BACKGROUND` | Restricts background activity on shopping, travel, and idle secondary apps |
| **Radios & Scanning** | Disables always-on Wi-Fi/BLE scan & smart switch | Stops background scanning, `auto_wifi`, `oplus_customize_wifi_smart_connect`, and keeps cell data sleeping on Wi-Fi |
| **App Freezer** | `cached_apps_freezer=enabled` + Adaptive Battery | Suspends cached apps with zero CPU instead of churning or cold-relaunching |
| **Telemetry & Ads** | Freezes push-ad daemons, AI extras, feeds & loggers | Halts background logging, Privacy Sandbox ad services, Lock Screen Magazine, and partner stubs |
| **App Store Nags** | Revokes + locks `POST_NOTIFICATIONS` | Silences App Market / Game Center / Indus Appstore where shell permissions permit |
| **Network & Privacy**| Private DNS (AdGuard) + Ad-Tracking flags | Blocks in-app ads/trackers without VPN overhead; sets `limit_ad_tracking=1` & zeroes `advertising_id` |
| **Kernel Latency** | Disables Perfetto Traced & Activity-Start Logs | Frees continuous kernel tracepoint monitoring and diagnostic logging buffers |

---

## 1. Ahead-Of-Time (AOT) ART Compilation

### The Problem
When Android devices undergo major over-the-air upgrades (e.g., ColorOS 15 to Android 17) without a clean wipe, previous pre-compiled code caches (`.odex` / `.vdex`) are invalidated. Apps default to running in **interpreted mode** or on-the-fly **JIT (Just-In-Time) compilation**, which forces the Dimensity 9400 CPU to compile code on the fly during user interaction, resulting in random frame drops, warmth, and battery drain.

### The Solution: `speed-profile`
```bash
adb shell cmd package compile -m speed-profile -a
```

### Why `speed-profile` instead of full `speed`?
- **Full `speed` (`-m speed`):** Compiles 100% of an APK's bytecode into native machine code. This wastes gigabytes of internal storage on dead/unused code and clutters CPU L2/L3 caches.
- **`speed-profile` (`-m speed-profile`):** Uses Android's Profile-Guided Optimization (PGO) baselines to compile **only the hot paths**—app launch sequences, UI feed rendering, and primary interactive functions.

---

## 2. Post-OTA Temporary Cache Purge

```bash
adb shell pm trim-caches 999G
```
Tells Android's `PackageManagerService` to safely sweep temporary installation artifacts, obsolete `.apk` extractions, and leftover OTA cache blobs without touching user data, photos, messages, or login tokens.

---

## 3. Bloatware, Feeds & Telemetry Freezing

Frozen using `pm disable-user --user 0 <package>`:

```bash
# ColorOS / OPlus Diagnostics, AI Engines & Telemetry
adb shell pm disable-user --user 0 com.oplus.logkit
adb shell pm disable-user --user 0 com.debug.loggerui
adb shell pm disable-user --user 0 com.oplus.postmanservice
adb shell pm disable-user --user 0 com.oplus.trafficmonitor
adb shell pm disable-user --user 0 com.oplus.onetrace
adb shell pm disable-user --user 0 com.oplus.crashbox
adb shell pm disable-user --user 0 com.oplus.dmp
adb shell pm disable-user --user 0 com.oplus.aimemory
adb shell pm disable-user --user 0 com.oplus.deepthinker
adb shell pm disable-user --user 0 com.opos.ads
adb shell pm disable-user --user 0 com.heytap.habit.analysis
adb shell pm disable-user --user 0 com.oppo.criticallog
adb shell pm disable-user --user 0 com.oppo.ScoreAppMonitor

# Preinstalled Meta & Windows Stubs (keep microsoft.appmanager if using Link to Windows)
adb shell pm disable-user --user 0 com.facebook.appmanager
adb shell pm disable-user --user 0 com.facebook.services
adb shell pm disable-user --user 0 com.facebook.system
adb shell pm disable-user --user 0 com.microsoft.appmanager

# Promotional Engines, Feeds & Partner Preloads
adb shell pm disable-user --user 0 com.oplus.member
adb shell pm disable-user --user 0 com.oplus.tips
adb shell pm disable-user --user 0 com.oplus.contentportal
adb shell pm disable-user --user 0 com.oplus.upgradeguide
adb shell pm disable-user --user 0 com.coloros.operationManual
adb shell pm disable-user --user 0 com.redteamobile.roaming
adb shell pm disable-user --user 0 com.heytap.pictorial
adb shell pm disable-user --user 0 com.heytap.store
adb shell pm disable-user --user 0 com.nearme.gamecenter
adb shell pm disable-user --user 0 com.finshell.fin

# Google Telemetry, Ad Services & System Loggers
adb shell pm disable-user --user 0 com.google.android.feedback
adb shell pm disable-user --user 0 com.google.android.printservice.recommendation
adb shell pm disable-user --user 0 com.google.android.apps.wellbeing
adb shell pm disable-user --user 0 com.google.android.as
adb shell pm disable-user --user 0 com.google.android.as.oss
adb shell pm disable-user --user 0 com.google.android.aicore
adb shell pm disable-user --user 0 com.google.android.adservices.api
adb shell pm disable-user --user 0 com.android.traceur
adb shell pm disable-user --user 0 com.android.devicediagnostics
adb shell pm disable-user --user 0 com.mediatek.gnssdebugreport

# ColorOS 17.0.2 Fresh-Reset Preloads & AI/Utility Extras (comment out any you use in tune.ps1)
# com.facebook.katana, com.myntra.android, com.fitbit.FitbitMobile, com.oneplus.brickmode,
# com.google.android.apps.subscriptions.red, com.google.android.apps.chromecast.app,
# com.google.android.apps.youtube.music, andes.oplus.documentsreader, com.coloros.onekeylockscreen,
# com.coloros.translate, com.oplus.ai.magicstudio, com.oplus.aiwriter,
# com.coloros.accessibilityassistant, com.coloros.colordirectservice, com.oplus.beaconlink

# Optional Google & ColorOS Extras (comment out any you use in tune.ps1)
# com.android.hotwordenrollment.okgoogle, com.android.hotwordenrollment.xgoogle,
# com.google.android.apps.bard, com.google.android.googlequicksearchbox (clear default Assistant role first),
# com.google.android.youtube, com.google.android.apps.photos, com.google.android.apps.tachyon,
# com.google.android.apps.nbu.files, com.google.android.apps.nbu.paisa.user, com.google.android.apps.walletnfcrel,
# com.google.android.apps.safetyhub, com.google.android.apps.restore, com.google.android.projection.gearhead,
# com.google.ar.core, com.google.android.partnersetup, com.coloros.childrenspace, com.coloros.floatassistant,
# com.oplus.omoji, com.heytap.browser, com.heytap.cloud, com.heytap.market, com.oppo.quicksearchbox,
# com.oplus.themestore
```

*(Note: ColorOS 17.0.2 skips uninstalled regional packages automatically, protects `com.google.android.googlequicksearchbox` while it holds the default Digital Assistant role, and may refuse disabling `com.oplus.themestore` / `com.heytap.market` with `new state: default`. `com.heytap.colorfulengine` is kept protected because **Wallpapers & style** requires it on ColorOS 17.0.2.)*

---

## 4. Silencing Non-Play App Stores (ColorOS 17 Fix)

On ColorOS 17 / Android 17, `cmd appops set` over ADB is blocked (`uid 2000 does not have android.permission.MANAGE_APP_OPS_MODES`), and `com.heytap.market` (App Market) refuses `pm disable-user`. Instead, `tune.ps1` revokes and locks notification permissions on Android 13+ and restricts their standby bucket:

```bash
adb shell pm revoke com.heytap.market android.permission.POST_NOTIFICATIONS
adb shell pm set-permission-flags com.heytap.market android.permission.POST_NOTIFICATIONS user-set user-fixed
adb shell am set-standby-bucket com.heytap.market restricted
```
Applied to installed non-Play stores (`com.heytap.market`, `com.oppo.market`, `com.nearme.gamecenter` if disable was refused, and `com.indus.appstore`). Never touches Google Play Store (`com.android.vending`).

*(On ColorOS 17.0.2, shell `uid 2000` also hits `SecurityException: REVOKE_RUNTIME_PERMISSIONS` / `MANAGE_APP_OPS_MODES` unless **Developer options → Disable permission monitoring** is temporarily switched ON. Without that toggle, silence App Market / Theme Store notifications directly in **Settings → Apps**.)*

---

## 5. Quick-Doze & Standby Battery Tuning

### The Problem
Stock Android takes **30+ minutes** of zero movement while stationary before initiating deep sleep. When carried in a pocket or handled periodically, the phone rarely reaches deep sleep, causing persistent 1.5%–2.5%/hour standby drain.

### The Solution: Balanced Quick-Doze
```bash
adb shell "settings put global device_idle_constants light_after_inactive_to=60000,light_pre_idle_to=180000,light_idle_to=300000,light_max_idle_to=900000,inactive_to=300000,sensing_to=0,locating_to=0,motion_inactive_to=120000,idle_after_inactive_to=120000"
```

### Key Parameters:
- `light_after_inactive_to=60000`: Light Doze engages **1 minute** after screen off (suspends non-essential background sync).
- `inactive_to=300000`: Deep Doze begins after **5 minutes** of stillness (down from 30 mins).
- `sensing_to=0, locating_to=0`: Eliminates battery-wasting GPS/sensor checks before sleeping.
- **Robustness Guarantee:** High-priority FCM push notifications (WhatsApp, Telegram, Phone calls, SMS, Banking alerts) bypass Doze automatically. Morning alarms and timers remain 100% reliable.
- **Note on ColorOS 17.0.2:** `dumpsys deviceidle` on this build natively enforces an even faster `1 min` `inactive_to` / `idle_after_inactive_to`.

### Doze Whitelist Cleanup
Removes unnecessary entries from the user Doze whitelist (restored automatically by `rollback.ps1`):
```bash
adb shell dumpsys deviceidle whitelist -app.revanced.manager.flutter
adb shell dumpsys deviceidle whitelist -com.oplus.vip
adb shell dumpsys deviceidle whitelist -com.coloros.activation
adb shell dumpsys deviceidle whitelist -com.android.providers.partnerbookmarks
```

---

## 6. App Standby Buckets (Restricted Mode)

Instead of uninstalling or disabling secondary apps, we assign them to Android's **Restricted Standby Bucket (Level 45)** and set `RUN_ANY_IN_BACKGROUND ignore` (plus `BOOT_COMPLETED ignore` if supported by the ROM; ColorOS 17.0.2 does not expose `BOOT_COMPLETED` as an AppOp, so `tune.ps1` probes it automatically):

```bash
adb shell am set-standby-bucket <package_name> restricted
adb shell cmd appops set <package_name> RUN_ANY_IN_BACKGROUND ignore
```
*(Apps currently in bucket `5` / `exempted` or `50` / `never` are skipped for standby bucket changes—freshly installed unopened apps stay in `never` until opened. Setting `cmd appops` over ADB on ColorOS 17.0.2 requires temporarily enabling **Developer options → Disable permission monitoring**.)*

### What this does:
- The app is blocked from running background jobs, acquiring background wakelocks, or polling the network when not on screen.
- When you tap the app icon, it launches normally with **100% functionality**.

### Apps Placed in Restricted Mode:
- **E-Commerce & Food:** Amazon (`in.amazon.mShop.android.shopping`), Flipkart (`com.flipkart.android`), Zepto (`com.zeptoconsumerapp`), Blinkit (`com.grofers.customerapp`), Zomato (`com.application.zomato`), Swiggy (`in.swiggy.android`), Swiggy Instamart (`in.swiggy.android.instamart`), OLX (`com.olx.southasia`), Slikk (`app.slikk.club`), First Club (`com.firstclub.app`), NxtMeal (`com.localzi.nxtmeal`), DrinkPrime (`waterwala.com.prime`).
- **Rides & Travel:** Uber (`com.ubercab`), Ola (`com.olacabs.customer`), Rapido (`com.rapido.passenger`), Ownly (`com.ownly.customer`), ConfirmTkt (`com.confirmtkt.lite`), Aikyam (`org.cris.aikyam`), Zoomcar (`com.zoomcar`), MakeMyTrip (`com.makemytrip`), DigiYatra (`org.digiyatra.org`), Cleartrip (`com.cleartrip.android`), Abhibus (`com.app.abhibus`), Redbus (`in.redbus.android`), mParivahan (`com.nic.mparivahan`), Umang (`in.gov.umang.negd.g2c`), DigiLocker (`com.digilocker.android`).
- **Banking & Finance (Secondary):** SBI YONO (`com.sbi.lotusintouch`), SBI Card (`com.ge.capital.konysbiapp`), IOB (`com.iob.iobconnect`), CRED (`com.dreamplug.androidapp`), MobiKwik (`com.mobikwik_new`), Angel One (`com.msf.angelmobile`), TVS Credit (`com.tvscs.tvscreditapp`), EarlySalary (`com.earlysalary.android`), PayPal (`com.paypal.android.p2pmobile`), Splitwise (`com.Splitwise.SplitwiseMobile`), ICICI Lombard (`icici.lombard.ghi`).
- **Job Search:** Indeed (`com.indeed.android.jobsearch`), Naukri (`naukriApp.appModules.login`), Internshala (`com.internshala.app`), LinkedIn (`com.linkedin.android`).
- **Authenticators:** Microsoft / Azure (`com.azure.authenticator`), Oracle (`oracle.idm.mobile.authenticator`), Google Authenticator (`com.google.android.apps.authenticator2`).
- **Games & Learning:** Free Fire MAX (`com.dts.freefiremax`), Steam (`com.valvesoftware.android.steam.community`), Duolingo (`com.duolingo`), Kanji Study (`com.mindtwisted.kanjistudy`), Japanese Kotoba / Kanji games, Programming Hub, Udemy.
- **Utilities & Telecom:** DuckDuckGo (`com.duckduckgo.mobile.android`), MyJio (`com.jio.myjio`), BSNL (`com.rma.bsnl`), ACT Fibernet (`com.act.mobile.apps`), TVS Connect, SmartThings, MyMSI, Force LTE, Zoho Payroll, greytHR, Microsoft 365, ChatGPT (`com.openai.chatgpt`), GitHub (`com.github.android`), Stremio, VLC, LibreTube, NewPipe, JioHotstar (`in.startv.hotstar`), Netflix (`com.netflix.mediaclient`), Edits (`com.instagram.basel`), WallpapersCraft, Crayon Icon Pack (`com.jndapp.cartoon.crayon.iconpack`).

---

## 7. Network, Scanning & Ad-Blocking (Private DNS)

```bash
# AdGuard Private DNS
adb shell settings put global private_dns_mode hostname
adb shell settings put global private_dns_specifier dns.adguard-dns.com

# Disable background Wi-Fi / BLE scanning & aggressive radio switching
adb shell settings put global wifi_scan_always_enabled 0
adb shell settings put global ble_scan_always_enabled 0
adb shell settings put global mobile_data_always_on 0
adb shell settings put global oplus_customize_wifi_smart_connect 0
adb shell settings put global auto_wifi 0

# Best-effort ad-tracking flags (GMS also has its own toggle in Privacy > Ads)
adb shell settings put secure limit_ad_tracking 1
adb shell settings put secure advertising_id 00000000-0000-0000-0000-000000000000
```
- Private DNS operates natively at the OS network stack with zero VPN daemon overhead.
- *Can be toggled anytime in:* **Settings > Connection & sharing > Private DNS**.
- `mobile_data_always_on=0` lets cellular data sleep while on Wi-Fi (adds ~0.5–1 s reconnect delay when leaving Wi-Fi).

---

## 8. Kernel, Freezer & Profiling Overhead Suppression

```bash
adb shell setprop persist.traced.enable 0
adb shell settings put global send_action_app_error 0
adb shell settings put global activity_starts_logging_enabled 0
adb shell settings put global cached_apps_freezer enabled
adb shell settings put global adaptive_battery_management_enabled 1
```
- Disables continuous Perfetto kernel tracepoint monitoring (`traced`, `traced_probes`) after reboot.
- Stops background crash telemetry and activity-start diagnostic logging.
- Ensures Android's cgroup `cached_apps_freezer` suspends cached apps at near-zero CPU alongside Adaptive Battery.
- *(The Dimensity 9400 runs MediaTek's `sugov_ext` governor + OPPO's Tidal Engine in SELinux-enforced vendor/kernel space — no root/ADB tuning is needed or recommended.)*

---

## 9. Hardware & ColorOS Settings Recommendations

1. **Virtual RAM / RAM Expansion -> OFF (`persist.sys.oplus.nandswap = false`):**
   With 12GB/16GB LPDDR5X RAM, NAND swap adds flash wear and micro-stutters.
2. **Smart 5G -> ENABLED (or 4G/LTE preferred in weak-signal indoors):**
   *Settings > Mobile network > More settings > Smart 5G*. Also enable **Wi-Fi Calling** indoors.
3. **Refresh Rate, Dark Mode & Wallpaper:**
   *Settings > Display & brightness* -> **Auto-select** (balanced) or **Standard 60 Hz** (max battery backup), **Dark Mode ON**, **Auto-brightness ON**, **30s timeout**, **AOD** set to *Tap-to-show* / *Off*, and prefer a **static wallpaper** over the default animated video wallpaper.
4. **Sleep Standby Optimization & Charging Limit:**
   *Settings > Battery > Advanced settings > Sleep Standby Optimization* -> **ON**, plus **Smart Charging** or **80% Charge Limit**.
5. **Screen Colour Mode -> NATURAL:**
   *Settings > Display & brightness > Screen colour mode > Natural*.
6. **App Market Post-Install Ad Screen & Hot Apps -> OFF:**
   *App Market > Settings* -> turn off **"Security test for apps not from App Market"** (removes the ad/recommendation screen after every Play Store install) and **"Hot apps & hot games"**, then long-press and remove any sponsored `Apps` / `Games` shortcut tiles on the home screen. *(Or pass `-CleanAppMarketUI` to `tune.ps1` while the phone is unlocked.)*
7. **Lock Screen Magazine & Recommendations -> OFF:**
   - *Settings > Wallpapers & style > Lock screen magazine* -> **Off**
   - Long-press home screen > *Home screen settings > App suggestions* -> **Off**
   - *Settings > Security & privacy > Privacy > Ads* -> **Delete advertising ID**
8. **Snappier UI without Developer Options:**
   *Settings > Accessibility > Remove animations* works even after Developer Options is switched off (unlike Developer Options animation scales, which ColorOS resets).
9. **Developer Options -> TURN OFF AFTER TUNING:**
   Turning off Developer Options does **NOT** undo any of these ADB changes, and prevents banking/UPI apps from flagging developer mode.

---

## 10. Automated Scripts (`tune.ps1` & `rollback.ps1`)

Connect your Find X8 via USB (File Transfer + USB Debugging enabled) and run from PowerShell:

```powershell
# Preview every check and planned change without touching the phone
.\tune.ps1 -DryRun

# Run full optimization + verification report
.\tune.ps1

# Optional flags:
.\tune.ps1 -CleanAppMarketUI   # Also automate toggling off App Market ad switches (screen must be unlocked)
.\tune.ps1 -SkipAot            # Skip speed-profile AOT compilation for a fast re-run

# Exact state-aware rollback (uses state-snapshot.json if present)
.\rollback.ps1
.\rollback.ps1 -DryRun
```

---

## 11. Post-Reboot Verification Checklist

After restarting once and turning **Developer Options** back off, verify:
- [ ] Unlock works (PIN, fingerprint, face) & lock screen shows a clean wallpaper
- [ ] Make and receive a phone call & SMS
- [ ] Mobile data, Wi-Fi, and Bluetooth work normally
- [ ] Camera (photo + video), Gallery AI Editor, and lockscreen depth-effect wallpaper work properly
- [ ] Messaging notifications arrive on time
- [ ] Play Store opens without App Market post-install ad screens
- [ ] Banking and UPI apps open normally
- [ ] **Settings → Battery** usage graph still updates normally (`com.oplus.obrain` & `com.oplus.powermonitor` kept enabled)

---

## 12. Complete Rollback Reference

If you ever wish to manually revert an individual component without running `rollback.ps1`:

```bash
# Restore a frozen package
adb shell pm enable <package_name>

# Restore App Market notifications
adb shell pm clear-permission-flags com.heytap.market android.permission.POST_NOTIFICATIONS user-set user-fixed
adb shell pm grant com.heytap.market android.permission.POST_NOTIFICATIONS

# Reset Standby Bucket & AppOps to default
adb shell am set-standby-bucket <package_name> active
adb shell cmd appops set <package_name> RUN_ANY_IN_BACKGROUND default

# Reset Doze, scanning, freezer & logging parameters to factory stock
adb shell settings delete global device_idle_constants
adb shell settings delete global send_action_app_error
adb shell settings put global wifi_scan_always_enabled 1
adb shell settings put global ble_scan_always_enabled 1
adb shell settings put global mobile_data_always_on 1
adb shell settings put global oplus_customize_wifi_smart_connect 1
adb shell settings put global auto_wifi 1
adb shell settings delete global cached_apps_freezer
adb shell settings delete global activity_starts_logging_enabled
adb shell settings delete global adaptive_battery_management_enabled
adb shell settings delete secure limit_ad_tracking
adb shell settings delete secure advertising_id

# Re-add a removed Doze whitelist entry
adb shell dumpsys deviceidle whitelist +<package_name>

# Reset Private DNS to Automatic
adb shell settings put global private_dns_mode opportunistic
adb shell settings delete global private_dns_specifier

# Re-Enable System Tracing
adb shell setprop persist.traced.enable 1
```
