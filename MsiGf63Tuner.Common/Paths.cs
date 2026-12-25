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

using System;
using System.IO;

namespace MsiGf63Tuner.Common;

public static class Paths
{
    /// <summary>
    /// The GitHub home page.
    /// </summary>
    public static readonly string GitHubUrl = "https://github.com";

    /// <summary>
    /// The project repository.
    /// </summary>
    public static readonly string ProjectRepo = "kmvishn/msi_gf63_tuner";

    /// <summary>
    /// The URL to this project's GitHub page.
    /// </summary>
    public static readonly string ProjectPage = $"{GitHubUrl}/{ProjectRepo}";

    /// <summary>
    /// Legacy upstream data directory (migrated automatically on first launch, kept as backup).
    /// </summary>
    public static readonly string LegacyData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Sparronator9999", "YAMDCC");

    /// <summary>
    /// The path where program data is stored.
    /// </summary>
    /// <remarks>
    /// (C:\ProgramData\kmvishn\msi_gf63_tuner on Windows)
    /// </remarks>
    public static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ProjectRepo.Split('/')[0], ProjectRepo.Split('/')[1]);

    /// <summary>
    /// The path where service logs are saved.
    /// </summary>
    /// <remarks>
    /// (C:\ProgramData\kmvishn\msi_gf63_tuner\Logs on Windows)
    /// </remarks>
    public static readonly string Logs = Path.Combine(Data, "Logs");

    /// <summary>
    /// The path where the config containing common settings is saved.
    /// </summary>
    /// <remarks>
    /// (C:\ProgramData\kmvishn\msi_gf63_tuner\GlobalConfig.xml on Windows)
    /// </remarks>
    public static readonly string GlobalConf = Path.Combine(Data, "GlobalConfig.xml");

    /// <summary>
    /// The path where the currently applied config is saved.
    /// </summary>
    /// <remarks>
    /// (C:\ProgramData\kmvishn\msi_gf63_tuner\CurrentConfigV2.xml on Windows)
    /// </remarks>
    public static readonly string CurrentConfV2 = Path.Combine(Data, "CurrentConfigV2.xml");

    /// <summary>
    /// One-time safe migration from legacy ProgramData folder into <see cref="Data"/>.
    /// Leaves the legacy directory untouched as a backup.
    /// </summary>
    public static void MigrateLegacyDataIfNeeded()
    {
        try
        {
            if (!Directory.Exists(LegacyData))
            {
                return;
            }
            Directory.CreateDirectory(Data);
            foreach (string srcFile in Directory.EnumerateFiles(LegacyData))
            {
                string name = Path.GetFileName(srcFile);
                if (name.Equals("audio_studio.ini", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string dstFile = Path.Combine(Data, name);
                if (!File.Exists(dstFile))
                {
                    File.Copy(srcFile, dstFile, overwrite: false);
                }
            }
        }
        catch
        {
            // Non-fatal: continue with Data directory on next write
        }
    }
}
