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
using System.IO.Compression;
using System.Reflection;

namespace MsiGf63Tuner.Common.Logs;

/// <summary>
/// A simple logger class for writing logs to
/// the console or a configurable file path.
/// </summary>
public sealed class Logger : IDisposable
{
    /// <summary>
    /// The <see cref="StreamWriter"/> to write log files to.
    /// </summary>
    private StreamWriter LogWriter;

    /// <summary>
    /// Used with <see langword="lock"/> to prevent more
    /// than one thread writing to the console or log file at once.
    /// </summary>
    private readonly object conLock = new();
    private readonly object _fileLock = new();

    /// <summary>
    /// The newline characters to split provided log message lines by.
    /// </summary>
    private static readonly char[] NewLine = ['\r', '\n'];

    /// <summary>
    /// The directory in which log files are saved.
    /// </summary>
    public string LogDir { get; set; }

    /// <summary>
    /// The base name of the log file.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Log files will have the <c>.log</c> extension appended.
    /// </para>
    /// <para>
    /// Archives will have a number appended before the <c>.log</c>
    /// extension, with higher numbers indicating older logs.
    /// </para>
    /// </remarks>
    public string LogName { get; set; }

    private string LogPath => Path.Combine(LogDir, LogName);

    /// <summary>
    /// The maximum number of logs to archive.
    /// </summary>
    public int MaxArchived { get; set; } = 9;

    /// <summary>
    /// How verbose should console logs be?
    /// </summary>
    public LogLevel ConsoleLevel { get; set; } = LogLevel.Info;

    /// <summary>
    /// How verbose should logs written to disk be?
    /// </summary>
    public LogLevel FileLevel { get; set; } = LogLevel.Info;

    /// <summary>
    /// Should the log time be shown in console logs?
    /// </summary>
    public bool TimeToConsole { get; set; }

    /// <summary>
    /// Should the log time be shown in logs written to disk?
    /// </summary>
    public bool TimeToFile { get; set; } = true;

    public Logger()
    {
        Assembly asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        string exePath = asm.Location;

        LogDir = Path.GetDirectoryName(exePath);
        LogName = Path.GetFileName(exePath);
    }

    /// <summary>
    /// <see langword="true"/> when debug-level messages will be recorded by
    /// either the file or console log sink.
    /// </summary>
    public bool IsDebugEnabled => FileLevel >= LogLevel.Debug || ConsoleLevel >= LogLevel.Debug;

    /// <summary>
    /// Writes a Debug event to the <see cref="Logger"/>.
    /// </summary>
    /// <param name="msg">
    /// The message to write to the log.
    /// </param>
    public void Debug(string msg, string module = null)
    {
        if (FileLevel >= LogLevel.Debug)
        {
            LogFile(msg, module, LogLevel.Debug);
        }

        if (ConsoleLevel >= LogLevel.Debug)
        {
            LogConsole(msg, module, LogLevel.Debug);
        }
    }

    /// <summary>
    /// Writes an Info event to the <see cref="Logger"/>.
    /// </summary>
    /// <param name="msg">
    /// The message to write to the log.
    /// </param>
    public void Info(string msg, string module = null)
    {
        if (FileLevel >= LogLevel.Info)
        {
            LogFile(msg, module, LogLevel.Info);
        }

        if (ConsoleLevel >= LogLevel.Info)
        {
            LogConsole(msg, module, LogLevel.Info);
        }
    }

    /// <summary>
    /// Writes a Warning to the <see cref="Logger"/>.
    /// </summary>
    /// <param name="msg">
    /// The message to write to the log.
    /// </param>
    public void Warn(string msg, string module = null)
    {
        if (FileLevel >= LogLevel.Warn)
        {
            LogFile(msg, module, LogLevel.Warn);
        }

        if (ConsoleLevel >= LogLevel.Warn)
        {
            LogConsole(msg, module, LogLevel.Warn);
        }
    }

    /// <summary>
    /// Writes an Error to the <see cref="Logger"/>.
    /// </summary>
    /// <param name="msg">
    /// The message to write to the log.
    /// </param>
    public void Error(string msg, string module = null)
    {
        if (FileLevel >= LogLevel.Error)
        {
            LogFile(msg, module, LogLevel.Error);
        }

        if (ConsoleLevel >= LogLevel.Error)
        {
            LogConsole(msg, module, LogLevel.Error);
        }
    }

