using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Oraclover;

internal static class AppErrorLog
{
    private const long MaximumLogSizeBytes = 5 * 1024 * 1024;
    private static readonly object SyncRoot = new object();
    private static string? activeLogPath;

    internal static string LogFilePath
    {
        get
        {
            lock (SyncRoot)
            {
                return activeLogPath ?? GetExecutableLogPath();
            }
        }
    }

    internal static void InitializeExceptionHandlers()
    {
        Application.ThreadException += (_, e) =>
            Write(e.Exception, "Unhandled Windows Forms exception");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            string detail = e.ExceptionObject is Exception exception
                ? exception.ToString()
                : Convert.ToString(e.ExceptionObject) ?? "Unknown unhandled exception.";
            WriteDetail(
                "Unhandled application-domain exception" +
                    (e.IsTerminating ? " (terminating)" : ""),
                detail);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
            Write(e.Exception, "Unobserved task exception");
    }

    internal static void StartNewRun()
    {
        lock (SyncRoot)
        {
            string executableLogPath = GetExecutableLogPath();
            try
            {
                ClearLogFiles(executableLogPath);
                activeLogPath = executableLogPath;
                return;
            }
            catch (Exception ex) when (
                ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                string fallbackPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Oraclover",
                    "Oraclover-errors.log");
                try
                {
                    ClearLogFiles(fallbackPath);
                    activeLogPath = fallbackPath;
                }
                catch (Exception fallbackException) when (
                    fallbackException is IOException or
                        UnauthorizedAccessException or SecurityException)
                {
                    Debug.WriteLine(
                        $"Unable to clear the Oraclover error log: {fallbackException}");
                }
            }
        }
    }

    internal static void Write(Exception exception, string context)
    {
        WriteDetail(context, exception.ToString());
    }

    internal static void WriteInformation(string message)
    {
        WriteDetail("Information", message);
    }

    private static void WriteDetail(string context, string detail)
    {
        string entry =
            $"[{DateTimeOffset.Now:O}] {context}{Environment.NewLine}" +
            $"{detail}{Environment.NewLine}{Environment.NewLine}";

        lock (SyncRoot)
        {
            string executableLogPath = GetExecutableLogPath();
            try
            {
                AppendEntry(executableLogPath, entry);
                activeLogPath = executableLogPath;
                return;
            }
            catch (Exception ex) when (
                ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                string fallbackPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Oraclover",
                    "Oraclover-errors.log");
                try
                {
                    AppendEntry(
                        fallbackPath,
                        entry +
                        $"Primary log location unavailable ({ex.GetType().Name}: " +
                        $"{ex.Message}){Environment.NewLine}{Environment.NewLine}");
                    activeLogPath = fallbackPath;
                }
                catch (Exception fallbackException) when (
                    fallbackException is IOException or
                        UnauthorizedAccessException or SecurityException)
                {
                    Debug.WriteLine(
                        $"Unable to write the Oraclover error log: {fallbackException}");
                }
            }
        }
    }

    private static void AppendEntry(string path, string entry)
    {
        string directory = Path.GetDirectoryName(path)
            ?? throw new IOException("The error log path has no parent directory.");
        Directory.CreateDirectory(directory);

        FileInfo existingLog = new FileInfo(path);
        if (existingLog.Exists && existingLog.Length >= MaximumLogSizeBytes)
        {
            File.Move(path, path + ".old", overwrite: true);
        }

        File.AppendAllText(path, entry, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void ClearLogFiles(string path)
    {
        string directory = Path.GetDirectoryName(path)
            ?? throw new IOException("The error log path has no parent directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            path, string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        string previousLogPath = path + ".old";
        if (File.Exists(previousLogPath))
        {
            File.WriteAllText(
                previousLogPath,
                string.Empty,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    private static string GetExecutableLogPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Oraclover-errors.log");
    }
}
