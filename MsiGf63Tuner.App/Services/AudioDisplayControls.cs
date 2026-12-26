// This file is part of YAMDCC (Yet Another MSI Dragon Center Clone).
// Copyright © Sparronator9999 and Contributors 2023-2025.
//
// YAMDCC is free software: you can redistribute it and/or modify it
// under the terms of the GNU General Public License as published by the Free
// Software Foundation, either version 3 of the License, or (at your option)
// any later version.
//
// YAMDCC is distributed in the hope that it will be useful, but
// WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY
// or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for
// more details.
//
// You should have received a copy of the GNU General Public License along with
// YAMDCC. If not, see <https://www.gnu.org/licenses/>.

using Microsoft.Win32;
using System;

namespace MsiGf63Tuner.App;

/// <summary>
/// Windows 11 DWM Multi-Plane Overlay (MPO) toggle helper.
/// Disabling MPO (OverlayTestMode=5) eliminates Iris Xe 144Hz Alt-Tab
/// and video micro-stutter (requires a reboot to take effect).
/// </summary>
internal static class AudioDisplayControls
{
    private const string DwmKeyPath = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string MpoValueName = "OverlayTestMode";
    private const string MpoMinFpsValueName = "OverlayMinFPS";
    private const int MpoDisableValue = 5;

    public static bool IsMpoDisabled()
    {
        try
        {
            using RegistryKey k = Registry.LocalMachine.OpenSubKey(DwmKeyPath);
            if (k?.GetValue(MpoValueName) is int val)
            {
                return val == MpoDisableValue;
            }
        }
        catch { }
        return false;
    }

    public static DeviceToggleResult SetMpoDisabled(bool disable)
    {
        try
        {
            using RegistryKey k = Registry.LocalMachine.CreateSubKey(DwmKeyPath, writable: true);
            if (k is null)
            {
                return new DeviceToggleResult { Success = false, Message = "Registry access failed" };
            }

            if (disable)
            {
                k.SetValue(MpoValueName, MpoDisableValue, RegistryValueKind.DWord);
                // Win11 24H2/25H2/26300 companion key: stops DWM dynamic overlay-mode swaps on Alt+Tab
                k.SetValue(MpoMinFpsValueName, 0, RegistryValueKind.DWord);
                return new DeviceToggleResult { Success = true, RebootRequired = true, Message = "MPO OFF + MinFPS=0 (reboot)" };
            }

            k.DeleteValue(MpoValueName, throwOnMissingValue: false);
            k.DeleteValue(MpoMinFpsValueName, throwOnMissingValue: false);
            return new DeviceToggleResult { Success = true, RebootRequired = true, Message = "MPO ON (reboot)" };
        }
        catch (Exception ex)
        {
            return new DeviceToggleResult { Success = false, Message = ex.Message };
        }
    }
}