    /// <summary>
    /// Writes a Fatal error to the <see cref="Logger"/>. Use when an
    /// application is about to terminate due to a fatal error.
    /// </summary>
    /// <param name="msg">
    /// The message to write to the log.
    /// </param>
    public void Fatal(string msg, string module = null)
    {
        if (FileLevel >= LogLevel.Fatal)
        {
            LogFile(msg, module, LogLevel.Fatal);
        }

        if (ConsoleLevel >= LogLevel.Fatal)
        {
            LogConsole(msg, module, LogLevel.Fatal);
        }
    }

    private static string LogString(string str, LogLevel level, string module, bool date)
    {
        return $"{(date ? $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss.fff}] " : "")}{$"[{level}]",-8}{(module is null ? "" : $"[{module}] ")}{str}";
    }

    /// <summary>
    /// Deletes all archived logs (files ending with .[number].log.gz).
    /// </summary>
    public void DeleteArchived()
    {
        for (int i = 1; i <= MaxArchived; i++)
        {
            try
            {
                File.Delete($"{LogPath}.{i}.log.gz");
            }
            catch (FileNotFoundException) { }
        }
    }

    private void LogFile(string msg, string module, LogLevel level)
    {
        if (msg is null)
        {
            return;
        }

        lock (_fileLock)
        {
            if (LogWriter is null)
            {
                try
                {
                    InitLogFile();
                }
                catch
                {
                    return;
                }
            }

            foreach (string str in msg.Split(NewLine, StringSplitOptions.RemoveEmptyEntries))
            {
                LogWriter.WriteLine(LogString(str, level, module, TimeToFile));
            }
        }
    }

    private void LogConsole(string msg, string module, LogLevel level)
    {
        if (msg is null)
        {
            return;
        }

        lock (conLock)
        {
            ConsoleColor
                bgColour = Console.BackgroundColor,
                fgColour = Console.ForegroundColor;

            switch (level)
            {
                case LogLevel.Fatal:
                    Console.BackgroundColor = ConsoleColor.Yellow;
                    Console.ForegroundColor = ConsoleColor.DarkRed;
                    break;
                case LogLevel.Error:
                    Console.ForegroundColor = ConsoleColor.Red;
                    break;
                case LogLevel.Warn:
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    break;
                case LogLevel.Info:
                    Console.ForegroundColor = ConsoleColor.White;
                    break;
                case LogLevel.Debug:
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    break;
            }

            foreach (string str in msg.Split(NewLine, StringSplitOptions.RemoveEmptyEntries))
            {
                Console.WriteLine(LogString(str, level, module, TimeToConsole));
            }

            Console.BackgroundColor = bgColour;
            Console.ForegroundColor = fgColour;
        }
    }

    /// <summary>
    /// Initialises the log file.
    /// Call before any attempts to write a log file.
    /// </summary>
    private void InitLogFile()
    {
        // create log directory if it doesn't exist already
        // if anyone knows why the fuck Directory.CreateDirectory
        // is doing nothing when running from a windows service and
        // pretending everything is ok i would LOVE to know
        // (workaround in MsiGf63Tuner.App/Program.cs)
        Directory.CreateDirectory(LogDir);

        // Rename old log files, and delete the oldest file if
        // there's too many log files
        for (int i = MaxArchived; i >= 0; i--)
        {
            try
            {
                if (i == MaxArchived)
                {
                    File.Delete($"{LogPath}.{i}.log.gz");
                }
                else
                {
                    File.Move($"{LogPath}.{i}.log.gz", $"{LogPath}.{i + 1}.log.gz");
                }
            }
            catch (FileNotFoundException) { }
        }

        try
        {
            // Set up file streams
            using (FileStream original = File.OpenRead($"{LogPath}.log"))
            using (FileStream compressed = File.Create($"{LogPath}.{1}.log.gz"))
            using (GZipStream gzStream = new(compressed, CompressionLevel.Optimal))
            {
                // Compress the file
                original.CopyTo(gzStream);
            }

            // Delete the unarchived copy of the log
            File.Delete($"{LogPath}.log");
        }
        catch (FileNotFoundException)
        {
            // Log files probably don't exist yet,
            // do nothing to avoid crash
        }

        LogWriter = new StreamWriter($"{LogPath}.log")
        {
            AutoFlush = true
        };
    }

    /// <summary>
    /// Releases all resources used by this <see cref="Logger"/> instance.
    /// </summary>
    public void Dispose()
    {
        LogWriter?.Dispose();
        LogWriter = null;
    }
}
