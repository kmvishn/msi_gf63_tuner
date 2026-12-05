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
- [7. Network & Ad-Blocking (Private DNS)](#7-network--ad-blocking-private-dns)
- [8. Kernel & Profiling Overhead Suppression](#8-kernel--profiling-overhead-suppression)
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
- **Upgrade History:** Maintained continuously from ColorOS 15 to Android 17 without a factory reset.

---

## 🛡️ Core Philosophy & Safety Net
1. **Zero `pm uninstall`:** No packages are permanently uninstalled. Everything is managed through `pm disable-user --user 0`, permission flags, or Android Standby Buckets. (On Android 17 / SDK 37, the OS also blocks `pm uninstall --user 0` on preinstalled system apps anyway.)
2. **User 0 Isolation:** All package queries and disables target `--user 0` so App Clone / Dual Apps / Work Profiles are never disturbed or miscounted.
3. **Dynamic Role & Dependency Protection:** Before changing anything, `tune.ps1` checks `dumpsys device_policy` (aborts on work/school MDM devices) and dynamically resolves your active **Launcher, Keyboard, Dialer, SMS, Browser, Assistant, Camera, and WebView** so core roles can never be touched.
4. **ColorOS Dependency Guards:**
   - `com.coloros.pictorial` is explicitly protected (disabling/removing it breaks ColorOS lock-screen settings).
   - `com.heytap.mcs` is explicitly protected (required by HeyTap Cloud, Quick Pairing, and App Market).
   - `com.oplus.statistics.rom` is intentionally left enabled because `com.oplus.mediacontroller` declares it as a dependency on ColorOS.
5. **Exact State-Snapshot Rollback:** `tune.ps1` writes `state-snapshot.json` before modifying settings, standby buckets, or notification permissions—so `rollback.ps1` never re-enables apps that were already off beforehand and restores your exact prior buckets and Private DNS mode.

---

## ⚡ Summary of Optimizations

| Category | Action | Benefit |
| :--- | :--- | :--- |
| **Performance** | Force AOT Compilation (`speed-profile`) | Eradicates JIT CPU overhead and micro-stutters post-OTA upgrade |
| **Storage** | Safe Cache Trim (`pm trim-caches 999G`) | Purges stale OS upgrade temporary caches and extraction blobs |
| **Standby Battery** | Quick-Doze Acceleration | Enters light sleep in 1 min, deep sleep in 5 min (vs stock 30 min) |
| **Background Churn** | Standby Bucket 45 (Restricted) | Forbids background activity on shopping, travel, and idle secondary apps |
| **Telemetry & Ads** | Freezes push-ad daemons, feeds & loggers | Halts background logging, Lock Screen Magazine (`com.heytap.pictorial`), and promo spam |
| **App Store Nags** | Revokes + locks `POST_NOTIFICATIONS` | Silences App Market / Game Center / Indus Appstore even where ColorOS blocks `appops` |
| **Network & Privacy**| System-Wide Private DNS (AdGuard) | Blocks in-app ads and tracking beacons without VPN battery overhead |
| **Kernel Latency** | Disables Perfetto Traced Probes | Frees up continuous kernel tracepoint monitoring and memory buffers |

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
# ColorOS Diagnostic & ROM Telemetry
adb shell pm disable-user --user 0 com.oplus.logkit
adb shell pm disable-user --user 0 com.debug.loggerui
adb shell pm disable-user --user 0 com.oplus.postmanservice
adb shell pm disable-user --user 0 com.oplus.trafficmonitor
adb shell pm disable-user --user 0 com.oplus.onetrace

# Promotional Engines, Feeds & Partner Preloads
adb shell pm disable-user --user 0 com.oplus.member
adb shell pm disable-user --user 0 com.oplus.tips
adb shell pm disable-user --user 0 com.oplus.contentportal
adb shell pm disable-user --user 0 com.oplus.upgradeguide
adb shell pm disable-user --user 0 com.heytap.colorfulengine
adb shell pm disable-user --user 0 com.heytap.pictorial
adb shell pm disable-user --user 0 com.heytap.store
adb shell pm disable-user --user 0 com.nearme.gamecenter
adb shell pm disable-user --user 0 com.finshell.fin

# Google Telemetry & Background Scanners
adb shell pm disable-user --user 0 com.google.android.feedback
adb shell pm disable-user --user 0 com.google.android.printservice.recommendation
adb shell pm disable-user --user 0 com.google.android.apps.wellbeing
```

*(Note: ColorOS 17 blocks disabling certain protected system apps like `com.heytap.market`, `com.heytap.htms`, `com.coloros.assistantscreen`, `com.nearme.instant.platform`, `com.oplus.olc`, and `com.oplus.stdid` with `new state: default` or a root error. `tune.ps1` handles refusals cleanly and silences `com.heytap.market` in Step 4 instead.)*

---

## 4. Silencing Non-Play App Stores (ColorOS 17 Fix)

On ColorOS 17 / Android 17, `cmd appops set` over ADB is blocked (`uid 2000 does not have android.permission.MANAGE_APP_OPS_MODES`), and `com.heytap.market` (App Market) refuses `pm disable-user`. Instead, `tune.ps1` revokes and locks notification permissions on Android 13+ and restricts their standby bucket:

```bash
adb shell pm revoke com.heytap.market android.permission.POST_NOTIFICATIONS
adb shell pm set-permission-flags com.heytap.market android.permission.POST_NOTIFICATIONS user-set user-fixed
adb shell am set-standby-bucket com.heytap.market restricted
```
Applied to installed non-Play stores (`com.heytap.market`, `com.oppo.market`, `com.nearme.gamecenter` if disable was refused, and `com.indus.appstore`). Never touches Google Play Store (`com.android.vending`).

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

---

## 6. App Standby Buckets (Restricted Mode)

Instead of uninstalling or disabling secondary apps, we assign them to Android's **Restricted Standby Bucket (Level 45)**:

```bash
adb shell am set-standby-bucket <package_name> restricted
```
*(Apps currently in bucket `5` / `exempted` or `50` / `never` are skipped automatically.)*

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

## 7. Network & Ad-Blocking (Private DNS)

```bash
adb shell settings put global private_dns_mode hostname
adb shell settings put global private_dns_specifier dns.adguard-dns.com
```
- Operates natively at the OS network stack with zero VPN daemon overhead.
- *Can be toggled anytime in:* **Settings > Connection & sharing > Private DNS**.

---

## 8. Kernel & Profiling Overhead Suppression

```bash
adb shell setprop persist.traced.enable 0
adb shell settings put global send_action_app_error 0
```
- Disables continuous Perfetto kernel tracepoint monitoring (`traced`, `traced_probes`) after reboot.
- Stops background packaging and dispatch of diagnostic crash telemetry.

---

## 9. Hardware & ColorOS Settings Recommendations

1. **Virtual RAM / RAM Expansion -> OFF (`persist.sys.oplus.nandswap = false`):**
   With 12GB/16GB LPDDR5X RAM, NAND swap adds flash wear and micro-stutters.
2. **Smart 5G -> ENABLED:**
   *Settings > Mobile network > More settings > Smart 5G*.
3. **Screen Colour Mode -> NATURAL:**
   *Settings > Display & brightness > Screen colour mode > Natural*.
4. **App Market Post-Install Ad Screen & Hot Apps -> OFF:**
   *App Market > Settings* -> turn off **"Security test for apps not from App Market"** (removes the ad/recommendation screen after every Play Store install) and **"Hot apps & hot games"**, then long-press and remove any sponsored `Apps` / `Games` shortcut tiles on the home screen. *(Or pass `-CleanAppMarketUI` to `tune.ps1` while the phone is unlocked.)*
5. **Lock Screen Magazine & Recommendations -> OFF:**
   - *Settings > Wallpapers & style > Lock screen magazine* -> **Off**
   - Long-press home screen > *Home screen settings > App suggestions* -> **Off**
   - *Settings > Additional settings > Get recommendations* (or *Privacy > Ads & privacy*) -> **Off**
6. **Snappier UI without Developer Options:**
   *Settings > Accessibility > Remove animations* works even after Developer Options is switched off (unlike Developer Options animation scales, which ColorOS resets).
7. **Developer Options -> TURN OFF AFTER TUNING:**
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
- [ ] Camera (photo + video) and Gallery open properly
- [ ] Messaging notifications arrive on time
- [ ] Play Store opens without App Market post-install ad screens
- [ ] Banking and UPI apps open normally

---

## 12. Complete Rollback Reference

If you ever wish to manually revert an individual component without running `rollback.ps1`:

```bash
# Restore a frozen package
adb shell pm enable <package_name>

# Restore App Market notifications
adb shell pm clear-permission-flags com.heytap.market android.permission.POST_NOTIFICATIONS user-set user-fixed
adb shell pm grant com.heytap.market android.permission.POST_NOTIFICATIONS

# Reset Standby Bucket to Automatic
adb shell am set-standby-bucket <package_name> active

# Reset Doze & crash reporting parameters to factory stock
adb shell settings delete global device_idle_constants
adb shell settings delete global send_action_app_error

# Reset Private DNS to Automatic
adb shell settings put global private_dns_mode opportunistic
adb shell settings delete global private_dns_specifier

# Re-Enable System Tracing
adb shell setprop persist.traced.enable 1
```
