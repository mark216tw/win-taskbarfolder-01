using System.Diagnostics;
using System.IO;
using Mark.TaskbarFolders.Services;

namespace Mark.TaskbarFolders.Helpers;

public static class StartupProfiler
{
    private static readonly bool Enabled = IsEnabledFromEnvironment();
    private static readonly long StartTimestamp = Stopwatch.GetTimestamp();
    private static bool _active;

    public static void Initialize(string[] args, string mode)
    {
        _active = Enabled || args.Any(arg =>
            string.Equals(arg, "--profile-startup", StringComparison.OrdinalIgnoreCase));

        if (_active)
        {
            Mark($"Start({mode})");
        }
    }

    public static void Mark(string stage)
    {
        if (!_active)
        {
            return;
        }

        try
        {
            var elapsedMs = Stopwatch.GetElapsedTime(StartTimestamp).TotalMilliseconds;
            var line = $"{DateTimeOffset.Now:O} [Startup] {elapsedMs,7:F1} ms | {stage}{Environment.NewLine}";
            var directory = Path.GetDirectoryName(AppPaths.LogFile);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(AppPaths.LogFile, line);
        }
        catch
        {
            // Startup profiling is best effort.
        }
    }

    private static bool IsEnabledFromEnvironment() =>
        string.Equals(
            Environment.GetEnvironmentVariable("TASKBARFOLDERS_PROFILE"),
            "1",
            StringComparison.Ordinal);
}
